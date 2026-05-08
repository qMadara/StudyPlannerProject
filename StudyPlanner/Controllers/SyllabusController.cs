using Microsoft.AspNetCore.Mvc;
using StudyPlanner.Data;
using StudyPlanner.Models;
using StudyPlanner.Services;
using System.Linq;
using System.Text;

namespace StudyPlanner.Controllers
{
    public class SyllabusController : AppController
    {
        private readonly ApplicationDbContext _context;
        private readonly IAIService _aiService;

        public SyllabusController(ApplicationDbContext context, IAIService aiService)
        {
            _context = context;
            _aiService = aiService;
        }

        public IActionResult Index()
        {
            var syllabi = _context.Syllabi.Where(s => s.UserId == CurrentUserId).ToList();
            return View(syllabi);
        }

        public IActionResult Create()
        {
            ViewBag.Modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Create(Syllabus syllabus, IFormFile? syllabusFile)
        {
            // If a file was uploaded, extract text from it
            if (syllabusFile != null && syllabusFile.Length > 0)
            {
                var extractedText = await ExtractTextFromFile(syllabusFile);
                if (!string.IsNullOrWhiteSpace(extractedText))
                {
                    syllabus.RawText = extractedText;
                    // Remove any model state errors for RawText since we now have content
                    ModelState.Remove("RawText");
                }
                else
                {
                    ModelState.AddModelError("", "Could not extract text from the uploaded file. Please try a different file or paste the text directly.");
                }
            }

            if (ModelState.IsValid)
            {
                syllabus.UserId = CurrentUserId;
                syllabus.UploadDate = DateTime.Now;

                _context.Syllabi.Add(syllabus);
                _context.SaveChanges();

                // AI: Parse syllabus into topics
                var parsedTopics = await _aiService.ParseSyllabusAsync(syllabus.RawText);

                int order = 0;
                foreach (var t in parsedTopics)
                {
                    var topic = new SyllabusTopic
                    {
                        SyllabusId = syllabus.SyllabusId,
                        OrderIndex = order++,
                        TopicTitle = t.Title,
                        TopicContent = t.Content,
                        EstimatedHours = t.EstimatedHours,
                        IsCompleted = false
                    };
                    _context.SyllabusTopics.Add(topic);
                }
                _context.SaveChanges();

                return RedirectToAction("Topics", new { id = syllabus.SyllabusId });
            }

            ViewBag.Modules = _context.Modules.Where(m => m.UserId == CurrentUserId).ToList();
            return View(syllabus);
        }

        public IActionResult Topics(int id)
        {
            var syllabus = _context.Syllabi.FirstOrDefault(s => s.SyllabusId == id && s.UserId == CurrentUserId);
            if (syllabus == null) return NotFound();

            var topics = _context.SyllabusTopics
                .Where(t => t.SyllabusId == id)
                .OrderBy(t => t.OrderIndex)
                .ToList();

            var module = _context.Modules.FirstOrDefault(m => m.ModuleId == syllabus.ModuleId);

            ViewBag.Syllabus = syllabus;
            ViewBag.ModuleName = module?.ModuleName ?? "Module " + syllabus.ModuleId;
            return View(topics);
        }

        private async Task<string> ExtractTextFromFile(IFormFile file)
        {
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();

            try
            {
                switch (extension)
                {
                    case ".txt":
                        return await ExtractFromTxt(file);

                    case ".docx":
                        return ExtractFromDocx(file);

                    case ".pdf":
                        return ExtractFromPdf(file);

                    case ".pptx":
                        return ExtractFromPptx(file);

                    default:
                        return string.Empty;
                }
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private async Task<string> ExtractFromTxt(IFormFile file)
        {
            using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8);
            return await reader.ReadToEndAsync();
        }

        private string ExtractFromDocx(IFormFile file)
        {
            using var stream = file.OpenReadStream();
            using var doc = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(stream, false);

            var body = doc.MainDocumentPart?.Document?.Body;
            if (body == null) return string.Empty;

            var sb = new StringBuilder();
            foreach (var paragraph in body.Elements<DocumentFormat.OpenXml.Wordprocessing.Paragraph>())
            {
                var text = paragraph.InnerText;
                if (!string.IsNullOrWhiteSpace(text))
                {
                    sb.AppendLine(text);
                }
            }
            return sb.ToString();
        }

        private string ExtractFromPdf(IFormFile file)
        {
            using var stream = file.OpenReadStream();
            using var pdfReader = new iText.Kernel.Pdf.PdfReader(stream);
            using var pdfDoc = new iText.Kernel.Pdf.PdfDocument(pdfReader);

            var sb = new StringBuilder();
            for (int i = 1; i <= pdfDoc.GetNumberOfPages(); i++)
            {
                var page = pdfDoc.GetPage(i);
                var text = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(page);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    sb.AppendLine(text);
                }
            }
            return sb.ToString();
        }

        private string ExtractFromPptx(IFormFile file)
        {
            using var stream = file.OpenReadStream();
            using var pptDoc = DocumentFormat.OpenXml.Packaging.PresentationDocument.Open(stream, false);

            var presentationPart = pptDoc.PresentationPart;
            if (presentationPart == null) return string.Empty;

            var sb = new StringBuilder();
            int slideNumber = 1;

            foreach (var slidePart in presentationPart.SlideParts)
            {
                sb.AppendLine($"--- Slide {slideNumber} ---");

                var slide = slidePart.Slide;
                if (slide != null)
                {
                    // Extract all paragraphs to preserve layout/words better than individual text runs
                    var paragraphs = slide.Descendants<DocumentFormat.OpenXml.Drawing.Paragraph>();
                    foreach (var para in paragraphs)
                    {
                        var text = para.InnerText;
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            sb.AppendLine(text);
                        }
                    }
                }
                sb.AppendLine();
                slideNumber++;
            }
            return sb.ToString();
        }
    }
}