using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Pms;

namespace PipingAgent.Core.Pid
{
    /// <summary>
    /// Bộ xử lý miền P&amp;ID thuần túy (ADR-0057): phân loại trang, tạo prompt Vision, đọc phản hồi JSON,
    /// khử trùng lặp lưới chồng lấn, chuẩn hóa theo PMS/Catalog và tổng hợp MTO.
    /// </summary>
    public static class PidMtoEngine
    {
        private static readonly Dictionary<string, int> NpsToDn = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["1/8"] = 6, ["1/4"] = 8, ["3/8"] = 10, ["1/2"] = 15, ["3/4"] = 20,
            ["1"] = 25, ["1-1/4"] = 32, ["1.25"] = 32, ["1 1/4"] = 32,
            ["1-1/2"] = 40, ["1.5"] = 40, ["1 1/2"] = 40,
            ["2"] = 50, ["2-1/2"] = 65, ["2.5"] = 65, ["2 1/2"] = 65,
            ["3"] = 80, ["3-1/2"] = 90, ["3.5"] = 90, ["3 1/2"] = 90,
            ["4"] = 100, ["5"] = 125, ["6"] = 150, ["8"] = 200, ["10"] = 250,
            ["12"] = 300, ["14"] = 350, ["16"] = 400, ["18"] = 450, ["20"] = 500,
            ["24"] = 600, ["28"] = 700, ["30"] = 750, ["32"] = 800, ["36"] = 900,
        };

        private static readonly (string Pattern, string Canonical, PidItemCategory Category)[] TypeRules =
        {
            ("GATE", "valve_gate", PidItemCategory.Valve),
            ("GLOBE", "valve_globe", PidItemCategory.Valve),
            ("BALL", "valve_ball", PidItemCategory.Valve),
            ("CHECK", "valve_check", PidItemCategory.Valve),
            ("NON-RETURN", "valve_check", PidItemCategory.Valve),
            ("NRV", "valve_check", PidItemCategory.Valve),
            ("BUTTERFLY", "valve_butterfly", PidItemCategory.Valve),
            ("NEEDLE", "valve_needle", PidItemCategory.Valve),
            ("PLUG", "valve_plug", PidItemCategory.Valve),
            ("DIAPHRAGM", "valve_diaphragm", PidItemCategory.Valve),
            ("RELIEF", "valve_relief", PidItemCategory.Valve),
            ("SAFETY VALVE", "valve_relief", PidItemCategory.Valve),
            ("PSV", "valve_relief", PidItemCategory.Valve),
            ("PRV", "valve_relief", PidItemCategory.Valve),
            ("TSV", "valve_relief", PidItemCategory.Valve),
            ("CONTROL VALVE", "valve_control", PidItemCategory.Valve),
            ("ACTUATED", "valve_control", PidItemCategory.Valve),
            ("SOLENOID", "valve_control", PidItemCategory.Valve),
            ("PCV", "valve_control", PidItemCategory.Valve),
            ("FCV", "valve_control", PidItemCategory.Valve),
            ("LCV", "valve_control", PidItemCategory.Valve),
            ("TCV", "valve_control", PidItemCategory.Valve),
            ("XV", "valve_control", PidItemCategory.Valve),
            ("VALVE", "valve", PidItemCategory.Valve),
            ("STRAINER", "strainer", PidItemCategory.InlineComponent),
            ("FILTER", "strainer", PidItemCategory.InlineComponent),
            ("ECCENTRIC REDUCER", "reducer_eccentric", PidItemCategory.InlineComponent),
            ("CONCENTRIC REDUCER", "reducer_concentric", PidItemCategory.InlineComponent),
            ("REDUCER", "reducer", PidItemCategory.InlineComponent),
            ("SPECTACLE", "spectacle_blind", PidItemCategory.InlineComponent),
            ("FIGURE 8", "spectacle_blind", PidItemCategory.InlineComponent),
            ("FIG.8", "spectacle_blind", PidItemCategory.InlineComponent),
            ("SPADE", "spectacle_blind", PidItemCategory.InlineComponent),
            ("SPACER", "spectacle_blind", PidItemCategory.InlineComponent),
            ("ORIFICE", "orifice_plate", PidItemCategory.InlineComponent),
            ("RUPTURE", "rupture_disc", PidItemCategory.InlineComponent),
            ("PSE", "rupture_disc", PidItemCategory.InlineComponent),
            ("STEAM TRAP", "steam_trap", PidItemCategory.InlineComponent),
            ("SIGHT GLASS", "sight_glass", PidItemCategory.InlineComponent),
            ("EXPANSION", "expansion_joint", PidItemCategory.InlineComponent),
            ("BELLOWS", "expansion_joint", PidItemCategory.InlineComponent),
            ("BLIND FLANGE", "flange_blind", PidItemCategory.InlineComponent),
            ("FLANGE_BLIND", "flange_blind", PidItemCategory.InlineComponent),
            ("FLANGE", "flange", PidItemCategory.InlineComponent),
            ("UNION", "union", PidItemCategory.InlineComponent),
            ("OLET", "olet", PidItemCategory.InlineComponent),
            ("THERMOWELL", "instrument_thermowell", PidItemCategory.Instrument),
            ("FLOWMETER", "instrument_flowmeter", PidItemCategory.Instrument),
            ("TRANSMITTER", "instrument_transmitter", PidItemCategory.Instrument),
            ("SWITCH", "instrument_switch", PidItemCategory.Instrument),
            ("GAUGE", "instrument_gauge", PidItemCategory.Instrument),
            ("INDICATOR", "instrument_indicator", PidItemCategory.Instrument),
            ("ANALYZER", "instrument_analyzer", PidItemCategory.Instrument),
            ("INSTRUMENT", "instrument", PidItemCategory.Instrument),
        };

        private static readonly string[] LegendSignals =
        {
            "RUPTURE DISC", "FLOWMETER", "INSTRUMENT SYMBOLS", "FAILURE INDICATION",
            "SAFETY VALVE", "GENERAL SYMBOL", "LEGEND", "PIPING SYMBOLS", "VALVE SYMBOLS"
        };

        /// <summary>Phân loại nhanh một trang PDF P&amp;ID từ văn bản và kích thước trang.</summary>
        public static PidPagePlan TriagePage(string filePath, string fileName, int pageNumber, int totalPages, string pageText, double widthPt, double heightPt)
        {
            var text = pageText ?? string.Empty;
            var upper = text.ToUpperInvariant();
            var len = text.Trim().Length;

            PidDocumentCategory cat;
            string reason;

            if (upper.Contains("REVISION LOG") || (upper.Contains("REV. NO.") && upper.Contains("ISSUED FOR") && !upper.Contains("SPEC BREAK")))
            {
                cat = PidDocumentCategory.RevisionLog;
                reason = "Trang lịch sử sửa đổi (Revision Log)";
            }
            else if (LegendSignals.Count(s => upper.Contains(s)) >= 3 && !upper.Contains("DESIGN PRESSURE") && !upper.Contains("SPEC BREAK"))
            {
                cat = PidDocumentCategory.Legend;
                reason = "Trang bảng ký hiệu chuẩn (Legend Sheet) - dùng làm ngữ cảnh cho AI";
            }
            else if (pageNumber == 1 && totalPages > 1 && widthPt < heightPt && !upper.Contains("DRAWING NO.") && !upper.Contains("SPEC BREAK"))
            {
                cat = PidDocumentCategory.Cover;
                reason = "Trang bìa tài liệu";
            }
            else if (widthPt > heightPt || upper.Contains("DRAWING NO.") || upper.Contains("SPEC BREAK") || upper.Contains("DESIGN PRESSURE") || len < 80)
            {
                cat = PidDocumentCategory.Diagram;
                reason = len < 80 ? "Trang sơ đồ P&ID (ít chữ vector, sẽ tự chạy OCR)" : "Trang sơ đồ P&ID";
            }
            else
            {
                cat = PidDocumentCategory.Cover;
                reason = "Trang văn bản phụ / bìa";
            }

            return new PidPagePlan
            {
                FilePath = filePath ?? string.Empty,
                FileName = fileName ?? string.Empty,
                PageNumber = pageNumber,
                Category = cat,
                Selected = cat == PidDocumentCategory.Diagram,
                WidthPt = widthPt,
                HeightPt = heightPt,
                VectorTextLength = len,
                RequiresOcr = cat == PidDocumentCategory.Diagram && len < 80,
                SuggestedReason = reason,
                ExtractedText = text,
            };
        }

        /// <summary>Tạo prompt yêu cầu Vision AI bóc tách Component và Instrument theo chuẩn miền P&amp;ID.</summary>
        public static string BuildVisionPrompt(
            int pageNumber,
            string fileName,
            string? tileLabel,
            string? legendExcerpt,
            string? pageTextExcerpt,
            IReadOnlyList<string>? knownSpecs)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Bạn là kỹ sư thiết kế đường ống chuyên đọc sơ đồ P&ID. Hãy bóc tách TOÀN BỘ van (Valves), phụ kiện nội tuyến đặc biệt (Inline Components: strainer, reducer, spectacle_blind, orifice_plate, rupture_disc, steam_trap, expansion_joint, sight_glass) và khí cụ đo lường/điều khiển (Instruments) xuất hiện trong ảnh P&ID này.");
            sb.AppendLine();
            sb.AppendLine($"Tài liệu: {fileName}, Trang {pageNumber}" + (string.IsNullOrWhiteSpace(tileLabel) ? string.Empty : $", Vùng {tileLabel}"));
            if (knownSpecs != null && knownSpecs.Count > 0)
            {
                sb.AppendLine("Danh sách Piping Spec đã biết trong thư viện PMS: " + string.Join(", ", knownSpecs.Take(40)));
            }

            if (!string.IsNullOrWhiteSpace(legendExcerpt))
            {
                sb.AppendLine();
                sb.AppendLine("Tham chiếu Legend Sheet của bộ bản vẽ:");
                sb.AppendLine(Truncate(legendExcerpt!, 1500));
            }

            if (!string.IsNullOrWhiteSpace(pageTextExcerpt))
            {
                sb.AppendLine();
                sb.AppendLine("Văn bản trích từ trang (để đọc chính xác Tag / Line Number / Spec):");
                sb.AppendLine(Truncate(pageTextExcerpt!, 2500));
            }

            sb.AppendLine();
            sb.AppendLine("Quy tắc bắt buộc:");
            sb.AppendLine("1. KHÔNG bóc thiết bị lớn (bồn/bơm/tháp) hay cút/tê thông thường không vẽ thành ký hiệu phụ kiện trên P&ID, và KHÔNG tạo mục cho ký hiệu 'SPEC BREAK' hay các mục bị gạch 'DELETED'.");
            sb.AppendLine("2. Giữ nguyên mục thuộc vùng 'CUSTOMER SCOPE' / 'BY OTHERS' / 'EXISTING' hoặc 'HOLD' nhưng gán scope_status = 'ByOthers' hoặc 'Hold' (mặc định 'InScope').");
            sb.AppendLine("3. Kế thừa size và piping_spec từ Line Number đi qua nếu van không ghi cỡ riêng; nếu không chắc chắn ghi 'Unknown' (không đoán bừa).");
            sb.AppendLine("4. Đếm đúng số ký hiệu nhìn thấy trên ảnh; nếu có ghi chú cụm như 'TYP.' hoặc '5-WAY MANIFOLD', đưa vào notes thay vì tự nhân số lượng.");
            sb.AppendLine("5. Ghi tọa độ chuẩn hóa norm_x, norm_y trong [0..1] (tính từ góc trên-trái của ảnh hiện tại) để khử trùng lặp giữa các ô lưới.");
            sb.AppendLine();
            sb.AppendLine("Trả về DUY NHẤT JSON hợp lệ theo mẫu (không giải thích thêm):");
            sb.AppendLine("{\"items\":[{\"category\":\"Valve|InlineComponent|Instrument\",\"type\":\"valve_gate|valve_globe|valve_ball|valve_check|valve_butterfly|valve_relief|valve_control|strainer|reducer|spectacle_blind|orifice_plate|rupture_disc|steam_trap|sight_glass|expansion_joint|instrument_gauge|instrument_transmitter|instrument_flowmeter|instrument\",\"tag\":\"HV-001\",\"size\":\"2\\\"\",\"piping_spec\":\"1CB1S01\",\"line_number\":\"2\\\"-N2-1CB1S01\",\"rating\":\"150#\",\"end_connection\":\"RF\",\"quantity\":1,\"scope_status\":\"InScope|ByOthers|Hold\",\"confidence\":0.92,\"norm_x\":0.45,\"norm_y\":0.32,\"notes\":\"\"}]}");
            return sb.ToString();
        }

        /// <summary>Phân tích phản hồi JSON của LLM (chịu được markdown fence) và quy đổi tọa độ ô về toàn trang.</summary>
        public static List<PidExtractedItem> ParseAiResponse(
            string rawResponse,
            string fileName,
            int pageNumber,
            double tileX0 = 0.0,
            double tileY0 = 0.0,
            double tileX1 = 1.0,
            double tileY1 = 1.0)
        {
            var results = new List<PidExtractedItem>();
            if (string.IsNullOrWhiteSpace(rawResponse)) return results;

            var json = ExtractJsonPayload(rawResponse);
            if (string.IsNullOrWhiteSpace(json)) return results;

            try
            {
                using var doc = JsonDocument.Parse(json);
                JsonElement arr;
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    arr = doc.RootElement;
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                         TryGetPropertyCI(doc.RootElement, "items", out var itemsProp) &&
                         itemsProp.ValueKind == JsonValueKind.Array)
                {
                    arr = itemsProp;
                }
                else
                {
                    return results;
                }

                foreach (var el in arr.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object) continue;
                    var rawType = GetStr(el, "type");
                    var rawScope = GetStr(el, "scope_status", "scopeStatus", "status");
                    var notes = GetStr(el, "notes", "note");
                    var tag = GetStr(el, "tag");

                    if (IsDeletedMarker(rawScope) || IsDeletedMarker(notes) || IsDeletedMarker(tag))
                        continue;

                    if (string.Equals(rawType, "spec_break", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var cat = ParseCategory(GetStr(el, "category"), rawType);
                    var scope = ParseScope(rawScope);
                    var qty = GetInt(el, "quantity", "qty") ?? 1;
                    if (qty <= 0) qty = 1;

                    var nx = GetDouble(el, "norm_x", "x");
                    var ny = GetDouble(el, "norm_y", "y");
                    if (nx.HasValue) nx = Clamp01(tileX0 + Clamp01(nx.Value) * (tileX1 - tileX0));
                    if (ny.HasValue) ny = Clamp01(tileY0 + Clamp01(ny.Value) * (tileY1 - tileY0));

                    results.Add(new PidExtractedItem
                    {
                        Category = cat,
                        Type = string.IsNullOrWhiteSpace(rawType) ? DefaultTypeForCategory(cat) : rawType.Trim(),
                        Tag = tag.Trim(),
                        SizeText = string.IsNullOrWhiteSpace(GetStr(el, "size", "size_text", "sizeText")) ? "Unknown" : GetStr(el, "size", "size_text", "sizeText").Trim(),
                        PipingSpec = GetStr(el, "piping_spec", "pipingSpec", "spec").Trim(),
                        LineNumber = GetStr(el, "line_number", "lineNumber", "line").Trim(),
                        Rating = GetStr(el, "rating", "class").Trim(),
                        EndConnection = GetStr(el, "end_connection", "endConnection", "end_conn").Trim(),
                        Quantity = qty,
                        ScopeStatus = scope,
                        SourceFile = fileName,
                        PageNumber = pageNumber,
                        Confidence = Clamp01(GetDouble(el, "confidence") ?? 0.85),
                        Notes = notes.Trim(),
                        NormCoordX = nx,
                        NormCoordY = ny,
                    });
                }
            }
            catch (JsonException)
            {
                // Bỏ qua phản hồi không phải JSON hợp lệ
            }

            return results;
        }

        /// <summary>Khử trùng lặp khi ghép kết quả từ các ô lưới chồng lấn 2×2 trên cùng một trang.</summary>
        public static List<PidExtractedItem> DeduplicateTileItems(IReadOnlyList<PidExtractedItem> rawItems)
        {
            var kept = new List<PidExtractedItem>();
            foreach (var item in rawItems)
            {
                if (IsDeletedMarker(item.Notes) || IsDeletedMarker(item.Tag)) continue;

                PidExtractedItem? match = null;
                foreach (var existing in kept)
                {
                    if (!string.Equals(existing.SourceFile, item.SourceFile, StringComparison.OrdinalIgnoreCase) ||
                        existing.PageNumber != item.PageNumber)
                        continue;

                    if (!string.IsNullOrWhiteSpace(existing.Tag) &&
                        !string.IsNullOrWhiteSpace(item.Tag) &&
                        string.Equals(existing.Tag.Trim(), item.Tag.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        existing.Category == item.Category)
                    {
                        match = existing;
                        break;
                    }

                    if (existing.NormCoordX.HasValue && existing.NormCoordY.HasValue &&
                        item.NormCoordX.HasValue && item.NormCoordY.HasValue &&
                        string.Equals(existing.Type, item.Type, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.SizeText, item.SizeText, StringComparison.OrdinalIgnoreCase))
                    {
                        var dx = existing.NormCoordX.Value - item.NormCoordX.Value;
                        var dy = existing.NormCoordY.Value - item.NormCoordY.Value;
                        if (Math.Sqrt(dx * dx + dy * dy) <= 0.045)
                        {
                            match = existing;
                            break;
                        }
                    }
                }

                if (match == null)
                {
                    kept.Add(item);
                }
                else
                {
                    MergeInto(match, item);
                }
            }
            return kept;
        }

        /// <summary>Chuẩn hóa loại đối tượng, cỡ DN, Piping Spec và tra bù thông số từ PMS/Catalog.</summary>
        public static void NormalizeAndEnrich(IEnumerable<PidExtractedItem> items, PipeCatalog? catalog, PmsLibrary? pms)
        {
            _ = catalog; // Dự phòng kiểm tra danh mục kích thước mở rộng
            foreach (var item in items)
            {
                var (canonical, cat) = CanonicalizeType(item.Type, item.Tag, item.Category);
                item.Type = canonical;
                item.Category = cat;

                if (string.IsNullOrWhiteSpace(item.SizeText)) item.SizeText = "Unknown";
                item.Dn ??= ParseDn(item.SizeText);
                if (!item.Dn.HasValue && !string.IsNullOrWhiteSpace(item.LineNumber))
                {
                    var inferred = InferSizeFromLineNumber(item.LineNumber);
                    if (inferred.Dn.HasValue)
                    {
                        item.Dn = inferred.Dn;
                        if (string.Equals(item.SizeText, "Unknown", StringComparison.OrdinalIgnoreCase))
                            item.SizeText = inferred.SizeText;
                    }
                }

                if (string.IsNullOrWhiteSpace(item.PipingSpec) && !string.IsNullOrWhiteSpace(item.LineNumber))
                {
                    item.PipingSpec = InferSpecFromLineNumber(item.LineNumber, pms);
                }

                if (pms != null && !string.IsNullOrWhiteSpace(item.PipingSpec))
                {
                    var dn = item.Dn ?? 25;
                    var resolved = pms.Resolve(item.PipingSpec, item.Type, dn);
                    if (resolved.Found)
                    {
                        if (string.IsNullOrWhiteSpace(item.Rating) && !string.IsNullOrWhiteSpace(resolved.Rating))
                            item.Rating = resolved.Rating!;
                        if (string.IsNullOrWhiteSpace(item.EndConnection) && !string.IsNullOrWhiteSpace(resolved.EndConnection))
                            item.EndConnection = resolved.EndConnection!;
                    }
                }
            }
        }

        /// <summary>Tổng hợp bảng MTO theo Loại + Cỡ + Piping Spec + Rating.</summary>
        public static List<PidSummaryRow> AggregateSummary(
            IEnumerable<PidExtractedItem> items,
            bool includeByOthers = true,
            bool includeHold = true)
        {
            var filtered = items.Where(i =>
                i.ScopeStatus == PidScopeStatus.InScope ||
                (includeByOthers && i.ScopeStatus == PidScopeStatus.ByOthers) ||
                (includeHold && i.ScopeStatus == PidScopeStatus.Hold));

            return filtered
                .GroupBy(i => new
                {
                    i.Category,
                    Type = (i.Type ?? string.Empty).Trim().ToLowerInvariant(),
                    SizeText = string.IsNullOrWhiteSpace(i.SizeText) ? "Unknown" : i.SizeText.Trim(),
                    i.Dn,
                    Spec = (i.PipingSpec ?? string.Empty).Trim().ToUpperInvariant(),
                    Rating = (i.Rating ?? string.Empty).Trim().ToUpperInvariant(),
                })
                .Select(g =>
                {
                    var tags = g.Select(x => x.Tag)
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    var preview = tags.Count <= 5
                        ? string.Join(", ", tags)
                        : string.Join(", ", tags.Take(5)) + $" (+{tags.Count - 5})";
                    return new PidSummaryRow
                    {
                        Category = g.Key.Category,
                        Type = g.Key.Type,
                        SizeText = g.Key.SizeText,
                        Dn = g.Key.Dn,
                        PipingSpec = g.Key.Spec,
                        Rating = g.Key.Rating,
                        TotalQuantity = g.Sum(x => Math.Max(1, x.Quantity)),
                        TagsPreview = preview,
                    };
                })
                .OrderBy(r => r.Category)
                .ThenBy(r => r.Type, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Dn ?? int.MaxValue)
                .ThenBy(r => r.SizeText, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.PipingSpec, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static int? ParseDn(string? sizeText)
        {
            if (string.IsNullOrWhiteSpace(sizeText) || string.Equals(sizeText!.Trim(), "Unknown", StringComparison.OrdinalIgnoreCase))
                return null;

            var s = sizeText.Trim().ToUpperInvariant().Replace("”", "\"").Replace("“", "\"");
            var dnMatch = Regex.Match(s, @"(?:DN|A)\s*(\d{1,4})|(\d{1,4})\s*(?:MM|A)\b");
            if (dnMatch.Success)
            {
                var raw = dnMatch.Groups[1].Success ? dnMatch.Groups[1].Value : dnMatch.Groups[2].Value;
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dn) && dn > 0) return dn;
            }

            var inchClean = s.Replace("INCH", string.Empty).Replace("\"", string.Empty).Trim();
            if (NpsToDn.TryGetValue(inchClean, out var mapped)) return mapped;

            var fracMatch = Regex.Match(inchClean, @"(\d+\s*-\s*\d+/\d+|\d+/\d+|\d+(?:\.\d+)?)");
            if (fracMatch.Success)
            {
                var token = Regex.Replace(fracMatch.Groups[1].Value, @"\s+", string.Empty);
                if (NpsToDn.TryGetValue(token, out var m2)) return m2;
            }

            return null;
        }

        private static (int? Dn, string SizeText) InferSizeFromLineNumber(string lineNumber)
        {
            var m = Regex.Match(lineNumber.Trim(), @"^(\d+(?:-\d+/\d+|/\d+)?)\s*(?:""|'')?");
            if (!m.Success) return (null, "Unknown");
            var raw = m.Groups[1].Value;
            var dn = ParseDn(raw + "\"");
            return dn.HasValue ? (dn, raw + "\"") : (null, "Unknown");
        }

        private static string InferSpecFromLineNumber(string lineNumber, PmsLibrary? pms)
        {
            var upper = lineNumber.ToUpperInvariant();
            if (pms != null)
            {
                foreach (var spec in pms.Specs)
                {
                    if (!string.IsNullOrWhiteSpace(spec) && upper.Contains(spec.ToUpperInvariant()))
                        return spec;
                }
            }

            var parts = lineNumber.Split(new[] { '-', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = parts.Length - 1; i >= 0; i--)
            {
                var part = parts[i];
                if (Regex.IsMatch(part, @"^[A-Z0-9]{3,8}$", RegexOptions.IgnoreCase) &&
                    part.Any(char.IsLetter) && part.Any(char.IsDigit))
                {
                    var m = Regex.Match(part, @"^\d*([A-Z][A-Z0-9]{2,6})$", RegexOptions.IgnoreCase);
                    return m.Success ? m.Groups[1].Value.ToUpperInvariant() : part.ToUpperInvariant();
                }
            }
            return string.Empty;
        }

        private static (string Canonical, PidItemCategory Category) CanonicalizeType(string? rawType, string? tag, PidItemCategory fallbackCat)
        {
            var probe = ((rawType ?? string.Empty) + " " + (tag ?? string.Empty)).ToUpperInvariant();
            foreach (var (pattern, canonical, cat) in TypeRules)
            {
                if (probe.Contains(pattern)) return (canonical, cat);
            }

            if (!string.IsNullOrWhiteSpace(tag))
            {
                var t = tag!.Trim().ToUpperInvariant();
                if (Regex.IsMatch(t, @"^(PT|FT|LT|TT|AT|PG|TG|LG|PI|FI|LI|TI|TW|PS|FS|LS|TS)[-\d]"))
                    return ("instrument", PidItemCategory.Instrument);
                if (Regex.IsMatch(t, @"^(HV|GV|BV|CV|XV|PCV|FCV|LCV|TCV|PSV|PRV|MOV|AOV|SOV)[-\d]"))
                    return ("valve", PidItemCategory.Valve);
            }

            var cleaned = string.IsNullOrWhiteSpace(rawType) ? DefaultTypeForCategory(fallbackCat) : rawType!.Trim().ToLowerInvariant().Replace(' ', '_');
            return (cleaned, fallbackCat);
        }

        private static void MergeInto(PidExtractedItem target, PidExtractedItem incoming)
        {
            if (incoming.Confidence > target.Confidence)
            {
                target.Confidence = incoming.Confidence;
                if (!string.IsNullOrWhiteSpace(incoming.Type)) target.Type = incoming.Type;
            }
            if (string.IsNullOrWhiteSpace(target.Tag) && !string.IsNullOrWhiteSpace(incoming.Tag)) target.Tag = incoming.Tag;
            if (string.Equals(target.SizeText, "Unknown", StringComparison.OrdinalIgnoreCase) && !string.Equals(incoming.SizeText, "Unknown", StringComparison.OrdinalIgnoreCase))
                target.SizeText = incoming.SizeText;
            if (string.IsNullOrWhiteSpace(target.LineNumber) && !string.IsNullOrWhiteSpace(incoming.LineNumber)) target.LineNumber = incoming.LineNumber;
            if (string.IsNullOrWhiteSpace(target.PipingSpec) && !string.IsNullOrWhiteSpace(incoming.PipingSpec)) target.PipingSpec = incoming.PipingSpec;
            if (string.IsNullOrWhiteSpace(target.Rating) && !string.IsNullOrWhiteSpace(incoming.Rating)) target.Rating = incoming.Rating;
            if (string.IsNullOrWhiteSpace(target.EndConnection) && !string.IsNullOrWhiteSpace(incoming.EndConnection)) target.EndConnection = incoming.EndConnection;
            if (string.IsNullOrWhiteSpace(target.Notes) && !string.IsNullOrWhiteSpace(incoming.Notes)) target.Notes = incoming.Notes;
        }

        private static PidItemCategory ParseCategory(string? rawCat, string? rawType)
        {
            var c = (rawCat ?? string.Empty).Trim().ToLowerInvariant();
            if (c.Contains("instrument")) return PidItemCategory.Instrument;
            if (c.Contains("inline") || c.Contains("component") || c.Contains("specialty") || c.Contains("fitting")) return PidItemCategory.InlineComponent;
            if (c.Contains("valve")) return PidItemCategory.Valve;

            var t = (rawType ?? string.Empty).ToLowerInvariant();
            if (t.StartsWith("instrument")) return PidItemCategory.Instrument;
            if (t.StartsWith("valve")) return PidItemCategory.Valve;
            return PidItemCategory.InlineComponent;
        }

        private static PidScopeStatus ParseScope(string? rawScope)
        {
            var s = (rawScope ?? string.Empty).Trim().ToLowerInvariant();
            if (s.Contains("hold")) return PidScopeStatus.Hold;
            if (s.Contains("other") || s.Contains("exist") || s.Contains("customer") || s.Contains("vendor")) return PidScopeStatus.ByOthers;
            return PidScopeStatus.InScope;
        }

        private static bool IsDeletedMarker(string? s)
            => !string.IsNullOrWhiteSpace(s) && s!.IndexOf("DELETED", StringComparison.OrdinalIgnoreCase) >= 0;

        private static string DefaultTypeForCategory(PidItemCategory cat) => cat switch
        {
            PidItemCategory.Valve => "valve",
            PidItemCategory.Instrument => "instrument",
            _ => "inline_component",
        };

        private static string ExtractJsonPayload(string text)
        {
            var trimmed = text.Trim();
            var fence = Regex.Match(trimmed, @"```(?:json)?\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
            if (fence.Success) trimmed = fence.Groups[1].Value.Trim();

            var firstObj = trimmed.IndexOf('{');
            var firstArr = trimmed.IndexOf('[');
            if (firstObj < 0 && firstArr < 0) return string.Empty;

            if (firstObj >= 0 && (firstArr < 0 || firstObj < firstArr))
            {
                var lastObj = trimmed.LastIndexOf('}');
                return lastObj > firstObj ? trimmed.Substring(firstObj, lastObj - firstObj + 1) : string.Empty;
            }
            var lastArr = trimmed.LastIndexOf(']');
            return lastArr > firstArr ? trimmed.Substring(firstArr, lastArr - firstArr + 1) : string.Empty;
        }

        private static bool TryGetPropertyCI(JsonElement obj, string name, out JsonElement value)
        {
            foreach (var p in obj.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }

        private static string GetStr(JsonElement obj, params string[] names)
        {
            foreach (var n in names)
            {
                if (TryGetPropertyCI(obj, n, out var v))
                {
                    if (v.ValueKind == JsonValueKind.String) return v.GetString() ?? string.Empty;
                    if (v.ValueKind == JsonValueKind.Number) return v.GetRawText();
                }
            }
            return string.Empty;
        }

        private static int? GetInt(JsonElement obj, params string[] names)
        {
            foreach (var n in names)
            {
                if (TryGetPropertyCI(obj, n, out var v))
                {
                    if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var iv)) return iv;
                    if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv)) return sv;
                }
            }
            return null;
        }

        private static double? GetDouble(JsonElement obj, params string[] names)
        {
            foreach (var n in names)
            {
                if (TryGetPropertyCI(obj, n, out var v))
                {
                    if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var dv)) return dv;
                    if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var sv)) return sv;
                }
            }
            return null;
        }

        private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);

        private static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "\n...[truncated]";
    }
}
