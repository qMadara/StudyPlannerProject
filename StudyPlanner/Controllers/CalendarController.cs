using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using System.Linq;

namespace StudyPlanner.Controllers
{
    public class CalendarController : AppController
    {
        private readonly ApplicationDbContext _context;

        public CalendarController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var userId = CurrentUserId;
            var userTaskIds = _context.Tasks.Where(t => t.UserId == userId).Select(t => t.TaskItemId).ToList();
            var reminders = _context.Reminders
                .Where(r => userTaskIds.Contains(r.TaskId))
                .OrderBy(r => r.ReminderDateTime)
                .ToList();

            return View(reminders);
        }

        public IActionResult ExportICS()
        {
            var userId = CurrentUserId;
            var tasks = _context.Tasks.Where(t => t.UserId == userId).ToList();
            var userTaskIds = tasks.Select(t => t.TaskItemId).ToList();
            var reminders = _context.Reminders.Where(r => userTaskIds.Contains(r.TaskId)).ToList();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("BEGIN:VCALENDAR");
            sb.AppendLine("VERSION:2.0");
            sb.AppendLine("PRODID:-//StudyPlanner//EN");
            sb.AppendLine("CALSCALE:GREGORIAN");
            sb.AppendLine("METHOD:PUBLISH");

            foreach (var task in tasks)
            {
                var dt = task.DueDate.ToUniversalTime();
                var uid = $"task-{task.TaskItemId}@studyplanner";
                sb.AppendLine("BEGIN:VEVENT");
                sb.AppendLine($"UID:{uid}");
                sb.AppendLine($"DTSTART;VALUE=DATE:{dt:yyyyMMdd}");
                sb.AppendLine($"DTEND;VALUE=DATE:{dt.AddDays(1):yyyyMMdd}");
                sb.AppendLine($"SUMMARY:{EscapeICS(task.Title)}");
                sb.AppendLine($"DESCRIPTION:{EscapeICS(task.Description)}");
                sb.AppendLine($"CATEGORIES:{EscapeICS(task.Priority ?? "Normal")}");
                sb.AppendLine("END:VEVENT");
            }

            foreach (var reminder in reminders)
            {
                var dt = reminder.ReminderDateTime.ToUniversalTime();
                var uid = $"reminder-{reminder.ReminderId}@studyplanner";
                var taskTitle = _context.Tasks.Where(t => t.TaskItemId == reminder.TaskId)
                    .Select(t => t.Title).FirstOrDefault() ?? "Task " + reminder.TaskId;
                sb.AppendLine("BEGIN:VEVENT");
                sb.AppendLine($"UID:{uid}");
                sb.AppendLine($"DTSTART:{dt:yyyyMMddTHHmmssZ}");
                sb.AppendLine($"DTEND:{dt.AddHours(1):yyyyMMddTHHmmssZ}");
                sb.AppendLine($"SUMMARY:Reminder: {EscapeICS(taskTitle)}");
                sb.AppendLine("BEGIN:VALARM");
                sb.AppendLine("TRIGGER:-PT0M");
                sb.AppendLine("ACTION:DISPLAY");
                sb.AppendLine($"DESCRIPTION:StudyPlanner reminder for {EscapeICS(taskTitle)}");
                sb.AppendLine("END:VALARM");
                sb.AppendLine("END:VEVENT");
            }

            sb.AppendLine("END:VCALENDAR");

            var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
            return File(bytes, "text/calendar", "studyplanner-schedule.ics");
        }

        private static string EscapeICS(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n").Replace("\r", "");
        }
    }
}