using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudyPlanner.Data;
using StudyPlanner.Models.ViewModels;
using System;
using System.Linq;

namespace StudyPlanner.Controllers
{
    public class StudyScheduleController : AppController
    {
        private readonly ApplicationDbContext _context;

        public StudyScheduleController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index(string? week, string? view, string? date)
        {
            view = view == "daily" ? "daily" : "weekly";
            var today = DateTime.Today;
            DateTime selectedDate;
            DateTime weekStart;

            if (view == "daily")
            {
                selectedDate = !string.IsNullOrEmpty(date) && DateTime.TryParse(date, out var pd)
                    ? pd.Date : today;
                // Monday of the week containing selectedDate
                int diff = ((int)selectedDate.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
                weekStart = selectedDate.AddDays(-diff);
            }
            else
            {
                selectedDate = today;
                if (!string.IsNullOrEmpty(week) && DateTime.TryParse(week, out var pw))
                    weekStart = pw.Date;
                else
                    weekStart = today.AddDays(-(int)today.DayOfWeek == 0 ? 6 : (int)today.DayOfWeek - 1);
                // Snap to Monday
                while (weekStart.DayOfWeek != DayOfWeek.Monday)
                    weekStart = weekStart.AddDays(-1);
            }

            var weekEnd = weekStart.AddDays(6);

            var userId = CurrentUserId;

            // Pull tasks due this week
            var tasks = _context.Tasks
                .Where(t => t.UserId == userId && t.DueDate.Date >= weekStart && t.DueDate.Date <= weekEnd)
                .ToList();

            // Pull reminders this week (scoped via task ownership)
            var userTaskIds = _context.Tasks.Where(t => t.UserId == userId).Select(t => t.TaskItemId).ToList();
            var reminders = _context.Reminders
                .Where(r => userTaskIds.Contains(r.TaskId) && r.ReminderDateTime.Date >= weekStart && r.ReminderDateTime.Date <= weekEnd)
                .ToList();

            // Pull task titles for reminder labels
            var taskIds = reminders.Select(r => r.TaskId).Distinct().ToList();
            var reminderTasks = _context.Tasks
                .Where(t => taskIds.Contains(t.TaskItemId))
                .ToList();

            var moduleIds = tasks.Select(t => t.ModuleId).Distinct().ToList();
            var modules = _context.Modules
                .Where(m => m.UserId == userId && moduleIds.Contains(m.ModuleId))
                .ToDictionary(m => m.ModuleId, m => m.ModuleName);

            // Build 7-day structure
            var days = Enumerable.Range(0, 7).Select(i =>
            {
                var dayDate = weekStart.AddDays(i);

                var dayTasks = tasks
                    .Where(t => t.DueDate.Date == dayDate)
                    .Select(t => new ScheduleItemViewModel
                    {
                        Id = t.TaskItemId,
                        Title = t.Title,
                        Type = "task",
                        Time = "Due " + t.DueDate.ToString("h:mm tt"),
                        Priority = string.IsNullOrEmpty(t.Priority) ? "Normal" : t.Priority,
                        IsCompleted = t.Status == "Completed",
                        ModuleName = modules.ContainsKey(t.ModuleId) ? modules[t.ModuleId] : ""
                    });

                var dayReminders = reminders
                    .Where(r => r.ReminderDateTime.Date == dayDate)
                    .Select(r =>
                    {
                        var rt = reminderTasks.FirstOrDefault(t => t.TaskItemId == r.TaskId);
                        return new ScheduleItemViewModel
                        {
                            Id = r.ReminderId,
                            Title = rt != null ? rt.Title : "Reminder",
                            Type = "reminder",
                            Time = r.ReminderDateTime.ToString("h:mm tt"),
                            Priority = "",
                            IsCompleted = r.IsSent,
                            ModuleName = ""
                        };
                    });

                return new ScheduleDayViewModel
                {
                    Date = dayDate,
                    IsToday = dayDate == today,
                    Items = dayTasks.Concat(dayReminders)
                                   .OrderBy(x => x.Type)
                                   .ToList()
                };
            }).ToList();

            var allItems = days.SelectMany(d => d.Items).ToList();

            // Navigation URLs — depend on view mode
            if (view == "daily")
            {
                ViewBag.PrevUrl   = Url.Action("Index", new { view = "daily",  date = selectedDate.AddDays(-1).ToString("yyyy-MM-dd") });
                ViewBag.NextUrl   = Url.Action("Index", new { view = "daily",  date = selectedDate.AddDays(1).ToString("yyyy-MM-dd") });
                ViewBag.DailyUrl  = Url.Action("Index", new { view = "daily",  date = selectedDate.ToString("yyyy-MM-dd") });
                ViewBag.WeeklyUrl = Url.Action("Index", new { view = "weekly", week = weekStart.ToString("yyyy-MM-dd") });
            }
            else
            {
                ViewBag.PrevUrl   = Url.Action("Index", new { view = "weekly", week = weekStart.AddDays(-7).ToString("yyyy-MM-dd") });
                ViewBag.NextUrl   = Url.Action("Index", new { view = "weekly", week = weekStart.AddDays(7).ToString("yyyy-MM-dd") });
                ViewBag.DailyUrl  = Url.Action("Index", new { view = "daily",  date = today.ToString("yyyy-MM-dd") });
                ViewBag.WeeklyUrl = Url.Action("Index", new { view = "weekly", week = weekStart.ToString("yyyy-MM-dd") });
            }
            ViewBag.CurrentView  = view;
            ViewBag.SelectedDate = selectedDate;

            var model = new ScheduleViewModel
            {
                WeekStart = weekStart,
                WeekEnd = weekEnd,
                Days = days,
                TotalThisWeek = allItems.Count,
                TotalToday = days.FirstOrDefault(d => d.IsToday)?.Items.Count ?? 0,
                CompletedThisWeek = allItems.Count(i => i.IsCompleted)
            };

            return View(model);
        }
    }
}
