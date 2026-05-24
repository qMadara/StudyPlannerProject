using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace StudyPlanner.Controllers
{
    public class AIPlanReviewController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAIService _aiService;

        public AIPlanReviewController(ApplicationDbContext context, IAIService aiService)
        {
            _context = context;
            _aiService = aiService;
        }

        public async Task<IActionResult> Index(int? id)
        {
            var userId = CurrentUserId;
            var syllabus = id.HasValue
                ? _context.Syllabi.FirstOrDefault(s => s.SyllabusId == id.Value && s.UserId == userId)
                : _context.Syllabi.Where(s => s.UserId == userId).OrderByDescending(s => s.SyllabusId).FirstOrDefault();

            if (syllabus == null)
            {
                return Content("No syllabus found. Please create a syllabus first.");
            }

            var topics = _context.SyllabusTopics
                .Where(t => t.SyllabusId == syllabus.SyllabusId)
                .OrderBy(t => t.OrderIndex)
                .ToList();

            // Convert DB topics to ParsedTopic DTOs for the AI service
            var parsedTopics = topics.Select(t => new ParsedTopic
            {
                Title = t.TopicTitle,
                Content = t.TopicContent,
                EstimatedHours = t.EstimatedHours
            }).ToList();

            // Generate study plan via AI
            var planItems = await _aiService.GenerateStudyPlanAsync(
                parsedTopics,
                syllabus.WeeklyStudyHours,
                syllabus.PlanningStyle ?? "Balanced",
                syllabus.StudyPeriod ?? "4 weeks"
            );

            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == syllabus.ModuleId);

            ViewBag.Syllabus = syllabus;
            ViewBag.Topics = topics;
            ViewBag.ModuleName = module?.ModuleName ?? "Module " + syllabus.ModuleId;

            return View(planItems);
        }

        [HttpPost]
        public IActionResult ApproveAndCreateTasks(int syllabusId)
        {
            var syllabus = _context.Syllabi.FirstOrDefault(s => s.SyllabusId == syllabusId && s.UserId == CurrentUserId);
            if (syllabus == null) return NotFound();

            var topics = _context.SyllabusTopics
                .Where(t => t.SyllabusId == syllabusId)
                .OrderBy(t => t.OrderIndex)
                .ToList();

            if (!topics.Any()) return RedirectToAction("Index", new { id = syllabusId });

            // Check if tasks already exist for these topics
            var existingTopicIds = topics.Select(t => t.SyllabusTopicId).ToList();
            var existingTasks = _context.Tasks
                .Where(t => t.SyllabusTopicId.HasValue && existingTopicIds.Contains(t.SyllabusTopicId.Value))
                .Any();

            if (existingTasks)
            {
                TempData["Message"] = "Tasks have already been created for this syllabus.";
                return RedirectToAction("Index", "Task");
            }

            // Create tasks linked to each topic — assignments get their own workflow.
            // Each task also gets a reminder set for one day before its due date,
            // matching the behaviour of the material-based path.
            var baseDate = DateTime.Today;
            foreach (var topic in topics)
            {
                bool isAssignment = topic.TopicTitle.StartsWith("Assignment:", StringComparison.OrdinalIgnoreCase);
                bool isPractice   = topic.TopicTitle.StartsWith("Practice:", StringComparison.OrdinalIgnoreCase);

                string taskTitle = isAssignment || isPractice
                    ? topic.TopicTitle                      // already prefixed
                    : "Study: " + topic.TopicTitle;

                string priority = isAssignment ? "High"
                    : isPractice                ? "Medium"
                    : topic.OrderIndex < 2      ? "High"
                    : topic.OrderIndex < 5      ? "Medium"
                    :                             "Low";

                // Assignments due in 2 weeks; practice in 1 week; study topics spaced 3 days apart
                DateTime dueDate = isAssignment ? baseDate.AddDays(14)
                    : isPractice                ? baseDate.AddDays(7 + topic.OrderIndex)
                    :                             baseDate.AddDays((topic.OrderIndex + 1) * 3);

                var task = new TaskItem
                {
                    UserId          = CurrentUserId,
                    ModuleId        = syllabus.ModuleId,
                    SyllabusTopicId = topic.SyllabusTopicId,
                    Title           = taskTitle,
                    Description     = topic.TopicContent,
                    DueDate         = dueDate,
                    Priority        = priority,
                    Status          = "Not Started",
                    CreatedAt       = DateTime.Now
                };
                _context.Tasks.Add(task);
                _context.SaveChanges();   // save inside loop so task.TaskItemId is populated for the reminder FK

                _context.Reminders.Add(new Reminder
                {
                    TaskId           = task.TaskItemId,
                    ReminderDateTime = dueDate.AddDays(-1),
                    IsSent           = false
                });
            }
            _context.SaveChanges();

            TempData["Message"] = $"{topics.Count} tasks created from your study plan. Reminders set for the day before each due date.";
            return RedirectToAction("Index", "Task");
        }
    }
}