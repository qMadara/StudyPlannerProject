using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models.ViewModels;

namespace StudyPlanner.Controllers
{
    public class ProgressController : AppController
    {
        private readonly ApplicationDbContext _context;

        public ProgressController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var userId = CurrentUserId;

            // Load all user tasks once
            var userTasks = _context.Tasks.Where(t => t.UserId == userId).ToList();
            int totalTasks = userTasks.Count;
            int completedTasks = userTasks.Count(t => t.Status == "Completed");
            int pendingTasks = totalTasks - completedTasks;
            double progressPercentage = totalTasks > 0 ? (double)completedTasks / totalTasks * 100 : 0;

            // Module name lookup
            var modules = _context.Modules
                .Where(m => m.UserId == userId)
                .ToDictionary(m => m.ModuleId, m => m.ModuleName);

            // Recent completed tasks
            var recentCompleted = userTasks
                .Where(t => t.Status == "Completed")
                .OrderByDescending(t => t.DueDate)
                .Take(10)
                .Select(t => new CompletedTaskViewModel
                {
                    Title = t.Title,
                    ModuleName = modules.TryGetValue(t.ModuleId, out var mn) ? mn : "No Module",
                    DueDate = t.DueDate.ToString("dd MMM yyyy")
                })
                .ToList();

            // Per-module progress bars
            var moduleProgress = modules
                .Select(kvp => new ModuleProgressViewModel
                {
                    ModuleName = kvp.Value,
                    TotalTasks = userTasks.Count(t => t.ModuleId == kvp.Key),
                    CompletedTasks = userTasks.Count(t => t.ModuleId == kvp.Key && t.Status == "Completed")
                })
                .Where(m => m.TotalTasks > 0)
                .OrderByDescending(m => m.Percentage)
                .ToList();

            // Topic progress — scoped via user's syllabi
            var userSyllabusIds = _context.Syllabi
                .Where(s => s.UserId == userId)
                .Select(s => s.SyllabusId)
                .ToList();

            var syllabusModuleMap = _context.Syllabi
                .Where(s => userSyllabusIds.Contains(s.SyllabusId))
                .ToDictionary(s => s.SyllabusId, s => s.ModuleId);

            // Topic IDs that still have a task pointing at them
            var taskTopicMap = _context.Tasks
                .Where(t => t.UserId == userId && t.SyllabusTopicId.HasValue)
                .ToDictionary(t => t.TaskItemId, t => t.SyllabusTopicId!.Value);

            var linkedTopicIds = taskTopicMap.Values.ToHashSet();

            // Task quiz attempts (separate from syllabus quiz attempts)
            var taskQuizAttempts = _context.TaskQuizAttempts
                .Where(a => a.UserId == userId)
                .ToList();

            // Topic IDs that have at least one quiz attempt (syllabus or task quiz)
            var syllabusAttemptedTopicIds = _context.QuizAttempts
                .Where(a => a.UserId == userId)
                .Select(a => a.SyllabusTopicId)
                .ToHashSet();

            var taskAttemptedTopicIds = taskQuizAttempts
                .Where(a => taskTopicMap.ContainsKey(a.TaskItemId))
                .Select(a => taskTopicMap[a.TaskItemId])
                .ToHashSet();

            var attemptedTopicIds = syllabusAttemptedTopicIds.Union(taskAttemptedTopicIds).ToHashSet();

            var userTopics = _context.SyllabusTopics
                .Where(t => userSyllabusIds.Contains(t.SyllabusId)
                         && (linkedTopicIds.Contains(t.SyllabusTopicId) || attemptedTopicIds.Contains(t.SyllabusTopicId)))
                .ToList();

            var userAttempts = _context.QuizAttempts
                .Where(a => a.UserId == userId)
                .ToList();

            var topicProgress = userTopics.Select(topic =>
            {
                var bestSyllabusAttempt = userAttempts
                    .Where(a => a.SyllabusTopicId == topic.SyllabusTopicId)
                    .OrderByDescending(a => a.ScorePercentage)
                    .FirstOrDefault();

                var bestTaskAttempt = taskQuizAttempts
                    .Where(a => taskTopicMap.TryGetValue(a.TaskItemId, out var tid) && tid == topic.SyllabusTopicId)
                    .OrderByDescending(a => a.ScorePercentage)
                    .FirstOrDefault();

                double bestScore;
                bool passed;
                if (bestSyllabusAttempt != null && bestTaskAttempt != null)
                {
                    bestScore = Math.Max(bestSyllabusAttempt.ScorePercentage, bestTaskAttempt.ScorePercentage);
                    passed = bestSyllabusAttempt.Passed || bestTaskAttempt.Passed;
                }
                else if (bestSyllabusAttempt != null)
                {
                    bestScore = bestSyllabusAttempt.ScorePercentage;
                    passed = bestSyllabusAttempt.Passed;
                }
                else if (bestTaskAttempt != null)
                {
                    bestScore = bestTaskAttempt.ScorePercentage;
                    passed = bestTaskAttempt.Passed;
                }
                else
                {
                    bestScore = -1;
                    passed = false;
                }

                int syllabusAttemptCount = userAttempts.Count(a => a.SyllabusTopicId == topic.SyllabusTopicId);
                int taskAttemptCount = taskQuizAttempts.Count(a => taskTopicMap.TryGetValue(a.TaskItemId, out var tid) && tid == topic.SyllabusTopicId);

                string moduleName = "—";
                if (syllabusModuleMap.TryGetValue(topic.SyllabusId, out int modId) && modules.TryGetValue(modId, out string? mn))
                    moduleName = mn;

                return new TopicProgressViewModel
                {
                    TopicId = topic.SyllabusTopicId,
                    TopicTitle = topic.TopicTitle,
                    ModuleName = moduleName,
                    BestScore = bestScore,
                    Passed = passed,
                    AttemptCount = syllabusAttemptCount + taskAttemptCount,
                    IsCompleted = topic.IsCompleted
                };
            })
            .OrderBy(t => t.ModuleName)
            .ThenBy(t => t.TopicTitle)
            .ToList();

            var model = new ProgressViewModel
            {
                TotalTasks = totalTasks,
                CompletedTasks = completedTasks,
                PendingTasks = pendingTasks,
                ProgressPercentage = progressPercentage,
                RecentCompletedTasks = recentCompleted,
                TopicProgressList = topicProgress,
                ModuleProgressList = moduleProgress
            };

            return View(model);
        }
    }
}
