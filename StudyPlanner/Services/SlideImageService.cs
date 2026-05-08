using Docnet.Core;
using Docnet.Core.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace StudyPlanner.Services
{
    public class SlideConvertResult
    {
        public bool    Success      { get; set; }
        public int     SlideCount   { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public interface ISlideImageService
    {
        Task<SlideConvertResult> ConvertAsync(string pptxPhysicalPath, int materialId);
        string[] GetSlideImageUrls(int materialId);
        bool HasPreviews(int materialId);
        bool IsLibreOfficeAvailable();
    }

    public class SlideImageService : ISlideImageService
    {
        private readonly IWebHostEnvironment        _env;
        private readonly ILogger<SlideImageService> _logger;

        public SlideImageService(IWebHostEnvironment env, ILogger<SlideImageService> logger)
        {
            _env    = env;
            _logger = logger;
        }

        // ── Public helpers ─────────────────────────────────────────────────────

        public bool IsLibreOfficeAvailable() => FindSOffice() != null;

        public bool HasPreviews(int materialId)
        {
            var dir = PreviewDir(materialId);
            return Directory.Exists(dir) && Directory.GetFiles(dir, "slide-*.png").Length > 0;
        }

        public string[] GetSlideImageUrls(int materialId)
        {
            var dir = PreviewDir(materialId);
            if (!Directory.Exists(dir)) return [];

            return [.. Directory.GetFiles(dir, "slide-*.png")
                .OrderBy(f =>
                {
                    var m = Regex.Match(Path.GetFileNameWithoutExtension(f), @"\d+$");
                    return m.Success ? int.Parse(m.Value) : 0;
                })
                .Select(f => $"/uploads/slide-previews/{materialId}/{Path.GetFileName(f)}")];
        }

        // ── Conversion ─────────────────────────────────────────────────────────
        // Pipeline:
        //   Step 1 — LibreOffice  : PPTX  → PDF  (one page per slide, correct order)
        //   Step 2 — Docnet.Core  : PDF   → BGRA bytes  per page  (PDFium renderer)
        //   Step 3 — ImageSharp   : BGRA  → slide-N.png
        //
        // Reason for two steps: LibreOffice --convert-to png on Windows only exports
        // the FIRST slide. Converting to PDF first is reliable for any slide count.

        public async Task<SlideConvertResult> ConvertAsync(string pptxPhysicalPath, int materialId)
        {
            _logger.LogInformation("[SlideGen] ── Starting material {Id} ──", materialId);
            _logger.LogInformation("[SlideGen] Source path : {P}", pptxPhysicalPath);

            if (!File.Exists(pptxPhysicalPath))
                return Fail("Source .pptx file not found on disk.");

            var soffice = FindSOffice();
            if (soffice == null)
                return Fail("LibreOffice is not installed. Download it free from libreoffice.org and restart the app.");

            _logger.LogInformation("[SlideGen] LibreOffice  : {S}", soffice);

            var outputDir = PreviewDir(materialId);
            var tmpDir    = Path.Combine(Path.GetTempPath(), $"sp_{materialId}_{Guid.NewGuid():N}");

            try
            {
                Directory.CreateDirectory(tmpDir);
                Directory.CreateDirectory(outputDir);

                // ── Step 1: PPTX → PDF ────────────────────────────────────────
                var tmpInput = Path.Combine(tmpDir, "slide.pptx");
                File.Copy(pptxPhysicalPath, tmpInput, overwrite: true);

                _logger.LogInformation("[SlideGen] Step 1 — LibreOffice PPTX → PDF ...");

                var psi = new ProcessStartInfo
                {
                    FileName               = soffice,
                    Arguments              = $"--headless --convert-to pdf --outdir \"{tmpDir}\" \"{tmpInput}\"",
                    UseShellExecute        = false,
                    CreateNoWindow         = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError  = true
                };

                using (var proc = Process.Start(psi)!)
                {
                    // Read both streams concurrently to avoid pipe deadlocks
                    var stdoutTask = proc.StandardOutput.ReadToEndAsync();
                    var stderrTask = proc.StandardError.ReadToEndAsync();

                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                    try { await proc.WaitForExitAsync(cts.Token); }
                    catch (OperationCanceledException)
                    {
                        try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
                        return Fail("LibreOffice timed out after 120 seconds. Try a smaller file.");
                    }

                    var stdout = await stdoutTask;
                    var stderr = await stderrTask;
                    if (!string.IsNullOrWhiteSpace(stdout)) _logger.LogDebug("[SlideGen] soffice out: {O}", stdout.Trim());
                    if (!string.IsNullOrWhiteSpace(stderr))  _logger.LogWarning("[SlideGen] soffice err: {E}", stderr.Trim());
                    _logger.LogInformation("[SlideGen] LibreOffice exit code: {C}", proc.ExitCode);
                }

                var pdfPath = Path.Combine(tmpDir, "slide.pdf");
                if (!File.Exists(pdfPath))
                {
                    _logger.LogError("[SlideGen] PDF not produced. Expected: {P}", pdfPath);
                    _logger.LogError("[SlideGen] Files in tmpDir: {F}",
                        string.Join(", ", Directory.GetFiles(tmpDir).Select(Path.GetFileName)));
                    return Fail("LibreOffice did not produce a PDF. The file may be password-protected or corrupt.");
                }

                var pdfSize = new FileInfo(pdfPath).Length;
                _logger.LogInformation("[SlideGen] PDF ready: {P}  ({B:N0} bytes)", pdfPath, pdfSize);

                // ── Step 2 + 3: PDF pages → PNG images ────────────────────────
                _logger.LogInformation("[SlideGen] Step 2 — PDF pages → PNG (Docnet.Core + ImageSharp) ...");

                // PageDimensions(dimOne, dimTwo) requires dimOne ≤ dimTwo (sorted, smallest first).
                // Renders each page scaled to fit within 720×1280 px — HD quality for 16:9 slides.
                // DocLib.Instance is a process-lifetime singleton — do NOT dispose it.
                int pageCount;
                using (var docReader = DocLib.Instance.GetDocReader(pdfPath, new PageDimensions(720, 1280)))
                {
                    pageCount = docReader.GetPageCount();
                    _logger.LogInformation("[SlideGen] PDF page count: {N}", pageCount);

                    if (pageCount == 0)
                        return Fail("The PDF has no pages. The original file may be empty.");

                    // Clear any stale previews from a previous run
                    foreach (var stale in Directory.GetFiles(outputDir, "*.png"))
                        File.Delete(stale);

                    for (int i = 0; i < pageCount; i++)
                    {
                        using var pageReader = docReader.GetPageReader(i);

                        var bgra   = pageReader.GetImage();  // raw BGRA bytes from PDFium
                        var width  = pageReader.GetPageWidth();
                        var height = pageReader.GetPageHeight();

                        var destPath = Path.Combine(outputDir, $"slide-{i + 1}.png");
                        SaveBgraToPng(bgra, width, height, destPath);

                        _logger.LogInformation("[SlideGen]   slide-{N}.png  {W}×{H}", i + 1, width, height);
                    }
                }

                _logger.LogInformation("[SlideGen] ✓ Saved {N} real slide previews for material {Id}", pageCount, materialId);
                return new SlideConvertResult { Success = true, SlideCount = pageCount };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[SlideGen] Conversion failed for material {Id}", materialId);
                return Fail(ex.Message);
            }
            finally
            {
                try { Directory.Delete(tmpDir, recursive: true); } catch { /* ignore */ }
            }
        }

        // ── Private helpers ────────────────────────────────────────────────────

        // Saves Docnet raw BGRA bytes as a PNG file via ImageSharp (no native GDI+ needed)
        private static void SaveBgraToPng(byte[] bgra, int width, int height, string destPath)
        {
            using var img = Image.LoadPixelData<Bgra32>(bgra, width, height);
            img.SaveAsPng(destPath);
        }

        private string PreviewDir(int materialId) =>
            Path.Combine(_env.WebRootPath, "uploads", "slide-previews", materialId.ToString());

        private static SlideConvertResult Fail(string msg) =>
            new() { Success = false, ErrorMessage = msg };

        private static string? FindSOffice()
        {
            // Common Windows install paths
            var candidates = new[]
            {
                @"C:\Program Files\LibreOffice\program\soffice.exe",
                @"C:\Program Files (x86)\LibreOffice\program\soffice.exe",
                @"C:\Program Files\LibreOffice 7\program\soffice.exe",
                @"C:\Program Files\LibreOffice 6\program\soffice.exe",
                // Linux / macOS
                "/usr/bin/soffice",
                "/usr/bin/libreoffice",
                "/usr/local/bin/soffice",
                "/Applications/LibreOffice.app/Contents/MacOS/soffice"
            };

            foreach (var c in candidates)
                if (File.Exists(c)) return c;

            // Fallback: search PATH via `where` (Windows) / `which` (Unix)
            var finder = OperatingSystem.IsWindows() ? "where" : "which";
            foreach (var name in new[] { "soffice", "libreoffice" })
            {
                try
                {
                    using var p = Process.Start(new ProcessStartInfo
                    {
                        FileName               = finder,
                        Arguments              = name,
                        RedirectStandardOutput = true,
                        UseShellExecute        = false,
                        CreateNoWindow         = true
                    });
                    var line = p?.StandardOutput.ReadToEnd()
                        .Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault()?.Trim();
                    if (!string.IsNullOrEmpty(line) && File.Exists(line)) return line;
                }
                catch { /* ignore */ }
            }

            return null;
        }
    }
}
