using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PipingAgent.Core.Ir.Json;
using PipingAgent.Core.Pid;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace PipingAgent.Hosting
{
    /// <summary>
    /// Xuất báo cáo MTO P&amp;ID ra Excel (.xlsx nhiều sheet), PDF bảng biểu tiếng Việt (.pdf) và lưu/nạp phiên (.pid-mto.json).
    /// </summary>
    public static class PidReportExporter
    {
        private static readonly JsonSerializerOptions SessionJsonOptions = IrJson.CreateOptions(indented: true);

        public static void SaveSession(PidScanSession session, string outputPath)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(outputPath, JsonSerializer.Serialize(session, SessionJsonOptions), new UTF8Encoding(false));
        }

        public static PidScanSession LoadSession(string filePath)
        {
            if (!File.Exists(filePath)) throw new FileNotFoundException("Không tìm thấy tệp phiên P&ID.", filePath);
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            return JsonSerializer.Deserialize<PidScanSession>(json, SessionJsonOptions)
                ?? throw new InvalidDataException("Tệp phiên P&ID không hợp lệ.");
        }

        public static void ExportXlsx(
            PidScanSession session,
            IReadOnlyList<PidSummaryRow> summary,
            IReadOnlyList<PidExtractedItem> items,
            string outputPath)
        {
            var summarySheet = new OpenXmlSheetData { Name = "TongHop_MTO" };
            summarySheet.Rows.Add(new[] { "BẢNG TỔNG HỢP VẬT TƯ P&ID (MTO SUMMARY)" });
            summarySheet.Rows.Add(new[] { "Dự án / Tiêu đề", session.ProjectTitle ?? string.Empty, "Ngày xuất", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) });
            summarySheet.Rows.Add(new[] { "Tệp nguồn", string.Join("; ", session.SourceFiles.Select(Path.GetFileName)), "Tổng số lượng", summary.Sum(s => s.TotalQuantity).ToString(CultureInfo.InvariantCulture) });
            summarySheet.Rows.Add(Array.Empty<string>());
            summarySheet.Rows.Add(new[] { "STT", "Nhóm", "Loại đối tượng", "Cỡ (Size)", "DN (mm)", "Piping Spec", "Rating", "Số lượng", "Tag tiêu biểu" });

            for (var i = 0; i < summary.Count; i++)
            {
                var s = summary[i];
                summarySheet.Rows.Add(new[]
                {
                    (i + 1).ToString(CultureInfo.InvariantCulture),
                    FormatCategory(s.Category),
                    s.Type,
                    s.SizeText,
                    s.Dn?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    s.PipingSpec,
                    s.Rating,
                    s.TotalQuantity.ToString(CultureInfo.InvariantCulture),
                    s.TagsPreview,
                });
            }

            var detailSheet = new OpenXmlSheetData { Name = "ChiTiet_ThietBi" };
            detailSheet.Rows.Add(new[] { "DANH SÁCH CHI TIẾT HẠNG MỤC P&ID" });
            detailSheet.Rows.Add(new[] { "STT", "Nhóm", "Loại", "Tag", "Size", "DN (mm)", "Line Number", "Piping Spec", "Rating", "Kiểu nối", "Số lượng", "Scope / Status", "Tệp", "Trang", "Độ tin cậy", "Ghi chú" });

            for (var i = 0; i < items.Count; i++)
            {
                var x = items[i];
                detailSheet.Rows.Add(new[]
                {
                    (i + 1).ToString(CultureInfo.InvariantCulture),
                    FormatCategory(x.Category),
                    x.Type,
                    x.Tag,
                    x.SizeText,
                    x.Dn?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    x.LineNumber,
                    x.PipingSpec,
                    x.Rating,
                    x.EndConnection,
                    x.Quantity.ToString(CultureInfo.InvariantCulture),
                    x.ScopeStatus.ToString(),
                    x.SourceFile,
                    x.PageNumber.ToString(CultureInfo.InvariantCulture),
                    x.Confidence.ToString("0.00", CultureInfo.InvariantCulture),
                    x.Notes,
                });
            }

            OpenXmlWorkbookWriter.WriteWorkbook(outputPath, new[] { summarySheet, detailSheet });
        }

        public static void ExportPdf(
            PidScanSession session,
            IReadOnlyList<PidSummaryRow> summary,
            IReadOnlyList<PidExtractedItem> items,
            string outputPath)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var builder = new PdfDocumentBuilder();
            var (regular, bold, supportsUnicode) = LoadFonts(builder);

            string Txt(string? s) => supportsUnicode ? (s ?? string.Empty) : StripNonAscii(s ?? string.Empty);

            const double pageH = 595.28; // A4 Landscape height
            const double margin = 32;
            const double rowH = 18;
            const double headerH = 22;

            var pages = new List<PdfPageBuilder>();
            var page = builder.AddPage(PageSize.A4, isPortrait: false);
            pages.Add(page);
            var y = pageH - margin;

            void NewPage()
            {
                page = builder.AddPage(PageSize.A4, isPortrait: false);
                pages.Add(page);
                y = pageH - margin;
            }

            // Tiêu đề báo cáo
            page.SetTextAndFillColor(15, 23, 42);
            page.AddText(Txt("BÁO CÁO THỐNG KÊ VẬT TƯ P&ID (MTO)"), 15, new PdfPoint(margin, y - 14), bold);
            y -= 24;
            page.SetTextAndFillColor(71, 85, 105);
            var meta1 = $"Dự án / Tiêu đề: {(string.IsNullOrWhiteSpace(session.ProjectTitle) ? "-" : session.ProjectTitle)}   |   Ngày xuất: {DateTime.Now:yyyy-MM-dd HH:mm}";
            var meta2 = $"Tệp nguồn: {string.Join(", ", session.SourceFiles.Select(Path.GetFileName))}   |   Tổng số lượng: {summary.Sum(s => s.TotalQuantity)}";
            page.AddText(Txt(meta1), 9, new PdfPoint(margin, y - 10), regular);
            y -= 14;
            page.AddText(Txt(meta2), 9, new PdfPoint(margin, y - 10), regular);
            y -= 20;

            void DrawTable(string title, (string Header, double Width)[] cols, IReadOnlyList<string[]> rows)
            {
                if (y - 60 < margin + 24) NewPage();
                page.SetTextAndFillColor(30, 64, 175);
                page.AddText(Txt(title), 11, new PdfPoint(margin, y - 12), bold);
                y -= 18;

                void DrawHeader()
                {
                    var totalW = cols.Sum(c => c.Width);
                    page.SetTextAndFillColor(241, 245, 249);
                    page.DrawRectangle(new PdfPoint(margin, y - headerH), totalW, headerH, 0.5, fill: true);
                    page.SetStrokeColor(148, 163, 184);
                    page.DrawRectangle(new PdfPoint(margin, y - headerH), totalW, headerH, 0.5, fill: false);

                    var cx = margin;
                    page.SetTextAndFillColor(15, 23, 42);
                    foreach (var col in cols)
                    {
                        page.AddText(Txt(col.Header), 8.5, new PdfPoint(cx + 4, y - 14), bold);
                        cx += col.Width;
                        page.DrawLine(new PdfPoint(cx, y), new PdfPoint(cx, y - headerH), 0.4);
                    }
                    y -= headerH;
                }

                DrawHeader();

                var totalTableW = cols.Sum(c => c.Width);
                foreach (var r in rows)
                {
                    if (y - rowH < margin + 22)
                    {
                        NewPage();
                        DrawHeader();
                    }

                    page.SetStrokeColor(203, 213, 225);
                    page.DrawRectangle(new PdfPoint(margin, y - rowH), totalTableW, rowH, 0.35, fill: false);

                    var cx = margin;
                    page.SetTextAndFillColor(30, 41, 59);
                    for (var c = 0; c < cols.Length; c++)
                    {
                        var val = c < r.Length ? (r[c] ?? string.Empty) : string.Empty;
                        var maxChars = Math.Max(4, (int)(cols[c].Width / 4.8));
                        if (val.Length > maxChars) val = val.Substring(0, maxChars - 1) + "…";
                        page.AddText(Txt(val), 8, new PdfPoint(cx + 4, y - 12.5), regular);
                        cx += cols[c].Width;
                        page.DrawLine(new PdfPoint(cx, y), new PdfPoint(cx, y - rowH), 0.3);
                    }
                    y -= rowH;
                }

                y -= 18;
            }

            var sumCols = new (string, double)[]
            {
                ("#", 28),
                ("Nhóm", 95),
                ("Loại đối tượng", 135),
                ("Cỡ", 55),
                ("DN", 42),
                ("Spec", 78),
                ("Rating", 62),
                ("SL", 38),
                ("Tag tiêu biểu", 244),
            };
            var sumRows = summary.Select((s, idx) => new[]
            {
                (idx + 1).ToString(CultureInfo.InvariantCulture),
                FormatCategory(s.Category),
                s.Type,
                s.SizeText,
                s.Dn?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                s.PipingSpec,
                s.Rating,
                s.TotalQuantity.ToString(CultureInfo.InvariantCulture),
                s.TagsPreview,
            }).ToList();
            DrawTable($"1. Bảng Tổng hợp Số lượng theo Loại & Quy cách ({summary.Count} nhóm)", sumCols, sumRows);

            var detCols = new (string, double)[]
            {
                ("#", 26),
                ("Nhóm", 78),
                ("Loại", 102),
                ("Tag", 72),
                ("Cỡ", 44),
                ("Line Number", 112),
                ("Spec", 62),
                ("Rating", 48),
                ("SL", 26),
                ("Scope", 56),
                ("Trang", 36),
                ("Ghi chú", 115),
            };
            var detRows = items.Select((x, idx) => new[]
            {
                (idx + 1).ToString(CultureInfo.InvariantCulture),
                FormatCategory(x.Category),
                x.Type,
                x.Tag,
                x.SizeText,
                x.LineNumber,
                x.PipingSpec,
                x.Rating,
                x.Quantity.ToString(CultureInfo.InvariantCulture),
                x.ScopeStatus.ToString(),
                x.PageNumber.ToString(CultureInfo.InvariantCulture),
                x.Notes,
            }).ToList();
            DrawTable($"2. Danh sách Chi tiết Hạng mục ({items.Count} dòng)", detCols, detRows);

            for (var i = 0; i < pages.Count; i++)
            {
                pages[i].SetTextAndFillColor(100, 116, 139);
                pages[i].AddText(Txt($"Piping Agent P&ID MTO   |   Trang {i + 1} / {pages.Count}"), 8, new PdfPoint(margin, 14), regular);
            }

            File.WriteAllBytes(outputPath, builder.Build());
        }

        private static string FormatCategory(PidItemCategory cat) => cat switch
        {
            PidItemCategory.Valve => "Valve",
            PidItemCategory.InlineComponent => "Inline Component",
            PidItemCategory.Instrument => "Instrument",
            _ => cat.ToString(),
        };

        private static (PdfDocumentBuilder.AddedFont Regular, PdfDocumentBuilder.AddedFont Bold, bool SupportsUnicode) LoadFonts(PdfDocumentBuilder builder)
        {
            var fontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var regPath = new[] { "arial.ttf", "segoeui.ttf", "tahoma.ttf", "calibri.ttf" }
                .Select(f => Path.Combine(fontsDir, f))
                .FirstOrDefault(File.Exists);
            var boldPath = new[] { "arialbd.ttf", "segoeuib.ttf", "tahomabd.ttf", "calibrib.ttf" }
                .Select(f => Path.Combine(fontsDir, f))
                .FirstOrDefault(File.Exists);

            if (regPath != null)
            {
                try
                {
                    var regBytes = File.ReadAllBytes(regPath);
                    if (builder.CanUseTrueTypeFont(regBytes, out _))
                    {
                        var regFont = builder.AddTrueTypeFont(regBytes);
                        var boldFont = regFont;
                        if (boldPath != null)
                        {
                            var boldBytes = File.ReadAllBytes(boldPath);
                            if (builder.CanUseTrueTypeFont(boldBytes, out _))
                                boldFont = builder.AddTrueTypeFont(boldBytes);
                        }
                        return (regFont, boldFont, true);
                    }
                }
                catch
                {
                    // Fallback về font chuẩn bên dưới
                }
            }

            return (builder.AddStandard14Font(Standard14Font.Helvetica), builder.AddStandard14Font(Standard14Font.HelveticaBold), false);
        }

        private static string StripNonAscii(string s)
        {
            var norm = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(norm.Length);
            foreach (var ch in norm)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                {
                    var mapped = ch == 'đ' ? 'd' : (ch == 'Đ' ? 'D' : ch);
                    sb.Append(mapped <= 127 ? mapped : '?');
                }
            }
            return sb.ToString();
        }
    }
}
