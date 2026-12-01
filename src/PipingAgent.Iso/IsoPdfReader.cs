using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Graphics;

namespace PipingAgent.Iso
{
    /// <summary>
    /// Đọc một trang PDF vector thành đối tượng nguồn, I1. Đơn vị là điểm PDF, trục Y hướng lên như hệ toạ độ PDF.
    /// Đường thành <see cref="SourceKind.Line"/> có <see cref="SourceEntity.LineWidth"/>; chữ thành <see cref="SourceKind.Text"/>
    /// có vị trí, chiều cao và góc xoay theo hướng viết. Không đổi tỉ lệ: isometric không vẽ đúng tỉ lệ, kích thước ghi mới là số thật.
    /// </summary>
    public static class IsoPdfReader
    {
        public sealed class Page
        {
            public int Number { get; set; }

            public double Width { get; set; }

            public double Height { get; set; }

            public string? OcrFailureMessage { get; set; }

            public List<SourceEntity> Entities { get; } = new List<SourceEntity>();
        }

        public static List<Page> Read(string path) => Read(path, allowAutoOcr: true);

        public static List<Page> Read(string path, bool allowAutoOcr)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Không thấy tệp PDF.", path);
            List<Page> pages;
            using (var stream = File.OpenRead(path))
            {
                pages = Read(stream);
            }

            var ocrPath = Path.ChangeExtension(path, ".ocr.json");
            if (File.Exists(ocrPath) && pages.Count > 0)
            {
                LoadOcrEntities(pages[0], ocrPath);
            }
            else if (allowAutoOcr && pages.Count > 0 && ShouldAutoOcr(pages[0]))
            {
                TryAutoOcr(pages[0], path, ocrPath);
            }

            return pages;
        }

        private static bool ShouldAutoOcr(Page page)
        {
            if (page.Entities.Count < 500) return false;
            var textEntities = page.Entities.Where(e => e.Kind == SourceKind.Text && !string.IsNullOrWhiteSpace(e.Text)).ToList();
            if (textEntities.Count < 150) return true;

            // Nếu trong luồng font text thiếu hoàn toàn bảng vật tư (BILL OF MATERIALS / CUT PIECE / MATERIALS),
            // chứng tỏ các ghi chú kỹ thuật, bảng cắt ống và BOM được vẽ bằng nét vector SHX -> bắt buộc chạy RapidOCR.
            var hasBomOrCutPiece = textEntities.Any(t =>
                System.Text.RegularExpressions.Regex.IsMatch(t.Text!.Trim(), @"\b(BILL\s+OF\s+MATERIALS|CUT\s+PIECE|MATERIALS|PIPING\s+ISOMETRIC)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            if (!hasBomOrCutPiece) return true;

            // Nếu có nhiều ký tự tiêu đề nhưng không có bất kỳ con số kích thước đường ống nào trong luồng text font
            var hasDimensionNumbers = textEntities.Any(t => System.Text.RegularExpressions.Regex.IsMatch(t.Text!.Trim(), @"^\+?\d{2,5}$"));
            return !hasDimensionNumbers;
        }

        private static void TryAutoOcr(Page page, string pdfPath, string ocrPath)
        {
            try
            {
                var scriptPath = FindOcrScriptPath(pdfPath);
                if (scriptPath == null || !File.Exists(scriptPath))
                {
                    page.OcrFailureMessage = "Không tìm thấy bộ công cụ OCR (tools\\pdf_ocr.py) cạnh plug-in hoặc trong thư mục dự án.";
                    return;
                }

                var repoRoot = FindRepoRoot(pdfPath) ?? FindRepoRoot(AppContext.BaseDirectory);
                var pythonCandidates = new List<string>();
                if (repoRoot != null)
                {
                    var venvDir = Path.Combine(repoRoot, ".venv");
                    var venvPy = Path.Combine(venvDir, "Scripts", "python.exe");
                    var hasFastRenderer = Directory.Exists(Path.Combine(venvDir, "Lib", "site-packages", "pypdfium2"));
                    // Ưu tiên Python hệ thống nếu .venv thiếu pypdfium2 (tránh fallback pymupdf chạy chậm >120s).
                    if (File.Exists(venvPy) && hasFastRenderer) pythonCandidates.Add(venvPy);
                }
                pythonCandidates.Add("python");
                pythonCandidates.Add(@"C:\Python314\python.exe");
                pythonCandidates.Add(@"C:\Python313\python.exe");
                if (repoRoot != null)
                {
                    var venvPy = Path.Combine(repoRoot, ".venv", "Scripts", "python.exe");
                    if (File.Exists(venvPy)) pythonCandidates.Add(venvPy);
                }

                string? lastError = null;
                foreach (var py in pythonCandidates.Distinct())
                {
                    try
                    {
                        var psi = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = py,
                            Arguments = $"\"{scriptPath}\" \"{pdfPath}\" \"{ocrPath}\"",
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            RedirectStandardError = true,
                            RedirectStandardOutput = true
                        };

                        using (var proc = System.Diagnostics.Process.Start(psi))
                        {
                            if (proc == null) continue;
                            var stderrTask = proc.StandardError.ReadToEndAsync();
                            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
                            if (!proc.WaitForExit(240000))
                            {
                                try { proc.Kill(); } catch { }
                                lastError = $"OCR quá thời gian (240s) với {Path.GetFileName(py)}";
                                continue;
                            }

                            var exitOk = proc.ExitCode == 0 && File.Exists(ocrPath);
                            if (exitOk)
                            {
                                LoadOcrEntities(page, ocrPath);
                                page.OcrFailureMessage = null;
                                return;
                            }

                            var err = stderrTask.GetAwaiter().GetResult();
                            var outMsg = stdoutTask.GetAwaiter().GetResult();
                            lastError = $"Exit {proc.ExitCode}: {(string.IsNullOrWhiteSpace(err) ? outMsg : err).Trim()}";
                        }
                    }
                    catch (Exception exCandidate)
                    {
                        lastError = exCandidate.Message;
                    }
                }

                page.OcrFailureMessage = string.IsNullOrWhiteSpace(lastError)
                    ? "Không chạy được RapidOCR trên bản vẽ scan/SHX."
                    : $"Không chạy được OCR ({lastError})";
            }
            catch (Exception ex)
            {
                page.OcrFailureMessage = $"Lỗi chạy OCR: {ex.Message}";
            }
        }

        private static string? FindOcrScriptPath(string pdfPath)
        {
            var probeDirs = new List<string?>
            {
                AppContext.BaseDirectory,
                AppDomain.CurrentDomain.BaseDirectory,
                Path.GetDirectoryName(typeof(IsoPdfReader).Assembly.Location),
            };
            foreach (var dir in probeDirs)
            {
                if (string.IsNullOrEmpty(dir)) continue;
                var candidate = Path.Combine(dir, "tools", "pdf_ocr.py");
                if (File.Exists(candidate)) return candidate;
                var up = FindRepoRoot(Path.Combine(dir, "probe"));
                if (up != null)
                {
                    var repoCandidate = Path.Combine(up, "tools", "pdf_ocr.py");
                    if (File.Exists(repoCandidate)) return repoCandidate;
                }
            }
            var pdfRepo = FindRepoRoot(pdfPath);
            return pdfRepo != null ? Path.Combine(pdfRepo, "tools", "pdf_ocr.py") : null;
        }

        private static string? FindRepoRoot(string startPath)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(startPath));
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "tools")) && File.Exists(Path.Combine(dir, "tools", "pdf_ocr.py")))
                {
                    return dir;
                }
                dir = Path.GetDirectoryName(dir);
            }
            return null;
        }

        private static void LoadOcrEntities(Page page, string ocrPath)
        {
            try
            {
                var json = File.ReadAllText(ocrPath);
                using (var doc = System.Text.Json.JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    if (root.ValueKind != System.Text.Json.JsonValueKind.Array) return;

                    var maxCx = 0.0;
                    var maxCy = 0.0;
                    foreach (var elem in root.EnumerateArray())
                    {
                        if (elem.TryGetProperty("cx", out var cxP) && cxP.GetDouble() > maxCx) maxCx = cxP.GetDouble();
                        if (elem.TryGetProperty("cy", out var cyP) && cyP.GetDouble() > maxCy) maxCy = cyP.GetDouble();
                    }

                    var isPixel = maxCx > page.Width || maxCy > page.Height;
                    var refW = maxCx > 4000 ? 4963.0 : (maxCx > 0 ? maxCx * 1.05 : page.Width);
                    var refH = maxCy > 3000 ? 3509.0 : (maxCy > 0 ? maxCy * 1.05 : page.Height);
                    var scaleX = isPixel ? (page.Width / refW) : 1.0;
                    var scaleY = isPixel ? (page.Height / refH) : 1.0;

                    var n = page.Entities.Count;
                    foreach (var elem in root.EnumerateArray())
                    {
                        var rawText = elem.TryGetProperty("text", out var tp) ? tp.GetString() : null;
                        if (string.IsNullOrWhiteSpace(rawText)) continue;
                        var text = rawText!.Normalize(System.Text.NormalizationForm.FormKC);

                        double x = 0.0, y = 0.0, w = 10.0, h = 7.0;

                        if (elem.TryGetProperty("box", out var boxP) && boxP.ValueKind == System.Text.Json.JsonValueKind.Array && boxP.GetArrayLength() >= 4)
                        {
                            var p0 = boxP[0];
                            var p1 = boxP[1];
                            var p2 = boxP[2];
                            var x0 = p0[0].GetDouble();
                            var y0 = p0[1].GetDouble();
                            var x1 = p1[0].GetDouble();
                            var y2 = p2[1].GetDouble();

                            if (isPixel)
                            {
                                w = Math.Max(5.0, (x1 - x0) * scaleX);
                                h = Math.Max(5.0, (y2 - y0) * scaleY);
                                x = x0 * scaleX;
                                y = page.Height - (y2 * scaleY);
                            }
                            else
                            {
                                w = Math.Max(5.0, x1 - x0);
                                h = Math.Max(5.0, y2 - y0);
                                x = x0;
                                y = y0;
                            }
                        }
                        else if (elem.TryGetProperty("cx", out var cxProp) && elem.TryGetProperty("cy", out var cyProp))
                        {
                            var cx = cxProp.GetDouble();
                            var cy = cyProp.GetDouble();
                            w = elem.TryGetProperty("width", out var wp) ? wp.GetDouble() * (isPixel ? scaleX : 1.0) : 15.0;
                            h = elem.TryGetProperty("height", out var hp) ? hp.GetDouble() * (isPixel ? scaleY : 1.0) : 8.0;

                            if (isPixel)
                            {
                                x = cx * scaleX - w * 0.5;
                                y = page.Height - (cy * scaleY) - h * 0.5;
                            }
                            else
                            {
                                x = cx - w * 0.5;
                                y = cy - h * 0.5;
                            }
                        }
                        else
                        {
                            x = elem.TryGetProperty("x", out var xp) ? xp.GetDouble() : 0.0;
                            y = elem.TryGetProperty("y", out var yp) ? yp.GetDouble() : 0.0;
                            w = elem.TryGetProperty("width", out var wp) ? wp.GetDouble() : 10.0;
                            h = elem.TryGetProperty("height", out var hp) ? hp.GetDouble() : 7.0;
                        }

                        double? rotation = null;
                        if (elem.TryGetProperty("rotation", out var rotP)) rotation = rotP.GetDouble();
                        else if (elem.TryGetProperty("rotation_deg", out var rotDegP)) rotation = rotDegP.GetDouble();
                        else if (h > w * 1.25) rotation = 90.0;

                        var handle = elem.TryGetProperty("handle", out var hp2) ? hp2.GetString() : ("OCR" + (++n).ToString("X", CultureInfo.InvariantCulture));

                        AddTextEntity(page, handle, text!, x, y, w, h, rotation);

                        var words = text!.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (words.Length > 1)
                        {
                            var charWidth = w / Math.Max(1, text.Length);
                            var currentX = x;
                            for (var wi = 0; wi < words.Length; wi++)
                            {
                                var word = words[wi];
                                var wordW = word.Length * charWidth;
                                AddTextEntity(page, handle + "_" + wi, word, currentX, y, wordW, h, rotation);
                                currentX += (word.Length + 1) * charWidth;
                            }
                        }
                    }
                }
            }
            catch
            {
                // Bỏ qua lỗi nạp OCR phụ
            }
        }

        private static void AddTextEntity(Page page, string handle, string text, double x, double y, double w, double h, double? rotation = null)
        {
            page.Entities.Add(new SourceEntity
            {
                Handle = handle,
                Kind = SourceKind.Text,
                NativeType = "PDFTEXT_OCR",
                Layer = "TEXT",
                Text = text,
                RawText = text,
                TextHeight = h,
                Center = new Point3(x + w * 0.5, y + h * 0.5, 0),
                Bounds = new Box2(new Point2(x, y), new Point2(x + w, y + h)),
                RotationDeg = rotation,
            });
        }

        public static List<Page> Read(Stream stream)
        {
            var pages = new List<Page>();
            using (var doc = PdfDocument.Open(stream))
            {
                foreach (var pdfPage in doc.GetPages())
                {
                    var page = new Page { Number = pdfPage.Number, Width = pdfPage.Width, Height = pdfPage.Height };
                    var n = 0;
                    foreach (var path in pdfPage.Paths)
                    {
                        var width = path.LineWidth;
                        void AddLine(PdfPoint from, PdfPoint to)
                        {
                            var dx = to.X - from.X;
                            var dy = to.Y - from.Y;
                            if (dx * dx + dy * dy < 0.01) return; // Bỏ qua nét vẽ có chiều dài xấp xỉ 0
                            page.Entities.Add(new SourceEntity
                            {
                                Handle = "P" + (++n).ToString("X", CultureInfo.InvariantCulture),
                                Kind = SourceKind.Line,
                                NativeType = "PDFLINE",
                                Layer = width >= 2.0 ? "THICK" : (width <= 0.01 ? "HAIR" : "THIN"),
                                LineWidth = width,
                                Points = new List<Point3> { new Point3(from.X, from.Y, 0), new Point3(to.X, to.Y, 0) },
                            });
                        }

                        foreach (var sub in path)
                        {
                            PdfPoint? current = null;
                            PdfPoint? first = null;
                            foreach (var cmd in sub.Commands)
                            {
                                switch (cmd)
                                {
                                    case PdfSubpath.Move m:
                                        current = m.Location;
                                        first = m.Location;
                                        break;
                                    case PdfSubpath.Line l:
                                        if (current.HasValue) AddLine(l.From, l.To);
                                        current = l.To;
                                        break;
                                    case PdfSubpath.BezierCurve b:
                                        if (current.HasValue) AddLine(current.Value, b.EndPoint);
                                        current = b.EndPoint;
                                        break;
                                    case PdfSubpath.Close _:
                                        // Cạnh khép của hình chữ nhật, cần để nhận ra ô số thứ tự phụ kiện.
                                        if (current.HasValue && first.HasValue && !current.Value.Equals(first.Value)) AddLine(current.Value, first.Value);
                                        break;
                                }
                            }
                        }
                    }

                    foreach (var word in pdfPage.GetWords(NearestNeighbourWordExtractor.Instance))
                    {
                        var box = word.BoundingBox;
                        var rotation = box.Rotation;
                        var letter = word.Letters.FirstOrDefault();
                        var height = letter != null ? Math.Max(letter.PointSize, 1) : box.Height;
                        var normText = word.Text?.Normalize(System.Text.NormalizationForm.FormKC) ?? string.Empty;
                        page.Entities.Add(new SourceEntity
                        {
                            Handle = "T" + (++n).ToString("X", CultureInfo.InvariantCulture),
                            Kind = SourceKind.Text,
                            NativeType = "PDFTEXT",
                            Layer = "TEXT",
                            Text = normText,
                            RawText = word.Text,
                            TextHeight = height,
                            RotationDeg = Math.Round(rotation, 1),
                            Center = new Point3(box.BottomLeft.X, box.BottomLeft.Y, 0),
                            Bounds = new Box2(new Point2(Math.Min(box.BottomLeft.X, box.TopRight.X), Math.Min(box.BottomLeft.Y, box.TopRight.Y)), new Point2(Math.Max(box.BottomLeft.X, box.TopRight.X), Math.Max(box.BottomLeft.Y, box.TopRight.Y))),
                        });
                    }

                    foreach (var e in page.Entities.Where(e => e.Bounds == null)) e.Bounds = e.ComputeBounds();
                    pages.Add(page);
                }
            }

            return pages;
        }
    }
}
