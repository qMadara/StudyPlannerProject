using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System.Text.RegularExpressions;

namespace StudyPlanner.Controllers
{
    public class QuizAnswerRow
    {
        public string QuestionText  { get; set; } = string.Empty;
        public string OptionA       { get; set; } = string.Empty;
        public string OptionB       { get; set; } = string.Empty;
        public string OptionC       { get; set; } = string.Empty;
        public string OptionD       { get; set; } = string.Empty;
        public string CorrectAnswer { get; set; } = string.Empty;
        public string UserAnswer    { get; set; } = string.Empty;
        public bool   IsCorrect     { get; set; }
        public string Feedback      { get; set; } = string.Empty;
    }

    public class TaskController : AppController
    {
        private readonly ApplicationDbContext        _context;
        private readonly IAIService                  _aiService;
        private readonly ISlideImageService          _slideImages;
        private readonly CalendarAvailabilityService _availabilityService;
        private readonly GoogleCalendarService       _calendarService;
        private readonly ILogger<TaskController>     _logger;

        public TaskController(
            ApplicationDbContext context,
            IAIService aiService,
            ISlideImageService slideImages,
            CalendarAvailabilityService availabilityService,
            GoogleCalendarService calendarService,
            ILogger<TaskController> logger)
        {
            _context             = context;
            _aiService           = aiService;
            _slideImages         = slideImages;
            _availabilityService = availabilityService;
            _calendarService     = calendarService;
            _logger              = logger;
        }

        // ── List ─────────────────────────────────────────────────────────────
        public IActionResult Index(int? moduleId)
        {
            var userId = CurrentUserId;
            IQueryable<TaskItem> query = _context.Tasks.Where(t => t.UserId == userId);

            if (moduleId.HasValue && moduleId.Value > 0)
                query = query.Where(t => t.ModuleId == moduleId.Value);

            ViewBag.Modules          = _context.Modules.Where(m => m.UserId == userId).ToList();
            ViewBag.SelectedModuleId = moduleId;

            var tasks = query.ToList()
                .OrderBy(t => t.Status is "In Progress" or "Active" ? 0 :
                              t.Status == "Completed"                 ? 2 : 1)
                .ThenBy(t => t.DueDate)
                .ToList();

            return View(tasks);
        }

        // ── Create ───────────────────────────────────────────────────────────
        public IActionResult Create()
        {
            ViewBag.Modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View();
        }

        [HttpPost]
        public IActionResult Create(TaskItem task)
        {
            if (ModelState.IsValid)
            {
                task.UserId    = CurrentUserId;
                task.CreatedAt = DateTime.Now;
                _context.Tasks.Add(task);
                _context.SaveChanges();
                var uid1 = CurrentUserId;
                _ = Task.Run(async () => { try { await _availabilityService.DetectScheduleConflictsAsync(uid1); } catch { } });
                return RedirectToAction("Index");
            }

            ViewBag.Modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View(task);
        }

        // ── Study / Details page ─────────────────────────────────────────────
        public IActionResult Details(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            // Module name
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId);
            ViewBag.ModuleName = module?.ModuleName ?? "Module " + task.ModuleId;

            // Related material — try direct link first, then find by module
            StudyPlanner.Models.ModuleMaterial? material = null;

            if (task.ModuleMaterialId.HasValue)
            {
                material = _context.ModuleMaterials
                    .FirstOrDefault(m => m.MaterialId == task.ModuleMaterialId.Value);
            }

            if (material == null)
            {
                // Only auto-link on a confirmed title match — never fall back to first-in-module
                var moduleMaterials = _context.ModuleMaterials
                    .Where(m => m.ModuleId == task.ModuleId)
                    .ToList();

                var cleanTitle = Regex.Replace(task.Title,
                    @"^(Study:|Assignment:|Practice:|Review:|Quiz:)\s*", "", RegexOptions.IgnoreCase).Trim().ToLower();

                material = moduleMaterials.FirstOrDefault(m =>
                {
                    var matName = m.Title.ToLower()
                        .Replace(".pptx", "").Replace(".pdf", "").Replace(".docx", "")
                        .Replace(".xlsx", "").Replace(".txt", "").Trim();
                    return cleanTitle.Contains(matName) || matName.Contains(cleanTitle);
                });

                // Auto-link only when there is a genuine title match
                if (material != null)
                {
                    task.ModuleMaterialId = material.MaterialId;
                    _context.SaveChanges();
                }
            }

            ViewBag.RelatedMaterial = material;

            // Real slide image URLs (empty array if not generated / not a PPTX)
            ViewBag.SlideImageUrls = material != null
                ? _slideImages.GetSlideImageUrls(material.MaterialId)
                : Array.Empty<string>();

            // Material-type detection for adaptive quiz/guidance UI
            string matCategory = DetectMaterialCategory(material);
            ViewBag.IsAssignmentMaterial = matCategory == "Assignment";
            ViewBag.IsExerciseMaterial   = matCategory == "Exercise";

            // Existing guidance / practice exercise stored in TaskGuidances
            var existingGuidance = _context.TaskGuidances
                .FirstOrDefault(g => g.TaskItemId == id && g.UserId == CurrentUserId);
            ViewBag.Guidance             = existingGuidance;
            ViewBag.HasPracticeExercise  = existingGuidance != null
                && existingGuidance.GuidanceText.StartsWith("[EXERCISE]");

            // Best quiz attempt for this task
            var bestAttempt = _context.TaskQuizAttempts
                .Where(a => a.TaskItemId == id && a.UserId == CurrentUserId)
                .OrderByDescending(a => a.ScorePercentage)
                .FirstOrDefault();
            ViewBag.BestQuizAttempt = bestAttempt;

            if (TempData["QuizScore"] != null)
                ViewBag.QuizScore = TempData["QuizScore"];

            return View(task);
        }

        // ── Assignment guidance: generate ────────────────────────────────────
        [HttpPost]
        public async Task<IActionResult> GenerateGuidance(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            // Get linked material content
            StudyPlanner.Models.ModuleMaterial? mat = null;
            if (task.ModuleMaterialId.HasValue)
                mat = _context.ModuleMaterials.FirstOrDefault(m => m.MaterialId == task.ModuleMaterialId.Value);
            if (mat == null)
                mat = _context.ModuleMaterials.Where(m => m.ModuleId == task.ModuleId).FirstOrDefault();

            var content = mat?.RawText ?? task.Description;
            if (content.Length > 6000) content = content.Substring(0, 6000);

            var guidanceText = await _aiService.GenerateAssignmentGuidanceAsync(task.Title, content);

            // Upsert — replace any existing guidance for this task
            var existing = _context.TaskGuidances.FirstOrDefault(g => g.TaskItemId == id && g.UserId == CurrentUserId);
            if (existing != null)
            {
                existing.GuidanceText = guidanceText;
                existing.GeneratedAt  = DateTime.Now;
            }
            else
            {
                _context.TaskGuidances.Add(new StudyPlanner.Models.TaskGuidance
                {
                    TaskItemId   = id,
                    UserId       = CurrentUserId,
                    GuidanceText = guidanceText,
                    GeneratedAt  = DateTime.Now
                });
            }
            _context.SaveChanges();

            TempData["GuidanceSuccess"] = "Assignment guidance generated.";
            return RedirectToAction("Details", new { id });
        }

        // ── Assignment guidance: regenerate ──────────────────────────────────
        [HttpPost]
        public IActionResult DeleteGuidance(int id)
        {
            var existing = _context.TaskGuidances
                .FirstOrDefault(g => g.TaskItemId == id && g.UserId == CurrentUserId);
            if (existing != null)
            {
                _context.TaskGuidances.Remove(existing);
                _context.SaveChanges();
            }
            return RedirectToAction("Details", new { id });
        }

        // ── Practice Exercise: generate & view ───────────────────────────────
        public async Task<IActionResult> PracticeExercise(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            // Get linked material
            StudyPlanner.Models.ModuleMaterial? mat = null;
            if (task.ModuleMaterialId.HasValue)
                mat = _context.ModuleMaterials.FirstOrDefault(m => m.MaterialId == task.ModuleMaterialId.Value);
            if (mat == null)
                mat = _context.ModuleMaterials.Where(m => m.ModuleId == task.ModuleId).FirstOrDefault();

            // Check for existing exercise (stored in TaskGuidances with [EXERCISE] prefix)
            var existing = _context.TaskGuidances
                .FirstOrDefault(g => g.TaskItemId == id && g.UserId == CurrentUserId);

            string exerciseText;
            DateTime generatedAt;

            if (existing != null && existing.GuidanceText.StartsWith("[EXERCISE]"))
            {
                exerciseText = existing.GuidanceText.Substring("[EXERCISE]".Length).TrimStart('\n');
                generatedAt  = existing.GeneratedAt;
            }
            else
            {
                // Generate new exercise
                var content = mat?.RawText ?? task.Description;
                if (content.Length > 5000) content = content.Substring(0, 5000);

                exerciseText = await _aiService.GeneratePracticeExerciseAsync(
                    mat?.Title ?? task.Title, content);

                generatedAt = DateTime.Now;

                if (existing != null)
                {
                    existing.GuidanceText = "[EXERCISE]\n" + exerciseText;
                    existing.GeneratedAt  = generatedAt;
                }
                else
                {
                    _context.TaskGuidances.Add(new StudyPlanner.Models.TaskGuidance
                    {
                        TaskItemId   = id,
                        UserId       = CurrentUserId,
                        GuidanceText = "[EXERCISE]\n" + exerciseText,
                        GeneratedAt  = generatedAt
                    });
                }
                _context.SaveChanges();
            }

            ViewBag.Task        = task;
            ViewBag.ModuleName  = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId)?.ModuleName;
            ViewBag.GeneratedAt = generatedAt;
            return View((object)exerciseText);
        }

        // ── Practice Exercise: regenerate ────────────────────────────────────
        [HttpPost]
        public IActionResult RegeneratePracticeExercise(int id)
        {
            var existing = _context.TaskGuidances
                .FirstOrDefault(g => g.TaskItemId == id && g.UserId == CurrentUserId);
            if (existing != null)
            {
                _context.TaskGuidances.Remove(existing);
                _context.SaveChanges();
            }
            return RedirectToAction("PracticeExercise", new { id });
        }

        // ── Edit ─────────────────────────────────────────────────────────────
        public IActionResult Edit(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            ViewBag.Modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View(task);
        }

        [HttpPost]
        public async Task<IActionResult> Edit(TaskItem task)
        {
            if (ModelState.IsValid)
            {
                var existing = _context.Tasks.FirstOrDefault(t => t.TaskItemId == task.TaskItemId && t.UserId == CurrentUserId);
                if (existing == null) return NotFound();

                var oldDueDate     = existing.DueDate.Date;
                var newDueDate     = task.DueDate.Date;
                var dueDateChanged = newDueDate != oldDueDate;

                existing.Title       = task.Title;
                existing.Description = task.Description;
                existing.DueDate     = task.DueDate;
                existing.Priority    = task.Priority;
                existing.Status      = task.Status;
                existing.ModuleId    = task.ModuleId;
                _context.SaveChanges();

                if (dueDateChanged)
                {
                    // Recalculate linked reminders: one day before the new due date, same time-of-day
                    var newDueDateUtc   = DateTime.SpecifyKind(newDueDate, DateTimeKind.Utc);
                    var linkedReminders = _context.Reminders
                        .Where(r => r.TaskId == task.TaskItemId)
                        .ToList();
                    foreach (var r in linkedReminders)
                        r.ReminderDateTime = TaskReminderDate(newDueDateUtc, r.ReminderDateTime);
                    if (linkedReminders.Any())
                        _context.SaveChanges();

                    // Push task + reminder(s) to Google Calendar — awaited directly so the
                    // scoped DbContext is still alive (fire-and-forget would cause disposal errors)
                    var isConnected = await _calendarService.IsConnectedAsync(CurrentUserId);
                    if (isConnected)
                    {
                        try { await _calendarService.SyncTaskWithRemindersAsync(CurrentUserId, task.TaskItemId); }
                        catch { /* best-effort: GCal failure should not block the save */ }
                    }
                }

                // Refresh conflict records — also awaited to avoid scope disposal
                try { await _availabilityService.DetectScheduleConflictsAsync(CurrentUserId); }
                catch { }

                return RedirectToAction("Details", new { id = task.TaskItemId });
            }

            ViewBag.Modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View(task);
        }

        // Rule: reminder = one day before the new task date, at the same time-of-day.
        // If the stored reminder has no specific time (midnight), default to 9 AM.
        // No past-date adjustments — the date must always be exactly NewTaskDate - 1 day.
        private static DateTime TaskReminderDate(DateTime newTaskDateUtc, DateTime oldReminderDateTime)
        {
            var originalTime = oldReminderDateTime.TimeOfDay == TimeSpan.Zero
                ? TimeSpan.FromHours(9)
                : oldReminderDateTime.TimeOfDay;
            var reminderDay = newTaskDateUtc.Date.AddDays(-1);
            return DateTime.SpecifyKind(reminderDay.Add(originalTime), DateTimeKind.Utc);
        }

        // ── Delete ───────────────────────────────────────────────────────────
        public IActionResult Delete(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();
            return View(task);
        }

        [HttpPost]
        public IActionResult DeleteConfirmed(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            _context.Reminders.RemoveRange(_context.Reminders.Where(r => r.TaskId == id));
            _context.TaskQuizQuestions.RemoveRange(_context.TaskQuizQuestions.Where(q => q.TaskItemId == id));
            _context.TaskQuizAttempts.RemoveRange(_context.TaskQuizAttempts.Where(a => a.TaskItemId == id));
            _context.TaskGuidances.RemoveRange(_context.TaskGuidances.Where(g => g.TaskItemId == id));
            _context.Tasks.Remove(task);

            if (task.SyllabusTopicId.HasValue)
                DeleteTopicCascade(task.SyllabusTopicId.Value);

            _context.SaveChanges();
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult BulkDelete(List<int> taskIds)
        {
            if (taskIds == null || taskIds.Count == 0)
            {
                TempData["Error"] = "No tasks were selected.";
                return RedirectToAction("Index");
            }

            var tasks = _context.Tasks
                .Where(t => taskIds.Contains(t.TaskItemId) && t.UserId == CurrentUserId)
                .ToList();

            if (tasks.Any())
            {
                var ids = tasks.Select(t => t.TaskItemId).ToList();
                _context.Reminders.RemoveRange(_context.Reminders.Where(r => ids.Contains(r.TaskId)));
                _context.TaskQuizQuestions.RemoveRange(_context.TaskQuizQuestions.Where(q => ids.Contains(q.TaskItemId)));
                _context.TaskQuizAttempts.RemoveRange(_context.TaskQuizAttempts.Where(a => ids.Contains(a.TaskItemId)));

                var topicIds = tasks.Where(t => t.SyllabusTopicId.HasValue)
                                    .Select(t => t.SyllabusTopicId!.Value)
                                    .Distinct().ToList();
                _context.Tasks.RemoveRange(tasks);
                foreach (var tid in topicIds) DeleteTopicCascade(tid);

                _context.SaveChanges();
                TempData["Success"] = $"{tasks.Count} task(s) deleted.";
            }

            return RedirectToAction("Index");
        }

        // ── Status ───────────────────────────────────────────────────────────
        [HttpPost]
        public IActionResult UpdateStatus(int id, string status)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            var allowed = new[] { "Not Started", "In Progress", "Completed" };
            if (!allowed.Contains(status)) return BadRequest();

            task.Status = status;
            _context.SaveChanges();

            return RedirectToAction("Details", new { id });
        }

        [HttpPost]
        public IActionResult ToggleComplete(int id, string returnUrl)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            task.Status = task.Status switch
            {
                "Not Started" => "In Progress",
                "In Progress" => "Completed",
                "Active"      => "Completed",
                _             => "In Progress"
            };
            _context.SaveChanges();

            return !string.IsNullOrEmpty(returnUrl)
                ? Redirect(returnUrl)
                : RedirectToAction("Index");
        }

        // ── Quiz: Generate & Take ─────────────────────────────────────────────
        public async Task<IActionResult> TakeQuiz(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            _logger.LogInformation("[Quiz] TakeQuiz — TaskItemId={Id}, Title={Title}, LinkedMaterialId={MatId}",
                id, task.Title, task.ModuleMaterialId?.ToString() ?? "null");

            var questions = _context.TaskQuizQuestions.Where(q => q.TaskItemId == id).ToList();

            if (questions.Count == 0)
            {
                string quizContent = task.Description ?? "";
                StudyPlanner.Models.ModuleMaterial? mat = null;

                // Step 1: use the explicitly linked material — never fall back to first-in-module
                if (task.ModuleMaterialId.HasValue)
                {
                    mat = _context.ModuleMaterials
                        .FirstOrDefault(m => m.MaterialId == task.ModuleMaterialId.Value);
                    _logger.LogInformation("[Quiz] Linked material: Id={MatId}, Title={Title}",
                        mat?.MaterialId.ToString() ?? "null", mat?.Title ?? "NOT FOUND");
                }

                // Step 2: if no link, try title-matching only — no FirstOrDefault() fallback
                if (mat == null)
                {
                    var cleanTitle = Regex.Replace(task.Title,
                        @"^(Study:|Assignment:|Practice:|Review:|Quiz:)\s*", "", RegexOptions.IgnoreCase)
                        .Trim().ToLower();

                    var moduleMaterials = _context.ModuleMaterials
                        .Where(m => m.ModuleId == task.ModuleId)
                        .ToList();

                    mat = moduleMaterials.FirstOrDefault(m =>
                    {
                        var matName = m.Title.ToLower()
                            .Replace(".pptx", "").Replace(".pdf", "").Replace(".docx", "")
                            .Replace(".xlsx", "").Replace(".txt", "").Trim();
                        return cleanTitle.Contains(matName) || matName.Contains(cleanTitle);
                    });

                    if (mat != null)
                    {
                        _logger.LogInformation("[Quiz] Title-matched material: Id={MatId}, Title={Title}",
                            mat.MaterialId, mat.Title);
                        task.ModuleMaterialId = mat.MaterialId;
                        _context.SaveChanges();
                    }
                    else
                    {
                        _logger.LogWarning("[Quiz] No material linked or title-matched for task {Id} ({Title}). " +
                            "Using description ({Chars} chars).", id, task.Title, quizContent.Length);
                    }
                }

                if (mat != null && !string.IsNullOrWhiteSpace(mat.RawText))
                {
                    quizContent = mat.RawText.Length > 4000 ? mat.RawText.Substring(0, 4000) : mat.RawText;
                    _logger.LogInformation("[Quiz] Material '{FileName}': {Chars} chars extracted.",
                        mat.FileName ?? mat.Title, quizContent.Length);
                    _logger.LogInformation("[Quiz] Content first 1000 chars: {Preview}",
                        quizContent.Length > 1000 ? quizContent.Substring(0, 1000) : quizContent);
                }
                else if (mat != null)
                {
                    _logger.LogWarning("[Quiz] Material '{Title}' (Id={Id}) found but RawText is empty — " +
                        "text extraction may have failed at upload. Falling back to task description ({Chars} chars).",
                        mat.Title, mat.MaterialId, quizContent.Length);
                }
                else
                {
                    _logger.LogWarning("[Quiz] No linked material — using task description ({Chars} chars).",
                        quizContent.Length);
                }

                // Validate content — refuse to call AI on truly empty content
                if (quizContent.Length < 200)
                {
                    _logger.LogWarning("[Quiz] Content too short ({Chars} chars) — material text extraction likely failed.", quizContent.Length);
                    ViewBag.Task          = task;
                    ViewBag.ModuleName    = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId)?.ModuleName;
                    ViewBag.MaterialName  = mat?.Title;
                    ViewBag.MaterialFound = mat != null;
                    ViewBag.QuizError     = "Quiz unavailable because no readable text was extracted from this file. " +
                                           "Please re-upload the material and ensure the file contains extractable text.";
                    ViewBag.DebugContentLength  = quizContent.Length;
                    ViewBag.DebugContentPreview = quizContent.Length > 500 ? quizContent.Substring(0, 500) : quizContent;
                    ViewBag.DebugFailureStage   = $"Content too short: only {quizContent.Length} chars extracted from material";
                    return View(new List<TaskQuizQuestion>());
                }

                _logger.LogInformation("[Quiz] Sending {Chars} chars to AI.", quizContent.Length);
                var generated = await _aiService.GenerateQuizAsync(task.Title, quizContent, 7);
                _logger.LogInformation("[Quiz] AI call complete — {Count} raw questions returned.", generated.Count);

                if (generated.Count == 0)
                {
                    _logger.LogWarning("[Quiz] AI returned 0 questions — API failure, safety block, or JSON parse error.");
                    ViewBag.Task          = task;
                    ViewBag.ModuleName    = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId)?.ModuleName;
                    ViewBag.MaterialName  = mat?.Title;
                    ViewBag.MaterialFound = mat != null;
                    ViewBag.QuizError     = "Quiz generation failed because the AI service is currently unavailable. Please try again later.";
                    ViewBag.DebugContentLength      = quizContent.Length;
                    ViewBag.DebugContentPreview     = quizContent.Length > 500 ? quizContent.Substring(0, 500) : quizContent;
                    ViewBag.DebugQuestionsGenerated = 0;
                    ViewBag.DebugQuestionsAccepted  = 0;
                    ViewBag.DebugFailureStage       = "AI returned 0 questions (API failure, safety block, or JSON parse error)";
                    return View(new List<TaskQuizQuestion>());
                }

                // Grounding validation — include material title so paraphrased domain terms still match
                var materialLower = (quizContent + " " + (mat?.Title ?? "")).ToLower();
                int rejectedCount = 0;
                var groundedQuestions = generated
                    .Where(q =>
                    {
                        bool grounded = IsGroundedInMaterial(
                            q.Question + " " + q.OptionA + " " + q.OptionB + " " + q.OptionC + " " + q.OptionD + " " + q.Feedback,
                            materialLower);
                        if (!grounded)
                        {
                            rejectedCount++;
                            _logger.LogWarning("[Quiz] Rejected (0 word overlap with material): {Question}", q.Question);
                        }
                        return grounded;
                    })
                    .ToList();

                _logger.LogInformation("[Quiz] Grounding: {Total} generated, {Kept} passed, {Rejected} rejected.",
                    generated.Count, groundedQuestions.Count, rejectedCount);

                // Retry once if fewer than 5 passed
                if (groundedQuestions.Count < 5)
                {
                    _logger.LogInformation("[Quiz] < 5 questions passed grounding — retrying AI call.");
                    var retryGenerated = await _aiService.GenerateQuizAsync(task.Title, quizContent, 7);
                    var seenTexts = new HashSet<string>(groundedQuestions.Select(q => q.Question), StringComparer.OrdinalIgnoreCase);
                    foreach (var q in retryGenerated)
                    {
                        bool grounded = IsGroundedInMaterial(
                            q.Question + " " + q.OptionA + " " + q.OptionB + " " + q.OptionC + " " + q.OptionD + " " + q.Feedback,
                            materialLower);
                        if (!grounded)
                        {
                            _logger.LogWarning("[Quiz][Retry] Rejected: {Question}", q.Question);
                            continue;
                        }
                        if (seenTexts.Add(q.Question))
                            groundedQuestions.Add(q);
                        if (groundedQuestions.Count >= 7) break;
                    }
                    _logger.LogInformation("[Quiz] After retry: {Count} total.", groundedQuestions.Count);
                }

                if (groundedQuestions.Count == 0)
                {
                    _logger.LogWarning("[Quiz] All {Count} questions rejected — none had any word overlap with the material.",
                        generated.Count);
                    ViewBag.Task          = task;
                    ViewBag.ModuleName    = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId)?.ModuleName;
                    ViewBag.MaterialName  = mat?.Title;
                    ViewBag.MaterialFound = mat != null;
                    ViewBag.QuizError     = "Quiz unavailable because all generated questions were rejected by validation.";
                    ViewBag.DebugContentLength      = quizContent.Length;
                    ViewBag.DebugContentPreview     = quizContent.Length > 500 ? quizContent.Substring(0, 500) : quizContent;
                    ViewBag.DebugQuestionsGenerated = generated.Count;
                    ViewBag.DebugQuestionsAccepted  = 0;
                    ViewBag.DebugFailureStage       = $"All {generated.Count} AI questions had zero word overlap with extracted material text";
                    return View(new List<TaskQuizQuestion>());
                }

                foreach (var q in groundedQuestions)
                {
                    _context.TaskQuizQuestions.Add(new TaskQuizQuestion
                    {
                        TaskItemId    = id,
                        QuestionText  = q.Question,
                        OptionA       = q.OptionA,
                        OptionB       = q.OptionB,
                        OptionC       = q.OptionC,
                        OptionD       = q.OptionD,
                        CorrectAnswer = q.CorrectAnswer,
                        Feedback      = q.Feedback
                    });
                }
                _context.SaveChanges();
                questions = _context.TaskQuizQuestions.Where(q => q.TaskItemId == id).ToList();
            }

            // Pass material name for display — read fresh in case it was just linked above
            var linkedMat = task.ModuleMaterialId.HasValue
                ? _context.ModuleMaterials.FirstOrDefault(m => m.MaterialId == task.ModuleMaterialId.Value)
                : null;

            ViewBag.Task          = task;
            ViewBag.ModuleName    = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId)?.ModuleName;
            ViewBag.MaterialName  = linkedMat?.Title;
            ViewBag.MaterialFound = linkedMat != null;
            return View(questions);
        }

        // ── Quiz: Regenerate (delete existing, re-generate) ───────────────────
        [HttpPost]
        public IActionResult RegenerateQuiz(int id)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task != null)
            {
                // Clear the material link so TakeQuiz re-discovers the correct material via title matching.
                // This fixes tasks that were previously auto-linked to the wrong material.
                task.ModuleMaterialId = null;
            }
            var existing = _context.TaskQuizQuestions.Where(q => q.TaskItemId == id).ToList();
            _context.TaskQuizQuestions.RemoveRange(existing);
            _context.SaveChanges();
            return RedirectToAction("TakeQuiz", new { id });
        }

        // ── Quiz: Grounding validation helpers ───────────────────────────────────
        private static readonly HashSet<string> _stopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "the","and","for","this","that","with","from","which","what","when","where","would",
            "should","could","most","best","their","have","been","they","will","more","than",
            "into","about","over","also","does","only","each","some","such","used","very",
            "other","both","been","being","using","uses","used","after","before","during","while"
        };

        private static bool IsGroundedInMaterial(string questionText, string materialLower)
        {
            // Extract significant words (5+ chars, not stop words) from the question
            var questionWords = Regex.Matches(questionText.ToLower(), @"\b[a-z]{5,}\b")
                .Select(m => m.Value)
                .Where(w => !_stopWords.Contains(w))
                .Distinct()
                .ToList();

            if (questionWords.Count == 0) return false;

            int matchCount = questionWords.Count(w => materialLower.Contains(w));
            double ratio   = (double)matchCount / questionWords.Count;

            // Accept if at least 1 significant word (5+ chars) appears in the material — allows paraphrasing
            return matchCount >= 1;
        }

        // ── Quiz: Delete all attempts (so student can retest with new questions) ──
        [HttpPost]
        public IActionResult DeleteQuizAttempts(int id)
        {
            _context.TaskQuizAttempts.RemoveRange(
                _context.TaskQuizAttempts.Where(a => a.TaskItemId == id && a.UserId == CurrentUserId));
            _context.SaveChanges();
            return RedirectToAction("Details", new { id });
        }

        // ── Bulk: mark selected tasks as Completed ────────────────────────────
        [HttpPost]
        public IActionResult BulkMarkCompleted(List<int> taskIds)
        {
            if (taskIds == null || taskIds.Count == 0)
            {
                TempData["Error"] = "No tasks were selected.";
                return RedirectToAction("Index");
            }

            var tasks = _context.Tasks
                .Where(t => taskIds.Contains(t.TaskItemId) && t.UserId == CurrentUserId)
                .ToList();

            foreach (var t in tasks)
                t.Status = "Completed";

            _context.SaveChanges();
            TempData["Success"] = $"{tasks.Count} task(s) marked as completed.";
            return RedirectToAction("Index");
        }

        // ── Quiz: Submit & Score ──────────────────────────────────────────────
        [HttpPost]
        public IActionResult SubmitQuiz(int id, Dictionary<int, string> answers)
        {
            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == id && t.UserId == CurrentUserId);
            if (task == null) return NotFound();

            var questions = _context.TaskQuizQuestions.Where(q => q.TaskItemId == id).ToList();

            int correct = 0;
            var rows = new List<QuizAnswerRow>();

            foreach (var q in questions)
            {
                var userAnswer = answers.ContainsKey(q.TaskQuizQuestionId) ? answers[q.TaskQuizQuestionId] : "";
                bool ok        = userAnswer.Equals(q.CorrectAnswer, StringComparison.OrdinalIgnoreCase);
                if (ok) correct++;

                rows.Add(new QuizAnswerRow
                {
                    QuestionText  = q.QuestionText,
                    OptionA       = q.OptionA,
                    OptionB       = q.OptionB,
                    OptionC       = q.OptionC,
                    OptionD       = q.OptionD,
                    CorrectAnswer = q.CorrectAnswer,
                    UserAnswer    = userAnswer,
                    IsCorrect     = ok,
                    Feedback      = q.Feedback ?? ""
                });
            }

            int    total  = questions.Count;
            double score  = total > 0 ? Math.Round((double)correct / total * 100, 1) : 0;
            bool   passed = score >= 70;

            var attempt = new TaskQuizAttempt
            {
                UserId          = CurrentUserId,
                TaskItemId      = id,
                TotalQuestions  = total,
                CorrectAnswers  = correct,
                ScorePercentage = score,
                Passed          = passed,
                AttemptDate     = DateTime.Now
            };
            _context.TaskQuizAttempts.Add(attempt);
            _context.SaveChanges();

            ViewBag.Task       = task;
            ViewBag.Attempt    = attempt;
            ViewBag.Results    = rows;
            ViewBag.ModuleName = _context.Modules.FirstOrDefault(m => m.ModuleId == task.ModuleId)?.ModuleName;
            return View("QuizResult");
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        /// <summary>
        /// Returns "Assignment", "Exercise", or "Study" based on the linked material.
        /// Priority order: Assignment → Exercise → Study (default).
        /// Checks MaterialType first, then filename/title, then content keywords.
        /// </summary>
        private static string DetectMaterialCategory(StudyPlanner.Models.ModuleMaterial? material)
        {
            if (material == null) return "Study";

            var type      = (material.MaterialType ?? "").ToLowerInvariant();
            var fileName  = (material.FileName     ?? "").ToLowerInvariant();
            var title     = (material.Title        ?? "").ToLowerInvariant();
            var nameTitle = (fileName + " " + title).Trim();
            var content   = (material.RawText      ?? "").ToLowerInvariant();

            // ── 1. ASSIGNMENT (highest priority) ──────────────────────────────
            // MaterialType field
            var assignTypeKws = new[] { "assignment", "assessment", "brief", "submission", "rubric", "marking" };
            if (assignTypeKws.Any(k => type.Contains(k))) return "Assignment";

            // File name / title (exact words only)
            var assignNameKws = new[] {
                "assignment", "assessment", "brief", "marking criteria",
                "submission", "rubric", "deliverable", "report template",
                "presentation brief" };
            if (assignNameKws.Any(k => nameTitle.Contains(k))) return "Assignment";

            // Content — requires 3 compound/specific assignment phrases
            var assignContentKws = new[] {
                "assignment brief", "assessment brief", "marking criteria",
                "turnitin", "moodle submission", "word count", "weighting",
                "submission deadline", "coursework brief", "assessment criteria",
                "grade boundary", "learning outcomes" };
            if (assignContentKws.Count(k => content.Contains(k)) >= 3) return "Assignment";

            // ── 2. EXERCISE (second priority) ──────────────────────────────────
            // MaterialType field
            var exTypeKws = new[] { "exercise", "lab", "worksheet", "practice", "tutorial", "example", "activity" };
            if (exTypeKws.Any(k => type.Contains(k))) return "Exercise";

            // File name / title — specific compound terms
            var exNameKws = new[] {
                "exercise", "worksheet", "worked example",
                "cost benefit", "practice sheet", "lab sheet",
                "activity sheet", "calculation example", "example sheet", "task sheet" };
            if (exNameKws.Any(k => nameTitle.Contains(k))) return "Exercise";

            // "example" as a standalone word in name/title (e.g. "Cost Benefit Analysis Example")
            if (System.Text.RegularExpressions.Regex.IsMatch(nameTitle, @"\bexample\b"))
                return "Exercise";

            // Content — requires 2 specific exercise compound phrases (avoids lecture false positives)
            var exContentKws = new[] {
                "exercise 1", "exercise 2", "exercise 3",
                "worked example", "cost benefit analysis",
                "payback period", "complete the following exercise",
                "try the following", "calculate the total cost",
                "calculate the payback", "your tasks:" };
            if (exContentKws.Count(k => content.Contains(k)) >= 2) return "Exercise";

            // ── 3. STUDY (default) ─────────────────────────────────────────────
            return "Study";
        }

        private void DeleteTopicCascade(int topicId)
        {
            _context.QuizAttempts.RemoveRange(_context.QuizAttempts.Where(a => a.SyllabusTopicId == topicId));
            _context.QuizQuestions.RemoveRange(_context.QuizQuestions.Where(q => q.SyllabusTopicId == topicId));
            var topic = _context.SyllabusTopics.Find(topicId);
            if (topic == null) return;
            _context.SyllabusTopics.Remove(topic);

            var remaining = _context.SyllabusTopics.Count(t => t.SyllabusId == topic.SyllabusId && t.SyllabusTopicId != topicId);
            if (remaining == 0)
            {
                var syllabus = _context.Syllabi.Find(topic.SyllabusId);
                if (syllabus != null) _context.Syllabi.Remove(syllabus);
            }
        }
    }
}
