using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PipingAgent.Core.Pid;
using UglyToad.PdfPig;

namespace PipingAgent.Hosting
{
    public sealed class PidRenderedTile
    {
        public string Label { get; set; } = string.Empty;

        public string ImagePath { get; set; } = string.Empty;

        public double X0 { get; set; }

        public double Y0 { get; set; }

        public double X1 { get; set; } = 1.0;

        public double Y1 { get; set; } = 1.0;
    }

    public sealed class PidRenderedPage
    {
        public int PageNumber { get; set; }

        public string FullImagePath { get; set; } = string.Empty;

        public string OcrText { get; set; } = string.Empty;

        public List<PidRenderedTile> Tiles { get; } = new List<PidRenderedTile>();
    }

    public sealed class PidRenderBundle
    {
        public string FilePath { get; set; } = string.Empty;

        public string? LegendImagePath { get; set; }

        public List<PidRenderedPage> Pages { get; } = new List<PidRenderedPage>();
    }

    /// <summary>
    /// Dịch vụ đọc phân loại trang PDF P&amp;ID bằng PdfPig và gọi tools/pdf_ocr.py render PNG / lưới 2×2 / RapidOCR.
    /// </summary>
    public static class PidPdfService
    {
        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".webp"
        };

        public static List<PidPagePlan> InspectSourceFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("Không tìm thấy tệp P&ID.", filePath);

            var ext = Path.GetExtension(filePath);
            var fileName = Path.GetFileName(filePath);

            if (ImageExtensions.Contains(ext))
            {
                return new List<PidPagePlan>
                {
                    new PidPagePlan
                    {
                        FilePath = filePath,
                        FileName = fileName,
                        PageNumber = 1,
                        Category = PidDocumentCategory.Image,
                        Selected = true,
                        RequiresOcr = false,
                        SuggestedReason = "Tệp ảnh P&ID trực tiếp",
                    }
                };
            }

            if (!string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Định dạng '{ext}' chưa được hỗ trợ. Hãy chọn tệp .pdf hoặc ảnh (.png/.jpg).");

            var plans = new List<PidPagePlan>();
            using var doc = PdfDocument.Open(filePath);
            var total = doc.NumberOfPages;
            for (var p = 1; p <= total; p++)
            {
                var page = doc.GetPage(p);
                var text = page.Text ?? string.Empty;
                plans.Add(PidMtoEngine.TriagePage(filePath, fileName, p, total, text, page.Width, page.Height));
            }
            return plans;
        }

        public static PidRenderBundle RenderPagesForVision(
            string filePath,
            IReadOnlyList<PidPagePlan> selectedPages,
            PidScanMode mode,
            string workDir,
            int? legendPageNumber = null,
            string? pluginDirectory = null)
        {
            var bundle = new PidRenderBundle { FilePath = filePath };
            if (selectedPages == null || selectedPages.Count == 0) return bundle;

            var ext = Path.GetExtension(filePath);
            if (ImageExtensions.Contains(ext))
            {
                var rp = new PidRenderedPage { PageNumber = 1, FullImagePath = filePath };
                rp.Tiles.Add(new PidRenderedTile { Label = "FULL", ImagePath = filePath, X0 = 0, Y0 = 0, X1 = 1, Y1 = 1 });
                bundle.Pages.Add(rp);
                return bundle;
            }

            var script = ResolveOcrScript(pluginDirectory);
            if (script == null)
                throw new FileNotFoundException("Không tìm thấy tools\\pdf_ocr.py để render trang PDF P&ID.");

            Directory.CreateDirectory(workDir);
            var manifestPath = Path.Combine(workDir, "pid_manifest.json");
            var pagesArg = string.Join(",", selectedPages.Select(p => p.PageNumber));
            var ocrPagesArg = string.Join(",", selectedPages.Where(p => p.RequiresOcr).Select(p => p.PageNumber));
            var tilesMode = mode == PidScanMode.HighAccuracyTiles ? "2x2" : "full";
            var scale = mode == PidScanMode.HighAccuracyTiles ? "2.8" : "2.0";

            var args = new StringBuilder();
            args.Append($"\"{script}\" --render-pid \"{filePath}\" \"{manifestPath}\" \"{workDir}\" --pages \"{pagesArg}\" --scale {scale} --tiles {tilesMode}");
            if (!string.IsNullOrEmpty(ocrPagesArg)) args.Append($" --ocr-pages \"{ocrPagesArg}\"");
            if (legendPageNumber.HasValue && legendPageNumber.Value > 0) args.Append($" --legend-page {legendPageNumber.Value}");

            var (ok, stderr) = RunPython(args.ToString(), Path.GetDirectoryName(script)!);
            if (!ok || !File.Exists(manifestPath))
                throw new InvalidOperationException($"Lỗi render PDF P&ID ({script}): {stderr}".Trim());

            using var jsonDoc = JsonDocument.Parse(File.ReadAllText(manifestPath, Encoding.UTF8));
            var root = jsonDoc.RootElement;
            if (root.TryGetProperty("legend_image", out var legEl) && legEl.ValueKind == JsonValueKind.String)
                bundle.LegendImagePath = legEl.GetString();

            if (root.TryGetProperty("pages", out var pagesEl) && pagesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var pEl in pagesEl.EnumerateArray())
                {
                    var rp = new PidRenderedPage
                    {
                        PageNumber = pEl.TryGetProperty("page_number", out var pn) ? pn.GetInt32() : 1,
                        FullImagePath = pEl.TryGetProperty("full_image", out var fi) ? fi.GetString() ?? string.Empty : string.Empty,
                        OcrText = pEl.TryGetProperty("ocr_text", out var ot) ? ot.GetString() ?? string.Empty : string.Empty,
                    };
                    if (pEl.TryGetProperty("tiles", out var tilesEl) && tilesEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var tEl in tilesEl.EnumerateArray())
                        {
                            rp.Tiles.Add(new PidRenderedTile
                            {
                                Label = tEl.TryGetProperty("label", out var lb) ? lb.GetString() ?? string.Empty : string.Empty,
                                ImagePath = tEl.TryGetProperty("image_path", out var ip) ? ip.GetString() ?? string.Empty : string.Empty,
                                X0 = tEl.TryGetProperty("x0", out var x0) ? x0.GetDouble() : 0,
                                Y0 = tEl.TryGetProperty("y0", out var y0) ? y0.GetDouble() : 0,
                                X1 = tEl.TryGetProperty("x1", out var x1) ? x1.GetDouble() : 1,
                                Y1 = tEl.TryGetProperty("y1", out var y1) ? y1.GetDouble() : 1,
                            });
                        }
                    }
                    bundle.Pages.Add(rp);
                }
            }

            return bundle;
        }

        private static string? ResolveOcrScript(string? pluginDirectory)
        {
            var roots = new[] { pluginDirectory, AppContext.BaseDirectory, Directory.GetCurrentDirectory() }
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var root in roots)
            {
                var direct = Path.Combine(root!, "tools", "pdf_ocr.py");
                if (File.Exists(direct)) return direct;

                var dir = new DirectoryInfo(root!);
                for (var i = 0; i < 6 && dir != null; i++, dir = dir.Parent)
                {
                    var cand = Path.Combine(dir.FullName, "tools", "pdf_ocr.py");
                    if (File.Exists(cand)) return cand;
                }
            }
            return null;
        }

        private static (bool Ok, string Stderr) RunPython(string arguments, string scriptDir)
        {
            var candidates = new List<string>();
            var repoRoot = Path.GetDirectoryName(scriptDir);
            if (!string.IsNullOrEmpty(repoRoot))
            {
                var venvPy = Path.Combine(repoRoot!, ".venv", "Scripts", "python.exe");
                if (File.Exists(venvPy)) candidates.Add(venvPy);
            }
            candidates.Add("python");
            candidates.Add("py");

            var errors = new List<string>();
            foreach (var exe in candidates)
            {
                try
                {
                    using var proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = exe,
                        Arguments = arguments,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8,
                    });
                    if (proc == null) continue;
                    var stdout = proc.StandardOutput.ReadToEnd();
                    var stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(180_000);
                    if (proc.ExitCode == 0) return (true, string.Empty);
                    errors.Add($"{exe}: {stderr} {stdout}".Trim());
                }
                catch (Exception ex)
                {
                    errors.Add($"{exe}: {ex.Message}");
                }
            }
            return (false, string.Join(" | ", errors));
        }
    }
}
