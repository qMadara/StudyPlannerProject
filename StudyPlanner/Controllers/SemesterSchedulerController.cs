using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace StudyPlanner.Controllers
{
    public class ModuleScheduleInfo
    {
        public int ModuleId { get; set; }
        public string ModuleName { get; set; } = string.Empty;
        public string ModuleCode { get; set; } = string.Empty;
        public int TopicCount { get; set; }
    }

    public class SemesterSchedulerController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAIService _aiService;

        public SemesterSchedulerController(ApplicationDbContext context, IAIService aiService)
        {
            _context = context;
            _aiService = aiService;
        }

        public IActionResult Index()
        {
            var modulesWithTopics = GetModulesWithTopics();

            if (!modulesWithTopics.Any())
            {
                ViewBag.NoModules = true;
            }

            ViewBag.AvailableModules = modulesWithTopics;
            ViewBag.DefaultStartDate = DateTime.Today.ToString("yyyy-MM-dd");
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Generate(
            DateTime semesterStartDate,
            int semesterWeeks,
            int weeklyHoursPerModule,
            string planningStyle,
            List<int> selectedModuleIds)
        {
            if (selectedModuleIds == null || !selectedModuleIds.Any())
            {
                TempData["Error"] = "Please select at least one module.";
                return RedirectToAction("Index");
            }

            // Build module groups with their topics
            var moduleGroups = new List<ModuleTopicGroup>();
            var syllabusTopicsLookup = new Dictionary<int, List<SyllabusTopic>>();

            foreach (var moduleId in selectedModuleIds)
            {
                var module = _context.Modules.FirstOrDefault(m => m.ModuleId == moduleId);
                if (module == null) continue;

                var latestSyllabus = _context.Syllabi
                    .Where(s => s.ModuleId == moduleId)
                    .OrderByDescending(s => s.SyllabusId)
                    .FirstOrDefault();

                if (latestSyllabus == null) continue;

                var dbTopics = _context.SyllabusTopics
                    .Where(t => t.SyllabusId == latestSyllabus.SyllabusId)
                    .OrderBy(t => t.OrderIndex)
                    .ToList();

                if (!dbTopics.Any()) continue;

                syllabusTopicsLookup[moduleId] = dbTopics;

                moduleGroups.Add(new ModuleTopicGroup
                {
                    ModuleId = module.ModuleId,
                    ModuleName = module.ModuleName,
                    Topics = dbTopics.Select(t => new ParsedTopic
                    {
                        Title = t.TopicTitle,
                        Content = t.TopicContent,
                        EstimatedHours = t.EstimatedHours
                    }).ToList()
                });
            }

            if (!moduleGroups.Any())
            {
                TempData["Error"] = "Selected modules have no parsed syllabus topics. Please upload and parse syllabi first.";
                return RedirectToAction("Index");
            }

            var scheduleItems = await _aiService.GenerateSemesterScheduleAsync(
                moduleGroups,
                semesterWeeks,
                weeklyHoursPerModule,
                planningStyle ?? "Balanced");

            if (!scheduleItems.Any())
            {
                TempData["Error"] = "The AI could not generate a schedule. Please try again.";
                return RedirectToAction("Index");
            }

            int tasksCreated = 0;
            foreach (var item in scheduleItems)
            {
                // Match moduleId — fall back to name match if AI echoed wrong id
                var matchedGroup = moduleGroups.FirstOrDefault(g => g.ModuleId == item.ModuleId)
                    ?? moduleGroups.FirstOrDefault(g =>
                        g.ModuleName.Equals(item.ModuleName, StringComparison.OrdinalIgnoreCase));

                if (matchedGroup == null) continue;

                int? syllabusTopicId = null;
                if (syllabusTopicsLookup.TryGetValue(matchedGroup.ModuleId, out var topicsList)
                    && item.TopicIndex >= 0 && item.TopicIndex < topicsList.Count)
                {
                    syllabusTopicId = topicsList[item.TopicIndex].SyllabusTopicId;
                }

                var dueDate = semesterStartDate.AddDays(item.WeekNumber * 7);
                var priority = string.IsNullOrWhiteSpace(item.Priority) ? "Medium" : item.Priority;

                _context.Tasks.Add(new TaskItem
                {
                    UserId = CurrentUserId,
                    ModuleId = matchedGroup.ModuleId,
                    SyllabusTopicId = syllabusTopicId,
                    Title = item.Title,
                    Description = item.Description,
                    DueDate = dueDate,
                    Priority = priority,
                    Status = "Not Started",
                    CreatedAt = DateTime.Now
                });
                tasksCreated++;
            }

            await _context.SaveChangesAsync();

            TempData["Message"] = $"Semester schedule created! {tasksCreated} tasks generated across {semesterWeeks} weeks for {moduleGroups.Count} module(s).";
            return RedirectToAction("Index", "Task");
        }

        private List<ModuleScheduleInfo> GetModulesWithTopics()
        {
            var modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            var result = new List<ModuleScheduleInfo>();

            foreach (var module in modules)
            {
                var latestSyllabus = _context.Syllabi
                    .Where(s => s.ModuleId == module.ModuleId)
                    .OrderByDescending(s => s.SyllabusId)
                    .FirstOrDefault();

                if (latestSyllabus == null) continue;

                var topicCount = _context.SyllabusTopics
                    .Count(t => t.SyllabusId == latestSyllabus.SyllabusId);

                if (topicCount == 0) continue;

                result.Add(new ModuleScheduleInfo
                {
                    ModuleId = module.ModuleId,
                    ModuleName = module.ModuleName,
                    ModuleCode = module.ModuleCode,
                    TopicCount = topicCount
                });
            }

            return result;
        }
    }
}
