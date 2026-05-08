using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using StudyPlanner.Data;
using StudyPlanner.Models;
using System.Linq;

namespace StudyPlanner.Controllers
{
    public class ReminderController : AppController
    {
        private readonly ApplicationDbContext _context;

        public ReminderController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var userId = CurrentUserId;
            var userTaskIds = _context.Tasks.Where(t => t.UserId == userId).Select(t => t.TaskItemId).ToList();
            var reminders = _context.Reminders.Where(r => userTaskIds.Contains(r.TaskId)).ToList();
            return View(reminders);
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
                _context.Reminders.Add(reminder);
                _context.SaveChanges();
                return RedirectToAction("Index");
            }

            ViewBag.Tasks = new SelectList(_context.Tasks.Where(t => t.UserId == CurrentUserId).ToList(), "TaskItemId", "Title");
            return View(reminder);
        }

        public IActionResult Edit(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();

            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == reminder.TaskId);
            ViewBag.TaskTitle = task?.Title ?? "Task " + reminder.TaskId;
            return View(reminder);
        }

        [HttpPost]
        public IActionResult Edit(Reminder reminder)
        {
            var existing = _context.Reminders.FirstOrDefault(r => r.ReminderId == reminder.ReminderId);
            if (existing == null) return NotFound();

            existing.ReminderDateTime = reminder.ReminderDateTime;
            existing.IsSent = reminder.IsSent;
            _context.SaveChanges();

            TempData["Message"] = "Reminder updated.";
            return RedirectToAction("Index");
        }

        public IActionResult Delete(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();

            var task = _context.Tasks.FirstOrDefault(t => t.TaskItemId == reminder.TaskId);
            ViewBag.TaskTitle = task?.Title ?? "Task " + reminder.TaskId;
            return View(reminder);
        }

        [HttpPost]
        public IActionResult DeleteConfirmed(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();

            _context.Reminders.Remove(reminder);
            _context.SaveChanges();

            TempData["Message"] = "Reminder deleted.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult MarkSent(int id)
        {
            var reminder = _context.Reminders.FirstOrDefault(r => r.ReminderId == id);
            if (reminder == null) return NotFound();

            reminder.IsSent = true;
            _context.SaveChanges();

            return RedirectToAction("Index");
        }
    }
}