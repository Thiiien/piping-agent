using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Graph;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Rules;
using PipingAgent.Core.Source;

namespace PipingAgent.Iso
{
    /// <summary>Kết quả một lần chạy trọn đường isometric sang IR: trang nguồn, đồ thị giấy, mô hình 3D và bản kiểm kê.</summary>
    public sealed class IsoPipelineResult
    {
        public string Path { get; set; } = string.Empty;

        public bool IsDwg { get; set; }

        public bool Isogen { get; set; }

        public IsoPdfReader.Page Page { get; set; } = new IsoPdfReader.Page();

        public IsoResult Analysis { get; set; } = new IsoResult();

        public PipingModel Model { get; set; } = new PipingModel();

        public GraphStats GraphStats { get; set; } = new GraphStats();

        public IsoExtraction Extraction { get; set; } = new IsoExtraction();

        /// <summary>Bộ luật chung đã chạy trên mô hình iso, vấn đề nằm trong <see cref="PipingModel.Issues"/>.</summary>
        public RuleRunResult Rules { get; set; } = new RuleRunResult();
    }

    /// <summary>Thông tin tóm tắt quét nhanh từ chữ trên bản vẽ nguồn trước khi dựng 3D.</summary>
    public sealed class IsoQuickScanSummary
    {
        public string LineTag { get; set; } = string.Empty;

        public int SheetNumber { get; set; } = 1;

        public string Summary { get; set; } = string.Empty;

        public int BomCount { get; set; }

        public bool NeedsOcr { get; set; }
    }

    /// <summary>
    /// Một đường chạy chung cho CLI và plug-in AutoCAD: đọc tờ isometric PDF, DWG hoặc DXF, dựng đồ thị giấy, suy toạ độ thật,
    /// dựng đồ thị 3D, gắn cấu kiện vào đoạn, rồi kiểm kê đối chiếu với bản vẽ. Hai nơi gọi chỉ khác cách in và nơi ghi tệp.
    /// </summary>
    public static class IsoPipeline
    {
        public static bool IsDrawingFile(string path) =>
            path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase);

        public static IsoPipelineResult Run(string path, PipeCatalog? catalog, ConventionProfile? profile = null) =>
            Run(path, catalog, profile, readBomAndCutList: true);

        public static IsoPipelineResult Run(string path, PipeCatalog? catalog, ConventionProfile? profile, bool readBomAndCutList)
        {
            var result = new IsoPipelineResult { Path = path, IsDwg = IsDrawingFile(path) };
            result.Page = result.IsDwg ? IsoDxfReader.Read(path) : IsoPdfReader.Read(path)[0];
            result.Isogen = IsoDxfReader.LooksLikeIsogen(result.Page.Entities);
            profile ??= DefaultProfile();
            var options = result.Isogen ? IsoOptions.ForIsogen() : new IsoOptions();
            options.ReadBomAndCutList = readBomAndCutList;
            options.TagPatterns = profile.TagPatterns;
            options.Catalog = catalog;
            options.Profile = profile;
            // Cùng một bảng OD với GraphBuilder, thay cho bảng chép tay trong IsoGraph.
            if (catalog != null) options.OdLookup = dn => catalog.PipeOd(profile.PipeStandard ?? "ASME-B36.10", dn) is { Found: true } od ? od.Value : (double?)null;
            var graph = new IsoGraph(options);
            result.Analysis = graph.Analyze(result.Page.Entities, result.Page.Width, result.Page.Height);
            if (!string.IsNullOrWhiteSpace(result.Page?.OcrFailureMessage))
            {
                result.Analysis.Notes.Add("Lỗi OCR: " + result.Page!.OcrFailureMessage);
            }
            var file = System.IO.Path.GetFileName(path);
            var dnFromFile = NominalSize.ExtractDn(file);
            var hasBomMainPipeDn = result.Analysis.Dn > 0 && result.Analysis.Bom.Any(b => b.Type == "pipe" && b.Dn == result.Analysis.Dn);
            if (dnFromFile.HasValue && dnFromFile.Value > 0 && !hasBomMainPipeDn &&
                (result.Analysis.Dn == 0 || (result.Analysis.Dn != dnFromFile.Value && !result.Analysis.Bom.Any(b => b.Dn == result.Analysis.Dn || b.Dn2 == result.Analysis.Dn))))
            {
                result.Analysis.Dn = dnFromFile.Value;
            }
            if (string.IsNullOrEmpty(result.Analysis.LineTag))
            {
                result.Analysis.LineTag = System.IO.Path.GetFileNameWithoutExtension(file);
            }
            result.Model = graph.ToModel(result.Analysis, file);
            if (result.Analysis.Dn > 0)
            {
                foreach (var r in result.Model.Runs)
                {
                    if (r.Dn <= 0) r.Dn = result.Analysis.Dn;
                }
                foreach (var c in result.Model.Components)
                {
                    if (c.Dn <= 0) c.Dn = result.Analysis.Dn;
                }
            }
            (result.GraphStats, result.Rules) = Complete(result.Model, catalog, profile);
            result.Extraction = IsoExtraction.Build(result.Analysis, result.Model, file);
            return result;
        }

        public static IsoPipelineResult RunEntities(IReadOnlyList<SourceEntity> entities, string name, double pageWidth, double pageHeight, PipeCatalog? catalog, ConventionProfile? profile = null)
        {
            var normalizedPage = IsoDxfReader.NormalizeCadEntities(entities);
            var result = new IsoPipelineResult
            {
                Path = name,
                IsDwg = true,
                Page = normalizedPage
            };
            result.Isogen = IsoDxfReader.LooksLikeIsogen(entities);
            profile ??= DefaultProfile();
            var options = result.Isogen ? IsoOptions.ForIsogen() : new IsoOptions();
            options.TagPatterns = profile.TagPatterns;
            options.Catalog = catalog;
            options.Profile = profile;
            if (catalog != null) options.OdLookup = dn => catalog.PipeOd(profile.PipeStandard ?? "ASME-B36.10", dn) is { Found: true } od ? od.Value : (double?)null;
            var graph = new IsoGraph(options);
            result.Analysis = graph.Analyze(normalizedPage.Entities, normalizedPage.Width, normalizedPage.Height);
            if (result.Analysis.Dn == 0)
            {
                var dnFromName = NominalSize.ExtractDn(name);
                if (dnFromName.HasValue && dnFromName.Value > 0) result.Analysis.Dn = dnFromName.Value;
            }
            if (string.IsNullOrEmpty(result.Analysis.LineTag))
            {
                result.Analysis.LineTag = System.IO.Path.GetFileNameWithoutExtension(name);
            }
            result.Model = graph.ToModel(result.Analysis, name);
            if (result.Analysis.Dn > 0)
            {
                foreach (var r in result.Model.Runs)
                {
                    if (r.Dn <= 0) r.Dn = result.Analysis.Dn;
                }
                foreach (var c in result.Model.Components)
                {
                    if (c.Dn <= 0) c.Dn = result.Analysis.Dn;
                }
            }
            (result.GraphStats, result.Rules) = Complete(result.Model, catalog, profile);
            result.Extraction = IsoExtraction.Build(result.Analysis, result.Model, name);
            return result;
        }

        public static ConventionProfile DefaultProfile() => new ConventionProfile
        {
            Id = "iso-default",
            PipeStandard = "ASME-B36.10",
            FittingStandard = "ASME-B16.9",
            // Trên tờ iso, mặt bích sát co hay tê là bố trí thật, không phải nhận diện sai như trên mặt bằng.
            Rules = { ["R-GEO-04"] = "off" },
        };

        /// <summary>Phần chung sau khi có mô hình từ một tờ hay từ nhiều tờ gộp: dựng đồ thị 3D, gắn cấu kiện, chạy bộ luật.</summary>
        public static (GraphStats Stats, RuleRunResult Rules) Complete(PipingModel model, PipeCatalog? catalog, ConventionProfile? profile = null)
        {
            profile ??= DefaultProfile();
            var stats = new GraphBuilder(profile, catalog).Build(model);
            LinkComponents(model);
            return (stats, RuleRunner.Run(model, profile));
        }

        /// <summary>Gắn mỗi cấu kiện vào đoạn ống gần nhất theo không gian 3D, để kế hoạch dựng biết cắt ống chỗ nào.</summary>
        public static void LinkComponents(PipingModel model)
        {
            var nodes = model.Nodes.ToDictionary(n => n.Id);
            foreach (var c in model.Components)
            {
                var seg = model.Segments
                    .Select(sg =>
                    {
                        var pA = nodes[sg.NodeA].Position;
                        var pB = nodes[sg.NodeB].Position;
                        var v = pB - pA;
                        var len2 = v.LengthSquared;
                        double d;
                        if (len2 < 1e-6)
                        {
                            d = c.Position.DistanceTo(pA);
                        }
                        else
                        {
                            var t = Math.Max(0, Math.Min(1, (c.Position - pA).Dot(v) / len2));
                            d = c.Position.DistanceTo(pA + v * t);
                        }
                        return (sg, d);
                    })
                    .OrderBy(x => x.d)
                    .FirstOrDefault();
                if (seg.sg != null && seg.d < Math.Max(50, c.Length / 2 + 300)) c.SegmentId = seg.sg.Id;
            }
        }

        /// <summary>Quét nhẹ thông số tuyến, cao độ, BOM và tọa độ nối tiếp để hiển thị xem trước trong Studio mà không chạy OCR nặng.</summary>
        public static IsoQuickScanSummary QuickScan(string path)
        {
            var fallbackTag = IsoStitcher.ExtractLineTag(path);
            var fallbackSheet = IsoStitcher.ExtractSheetNumber(path);
            if (!File.Exists(path) || path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase))
            {
                return new IsoQuickScanSummary { LineTag = fallbackTag, SheetNumber = fallbackSheet, Summary = $"Tuyến {fallbackTag} · Tờ {fallbackSheet}" };
            }

            try
            {
                var page = path.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)
                    ? IsoDxfReader.Read(path)
                    : IsoPdfReader.Read(path, allowAutoOcr: false)[0];
                return SummarizeEntities(page.Entities, page.Width, fallbackTag, fallbackSheet);
            }
            catch
            {
                return new IsoQuickScanSummary { LineTag = fallbackTag, SheetNumber = fallbackSheet, Summary = $"Tuyến {fallbackTag} · Tờ {fallbackSheet}" };
            }
        }

        public static IsoQuickScanSummary SummarizeEntities(IReadOnlyList<SourceEntity> entities, double pageWidth, string fallbackTag, int fallbackSheet)
        {
            var texts = entities.Where(e => e.Kind == SourceKind.Text && !string.IsNullOrWhiteSpace(e.Text)).ToList();
            if (texts.Count == 0)
            {
                return new IsoQuickScanSummary
                {
                    LineTag = fallbackTag,
                    SheetNumber = fallbackSheet,
                    NeedsOcr = true,
                    Summary = $"Tuyến {fallbackTag} · Bản vẽ ít chữ/scan (sẽ OCR khi dựng)"
                };
            }

            string? lineTag = null;
            var lineNoLabel = texts.FirstOrDefault(t => System.Text.RegularExpressions.Regex.IsMatch(t.Text!, @"^\s*LINE\s*(?:NO\.?|TAG|NUMBER)\s*:?\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            if (lineNoLabel?.Center != null)
            {
                var lp = lineNoLabel.Center.Value.Plan;
                lineTag = texts
                    .Where(t => t != lineNoLabel && t.Center.HasValue && t.Text!.Trim().Length >= 4
                                && t.Center.Value.Plan.X >= lp.X - 5 && t.Center.Value.Plan.X <= lp.X + 220
                                && Math.Abs(t.Center.Value.Plan.Y - lp.Y) <= 15
                                && !System.Text.RegularExpressions.Regex.IsMatch(t.Text!, @"^(DWG|P\s*&\s*ID|JOB|UNIT|REV|SHEET)", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    .OrderBy(t => t.Center!.Value.Plan.X)
                    .Select(t => t.Text!.Trim())
                    .FirstOrDefault();
            }
            const string lineTagPattern = @"^(?:\d+(?:-\d+/\d+|/\d+|\.\d+)?""?[T_]?-[A-Z0-9]+-[A-Z0-9]+)";
            var trimmedTexts = texts.Select(t => t.Text!.Trim()).ToList();
            lineTag ??= trimmedTexts.FirstOrDefault(s => !string.IsNullOrEmpty(fallbackTag) && s.IndexOf(fallbackTag, StringComparison.OrdinalIgnoreCase) >= 0);
            if (lineTag == null && !string.IsNullOrEmpty(fallbackTag))
            {
                // So phần lõi tuyến (bỏ tiền tố cỡ 0.5_T- / 1"- và hậu tố (Cont.1)) để khớp đúng tuyến chính thay vì lấy nhầm nhánh tie-in.
                var coreKey = System.Text.RegularExpressions.Regex.Replace(
                    fallbackTag,
                    @"^(?:\d+(?:-\d+/\d+|/\d+|\.\d+)?[""_\s]*T?[""_\s]*[-_\s]*)",
                    string.Empty,
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                coreKey = System.Text.RegularExpressions.Regex.Replace(coreKey, @"\([^)]*\)$", string.Empty).Trim('-', '_', ' ');
                if (coreKey.Length >= 6)
                {
                    lineTag = trimmedTexts
                        .Where(s => System.Text.RegularExpressions.Regex.IsMatch(s, lineTagPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                                    && s.Replace("--", "-").IndexOf(coreKey, StringComparison.OrdinalIgnoreCase) >= 0)
                        .OrderBy(s => s.Length)
                        .FirstOrDefault();
                }
            }
            lineTag ??= trimmedTexts.FirstOrDefault(s => System.Text.RegularExpressions.Regex.IsMatch(s, lineTagPattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                ?? fallbackTag;

            var elevs = new List<double>();
            foreach (var t in texts)
            {
                var txt = t.Text!.Trim();
                var m = System.Text.RegularExpressions.Regex.Match(txt, @"\b(?:EL|FL|BOP|TOS)\.?\s*[:=]?\s*([+-]?\d{2,6}(?:\.\d+)?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var elVal))
                {
                    elevs.Add(elVal);
                }
                else if (System.Text.RegularExpressions.Regex.IsMatch(txt, @"^(?:EL|FL|BOP|TOS)\.?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) && t.Center.HasValue)
                {
                    var p = t.Center.Value.Plan;
                    var adj = texts.Where(x => x != t && x.Center.HasValue && Math.Abs(x.Center.Value.Y - p.Y) < 12 && x.Center.Value.X > p.X && x.Center.Value.X - p.X < 60)
                        .OrderBy(x => x.Center!.Value.X)
                        .Select(x => System.Text.RegularExpressions.Regex.Match(x.Text!.Trim(), @"^([+-]?\d{2,6}(?:\.\d+)?)$"))
                        .FirstOrDefault(mm => mm.Success);
                    if (adj != null && double.TryParse(adj.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var adjEl)) elevs.Add(adjEl);
                }
            }

            var bomCount = IsoBom.ReadRows(texts, pageWidth).Count;
            var hasCont = texts.Any(t => System.Text.RegularExpressions.Regex.IsMatch(t.Text!, @"\bCONT(?:'D)?\s*(?:ON|FROM)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

            var parts = new List<string> { $"Tuyến {lineTag}" };
            if (elevs.Count >= 2 && Math.Abs(elevs.Min() - elevs.Max()) > 0.1)
                parts.Add($"Cao độ EL {elevs.Min():+0.###;-0.###;0} → {elevs.Max():+0.###;-0.###;0}");
            else if (elevs.Count == 1)
                parts.Add($"Cao độ EL {elevs[0]:+0.###;-0.###;0}");
            if (bomCount > 0) parts.Add($"{bomCount} hạng mục BOM");
            if (hasCont) parts.Add("Có điểm nối tiếp (CONT'D)");
            if (parts.Count == 1 && texts.Count < 80) parts.Add("Bản scan — sẽ OCR khi dựng");

            return new IsoQuickScanSummary
            {
                LineTag = lineTag,
                SheetNumber = fallbackSheet,
                BomCount = bomCount,
                NeedsOcr = texts.Count < 80,
                Summary = string.Join(" · ", parts)
            };
        }

        /// <summary>Tên tệp kiểm kê và IR đặt cạnh tờ isometric: <c>&lt;tên&gt;.kiem-ke.md</c> và <c>&lt;tên&gt;.ir.json</c>.</summary>
        public static string ReportPathFor(string isoPath) => System.IO.Path.ChangeExtension(isoPath, null) + ".kiem-ke.md";

        public static string IrPathFor(string isoPath) => System.IO.Path.ChangeExtension(isoPath, null) + ".ir.json";
    }
}
