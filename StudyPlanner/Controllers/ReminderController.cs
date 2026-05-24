using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System;
using System.Linq;

namespace StudyPlanner.Controllers
{
    public class ReminderController : AppController
    {
        private readonly ApplicationDbContext        _context;
        private readonly CalendarAvailabilityService _availabilityService;

        public ReminderController(ApplicationDbContext context, CalendarAvailabilityService availabilityService)
        {
            _context             = context;
            _availabilityService = availabilityService;
        }

        public IActionResult Index(int? moduleId, string? dateFilter, int? calendarMonth, int? calendarYear)
        {
            var userId = CurrentUserId;
            var today  = DateTime.Today;

            ViewBag.Modules            = _context.Modules.Where(m => m.UserId == userId).ToList();
            ViewBag.SelectedModule     = moduleId;
            ViewBag.SelectedDateFilter = dateFilter ?? "";

            var calYear  = Math.Max(2000, Math.Min(2100, calendarYear  ?? today.Year));
            var calMonth = Math.Max(1,    Math.Min(12,   calendarMonth ?? today.Month));
            ViewBag.CalYear  = calYear;
            ViewBag.CalMonth = calMonth;

            var userTaskIds = _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToList();

            ViewBag.AllReminders = _context.Reminders
                .Where(r => userTaskIds.Contains(r.TaskId))
                .ToList();

            IQueryable<Reminder> query = _context.Reminders
                .Include(r => r.Task)
                .Where(r => userTaskIds.Contains(r.TaskId));

            if (moduleId.HasValue)
                query = query.Where(r => r.Task != null && r.Task.ModuleId == moduleId.Value);

            var reminders = query.ToList();

            reminders = dateFilter switch
            {
                "Today"     => reminders.Where(r => r.ReminderDateTime.Date == today).ToList(),
                "Upcoming"  => reminders.Where(r => r.ReminderDateTime.Date > today && !r.IsSent).ToList(),
                "Overdue"   => reminders.Where(r => r.ReminderDateTime.Date < today && !r.IsSent).ToList(),
                "ThisWeek"  => reminders.Where(r =>
                    r.ReminderDateTime.Date >= today.AddDays(-(int)today.DayOfWeek) &&
                    r.ReminderDateTime.Date <  today.AddDays(7 - (int)today.DayOfWeek)).ToList(),
                "ThisMonth" => reminders.Where(r =>
                    r.ReminderDateTime.Year  == today.Year &&
                    r.ReminderDateTime.Month == today.Month).ToList(),
                _ => reminders
            };

            return View(reminders);
        }

        public IActionResult GetCalendarMonth(int month, int year, string? selectedDate)
        {
            var userId = CurrentUserId;
            month = Math.Max(1, Math.Min(12, month));
            year  = Math.Max(2000, Math.Min(2100, year));

            var userTaskIds = _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToList();

            ViewBag.CalYear      = year;
            ViewBag.CalMonth     = month;
            ViewBag.SelectedDate = selectedDate;
            ViewBag.AllReminders = _context.Reminders
                .Where(r => userTaskIds.Contains(r.TaskId))
                .ToList();

            return PartialView("_CalendarPartial");
        }

        public IActionResult GetRemindersByDate(string date, int? moduleId)
        {
            if (!DateTime.TryParse(date, out var selectedDate))
                return BadRequest();

            var userId = CurrentUserId;
            var userTaskIds = _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToList();

            IQueryable<Reminder> query = _context.Reminders
                .Include(r => r.Task)
                .Where(r => userTaskIds.Contains(r.TaskId)
                         && r.ReminderDateTime.Date == selectedDate.Date);

            if (moduleId.HasValue)
                query = query.Where(r => r.Task != null && r.Task.ModuleId == moduleId.Value);

            return PartialView("_RemindersListPartial", query.ToList());
        }

        public IActionResult Create()
        {
            ViewBag.Tasks = new SelectList(_context.Tasks.Where(t => t.UserId == CurrentUserId).ToList(), "TaskItemId", "Title");
            return View();
        }

        [HttpPost]
        public IActionResult Create(Reminder reminder)
        {
            if (ModelState.IsValid)
            {
                if (!_context.Tasks.Any(t => t.TaskItemId == reminder.TaskId && t.UserId == CurrentUserId))
                    return Forbid();

                _context.Reminders.Add(reminder);
                _context.SaveChanges();
                var uid1 = CurrentUserId;
                _ = Task.Run(async () => { try { await _availabilityService.DetectScheduleConflictsAsync(uid1); } catch { } });
                return RedirectToAction("Index");
            }

            ViewBag.Tasks = new SelectList(_context.Tasks.Where(t => t.UserId == CurrentUserId).ToList(), "TaskItemId", "Title");
            return View(reminder);
        }

        public IActionResult Edit(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();
            if (!_context.Tasks.Any(t => t.TaskItemId == reminder.TaskId && t.UserId == CurrentUserId))
                return Forbid();

            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == reminder.TaskId);
            ViewBag.TaskTitle = task?.Title ?? "Task " + reminder.TaskId;
            return View(reminder);
        }

        [HttpPost]
        public IActionResult Edit(Reminder reminder)
        {
            var existing = _context.Reminders.FirstOrDefault(r => r.ReminderId == reminder.ReminderId);
            if (existing == null) return NotFound();
            if (!_context.Tasks.Any(t => t.TaskItemId == existing.TaskId && t.UserId == CurrentUserId))
                return Forbid();

            existing.ReminderDateTime = reminder.ReminderDateTime;
            existing.IsSent = reminder.IsSent;
            _context.SaveChanges();
            var uid2 = CurrentUserId;
            _ = Task.Run(async () => { try { await _availabilityService.DetectScheduleConflictsAsync(uid2); } catch { } });
            TempData["Message"] = "Reminder updated.";
            return RedirectToAction("Index");
        }

        public IActionResult Delete(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();
            if (!_context.Tasks.Any(t => t.TaskItemId == reminder.TaskId && t.UserId == CurrentUserId))
                return Forbid();

            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == reminder.TaskId);
            ViewBag.TaskTitle = task?.Title ?? "Task " + reminder.TaskId;
            return View(reminder);
        }

        [HttpPost]
        public IActionResult DeleteConfirmed(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();
            if (!_context.Tasks.Any(t => t.TaskItemId == reminder.TaskId && t.UserId == CurrentUserId))
                return Forbid();

            _context.Reminders.Remove(reminder);
            _context.SaveChanges();

            TempData["Message"] = "Reminder deleted.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult MarkNotificationsAsRead()
        {
            var userId = CurrentUserId;
            var userTaskIds = _context.Tasks
                .Where(t => t.UserId == userId)
                .Select(t => t.TaskItemId)
                .ToList();

            var unread = _context.Reminders
                .Where(r => userTaskIds.Contains(r.TaskId) && !r.IsRead)
                .ToList();

            foreach (var r in unread)
                r.IsRead = true;

            _context.SaveChanges();

            return Json(new { unreadCount = 0 });
        }

        [HttpPost]
        public IActionResult MarkSent(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();
            if (!_context.Tasks.Any(t => t.TaskItemId == reminder.TaskId && t.UserId == CurrentUserId))
                return Forbid();

            reminder.IsSent = true;
            _context.SaveChanges();

            return RedirectToAction("Index");
        }
    }
}