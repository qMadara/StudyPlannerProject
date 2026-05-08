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
            var linkedTopicIds = _context.Tasks
                .Where(t => t.UserId == userId && t.SyllabusTopicId.HasValue)
                .Select(t => t.SyllabusTopicId!.Value)
                .ToHashSet();

            // Topic IDs that have at least one quiz attempt (keep even if task deleted)
            var attemptedTopicIds = _context.QuizAttempts
                .Where(a => a.UserId == userId)
                .Select(a => a.SyllabusTopicId)
                .ToHashSet();

            var userTopics = _context.SyllabusTopics
                .Where(t => userSyllabusIds.Contains(t.SyllabusId)
                         && (linkedTopicIds.Contains(t.SyllabusTopicId) || attemptedTopicIds.Contains(t.SyllabusTopicId)))
                .ToList();

            var userAttempts = _context.QuizAttempts
                .Where(a => a.UserId == userId)
                .ToList();

            var topicProgress = userTopics.Select(topic =>
            {
                var bestAttempt = userAttempts
                    .Where(a => a.SyllabusTopicId == topic.SyllabusTopicId)
                    .OrderByDescending(a => a.ScorePercentage)
                    .FirstOrDefault();

                string moduleName = "—";
                if (syllabusModuleMap.TryGetValue(topic.SyllabusId, out int modId) && modules.TryGetValue(modId, out string? mn))
                    moduleName = mn;

                return new TopicProgressViewModel
                {
                    TopicId = topic.SyllabusTopicId,
                    TopicTitle = topic.TopicTitle,
                    ModuleName = moduleName,
                    BestScore = bestAttempt?.ScorePercentage ?? -1,
                    Passed = bestAttempt?.Passed ?? false,
                    AttemptCount = userAttempts.Count(a => a.SyllabusTopicId == topic.SyllabusTopicId),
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
