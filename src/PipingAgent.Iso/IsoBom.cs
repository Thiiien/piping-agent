using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;

namespace PipingAgent.Iso
{
    /// <summary>Một dòng bảng vật tư trên isometric.</summary>
    public sealed class BomRow
    {
        public int Item { get; set; }

        public string Description { get; set; } = string.Empty;

        public string Size { get; set; } = string.Empty;

        public string Quantity { get; set; } = string.Empty;

        /// <summary>Loại cấu kiện suy từ mô tả: <c>flange</c>, <c>valve_gate</c>, <c>reducer</c>, <c>olet</c>, <c>instrument</c>, <c>nipple</c>, <c>tee</c>, <c>elbow</c>, <c>pipe</c>, <c>other</c>.</summary>
        public string Type { get; set; } = "other";

        public int Dn { get; set; }

        public int? Dn2 { get; set; }
    }

    /// <summary>Ô số thứ tự trên hình kèm điểm nó trỏ tới trên mạng ống.</summary>
    public sealed class IsoCallout
    {
        public int Item { get; set; }

        public Point2 BoxAt { get; set; }

        public Point2? Target { get; set; }

        public string Handle { get; set; } = string.Empty;

        /// <summary>Ghi chú gắn kèm nếu có, ví dụ hướng tay van ORIENT HANDLE WEST.</summary>
        public string? Note { get; set; }
    }

    /// <summary>Đọc bảng vật tư và ô số thứ tự, I3. Hai bố cục đã gặp: bảng DESCRIPTION, SIZE, QTY cỡ inch và bảng ISOGEN PT.NO, DESCRIPTION, SIZE(MM), Q'TY.</summary>
    public static class IsoBom
    {
        public static List<BomRow> ReadRows(IReadOnlyList<SourceEntity> texts, double pageWidth)
        {
            var allTexts = texts.Where(t => t.Center.HasValue && !string.IsNullOrWhiteSpace(t.Text)).ToList();
            if (allTexts.Count == 0) return new List<BomRow>();

            // Tập hợp vùng bảng vật tư: chuẩn ISOGEN (layer MATLIST) và mọi cặp tiêu đề DESCRIPTION + SIZE/ND trên tờ (gồm cả bảng phụ phía dưới).
            var matlist = allTexts.Where(t => t.Layer.Equals("MATLIST", StringComparison.OrdinalIgnoreCase)).ToList();
            var descHeaders = allTexts
                .Where(w => w.Text!.IndexOf("DESCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0
                         || w.Text.IndexOf("DISCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(w => w.Center!.Value.Y)
                .ToList();

            var rows = new List<BomRow>();
            if (matlist.Count > 0)
            {
                var minX = matlist.Min(t => t.Center!.Value.X) - 5;
                var hdr = matlist.Where(w => w.Text!.IndexOf("DESCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0 || w.Text.IndexOf("DISCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(w => w.Center!.Value.Y).FirstOrDefault();
                if (hdr != null)
                {
                    var szHdr = matlist.Where(w => (w.Text!.StartsWith("SIZE", StringComparison.OrdinalIgnoreCase) || w.Text == "ND") && Math.Abs(w.Center!.Value.Y - hdr.Center!.Value.Y) < 30)
                        .OrderBy(w => Math.Abs(w.Center!.Value.Y - hdr.Center!.Value.Y)).FirstOrDefault();
                    if (szHdr != null) ParseBomTable(matlist.Where(w => w.Center!.Value.X >= minX).ToList(), hdr, szHdr, double.NegativeInfinity, rows);
                }
            }

            if (rows.Count == 0)
            {
                var usedHeaders = new List<SourceEntity>();
                foreach (var hdr in descHeaders)
                {
                    if (usedHeaders.Any(u => Math.Abs(u.Center!.Value.Y - hdr.Center!.Value.Y) < 25 && Math.Abs(u.Center!.Value.X - hdr.Center!.Value.X) < 120))
                        continue;

                    var hy = hdr.Center!.Value.Y;
                    var hx = hdr.Center!.Value.X;
                    var szHdr = allTexts
                        .Where(w => (w.Text!.StartsWith("SIZE", StringComparison.OrdinalIgnoreCase) || w.Text.Equals("ND", StringComparison.OrdinalIgnoreCase))
                                 && Math.Abs(w.Center!.Value.Y - hy) < 28
                                 && w.Center.Value.X >= hx - 220 && w.Center.Value.X <= hx + 260)
                        .OrderBy(w => Math.Abs(w.Center!.Value.Y - hy))
                        .FirstOrDefault();
                    if (szHdr == null) continue;

                    usedHeaders.Add(hdr);
                    var titleSameSide = allTexts.FirstOrDefault(t =>
                        t.Text != null && Regex.IsMatch(t.Text, @"\b(?:BILL\s+OF\s+MATERIALS?|MATERIALS?|PARTS\s+LIST)\b", RegexOptions.IgnoreCase)
                        && Math.Abs(t.Center!.Value.Y - hy) < 50
                        && Math.Abs(t.Center!.Value.X - hx) < 220);

                    var colLeft = Math.Min(hx, szHdr.Center!.Value.X);
                    var colRight = Math.Max(hx, szHdr.Center!.Value.X);
                    var idHdrSame = allTexts.FirstOrDefault(w =>
                        w.Text != null && Regex.IsMatch(w.Text, "^(ID|PT\\.?\\s*NO\\.?|ITEM)$", RegexOptions.IgnoreCase)
                        && Math.Abs(w.Center!.Value.Y - hy) < 30
                        && w.Center.Value.X < colLeft && w.Center.Value.X >= colLeft - 200);
                    var minRightBound = colLeft > pageWidth * 0.65 ? pageWidth * 0.64 : pageWidth * 0.45;
                    var regionMinX = idHdrSame != null
                        ? Math.Max(minRightBound, idHdrSame.Center!.Value.X - 30)
                        : (titleSameSide != null
                            ? Math.Max(minRightBound, Math.Min(titleSameSide.Center!.Value.X - 180, colLeft - 140))
                            : Math.Max(0, Math.Min(colLeft - 140, minRightBound)));
                    if (hx > szHdr.Center!.Value.X)
                        regionMinX = Math.Max(regionMinX, szHdr.Center!.Value.X - 125);
                    var regionMaxX = Math.Min(pageWidth, colRight + 240);
                    // Nếu bảng nằm phía dưới / giữa trang, chặn biên phải trước cột khung tên / REV ở mép phải để không hút chữ titleblock.
                    if (hy < 260 && colRight < pageWidth * 0.72)
                    {
                        var titleBlockX = allTexts
                            .Where(t => t.Center!.Value.X > colRight + 20 && t.Center.Value.Y <= hy + 80
                                && Regex.IsMatch(t.Text ?? "", @"^(PROJECT|AS-BUILT|REV\.|ISSUE|DATE|CLIENT)$", RegexOptions.IgnoreCase))
                            .Select(t => t.Center!.Value.X)
                            .DefaultIfEmpty(colRight + 140)
                            .Min();
                        regionMaxX = Math.Min(regionMaxX, titleBlockX - 8);
                    }

                    // Chặn đáy theo tiêu đề bảng cắt ống, bảng khác bên dưới hoặc khung tên bản vẽ.
                    var otherBomBelowY = descHeaders
                        .Where(o => o != hdr && o.Center!.Value.Y < hy - 25 && Math.Abs(o.Center!.Value.X - hx) < 240)
                        .Select(o => o.Center!.Value.Y)
                        .DefaultIfEmpty(double.NegativeInfinity)
                        .Max();
                    var regionWords = allTexts.Where(w => w.Center!.Value.X >= regionMinX && w.Center!.Value.X <= regionMaxX).ToList();
                    var floor = regionWords
                        .Where(w => w.Center!.Value.Y < hy - 5 && Regex.IsMatch(w.Text!, @"^(CUT PIPE|CUT PIECE|PIECE NO|SPOOL|WELD SUMMARY|WELD LIST|\bLENGTH\s*\(MM\)|PROJECT\s*NAME)", RegexOptions.IgnoreCase))
                        .Select(w => w.Center!.Value.Y)
                        .DefaultIfEmpty(double.NegativeInfinity)
                        .Max();
                    floor = Math.Max(floor, otherBomBelowY);

                    ParseBomTable(regionWords, hdr, szHdr, floor, rows);
                }
            }

            return rows
                .GroupBy(r => r.Item)
                .Select(g => g.OrderByDescending(x => (x.Description?.Length ?? 0) + (x.Dn > 0 ? 50 : 0)).First())
                .OrderBy(r => r.Item)
                .ToList();
        }

        private static void ParseBomTable(List<SourceEntity> words, SourceEntity header, SourceEntity sizeHeader, double floor, List<BomRow> targetRows)
        {
            var descX = header.Center!.Value.X;
            var sizeX = sizeHeader.Center!.Value.X;
            var headerY = header.Center!.Value.Y;
            var qtyHeader = words.Where(w => Regex.IsMatch(w.Text!, "^Q'?TY", RegexOptions.IgnoreCase) && Math.Abs(w.Center!.Value.Y - headerY) < 30)
                .OrderBy(w => Math.Abs(w.Center!.Value.X - sizeX)).FirstOrDefault();
            var specHeader = words.Where(w => Regex.IsMatch(w.Text!, "^SPEC", RegexOptions.IgnoreCase) && Math.Abs(w.Center!.Value.Y - headerY) < 30 && w.Center.Value.X > sizeX)
                .OrderBy(w => w.Center!.Value.X).FirstOrDefault();
            var idHeader = words.Where(w => Regex.IsMatch(w.Text!, "^(ID|PT\\.?\\s*NO\\.?|ITEM)$", RegexOptions.IgnoreCase) && Math.Abs(w.Center!.Value.Y - headerY) < 30)
                .OrderBy(w => Math.Abs(w.Center!.Value.Y - headerY)).FirstOrDefault();
            var qtyX = qtyHeader?.Center!.Value.X ?? (descX > sizeX ? sizeX - 42 : sizeX + 80);
            var midQtySpec = specHeader != null ? (qtyX + specHeader.Center!.Value.X) * 0.5 : (qtyHeader != null ? qtyX + 22.0 : double.PositiveInfinity);

            var sizeExplicitMm = sizeHeader.Text!.IndexOf("MM", StringComparison.OrdinalIgnoreCase) >= 0
                || sizeHeader.Text.IndexOf("(A)", StringComparison.OrdinalIgnoreCase) >= 0;
            var sizeExplicitInch = sizeHeader.Text.IndexOf("INCH", StringComparison.OrdinalIgnoreCase) >= 0
                || sizeHeader.Text.IndexOf("NPS", StringComparison.OrdinalIgnoreCase) >= 0
                || sizeHeader.Text.IndexOf("IN.", StringComparison.OrdinalIgnoreCase) >= 0;

            var height = header.TextHeight ?? 6;
            var bodyWords = words.Where(w => w.Center!.Value.Y < headerY - height * 0.5 && (double.IsNegativeInfinity(floor) || w.Center.Value.Y > floor + 2.0)).ToList();
            if (bodyWords.Count == 0) return;

            var rows = new List<BomRow>();
            // Nếu bố cục ID | QTY | ND | DESCRIPTION có số thứ tự Item đọc được đầy đủ từ đầu bảng, gom theo dải Voronoi theo trục Y để bắt trọn các ô ND nhiều dòng (3/4"x + 1/2").
            var idAnchorCutoffX = idHeader != null ? idHeader.Center!.Value.X + 16 : (descX > sizeX ? qtyX - 18 : Math.Min(descX, sizeX) - 10);
            var itemAnchors = descX > sizeX
                ? bodyWords.Where(w => w.Center!.Value.X <= idAnchorCutoffX && Regex.IsMatch((w.Text ?? "").Trim(), @"^\d{1,3}$"))
                    .OrderByDescending(w => w.Center!.Value.Y)
                    .ToList()
                : new List<SourceEntity>();
            var anchorsCoverTable = itemAnchors.Count >= 1
                && (headerY - itemAnchors[0].Center!.Value.Y) <= 55.0
                && Enumerable.Range(0, itemAnchors.Count - 1).All(i => (itemAnchors[i].Center!.Value.Y - itemAnchors[i + 1].Center!.Value.Y) <= 45.0);

            if (descX > sizeX && anchorsCoverTable)
            {
                for (int k = 0; k < itemAnchors.Count; k++)
                {
                    var anchor = itemAnchors[k];
                    if (!int.TryParse(anchor.Text!.Trim().Normalize(System.Text.NormalizationForm.FormKC), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedItem))
                        continue;
                    var ay = anchor.Center!.Value.Y;
                    var prevY = k > 0 ? (itemAnchors[k - 1].Center!.Value.Y + ay) * 0.5 : Math.Min(headerY - height * 0.5, ay + 16.0);
                    var nextY = k < itemAnchors.Count - 1 ? (ay + itemAnchors[k + 1].Center!.Value.Y) * 0.5 : Math.Max(double.IsNegativeInfinity(floor) ? ay - 22.0 : floor + 1.0, ay - 22.0);
                    var band = bodyWords.Where(w => w != anchor && w.Center!.Value.Y <= prevY && w.Center!.Value.Y > nextY).OrderByDescending(w => w.Center!.Value.Y).ToList();

                    var row = new BomRow { Item = parsedItem };
                    var descGroups = band.Where(w => w.Center!.Value.X >= sizeX + 18)
                        .GroupBy(w => Math.Round(w.Center!.Value.Y / 4.0)).OrderByDescending(g => g.Key);
                    foreach (var dg in descGroups)
                    {
                        var dw = dg.OrderBy(w => w.Center!.Value.X).Select(w => w.Text?.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
                        var longest = dw.OrderByDescending(s => s!.Length).FirstOrDefault();
                        var dl = (longest != null && longest.Length > 15 && dw.Count > 1) ? longest : string.Join(" ", dw);
                        if (!string.IsNullOrEmpty(dl)) row.Description = (row.Description + " " + dl).Trim();
                    }

                    var szTokens = band.Where(w => Math.Abs(w.Center!.Value.X - sizeX) < 20)
                        .GroupBy(w => Math.Round(w.Center!.Value.Y / 4.0)).OrderByDescending(g => g.Key)
                        .Select(g => string.Join("", g.OrderBy(w => w.Center!.Value.X).Select(w => w.Text?.Trim())))
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToList();
                    foreach (var st in szTokens)
                    {
                        if (string.IsNullOrEmpty(row.Size)) row.Size = st;
                        else if (row.Size.EndsWith("x", StringComparison.OrdinalIgnoreCase) || row.Size.EndsWith("×", StringComparison.Ordinal) || row.Size.EndsWith("/", StringComparison.Ordinal))
                            row.Size += st;
                        else
                            row.Size += " " + st;
                    }

                    var qTokens = band.Where(w => w.Center!.Value.X > idAnchorCutoffX && w.Center!.Value.X < (qtyX + sizeX) * 0.5)
                        .OrderByDescending(w => w.Center!.Value.Y).ThenBy(w => w.Center!.Value.X)
                        .Select(w => w.Text?.Trim()).Where(s => !string.IsNullOrEmpty(s)).ToList();
                    if (qTokens.Count > 0) row.Quantity = string.Join(" ", qTokens);

                    rows.Add(row);
                }
            }
            else
            {
                var descMinLeft = Math.Min(descX - 115, (header.Bounds?.Min.X ?? descX) - 18);
                var lines = new List<List<SourceEntity>>();
                foreach (var bw in bodyWords.OrderByDescending(w => w.Center!.Value.Y))
                {
                    if (lines.Count > 0 && Math.Abs(lines[lines.Count - 1][0].Center!.Value.Y - bw.Center!.Value.Y) <= 4.5)
                        lines[lines.Count - 1].Add(bw);
                    else
                        lines.Add(new List<SourceEntity> { bw });
                }
                BomRow? current = null;
                // Nếu OCR sót PT.NO ở đầu bảng (vd 1..9 trước mục 10), đánh số tuần tự từ 1 để vẫn khớp callout [5]..[9].
                var explicitTopItem = bodyWords
                    .Where(w => w.Center!.Value.X < Math.Min(descX, sizeX) - 5 && Regex.IsMatch((w.Text ?? "").Trim(), @"^\d{1,3}$"))
                    .OrderByDescending(w => w.Center!.Value.Y)
                    .Select(w => int.TryParse(w.Text!.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv) ? iv : 0)
                    .FirstOrDefault(iv => iv > 0);
                var seqPreItem = 1;
                var autoItem = targetRows.Count > 0 ? targetRows.Max(r => r.Item) + 1 : 1;
                double lastRowY = double.NaN;
                foreach (var line in lines)
                {
                    var ws = line.OrderBy(w => w.Center!.Value.X).ToList();
                    var first = ws[0];
                    var lineY = ws.Average(w => w.Center!.Value.Y);
                    var firstText = first.Text?.Normalize(System.Text.NormalizationForm.FormKC) ?? string.Empty;
                    if (Regex.IsMatch(firstText, "^\\d{1,3}$") && first.Center!.Value.X < Math.Min(descX, sizeX) - 5 && ws.Count > 1)
                    {
                        if (int.TryParse(firstText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedItem))
                        {
                            current = new BomRow { Item = parsedItem };
                            if (sizeExplicitMm && current.Item == 1 && rows.Count > 5) break;
                            rows.Add(current);
                            ws = ws.Skip(1).ToList();
                            lastRowY = lineY;
                        }
                    }
                    else if (descX > sizeX)
                    {
                        var isContinuation = current != null && !double.IsNaN(lastRowY) && (lastRowY - lineY) < 16.0;
                        if (!isContinuation)
                        {
                            current = new BomRow { Item = autoItem++ };
                            rows.Add(current);
                        }
                        lastRowY = lineY;
                    }
                    else if (first.Center!.Value.X >= descMinLeft)
                    {
                        var hasSizeHere = ws.Any(w => w.Center!.Value.X >= (descX + sizeX) * 0.5 && w.Center.Value.X < (sizeX + qtyX) * 0.5 && !string.IsNullOrWhiteSpace(w.Text));
                        var isNoiseFrag = current != null && !double.IsNaN(lastRowY) && (lastRowY - lineY) < 9.0 && !hasSizeHere;
                        if (!isNoiseFrag)
                        {
                            var nextItem = (explicitTopItem > 1 && seqPreItem < explicitTopItem && rows.All(r => r.Item != seqPreItem))
                                ? seqPreItem++
                                : (1000 + autoItem++);
                            current = new BomRow { Item = nextItem };
                            rows.Add(current);
                            lastRowY = lineY;
                        }
                    }

                    if (current == null) continue;
                    if (descX > sizeX)
                    {
                        var descLine = JoinBomCellWords(ws.Where(w => w.Center!.Value.X >= sizeX + 18));
                        if (!string.IsNullOrEmpty(descLine)) current.Description = (current.Description + " " + descLine).Trim();

                        var sizeLine = JoinBomCellWords(ws.Where(w => Math.Abs(w.Center!.Value.X - sizeX) < 18), noSpace: true);
                        if (!string.IsNullOrEmpty(sizeLine))
                        {
                            current.Size = string.IsNullOrEmpty(current.Size) ? sizeLine : (current.Size + " " + sizeLine).Trim();
                        }

                        var qtyLine = JoinBomCellWords(ws.Where(w => w.Center!.Value.X < (qtyX + sizeX) * 0.5), noSpace: true);
                        if (!string.IsNullOrEmpty(qtyLine) && string.IsNullOrEmpty(current.Quantity)) current.Quantity = qtyLine;
                    }
                    else
                    {
                        var midDescSize = (descX + sizeX) * 0.5;
                        var midSizeQty = (sizeX + qtyX) * 0.5;
                        var descLine = JoinBomCellWords(ws.Where(w => w.Center!.Value.X < midDescSize));
                        var sizeLine = JoinBomCellWords(ws.Where(w => w.Center!.Value.X >= midDescSize && w.Center.Value.X < midSizeQty), noSpace: true);
                        var qtyLine = JoinBomCellWords(ws.Where(w => w.Center!.Value.X >= midSizeQty && w.Center.Value.X < midQtySpec));
                        if (!string.IsNullOrEmpty(descLine))
                        {
                            current.Description = (current.Description.Length <= 6 && descLine.Length > 8)
                                ? descLine
                                : (current.Description + " " + descLine).Trim();
                        }
                        if (string.IsNullOrEmpty(current.Size) && !string.IsNullOrEmpty(sizeLine)) current.Size = sizeLine;
                        if (string.IsNullOrEmpty(current.Quantity) && !string.IsNullOrEmpty(qtyLine)) current.Quantity = qtyLine;
                    }
                }
            }

            var sizeInMm = sizeExplicitMm;
            if (!sizeExplicitMm && !sizeExplicitInch)
            {
                var sizeTokens = rows.Select(r => r.Size?.Trim() ?? string.Empty).Where(s => s.Length > 0).ToList();
                var hasInchMarkers = sizeTokens.Any(s => s.Contains("\"") || s.Contains("'") || s.Contains("/"));
                var bareMetricCount = sizeTokens.Count(s => Regex.IsMatch(s, @"^(?:10|15|20|25|32|40|50|65|80|100|125|150|200|250|300|350|400|450|500|600)(?:A|MM)?(?:\s*[xX×]\s*(?:10|15|20|25|32|40|50|65|80|100|125|150|200|250|300|350|400|450|500|600)(?:A|MM)?)?$", RegexOptions.IgnoreCase));
                var explicitMetricCount = sizeTokens.Count(s => Regex.IsMatch(s, @"(?:A|MM|DN)\b", RegexOptions.IgnoreCase));
                if (!hasInchMarkers && (explicitMetricCount > 0 || bareMetricCount > 0))
                {
                    sizeInMm = true;
                }
            }

            foreach (var r in rows) Classify(r, sizeInMm);
            targetRows.AddRange(rows);
        }

        private static string JoinBomCellWords(IEnumerable<SourceEntity> words, bool noSpace = false)
        {
            var list = words.OrderBy(w => w.Center!.Value.X).Select(w => w.Text?.Trim() ?? string.Empty).Where(s => s.Length > 0).ToList();
            if (list.Count <= 1) return list.Count == 1 ? list[0] : string.Empty;
            // RapidOCR có thể trả cả dòng gộp lẫn từng từ rời trùng hộp: ưu tiên chuỗi gộp dài nhất nếu nó chứa các mảnh còn lại.
            var longest = list.OrderByDescending(s => s.Length).First();
            var normLongest = Regex.Replace(longest, @"\s+", "").ToUpperInvariant();
            if (list.Count > 1 && normLongest.Length >= 3)
            {
                var allCovered = list.All(s => normLongest.Contains(Regex.Replace(s, @"\s+", "").ToUpperInvariant()));
                if (allCovered) return longest;
            }
            if (!noSpace && longest.Length > 15 && list.Count > 1) return longest;
            return string.Join(noSpace ? string.Empty : " ", list);
        }

        private static int? ParseBomToken(string token, bool defaultMm)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            var t = token.Trim();
            if (t.EndsWith("A", StringComparison.OrdinalIgnoreCase) || t.EndsWith("MM", StringComparison.OrdinalIgnoreCase) || t.StartsWith("DN", StringComparison.OrdinalIgnoreCase))
            {
                var d = NominalSize.ExtractDn(t);
                if (d.HasValue) return d;
            }
            if (t.Contains("\"") || t.Contains("'") || t.Contains("/"))
            {
                return NominalSize.NpsToDn(t);
            }
            if (defaultMm)
            {
                return int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mmVal) && mmVal > 0 ? mmVal : (int?)null;
            }
            return NominalSize.NpsToDn(t);
        }

        private static void Classify(BomRow r, bool sizeInMm)
        {
            var d = ((r.Description ?? string.Empty) + " " + (r.Size ?? string.Empty)).ToUpperInvariant();
            if (d.StartsWith("PIPE") || d.StartsWith("PIPING") || d.Contains("PIPING") || Regex.IsMatch(d, @"\bPIPE\b") ||
                d.StartsWith("TUBE") || d.Contains("TUBING") || Regex.IsMatch(d, @"\b(TUBE|TUBING)\b")) r.Type = "pipe";
            else if (d.Contains("GSKT") || d.Contains("GASKET") || d.Contains("BOLT") || d.Contains("NUT")) r.Type = "other";
            else if (d.Contains("SPECTACLE") || d.Contains("FIGURE 8") || d.Contains("FIGURE-8") || d.Contains("FIG.8") || d.Contains("FIG-8") || Regex.IsMatch(d, @"\bFIG\.?\s*8\b") || d.Contains("SPACER") || d.Contains("SPADE") || d.Contains("TAM CHAN") || Regex.IsMatch(d, @"\b(ORIFICE\s+PLATE|RESTRICTION\s+ORIFICE)\b") || (Regex.IsMatch(d, @"\bBLANK\b") && !d.Contains("FLANGE") && !d.Contains("FLG"))) r.Type = "spectacle_blind";
            else if (d.Contains("BLIND")) r.Type = "flange_blind";
            else if (Regex.IsMatch(d, @"\b(FLG|FLANGE)\b") || Regex.IsMatch(d, "\\b(SO|WN|SW|LJ|BL)\\b.*\\b(RF|FF|RJ)\\b") || d.Contains("B2220") || d.Contains("B16.5")) r.Type = "flange";
            else if (d.Contains("BUTTERFLY")) r.Type = "valve_butterfly";
            else if (d.Contains("GATE")) r.Type = "valve_gate";
            else if (d.Contains("GLOBE")) r.Type = "valve_globe";
            else if (d.Contains("CHECK")) r.Type = "valve_check";
            else if (d.Contains("BALL")) r.Type = "valve_ball";
            else if (d.Contains("PSV") || d.Contains("PRV") || d.Contains("SAFETY") || d.Contains("RELIEF")) r.Type = "valve_relief";
            else if (Regex.IsMatch(d, @"\bVA(LVE)?\b") || (!(d.Contains("SUPPORT") || d.Contains("SPRING") || d.Contains("TRUNNION")) && (d.Contains("NEEDLE") || Regex.IsMatch(d, @"\b(STEAM\s+TRAP|(?:CONTROL|DIAPHRAGM|PLUG)\s+VALVE|(?:FCV|PCV|LCV|TCV|MOV|AOV|SOV|XV)[-\d]*)\b")))) r.Type = "valve";
            else if (d.Contains("STRAINER") || d.Contains("FILTER") || d.Contains("LOC Y") || d.Contains("Y-STRAINER") || d.Contains("T-STRAINER") || d.Contains("BASKET")) r.Type = "strainer";
            else if (d.Contains("EXPANSION") || d.Contains("BELLOWS") || d.Contains("FLEX HOSE") || d.Contains("FLEXIBLE") || d.Contains("KHOP NOI MEM")) r.Type = "expansion_joint";
            else if (d.Contains("GAUGE") || d.Contains("TRANSMITTER") || d.Contains("METER") || d.Contains("INDICATOR") || d.Contains("INSTRUMENT") || d.Contains("THERMOWELL") || d.Contains("SIGHT GLASS")) r.Type = "instrument";
            else if (d.Contains("RE TEE") || d.Contains("UNION RE TEE") || d.Contains("UNION TEE") || Regex.IsMatch(d, @"\b(TEE|TE)\b")) r.Type = "tee";
            else if (d.Contains("BULKHEAD")) r.Type = "bulkhead_union";
            else if (d.Contains("WELD CONNECTOR") || d.Contains("WELD_CONNECTOR") || Regex.IsMatch(d, @"\bCWC[\s_]") || Regex.IsMatch(d, @"\bCONNECTOR\s+CWC\b") || d.Contains("WELDOLET") || d.Contains("SOCKOLET") || d.Contains("LATROLET") || d.Contains("OLET") || d.Contains("COUPLING")) r.Type = "olet";
            else if ((d.Contains("REDUCING") || Regex.IsMatch(d, @"\bRED\b")) && !Regex.IsMatch(d, @"\b(TEE|TE)\b")) r.Type = "reducer";
            else if (Regex.IsMatch(d, @"\bUNION\b") || d.Contains("FEMALE_CON") || d.Contains("MALE_CON") || d.Contains("CONNECTOR") || d.Contains("ADAPTER")) r.Type = "union";
            else if (d.Contains("REDUCER") || Regex.IsMatch(d, @"\bRED\b") || d.Contains("CON THU") || d.Contains("CON GIAM") || d.Contains("BAU GIAM")) r.Type = "reducer";
            else if (d.Contains("NPL") || d.Contains("NIPPLE")) r.Type = "nipple";
            else if (d.Contains("ELL") || d.Contains("ELBOW") || Regex.IsMatch(d, @"\bEL-?\s?\d{2}\b")) r.Type = "elbow";
            else if (d.Contains("PLUG")) r.Type = "plug";
            else if (Regex.IsMatch(d, @"\bCAP\b") || d.Contains("CHEN HAN") || d.Contains("NAP BIT")) r.Type = "cap";
            else if (d.Contains("SUPPORT") || d.Contains("SPRING") || d.Contains("TRUNNION")) r.Type = "support";
            else if (Regex.IsMatch(d, @"\bWELD\b") && (d.Contains("×") || d.Contains("X"))) r.Type = "olet";

            var normSize = Regex.Replace(r.Size ?? string.Empty, @"/\s+", "/");
            var m = Regex.Match(normSize, @"^(?<s1>\d+(?:-\d+/\d+|/\d+|\.\d+)?(?:A|MM)?)\s*[""”']?\s*(?:[Xx×]\s*(?<s2>\d+(?:-\d+/\d+|/\d+|\.\d+)?(?:A|MM)?)\s*[""”']?)?", RegexOptions.IgnoreCase);
            if (m.Success && !string.IsNullOrEmpty(m.Groups["s1"].Value))
            {
                r.Dn = ParseBomToken(m.Groups["s1"].Value, sizeInMm) ?? 0;
                if (m.Groups["s2"].Success) r.Dn2 = ParseBomToken(m.Groups["s2"].Value, sizeInMm);
            }
            if (r.Dn == 0 || r.Dn2 == null)
            {
                var mFull = Regex.Match(d, @"(?<s1>\d+(?:-\d+/\d+|/\d+|\.\d+)?)\s*[""”']?\s*[Xx×]\s*(?<s2>\d+(?:-\d+/\d+|/\d+|\.\d+)?)\s*[""”']?");
                if (mFull.Success)
                {
                    if (r.Dn == 0) r.Dn = ParseBomToken(mFull.Groups["s1"].Value, sizeInMm) ?? 0;
                    if (r.Dn2 == null) r.Dn2 = ParseBomToken(mFull.Groups["s2"].Value, sizeInMm);
                }
            }
        }

        /// <summary>Một đoạn ống cắt trong bảng cắt ống của ISOGEN: số đoạn, cỡ, chiều dài mm.</summary>
        public sealed class CutPiece
        {
            public int No { get; set; }

            public int Dn { get; set; }

            public double Length { get; set; }
        }

        /// <summary>Bảng cắt ống ISOGEN dưới bảng vật tư: tiêu đề PIECE NO., LENGTH(mm), SIZE; có thể xếp hai cột, hoặc CUT PIECE LIST.</summary>
        public static List<CutPiece> ReadCutPieces(IReadOnlyList<SourceEntity> texts)
        {
            var result = new List<CutPiece>();
            var headers = texts.Where(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, "^PIECE\\s*NO", RegexOptions.IgnoreCase)).ToList();
            if (headers.Count == 0)
            {
                // Dạng bảng CUT PIECE LIST: phải có tiêu đề CUT PIECE(S) / CUT LIST trên tờ
                var hasCutPieceHeader = texts.Any(t => t.Text != null && Regex.IsMatch(t.Text, @"\b(?:CUT\s*PIECE|CUT\s*LIST)\b", RegexOptions.IgnoreCase));
                if (!hasCutPieceHeader) return result;

                var lenHeaders = texts.Where(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, "^LENGTH", RegexOptions.IgnoreCase)).ToList();
                if (lenHeaders.Count == 0) return result;

                foreach (var lh in lenHeaders)
                {
                    var headerY = lh.Center!.Value.Y;
                    var sh = texts.FirstOrDefault(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, "^(SIZE|ND)", RegexOptions.IgnoreCase) && Math.Abs(t.Center.Value.Y - headerY) < 10);
                    var idh = texts.FirstOrDefault(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, "^(ID|NO|ITEM)$", RegexOptions.IgnoreCase) && Math.Abs(t.Center.Value.Y - headerY) < 10 && t.Center.Value.X < lh.Center.Value.X);
                    var minX = (idh?.Center?.X ?? lh.Center.Value.X - 30) - 18;
                    var maxX = (sh?.Center?.X ?? lh.Center.Value.X) + 50;

                    var rows = texts.Where(t => t.Center.HasValue && t.Center.Value.X >= minX && t.Center.Value.X <= maxX && t.Center.Value.Y < headerY - 5 && t.Center.Value.Y > headerY - 260)
                        .GroupBy(t => Math.Round(t.Center!.Value.Y / 4.0)).OrderByDescending(g => g.Key);

                    var rowIdx = 1;
                    foreach (var row in rows)
                    {
                        var lenEntity = row.FirstOrDefault(t => Regex.IsMatch(t.Text ?? string.Empty, @"^\d+(\.\d+)?(MM)?$", RegexOptions.IgnoreCase) && Math.Abs(t.Center!.Value.X - lh.Center.Value.X) < 35);
                        if (lenEntity == null) continue;

                        var numStr = Regex.Replace(lenEntity.Text!, @"[^\d.]", "");
                        if (!double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var lengthVal) || lengthVal < 5.0) continue;

                        var pieceNo = rowIdx++;
                        if (idh != null)
                        {
                            var idEnt = row.FirstOrDefault(t => t != lenEntity && Math.Abs(t.Center!.Value.X - idh.Center!.Value.X) < 20 && Regex.IsMatch((t.Text ?? "").Trim(), @"^\d{1,3}$"));
                            if (idEnt != null && int.TryParse(idEnt.Text!.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedNo))
                                pieceNo = parsedNo;
                        }
                        var piece = new CutPiece { No = pieceNo, Length = lengthVal };
                        if (sh != null)
                        {
                            var sizeEntity = texts.FirstOrDefault(t => t.Center.HasValue && Math.Abs(t.Center.Value.Y - lenEntity.Center!.Value.Y) < 6.0 && Math.Abs(t.Center.Value.X - sh.Center.Value.X) < 35);
                            if (sizeEntity?.Text != null)
                            {
                                piece.Dn = NominalSize.NpsToDn(sizeEntity.Text) ?? ParseBomToken(sizeEntity.Text, defaultMm: true) ?? 0;
                            }
                        }

                        if (!result.Any(p => p.No == piece.No)) result.Add(piece);
                    }
                }

                return result.OrderBy(p => p.No).ToList();
            }

            var headerYStd = headers.Max(h => h.Center!.Value.Y);
            var lengthHeaders = texts.Where(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, "^LENGTH", RegexOptions.IgnoreCase) && Math.Abs(t.Center.Value.Y - headerYStd) < 10).ToList();
            var sizeHeaders = texts.Where(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, "^SIZE", RegexOptions.IgnoreCase) && Math.Abs(t.Center.Value.Y - headerYStd) < 10).ToList();
            var minXStd = headers.Min(h => h.Center!.Value.X) - 10;
            var rowsStd = texts.Where(t => t.Center.HasValue && t.Center.Value.X > minXStd && t.Center.Value.Y < headerYStd - 3 && t.Center.Value.Y > headerYStd - 160 && Regex.IsMatch(t.Text ?? string.Empty, "^\\d+(\\.\\d+)?$"))
                .GroupBy(t => Math.Round(t.Center!.Value.Y / 3)).OrderByDescending(g => g.Key);
            var autoCutNo = 100;
            foreach (var row in rowsStd)
            {
                // Mỗi cột con của bảng có tiêu đề PIECE NO. riêng; số gần tiêu đề nào thuộc cột đó.
                foreach (var h in headers)
                {
                    var noText = row.Where(t => Math.Abs(t.Center!.Value.X - h.Center!.Value.X) < 12).OrderBy(t => Math.Abs(t.Center!.Value.X - h.Center!.Value.X)).FirstOrDefault();
                    var lh = lengthHeaders.OrderBy(x => Math.Abs(x.Center!.Value.X - h.Center!.Value.X)).FirstOrDefault();
                    var sh = sizeHeaders.OrderBy(x => Math.Abs(x.Center!.Value.X - h.Center!.Value.X)).FirstOrDefault();
                    var lenText = lh == null ? null : row.Where(t => t != noText && Math.Abs(t.Center!.Value.X - lh.Center!.Value.X) < 25).OrderBy(t => Math.Abs(t.Center!.Value.X - lh.Center!.Value.X)).FirstOrDefault();
                    var sizeText = sh == null ? null : row.Where(t => t != noText && t != lenText && Math.Abs(t.Center!.Value.X - sh.Center!.Value.X) < 25).OrderBy(t => Math.Abs(t.Center!.Value.X - sh.Center!.Value.X)).FirstOrDefault();
                    if (lenText == null) continue;
                    int no;
                    if (noText != null && int.TryParse(noText.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedNo))
                        no = parsedNo;
                    else if (sizeText != null || (lh != null && Math.Abs(lenText.Center!.Value.X - lh.Center!.Value.X) < 18 && double.TryParse(lenText.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var lv) && lv >= 20 && lv <= 25000))
                        no = ++autoCutNo;
                    else
                        continue;

                    var piece = new CutPiece { No = no, Length = double.Parse(lenText.Text!, CultureInfo.InvariantCulture) };
                    if (sizeText != null)
                    {
                        var sizeInInch = sh!.Text!.IndexOf("INCH", StringComparison.OrdinalIgnoreCase) >= 0;
                        piece.Dn = sizeInInch && !Regex.IsMatch(sizeText.Text!, "^\\d{2,}$") ? NominalSize.NpsToDn(sizeText.Text) ?? 0 : ParseBomToken(sizeText.Text!, defaultMm: true) ?? 0;
                    }

                    if (!result.Any(p => p.No == piece.No)) result.Add(piece);
                }
            }

            return result.OrderBy(p => p.No).ToList();
        }

        /// <summary>Ô số thứ tự: số nằm trong vòng bốn nét, kèm đường chỉ trỏ tới điểm trên mạng ống.</summary>
        public static List<IsoCallout> ReadCallouts(IReadOnlyList<SourceEntity> texts, List<(Point2 A, Point2 B)> thinLines, Func<Box2, bool> isBoxed, Func<Box2, Point2?> followLeader, double pageWidth)
        {
            var result = new List<IsoCallout>();
            // Chỉ loại số thứ tự nằm trong vùng bảng BOM phụ phía đáy/giữa trang (ví dụ cột ID tại Y <= 150 dưới tiêu đề ID/ND/QTY) để tránh nhầm thành callout.
            var bottomIdHeaders = texts.Where(t => t.Center.HasValue && t.Text != null
                && t.Center.Value.Y < 200 && t.Center.Value.X < pageWidth * 0.66
                && Regex.IsMatch(t.Text.Trim(), @"^(ID|ITEM)$", RegexOptions.IgnoreCase)).ToList();
            var tableZones = bottomIdHeaders
                .Select(t => Box2.FromPoints(new[] { new Point2(t.Center!.Value.X - 25, 0), new Point2(t.Center.Value.X + 25, t.Center.Value.Y + 5) }))
                .ToList();
            // Hai dạng: số thứ tự trong ô (hoặc OCR bọc trong <n>/[n]), và mã mặt bích dạng F7 G10 B12 (mặt bích 7, gioăng 10, bu lông 12) trong ô dài.
            foreach (var t in texts.Where(t => t.Center.HasValue && Regex.IsMatch(t.Text ?? string.Empty, @"^(\d{1,2}|[<\[]\d{1,2}[>\]]|F\d{1,2}( [GB]\d{1,2})*)$") && t.Center.Value.X < pageWidth * 0.66))
            {
                if (tableZones.Any(z => z.Contains(t.Center!.Value.Plan))) continue;
                var box = t.Bounds ?? Box2.Around(t.Center!.Value.Plan, 1);
                var trimmed = (t.Text ?? string.Empty).Trim();
                var isFlange = trimmed.StartsWith("F", StringComparison.Ordinal);
                var isBracketed = (trimmed.StartsWith("<", StringComparison.Ordinal) && trimmed.EndsWith(">", StringComparison.Ordinal))
                    || (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal));
                if (!isFlange && !isBracketed && !isBoxed(box)) continue;
                var rawT = t.Text?.Normalize(System.Text.NormalizationForm.FormKC) ?? string.Empty;
                var mDigits = Regex.Match(rawT, "\\d+");
                if (!mDigits.Success || !int.TryParse(mDigits.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var item)) continue;
                var callout = new IsoCallout { Item = item, BoxAt = box.Center, Handle = t.Handle };
                if (isFlange && t.Text.Length <= 3) box = box.Expand(30); // ô mã mặt bích dài hơn chữ khi PDF tách từng từ
                // Khối chữ của ô gồm cả tag ghi ngay dưới ô, vì đường chỉ có thể xuất phát từ mép tag.
                var h = t.TextHeight ?? 4;
                var block = box;
                foreach (var x in texts)
                {
                    // Tag thiết bị như V-E2084-2 hoặc cỡ như 350X250A ghi ngay dưới ô; số thuần là kích thước, không thuộc khối.
                    if (x == t || !x.Center.HasValue || string.IsNullOrWhiteSpace(x.Text) || Regex.IsMatch(x.Text!, "^[+-]?\\d+$")) continue;
                    if (!Regex.IsMatch(x.Text!, @"^[A-Z]{1,3}-|^\d+(X\d+)?A$|^\d+(X\d+)?""|^(STEM|UP|OPEN|CLOSE|CLOSED|FAIL|HORIZ|VERT)", RegexOptions.IgnoreCase)) continue;
                    var xb = x.Bounds ?? Box2.Around(x.Center.Value.Plan, 1);
                    if (xb.Center.Y < box.Min.Y - 3 * h || xb.Center.Y > box.Max.Y + h) continue;
                    if (xb.Max.X < block.Min.X - 15 || xb.Min.X > block.Max.X + 15) continue;
                    block = block.Union(xb);
                }

                var target = followLeader(block);
                if (!target.HasValue)
                {
                    // Đường chỉ: nét mỏng có một đầu cách ô không quá 12 pt, đầu kia là điểm trỏ tới.
                    var grown = box.Expand(12);
                    var leader = thinLines.Where(l => (grown.Contains(l.A) ^ grown.Contains(l.B)) && l.A.DistanceTo(l.B) > 8)
                        .OrderByDescending(l => l.A.DistanceTo(l.B)).FirstOrDefault();
                    if (leader.A != leader.B) target = grown.Contains(leader.A) ? leader.B : leader.A;
                }

                callout.Target = target;
                var isDupTarget = target.HasValue && result.Any(c => c.Item == callout.Item && c.Target.HasValue
                    && c.Target.Value.DistanceTo(target.Value) <= 6.0 && c.BoxAt.DistanceTo(callout.BoxAt) <= 55.0);
                if (!isDupTarget && !result.Any(c => c.Item == callout.Item && c.BoxAt.DistanceTo(callout.BoxAt) < 14.0))
                {
                    result.Add(callout);
                }
            }

            return result;
        }
    }
}
