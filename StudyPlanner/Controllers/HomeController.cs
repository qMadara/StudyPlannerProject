using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models.ViewModels;
using System.Security.Claims;

namespace StudyPlanner.Controllers
{
    public class HomeController : AppController
    {
        private readonly ApplicationDbContext _context;

        public HomeController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var today = DateTime.Today;
            var userId = CurrentUserId;

            var userTaskIds = _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToList();

            int totalModules = _context.Modules.Count(m => m.UserId == userId);
            int totalTasks = userTaskIds.Count;
            int totalReminders = _context.Reminders.Count(r => userTaskIds.Contains(r.TaskId));

            int dueTodayCount = _context.Tasks.Count(t => t.UserId == userId && t.DueDate.Date == today);
            int upcomingCount = _context.Reminders.Count(r => userTaskIds.Contains(r.TaskId) && r.ReminderDateTime.Date >= today);

            int completedTasks = _context.Tasks.Count(t => t.UserId == userId && t.Status == "Completed");

            double progressPercentage = totalTasks > 0 ? (double)completedTasks / totalTasks * 100 : 0;

            var priorityTasks = _context.Tasks
                .Where(t => t.UserId == userId && t.Status != "Completed")
                .OrderBy(t => t.DueDate)
                .Take(4)
                .Select(t => new DashboardTaskItemViewModel
                {
                    TaskItemId = t.TaskItemId,
                    Title = t.Title,
                    Description = t.Description,
                    DueText = "Due: " + t.DueDate.ToString("dd MMM yyyy"),
                    Priority = string.IsNullOrEmpty(t.Priority) ? "Normal" : t.Priority,
                    IsCompleted = t.Status == "Completed"
                })
                .ToList();

            var weekEnd = today.AddDays(6);
            var weeklyTaskItems = _context.Tasks
                .Where(t => t.UserId == userId && t.Status != "Completed"
                    && t.DueDate.Date >= today && t.DueDate.Date <= weekEnd)
                .OrderBy(t => t.DueDate)
                .Take(5)
                .ToList();
            var reminderItems = weeklyTaskItems.Select(t =>
            {
                var day = t.DueDate.Date == today ? "Today" : t.DueDate.ToString("ddd MMM d");
                return $"{day} — {t.Title}";
            }).ToList();

            var notifications = new List<NotificationItem>();

            var overdueTasks = _context.Tasks
                .Where(t => t.UserId == userId && t.DueDate.Date < today && t.Status != "Completed")
                .OrderBy(t => t.DueDate)
                .Take(5)
                .ToList();
            foreach (var t in overdueTasks)
                notifications.Add(new NotificationItem
                {
                    Icon = "🚨",
                    Type = "danger",
                    Message = $"Overdue: {t.Title} (was due {t.DueDate:dd MMM})",
                    LinkUrl = "/Task/Index"
                });

            var dueTodayTasks = _context.Tasks
                .Where(t => t.UserId == userId && t.DueDate.Date == today && t.Status != "Completed")
                .OrderBy(t => t.DueDate)
                .Take(5)
                .ToList();
            foreach (var t in dueTodayTasks)
                notifications.Add(new NotificationItem
                {
                    Icon = "⚠️",
                    Type = "warning",
                    Message = $"Due today: {t.Title}",
                    LinkUrl = "/Task/Index"
                });

            var upcomingReminders = _context.Reminders
                .Where(r => userTaskIds.Contains(r.TaskId)
                    && r.ReminderDateTime.Date >= today
                    && r.ReminderDateTime.Date <= today.AddDays(7)
                    && !r.IsSent)
                .OrderBy(r => r.ReminderDateTime)
                .Take(5)
                .ToList();
            foreach (var r in upcomingReminders)
                notifications.Add(new NotificationItem
                {
                    Icon = "📅",
                    Type = "info",
                    Message = $"Reminder on {r.ReminderDateTime:dd MMM} at {r.ReminderDateTime:h:mm tt}",
                    LinkUrl = "/Reminder/Index"
                });

            var fullName = User.FindFirstValue(ClaimTypes.Name) ?? "Student";

            var model = new DashboardViewModel
            {
                FullName = fullName,
                TotalModules = totalModules,
                TotalTasks = totalTasks,
                TotalReminders = totalReminders,
                DueTodayCount = dueTodayCount,
                UpcomingCount = upcomingCount,
                ProgressPercentage = progressPercentage,
                WeeklyScheduleItems = reminderItems,
                FocusNow = priorityTasks.Any() ? priorityTasks.First().Title : "No focus task yet.",
                AIRecommendations = new List<string>
                {
                    totalTasks > 0 ? "Review your upcoming tasks and finish urgent ones first." : "Add tasks to begin building your study plan.",
                    totalReminders > 0 ? "Check your reminders so you do not miss important dates." : "Create reminders for deadlines and revision sessions."
                },
                PriorityTasks = priorityTasks,
                Notifications = notifications
            };

            return View(model);
        }

        [AllowAnonymous]
        public IActionResult Landing() => View();
    }
}
