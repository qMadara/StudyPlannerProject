using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;

namespace StudyPlanner.Controllers
{
    public class ModuleController : AppController
    {
        private readonly ApplicationDbContext _context;

        public ModuleController(ApplicationDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var userId = CurrentUserId;
            List<Module> modules = _context.Modules.Where(m => m.UserId == userId).ToList();

            var taskCounts = _context.Tasks
                .Where(t => t.UserId == userId && t.Status != "Completed")
                .GroupBy(t => t.ModuleId)
                .ToDictionary(g => g.Key, g => g.Count());

            var nextDueDates = _context.Tasks
                .Where(t => t.UserId == userId && t.Status != "Completed" && t.DueDate >= DateTime.Today)
                .GroupBy(t => t.ModuleId)
                .ToDictionary(g => g.Key, g => g.Min(t => t.DueDate));

            ViewBag.TaskCounts = taskCounts;
            ViewBag.NextDueDates = nextDueDates;

            return View(modules);
        }

        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        public IActionResult Create(Module module)
        {
            if (ModelState.IsValid)
            {
                module.UserId = CurrentUserId;
                _context.Modules.Add(module);
                _context.SaveChanges();

                return RedirectToAction("Index");
            }

            return View(module);
        }

        public IActionResult Edit(int id)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == id && m.UserId == CurrentUserId);

            if (module == null)
            {
                return NotFound();
            }

            return View(module);
        }

        [HttpPost]
        public IActionResult Edit(Module module)
        {
            if (ModelState.IsValid)
            {
                var existingModule = _context.Modules.FirstOrDefault(m => m.ModuleId == module.ModuleId && m.UserId == CurrentUserId);

                if (existingModule == null)
                {
                    return NotFound();
                }

                existingModule.ModuleName = module.ModuleName;
                existingModule.ModuleCode = module.ModuleCode;

                _context.SaveChanges();

                return RedirectToAction("Index");
            }

            return View(module);
        }

        public IActionResult Delete(int id)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == id && m.UserId == CurrentUserId);

            if (module == null)
            {
                return NotFound();
            }

            // Pass task count so user knows what will be affected
            ViewBag.TaskCount = _context.Tasks.Count(t => t.ModuleId == id);

            return View(module);
        }

        [HttpPost]
        public IActionResult DeleteConfirmed(int id)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == id && m.UserId == CurrentUserId);

            if (module == null)
            {
                return NotFound();
            }

            _context.Modules.Remove(module);
            _context.SaveChanges();

            return RedirectToAction("Index");
        }
    }
}