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

            int unreadCount = _context.Reminders
                .Count(r => userTaskIds.Contains(r.TaskId) && !r.IsRead);

            var fullName = User.FindFirstValue(ClaimTypes.Name) ?? "Student";

            // ── Dynamic AI Recommendations ────────────────────────────────────
            var recommendations = new List<string>();

            // 1. Overdue tasks — most urgent signal
            if (overdueTasks.Count > 0)
            {
                var first = overdueTasks.First();
                recommendations.Add(overdueTasks.Count == 1
                    ? $"You have 1 overdue task. Start with \"{first.Title}\" first."
                    : $"You have {overdueTasks.Count} overdue tasks. Start with \"{first.Title}\" first.");
            }

            // 2. High-priority task due within 7 days
            if (recommendations.Count < 3)
            {
                var highPri = _context.Tasks
                    .Where(t => t.UserId == userId
                             && t.Status != "Completed"
                             && t.Priority == "High"
                             && t.DueDate.Date >= today
                             && t.DueDate.Date <= today.AddDays(7))
                    .OrderBy(t => t.DueDate)
                    .FirstOrDefault();

                if (highPri != null)
                {
                    var days = (highPri.DueDate.Date - today).Days;
                    var dueText = days == 0 ? "due today"
                                : days == 1 ? "due tomorrow"
                                : $"due in {days} days";
                    recommendations.Add($"\"{highPri.Title}\" is high priority and {dueText}. Focus on this first.");
                }
            }

            // 3. Reminders due today
            if (recommendations.Count < 3)
            {
                int remindersToday = _context.Reminders
                    .Count(r => userTaskIds.Contains(r.TaskId)
                             && r.ReminderDateTime.Date == today
                             && !r.IsSent);
                if (remindersToday > 0)
                    recommendations.Add(remindersToday == 1
                        ? "You have 1 reminder today. Check it before planning new work."
                        : $"You have {remindersToday} reminders today. Check them before planning new work.");
            }

            // 4. Unresolved Google Calendar conflict
            if (recommendations.Count < 4)
            {
                var conflict = _context.CalendarConflicts
                    .Where(c => c.UserId == userId && !c.IsResolved)
                    .OrderBy(c => c.ConflictStart)
                    .FirstOrDefault();
                if (conflict != null)
                    recommendations.Add($"A study task conflicts with \"{conflict.ConflictingEventTitle}\". Consider rescheduling it.");
            }

            // 5. Low progress nudge (only when enough tasks exist)
            if (recommendations.Count < 3 && totalTasks > 3 && progressPercentage < 30)
                recommendations.Add($"Your progress is currently {progressPercentage:0}%. Try completing one small task today.");

            // 6. No tasks at all
            if (totalTasks == 0)
            {
                recommendations.Add("Add your first task to start building your study plan.");
                recommendations.Add("Upload a syllabus so the AI can generate study tasks automatically.");
            }
            // 7. All-clear: nothing urgent, give encouragement or next-step advice
            else if (recommendations.Count == 0)
            {
                recommendations.Add("No urgent tasks today. Use this time to get ahead on upcoming study work.");
                if (progressPercentage >= 80)
                    recommendations.Add($"Great work — you're {progressPercentage:0}% through your tasks. Keep the momentum going!");
                else if (upcomingReminders.Count > 0)
                    recommendations.Add($"You have {upcomingReminders.Count} reminder{(upcomingReminders.Count == 1 ? "" : "s")} coming up this week. Stay on top of them.");
            }

            var model = new DashboardViewModel
            {
                FullName = fullName,
                TotalModules = totalModules,
                TotalTasks = totalTasks,
                TotalReminders = totalReminders,
                DueTodayCount = dueTodayCount,
                UpcomingCount = upcomingCount,
                ProgressPercentage = progressPercentage,
                CompletedTaskCount = completedTasks,
                WeeklyScheduleItems = reminderItems,
                FocusNow = priorityTasks.Any() ? priorityTasks.First().Title : "No focus task yet.",
                AIRecommendations = recommendations.Take(4).ToList(),
                PriorityTasks = priorityTasks,
                Notifications = notifications,
                UnreadCount = unreadCount
            };

            return View(model);
        }

        [AllowAnonymous]
        public IActionResult Landing() => View();
    }
}
