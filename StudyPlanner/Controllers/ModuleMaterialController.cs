using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Models.ViewModels;
using StudyPlanner.Services;
using System.Text;

namespace StudyPlanner.Controllers
{
    public class ModuleMaterialController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAIService           _aiService;
        private readonly IWebHostEnvironment  _env;
        private readonly ISlideImageService   _slideImages;

        public ModuleMaterialController(ApplicationDbContext context, IAIService aiService,
            IWebHostEnvironment env, ISlideImageService slideImages)
        {
            _context     = context;
            _aiService   = aiService;
            _env         = env;
            _slideImages = slideImages;
        }

        // Top-level entry point: Select a module to manage its materials
        public IActionResult SelectModule()
        {
            var modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View(modules);
        }

        // List all materials for a specific module
        public IActionResult Index(int moduleId)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == moduleId && m.UserId == CurrentUserId);
            if (module == null) return NotFound();

            var materials = _context.ModuleMaterials
                .Where(m => m.ModuleId == moduleId)
                .OrderByDescending(m => m.UploadDate)
                .ToList();

            ViewBag.Module              = module;
            ViewBag.LibreOfficeAvailable = _slideImages.IsLibreOfficeAvailable();
            return View(materials);
        }

        // Show upload form
        public IActionResult Upload(int moduleId)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == moduleId && m.UserId == CurrentUserId);
            if (module == null) return NotFound();

            ViewBag.Module = module;
            return View(new ModuleMaterial { ModuleId = moduleId });
        }

        [HttpPost]
        public async Task<IActionResult> Upload(ModuleMaterial material, IFormFile? file)
        {
            string? savedFilePath = null;
            string? fileExt       = null;

            if (file != null && file.Length > 0)
            {
                // ── Step 1: extract text ──────────────────────────────────────
                var extractedText = await ExtractTextFromFile(file);
                if (!string.IsNullOrWhiteSpace(extractedText))
                {
                    material.RawText  = extractedText;
                    material.FileName = file.FileName;
                    ModelState.Remove("RawText");
                }
                else
                {
                    ModelState.AddModelError("", "Could not extract text from the uploaded file.");
                }

                // ── Step 2: save original file for viewer / download ──────────
                fileExt = Path.GetExtension(file.FileName).ToLowerInvariant();
                var saveable = new[] { ".pptx", ".ppt", ".pdf", ".docx", ".txt" };
                if (saveable.Contains(fileExt))
                {
                    try
                    {
                        var uploadsDir = Path.Combine(_env.WebRootPath, "uploads", "materials");
                        Directory.CreateDirectory(uploadsDir);

                        var savedName = Guid.NewGuid().ToString("N") + fileExt;
                        var fullPath  = Path.Combine(uploadsDir, savedName);

                        using var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write);
                        await file.CopyToAsync(fs);

                        material.FilePath = "/uploads/materials/" + savedName;
                        savedFilePath     = fullPath;
                    }
                    catch
                    {
                        // Non-critical: viewer still works from extracted text if save fails
                    }
                }
            }

            if (ModelState.IsValid)
            {
                material.UserId     = CurrentUserId;
                material.UploadDate = DateTime.Now;
                _context.ModuleMaterials.Add(material);
                await _context.SaveChangesAsync(); // materialId is set after this

                // ── Step 3: generate slide image previews for PPTX ───────────
                bool isPptx = fileExt == ".pptx" || fileExt == ".ppt";
                if (isPptx && savedFilePath != null)
                {
                    var result = await _slideImages.ConvertAsync(savedFilePath, material.MaterialId);
                    if (result.Success)
                        TempData["Success"] = $"Uploaded successfully. {result.SlideCount} slide previews generated.";
                    else if (result.ErrorMessage?.Contains("LibreOffice") == true)
                        TempData["Info"] = "File uploaded. To enable real slide previews, install LibreOffice (free) from libreoffice.org, then use the 'Generate Previews' button.";
                    else
                        TempData["Info"] = $"File uploaded. Slide preview generation failed: {result.ErrorMessage}";
                }

                return RedirectToAction("Index", new { moduleId = material.ModuleId });
            }

            ViewBag.Module = _context.Modules.Find(material.ModuleId);
            return View(material);
        }

        // On-demand slide preview generation for an existing material
        [HttpPost]
        public async Task<IActionResult> GeneratePreviews(int id)
        {
            var material = await _context.ModuleMaterials.FindAsync(id);
            if (material == null) return NotFound();

            var ownerModule = _context.Modules.FirstOrDefault(m => m.ModuleId == material.ModuleId && m.UserId == CurrentUserId);
            if (ownerModule == null) return Forbid();

            if (string.IsNullOrEmpty(material.FilePath))
            {
                TempData["Error"] = "No saved file found for this material. Please re-upload the PowerPoint file.";
                return RedirectToAction("Index", new { moduleId = material.ModuleId });
            }

            var physPath = Path.Combine(_env.WebRootPath,
                material.FilePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

            var result = await _slideImages.ConvertAsync(physPath, material.MaterialId);

            if (result.Success)
                TempData["Success"] = $"Generated {result.SlideCount} real slide previews for '{material.Title}'.";
            else
                TempData["Error"] = $"Could not generate previews: {result.ErrorMessage}";

            return RedirectToAction("Index", new { moduleId = material.ModuleId });
        }

        // AI Analysis: generate draft plan for student review — nothing saved to DB yet
        public IActionResult Analyze(int moduleId)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == moduleId && m.UserId == CurrentUserId);
            if (module == null) return NotFound();

            var materials = _context.ModuleMaterials
                .Where(m => m.ModuleId == moduleId)
                .OrderByDescending(m => m.UploadDate)
                .ToList();

            if (!materials.Any())
            {
                TempData["Error"] = "Please upload at least one learning material first.";
                return RedirectToAction("Index", new { moduleId });
            }

            var draftTasks = materials.Select(material =>
            {
                var result = MaterialTaskGenerator.Generate(material);
                return new DraftTaskItem
                {
                    Title            = result.Title,
                    Description      = result.Description,
                    DueDate          = DateTime.Today.AddDays(result.DueDays).ToString("yyyy-MM-dd"),
                    Priority         = result.Priority,
                    EstimatedMinutes = result.EstimatedMinutes,
                    IncludeInPlan    = true,
                    MaterialId       = material.MaterialId
                };
            }).ToList();

            ViewBag.Module         = module;
            ViewBag.ModuleId       = moduleId;
            ViewBag.MaterialsCount = materials.Count;

            return View("PlanReview", draftTasks);
        }

        // Save the reviewed/edited draft plan as real TaskItems + Reminders
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveReviewedPlan(List<DraftTaskItem> tasks, int moduleId)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == moduleId && m.UserId == CurrentUserId);
            if (module == null) return NotFound();

            var toSave = (tasks ?? new List<DraftTaskItem>())
                .Where(t => t.IncludeInPlan && !string.IsNullOrWhiteSpace(t.Title))
                .ToList();

            if (!toSave.Any())
            {
                TempData["Error"] = "No tasks were included. Please keep at least one task selected before saving.";
                return RedirectToAction("Analyze", new { moduleId });
            }

            int created = 0;
            foreach (var draft in toSave)
            {
                if (!DateTime.TryParse(draft.DueDate, out var dueDate))
                    dueDate = DateTime.Today.AddDays(7);

                var task = new TaskItem
                {
                    UserId           = CurrentUserId,
                    ModuleId         = moduleId,
                    Title            = draft.Title.Trim(),
                    Description      = draft.Description?.Trim() ?? string.Empty,
                    DueDate          = dueDate,
                    Priority         = draft.Priority ?? "Medium",
                    Status           = "Not Started",
                    CreatedAt        = DateTime.Now,
                    ModuleMaterialId = draft.MaterialId > 0 ? draft.MaterialId : (int?)null
                };
                _context.Tasks.Add(task);
                await _context.SaveChangesAsync();

                _context.Reminders.Add(new Reminder
                {
                    TaskId           = task.TaskItemId,
                    ReminderDateTime = dueDate.AddDays(-1),
                    IsSent           = false
                });
                created++;
            }
            await _context.SaveChangesAsync();

            TempData["Success"] = $"{created} task(s) saved to your plan. Reminders set for the day before each due date.";
            return RedirectToAction("Index", "Task", new { moduleId });
        }

        // Create one TaskItem + one Reminder per uploaded material
        [HttpPost]
        public async Task<IActionResult> SaveGeneratedTasks(int moduleId)
        {
            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == moduleId && m.UserId == CurrentUserId);
            if (module == null) return NotFound();

            var materials = _context.ModuleMaterials.Where(m => m.ModuleId == moduleId).ToList();
            if (!materials.Any())
            {
                TempData["Error"] = "No materials found for this module.";
                return RedirectToAction("Index", new { moduleId });
            }

            var existingTitles = _context.Tasks
                .Where(t => t.UserId == CurrentUserId && t.ModuleId == moduleId)
                .Select(t => t.Title)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            int created = 0, skipped = 0;

            foreach (var material in materials)
            {
                var result = MaterialTaskGenerator.Generate(material);

                if (existingTitles.Contains(result.Title))
                {
                    skipped++;
                    continue;
                }

                var dueDate = DateTime.Today.AddDays(result.DueDays);

                var task = new TaskItem
                {
                    UserId      = CurrentUserId,
                    ModuleId    = moduleId,
                    Title       = result.Title,
                    Description = result.Description,
                    Status      = "Not Started",
                    Priority    = result.Priority,
                    DueDate     = dueDate,
                    CreatedAt   = DateTime.Now
                };
                _context.Tasks.Add(task);
                await _context.SaveChangesAsync();

                _context.Reminders.Add(new Reminder
                {
                    TaskId           = task.TaskItemId,
                    ReminderDateTime = dueDate.AddDays(-1),
                    IsSent           = false
                });

                existingTitles.Add(result.Title);
                created++;
            }

            await _context.SaveChangesAsync();

            TempData["Success"] = created == 0
                ? $"All {skipped} task(s) for this module already exist — nothing new to create."
                : $"{created} task(s) created from your uploaded files.{(skipped > 0 ? $" {skipped} skipped (already existed)." : "")}";

            return RedirectToAction("Index", "Task", new { moduleId });
        }

        // Delete a material (also cleans up slide preview images)
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            var material = await _context.ModuleMaterials.FindAsync(id);
            if (material == null) return NotFound();
            var ownerModule = _context.Modules.FirstOrDefault(m => m.ModuleId == material.ModuleId && m.UserId == CurrentUserId);
            if (ownerModule == null) return Forbid();

            int moduleId = material.ModuleId;

            // Clean up slide preview images if they exist
            var previewDir = Path.Combine(_env.WebRootPath, "uploads", "slide-previews", material.MaterialId.ToString());
            if (Directory.Exists(previewDir))
            {
                try { Directory.Delete(previewDir, recursive: true); } catch { /* ignore */ }
            }

            _context.ModuleMaterials.Remove(material);
            await _context.SaveChangesAsync();

            TempData["Success"] = $"Material '{material.Title}' has been deleted.";
            return RedirectToAction("Index", new { moduleId });
        }

        // ── File text extraction helpers ──────────────────────────────────────

        private async Task<string> ExtractTextFromFile(IFormFile file)
        {
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            try
            {
                return extension switch
                {
                    ".txt"  => await new StreamReader(file.OpenReadStream(), Encoding.UTF8).ReadToEndAsync(),
                    ".docx" => ExtractFromDocx(file),
                    ".pdf"  => ExtractFromPdf(file),
                    ".pptx" => ExtractFromPptx(file),
                    _       => string.Empty
                };
            }
            catch { return string.Empty; }
        }

        private string ExtractFromDocx(IFormFile file)
        {
            using var stream = file.OpenReadStream();
            using var doc    = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(stream, false);
            var body = doc.MainDocumentPart?.Document?.Body;
            if (body == null) return string.Empty;
            var sb = new StringBuilder();
            foreach (var para in body.Elements<DocumentFormat.OpenXml.Wordprocessing.Paragraph>())
                sb.AppendLine(para.InnerText);
            return sb.ToString();
        }

        private string ExtractFromPdf(IFormFile file)
        {
            using var stream    = file.OpenReadStream();
            using var pdfReader = new iText.Kernel.Pdf.PdfReader(stream);
            using var pdfDoc    = new iText.Kernel.Pdf.PdfDocument(pdfReader);
            var sb = new StringBuilder();
            for (int i = 1; i <= pdfDoc.GetNumberOfPages(); i++)
                sb.AppendLine(iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(pdfDoc.GetPage(i)));
            return sb.ToString();
        }

        private string ExtractFromPptx(IFormFile file)
        {
            using var stream  = file.OpenReadStream();
            using var pptDoc  = DocumentFormat.OpenXml.Packaging.PresentationDocument.Open(stream, false);
            var presentationPart = pptDoc.PresentationPart;
            if (presentationPart == null) return string.Empty;
            var sb = new StringBuilder();
            int slideNum = 1;
            foreach (var slidePart in presentationPart.SlideParts)
            {
                sb.AppendLine($"--- Slide {slideNum++} ---");
                foreach (var para in slidePart.Slide.Descendants<DocumentFormat.OpenXml.Drawing.Paragraph>())
                    sb.AppendLine(para.InnerText);
            }
            return sb.ToString();
        }
    }
}
