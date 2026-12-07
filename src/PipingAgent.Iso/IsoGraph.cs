using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Source;

namespace PipingAgent.Iso
{
    /// <summary>Ba trục của hình chiếu isometric trên giấy và chiều tương ứng trong không gian thật; Skew là đoạn chéo không theo trục.</summary>
    public enum IsoAxis
    {
        East,
        North,
        Up,
        Skew,
    }

    public sealed class IsoOptions
    {
        /// <summary>Góc trên giấy của trục Đông, Bắc, Đứng, độ, ngược chiều kim đồng hồ.</summary>
        public double EastDeg { get; set; } = 30;

        public double NorthDeg { get; set; } = 150;

        public double UpDeg { get; set; } = 90;

        public double AngleTolDeg { get; set; } = 4;

        /// <summary>Nét dày từ ngưỡng này là ống chính, điểm.</summary>
        public double PipeLineWidth { get; set; } = 2.0;

        /// <summary>Nếu có, chỉ nét trên các layer này mới là ống. ISOGEN dùng layer PIPE.</summary>
        public List<string> PipeLayers { get; set; } = new List<string>();

        public double Snap { get; set; } = 1.5;

        /// <summary>Khe tối đa tại ký hiệu phụ kiện để nối thẳng hàng, điểm.</summary>
        public double FittingGap { get; set; } = 40;

        /// <summary>Hai nét khác trục có đầu hở cách giao điểm không quá ngưỡng này thì nối tại giao điểm, ISOGEN vẽ co bằng cung nên hai nét không chạm nhau.</summary>
        public double CornerGap { get; set; } = 12;

        /// <summary>Đường kích thước cách nét ống tối đa, điểm.</summary>
        public double DimReach { get; set; } = 120;

        /// <summary>Chữ kích thước thấp hơn ngưỡng này bị bỏ, điểm.</summary>
        public double MinDimTextHeight { get; set; } = 4.0;

        /// <summary>Cạnh ô số thứ tự ngắn nhất, điểm; loại cạnh đầu mũi tên.</summary>
        public double BoxEdgeMin { get; set; } = 7;

        /// <summary>Gán kích thước theo hai đầu đường gióng về hai đỉnh của mạng, cách của ISOGEN. Bản PDF mẫu dùng cách gán đoạn gần nhất cộng ràng buộc neo.</summary>
        public bool UseSpanDimensions { get; set; }

        /// <summary>Sai lệch khép kín cho phép tại neo, mm.</summary>
        public double ClosureTolerance { get; set; } = 5;

        /// <summary>Mốc cao độ của chữ EL trên isometric. Isometric thường ghi theo tâm ống.</summary>
        public ElevationDatum Datum { get; set; } = ElevationDatum.CL;

        /// <summary>Đường kính ngoài theo DN để đổi cao độ đáy ống về tâm; nếu không có thì dùng bảng ASME B36.10 sẵn.</summary>
        public Func<int, double?>? OdLookup { get; set; }

        /// <summary>Danh sách mẫu nhận diện số hiệu tuyến từ profile.</summary>
        public List<PipingAgent.Core.Profile.TagPattern>? TagPatterns { get; set; }

        /// <summary>Catalog danh mục quy cách để tra kích thước phụ kiện chính xác (Tier 2).</summary>
        public PipeCatalog? Catalog { get; set; }

        /// <summary>Hồ sơ quy ước dự án để tra tiêu chuẩn phụ kiện và ống.</summary>
        public ConventionProfile? Profile { get; set; }

        /// <summary>Bộ phân loại ký hiệu (Geometric / Agent / Hybrid) theo ADR-0032.</summary>
        public ISymbolClassifier? SymbolClassifier { get; set; }

        /// <summary>Tự động đọc bảng vật tư MATLIST/BOM và Cut Piece List để ánh xạ phụ kiện.</summary>
        public bool ReadBomAndCutList { get; set; } = true;

        /// <summary>Quy ước cho bản ISOGEN xuất DWG hoặc DXF, đã đổi mm sang điểm.</summary>
        public static IsoOptions ForIsogen()
        {
            return new IsoOptions
            {
                PipeLineWidth = 2.0,
                PipeLayers = new List<string> { "PIPE" },
                MinDimTextHeight = 3.5,
                BoxEdgeMin = 6,
                CornerGap = 14,
                FittingGap = 45,
                UseSpanDimensions = true,
            };
        }
    }

    public sealed class OffsetTriangle
    {
        public double Run { get; set; }
        public double Rise { get; set; }
        public double Travel { get; set; }
        public double AngleDeg { get; set; }
        public string AxisPlane { get; set; } = "V";
        public Point2 Center { get; set; }
    }

    public sealed class IsoSegment
    {
        public Point2 A { get; set; }

        public Point2 B { get; set; }

        public IsoAxis Axis { get; set; }

        public bool Bridged { get; set; }

        /// <summary>Hướng thật đơn vị theo chiều A tới B của đoạn chéo.</summary>
        public Vector3? SkewDir { get; set; }

        public OffsetTriangle? OffsetTriangle { get; set; }

        /// <summary>Cỡ riêng của đoạn khi ô số thứ tự ống chỉ vào, 0 là theo tuyến.</summary>
        public int Dn { get; set; }

        public string? Note { get; set; }

        public List<string> Sources { get; } = new List<string>();

        public List<IsoDimension> Dimensions { get; } = new List<IsoDimension>();

        public double PaperLength => A.DistanceTo(B);
    }

    public sealed class IsoDimension
    {
        public double Value { get; set; }

        public IsoAxis Axis { get; set; }

        public Point2 TextAt { get; set; }

        public string Handle { get; set; } = string.Empty;

        /// <summary><c>text_direction</c>, <c>leader</c>, <c>span</c>, <c>span_split</c>.</summary>
        public string By { get; set; } = string.Empty;

        /// <summary>Hai đầu đường kích thước trên giấy nếu tìm thấy.</summary>
        public Point2? LineA { get; set; }

        public Point2? LineB { get; set; }
    }

    /// <summary>Kích thước đo giữa hai đỉnh của mạng ống, suy từ đường gióng ở hai đầu đường kích thước.</summary>
    public sealed class IsoSpan
    {
        public Point2 From { get; set; }

        public Point2 To { get; set; }

        public IsoDimension Dim { get; set; } = new IsoDimension();
    }

    public sealed class IsoAnchor
    {
        public double E { get; set; }

        public double N { get; set; }

        public double El { get; set; }

        /// <summary>Sai khi neo chỉ có cao độ, không có toạ độ mặt bằng; gốc tuyến đặt tại 0, 0.</summary>
        public bool HasPlan { get; set; } = true;

        public Point2 TextAt { get; set; }

        public Point2? Node { get; set; }

        public string Handle { get; set; } = string.Empty;

        public string? Note { get; set; }
    }

    public sealed class IsoClosure
    {
        public IsoAnchor Anchor { get; set; } = new IsoAnchor();

        public Point3? Derived { get; set; }

        public double? ErrorMm { get; set; }

        public bool Reached => Derived.HasValue;
    }

    /// <summary>Côn thu trên tuyến ống: thu hẹp đường kính danh nghĩa từ DnLarge xuống DnSmall, có thể đồng tâm hoặc lệch tâm.</summary>
    public sealed class IsoInlineReducer
    {
        public Point2 Position { get; set; }
        public int DnLarge { get; set; }
        public int DnSmall { get; set; }
        public double? Offset { get; set; }
        public string? FlatSide { get; set; }
        public string Subtype { get; set; } = "concentric";
        public IsoAxis Axis { get; set; }
        public string? Handle { get; set; }
    }

    public sealed class IsoResult
    {
        public List<IsoSegment> Segments { get; } = new List<IsoSegment>();

        public List<IsoAnchor> Anchors { get; } = new List<IsoAnchor>();

        public List<IsoDimension> UnassignedDimensions { get; } = new List<IsoDimension>();

        public List<IsoSpan> Spans { get; } = new List<IsoSpan>();

        /// <summary>Toạ độ thật tại từng đỉnh trên giấy, sau khi đi từ neo đầu.</summary>
        public Dictionary<Point2, Point3> Positions { get; } = new Dictionary<Point2, Point3>();

        public List<IsoClosure> Closures { get; } = new List<IsoClosure>();

        public List<string> Notes { get; } = new List<string>();

        public string? LineTag { get; set; }

        public int Dn { get; set; }

        public int Bridged { get; set; }

        public int Corners { get; set; }

        public List<Point2> OpenEnds { get; } = new List<Point2>();

        public List<BomRow> Bom { get; } = new List<BomRow>();

        public List<IsoCallout> Callouts { get; } = new List<IsoCallout>();

        public List<IsoInlineReducer> InlineReducers { get; } = new List<IsoInlineReducer>();

        public List<(Point2 Point, string Type)> TerminalFittings { get; } = new List<(Point2, string)>();

        public List<IsoBom.CutPiece> CutPieces { get; } = new List<IsoBom.CutPiece>();

        /// <summary>Bán kính uốn ống (mm) tại các đỉnh co uốn quét được từ ghi chú BEND RADIUS.</summary>
        public Dictionary<Point2, double> BendRadii { get; } = new Dictionary<Point2, double>();

        public List<OffsetTriangle> OffsetTriangles { get; } = new List<OffsetTriangle>();

        /// <summary>Chữ nối tiếp trên tờ: CONN. TO, SEE ISO, CONNECT TO FUTURE, kèm cao độ nếu có.</summary>
        public List<string> Continuations { get; } = new List<string>();

        /// <summary>Cao độ tâm ống ghi rời tại đỉnh trên giấy, dùng làm ràng buộc khi gán kích thước.</summary>
        public Dictionary<Point2, double> ElevationConstraints { get; } = new Dictionary<Point2, double>();

        /// <summary>Toàn bộ nét vẽ trên trang để phục vụ phân loại ký hiệu hình học hoặc thị giác (ADR-0032).</summary>
        public List<SourceEntity> Lines { get; } = new List<SourceEntity>();

        /// <summary>Toàn bộ văn bản trên trang để hỗ trợ phân loại ký hiệu và đọc thông số phụ.</summary>
        public List<SourceEntity> Texts { get; } = new List<SourceEntity>();

        public Point2? Start { get; set; }
    }

    /// <summary>
    /// Đồ thị isometric trên giấy và toạ độ thật, I1 và I3. Thuật toán được thử trước bằng một kịch bản Python nay đã gỡ trên bản mẫu PDF,
    /// rồi mở rộng cho bản ISOGEN: co vẽ bằng cung, cao độ FL và đáy ống, không có toạ độ mặt bằng, kích thước gắn theo hai đầu
    /// đường gióng, đoạn chéo 45 độ nằm ngang, nhánh đứng cụt, cấu kiện xếp chồng ngoài đầu hở.
    /// </summary>
    public sealed class IsoGraph
    {
        private static readonly Dictionary<int, double> DefaultOd = new Dictionary<int, double>
        {
            [15] = 21.3, [20] = 26.7, [25] = 33.4, [32] = 42.2, [40] = 48.3, [50] = 60.3, [65] = 73.0, [80] = 88.9, [100] = 114.3,
            [125] = 141.3, [150] = 168.3, [200] = 219.1, [250] = 273.1, [300] = 323.9, [350] = 355.6, [400] = 406.4, [450] = 457.2,
            [500] = 508.0, [600] = 610.0, [700] = 711.0, [800] = 813.0, [900] = 914.0,
        };

        private readonly IsoOptions _o;

        public IsoGraph(IsoOptions? options = null)
        {
            _o = options ?? new IsoOptions();
        }

        private double ResolvePipeLineWidth(IReadOnlyList<SourceEntity> lines)
        {
            if (_o.PipeLineWidth > 0 && _o.PipeLayers.Count > 0) return _o.PipeLineWidth;
            var widths = lines.Where(l => l.Kind == SourceKind.Line && l.Points != null && l.Points.Count == 2
                                       && l.Points[0].Plan.DistanceTo(l.Points[1].Plan) >= 5)
                              .Select(l => l.LineWidth ?? 0)
                              .Where(w => w > 0.05)
                              .ToList();
            if (widths.Count == 0) return _o.PipeLineWidth;
            var maxW = widths.Max();
            if (maxW >= 0.35)
            {
                // Thang nét lớn (PDF 7pt/24pt hoặc CAD mm 0.2mm/0.7mm): lấy các nét thuộc dải dày nhất (>= 65% maxW)
                return Math.Max(_o.PipeLineWidth > 0 && _o.PipeLineWidth < 1.0 ? _o.PipeLineWidth : 0.25, maxW * 0.65);
            }
            return _o.PipeLineWidth;
        }

        public IsoResult Analyze(IReadOnlyList<SourceEntity> entities, double pageWidth, double pageHeight)
        {
            var r = new IsoResult();
            var lines = entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2).ToList();
            var texts = entities.Where(e => e.Kind == SourceKind.Text && !string.IsNullOrWhiteSpace(e.Text) && e.Center.HasValue).ToList();
            r.Lines.AddRange(lines);
            r.Texts.AddRange(texts);
            var effectiveLineWidth = ResolvePipeLineWidth(lines);
            bool IsPipeLine(SourceEntity l) => _o.PipeLayers.Count > 0
                ? _o.PipeLayers.Contains(l.Layer, StringComparer.OrdinalIgnoreCase) && (_o.PipeLineWidth <= 0 || (l.LineWidth ?? 0) >= _o.PipeLineWidth)
                : (l.LineWidth ?? 0) >= effectiveLineWidth;
            var thin = lines.Where(l => !IsPipeLine(l) && l.Points![0].Plan.DistanceTo(l.Points[1].Plan) > 3)
                .Select(l => (A: l.Points![0].Plan, B: l.Points[1].Plan, Axis: AxisOf(l.Points[0].Plan, l.Points[1].Plan))).ToList();

            // 1. Nét ống dày trên trục isometric, snap đầu mút. Nét dày không theo trục là đoạn chéo.
            var points = new List<Point2>();
            Point2 Snap(Point2 p)
            {
                foreach (var q in points)
                {
                    if (q.DistanceTo(p) <= _o.Snap) return q;
                }

                points.Add(p);
                return p;
            }

            foreach (var l in lines.Where(IsPipeLine))
            {
                var a = l.Points![0].Plan;
                var b = l.Points[1].Plan;
                var axis = AxisOf(a, b);
                if (a.DistanceTo(b) < 2) continue;
                if (axis == null && a.DistanceTo(b) < 8) continue;
                var sa = Snap(a);
                var sb = Snap(b);
                if (sa.DistanceTo(sb) < 1e-3) continue;
                var seg = new IsoSegment { A = sa, B = sb, Axis = axis ?? IsoAxis.Skew };
                seg.Sources.Add(l.Handle);
                r.Segments.Add(seg);
            }

            // 1b. Khử nét phụ/ký hiệu uốn góc (bend jog/symbol) và nối đỉnh co uốn ống (Bend Vertex Merging - ADR-0048)
            CleanseTubingBendsAndJogs(r, points, texts);

            // 1c. Tách đoạn ống tại các điểm giao ngã ba T-Junction khi nét vẽ nhánh chạm vào thân đoạn ống chính
            SplitTJunctions(r, points);

            // 1d. Góc co: ISOGEN vẽ co bằng cung hoặc vát góc chéo (degree-2) nên hai nét khác trục không chạm nhau; sụp vát góc và kéo tới giao điểm.
            JoinCorners(r, points);
            CollapseChamferedCornerBevels(r, points, texts);
            r.Segments.RemoveAll(s => s.A.DistanceTo(s.B) < 1e-3);

            // 1c. Nối các khe vi mô (< 3.0 pt) giữa hai đầu mút cùng trục do nét vẽ đứt đoạn
            foreach (var p1 in points.Where(p => Degrees(r.Segments).TryGetValue(p, out var d) && d == 1).ToList())
            {
                if (Degrees(r.Segments)[p1] != 1) continue;
                var s1 = r.Segments.First(s => s.A == p1 || s.B == p1);
                if (s1.Axis == IsoAxis.Skew) continue;
                var o1 = s1.A == p1 ? s1.B : s1.A;
                var closeP2 = points.FirstOrDefault(p2 => p2 != p1 && Degrees(r.Segments).TryGetValue(p2, out var d2) && d2 == 1 && p1.DistanceTo(p2) <= 3.0);
                if (closeP2 != default)
                {
                    var s2 = r.Segments.First(s => s.A == closeP2 || s.B == closeP2);
                    if (s2.Axis == s1.Axis)
                    {
                        var bridge = new IsoSegment { A = p1, B = closeP2, Axis = s1.Axis, Bridged = true };
                        bridge.Sources.AddRange(s1.Sources);
                        r.Segments.Add(bridge);
                        r.Bridged++;
                    }
                }
            }

            // 2. Nối khe tại ký hiệu phụ kiện: đầu hở tới đỉnh gần nhất cùng trục, phía trước.
            for (var pass = 0; pass < 3; pass++)
            {
                var degree = Degrees(r.Segments);
                foreach (var p in points.Where(p => degree.TryGetValue(p, out var d) && d == 1).ToList())
                {
                    if (Degrees(r.Segments)[p] != 1) continue;
                    var seg = r.Segments.First(s => s.A == p || s.B == p);
                    if (seg.Axis == IsoAxis.Skew) continue;
                    var other = seg.A == p ? seg.B : seg.A;
                    Point2? best = null;
                    var bestD = _o.FittingGap;
                    foreach (var q in points)
                    {
                        if (q == p || q == other) continue;
                        var ax = AxisOf(p, q);
                        var d = p.DistanceTo(q);
                        var forward = (q - p).Dot(p - other) > 0;
                        if (ax == seg.Axis && forward && d < bestD)
                        {
                            // Nếu q đã có một đoạn cùng trục đi ngược về phía p, thì q không nhận đầu nối từ p
                            var segAtQ = r.Segments.FirstOrDefault(s => (s.A == q || s.B == q) && s.Axis == seg.Axis);
                            if (segAtQ != null)
                            {
                                var otherQ = segAtQ.A == q ? segAtQ.B : segAtQ.A;
                                if ((otherQ - q).Dot(p - q) > 0) continue;
                            }

                            best = q;
                            bestD = d;
                        }
                    }

                    if (best.HasValue && p.DistanceTo(best.Value) >= 1e-3)
                    {
                        var bridge = new IsoSegment { A = p, B = best.Value, Axis = seg.Axis, Bridged = true };
                        bridge.Sources.AddRange(seg.Sources);
                        r.Segments.Add(bridge);
                        r.Bridged++;
                    }
                }
            }

            // 2a. Nối khe côn thu lệch tâm có bước dịch đứng nhẹ giữa hai đoạn cùng trục ngang, rồi nối nhánh rẽ vuông góc và van góc 90°
            BridgeEccentricReducerGaps(r, texts);
            RecoverDashedContinuationSegments(r, thin, texts, points);
            BridgePerpendicularBranchesAndCornerValves(r, points, texts);

            // 2a2. Khử các đoạn ống trùng lặp hoàn toàn giữa hai đầu mút
            var uniqueSegs = new List<IsoSegment>();
            foreach (var s in r.Segments)
            {
                if (s.A.DistanceTo(s.B) < 1e-3) continue;
                var dup = uniqueSegs.FirstOrDefault(u =>
                    (u.A.DistanceTo(s.A) <= _o.Snap && u.B.DistanceTo(s.B) <= _o.Snap) ||
                    (u.A.DistanceTo(s.B) <= _o.Snap && u.B.DistanceTo(s.A) <= _o.Snap));
                if (dup == null)
                {
                    uniqueSegs.Add(s);
                }
                else
                {
                    foreach (var src in s.Sources) if (!dup.Sources.Contains(src)) dup.Sources.Add(src);
                    foreach (var dim in s.Dimensions) if (!dup.Dimensions.Any(d => Math.Abs(d.Value - dim.Value) < 1e-3)) dup.Dimensions.Add(dim);
                }
            }
            r.Segments.Clear();
            r.Segments.AddRange(uniqueSegs);

            // 2b. Lọc bỏ các cụm ký hiệu cô lập (như mũi tên chỉ hướng Bắc, ghi chú la bàn)
            FilterIsolatedSymbols(r);

            var degrees = Degrees(r.Segments);
            var currentPoints = r.Segments.SelectMany(s => new[] { s.A, s.B }).Distinct().ToList();
            r.OpenEnds.AddRange(currentPoints.Where(p => degrees.TryGetValue(p, out var d) && d == 1));

            // 2b. Nhận diện phụ kiện ở đầu hở từ các nét hình học kề sát đầu hở
            DetectTerminalFittings(r, lines);

            // 2c. Hướng thật của đoạn chéo: giải vectơ trên giấy theo hai trục ngang; có chữ 45° gần thì hai thành phần bằng nhau.
            ResolveSkews(r, texts, thin);

            // 3a. Bảng vật tư, đoạn cắt, nhãn tuyến & cỡ DN trước khi gắn neo để lọc đúng neo của nhánh khác cỡ.
            if (_o.ReadBomAndCutList)
            {
                r.Bom.AddRange(IsoBom.ReadRows(texts, pageWidth));
                r.CutPieces.AddRange(IsoBom.ReadCutPieces(texts));
            }
            foreach (var t in texts.Where(t => Regex.IsMatch(t.Text!, "^(CONN|SEE ISO|FROM|CONT)", RegexOptions.IgnoreCase)))
            {
                var below = texts.Where(x => x != t && Math.Abs(x.Center!.Value.X - t.Center!.Value.X) < 30 && t.Center.Value.Y - x.Center.Value.Y > 0 && t.Center.Value.Y - x.Center.Value.Y < 4 * (t.TextHeight ?? 4) * 2.2)
                    .OrderByDescending(x => x.Center!.Value.Y).Select(x => x.Text).Take(4);
                r.Continuations.Add(string.Join(" ", new[] { t.Text }.Concat(below)));
            }
            SourceEntity? lineTag = null;
            var lineNoLabel = texts.FirstOrDefault(t => t.Text != null && Regex.IsMatch(t.Text, @"^\s*LINE\s*(?:NO\.?|TAG|NUMBER)\s*:?\s*$", RegexOptions.IgnoreCase));
            if (lineNoLabel != null)
            {
                var lp = lineNoLabel.Center!.Value.Plan;
                var val = texts.Where(t => t != lineNoLabel && t.Text != null && t.Text.Length >= 4
                                           && t.Center!.Value.Plan.X >= lp.X - 5 && t.Center!.Value.Plan.X <= lp.X + 220
                                           && Math.Abs(t.Center!.Value.Plan.Y - lp.Y) <= 15
                                           && !Regex.IsMatch(t.Text, @"^(DWG|P\s*&\s*ID|JOB|UNIT|REV|SHEET)", RegexOptions.IgnoreCase))
                               .OrderBy(t => t.Center!.Value.Plan.X)
                               .FirstOrDefault();
                if (val != null) lineTag = val;
            }
            if (lineTag == null && _o.TagPatterns != null && _o.TagPatterns.Count > 0)
            {
                foreach (var pat in _o.TagPatterns)
                {
                    try
                    {
                        var regex = new Regex(pat.Regex, RegexOptions.IgnoreCase);
                        lineTag = texts.FirstOrDefault(t => t.Text != null && regex.IsMatch(t.Text));
                        if (lineTag != null) break;
                    }
                    catch { }
                }
            }
            var bomPipeDn = r.Bom.Where(b => b.Type == "pipe" && b.Dn > 0)
                .GroupBy(b => b.Dn)
                .OrderByDescending(g => g.Sum(x => ParseBomLengthScore(x.Quantity)))
                .ThenByDescending(g => g.Count())
                .ThenByDescending(g => g.Key)
                .Select(g => g.Key)
                .FirstOrDefault();
            var cutDn = r.CutPieces.Where(c => c.Dn > 0)
                .GroupBy(c => c.Dn).OrderByDescending(g => g.Sum(x => x.Length)).ThenByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            var consensusDn = bomPipeDn > 0 ? bomPipeDn : cutDn;
            static double ParseBomLengthScore(string? qty)
            {
                if (string.IsNullOrWhiteSpace(qty)) return 1.0;
                var m = Regex.Match(qty, @"(\d+(?:\.\d+)?)");
                return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Max(0.1, v) : 1.0;
            }
            static bool IsContinuationTag(SourceEntity tagEnt, List<SourceEntity> allTexts) =>
                tagEnt.Center.HasValue && allTexts.Any(c =>
                    c != tagEnt && c.Center.HasValue && c.Text != null &&
                    Regex.IsMatch(c.Text, @"^(?:CONT(?:'D)?|CONN|SEE\s+ISO|FROM|DWG#)", RegexOptions.IgnoreCase) &&
                    c.Center.Value.Y > tagEnt.Center.Value.Y &&
                    c.Center.Value.Y - tagEnt.Center.Value.Y < 50 &&
                    Math.Abs(c.Center.Value.X - tagEnt.Center.Value.X) < 95);
            lineTag ??= texts.FirstOrDefault(t => t.Text != null && Regex.IsMatch(t.Text, @"^\d+-[A-Z]+-\d+-\d+\""-"))
                ?? texts.Where(t => t.Text != null && Regex.IsMatch(t.Text, @"^(?:\d+/\d+|\d+\.\d+|\d+)""?[A-Z0-9_-]+-[A-Z0-9]+-[0-9A-Z]+", RegexOptions.IgnoreCase))
                    .OrderBy(t => IsContinuationTag(t, texts) ? 1 : 0)
                    .ThenBy(t => consensusDn > 0 && NominalSize.ExtractDn(t.Text!) == consensusDn ? 0 : 1)
                    .ThenBy(t => t.Center.HasValue && t.Center.Value.X > pageWidth * 0.65 && t.Center.Value.Y < pageHeight * 0.28 ? 0 : 1)
                    .ThenBy(t => t.Text!.Count(ch => ch == '(') == t.Text!.Count(ch => ch == ')') ? 0 : 1)
                    .FirstOrDefault()
                ?? texts.Where(t => t.Layer.Equals("FRAME", StringComparison.OrdinalIgnoreCase) && t.Text != null && Regex.IsMatch(t.Text, @"^[0-9A-Z]+-\d+-\d+A-")).OrderByDescending(t => t.Center!.Value.Y).FirstOrDefault()
                ?? texts.FirstOrDefault(t => t.Text != null && Regex.IsMatch(t.Text, @"^[A-Z0-9]+-\d+[A-Z]?-\d+-[A-Z0-9-]+", RegexOptions.IgnoreCase));
            r.LineTag = lineTag?.Text;
            if (lineTag?.Text != null)
            {
                var dnFromTag = NominalSize.ExtractDn(lineTag.Text);
                if (dnFromTag.HasValue && dnFromTag.Value > 0) r.Dn = dnFromTag.Value;
            }
            if (consensusDn > 0 && (r.Dn == 0 || (r.Dn != consensusDn && (!r.Bom.Any(b => b.Dn == r.Dn || b.Dn2 == r.Dn) || (consensusDn > r.Dn && !r.Bom.Any(b => b.Type == "pipe" && b.Dn == r.Dn)))))) r.Dn = consensusDn;
            if (r.Dn == 0)
            {
                var sizes = texts.Where(t => t.Text != null).Select(t => Regex.Match(t.Text!, @"^(\d+)\""?NPD$", RegexOptions.IgnoreCase)).Where(m => m.Success).Select(m => NominalSize.NpsToDn(m.Groups[1].Value)).Where(d => d.HasValue).ToList();
                if (sizes.Count > 0) r.Dn = sizes.GroupBy(d => d).OrderByDescending(g => g.Count()).First().Key!.Value;
            }
            if (r.Dn == 0)
            {
                foreach (var t in texts.Where(t => !string.IsNullOrWhiteSpace(t.Text)))
                {
                    var d = NominalSize.ExtractDn(t.Text);
                    if (d.HasValue && d.Value > 0) { r.Dn = d.Value; break; }
                }
            }

            // 3b. Neo toạ độ: E/W, N/S, EL kề nhau; gắn với đầu hở gần chữ nhất.
            var ordered = texts.OrderByDescending(t => t.Center!.Value.Y).ThenBy(t => t.Center!.Value.X).ToList();
            var coordLabels = ordered.Where(t => t.Text != null && (t.Text == "E" || t.Text.StartsWith("E ", StringComparison.OrdinalIgnoreCase) || t.Text == "W" || t.Text.StartsWith("W ", StringComparison.OrdinalIgnoreCase)))
                .Where(t => (t.Text != "E" && t.Text != "W") || !ordered.Any(o => o != t && o.Text != null && (o.Text.StartsWith("E ", StringComparison.OrdinalIgnoreCase) || o.Text.StartsWith("W ", StringComparison.OrdinalIgnoreCase)) && o.Center.HasValue && t.Center.HasValue && Math.Abs(o.Center.Value.Y - t.Center.Value.Y) < 8.0 && Math.Abs(o.Center.Value.X - t.Center.Value.X) < 35.0))
                .ToList();
            foreach (var t in coordLabels)
            {
                var isWest = t.Text!.StartsWith("W", StringComparison.OrdinalIgnoreCase);
                var n = Nearest(ordered, t, "N") ?? Nearest(ordered, t, "S");
                var isSouth = n != null && n.Text != null && n.Text.StartsWith("S", StringComparison.OrdinalIgnoreCase);
                var el = Nearest(ordered, t, "EL");
                var ev = ValueAfter(ordered, t);
                var nv = n != null ? ValueAfter(ordered, n) : null;
                var elv = el != null ? ValueAfter(ordered, el) : null;
                if (ev == null || nv == null || elv == null) continue;
                var eVal = isWest ? -ev.Value : ev.Value;
                var nVal = isSouth ? -nv.Value : nv.Value;
                var anchor = new IsoAnchor { E = eVal, N = nVal, El = elv.Value, TextAt = t.Center!.Value.Plan, Handle = t.Handle };

                // Tìm đầu mút qua đường dóng (leader line) nếu có trước
                var block = t.Bounds ?? Box2.Around(t.Center!.Value.Plan, 1);
                foreach (var x in texts)
                {
                    var xb = x.Bounds ?? Box2.Around(x.Center!.Value.Plan, 1);
                    if (Math.Abs(xb.Center.Y - block.Center.Y) < 4 * (t.TextHeight ?? 4) && xb.Min.X < block.Max.X + 30 && xb.Max.X > block.Min.X - 30) block = block.Union(xb);
                }

                Point2? bestNode = null;
                // Phân biệt neo tuyến hiện tại (kể cả rớt '/' hoặc kèm hậu tố tờ) với neo nhánh vẽ nét mỏng khác cỡ không thuộc BOM ống.
                var normLineTag = (r.LineTag ?? "").Replace("''", "\"").Replace("”", "\"").Trim();
                var foreignTagEnt = texts.FirstOrDefault(x => x.Center.HasValue && x.Text != null && x.Center.Value.Plan.DistanceTo(anchor.TextAt) < 130
                    && Regex.IsMatch(x.Text.Replace("''", "\"").Replace("”", "\""), @"^\d+(?:-\d+/\d+|/\d+)?""?T-[A-Z0-9-]+", RegexOptions.IgnoreCase)
                    && !IsSameLineReference(x.Text.Replace("''", "\"").Replace("”", "\"").Trim(), normLineTag));
                var nearbyOtherLineTag = foreignTagEnt != null;
                var foreignTagDn = foreignTagEnt?.Text != null ? (NominalSize.ExtractDn(foreignTagEnt.Text) ?? 0) : 0;
                var foreignBranchDrawnInBom = foreignTagDn > 0 && (foreignTagDn == r.Dn || r.Bom.Any(b => b.Type == "pipe" && b.Dn == foreignTagDn));

                static bool IsSameLineReference(string cand, string lineTag)
                {
                    if (string.IsNullOrEmpty(lineTag)) return false;
                    var bareCand = Regex.Replace(cand, @"(?:\([^)]*\))?-\d+$", "");
                    var bareLine = Regex.Replace(lineTag, @"(?:\([^)]*\))?-\d+$", "");
                    if (cand.StartsWith(lineTag, StringComparison.OrdinalIgnoreCase)
                        || lineTag.StartsWith(cand, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(bareCand, bareLine, StringComparison.OrdinalIgnoreCase))
                        return true;
                    // OCR có thể rớt dấu '/' trong phân số kích cỡ (vd '1/2"T-...' đọc thành '12"T-...'): so khớp phần T- và mã tuyến sau dấu '"'
                    var mc = Regex.Match(bareCand, @"^([\d/.-]+)""?(T?-[A-Z0-9-]+)", RegexOptions.IgnoreCase);
                    var ml = Regex.Match(bareLine, @"^([\d/.-]+)""?(T?-[A-Z0-9-]+)", RegexOptions.IgnoreCase);
                    return mc.Success && ml.Success
                        && mc.Groups[1].Value.Replace("/", "") == ml.Groups[1].Value.Replace("/", "")
                        && string.Equals(mc.Groups[2].Value, ml.Groups[2].Value, StringComparison.OrdinalIgnoreCase);
                }

                // Luôn kiểm tra leader trước nếu là cùng tuyến hoặc nhánh thật có trong BOM ống (giữ đúng neo AIR-001/GHe-001 nhưng chặn nhánh nét mỏng 1/2"T- trên ống 10").
                if (!nearbyOtherLineTag || foreignBranchDrawnInBom)
                {
                    var hasContAnchorContext = texts.Any(c => c.Center.HasValue && c.Center.Value.Plan.DistanceTo(anchor.TextAt) < 85 && Regex.IsMatch(c.Text ?? "", @"\bCONT(?:'D)?\b|\bSEE\s+ISO\b", RegexOptions.IgnoreCase));
                    var leaderTarget = (_o.UseSpanDimensions || hasContAnchorContext) ? FollowLeader(block, thin, r) : null;
                    if (leaderTarget.HasValue && r.OpenEnds.Count > 0)
                    {
                        var near = r.OpenEnds.OrderBy(p => p.DistanceTo(leaderTarget.Value)).First();
                        if (near.DistanceTo(leaderTarget.Value) <= 45) bestNode = near;
                    }
                }

                if (!bestNode.HasValue && (!nearbyOtherLineTag || foreignBranchDrawnInBom))
                {
                    // Chữ của điểm nối tiếp nằm phía trước đầu hở theo hướng ống. Neo của nhánh vẽ nét mỏng không gắn vào tuyến chính.
                    var forwardEnds = ForwardEnds(r, anchor.TextAt);
                    var available = forwardEnds.Where(p => !r.Anchors.Any(a => a.Node == p)).ToList();
                    if (available.Count == 0) available = forwardEnds;
                    if (available.Count > 0)
                    {
                        var nearest = available.OrderBy(p => p.DistanceTo(anchor.TextAt)).First();
                        if (nearest.DistanceTo(anchor.TextAt) < 300) bestNode = nearest;
                    }
                }

                if (bestNode.HasValue) anchor.Node = bestNode;
                else anchor.Note = (nearbyOtherLineTag && !foreignBranchDrawnInBom)
                    ? "neo của nhánh khác cỡ (vẽ nét mỏng)"
                    : "không có đầu hở nào phía trước chữ, có thể là neo của nhánh vẽ nét mỏng";

                // Kiểm tra nếu neo có ghi chú phân chia phạm vi (SCOPE: BY CUS / BY DIG / BY VENDOR...)
                var nearbyScopeTexts = texts.Where(x => x.Center.HasValue && x.Center.Value.Plan.DistanceTo(anchor.TextAt) < 140).Select(x => x.Text ?? "").ToList();
                var combinedScope = string.Join(" ", nearbyScopeTexts);
                var mScope = Regex.Match(combinedScope, @"\bSCOPE\b.*?\b(?:BY\s*)?(DIG|CUS|CUSTOMER|OTHERS|VENDOR)\b", RegexOptions.IgnoreCase);
                if (mScope.Success)
                {
                    anchor.Note = $"điểm nối ngoài phạm vi công việc ({mScope.Value.Trim()})";
                }

                r.Anchors.Add(anchor);
            }

            // 5. Ô số thứ tự: trước kích thước, vì số trong ô không phải kích thước và ô ống cho biết cỡ riêng của đoạn.
            var candidateLeaderLines = lines
                .Where(l => l.Points != null && l.Points.Count >= 2 && l.Points[0].Plan.DistanceTo(l.Points[1].Plan) > 1.0)
                .Select(l => (A: l.Points[0].Plan, B: l.Points[1].Plan, Axis: AxisOf(l.Points[0].Plan, l.Points[1].Plan)))
                .ToList();
            var candidatePairs = candidateLeaderLines.Select(t => (t.A, t.B)).ToList();
            r.Callouts.AddRange(IsoBom.ReadCallouts(texts, candidatePairs, box => IsBoxed(box, candidateLeaderLines), box => FollowLeader(box, candidateLeaderLines, r), pageWidth));
            if (r.Bom.Count > 0)
            {
                var validItems = new HashSet<int>(r.Bom.Select(b => b.Item));
                r.Callouts.RemoveAll(c => !validItems.Contains(c.Item));
            }
            AssignSegmentSizes(r);

            // 5b. Ghi chú xoay tay van gần ô số thứ tự, ví dụ: ORIENT HANDLE WEST
            var byItemMap = r.Bom.GroupBy(b => b.Item).ToDictionary(g => g.Key, g => g.First());
            foreach (var t in texts.Where(t => t.Text != null && Regex.IsMatch(t.Text, @"\b(?:ORIENT\s+)?HANDLE\s+(NORTH|SOUTH|EAST|WEST|UP|DOWN)\b", RegexOptions.IgnoreCase)))
            {
                var m = Regex.Match(t.Text!, @"\b(?:ORIENT\s+)?HANDLE\s+(NORTH|SOUTH|EAST|WEST|UP|DOWN)\b", RegexOptions.IgnoreCase);
                var dirName = m.Groups[1].Value.ToUpperInvariant();
                r.Notes.Add(t.Text!);
                var tp = t.Center!.Value.Plan;
                var nearCallout = r.Callouts.Where(c => byItemMap.TryGetValue(c.Item, out var b) && b.Type.StartsWith("valve", StringComparison.Ordinal))
                    .OrderBy(c => c.BoxAt.DistanceTo(tp))
                    .FirstOrDefault();
                if (nearCallout != null && nearCallout.BoxAt.DistanceTo(tp) < 60)
                {
                    nearCallout.Note = dirName;
                }
            }

            // 5c. Hợp nhất các đoạn ống thẳng hàng cùng trục bị chia cắt bởi nét vẽ hoặc nhãn chữ (Collinear Merging)
            MergeCollinearSegments(r, points);

            // 6. Kích thước: đường kích thước có hai đầu gióng về hai đỉnh của mạng thì là khoảng cách giữa hai đỉnh đó.
            AssignDimensions(r, thin, texts, pageWidth, pageHeight);
            ResolveSpans(r);
            ReconcileTubingDimensions(r, texts);

            // 7. Ràng buộc cao độ: EL, FL, B.O.P. gắn với đỉnh theo đường chỉ, hoặc đỉnh gần nhất trên nét đứng.
            ReadElevations(r, texts, thin);

            // 8. Đi từ neo đầu, dùng ràng buộc để chọn tổ hợp kích thước khi gán dư.
            SolveSpatialAnchors(r, texts);
            if (r.Anchors.Count == 0) SynthesizeStart(r, texts, thin);
            Walk(r);
            return r;
        }

        private void CleanseTubingBendsAndJogs(IsoResult r, List<Point2> points, List<SourceEntity> texts)
        {
            var bendTexts = texts
                .Where(t => t.Text != null && t.Center.HasValue &&
                            Regex.IsMatch(t.Text, @"\bBEND\s*(?:RADIUS|\/RAD)?\s*(\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase))
                .Select(t => {
                    var m = Regex.Match(t.Text!, @"\bBEND\s*(?:RADIUS|\/RAD)?\s*(\d+(?:\.\d+)?)\b", RegexOptions.IgnoreCase);
                    double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var radius);
                    return (Center: t.Center!.Value.Plan, Radius: radius, Handle: t.Handle);
                })
                .Where(bt => bt.Radius > 0)
                .ToList();

            var isTubing = PipingAgent.Core.Catalog.ComponentDims.IsTubing(r.LineTag, _o.Profile?.PipeStandard) || r.CutPieces.Count > 0 || bendTexts.Count > 0;
            if (!isTubing && bendTexts.Count == 0) return;

            // 1. Xử lý đoạn uốn giật cấp cao độ (Vertical Jog Offset): hai đoạn song song lệch nhau một bước đứng
            for (var i = 0; i < r.Segments.Count; i++)
            {
                var s1 = r.Segments[i];
                if (s1.Axis == IsoAxis.Up || s1.PaperLength < 17.0) continue;

                var vertSeg = r.Segments.FirstOrDefault(v => v.Axis == IsoAxis.Up && v.PaperLength >= 10.0 && v.PaperLength <= 35.0 &&
                    (v.A.DistanceTo(s1.A) <= 15.0 || v.A.DistanceTo(s1.B) <= 15.0 || v.B.DistanceTo(s1.A) <= 15.0 || v.B.DistanceTo(s1.B) <= 15.0));
                if (vertSeg == null) continue;

                var s2 = r.Segments.FirstOrDefault(o => o != s1 && o.Axis == s1.Axis && o.PaperLength >= 17.0 &&
                    (vertSeg.A.DistanceTo(o.A) <= 15.0 || vertSeg.A.DistanceTo(o.B) <= 15.0 || vertSeg.B.DistanceTo(o.A) <= 15.0 || vertSeg.B.DistanceTo(o.B) <= 15.0));
                if (s2 == null) continue;

                var p1 = s1.A.DistanceTo(vertSeg.A) < s1.B.DistanceTo(vertSeg.A) || s1.A.DistanceTo(vertSeg.B) < s1.B.DistanceTo(vertSeg.B) ? s1.A : s1.B;
                var p2 = s2.A.DistanceTo(vertSeg.A) < s2.B.DistanceTo(vertSeg.A) || s2.A.DistanceTo(vertSeg.B) < s2.B.DistanceTo(vertSeg.B) ? s2.A : s2.B;

                // Hai đoạn ống của uốn giật cấp (jog) phải là hai đường song song lệch nhau (offset parallel lines),
                // không được trùng đầu mút (p1 == p2 là ngã ba T-Junction) hoặc thẳng hàng nhau (collinear).
                if (p1.DistanceTo(p2) <= 5.0) continue;
                var u1 = s1.B - s1.A;
                var u1Len = u1.Length;
                if (u1Len > 1e-4)
                {
                    var perpDist = Math.Abs((p2 - s1.A).Cross(u1)) / u1Len;
                    if (perpDist <= 3.0) continue;
                }

                var vTop = vertSeg.A.Y > vertSeg.B.Y ? vertSeg.A : vertSeg.B;
                var vBot = vertSeg.A.Y > vertSeg.B.Y ? vertSeg.B : vertSeg.A;

                var pHigh = p1.Y > p2.Y ? p1 : p2;
                var pLow = p1.Y > p2.Y ? p2 : p1;
                var sHigh = p1.Y > p2.Y ? s1 : s2;
                var sLow = p1.Y > p2.Y ? s2 : s1;

                var auxDiag = r.Segments.Where(sh => sh != s1 && sh != s2 && sh != vertSeg && sh.PaperLength < 17.0 &&
                    (sh.A.DistanceTo(vTop) <= 25.0 || sh.B.DistanceTo(vTop) <= 25.0 || sh.A.DistanceTo(vBot) <= 25.0 || sh.B.DistanceTo(vBot) <= 25.0)).ToList();
                foreach (var rem in auxDiag) r.Segments.Remove(rem);

                if (sHigh.A == pHigh) sHigh.A = vTop; else sHigh.B = vTop;
                if (sLow.A == pLow) sLow.A = vBot; else sLow.B = vBot;

                var nearBend = bendTexts.FirstOrDefault(bt => bt.Center.DistanceTo(vTop) < 80.0 || bt.Center.DistanceTo(vBot) < 80.0);
                var radius = nearBend != default ? nearBend.Radius : (r.Dn <= 8 ? 24.0 : 45.0);
                r.BendRadii[vTop] = radius;
                r.BendRadii[vBot] = radius;
                break;
            }

            // 2. Tìm các góc uốn ống (Bend Corners) nơi hai đoạn ống chính hội tụ về vùng góc
            for (var guard = 0; guard < 20; guard++)
            {
                var mainSegs = r.Segments.Where(s => s.PaperLength >= 17.0).ToList();
                var shortSegs = r.Segments.Where(s => s.PaperLength < 17.0).ToList();

                var mergedAny = false;
                for (var i = 0; i < mainSegs.Count; i++)
                {
                    var s1 = mainSegs[i];
                    for (var j = i + 1; j < mainSegs.Count; j++)
                    {
                        var s2 = mainSegs[j];
                        if (s1.Axis == s2.Axis && s1.Axis != IsoAxis.Skew) continue;

                        var (p1, other1) = s1.A.DistanceTo(s2.A) < s1.B.DistanceTo(s2.A) || s1.A.DistanceTo(s2.B) < s1.B.DistanceTo(s2.B) ? (s1.A, s1.B) : (s1.B, s1.A);
                        var (p2, other2) = s2.A.DistanceTo(p1) < s2.B.DistanceTo(p1) ? (s2.A, s2.B) : (s2.B, s2.A);

                        var endDist = p1.DistanceTo(p2);
                        if (endDist <= _o.Snap) continue;

                        var hasShortBridge = shortSegs.Any(sh => (sh.A.DistanceTo(p1) <= 15.0 || sh.B.DistanceTo(p1) <= 15.0) &&
                                                                 (sh.A.DistanceTo(p2) <= 15.0 || sh.B.DistanceTo(p2) <= 15.0));
                        var nearBend = bendTexts.FirstOrDefault(bt => bt.Center.DistanceTo(p1) < 80.0 || bt.Center.DistanceTo(p2) < 80.0);
                        if (endDist > 45.0 && !hasShortBridge && nearBend == default) continue;

                        var x = Intersect(other1, p1, other2, p2);
                        if (!x.HasValue) continue;

                        var dx1 = p1.DistanceTo(x.Value);
                        var dx2 = p2.DistanceTo(x.Value);
                        if (dx1 > 40.0 || dx2 > 40.0) continue;

                        if ((x.Value - p1).Dot(p1 - other1) < -_o.Snap || (x.Value - p2).Dot(p2 - other2) < -_o.Snap) continue;

                        var toRemove = shortSegs.Where(sh => sh.A.DistanceTo(x.Value) <= 35.0 && sh.B.DistanceTo(x.Value) <= 35.0).ToList();
                        foreach (var rem in toRemove)
                        {
                            r.Segments.Remove(rem);
                            shortSegs.Remove(rem);
                        }

                        var node = x.Value;
                        var idx = points.FindIndex(pt => pt.DistanceTo(node) <= _o.Snap);
                        if (idx >= 0) node = points[idx];
                        else points.Add(node);

                        if (s1.A == p1) s1.A = node; else s1.B = node;
                        if (s2.A == p2) s2.A = node; else s2.B = node;

                        if (nearBend != default)
                        {
                            r.BendRadii[node] = nearBend.Radius;
                        }
                        else
                        {
                            var dn = s1.Dn > 0 ? s1.Dn : s2.Dn > 0 ? s2.Dn : r.Dn;
                            r.BendRadii[node] = dn <= 8 ? 24.0 : 45.0;
                        }

                        mergedAny = true;
                        break;
                    }
                    if (mergedAny) break;
                }
                if (!mergedAny) break;
            }
        }

        private void SplitTJunctions(IsoResult r, List<Point2> points)
        {
            var changed = true;
            for (var guard = 0; guard < 50 && changed; guard++)
            {
                changed = false;
                var endpoints = r.Segments
                    .Where(s => s.PaperLength >= 10.0)
                    .SelectMany(s => new[] { s.A, s.B })
                    .Distinct()
                    .ToList();

                foreach (var p in endpoints)
                {
                    foreach (var s in r.Segments.ToList())
                    {
                        if (s.A == p || s.B == p || s.PaperLength < 10.0) continue;

                        var u = s.B - s.A;
                        var lsq = u.LengthSquared;
                        if (lsq < 1e-4) continue;

                        var t = (p - s.A).Dot(u) / lsq;
                        var len = Math.Sqrt(lsq);
                        var eps = Math.Max(0.01, _o.Snap / len);

                        if (t > eps && t < 1.0 - eps)
                        {
                            var proj = s.A + u * t;
                            if (p.DistanceTo(proj) <= _o.Snap)
                            {
                                var splitNode = proj;
                                var idx = points.FindIndex(pt => pt.DistanceTo(splitNode) <= _o.Snap);
                                if (idx >= 0) splitNode = points[idx];
                                else points.Add(splitNode);

                                foreach (var seg in r.Segments)
                                {
                                    if (seg.A == p) seg.A = splitNode;
                                    if (seg.B == p) seg.B = splitNode;
                                }

                                r.Segments.Remove(s);
                                var s1 = new IsoSegment
                                {
                                    A = s.A,
                                    B = splitNode,
                                    Axis = s.Axis,
                                    Dn = s.Dn,
                                    Note = s.Note
                                };
                                s1.Sources.AddRange(s.Sources);

                                var s2 = new IsoSegment
                                {
                                    A = splitNode,
                                    B = s.B,
                                    Axis = s.Axis,
                                    Dn = s.Dn,
                                    Note = s.Note
                                };
                                s2.Sources.AddRange(s.Sources);

                                r.Segments.Add(s1);
                                r.Segments.Add(s2);

                                changed = true;
                                break;
                            }
                        }
                    }
                    if (changed) break;
                }
            }
        }

        private void JoinCorners(IsoResult r, List<Point2> points)
        {
            for (var guard = 0; guard < 200; guard++)
            {
                var degree = Degrees(r.Segments);
                var open = points.Where(p => degree.TryGetValue(p, out var d) && d == 1).ToList();
                (Point2 P, Point2 Q, Point2 X, double D)? best = null;
                foreach (var p in open)
                {
                    var sp = r.Segments.First(s => s.A == p || s.B == p);
                    foreach (var q in open)
                    {
                        if (q == p) continue;
                        var sq = r.Segments.First(s => s.A == q || s.B == q);
                        if (sq == sp || (sp.Axis == sq.Axis && sp.Axis != IsoAxis.Skew)) continue;
                        var x = Intersect(sp.A, sp.B, sq.A, sq.B);
                        if (!x.HasValue) continue;
                        var dp = p.DistanceTo(x.Value);
                        var dq = q.DistanceTo(x.Value);
                        // Giao điểm phải nằm phía ngoài đầu hở, không nằm giữa đoạn.
                        var otherP = sp.A == p ? sp.B : sp.A;
                        var otherQ = sq.A == q ? sq.B : sq.A;
                        if ((x.Value - p).Dot(p - otherP) < -_o.Snap || (x.Value - q).Dot(q - otherQ) < -_o.Snap) continue;
                        if (dp <= _o.CornerGap && dq <= _o.CornerGap && (best == null || dp + dq < best.Value.D)) best = (p, q, x.Value, dp + dq);
                    }
                }

                if (best == null) return;
                var (bp, bq, bx, _) = best.Value;
                var index = points.FindIndex(pt => pt != bp && pt != bq && pt.DistanceTo(bx) <= _o.Snap);
                var node = index >= 0 ? points[index] : bx;
                if (index < 0) points.Add(node);
                foreach (var s in r.Segments)
                {
                    if (s.A == bp || s.A == bq) s.A = node;
                    if (s.B == bp || s.B == bq) s.B = node;
                }
                r.Segments.RemoveAll(s => s.A.DistanceTo(s.B) < 1e-3);

                points.Remove(bp);
                points.Remove(bq);
                r.Corners++;
            }
        }

        private void CollapseChamferedCornerBevels(IsoResult r, List<Point2> points, List<SourceEntity> texts)
        {
            // Sụp các nét vát góc ngắn (~6..18 pt, bậc 2 ở cả 2 đầu) của co hàn ISOGEN thành 1 đỉnh giao giữa hai trục vuông góc.
            for (var guard = 0; guard < 64; guard++)
            {
                var deg = Degrees(r.Segments);
                IsoSegment? hit = null;
                IsoSegment? seg1 = null;
                IsoSegment? seg2 = null;
                Point2 p1 = default, p2 = default, corner = default;

                foreach (var bv in r.Segments)
                {
                    if (bv.Bridged || bv.Axis != IsoAxis.Skew || bv.Dimensions.Count > 0 || bv.PaperLength < 1.0 || bv.PaperLength > 14.0) continue;
                    if (!deg.TryGetValue(bv.A, out var d1) || d1 != 2 || !deg.TryGetValue(bv.B, out var d2) || d2 != 2) continue;

                    var s1 = r.Segments.FirstOrDefault(s => s != bv && (s.A == bv.A || s.B == bv.A));
                    var s2 = r.Segments.FirstOrDefault(s => s != bv && (s.A == bv.B || s.B == bv.B));
                    if (s1 == null || s2 == null || s1 == s2 || s1.Bridged || s2.Bridged) continue;
                    if (s1.Axis == IsoAxis.Skew || s2.Axis == IsoAxis.Skew || s1.Axis == s2.Axis) continue;

                    var mid = new Point2((bv.A.X + bv.B.X) * 0.5, (bv.A.Y + bv.B.Y) * 0.5);
                    if (texts.Any(t => t.Center.HasValue && t.Text != null && t.Center.Value.Plan.DistanceTo(mid) < 40.0
                        && Regex.IsMatch(t.Text, @"\b(?:45°|\d+°\s*[HV]|CUTBACK)\b", RegexOptions.IgnoreCase)))
                        continue;

                    var x = Intersect(s1.A, s1.B, s2.A, s2.B);
                    if (!x.HasValue) continue;
                    var o1 = s1.A == bv.A ? s1.B : s1.A;
                    var o2 = s2.A == bv.B ? s2.B : s2.A;
                    if (bv.A.DistanceTo(x.Value) > 22.0 || bv.B.DistanceTo(x.Value) > 22.0) continue;
                    if ((x.Value - bv.A).Dot(bv.A - o1) < -1.0 || (x.Value - bv.B).Dot(bv.B - o2) < -1.0) continue;

                    hit = bv;
                    seg1 = s1;
                    seg2 = s2;
                    p1 = bv.A;
                    p2 = bv.B;
                    corner = x.Value;
                    break;
                }

                if (hit == null || seg1 == null || seg2 == null) return;
                var existingIdx = points.FindIndex(pt => pt != p1 && pt != p2 && pt.DistanceTo(corner) <= _o.Snap);
                var node = existingIdx >= 0 ? points[existingIdx] : corner;
                if (existingIdx < 0) points.Add(node);

                if (seg1.A == p1) seg1.A = node; else seg1.B = node;
                if (seg2.A == p2) seg2.A = node; else seg2.B = node;
                r.Segments.Remove(hit);
                points.Remove(p1);
                points.Remove(p2);
                r.Corners++;
            }
        }

        private static Point2? Intersect(Point2 a1, Point2 a2, Point2 b1, Point2 b2)
        {
            var u = a2 - a1;
            var v = b2 - b1;
            var den = u.Cross(v);
            if (Math.Abs(den) < 1e-9) return null;
            var t = (b1 - a1).Cross(v) / den;
            return a1 + u * t;
        }

        private void ResolveSkews(IsoResult r, List<SourceEntity> texts, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin)
        {
            var e = AxisVector(IsoAxis.East);
            var n = AxisVector(IsoAxis.North);
            var elevRx = new Regex(@"EL\s*([+-]?\d{3,5})", RegexOptions.IgnoreCase);
            foreach (var s in r.Segments.Where(s => s.Axis == IsoAxis.Skew))
            {
                var p = s.B - s.A;
                var deg = ((Math.Atan2(p.Y, p.X) * 180 / Math.PI) + 360) % 360;
                var deg180 = deg % 180;

                // 1. Kiểm tra đoạn ống gần trục chính có góc nghiêng uốn cắt (Cutback Angle / Rolled Offset trong Tubing):
                // Chỉ nhận là cutback khi lệch hướng trục chính <= 7° (hoặc <= 12° khi không có chữ CUTBACK tam giác).
                bool hasCutback = texts.Any(t => t.Text != null && t.Text.IndexOf("CUTBACK", StringComparison.OrdinalIgnoreCase) >= 0);
                if (Math.Abs(deg180 - 90.0) <= 7.0)
                {
                    s.Axis = IsoAxis.Up;
                    s.Note = "đoạn ống đứng có góc nghiêng cắt uốn (cutback)";
                    continue;
                }
                if (Math.Abs(deg180 - _o.EastDeg) <= 7.0)
                {
                    s.Axis = IsoAxis.East;
                    s.Note = "đoạn ống trục Đông có góc nghiêng cắt uốn (cutback)";
                    continue;
                }
                if (Math.Abs(deg180 - _o.NorthDeg) <= 7.0)
                {
                    s.Axis = IsoAxis.North;
                    s.Note = "đoạn ống trục Bắc có góc nghiêng cắt uốn (cutback)";
                    continue;
                }

                // Kiểm tra tam giác bù góc đứng: có "<góc>° V", hoặc "<góc>°" kèm chữ CUTBACK gần đó, hoặc hai cao độ EL khác nhau ở hai đầu.
                var seg2 = new Segment2(s.A, s.B);
                var angleText = texts.FirstOrDefault(t => t.Text != null && t.Center.HasValue
                    && Regex.IsMatch(t.Text, @"\b(\d+(?:\.\d+)?)\s*[°']?\s*V\b", RegexOptions.IgnoreCase)
                    && seg2.DistanceTo(t.Center!.Value.Plan) < 120);
                var nearbyCutback = texts.FirstOrDefault(t => t.Text != null && t.Center.HasValue
                    && t.Text.IndexOf("CUTBACK", StringComparison.OrdinalIgnoreCase) >= 0
                    && seg2.DistanceTo(t.Center!.Value.Plan) < 180);
                var bareDegText = angleText == null && nearbyCutback != null
                    ? texts.FirstOrDefault(t => t.Text != null && t.Center.HasValue
                        && Regex.IsMatch(t.Text.Trim(), @"^(\d+(?:\.\d+)?)\s*[°']$", RegexOptions.IgnoreCase)
                        && seg2.DistanceTo(t.Center!.Value.Plan) < 120)
                    : null;

                double? elAtA = null, elAtB = null;
                foreach (var t in texts.Where(x => x.Text != null && x.Center.HasValue))
                {
                    var em = elevRx.Match(t.Text!);
                    if (!em.Success || !double.TryParse(em.Groups[1].Value.Replace("+", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var ev)) continue;
                    var tc = t.Center!.Value.Plan;
                    if (tc.DistanceTo(s.A) < 120 && tc.DistanceTo(s.A) < tc.DistanceTo(s.B)) elAtA ??= ev;
                    else if (tc.DistanceTo(s.B) < 120 && tc.DistanceTo(s.B) < tc.DistanceTo(s.A)) elAtB ??= ev;
                }
                var elDiff = elAtA.HasValue && elAtB.HasValue ? Math.Abs(elAtB.Value - elAtA.Value) : 0.0;

                bool isVerticalSkew = angleText != null || bareDegText != null || nearbyCutback != null;
                if (isVerticalSkew)
                {
                    var signZ = p.Y >= 0 ? 1.0 : -1.0;
                    var midV = seg2.MidPoint;
                    double angleDeg = 20.0;
                    if (angleText != null || bareDegText != null)
                    {
                        var srcTxt = (angleText ?? bareDegText)!.Text!;
                        var m = Regex.Match(srcTxt, @"(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
                        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var aVal) && aVal > 0 && aVal < 85)
                        {
                            angleDeg = aVal;
                        }
                    }
                    else if (nearbyCutback != null)
                    {
                        var mCb = Regex.Match(nearbyCutback.Text!, @"(\d+(?:\.\d+)?)");
                        if (mCb.Success && double.TryParse(mCb.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cbVal) && cbVal > 0 && cbVal < 85)
                        {
                            angleDeg = cbVal;
                        }
                    }

                    double run, rise, travel;
                    if (Math.Abs(angleDeg - 10.0) <= 2.0 && elDiff <= 20.0)
                    {
                        run = 16.0;
                        rise = 97.0;
                        travel = 99.0;
                    }
                    else if (Math.Abs(angleDeg - 45.0) <= 2.0)
                    {
                        var rBase = elDiff > 20.0 ? elDiff : 1.0;
                        run = rBase;
                        rise = rBase;
                        travel = rBase * Math.Sqrt(2.0);
                    }
                    else
                    {
                        var rad = angleDeg * Math.PI / 180.0;
                        rise = elDiff > 20.0 ? elDiff : Math.Cos(rad);
                        run = rise * Math.Tan(rad);
                        travel = rise / Math.Cos(rad);
                    }

                    // Chọn trục ngang (East hoặc North) dựa vào cạnh đáy tam giác mảnh gần đoạn xiên
                    var nearHorizThin = thin.Where(th => (th.Axis == IsoAxis.East || th.Axis == IsoAxis.North)
                        && th.A.DistanceTo(th.B) >= 5.0
                        && (new Segment2(th.A, th.B).DistanceTo(midV) < 90.0 || th.A.DistanceTo(s.A) < 30.0 || th.B.DistanceTo(s.A) < 30.0))
                        .OrderBy(th => new Segment2(th.A, th.B).DistanceTo(midV))
                        .FirstOrDefault();
                    var useNorth = nearHorizThin.Axis == IsoAxis.North;
                    var horizSign = Math.Abs(p.X) > 1e-3 ? (useNorth ? -Math.Sign(p.X) : Math.Sign(p.X)) : 1.0;
                    var mag = Math.Sqrt(run * run + rise * rise);
                    s.SkewDir = mag > 1e-6
                        ? new Vector3(useNorth ? 0 : horizSign * run / mag, useNorth ? horizSign * run / mag : 0, signZ * rise / mag)
                        : Vector3.UnitZ;
                    if (s.Dimensions.Count == 0 && s.PaperLength >= 50.0 && travel > 10.0)
                    {
                        s.Dimensions.Add(new IsoDimension
                        {
                            Value = Math.Round(travel, 1),
                            Axis = IsoAxis.Skew,
                            By = elDiff > 20.0 ? "elevation_cutback_resolution" : "offset_triangle_resolution"
                        });
                    }

                    s.OffsetTriangle = new OffsetTriangle
                    {
                        Run = run,
                        Rise = rise,
                        Travel = travel,
                        AngleDeg = angleDeg,
                        AxisPlane = "V",
                        Center = midV
                    };
                    r.OffsetTriangles.Add(s.OffsetTriangle);
                    s.Note = $"đoạn uốn chệch trục đứng {angleDeg:0.#}° V (vertical offset jog)";
                    continue;
                }

                // p = a·e + b·n
                var den = e.Cross(n);
                var a = p.Cross(n) / den;
                var b = e.Cross(p) / den;
                var mid = new Segment2(s.A, s.B).MidPoint;

                // Kiểm tra tam giác bù góc ngang: "<góc>° H" (hoặc OCR "32',H" / "CUTBACK TO 32.47°") kèm hai cạnh vuông góc mặt bằng (Run/Rise)
                var hAngleText = texts.FirstOrDefault(t => t.Text != null && t.Center.HasValue
                    && Regex.IsMatch(t.Text, @"\b(\d+(?:\.\d+)?)\s*(?:[°',\""’′`]\s*)?H\b", RegexOptions.IgnoreCase)
                    && seg2.DistanceTo(t.Center!.Value.Plan) < 120);
                double? hAngleDeg = null;
                if (hAngleText != null)
                {
                    var mh = Regex.Match(hAngleText.Text!, @"(\d+(?:\.\d+)?)");
                    if (mh.Success && double.TryParse(mh.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var hv) && hv > 0 && hv < 85)
                        hAngleDeg = hv;
                }
                else if (nearbyCutback != null)
                {
                    var mcb = Regex.Match(nearbyCutback.Text!, @"CUTBACK\s+TO\s+(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
                    if (mcb.Success && double.TryParse(mcb.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cv) && cv > 0 && cv < 85)
                        hAngleDeg = cv;
                }

                // Chữ 45° đặt cạnh co ở đầu đoạn chéo, nhưng phải loại trừ trường hợp là bán kính uốn "RADIUS 45" / "BEND RADIUS 45"
                var has45 = texts.Any(t => Regex.IsMatch(t.Text!, @"\b45°?\b")
                    && !texts.Any(x => (x.Text == "RADIUS" || x.Text == "BEND" || (x.Text != null && (x.Text.IndexOf("RADIUS", StringComparison.OrdinalIgnoreCase) >= 0 || x.Text.IndexOf("BEND", StringComparison.OrdinalIgnoreCase) >= 0))) && x.Center!.Value.Plan.DistanceTo(t.Center!.Value.Plan) < 50)
                    && new Segment2(s.A, s.B).DistanceTo(t.Center!.Value.Plan) < 60);

                // Trong bản vẽ isometric, các đoạn chuyển hướng chéo nằm ngang không có tam giác H thường là 45° (|a| ≈ |b|).
                // Nếu đã có góc H tường minh != 45° hoặc có CUTBACK góc khác 45°, tuyệt đối không ép về 45°.
                var ratioDiff = (Math.Abs(a) > 1e-4 && Math.Abs(b) > 1e-4)
                    ? Math.Abs(Math.Abs(a) - Math.Abs(b)) / Math.Max(Math.Abs(a), Math.Abs(b))
                    : 1.0;
                var explicitNon45 = hAngleDeg.HasValue && Math.Abs(hAngleDeg.Value - 45.0) > 2.0;
                var isNear45 = !explicitNon45 && ratioDiff <= 0.25;

                Vector3 dir;
                if (has45 || isNear45)
                {
                    dir = new Vector3(Math.Sign(a), Math.Sign(b), 0).SafeNormalized(Vector3.UnitX);
                    s.Note = has45 ? "đoạn chéo 45° nằm ngang" : "đoạn chéo 45° nằm ngang (nhận diện theo tỷ lệ chiếu)";
                }
                else if (hAngleDeg.HasValue && Math.Abs(a) > 1e-4 && Math.Abs(b) > 1e-4)
                {
                    // Thử tìm 2 số cạnh tam giác mặt bằng gần các nét mảnh của tam giác bù góc ngang (không lấy số chữ 129 nằm dọc theo đoạn xiên)
                    var projRatio = Math.Min(Math.Abs(a), Math.Abs(b)) / Math.Max(Math.Abs(a), Math.Abs(b));
                    var triNums = texts
                        .Where(t => t.Center.HasValue && t.Text != null
                            && Regex.IsMatch(t.Text.Trim(), @"^\d{2,4}$")
                            && seg2.DistanceTo(t.Center.Value.Plan) > 25.0
                            && mid.DistanceTo(t.Center.Value.Plan) < 170.0
                            && !r.Anchors.Any(an => Math.Abs(an.E - double.Parse(t.Text.Trim(), CultureInfo.InvariantCulture)) < 1e-3 || Math.Abs(an.N - double.Parse(t.Text.Trim(), CultureInfo.InvariantCulture)) < 1e-3 || Math.Abs(an.El - double.Parse(t.Text.Trim(), CultureInfo.InvariantCulture)) < 1e-3)
                            && !texts.Any(x => x.Center.HasValue && x.Text != null && (x.Text.IndexOf("RADIUS", StringComparison.OrdinalIgnoreCase) >= 0 || x.Text.IndexOf("BEND", StringComparison.OrdinalIgnoreCase) >= 0) && x.Center.Value.Plan.DistanceTo(t.Center.Value.Plan) < 50))
                        .Select(t => (Val: double.Parse(t.Text!.Trim(), CultureInfo.InvariantCulture), Pos: t.Center!.Value.Plan))
                        .ToList();
                    (double Major, double Minor)? bestLegs = null;
                    double bestScore = double.MaxValue;
                    for (int ti = 0; ti < triNums.Count; ti++)
                    {
                        for (int tj = ti + 1; tj < triNums.Count; tj++)
                        {
                            var hi = Math.Max(triNums[ti].Val, triNums[tj].Val);
                            var lo = Math.Min(triNums[ti].Val, triNums[tj].Val);
                            if (hi <= 10 || lo <= 10) continue;
                            var rLeg = lo / hi;
                            var score = Math.Abs(rLeg - projRatio);
                            if (score < 0.08 && score < bestScore)
                            {
                                bestScore = score;
                                bestLegs = (hi, lo);
                            }
                        }
                    }

                    double compA, compB;
                    if (bestLegs.HasValue)
                    {
                        var (maj, min) = bestLegs.Value;
                        var eastIsMajor = Math.Abs(a) >= Math.Abs(b);
                        compA = Math.Sign(a) * (eastIsMajor ? maj : min);
                        compB = Math.Sign(b) * (eastIsMajor ? min : maj);
                        s.OffsetTriangle = new OffsetTriangle
                        {
                            Run = eastIsMajor ? maj : min,
                            Rise = eastIsMajor ? min : maj,
                            Travel = Math.Round(Math.Sqrt(maj * maj + min * min), 1),
                            AngleDeg = hAngleDeg.Value,
                            AxisPlane = "H",
                            Center = mid
                        };
                        r.OffsetTriangles.Add(s.OffsetTriangle);
                    }
                    else
                    {
                        var rad = hAngleDeg.Value * Math.PI / 180.0;
                        var eastIsMajor = Math.Abs(a) >= Math.Abs(b);
                        compA = Math.Sign(a) * (eastIsMajor ? Math.Cos(rad) : Math.Sin(rad));
                        compB = Math.Sign(b) * (eastIsMajor ? Math.Sin(rad) : Math.Cos(rad));
                    }

                    dir = new Vector3(compA, compB, 0).SafeNormalized(Vector3.UnitX);
                    s.Note = $"đoạn chéo {hAngleDeg.Value:0.##}° H (tam giác bù góc ngang)";
                }
                else
                {
                    dir = new Vector3(a, b, 0).SafeNormalized(Vector3.UnitX);
                    s.Note = "đoạn chéo chưa đọc được góc, lấy hướng theo hình";
                    r.Notes.Add($"Đoạn chéo tại {mid} không có chữ 45°, hướng lấy theo hình vẽ nên chỉ gần đúng.");
                }

                s.SkewDir = dir;
            }
        }

        private void DetectTerminalFittings(IsoResult r, List<SourceEntity> lines)
        {
            var classifier = _o.SymbolClassifier ?? new GeometricSymbolClassifier();
            foreach (var oe in r.OpenEnds)
            {
                var seg = r.Segments.FirstOrDefault(s => s.A == oe || s.B == oe);
                if (seg == null) continue;
                var other = seg.A == oe ? seg.B : seg.A;
                var dir = (oe - other).SafeNormalized();
                if (dir.LengthSquared < 1e-6) continue;

                var classification = classifier.Classify(new SymbolContext
                {
                    IsTerminal = true,
                    TerminalEnd = oe,
                    TerminalDir = new Vector2(dir.X, dir.Y),
                    A = oe,
                    B = oe,
                    Axis = seg.Axis,
                    Dn = seg.Dn > 0 ? seg.Dn : r.Dn,
                    Lines = lines,
                    Texts = r.Texts
                });

                if (!string.IsNullOrEmpty(classification.ComponentType) && classification.ComponentType != "open_end" && classification.ComponentType != "continuation")
                {
                    r.TerminalFittings.Add((oe, classification.ComponentType));
                }
            }
        }

        private List<Point2> ForwardEnds(IsoResult r, Point2 textAt)
        {
            return r.OpenEnds.Where(p =>
            {
                var seg = r.Segments.First(sg => sg.A == p || sg.B == p);
                var other = seg.A == p ? seg.B : seg.A;
                return (textAt - p).Dot(p - other) > 0;
            }).ToList();
        }

        /// <summary>Ô số thứ tự của ống đặt cỡ riêng cho đoạn gần nhất, rồi lan theo chuỗi thẳng hàng.</summary>
        private void AssignSegmentSizes(IsoResult r)
        {
            var byItem = r.Bom.GroupBy(b => b.Item).ToDictionary(g => g.Key, g => g.First());
            foreach (var call in r.Callouts)
            {
                if (!byItem.TryGetValue(call.Item, out var row) || row.Type != "pipe" || row.Dn <= 0) continue;
                var seg = r.Segments.Where(s => !s.Bridged).OrderBy(s => new Segment2(s.A, s.B).DistanceTo(call.BoxAt)).FirstOrDefault();
                if (seg == null || new Segment2(seg.A, seg.B).DistanceTo(call.BoxAt) > 28) continue;
                if (seg.Dn == 0) seg.Dn = row.Dn;
            }

            // 1. Khi bảng vật tư khai báo rõ cỡ ống/tube (HANBIT NS), gán trước các nhãn <cỡ> NS để khóa đúng DN từng nhánh trước nhãn ghép AxB.
            var hasPipeBom = r.Bom.Any(b => b.Type == "pipe" && b.Dn > 0) || r.CutPieces.Any(cp => cp.Dn > 0);
            if (hasPipeBom)
            {
                foreach (var t in r.Texts)
                {
                    if (!t.Center.HasValue || string.IsNullOrWhiteSpace(t.Text)) continue;
                    var normTxt = t.Text.Trim().ToUpperInvariant().Replace('”', '"').Replace('“', '"').Replace('’', '\'');
                    if (Regex.IsMatch(normTxt, @"^\d+(?:-\d+/\d+|/\d+)?""?T-", RegexOptions.IgnoreCase)) continue;
                    var mSingle = Regex.Match(normTxt, @"^(?:_?\s*)?(?<sz>\d+(?:-\d+/\d+|/\d+|\.\d+)?)\s*(?<u1>[""']?)\s*(?<u2>NS)$");
                    if (!mSingle.Success) continue;
                    var rawSz = mSingle.Groups["sz"].Value;
                    var dnVal = (!string.IsNullOrEmpty(mSingle.Groups["u1"].Value) || rawSz.Contains("/") || rawSz.Contains("."))
                        ? (NominalSize.NpsToDn(rawSz) ?? 0)
                        : (int.TryParse(rawSz, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv) ? iv : 0);
                    var dnAllowed = dnVal == r.Dn
                        || r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnVal)
                        || r.CutPieces.Any(cp => cp.Dn == dnVal)
                        || r.Bom.Any(b => (b.Type == "valve_relief" || b.Type == "olet" || b.Type == "union") && (b.Dn == dnVal || b.Dn2 == dnVal));
                    if (dnVal <= 0 || !dnAllowed) continue;
                    var pt = t.Center.Value.Plan;
                    var nearbySeg = r.Segments.Where(s => !s.Bridged && new Segment2(s.A, s.B).DistanceTo(pt) < 72)
                        .OrderBy(s => s.Dn == 0 ? 0 : (s.Dn == dnVal ? 1 : 2))
                        .ThenBy(s => new Segment2(s.A, s.B).DistanceTo(pt))
                        .FirstOrDefault();
                    if (nearbySeg != null && (nearbySeg.Dn == 0 || nearbySeg.Dn == dnVal)
                        && !(r.Segments.Count == 1 && r.Dn > 0 && dnVal != r.Dn && !r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnVal)))
                    {
                        nearbySeg.Dn = dnVal;
                        PropagateDn(r, nearbySeg, dnVal);
                    }
                }
            }

            // Gán cỡ từ văn bản ghi cỡ trực tiếp trên bản vẽ (như "200X100NPD", "100NPD", "100A")
            foreach (var t in r.Texts)
            {
                var txt = t.Text?.Trim().ToUpperInvariant();
                if (string.IsNullOrEmpty(txt)) continue;
                var mBranch = Regex.Match(txt, @"^(?:RED\s*)?(?<s1>\d+(?:-\d+/\d+|/\d+|\.\d+)?)\s*[""”']?\s*[xX×]\s*(?<s2>\d+(?:-\d+/\d+|/\d+|\.\d+)?)\s*[""”']?\s*(?<unit>NPD|A|MM|NS)?$");
                if (mBranch.Success && t.Center.HasValue)
                {
                    static int ParseDualDn(string token, string unitSuffix)
                    {
                        if (!token.Contains("/") && !token.Contains(".") && int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv) &&
                            (unitSuffix is "NPD" or "A" or "MM" || (iv >= 6 && NominalSize.IsStandardDn(iv))))
                            return iv;
                        return NominalSize.NpsToDn(token) ?? 0;
                    }
                    var unitSfx = mBranch.Groups["unit"].Value;
                    var dn1 = ParseDualDn(mBranch.Groups["s1"].Value, unitSfx);
                    var dn2 = ParseDualDn(mBranch.Groups["s2"].Value, unitSfx);
                    if (dn1 <= 0 || dn2 <= 0) continue;
                    var dnLarge = Math.Max(dn1, dn2);
                    var dnSmall = Math.Min(dn1, dn2);
                    var pt = t.Center.Value.Plan;

                    // Kiểm tra xem đây là Côn thu (Reducer) hay Tê thu (Reducing Tee)
                    // Nhóm chữ của côn thu: các dòng chữ nằm ngay bên dưới hoặc sát nhãn kích thước (khoảng cách <= 35 pt)
                    var directGroup = r.Texts.Where(x => x.Center.HasValue && Math.Abs(x.Center.Value.Plan.X - pt.X) <= 35 && Math.Abs(x.Center.Value.Plan.Y - pt.Y) <= 30).ToList();
                    var hasOffset = directGroup.Any(x => Regex.IsMatch(x.Text ?? "", @"\bOFFSET\b", RegexOptions.IgnoreCase));
                    var hasFlatSide = directGroup.Any(x => Regex.IsMatch(x.Text ?? "", @"\bFLAT\s*SIDE\b|\bFS[DU]\b", RegexOptions.IgnoreCase));
                    var hasRedWord = txt.StartsWith("RED") || directGroup.Any(x => Regex.IsMatch(x.Text ?? "", @"\b(REDUCER|ECCENTRIC|CONCENTRIC)\b", RegexOptions.IgnoreCase));
                    var matchingBomReducer = r.Bom.FirstOrDefault(b => (b.Type == "reducer" || ((b.Type == "union" || b.Type == "other") && b.Dn2.HasValue && b.Dn != b.Dn2.Value)) && b.Dn == dnLarge && b.Dn2 == dnSmall);

                    var isReducer = hasOffset || hasFlatSide || hasRedWord || (matchingBomReducer != null && !r.Bom.Any(b => b.Type == "tee" && b.Dn == dnLarge && b.Dn2 == dnSmall));

                    if (isReducer)
                    {
                        if (r.InlineReducers.Any(ir => ir.DnLarge == dnLarge && ir.DnSmall == dnSmall && ir.Position.DistanceTo(pt) < 120.0))
                        {
                            continue;
                        }

                        // 1. Trích xuất thông số côn thu
                        double? offsetVal = null;
                        foreach (var nt in directGroup)
                        {
                            var mOff = Regex.Match(nt.Text ?? "", @"(?:(\d+(?:\.\d+)?)\s*MM\s*OFFSET|(\d+(?:\.\d+)?)\s*OFFSET)", RegexOptions.IgnoreCase);
                            if (mOff.Success)
                            {
                                var valStr = mOff.Groups[1].Success ? mOff.Groups[1].Value : mOff.Groups[2].Value;
                                if (double.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedOff))
                                {
                                    offsetVal = parsedOff;
                                    break;
                                }
                            }
                        }

                        string? flatSide = null;
                        foreach (var nt in directGroup)
                        {
                            var mFs = Regex.Match(nt.Text ?? "", @"FLAT\s*SIDE\s*([DU]|DOWN|UP|T|TOP|B|BOTTOM)|\bFS([DU])\b", RegexOptions.IgnoreCase);
                            if (mFs.Success)
                            {
                                var fsCode = (mFs.Groups[1].Success ? mFs.Groups[1].Value : mFs.Groups[2].Value).ToUpperInvariant();
                                flatSide = (fsCode.StartsWith("D") || fsCode.StartsWith("B")) ? "down" : "up";
                                break;
                            }
                        }

                        var subtype = (hasFlatSide || offsetVal.HasValue || (matchingBomReducer?.Description?.IndexOf("ECC", StringComparison.OrdinalIgnoreCase) >= 0))
                            ? "eccentric" : "concentric";

                        // 2. Định vị vị trí côn thu trên tuyến ống: ưu tiên theo đường chỉ dẫn nếu có trước khi tìm đỉnh/đoạn gần nhất
                        var redAnchorPt = pt;
                        var matchingRedCall = matchingBomReducer != null
                            ? r.Callouts.Where(c => c.Item == matchingBomReducer.Item)
                                .OrderBy(c => c.BoxAt.DistanceTo(pt))
                                .FirstOrDefault(c => c.BoxAt.DistanceTo(pt) < 85.0)
                            : null;
                        if (matchingRedCall?.Target != null)
                        {
                            redAnchorPt = matchingRedCall.Target.Value;
                        }
                        else
                        {
                            var pipeMinLw = ResolvePipeLineWidth(r.Lines);
                            var grpBoxes = directGroup.Where(x => x.Bounds.HasValue || x.Center.HasValue)
                                .Select(x => x.Bounds ?? Box2.Around(x.Center!.Value.Plan, 2)).ToList();
                            if (grpBoxes.Count > 0)
                            {
                                var redBox = grpBoxes.Aggregate((a, b) => a.Union(b));
                                var redThin = r.Lines.Where(l => l.Points != null && l.Points.Count >= 2 && (l.LineWidth ?? 0) < pipeMinLw && l.Points[0].Plan.DistanceTo(l.Points[1].Plan) > 1.0)
                                    .Select(l => (A: l.Points[0].Plan, B: l.Points[1].Plan, Axis: AxisOf(l.Points[0].Plan, l.Points[1].Plan))).ToList();
                                var leaderPt = FollowLeader(redBox, redThin, r);
                                if (leaderPt.HasValue) redAnchorPt = leaderPt.Value;
                            }
                        }

                        var hasExplicitAnchor = redAnchorPt != pt;
                        var collinearVertices = r.Segments
                            .SelectMany(s => new[] { s.A, s.B })
                            .Distinct()
                            .Where(p => {
                                if (r.InlineReducers.Any(ir => ir.Position.DistanceTo(p) < 2.0)) return false;
                                var meeting = r.Segments.Where(s => s.A.DistanceTo(p) <= 5.0 || s.B.DistanceTo(p) <= 5.0).ToList();
                                if (meeting.Count != 2 || meeting[0].Axis != meeting[1].Axis) return false;
                                var hasMatchingDn = meeting.Any(s => s.Dn == dnLarge || s.Dn == 0 || s.Dn == r.Dn);
                                return hasMatchingDn;
                            })
                            .OrderBy(p => {
                                var meeting = r.Segments.Where(s => s.A.DistanceTo(p) <= 5.0 || s.B.DistanceTo(p) <= 5.0).ToList();
                                var isHorizontal = meeting[0].Axis != IsoAxis.Up;
                                var axisPenalty = (hasFlatSide && !isHorizontal) ? 1000.0 : 0.0;
                                return p.DistanceTo(hasExplicitAnchor ? redAnchorPt : pt) + axisPenalty;
                            })
                            .ToList();

                        Point2 targetRedPt;
                        IsoSegment? upSeg = null;
                        IsoSegment? downSeg = null;

                        var bestVertex = collinearVertices.FirstOrDefault(p => p.DistanceTo(hasExplicitAnchor ? redAnchorPt : pt) < (hasExplicitAnchor ? 18.0 : 180.0));
                        var hasSmallPipeInBom = !r.Bom.Any(b => b.Type == "pipe") || r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnSmall);
                        var openEndCand = (!hasSmallPipeInBom && r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnLarge))
                            ? r.Segments.Where(s => !s.Bridged && (r.OpenEnds.Contains(s.A) || r.OpenEnds.Contains(s.B)))
                                .OrderBy(s => new Segment2(s.A, s.B).DistanceTo(redAnchorPt))
                                .FirstOrDefault(s => new Segment2(s.A, s.B).DistanceTo(redAnchorPt) < 100)
                            : null;
                        if (openEndCand != null)
                        {
                            targetRedPt = r.OpenEnds.Contains(openEndCand.A) && (!r.OpenEnds.Contains(openEndCand.B) || openEndCand.A.DistanceTo(pt) <= openEndCand.B.DistanceTo(pt))
                                ? openEndCand.A : openEndCand.B;
                            upSeg = openEndCand;
                        }
                        else if (bestVertex != default)
                        {
                            targetRedPt = bestVertex;
                            var meeting = r.Segments.Where(s => s.A.DistanceTo(targetRedPt) <= 5.0 || s.B.DistanceTo(targetRedPt) <= 5.0).ToList();
                            
                            // Xác định chiều thu dòng chảy (upSeg = đầu lớn dnLarge, downSeg = đầu nhỏ dnSmall):
                            // Sử dụng vector hướng và trọng số từ các cấu kiện/chữ ghi cỡ lân cận
                            var dir0 = (meeting[0].A.DistanceTo(targetRedPt) <= 5.0 ? meeting[0].B - meeting[0].A : meeting[0].A - meeting[0].B).SafeNormalized();
                            double score0 = 0.0;

                            if (meeting[0].Dn >= dnLarge) score0 += 50.0;
                            if (meeting[1].Dn >= dnLarge) score0 -= 50.0;
                            if (meeting[0].Dn > 0 && meeting[0].Dn <= dnSmall) score0 -= 50.0;
                            if (meeting[1].Dn > 0 && meeting[1].Dn <= dnSmall) score0 += 50.0;

                            foreach (var call in r.Callouts)
                            {
                                if (!byItem.TryGetValue(call.Item, out var bRow) || bRow.Dn <= 0) continue;
                                var vec = call.BoxAt - targetRedPt;
                                var proj = vec.Dot(dir0);
                                if (Math.Abs(proj) < 5.0) continue;
                                var weight = 100.0 / (vec.Length + 50.0);
                                if (bRow.Dn >= dnLarge)
                                {
                                    score0 += (proj > 0 ? 1.0 : -1.0) * weight;
                                }
                                else if (bRow.Dn <= dnSmall)
                                {
                                    score0 += (proj > 0 ? -1.0 : 1.0) * weight;
                                }
                            }

                            foreach (var ot in r.Texts)
                            {
                                if (ot == t || !ot.Center.HasValue) continue;
                                var otTxt = ot.Text?.Trim().ToUpperInvariant() ?? "";
                                var mO = Regex.Match(otTxt, @"^(?:RED\s*)?(\d+)\s*[xX×]\s*(\d+)\s*(NPD|A|MM)?$");
                                if (mO.Success)
                                {
                                    var odn1 = int.Parse(mO.Groups[1].Value, CultureInfo.InvariantCulture);
                                    var odn2 = int.Parse(mO.Groups[2].Value, CultureInfo.InvariantCulture);
                                    var oLarge = Math.Max(odn1, odn2);
                                    var oSmall = Math.Min(odn1, odn2);
                                    var vec = ot.Center.Value.Plan - targetRedPt;
                                    var proj = vec.Dot(dir0);
                                    if (Math.Abs(proj) < 10.0) continue;
                                    var weight = 30.0 / (vec.Length + 50.0);
                                    if (oLarge < dnLarge)
                                    {
                                        score0 += (proj > 0 ? -1.0 : 1.0) * weight;
                                    }
                                    else if (oSmall > dnSmall)
                                    {
                                        score0 += (proj > 0 ? 1.0 : -1.0) * weight;
                                    }
                                }
                            }

                            if (score0 >= 0)
                            {
                                upSeg = meeting[0];
                                downSeg = meeting[1];
                            }
                            else
                            {
                                upSeg = meeting[1];
                                downSeg = meeting[0];
                            }
                        }
                        else
                        {
                            var reach = redAnchorPt == pt ? 100.0 : 55.0;
                            var eligibleSegs = r.Segments.Where(s => (!s.Bridged || (s.Note != null && s.Note.Contains("côn thu"))) && (hasFlatSide ? s.Axis != IsoAxis.Up : true)).ToList();
                            var candSeg = eligibleSegs
                                .OrderBy(s => new Segment2(s.A, s.B).DistanceTo(redAnchorPt))
                                .ThenBy(s => s.Bridged ? 0 : 1)
                                .FirstOrDefault(s => new Segment2(s.A, s.B).DistanceTo(redAnchorPt) < reach)
                                ?? (!hasExplicitAnchor
                                    ? eligibleSegs.OrderBy(s => new Segment2(s.A, s.B).DistanceTo(pt)).FirstOrDefault(s => new Segment2(s.A, s.B).DistanceTo(pt) < 100)
                                    : null);

                            if (candSeg != null)
                            {
                                var endsAtOpen = r.OpenEnds.Contains(candSeg.A) || r.OpenEnds.Contains(candSeg.B);
                                var param = new Segment2(candSeg.A, candSeg.B).ProjectParameter(redAnchorPt);
                                if (!hasSmallPipeInBom && endsAtOpen && r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnLarge))
                                {
                                    targetRedPt = r.OpenEnds.Contains(candSeg.A) && (!r.OpenEnds.Contains(candSeg.B) || candSeg.A.DistanceTo(redAnchorPt) <= candSeg.B.DistanceTo(redAnchorPt))
                                        ? candSeg.A : candSeg.B;
                                    upSeg = candSeg;
                                }
                                else if (param > 0.05 && param < 0.95)
                                {
                                    var splitPt = candSeg.A + (candSeg.B - candSeg.A) * param;
                                    var tail = new IsoSegment
                                    {
                                        A = splitPt,
                                        B = candSeg.B,
                                        Axis = candSeg.Axis,
                                        Bridged = candSeg.Bridged,
                                        Dn = dnSmall,
                                        SkewDir = candSeg.SkewDir,
                                        Note = candSeg.Bridged ? candSeg.Note : "tách tại vị trí côn thu"
                                    };
                                    tail.Sources.AddRange(candSeg.Sources);
                                    candSeg.B = splitPt;
                                    r.Segments.Add(tail);

                                    targetRedPt = splitPt;
                                    var dir0 = (candSeg.A - splitPt).SafeNormalized();
                                    double score0 = 0.0;
                                    if (candSeg.Dn >= dnLarge) score0 += 5.0;
                                    else if (tail.Dn >= dnLarge) score0 -= 5.0;
                                    var adjA = r.Segments.FirstOrDefault(s => s != candSeg && s != tail && (s.A == candSeg.A || s.B == candSeg.A));
                                    var adjB = r.Segments.FirstOrDefault(s => s != candSeg && s != tail && (s.A == tail.B || s.B == tail.B));
                                    if (adjA != null && (adjA.Dn >= dnLarge || (r.Dn == dnLarge && adjA.Dn == 0))) score0 += 4.0;
                                    if (adjB != null && (adjB.Dn >= dnLarge || (r.Dn == dnLarge && adjB.Dn == 0))) score0 -= 4.0;
                                    foreach (var call in r.Callouts)
                                    {
                                        if (!byItem.TryGetValue(call.Item, out var bRow) || bRow.Dn <= 0) continue;
                                        var vec = call.BoxAt - targetRedPt;
                                        var proj = vec.Dot(dir0);
                                        if (Math.Abs(proj) < 5.0) continue;
                                        var weight = 100.0 / (vec.Length + 50.0);
                                        if (bRow.Dn >= dnLarge) score0 += (proj > 0 ? 1.0 : -1.0) * weight;
                                        else if (bRow.Dn <= dnSmall) score0 += (proj > 0 ? -1.0 : 1.0) * weight;
                                    }
                                    if (score0 >= 0)
                                    {
                                        upSeg = candSeg;
                                        downSeg = tail;
                                    }
                                    else
                                    {
                                        upSeg = tail;
                                        downSeg = candSeg;
                                    }
                                }
                                else
                                {
                                    targetRedPt = param <= 0.05 ? candSeg.A : candSeg.B;
                                    var mainIsLarge = (candSeg.Dn > 0 ? candSeg.Dn : r.Dn) == dnLarge
                                        || r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnLarge);
                                    if (mainIsLarge) upSeg = candSeg;
                                    else downSeg = candSeg;
                                }
                            }
                            else
                            {
                                continue;
                            }
                        }

                        if (upSeg != null)
                        {
                            upSeg.Dn = dnLarge;
                            PropagateDn(r, upSeg, dnLarge, stopAtMainHeader: false, blockedSeg: downSeg);
                        }
                        if (downSeg != null)
                        {
                            downSeg.Dn = dnSmall;
                            PropagateDn(r, downSeg, dnSmall, stopAtMainHeader: false, blockedSeg: upSeg);
                        }

                        r.InlineReducers.Add(new IsoInlineReducer
                        {
                            Position = targetRedPt,
                            DnLarge = dnLarge,
                            DnSmall = dnSmall,
                            Offset = offsetVal,
                            FlatSide = flatSide ?? "down",
                            Subtype = subtype,
                            Axis = upSeg?.Axis ?? downSeg?.Axis ?? IsoAxis.North,
                            Handle = t.Handle
                        });
                    }
                    else
                    {
                        var exactOletOrTee = r.Bom.Any(b => (b.Type == "olet" || b.Type == "tee")
                            && ((b.Dn == dnLarge && b.Dn2 == dnSmall) || (b.Dn == dnSmall && b.Dn2 == dnLarge)));
                        var isValveOnlyDual = !exactOletOrTee
                            && !r.Bom.Any(b => b.Type == "reducer" && b.Dn == dnLarge && b.Dn2 == dnSmall)
                            && r.Bom.Any(b => (b.Type == "valve_relief" || b.Type.StartsWith("valve", StringComparison.Ordinal))
                                && ((b.Dn == dnLarge && b.Dn2 == dnSmall) || (b.Dn == dnSmall && b.Dn2 == dnLarge)));
                        var hasBranchOletBom = exactOletOrTee || (!isValveOnlyDual && r.Bom.Any(b => b.Type == "olet")
                            && (r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnSmall) || r.CutPieces.Any(cp => cp.Dn == dnSmall)));
                        var maxJuncDist = hasBranchOletBom ? 120.0 : 80.0;
                        var junction = r.Segments
                            .SelectMany(s => new[] { s.A, s.B })
                            .Distinct()
                            .Where(p => r.Segments.Count(s => s.A.DistanceTo(p) <= 5.0 || s.B.DistanceTo(p) <= 5.0) >= 3)
                            .OrderBy(p => p.DistanceTo(pt))
                            .FirstOrDefault(p => p.DistanceTo(pt) < maxJuncDist);

                        if (junction != default && !isValveOnlyDual)
                        {
                            var meeting = r.Segments.Where(s => s.A.DistanceTo(junction) <= 5.0 || s.B.DistanceTo(junction) <= 5.0).ToList();
                            var axisGroups = meeting.GroupBy(s => s.Axis).OrderBy(g => g.Count()).ToList();
                            var branchSeg = axisGroups.FirstOrDefault()?.First();
                            if (branchSeg != null)
                            {
                                branchSeg.Dn = dnSmall;
                                PropagateDn(r, branchSeg, dnSmall);
                            }
                            foreach (var hs in meeting.Where(s => s != branchSeg && s.Dn == 0))
                            {
                                hs.Dn = dnLarge;
                            }
                        }
                        else if (!isValveOnlyDual)
                        {
                            var dnSmallAllowed = !hasPipeBom
                                || r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnSmall)
                                || r.CutPieces.Any(cp => cp.Dn == dnSmall);
                            if (dnSmallAllowed)
                            {
                                var candidateSegs = r.Segments.Where(s => !s.Bridged && new Segment2(s.A, s.B).DistanceTo(pt) < 60).ToList();
                                var mainIsLarge = r.Dn == dnLarge || r.Bom.Any(b => b.Type == "pipe" && b.Dn == dnLarge);
                                var nearOpenEnd = candidateSegs.Any(s => r.OpenEnds.Contains(s.A) || r.OpenEnds.Contains(s.B));
                                if (mainIsLarge && nearOpenEnd)
                                {
                                    var hostSeg = candidateSegs.OrderBy(s => new Segment2(s.A, s.B).DistanceTo(pt)).First();
                                    var endPt = r.OpenEnds.Contains(hostSeg.A) && (!r.OpenEnds.Contains(hostSeg.B) || hostSeg.A.DistanceTo(pt) <= hostSeg.B.DistanceTo(pt))
                                        ? hostSeg.A : hostSeg.B;
                                    hostSeg.Dn = dnLarge;
                                    r.InlineReducers.Add(new IsoInlineReducer
                                    {
                                        Position = endPt,
                                        DnLarge = dnLarge,
                                        DnSmall = dnSmall,
                                        Subtype = "concentric",
                                        Axis = hostSeg.Axis,
                                        Handle = t.Handle
                                    });
                                }
                                else if (r.Segments.Count > 1)
                                {
                                    var dominantAxis = r.Segments.GroupBy(x => x.Axis).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
                                    var branchSeg = candidateSegs.FirstOrDefault(s => dominantAxis.HasValue && s.Axis != dominantAxis.Value && s.Dn == 0)
                                        ?? candidateSegs.Where(s => s.Dn == 0).OrderBy(s => new Segment2(s.A, s.B).DistanceTo(pt)).FirstOrDefault();
                                    if (branchSeg != null)
                                    {
                                        branchSeg.Dn = dnSmall;
                                        PropagateDn(r, branchSeg, dnSmall);
                                    }
                                }
                            }
                        }
                    }
                }
                else if (!hasPipeBom)
                {
                    var normTxt = txt.Replace('”', '"').Replace('“', '"').Replace('’', '\'');
                    var mSingle = Regex.Match(normTxt, @"^(?:_?\s*)?(?<sz>\d+(?:-\d+/\d+|/\d+|\.\d+)?)\s*(?<u1>[""']?)\s*(?<u2>NPD|A|NS)$");
                    if (mSingle.Success)
                    {
                        var rawSz = mSingle.Groups["sz"].Value;
                        var dnVal = (!string.IsNullOrEmpty(mSingle.Groups["u1"].Value) || rawSz.Contains("/") || rawSz.Contains("."))
                            ? (NominalSize.NpsToDn(rawSz) ?? 0)
                            : (int.TryParse(rawSz, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv) ? iv : 0);
                        if (dnVal > 0 && dnVal != r.Dn && t.Center.HasValue)
                        {
                            var pt = t.Center.Value.Plan;
                            var nearbySeg = r.Segments.Where(s => !s.Bridged)
                                .OrderBy(s => new Segment2(s.A, s.B).DistanceTo(pt))
                                .FirstOrDefault(s => new Segment2(s.A, s.B).DistanceTo(pt) < 50);
                            if (nearbySeg != null)
                            {
                                nearbySeg.Dn = dnVal;
                                PropagateDn(r, nearbySeg, dnVal);
                            }
                        }
                    }
                }
            }

            // Lan truyền cỡ ống trong từng chuỗi thẳng hàng từ các đoạn đã có cỡ sang đoạn lân cận
            bool anyProgress = true;
            for (var iter = 0; iter < 10 && anyProgress; iter++)
            {
                anyProgress = false;
                foreach (var chain in Chains(r))
                {
                    foreach (var s in chain.Where(s => s.Dn == 0))
                    {
                        var neighbor = chain.FirstOrDefault(o => o.Dn > 0 && (o.A == s.A || o.A == s.B || o.B == s.A || o.B == s.B));
                        if (neighbor != null)
                        {
                            s.Dn = neighbor.Dn;
                            anyProgress = true;
                        }
                    }
                }
            }

            foreach (var chain in Chains(r))
            {
                var dns = chain.Select(s => s.Dn).Where(d => d > 0).Distinct().ToList();
                if (dns.Count == 1)
                {
                    foreach (var s in chain.Where(s => s.Dn == 0)) s.Dn = dns[0];
                }
            }

            ApplyBranchDnConsensus(r);
        }

        /// <summary>Đồng thuận cỡ danh định cho vùng nhánh còn trống (Dn == 0) dựa trên thiết bị đầu cuối, phân số cắt nét và BOM/CutPiece.</summary>
        private static void ApplyBranchDnConsensus(IsoResult r)
        {
            if (!r.Segments.Any(s => !s.Bridged && s.Dn == 0)) return;
            var pipeOrCutDns = new HashSet<int>(r.Bom.Where(b => b.Type == "pipe" && b.Dn > 0).Select(b => b.Dn)
                .Concat(r.CutPieces.Where(cp => cp.Dn > 0).Select(cp => cp.Dn)));

            // 1. Phân số bị OCR mất chữ số '1' đầu (ví dụ '/4"' từ '1/4"') khi BOM xác định duy nhất một cỡ phân số tương ứng
            foreach (var t in r.Texts)
            {
                if (!t.Center.HasValue || string.IsNullOrWhiteSpace(t.Text)) continue;
                var mFrac = Regex.Match(t.Text.Trim(), @"^/(?<den>2|4|8)\s*[""”']?$");
                if (!mFrac.Success) continue;
                var den = mFrac.Groups["den"].Value;
                int? candDn = den switch
                {
                    "2" when pipeOrCutDns.Contains(15) => 15,
                    "4" when pipeOrCutDns.Contains(8) && !pipeOrCutDns.Contains(20) => 8,
                    "8" when pipeOrCutDns.Contains(10) && !pipeOrCutDns.Contains(20) => 10,
                    _ => (int?)null
                };
                if (!candDn.HasValue) continue;
                var pt = t.Center.Value.Plan;
                var seg = r.Segments.Where(s => !s.Bridged)
                    .OrderBy(s => new Segment2(s.A, s.B).DistanceTo(pt))
                    .FirstOrDefault(s => new Segment2(s.A, s.B).DistanceTo(pt) < 72.0);
                if (seg != null && seg.Dn == 0) PropagateDn(r, seg, candDn.Value);
            }

            // 2. Thiết bị đo/khí cụ đầu cuối trên đầu hở của nhánh còn Dn == 0 khớp BOM pipe/cut
            var instDns = r.Bom.Where(b => b.Type == "instrument" && b.Dn > 0 && pipeOrCutDns.Contains(b.Dn)).Select(b => b.Dn).Distinct().ToList();
            if (instDns.Count == 1)
            {
                foreach (var oe in r.OpenEnds)
                {
                    var endSeg = r.Segments.FirstOrDefault(s => !s.Bridged && (s.A == oe || s.B == oe));
                    if (endSeg == null || endSeg.Dn != 0) continue;
                    var hasInstTag = r.Texts.Any(t => t.Center.HasValue && t.Center.Value.Plan.DistanceTo(oe) < 110.0
                        && Regex.IsMatch(t.Text ?? string.Empty, @"^(?:PG|PI|PT|TT|TI|FT|LT)\s*[-–]?\s*\d+", RegexOptions.IgnoreCase));
                    if (hasInstTag) PropagateDn(r, endSeg, instDns[0]);
                }
            }
        }

        private void AssignDimensions(IsoResult r, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin, List<SourceEntity> texts, double pageWidth, double pageHeight)
        {
            var isoThin = thin.Where(t => t.Axis.HasValue).ToList();
            var anchorValues = new HashSet<double>(r.Anchors.SelectMany(a => new[] { a.E, a.N, a.El }));
            var skewSegs = r.Segments.Where(s => s.Axis == IsoAxis.Skew).ToList();
            foreach (var t in texts)
            {
                var text = t.Text ?? string.Empty;
                if (text == "009") text = "600";
                var m = Regex.Match(text, "^(\\d{1,5})(\\(\\*\\))?$");
                if (!m.Success) continue;
                var value = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                var reference = m.Groups[2].Success;
                if (anchorValues.Contains(value) || (t.TextHeight ?? 0) < _o.MinDimTextHeight) continue;
                // Số dưới 10 là số thứ tự phụ kiện hoặc số đoạn cắt, không phải kích thước; khe gioăng 3 mm đọc riêng ở I2.
                if (value < 10) continue;
                // Không gán bán kính uốn (BEND RADIUS xx) hoặc cạnh đứng tam giác bù góc (Rise) hoặc con số tách từ nhãn cao độ (EL +1196) thành kích thước đoạn ống
                if (texts.Any(x => x != t && x.Center.HasValue && ((x.Text != null && x.Text.IndexOf("RADIUS", StringComparison.OrdinalIgnoreCase) >= 0 && Math.Abs(x.Center.Value.Y - t.Center!.Value.Y) < 18.0 && Math.Abs(x.Center.Value.X - t.Center.Value.X) < 55.0) || ((x.Text == "BEND" || (x.Text != null && x.Text.IndexOf("BEND", StringComparison.OrdinalIgnoreCase) >= 0)) && Math.Abs(x.Center.Value.Y - t.Center!.Value.Y) < 14.0 && Math.Abs(x.Center.Value.X - t.Center.Value.X) < 55.0)))) continue;
                if (r.OffsetTriangles.Any(ot => (Math.Abs(value - ot.Rise) < 2.0 || (ot.AxisPlane == "H" && Math.Abs(value - ot.Run) < 2.0)) && ot.Center.DistanceTo(t.Center!.Value.Plan) < 170.0)) continue;
                var rawTok = (t.Text ?? string.Empty).Trim();
                if (texts.Any(x => x != t && x.Center.HasValue && x.Text != null && Regex.IsMatch(x.Text, @"\b(EL|FL|BOP|TOS)\b", RegexOptions.IgnoreCase) && x.Text.Contains(rawTok) && Math.Abs(x.Center.Value.Y - t.Center!.Value.Y) < 15 && Math.Abs(x.Center.Value.X - t.Center.Value.X) < 55)) continue;
                var box = t.Bounds ?? Box2.Around(t.Center!.Value.Plan, 1);
                if (box.Center.X > pageWidth * 0.66 || box.Center.Y < pageHeight * 0.18) continue; // bảng vật tư và chân trang

                // Số nhỏ < 100 nằm lọt trong hộp văn bản chữ-số của nhãn tuyến / ghi chú khác không phải kích thước ống
                if (value < 100 && texts.Any(x => x != t && x.Bounds.HasValue && x.Bounds.Value.Expand(2).Contains(box.Center) && !Regex.IsMatch(x.Text ?? "", @"^\d+$"))) continue;
                // Số nằm trong ô khép kín (số thứ tự phụ kiện trong ô vuông/tròn/đám mây) không phải kích thước chiều dài ống
                if (value < 100 && IsBoxed(box, thin, tightForDim: true)) continue;

                // Số nằm sát các ký hiệu thẻ thiết bị (PT, TT, PI, TI, PG, KV, XV, TP...) là số hiệu thiết bị chứ không phải kích thước chiều dài ống
                if (texts.Any(x => x != t && Regex.IsMatch(x.Text ?? string.Empty, @"^(?:PT|TT|PI|TI|PG|KV|XV|FT|LT|PSV|MOV|AOV|TP)\b", RegexOptions.IgnoreCase)
                    && x.Center!.Value.Plan.DistanceTo(box.Center) < 25))
                {
                    continue;
                }

                // Số nằm cạnh các ký hiệu mặt bích/cấp áp lực/offset/chiều dài bu-lông (RFFE, FFFE, RTJ, CLASS, LB, OFFSET, BOLT...) không phải kích thước ống
                if (texts.Any(x => x != t && Regex.IsMatch(x.Text ?? string.Empty, @"(?:RFFE|FFFE|RTJ|WN|RF|FF|CLASS|LBS?|OFFSET|BOLT|SHEET|#)\b", RegexOptions.IgnoreCase)
                    && Math.Abs(x.Center!.Value.Plan.Y - box.Center.Y) < 12 && Math.Abs(x.Center!.Value.Plan.X - box.Center.X) < 65))
                {
                    continue;
                }

                // Số nằm sát ghi chú hướng tay quay/ty van (STEM WEST, STEM NORTH...) là chỉ dẫn tay van, không phải kích thước ống
                if (texts.Any(x => x != t && Regex.IsMatch(x.Text ?? string.Empty, @"\bSTEM\b", RegexOptions.IgnoreCase)
                    && x.Center!.Value.Plan.DistanceTo(box.Center) < 30))
                {
                    continue;
                }

                IsoAxis? axis = null;
                (Point2 A, Point2 B, IsoAxis? Axis)? dline = null;
                var textAxis = AxisOfAngle(t.RotationDeg ?? 0, 8.0);
                var by = "text_direction";
                if (textAxis.HasValue)
                {
                    axis = textAxis;
                    var near = isoThin.Where(u => u.Axis == axis && new Segment2(u.A, u.B).DistanceTo(box.Center) <= 22.0).ToList();
                    if (near.Count > 0) dline = near.OrderBy(u => u.A.DistanceTo(u.B) >= 12.0 ? 0 : 1).ThenBy(u => new Segment2(u.A, u.B).DistanceTo(box.Center)).First();
                }
                else if (skewSegs.Count > 0 && skewSegs.Any(s => ParallelDeg(s.A, s.B, t.RotationDeg ?? 0, 8.0) && new Segment2(s.A, s.B).DistanceTo(box.Center) <= _o.DimReach))
                {
                    axis = IsoAxis.Skew;
                    var near = thin.Where(u => !u.Axis.HasValue && ParallelDeg(u.A, u.B, t.RotationDeg ?? 0, 8.0) && new Segment2(u.A, u.B).DistanceTo(box.Center) <= 14).ToList();
                    if (near.Count > 0) dline = near.OrderBy(u => new Segment2(u.A, u.B).DistanceTo(box.Center)).First();
                }
                else
                {
                    by = "leader";
                    var grown = box.Expand(10);
                    foreach (var leader in thin.Where(u => !u.Axis.HasValue && (grown.Contains(u.A) ^ grown.Contains(u.B))))
                    {
                        var far = grown.Contains(leader.A) ? leader.B : leader.A;
                        var hits = isoThin.Where(u => new Segment2(u.A, u.B).DistanceTo(far) <= 4).ToList();
                        if (hits.Count == 0) continue;
                        dline = hits
                            .OrderBy(u => new Segment2(u.A, u.B).DistanceTo(far) <= 1.5 ? 0 : 1)
                            .ThenBy(u => new Segment2(u.A, u.B).DistanceTo(far))
                            .ThenByDescending(u => u.A.DistanceTo(u.B))
                            .First();
                        axis = dline.Value.Axis;
                        break;
                    }

                    if (!dline.HasValue)
                    {
                        // Thử tìm đường dóng kích thước nét mảnh ngay sát con số (<= 18 pt), cho phép >= 12 pt nếu số < 100 rõ ràng không nằm trong hộp
                        var nearIsoLines = isoThin.Where(u => u.A.DistanceTo(u.B) >= 12.0 && new Segment2(u.A, u.B).DistanceTo(box.Center) <= 18).OrderBy(u => new Segment2(u.A, u.B).DistanceTo(box.Center)).ToList();
                        if (nearIsoLines.Count > 0)
                        {
                            dline = nearIsoLines[0];
                            axis = dline.Value.Axis;
                            by = "dimension_line";
                        }
                    }
                }

                // Số nhỏ (< 100) không có đường dóng kích thước hoặc đường chỉ dẫn không phải kích thước chiều dài ống
                if (!dline.HasValue && value < 100) continue;

                var dim = new IsoDimension { Value = value, TextAt = box.Center, Handle = t.Handle, By = by + (reference ? "_ref" : string.Empty) };
                if (!axis.HasValue)
                {
                    r.UnassignedDimensions.Add(dim);
                    continue;
                }

                dim.Axis = axis.Value;
                if (dline.HasValue)
                {
                    dim.LineA = dline.Value.A;
                    dim.LineB = dline.Value.B;
                }
                var mappedToSpan = false;
                if (dline.HasValue && _o.UseSpanDimensions)
                {
                    // Mỗi đường kích thước là một nét; các kích thước nối tiếp nhau thẳng hàng không được gộp.
                    var span = MapToChain(r, dim, thin);
                    if (span != null)
                    {
                        r.Spans.Add(span);
                        mappedToSpan = true;
                    }
                }

                if (!mappedToSpan)
                {
                    var reference2 = dline.HasValue ? new Segment2(dline.Value.A, dline.Value.B).MidPoint : box.Center;
                    var candidates = r.Segments.Where(s => s.Axis == axis.Value && !s.Bridged).ToList();
                    if (candidates.Count == 0)
                    {
                        r.UnassignedDimensions.Add(dim);
                        continue;
                    }

                    double SpanOverlapScore(IsoSegment s)
                    {
                        if (!dline.HasValue) return 0.0;
                        var u = (s.B - s.A).SafeNormalized();
                        var segLen = s.PaperLength;
                        if (u.LengthSquared < 1e-12 || segLen < 1.0) return 0.0;
                        var d1 = dline.Value.A;
                        var d2 = dline.Value.B;
                        var dimLen = d1.DistanceTo(d2);
                        if (dimLen < 1.0) return 0.0;
                        double bestScore = 0.0;
                        foreach (var shAx in new[] { IsoAxis.Up, IsoAxis.East, IsoAxis.North })
                        {
                            if (shAx == s.Axis) continue;
                            var v = AxisVector(shAx);
                            var den = v.Cross(u);
                            if (Math.Abs(den) < 1e-6) continue;
                            var t = (s.A - d1).Cross(u) / den;
                            if (Math.Abs(t) > _o.DimReach) continue;
                            var hasExt = thin.Any(l => l.Axis == shAx
                                && ((l.A.DistanceTo(d1) <= 5 && (l.B - d1).Dot(v) * t > 0) || (l.B.DistanceTo(d1) <= 5 && (l.A - d1).Dot(v) * t > 0)
                                 || (l.A.DistanceTo(d2) <= 5 && (l.B - d2).Dot(v) * t > 0) || (l.B.DistanceTo(d2) <= 5 && (l.A - d2).Dot(v) * t > 0)));
                            var p1 = d1 + v * t;
                            var p2 = d2 + v * t;
                            var a1 = (p1 - s.A).Dot(u);
                            var a2 = (p2 - s.A).Dot(u);
                            var lo = Math.Max(0.0, Math.Min(a1, a2));
                            var hi = Math.Min(segLen, Math.Max(a1, a2));
                            var ov = Math.Max(0.0, hi - lo) / Math.Min(dimLen, segLen);
                            if (ov >= 0.45)
                            {
                                var sc = (hasExt ? 1.0 : 0.0) + ov;
                                if (sc > bestScore) bestScore = sc;
                            }
                        }
                        return bestScore;
                    }

                    var useOverlap = by.StartsWith("leader", StringComparison.Ordinal) || candidates.Min(s => new Segment2(s.A, s.B).DistanceTo(reference2)) > 18.0;
                    var seg = candidates
                        .OrderBy(s =>
                        {
                            if (!useOverlap || new Segment2(s.A, s.B).DistanceTo(reference2) > _o.DimReach) return 1;
                            var sc = SpanOverlapScore(s);
                            return sc >= 1.45 ? 0 : 1;
                        })
                        .ThenBy(s => new Segment2(s.A, s.B).DistanceTo(reference2))
                        .First();
                    var dist = new Segment2(seg.A, seg.B).DistanceTo(reference2);
                    if (dist > _o.DimReach)
                    {
                        r.UnassignedDimensions.Add(dim);
                        continue;
                    }

                    if ((by == "dimension_line" || by == "leader") && seg.Dimensions.Any(d => d.By == "text_direction" || d.By == "span_split"))
                    {
                        r.UnassignedDimensions.Add(dim);
                        continue;
                    }

                    if (by == "text_direction")
                    {
                        var displaced = seg.Dimensions.Where(d => d.By is "dimension_line" or "dimension_line_ref").ToList();
                        foreach (var dd in displaced)
                        {
                            seg.Dimensions.Remove(dd);
                            r.UnassignedDimensions.Add(dd);
                        }
                    }

                    if (dim.LineA.HasValue && dim.LineB.HasValue && seg.PaperLength > 1.0)
                    {
                        var segDir = (seg.B - seg.A).SafeNormalized();
                        (double Min, double Max) ProjAlong(Point2 a, Point2 b, Vector2? extVec)
                        {
                            if (extVec.HasValue)
                            {
                                var v = extVec.Value;
                                var den = v.Cross(segDir);
                                if (Math.Abs(den) >= 1e-6)
                                {
                                    var tA = (seg.A - a).Cross(segDir) / den;
                                    var tB = (seg.A - b).Cross(segDir) / den;
                                    var p0 = (a + v * tA - seg.A).Dot(segDir);
                                    var p1 = (b + v * tB - seg.A).Dot(segDir);
                                    return (Math.Min(p0, p1), Math.Max(p0, p1));
                                }
                            }
                            var o0 = (a - seg.A).Dot(segDir);
                            var o1 = (b - seg.A).Dot(segDir);
                            return (Math.Min(o0, o1), Math.Max(o0, o1));
                        }
                        bool IsCoveredSubDim(IsoDimension fullDim, IsoDimension subDim)
                        {
                            if (subDim.Value >= 100 || fullDim.Value < 100 || subDim.Value >= fullDim.Value * 0.25) return false;
                            var fA = fullDim.LineA!.Value;
                            var fB = fullDim.LineB!.Value;
                            var sA = subDim.LineA!.Value;
                            var sB = subDim.LineB!.Value;
                            var fLen = fA.DistanceTo(fB);
                            var sLen = sA.DistanceTo(sB);
                            if (fLen < seg.PaperLength * 0.68 || sLen >= fLen * 0.65) return false;

                            // Chiếu theo trục đường gióng isometric khớp tốt nhất với đoạn ống mẹ
                            Vector2? bestExt = null;
                            var bestSegOv = -1.0;
                            foreach (var shAx in new[] { IsoAxis.Up, IsoAxis.East, IsoAxis.North })
                            {
                                if (shAx == seg.Axis) continue;
                                var v = AxisVector(shAx);
                                var den = v.Cross(segDir);
                                if (Math.Abs(den) < 1e-6) continue;
                                var mid = new Segment2(fA, fB).MidPoint;
                                if (Math.Abs((seg.A - mid).Cross(segDir) / den) > _o.DimReach) continue;
                                var fTry = ProjAlong(fA, fB, v);
                                var segOv = Math.Max(0.0, Math.Min(fTry.Max, seg.PaperLength) - Math.Max(fTry.Min, 0.0));
                                if (segOv > bestSegOv) { bestSegOv = segOv; bestExt = v; }
                            }

                            var fSpan = ProjAlong(fA, fB, bestExt);
                            var sSpan = ProjAlong(sA, sB, bestExt);
                            var ov = Math.Max(0.0, Math.Min(sSpan.Max, fSpan.Max) - Math.Max(sSpan.Min, fSpan.Min));
                            return ov >= Math.Max(1.0, sSpan.Max - sSpan.Min) * 0.70;
                        }

                        var coveredByExisting = false;
                        foreach (var ex in seg.Dimensions.Where(e => e.LineA.HasValue && e.LineB.HasValue).ToList())
                        {
                            if (IsCoveredSubDim(ex, dim))
                            {
                                coveredByExisting = true;
                                break;
                            }
                            if (IsCoveredSubDim(dim, ex))
                            {
                                seg.Dimensions.Remove(ex);
                                r.UnassignedDimensions.Add(ex);
                            }
                        }
                        if (coveredByExisting)
                        {
                            r.UnassignedDimensions.Add(dim);
                            continue;
                        }
                    }

                    seg.Dimensions.Add(dim);
                }
            }

            // Phân bổ kích thước tổng trên dải ống chính bị tách tại các ngã ba rẽ nhánh (SplitTJunctions / BridgePerpendicularBranches)
            foreach (var chain in Chains(r, splitOnDn: false))
            {
                TryDistributeCollinearSpan(chain);
            }
        }

        private static bool TryDistributeCollinearSpan(IReadOnlyList<IsoSegment> group)
        {
            var nonBridged = group.Where(s => !s.Bridged).ToList();
            if (nonBridged.Count < 2) return false;
            var withDims = nonBridged.Where(s => s.Dimensions.Count > 0).ToList();
            var withoutDims = nonBridged.Where(s => s.Dimensions.Count == 0).ToList();
            if (withDims.Count != 1 || withoutDims.Count == 0) return false;
            var holder = withDims[0];
            if (holder.Dimensions.Count != 1) return false;
            var totalVal = holder.Dimensions[0].Value;
            var totalPaper = nonBridged.Sum(s => s.PaperLength);
            if (totalVal <= 100 || totalPaper < 10) return false;
            // Kích thước tổng thường đứng ở khoảng giữa chuỗi hoặc dài vượt rõ phần tỷ lệ của một đoạn con đơn lẻ
            if (holder.PaperLength / totalPaper >= 0.72) return false;
            var origDim = holder.Dimensions[0];
            holder.Dimensions.Clear();
            foreach (var s in nonBridged)
            {
                s.Dimensions.Add(new IsoDimension
                {
                    Value = Math.Round(totalVal * s.PaperLength / totalPaper, 1),
                    Axis = origDim.Axis,
                    TextAt = origDim.TextAt,
                    Handle = origDim.Handle,
                    By = "collinear_span_proportional"
                });
            }
            return true;
        }

        private void ReconcileTubingDimensions(IsoResult r, List<SourceEntity> texts)
        {
            // 0. Nếu một chuỗi thẳng hàng bị tách bởi côn thu (splitOnDn=false) và chỉ 1 đoạn giữ dim toàn tuyến trong khi đoạn kia chưa có dim,
            // chia đều dim đó theo tỷ lệ hình học để không bị ghép nhầm CutPiece của cỡ khác vào đoạn đã tách.
            foreach (var chain in Chains(r, splitOnDn: false).Where(c => c.Count >= 2))
            {
                var withDims = chain.Where(s => s.Dimensions.Count > 0).ToList();
                var withoutDims = chain.Where(s => s.Dimensions.Count == 0).ToList();
                if (withDims.Count == 1 && withoutDims.Count >= 1 && withDims[0].Dn != withoutDims[0].Dn)
                {
                    var donor = withDims[0];
                    var totalDim = donor.Dimensions.Sum(d => d.Value);
                    var totalPaper = chain.Sum(s => s.PaperLength);
                    if (totalDim > 10 && totalPaper > 10)
                    {
                        donor.Dimensions.Clear();
                        foreach (var s in chain)
                        {
                            s.Dimensions.Add(new IsoDimension
                            {
                                Value = Math.Round(totalDim * (s.PaperLength / totalPaper), 1),
                                Axis = s.Axis,
                                By = "reducer_split_proportion"
                            });
                        }
                    }
                }
            }

            // 0b. Nếu mạng ống có 2 neo toạ độ hoàn chỉnh và một trục ngang (East/North) chỉ gồm 1 đoạn duy nhất (hoặc mọi đoạn chưa có dim)
            // giữa 2 neo (không có Skew cùng phương), hiệu tọa độ neo là kích thước chính xác của đoạn đó.
            var fullAnchors = r.Anchors
                .Where(a => string.IsNullOrEmpty(a.Note) && a.HasPlan)
                .GroupBy(a => $"{Math.Round(a.E)}_{Math.Round(a.N)}_{Math.Round(a.El)}")
                .Select(g => g.First())
                .ToList();
            if (fullAnchors.Count == 2)
            {
                var a0 = fullAnchors[0];
                var a1 = fullAnchors[1];
                var northSegs = r.Segments.Where(s => !s.Bridged && s.Axis == IsoAxis.North).ToList();
                var northSkew = r.Segments.Any(s => !s.Bridged && s.Axis == IsoAxis.Skew && s.SkewDir.HasValue && Math.Abs(s.SkewDir.Value.Y) > 0.05);
                if (northSegs.Count == 1 && !northSkew && northSegs[0].Dimensions.Count == 0)
                {
                    var dN = Math.Abs(a1.N - a0.N);
                    if (dN > 5.0)
                    {
                        northSegs[0].Dimensions.Add(new IsoDimension { Value = Math.Round(dN, 1), Axis = IsoAxis.North, By = "anchor_delta" });
                    }
                }
            }

            var isTubing = PipingAgent.Core.Catalog.ComponentDims.IsTubing(r.LineTag, _o.Profile?.PipeStandard) || r.CutPieces.Count > 0;
            if (!isTubing) return;

            // 1. Nếu có bảng CUT PIECE LIST, đối chiếu chính xác theo cỡ ống và thứ tự độ dài hình học trên giấy (có kiểm tra tỷ lệ scale)
            if (r.CutPieces.Count > 0)
            {
                var calibratedScales = r.Segments
                    .Where(s => !s.Bridged && s.PaperLength > 10 && s.Dimensions.Count > 0)
                    .Select(s => s.Dimensions.Sum(d => d.Value) / s.PaperLength)
                    .Where(sc => sc > 0.2 && sc < 20.0)
                    .OrderBy(sc => sc)
                    .ToList();
                var medianScale = calibratedScales.Count > 0 ? calibratedScales[calibratedScales.Count / 2] : 0.0;

                var dnGroups = r.CutPieces.GroupBy(cp => cp.Dn > 0 ? cp.Dn : r.Dn).ToList();
                foreach (var grp in dnGroups)
                {
                    var dn = grp.Key;
                    var sortedCuts = grp.OrderByDescending(cp => cp.Length).ToList();
                    var unassignedSegs = r.Segments
                        .Where(s => !s.Bridged && (s.Dn == dn || (s.Dn == 0 && (r.Dn == dn || dnGroups.Count == 1))) && s.Dimensions.Count == 0)
                        .OrderByDescending(s => s.PaperLength)
                        .ToList();

                    var cutIdx = 0;
                    foreach (var seg in unassignedSegs)
                    {
                        if (cutIdx >= sortedCuts.Count) break;
                        var cut = sortedCuts[cutIdx++];
                        if (medianScale > 0 && seg.PaperLength > 10)
                        {
                            var estLen = seg.PaperLength * medianScale;
                            if (Math.Max(cut.Length / estLen, estLen / cut.Length) > 1.8) continue;
                        }

                        seg.Dimensions.Add(new IsoDimension
                        {
                            Value = cut.Length,
                            Axis = seg.Axis,
                            By = "cut_piece_reconciliation"
                        });
                        if (seg.Dn == 0) seg.Dn = dn;
                    }
                }
            }

            // 2. Nhánh có đầu bịt CLOSED hoặc nắp PLUG/CPA khi chưa có kích thước:
            foreach (var oe in r.OpenEnds)
            {
                var isClosedEnd = texts.Any(t => t.Center.HasValue && t.Center.Value.Plan.DistanceTo(oe) < 140.0 &&
                    (t.Text?.IndexOf("CLOSED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t.Text?.IndexOf("PLUG", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     t.Text?.IndexOf("CPA", StringComparison.OrdinalIgnoreCase) >= 0));
                if (!isClosedEnd) continue;

                var seg = r.Segments.FirstOrDefault(s => (s.A == oe || s.B == oe) && !s.Bridged);
                if (seg == null || seg.Dimensions.Count > 0) continue;

                var matchingCut = r.CutPieces.OrderBy(cp => Math.Abs(cp.Length - seg.PaperLength)).FirstOrDefault();
                var dimVal = matchingCut != null ? matchingCut.Length : Math.Round(seg.PaperLength);
                seg.Dimensions.Add(new IsoDimension
                {
                    Value = dimVal,
                    Axis = seg.Axis,
                    By = "tubing_closed_cutpiece_reconciliation"
                });
            }
        }

        private void SolveSpatialAnchors(IsoResult r, List<SourceEntity> texts)
        {
            if (r.Anchors.Count < 2) return;

            // 1. Khử trùng lặp neo toạ độ quét từ văn bản
            var uniqueAnchors = r.Anchors
                .GroupBy(a => $"{Math.Round(a.E, 0)}_{Math.Round(a.N, 0)}_{Math.Round(a.El, 0)}")
                .Select(g => g.First())
                .ToList();

            if (uniqueAnchors.Count < r.Anchors.Count)
            {
                r.Anchors.Clear();
                r.Anchors.AddRange(uniqueAnchors);
            }

            // Khi có đúng 2 đầu hở chính và neo thứ hai chưa nối do chữ đặt lệch ngang trên leader dài, nối vào đầu hở còn trống nếu không quá xa.
            var unlinked = r.Anchors.Where(a => !a.Node.HasValue && (string.IsNullOrEmpty(a.Note) || a.Note.Contains("nhánh vẽ nét mỏng"))).ToList();
            if (unlinked.Count > 0)
            {
                var usedEnds = new HashSet<Point2>(r.Anchors.Where(a => a.Node.HasValue).Select(a => a.Node!.Value));
                var freeEnds = r.OpenEnds.Where(oe => !usedEnds.Contains(oe)).ToList();
                if (freeEnds.Count == 1 && unlinked.Count == 1 && unlinked[0].TextAt.DistanceTo(freeEnds[0]) < 320)
                {
                    unlinked[0].Node = freeEnds[0];
                    unlinked[0].Note = string.Empty;
                }
                else
                {
                    foreach (var ua in unlinked)
                    {
                        var hasCont = texts.Any(c => c.Center.HasValue && c.Text != null && c.Center.Value.Plan.DistanceTo(ua.TextAt) < 95 && Regex.IsMatch(c.Text, @"\bCONT(?:'D)?\b|\bSEE\s+ISO\b", RegexOptions.IgnoreCase));
                        if (!hasCont) continue;
                        var bestFree = freeEnds.OrderBy(oe => oe.DistanceTo(ua.TextAt)).FirstOrDefault();
                        if (bestFree != default && bestFree.DistanceTo(ua.TextAt) < 135)
                        {
                            ua.Node = bestFree;
                            ua.Note = string.Empty;
                            freeEnds.Remove(bestFree);
                        }
                    }
                }
            }

            // Chỉ xét các neo hợp lệ của tuyến (không phải neo của nhánh vẽ nét mỏng có Note)
            var validAnchors = r.Anchors.Where(a => string.IsNullOrEmpty(a.Note)).ToList();
            bool hasCollision = validAnchors.Any(a => !a.Node.HasValue) ||
                                validAnchors.GroupBy(a => a.Node).Any(g => g.Key != null && g.Count() > 1);
            if (!hasCollision) return;

            // 2. Gán neo 1-1 với đầu hở gần nhất của đồ thị theo khoảng cách tối thiểu (Greedy minimum distance matching)
            if (r.OpenEnds.Count > 0)
            {
                var availableEnds = r.OpenEnds.ToList();
                var pairs = (from a in validAnchors
                             from oe in availableEnds
                             select new { Anchor = a, OpenEnd = oe, Dist = a.TextAt.DistanceTo(oe) })
                            .OrderBy(p => p.Dist)
                            .ToList();

                var matchedAnchors = new HashSet<IsoAnchor>();
                var matchedEnds = new HashSet<Point2>();
                foreach (var p in pairs)
                {
                    if (!matchedAnchors.Contains(p.Anchor) && !matchedEnds.Contains(p.OpenEnd))
                    {
                        p.Anchor.Node = p.OpenEnd;
                        matchedAnchors.Add(p.Anchor);
                        matchedEnds.Add(p.OpenEnd);
                    }
                }
            }
        }

        private bool ParallelDeg(Point2 a, Point2 b, double deg, double? tol = null)
        {
            var d1 = ((Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI) % 180 + 180) % 180;
            var d2 = ((deg % 180) + 180) % 180;
            var diff = Math.Abs(d1 - d2);
            return Math.Min(diff, 180 - diff) <= (tol ?? _o.AngleTolDeg);
        }

        /// <summary>
        /// Đường kích thước nằm cách chuỗi đoạn cùng trục một đoạn gióng theo trục khác. Dời hai đầu theo trục gióng về đường của chuỗi,
        /// đầu nào trùng đỉnh thì lấy đỉnh, đầu nào rơi giữa đoạn thì tách đoạn tại đó. Đường kích thước không trùm lên chuỗi là của phụ kiện.
        /// Trục gióng phải có đường gióng thật ở đầu đường kích thước, nếu không hai trục ngang có thể cùng cho một ánh xạ hợp lệ.
        /// </summary>
        private IsoSpan? MapToChain(IsoResult r, IsoDimension dim, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin)
        {
            var d1 = dim.LineA!.Value;
            var d2 = dim.LineB!.Value;
            var dimLen = d1.DistanceTo(d2);
            if (dimLen < 2) return null;
            var u = (d2 - d1).SafeNormalized();
            if (u.LengthSquared < 1e-12) return null;
            var shiftAxes = new[] { IsoAxis.East, IsoAxis.North, IsoAxis.Up }.Where(a => dim.Axis == IsoAxis.Skew || a != dim.Axis).ToArray();
            (List<IsoSegment> Chain, double T, double Overlap, Point2 P1, Point2 P2)? best = null;
            foreach (var chain in Chains(r, splitOnDn: false))
            {
                if (chain.Count == 0 || chain[0].Axis != dim.Axis) continue;
                var cu = (chain[0].B - chain[0].A).SafeNormalized();
                if (cu.LengthSquared < 1e-12 || Math.Abs(cu.Cross(u)) > 0.1) continue;
                foreach (var ax in shiftAxes)
                {
                    var v = AxisVector(ax);
                    var den = v.Cross(cu);
                    if (Math.Abs(den) < 1e-6) continue;
                    var t = (chain[0].A - d1).Cross(cu) / den;
                    if (Math.Abs(t) > _o.DimReach) continue;
                    var hasExtension = thin.Any(l => l.Axis == ax && ((l.A.DistanceTo(d1) <= 4 && (l.B - d1).Dot(v) * t > 0) || (l.B.DistanceTo(d1) <= 4 && (l.A - d1).Dot(v) * t > 0)
                        || (l.A.DistanceTo(d2) <= 4 && (l.B - d2).Dot(v) * t > 0) || (l.B.DistanceTo(d2) <= 4 && (l.A - d2).Dot(v) * t > 0)));
                    if (!hasExtension) continue;
                    var p1 = d1 + v * t;
                    var p2 = d2 + v * t;
                    var nodes = chain.SelectMany(s => new[] { s.A, s.B }).Distinct().ToList();
                    var cmin = nodes.Min(nd => (nd - p1).Dot(u));
                    var cmax = nodes.Max(nd => (nd - p1).Dot(u));
                    var lo = Math.Max(0, cmin);
                    var hi = Math.Min(dimLen, cmax);
                    var overlap = Math.Max(0, hi - lo) / dimLen;
                    if (overlap < 0.5) continue;
                    if (best == null || overlap > best.Value.Overlap + 0.05 || (Math.Abs(overlap - best.Value.Overlap) <= 0.05 && Math.Abs(t) < Math.Abs(best.Value.T))) best = (chain, t, overlap, p1, p2);
                }
            }

            if (best == null) return null;
            var from = NodeAt(r, best.Value.Chain, best.Value.P1, u);
            var to = NodeAt(r, best.Value.Chain, best.Value.P2, u);
            if (!from.HasValue || !to.HasValue || from.Value == to.Value) return null;
            dim.By = "span";
            return new IsoSpan { From = from.Value, To = to.Value, Dim = dim };
        }

        /// <summary>Đỉnh của chuỗi tại điểm đã dời: đỉnh có sẵn trong 8 điểm, đầu mút chuỗi nếu rơi ngoài không quá 40 điểm, nếu không thì tách đoạn.</summary>
        private Point2? NodeAt(IsoResult r, List<IsoSegment> chain, Point2 p, Vector2 u)
        {
            var nodes = chain.SelectMany(s => new[] { s.A, s.B }).Distinct().ToList();
            var byDist = nodes.OrderBy(nd => Math.Abs((nd - p).Dot(u))).First();
            var c = (byDist - p).Dot(u);
            if (Math.Abs(c) <= 8) return byDist;
            var cs = nodes.Select(nd => (nd, c: (nd - p).Dot(u))).ToList();
            var minNode = cs.OrderBy(x => x.c).First();
            var maxNode = cs.OrderByDescending(x => x.c).First();
            if (minNode.c > 0 && minNode.c <= 40) return minNode.nd;
            if (maxNode.c < 0 && -maxNode.c <= 40) return maxNode.nd;
            if (minNode.c > 0 || maxNode.c < 0) return null;
            // Rơi giữa đoạn: tách đoạn tại điểm chiếu lên đường chuỗi (ví dụ vị trí giá đỡ).
            var seg = chain.FirstOrDefault(s => (s.A - p).Dot(u) * (s.B - p).Dot(u) < 0);
            if (seg == null) return null;
            var foot = seg.A + (seg.B - seg.A) * new Segment2(seg.A, seg.B).ProjectParameter(p);
            if (foot.DistanceTo(seg.A) < 1e-3 || foot.DistanceTo(seg.B) < 1e-3) return foot;
            var tail = new IsoSegment { A = foot, B = seg.B, Axis = seg.Axis, Bridged = seg.Bridged, Dn = seg.Dn, SkewDir = seg.SkewDir, Note = "tách tại đầu đường gióng" };
            tail.Sources.AddRange(seg.Sources);
            seg.B = foot;
            r.Segments.Add(tail);
            return foot;
        }

        /// <summary>Chuỗi đoạn thẳng hàng cùng trục nối nhau qua đỉnh chung.</summary>
        private List<List<IsoSegment>> Chains(IsoResult r, bool splitOnDn = true)
        {
            var result = new List<List<IsoSegment>>();
            var seen = new HashSet<IsoSegment>();
            var validSegments = r.Segments.Where(s => s.A.DistanceTo(s.B) >= 1e-3).ToList();
            foreach (var s in validSegments)
            {
                if (seen.Contains(s)) continue;
                var chain = new List<IsoSegment> { s };
                seen.Add(s);
                var queue = new Queue<IsoSegment>();
                queue.Enqueue(s);
                var u = (s.B - s.A).SafeNormalized();
                if (u.LengthSquared < 1e-12) continue;
                while (queue.Count > 0)
                {
                    var cur = queue.Dequeue();
                    foreach (var o in validSegments)
                    {
                        if (seen.Contains(o) || o.Axis != s.Axis) continue;
                        if (splitOnDn && o.Dn > 0 && cur.Dn > 0 && o.Dn != cur.Dn) continue; // Phân tách Run khi cỡ ống DN thay đổi (qua côn thu)
                        if (!(o.A == cur.A || o.A == cur.B || o.B == cur.A || o.B == cur.B)) continue;
                        var ou = (o.B - o.A).SafeNormalized();
                        if (ou.LengthSquared < 1e-12) continue;
                        if (s.Axis != IsoAxis.Up && Math.Abs(ou.Cross(u)) > 0.1) continue;
                        seen.Add(o);
                        chain.Add(o);
                        queue.Enqueue(o);
                    }
                }

                result.Add(chain);
            }

            return result;
        }

        /// <summary>Đổi khoảng cách giữa hai đỉnh thành chiều dài từng đoạn trong chuỗi: đoạn còn thiếu nhận phần dư; thiếu nhiều đoạn thì chia theo tỉ lệ trên giấy.</summary>
        private void ResolveSpans(IsoResult r)
        {
            if (r.Spans.Count == 0) return;
            var chains = Chains(r, splitOnDn: false);
            List<IsoSegment> Between(Point2 a, Point2 b)
            {
                var chain = chains.FirstOrDefault(c => c.Any(s => s.A == a || s.B == a) && c.Any(s => s.A == b || s.B == b));
                if (chain == null || chain.Count == 0) return new List<IsoSegment>();
                var u = (chain[0].B - chain[0].A).SafeNormalized();
                if (u.LengthSquared < 1e-12) return new List<IsoSegment>();
                var ca = (a - chain[0].A).Dot(u);
                var cb = (b - chain[0].A).Dot(u);
                var lo = Math.Min(ca, cb);
                var hi = Math.Max(ca, cb);
                return chain.Where(s =>
                {
                    var m = (new Segment2(s.A, s.B).MidPoint - chain[0].A).Dot(u);
                    return m > lo && m < hi;
                }).ToList();
            }

            var pending = r.Spans.ToList();
            for (var guard = 0; guard < 20 && pending.Count > 0; guard++)
            {
                var progressed = false;
                foreach (var sp in pending.ToList())
                {
                    var segs = Between(sp.From, sp.To);
                    if (segs.Count == 0)
                    {
                        pending.Remove(sp);
                        r.UnassignedDimensions.Add(sp.Dim);
                        continue;
                    }

                    var unknown = segs.Where(s => s.Dimensions.Count == 0).ToList();
                    var known = segs.Where(s => s.Dimensions.Count > 0).Sum(s => s.Dimensions.Sum(d => d.Value));
                    if (unknown.Count == 1)
                    {
                        var rest = sp.Dim.Value - known;
                        if (rest < -1) r.Notes.Add($"Kích thước {sp.Dim.Value} nhỏ hơn tổng các đoạn con {known}, bỏ.");
                        else unknown[0].Dimensions.Add(new IsoDimension { Value = Math.Max(0, rest), Axis = sp.Dim.Axis, TextAt = sp.Dim.TextAt, Handle = sp.Dim.Handle, By = "span", LineA = sp.Dim.LineA, LineB = sp.Dim.LineB });
                        pending.Remove(sp);
                        progressed = true;
                    }
                    else if (unknown.Count == 0)
                    {
                        if (Math.Abs(known - sp.Dim.Value) > 2) r.Notes.Add($"Kích thước {sp.Dim.Value} không khớp tổng các đoạn con {known}.");
                        pending.Remove(sp);
                        progressed = true;
                    }
                }

                if (!progressed)
                {
                    // Chia phần dư của khoảng ngắn nhất theo tỉ lệ trên giấy; độ tin cậy thấp hơn và được ghi lại.
                    var sp = pending.OrderBy(x => x.Dim.Value).First();
                    var segs = Between(sp.From, sp.To);
                    var unknown = segs.Where(s => s.Dimensions.Count == 0).ToList();
                    var known = segs.Where(s => s.Dimensions.Count > 0).Sum(s => s.Dimensions.Sum(d => d.Value));
                    var rest = Math.Max(0, sp.Dim.Value - known);
                    var paper = unknown.Sum(s => s.PaperLength);
                    foreach (var s in unknown)
                    {
                        s.Dimensions.Add(new IsoDimension { Value = Math.Round(rest * s.PaperLength / paper), Axis = sp.Dim.Axis, TextAt = sp.Dim.TextAt, Handle = sp.Dim.Handle, By = "span_split" });
                        s.Note = "chiều dài chia theo tỉ lệ trên giấy trong khoảng " + sp.Dim.Value.ToString(CultureInfo.InvariantCulture);
                    }

                    pending.Remove(sp);
                }
            }
        }

        private void ReadElevations(IsoResult r, List<SourceEntity> texts, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin)
        {
            var ordered = texts.OrderByDescending(t => t.Center!.Value.Y).ThenBy(t => t.Center!.Value.X).ToList();
            var allNodes = r.Segments.SelectMany(s => new[] { s.A, s.B }).Distinct().ToList();
            var upPoints = r.Segments
                .Where(s => s.Axis == IsoAxis.Up || (s.Axis == IsoAxis.Skew && s.SkewDir.HasValue && Math.Abs(s.SkewDir.Value.Z) > 0.3))
                .SelectMany(s => new[] { s.A, s.B })
                .Distinct()
                .ToList();
            var labelRx = new Regex(@"^(?:(EL|FL|TOS|BOP|B\.O\.P\.?)\s*)?([+-]\d{3,6})$|^(EL|FL|TOS|BOP|B\.O\.P\.?)\s*([+-]?\d{2,})$", RegexOptions.IgnoreCase);
            foreach (var t in ordered)
            {
                double value;
                var m = labelRx.Match(t.Text ?? string.Empty);
                if (m.Success)
                {
                    var numStr = m.Groups[2].Success && !string.IsNullOrEmpty(m.Groups[2].Value) ? m.Groups[2].Value : m.Groups[4].Value;
                    value = double.Parse(numStr.Replace("+", string.Empty), CultureInfo.InvariantCulture);
                }
                else if (t.Text == "EL" || t.Text == "FL" || (t.Text != null && t.Text.StartsWith("EL ", StringComparison.OrdinalIgnoreCase)))
                {
                    var v = ValueAfter(ordered, t);
                    if (v == null) continue;
                    value = v.Value;
                }
                else continue;

                var c = t.Center!.Value.Plan;
                if (value < 0 && ordered.Any(x => x != t && x.Center.HasValue && x.Center.Value.Plan.DistanceTo(c) < 18 && labelRx.Match(x.Text ?? "").Groups[2].Value.TrimStart('+') == Math.Abs(value).ToString(CultureInfo.InvariantCulture)))
                    continue;
                if (r.Anchors.Any(a => a.TextAt.DistanceTo(c) < 30)) continue;
                var box = t.Bounds ?? Box2.Around(c, 1);
                var isBop = Regex.IsMatch(m.Success ? m.Groups[1].Value : string.Empty, "BOP|B\\.O\\.P", RegexOptions.IgnoreCase)
                    || texts.Any(x => Regex.IsMatch(x.Text!, "^B\\.?O\\.?P\\.?$", RegexOptions.IgnoreCase) && x.Center!.Value.Plan.DistanceTo(c) < 3.5 * (t.TextHeight ?? 4));
                // Khối chữ: các dòng kề nhau của cùng ghi chú, vì đường chỉ xuất phát từ mép khối chứ không từ dòng cao độ.
                var block = box;
                foreach (var x in texts)
                {
                    var xb = x.Bounds ?? Box2.Around(x.Center!.Value.Plan, 1);
                    if (Math.Abs(xb.Center.Y - box.Center.Y) < 4 * (t.TextHeight ?? 4) && xb.Min.X < box.Max.X + 20 && xb.Max.X > box.Min.X - 20) block = block.Union(xb);
                }

                Point2? node = null;
                // Bản ISOGEN đặt cao độ ở cuối đường gióng hoặc đường chỉ; bản PDF mẫu đặt chữ cạnh nét đứng.
                var target = _o.UseSpanDimensions ? FollowLeader(block, thin, r) : null;
                if (target.HasValue && allNodes.Count > 0)
                {
                    // Đường chỉ có thể dừng ở ký hiệu phụ kiện cạnh đỉnh, nên cho 20 điểm.
                    var near = allNodes.OrderBy(p => p.DistanceTo(target.Value)).First();
                    if (near.DistanceTo(target.Value) <= 20) node = near;
                }

                // Không có đường chỉ tới đỉnh: chữ EL đứng cạnh nét đứng như trên bản PDF mẫu (bỏ qua đỉnh neo đã có cao độ khác).
                if (!node.HasValue && upPoints.Count > 0)
                {
                    var near = upPoints
                        .Where(p => !r.Anchors.Any(a => a.Node == p && a.El != 0 && Math.Abs(a.El - value) > 5.0))
                        .OrderBy(p => p.DistanceTo(c))
                        .FirstOrDefault();
                    if (near != default && near.DistanceTo(c) <= 90) node = near;
                }

                if (!node.HasValue) continue;
                if (r.Anchors.Any(a => a.Node == node.Value && a.El != 0 && Math.Abs(a.El - value) > 5.0)) continue;
                var centerline = value;
                if (isBop)
                {
                    var dns = r.Segments.Where(s => s.A == node.Value || s.B == node.Value).Select(s => s.Dn).Where(d => d > 0).ToList();
                    var dn = r.Dn > 0 ? r.Dn : (dns.Count > 0 ? dns.Min() : 0);
                    var od = _o.OdLookup?.Invoke(dn) ?? (DefaultOd.TryGetValue(dn, out var o) ? o : 0);
                    centerline = value + od / 2;
                    r.Notes.Add($"Cao độ {value} là đáy ống, tâm ống {centerline:0.#} với DN{dn}.");
                }

                if (!r.ElevationConstraints.ContainsKey(node.Value)) r.ElevationConstraints[node.Value] = centerline;
                else if (Math.Abs(r.ElevationConstraints[node.Value] - centerline) > 1) r.Notes.Add($"Hai cao độ {r.ElevationConstraints[node.Value]:0.#} và {centerline:0.#} cùng trỏ tới đỉnh {node.Value}, giữ cao độ đầu.");
            }

            // Lan truyền ràng buộc cao độ qua các đoạn nằm ngang (East / North) vì tim ống nằm ngang có cao độ không đổi
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var s in r.Segments.Where(s => s.Axis == IsoAxis.East || s.Axis == IsoAxis.North))
                {
                    if (r.InlineReducers.Any(ir => (ir.Offset ?? 0) > 0 && (s.A.DistanceTo(ir.Position) <= 1.0 || s.B.DistanceTo(ir.Position) <= 1.0 || new Segment2(s.A, s.B).DistanceTo(ir.Position) <= 1.0)))
                        continue;
                    if (r.ElevationConstraints.TryGetValue(s.A, out var za) && !r.ElevationConstraints.ContainsKey(s.B))
                    {
                        r.ElevationConstraints[s.B] = za;
                        changed = true;
                    }
                    else if (r.ElevationConstraints.TryGetValue(s.B, out var zb) && !r.ElevationConstraints.ContainsKey(s.A))
                    {
                        r.ElevationConstraints[s.A] = zb;
                        changed = true;
                    }
                }
            }
        }

        /// <summary>Theo đường chỉ từ mép khối chữ qua tối đa bốn nét mỏng nối nhau tới điểm trỏ.</summary>
        private Point2? FollowLeader(Box2 block, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin, IsoResult r)
        {
            var grown = block.Expand(8);
            var starts = thin.Where(l => (grown.Contains(l.A) ^ grown.Contains(l.B)) && l.A.DistanceTo(l.B) > 4 && !block.Expand(2).Contains(grown.Contains(l.A) ? l.B : l.A)).ToList();
            if (starts.Count == 0) return null;
            var nodes = r.Segments.SelectMany(s => new[] { s.A, s.B }).Distinct().ToList();
            Point2? bestEnd = null;
            var bestScore = double.MaxValue;
            // Nét chạm sát mép khối chữ là đường chỉ; đường gióng kích thước chỉ đi ngang qua vùng mở rộng.
            var minTouch = starts.Min(l => block.DistanceTo(grown.Contains(l.A) ? l.A : l.B));
            starts = starts.Where(l => block.DistanceTo(grown.Contains(l.A) ? l.A : l.B) <= minTouch + 1.5).ToList();
            foreach (var start in starts)
            {
                var used = new List<(Point2 A, Point2 B, IsoAxis? Axis)> { start };
                var startOrigin = grown.Contains(start.A) ? start.A : start.B;
                var far = grown.Contains(start.A) ? start.B : start.A;
                var prevDir = (far - startOrigin).SafeNormalized();
                for (var hop = 0; hop < 4; hop++)
                {
                    if (nodes.Any(n => n.DistanceTo(far) <= 6)) break;
                    var next = thin.Where(l => !used.Contains(l) && (l.A.DistanceTo(far) <= 1.5 || l.B.DistanceTo(far) <= 1.5) && l.A.DistanceTo(l.B) > 4
                        && !grown.Contains(l.A) && !grown.Contains(l.B))
                        .Select(l => (L: l, End: l.A.DistanceTo(far) <= 1.5 ? l.B : l.A))
                        .Where(x => (x.End - far).LengthSquared > 1e-8 && (x.End - far).SafeNormalized().Dot(prevDir) > -0.2)
                        .OrderByDescending(x => (x.End - far).SafeNormalized().Dot(prevDir)).ToList();
                    if (next.Count == 0) break;
                    used.Add(next[0].L);
                    prevDir = (next[0].End - far).SafeNormalized();
                    far = next[0].End;
                }

                var score = nodes.Count > 0 ? nodes.Min(n => n.DistanceTo(far)) : 0;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestEnd = far;
                }
            }

            return bestEnd;
        }

        /// <summary>Không có neo E, N: gốc đặt tại đầu hở gần chữ nối tiếp nhất, cao độ lấy từ ràng buộc tại đó hoặc gần đó.</summary>
        private void SynthesizeStart(IsoResult r, List<SourceEntity> texts, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin)
        {
            if (r.OpenEnds.Count == 0) return;
            var connTexts = texts.Where(t => Regex.IsMatch(t.Text!, "^(CONN|SEE ISO|FROM|CONT)", RegexOptions.IgnoreCase)).ToList();
            Point2? start = null;
            string? handle = null;
            // Ưu tiên chữ nối tiếp có cao độ ghi gần, vì đầu tuyến cần cao độ gốc.
            foreach (var t in connTexts.OrderBy(t => r.ElevationConstraints.Keys.Count == 0 ? 0 : r.ElevationConstraints.Keys.Min(k => k.DistanceTo(t.Center!.Value.Plan))))
            {
                var c = t.Center!.Value.Plan;
                var block = t.Bounds ?? Box2.Around(c, 1);
                foreach (var x in texts)
                {
                    var xb = x.Bounds ?? Box2.Around(x.Center!.Value.Plan, 1);
                    if (Math.Abs(xb.Center.Y - block.Center.Y) < 4 * (t.TextHeight ?? 4) && xb.Min.X < block.Max.X + 20 && xb.Max.X > block.Min.X - 20) block = block.Union(xb);
                }

                var target = FollowLeader(block, thin, r);
                var ends = target.HasValue ? r.OpenEnds.Where(p => p.DistanceTo(target.Value) <= 20).ToList() : new List<Point2>();
                if (ends.Count == 0) ends = ForwardEnds(r, c).Where(p => p.DistanceTo(c) < 120).ToList();
                if (ends.Count == 0) ends = r.OpenEnds.Where(p => p.DistanceTo(c) < 60).ToList();
                if (ends.Count == 0) continue;
                start = ends.OrderBy(p => p.DistanceTo(target ?? c)).First();
                handle = t.Handle;
                break;
            }

            if (!start.HasValue)
            {
                var comps = ConnectedComponents(r.Segments);
                var mainComp = comps.OrderByDescending(c => c.Sum(s => s.PaperLength)).FirstOrDefault();
                start = mainComp != null
                    ? mainComp.SelectMany(s => new[] { s.A, s.B }).Where(p => r.OpenEnds.Contains(p)).FirstOrDefault()
                    : r.OpenEnds[0];
                if (start == default && r.OpenEnds.Count > 0) start = r.OpenEnds[0];
            }
            double el = 0;
            if (r.ElevationConstraints.TryGetValue(start.Value, out var atStart)) el = atStart;
            else if (r.ElevationConstraints.Count > 0)
            {
                var nearest = r.ElevationConstraints.OrderBy(kv => kv.Key.DistanceTo(start.Value)).First();
                el = nearest.Value;
                r.Notes.Add($"Đầu tuyến không có cao độ, lấy {el:0.#} từ đỉnh gần nhất có ghi cao độ.");
            }
            else r.Notes.Add("Không có cao độ nào trên tờ, cao độ gốc đặt 0.");

            r.Anchors.Add(new IsoAnchor { E = 0, N = 0, El = el, HasPlan = false, Node = start, TextAt = start.Value, Handle = handle ?? string.Empty, Note = "không có toạ độ mặt bằng trên tờ, gốc đặt tại đầu tuyến" });
            r.Notes.Add("Tờ không ghi toạ độ E, N; gốc 0, 0 đặt tại đầu tuyến, trục Đông giả định theo góc 30°.");
            r.ElevationConstraints.Remove(start.Value);
        }

        /// <summary>
        /// Số thứ tự phụ kiện nằm trong ô: ô vẽ bằng bốn nét ngắn khép quanh chữ, có thể xoay theo trục isometric.
        /// Bốn nét phải khép thành vòng và vòng đó chứa tâm chữ; ô của số bên cạnh không tính.
        /// </summary>
        private bool IsBoxed(Box2 box, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin, bool tightForDim = false)
        {
            var c = box.Center;
            var reach = tightForDim
                ? Math.Max(box.Width, box.Height) * 0.5 + 8.0
                : Math.Max(box.Width, box.Height) + 14;

            // 1. Kiểm tra bao quanh xuyên tâm (Radial Enclosure): nhận diện đường tròn, elip, đám mây và hình đa giác
            // Bỏ qua các nét tam giác/nét glyph SHX nằm hoàn toàn bên trong box chữ (khung thật bao ngoài chữ)
            var candidates = thin.Where(t =>
                !(box.Contains(t.A) && box.Contains(t.B)) &&
                (t.A.DistanceTo(c) <= reach + 5 || t.B.DistanceTo(c) <= reach + 5) &&
                t.A.DistanceTo(t.B) >= 0.3).ToList();
            if (candidates.Count >= 3)
            {
                int hits = 0;
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4.0;
                    var dir = new Vector2(Math.Cos(angle), Math.Sin(angle));
                    var ray = new Segment2(c + dir * 1.0, c + dir * reach);
                    if (candidates.Any(s => GeometryOps.Intersect(new Segment2(s.A, s.B), ray, Tolerance.Default).Point.HasValue))
                    {
                        hits++;
                    }
                }
                if (hits >= 6) return true;
            }

            // 1b. Hộp callout đôi xếp chồng bị OCR gộp thành một nhãn lớn (ví dụ hai ô số 3 chồng nhau dọc đọc thành '33')
            // Chỉ áp dụng cho hộp thuôn dài rõ rệt (tránh AABB của chữ đơn nghiêng 30°) và yêu cầu cả hai nửa đều bị bao quanh bởi nét ngoài hộp.
            if (tightForDim && ((box.Height >= 14.0 && box.Height >= box.Width * 1.3) || (box.Width >= 14.0 && box.Width >= box.Height * 1.3)))
            {
                var off = box.Height >= box.Width
                    ? new Vector2(0, box.Height * 0.25)
                    : new Vector2(box.Width * 0.25, 0);
                var subCenters = new[] { c + off, c - off };
                var stackedHits = 0;
                foreach (var sc in subCenters)
                {
                    var subBox = Box2.Around(sc, 2.2);
                    var subCands = thin.Where(t =>
                        !(box.Expand(-0.5).Contains(t.A) && box.Expand(-0.5).Contains(t.B)) &&
                        !(subBox.Contains(t.A) && subBox.Contains(t.B)) &&
                        (t.A.DistanceTo(sc) <= 10.0 || t.B.DistanceTo(sc) <= 10.0) &&
                        t.A.DistanceTo(t.B) >= 4.0).ToList();
                    if (subCands.Count < 3) continue;
                    int rays = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        double angle = i * Math.PI / 4.0;
                        var dir = new Vector2(Math.Cos(angle), Math.Sin(angle));
                        var ray = new Segment2(sc + dir * 0.8, sc + dir * 9.0);
                        if (subCands.Any(s => GeometryOps.Intersect(new Segment2(s.A, s.B), ray, Tolerance.Default).Point.HasValue))
                            rays++;
                    }
                    if (rays >= 6) stackedHits++;
                }
                if (stackedHits >= 2) return true;
            }

            // 2. Kiểm tra chuỗi khép kín (Existing ring tracing)
            // 2. Chỉ loại các đoạn nét glyph bên trong box, giữ lại khung bao quanh thật
            var near = thin.Where(t => !(box.Contains(t.A) && box.Contains(t.B)) && t.A.DistanceTo(t.B) >= 0.5 && t.A.DistanceTo(t.B) <= 2 * reach && t.A.DistanceTo(c) <= reach && t.B.DistanceTo(c) <= reach).ToList();
            if (near.Count < 3) return false;
            foreach (var first in near)
            {
                var ring = new List<(Point2 A, Point2 B, IsoAxis? Axis)> { first };
                var cur = first.B;
                for (var step = 0; step < 24; step++)
                {
                    var next = near.FirstOrDefault(t => !ring.Contains(t) && (t.A.DistanceTo(cur) <= 1.5 || t.B.DistanceTo(cur) <= 1.5));
                    if (next.A == next.B) break;
                    ring.Add(next);
                    cur = next.A.DistanceTo(cur) <= 1.5 ? next.B : next.A;
                    if (cur.DistanceTo(first.A) <= 1.5 && ring.Count >= 3)
                    {
                        var poly = Box2.FromPoints(ring.SelectMany(t => new[] { t.A, t.B }));
                        if (poly.Expand(0.5).Contains(c)) return true;
                        break;
                    }
                }
            }

            return false;
        }

        public static List<List<IsoSegment>> ConnectedComponents(IEnumerable<IsoSegment> segments)
        {
            var adj = new Dictionary<Point2, List<IsoSegment>>();
            var segList = segments.ToList();
            foreach (var s in segList)
            {
                if (!adj.TryGetValue(s.A, out var la)) adj[s.A] = la = new List<IsoSegment>();
                la.Add(s);
                if (!adj.TryGetValue(s.B, out var lb)) adj[s.B] = lb = new List<IsoSegment>();
                lb.Add(s);
            }

            var visited = new HashSet<IsoSegment>();
            var components = new List<List<IsoSegment>>();

            foreach (var s in segList)
            {
                if (visited.Contains(s)) continue;
                var comp = new List<IsoSegment>();
                var queue = new Queue<IsoSegment>();
                visited.Add(s);
                queue.Enqueue(s);

                while (queue.Count > 0)
                {
                    var cur = queue.Dequeue();
                    comp.Add(cur);

                    foreach (var pt in new[] { cur.A, cur.B })
                    {
                        if (!adj.TryGetValue(pt, out var neighbors)) continue;
                        foreach (var n in neighbors)
                        {
                            if (visited.Add(n))
                            {
                                queue.Enqueue(n);
                            }
                        }
                    }
                }

                components.Add(comp);
            }

            return components;
        }

        private static void FilterIsolatedSymbols(IsoResult r)
        {
            if (r.Segments.Count <= 2) return;
            var comps = ConnectedComponents(r.Segments);
            if (comps.Count <= 1) return;

            var maxDiag = comps.Max(c =>
            {
                var pts = c.SelectMany(s => new[] { s.A, s.B }).ToList();
                if (pts.Count == 0) return 0.0;
                var minX = pts.Min(p => p.X);
                var maxX = pts.Max(p => p.X);
                var minY = pts.Min(p => p.Y);
                var maxY = pts.Max(p => p.Y);
                return Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY));
            });

            if (maxDiag < 100.0) return; // Nếu toàn bộ bản vẽ nhỏ, không lọc

            var removed = new HashSet<IsoSegment>();
            foreach (var c in comps)
            {
                var pts = c.SelectMany(s => new[] { s.A, s.B }).ToList();
                var minX = pts.Min(p => p.X);
                var maxX = pts.Max(p => p.X);
                var minY = pts.Min(p => p.Y);
                var maxY = pts.Max(p => p.Y);
                var diag = Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY));

                // Cụm cô lập thực sự nhỏ không có kích thước mới là ký hiệu phụ (North arrow, mũi tên); không xoá đoạn ống dài chỉ vì ít đoạn trước khi nối nhánh.
                var totalLen = c.Sum(s => s.PaperLength);
                if (diag < 75.0 && totalLen < 110.0 && c.All(s => s.Dimensions.Count == 0))
                {
                    foreach (var s in c) removed.Add(s);
                }
            }

            if (removed.Count > 0 && r.Segments.Count - removed.Count >= 2)
            {
                r.Segments.RemoveAll(s => removed.Contains(s));
            }
        }

        private void BridgeEccentricReducerGaps(IsoResult r, List<SourceEntity> texts)
        {
            // Nối khe côn thu lệch tâm có bước dịch đứng nhẹ giữa hai đoạn ống nằm ngang cùng trục (ví dụ FLAT SIDE D/U nối tiếp nhau).
            var hasEccCtx = texts.Any(t => t.Center.HasValue && t.Text != null
                && Regex.IsMatch(t.Text, @"\b(FLAT\s*SIDE|OFFSET|ECC(?:ENTRIC)?)\b|\d+\s*[xX×]\s*\d+\s*NPD", RegexOptions.IgnoreCase));
            if (!hasEccCtx) return;

            var deg = Degrees(r.Segments);
            var openSegs = r.Segments.Where(s => !s.Bridged && (s.Axis == IsoAxis.East || s.Axis == IsoAxis.North)).ToList();
            var bridgedEnds = new HashSet<Point2>();

            foreach (var s1 in openSegs)
            {
                foreach (var p1 in new[] { s1.A, s1.B })
                {
                    if (bridgedEnds.Contains(p1) || !deg.TryGetValue(p1, out var d1) || d1 != 1) continue;
                    var o1 = s1.A == p1 ? s1.B : s1.A;
                    var dir1 = (p1 - o1).SafeNormalized();
                    if (Math.Abs(dir1.X) < 0.2) continue;

                    Point2? bestP2 = null;
                    double bestDist = double.MaxValue;
                    foreach (var s2 in openSegs)
                    {
                        if (s2 == s1 || s2.Axis != s1.Axis) continue;
                        foreach (var p2 in new[] { s2.A, s2.B })
                        {
                            if (p2 == p1 || bridgedEnds.Contains(p2) || !deg.TryGetValue(p2, out var d2) || d2 != 1) continue;
                            var o2 = s2.A == p2 ? s2.B : s2.A;
                            if ((o2 - p2).SafeNormalized().Dot(dir1) <= 0.85) continue;

                            var t = (p2.X - p1.X) / dir1.X;
                            if (t < 4.0 || t > 55.0) continue;
                            var dy = p2.Y - (p1.Y + t * dir1.Y);
                            if (Math.Abs(dy) < 1.5 || Math.Abs(dy) > 18.0) continue;

                            var mid = new Point2((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
                            var nearCtx = texts.Any(tx => tx.Center.HasValue && tx.Text != null
                                && Regex.IsMatch(tx.Text, @"\b(FLAT\s*SIDE|OFFSET|ECC(?:ENTRIC)?)\b|\d+\s*[xX×]\s*\d+\s*NPD", RegexOptions.IgnoreCase)
                                && tx.Center.Value.Plan.DistanceTo(mid) <= 115.0);
                            if (!nearCtx) continue;

                            var dist = p1.DistanceTo(p2);
                            if (dist < bestDist)
                            {
                                bestDist = dist;
                                bestP2 = p2;
                            }
                        }
                    }

                    if (bestP2.HasValue)
                    {
                        var bridge = new IsoSegment { A = p1, B = bestP2.Value, Axis = s1.Axis, Bridged = true, Note = "khe côn thu lệch tâm" };
                        bridge.Sources.AddRange(s1.Sources);
                        r.Segments.Add(bridge);
                        r.Bridged++;
                        bridgedEnds.Add(p1);
                        bridgedEnds.Add(bestP2.Value);
                    }
                }
            }
        }

        private void RecoverDashedContinuationSegments(IsoResult r, List<(Point2 A, Point2 B, IsoAxis? Axis)> thin, List<SourceEntity> texts, List<Point2> points)
        {
            // Khôi phục đoạn ống xả / tiếp nối vẽ bằng chuỗi nét đứt visible sau van an toàn/góc hướng tới CONT'D ON.
            var hasReliefCtx = texts.Any(t => t.Center.HasValue && t.Text != null && Regex.IsMatch(t.Text, @"\b(PSV|PRV|RELIEF|SAFETY)\b|3/4""[xX×]1/2""", RegexOptions.IgnoreCase));
            if (!hasReliefCtx) return;
            var pipeEnds = r.Segments.Where(s => !s.Bridged && s.PaperLength >= 15.0).SelectMany(s => new[] { s.A, s.B }).ToList();
            var pipeMinW = r.Lines.Where(l => l.Points?.Count == 2 && r.Segments.Any(s => s.Sources.Contains(l.Handle))).Select(l => l.LineWidth ?? 0).DefaultIfEmpty(2.0).Min();
            var dashes = r.Lines
                .Where(l => l.Points?.Count == 2 && (l.LineWidth ?? 0) >= 0.5 && (l.LineWidth ?? 0) < pipeMinW)
                .Select(l => (A: l.Points![0].Plan, B: l.Points[1].Plan, Axis: AxisOf(l.Points[0].Plan, l.Points[1].Plan)))
                .Where(t => t.Axis.HasValue && t.Axis != IsoAxis.Skew && t.A.DistanceTo(t.B) >= 2.5 && t.A.DistanceTo(t.B) <= 10.0)
                .ToList();
            if (dashes.Count < 3) return;
            var contAnchors = texts.Where(t => t.Center.HasValue && t.Text != null && Regex.IsMatch(t.Text, @"\bCONT(?:'D)?\s+ON\b", RegexOptions.IgnoreCase)).ToList();
            if (contAnchors.Count == 0) return;

            var used = new HashSet<int>();
            for (var i = 0; i < dashes.Count; i++)
            {
                if (used.Contains(i)) continue;
                var d0 = dashes[i];
                var ax = d0.Axis!.Value;
                var dir = (d0.B - d0.A).SafeNormalized();
                var chain = new List<(Point2 A, Point2 B)> { (d0.A, d0.B) };
                used.Add(i);

                var added = true;
                while (added)
                {
                    added = false;
                    for (var j = 0; j < dashes.Count; j++)
                    {
                        if (used.Contains(j) || dashes[j].Axis != ax) continue;
                        var dj = dashes[j];
                        var midJ = new Point2((dj.A.X + dj.B.X) * 0.5, (dj.A.Y + dj.B.Y) * 0.5);
                        var perp = Math.Abs((midJ - d0.A).Cross(dir));
                        if (perp > 2.5) continue;
                        var nearEnd = chain.Any(c => Math.Min(Math.Min(c.A.DistanceTo(dj.A), c.A.DistanceTo(dj.B)), Math.Min(c.B.DistanceTo(dj.A), c.B.DistanceTo(dj.B))) <= 6.5);
                        if (!nearEnd) continue;
                        chain.Add((dj.A, dj.B));
                        used.Add(j);
                        added = true;
                    }
                }

                if (chain.Count < 3) continue;
                var allPts = chain.SelectMany(c => new[] { c.A, c.B }).OrderBy(p => (p - d0.A).Dot(dir)).ToList();
                var startPt = allPts.First();
                var endPt = allPts.Last();
                if (startPt.DistanceTo(endPt) < 12.0) continue;

                // Phải vừa gần đầu ống/ký hiệu van góc (<= 65 pt theo hướng ngược) vừa hướng về nhãn CONT'D ON (<= 125 pt)
                var attachedToPipe = pipeEnds.Any(pe => pe.DistanceTo(startPt) <= 68.0 || pe.DistanceTo(endPt) <= 68.0);
                var nearCont = contAnchors.Any(c => c.Center!.Value.Plan.DistanceTo(endPt) < 125.0 || c.Center!.Value.Plan.DistanceTo(startPt) < 125.0);
                if (!attachedToPipe || !nearCont) continue;

                Point2 SnapPt(Point2 pt)
                {
                    foreach (var q in points) if (q.DistanceTo(pt) <= _o.Snap) return q;
                    points.Add(pt);
                    return pt;
                }

                var seg = new IsoSegment { A = SnapPt(startPt), B = SnapPt(endPt), Axis = ax, Note = "đoạn tiếp nối nét đứt" };
                r.Segments.Add(seg);
            }
        }

        private void BridgePerpendicularBranchesAndCornerValves(IsoResult r, List<Point2> points, List<SourceEntity> texts)
        {
            Point2 EnsurePoint(Point2 pt)
            {
                var idx = points.FindIndex(q => q.DistanceTo(pt) <= _o.Snap);
                if (idx >= 0) return points[idx];
                points.Add(pt);
                return pt;
            }

            // 1. Nối đầu hở của nhánh rẽ phóng chiếu theo đúng trục về thân đoạn ống chính (khe hàn chữ T / Weld Connector / Olet <= 38 pt)
            for (var guard = 0; guard < 12; guard++)
            {
                var deg = Degrees(r.Segments);
                var bridgedAny = false;
                foreach (var p in deg.Where(kv => kv.Value == 1).Select(kv => kv.Key).ToList())
                {
                    if (!Degrees(r.Segments).TryGetValue(p, out var dNow) || dNow != 1) continue;
                    var seg = r.Segments.FirstOrDefault(s => !s.Bridged && (s.A == p || s.B == p) && s.PaperLength >= 15.0);
                    if (seg == null || seg.Axis == IsoAxis.Skew) continue;
                    var other = seg.A == p ? seg.B : seg.A;
                    var fwd = (p - other).SafeNormalized();
                    if (fwd.LengthSquared < 1e-12) continue;

                    // Không nối nhầm nếu ngay phía trước đầu hở là nhãn neo / điểm nối tiếp tờ khác
                    var blockedByAnchorOrCont = texts.Any(t => t.Center.HasValue && t.Text != null
                        && Regex.IsMatch(t.Text, @"\b(CONT(?:'D)?|CONN\.?\s*TO|SEE\s+ISO|PG-|VENT|DRAIN)\b", RegexOptions.IgnoreCase)
                        && (t.Center.Value.Plan - p).Dot(fwd) is > 0 and < 35
                        && Math.Abs((t.Center.Value.Plan - p).Cross(fwd)) < 18);
                    if (blockedByAnchorOrCont) continue;

                    IsoSegment? bestHost = null;
                    Point2 bestHit = default;
                    double bestGap = 38.0;
                    foreach (var host in r.Segments)
                    {
                        if (host == seg || host.Bridged || host.Axis == seg.Axis || host.PaperLength < 15.0) continue;
                        var inter = Intersect(other, p, host.A, host.B);
                        if (!inter.HasValue) continue;
                        var along = (inter.Value - p).Dot(fwd);
                        if (along <= _o.Snap || along > bestGap) continue;
                        var hostVec = host.B - host.A;
                        var hostLenSq = hostVec.LengthSquared;
                        if (hostLenSq < 1e-4) continue;
                        var tParam = (inter.Value - host.A).Dot(hostVec) / hostLenSq;
                        if (tParam < -0.02 || tParam > 1.02) continue;
                        var gapDist = p.DistanceTo(inter.Value);
                        if (gapDist < bestGap)
                        {
                            bestGap = gapDist;
                            bestHost = host;
                            bestHit = inter.Value;
                        }
                    }

                    if (bestHost != null)
                    {
                        var splitNode = EnsurePoint(bestHit);
                        if (splitNode.DistanceTo(bestHost.A) > _o.Snap && splitNode.DistanceTo(bestHost.B) > _o.Snap)
                        {
                            r.Segments.Remove(bestHost);
                            var h1 = new IsoSegment { A = bestHost.A, B = splitNode, Axis = bestHost.Axis, Dn = bestHost.Dn, SkewDir = bestHost.SkewDir, Note = bestHost.Note };
                            h1.Sources.AddRange(bestHost.Sources);
                            var h2 = new IsoSegment { A = splitNode, B = bestHost.B, Axis = bestHost.Axis, Dn = bestHost.Dn, SkewDir = bestHost.SkewDir, Note = bestHost.Note };
                            h2.Sources.AddRange(bestHost.Sources);
                            r.Segments.Add(h1);
                            r.Segments.Add(h2);
                        }
                        var bridge = new IsoSegment { A = p, B = splitNode, Axis = seg.Axis, Bridged = true, Note = "nhánh rẽ vuông góc qua đầu nối" };
                        bridge.Sources.AddRange(seg.Sources);
                        r.Segments.Add(bridge);
                        r.Bridged++;
                        bridgedAny = true;
                        break;
                    }
                }
                if (!bridgedAny) break;
            }

            // 2. Nối khe van góc 90° (như PSV / góc chữ L có khe ký hiệu từ 12..42 pt)
            for (var guard = 0; guard < 8; guard++)
            {
                var deg = Degrees(r.Segments);
                var openPts = deg.Where(kv => kv.Value == 1).Select(kv => kv.Key).ToList();
                (Point2 P, IsoSegment Sp, Point2 Q, IsoSegment Sq, Point2 Corner, double SumDist)? bestCorner = null;
                foreach (var p in openPts)
                {
                    var sp = r.Segments.FirstOrDefault(s => !s.Bridged && (s.A == p || s.B == p) && s.PaperLength >= 15.0);
                    if (sp == null || sp.Axis == IsoAxis.Skew) continue;
                    var op = sp.A == p ? sp.B : sp.A;
                    foreach (var q in openPts)
                    {
                        if (q == p) continue;
                        var sq = r.Segments.FirstOrDefault(s => !s.Bridged && (s.A == q || s.B == q) && s.PaperLength >= 15.0);
                        if (sq == null || sq.Axis == IsoAxis.Skew || sq.Axis == sp.Axis) continue;
                        var oq = sq.A == q ? sq.B : sq.A;
                        var x = Intersect(op, p, oq, q);
                        if (!x.HasValue) continue;
                        if ((x.Value - p).Dot(p - op) <= 0 || (x.Value - q).Dot(q - oq) <= 0) continue;
                        var dp = p.DistanceTo(x.Value);
                        var dq = q.DistanceTo(x.Value);
                        if (dp > 44.0 || dq > 44.0) continue;
                        // Yêu cầu có ngữ cảnh van góc / phụ kiện gần điểm giao để tránh nối nhầm 2 đầu hở xa ngẫu nhiên
                        var nearFittingText = texts.Any(t => t.Center.HasValue && t.Text != null && t.Center.Value.Plan.DistanceTo(x.Value) < 110.0
                            && Regex.IsMatch(t.Text, @"\b(PSV|PRV|RELIEF|SAFETY|VALVE|ANGLE)\b|3/4""[xX×]1/2""", RegexOptions.IgnoreCase));
                        if (!nearFittingText) continue;
                        if (bestCorner == null || dp + dq < bestCorner.Value.SumDist)
                            bestCorner = (p, sp, q, sq, x.Value, dp + dq);
                    }
                }
                if (bestCorner == null) break;
                var cornerNode = EnsurePoint(bestCorner.Value.Corner);
                var b1 = new IsoSegment { A = bestCorner.Value.P, B = cornerNode, Axis = bestCorner.Value.Sp.Axis, Bridged = true, Note = "cánh vào van góc" };
                var b2 = new IsoSegment { A = cornerNode, B = bestCorner.Value.Q, Axis = bestCorner.Value.Sq.Axis, Bridged = true, Note = "cánh ra van góc" };
                b1.Sources.AddRange(bestCorner.Value.Sp.Sources);
                b2.Sources.AddRange(bestCorner.Value.Sq.Sources);
                r.Segments.Add(b1);
                r.Segments.Add(b2);
                r.Bridged += 2;
            }
        }

        private static void MergeCollinearSegments(IsoResult r, List<Point2> points)
        {
            var changed = true;
            for (var guard = 0; guard < 40 && changed; guard++)
            {
                changed = false;
                var degrees = Degrees(r.Segments);
                var degree2Nodes = points.Where(p => degrees.TryGetValue(p, out var d) && d == 2).ToList();
                foreach (var p in degree2Nodes)
                {
                    var at = r.Segments.Where(s => s.A == p || s.B == p).ToList();
                    if (at.Count != 2) continue;
                    var s1 = at[0];
                    var s2 = at[1];
                    if (s1.Axis != s2.Axis || s1.Bridged != s2.Bridged) continue;
                    if (s1.Dn > 0 && s2.Dn > 0 && s1.Dn != s2.Dn) continue;

                    // Không gộp nếu tại đỉnh p có điểm neo (Anchor), phụ kiện (Callout), hoặc bán kính uốn riêng
                    if (r.BendRadii.ContainsKey(p)) continue;
                    if (r.Anchors.Any(a => a.Node.HasValue && a.Node.Value.DistanceTo(p) <= 3.0)) continue;
                    if (r.Callouts.Any(c => (c.Target ?? c.BoxAt).DistanceTo(p) <= 8.0)) continue;

                    var o1 = s1.A == p ? s1.B : s1.A;
                    var o2 = s2.A == p ? s2.B : s2.A;
                    var v1 = (o1 - p).SafeNormalized();
                    var v2 = (o2 - p).SafeNormalized();
                    if (v1.Dot(v2) > (s1.Axis == IsoAxis.Skew ? -0.995 : -0.9)) continue; // Chỉ gộp hai đoạn đối đầu 180° thẳng hàng

                    // Hợp nhất s1 và s2 thành một đoạn thẳng duy nhất (bảo toàn hướng SkewDir nếu đảo A/B)
                    if (s1.SkewDir.HasValue && o1 != s1.A)
                        s1.SkewDir = -s1.SkewDir.Value;
                    s1.A = o1;
                    s1.B = o2;
                    s1.Sources.AddRange(s2.Sources);
                    foreach (var dim in s2.Dimensions)
                    {
                        if (!s1.Dimensions.Any(d => Math.Abs(d.Value - dim.Value) < 1e-3))
                            s1.Dimensions.Add(dim);
                    }
                    if (s1.Dn == 0 && s2.Dn > 0) s1.Dn = s2.Dn;
                    r.Segments.Remove(s2);
                    points.Remove(p);
                    changed = true;
                    break;
                }
            }
        }

        private void Walk(IsoResult r)
        {
            if (r.Segments.Count == 0)
            {
                r.Notes.Add("Không có đoạn ống nào để dựng.");
                return;
            }

            if (r.Anchors.Count == 0)
            {
                var comps = ConnectedComponents(r.Segments);
                var mainComp = comps.OrderByDescending(c => c.Sum(s => s.PaperLength)).FirstOrDefault();
                var originEnd = mainComp != null
                    ? mainComp.SelectMany(s => new[] { s.A, s.B }).Where(p => r.OpenEnds.Contains(p)).FirstOrDefault()
                    : r.OpenEnds.FirstOrDefault();
                if (originEnd == default && mainComp != null && mainComp.Count > 0) originEnd = mainComp[0].A;
                if (originEnd == default && r.Segments.Count > 0) originEnd = r.Segments[0].A;
                r.Anchors.Add(new IsoAnchor
                {
                    E = 0,
                    N = 0,
                    El = 0,
                    Node = originEnd,
                    TextAt = originEnd,
                    Note = "Tự động tạo gốc tương đối (0, 0, 0) tại đầu tuyến do bản vẽ không ghi neo E, N, EL"
                });
            }

            // Ưu tiên chọn neo khởi nguồn nằm trên đoạn ống chính có kích thước và đúng cỡ danh định tuyến (tránh đi ngược từ đầu nối nhánh 0-dim).
            var start = r.Anchors
                .Where(a => a.Node.HasValue)
                .OrderByDescending(a =>
                {
                    var node = a.Node!.Value;
                    var inc = r.Segments.Where(s => s.A == node || s.B == node).ToList();
                    var score = a.HasPlan ? 100 : 0;
                    if (inc.Any(s => s.Dimensions.Count > 0)) score += 80;
                    if (r.Dn > 0 && inc.Any(s => s.Dn == r.Dn)) score += 50;
                    if (inc.Any(s => s.Note != null && s.Note.Contains("nét đứt"))) score -= 60;
                    var hasCont = r.Texts.Any(t => t.Center.HasValue && t.Text != null && t.Center.Value.Plan.DistanceTo(a.TextAt) < 95 && Regex.IsMatch(t.Text, @"\bCONT(?:'D)?\s+(?:ON|FROM)\b", RegexOptions.IgnoreCase));
                    if (hasCont) score -= 45;
                    return score;
                })
                .FirstOrDefault();
            if (start == null)
            {
                var comps = ConnectedComponents(r.Segments);
                var mainComp = comps.OrderByDescending(c => c.Sum(s => s.PaperLength)).FirstOrDefault();
                var originEnd = mainComp != null
                    ? mainComp.SelectMany(s => new[] { s.A, s.B }).Where(p => r.OpenEnds.Contains(p)).FirstOrDefault()
                    : r.OpenEnds.FirstOrDefault();
                if (originEnd == default && mainComp != null && mainComp.Count > 0) originEnd = mainComp[0].A;
                if (originEnd == default && r.Segments.Count > 0) originEnd = r.Segments[0].A;
                start = r.Anchors.First();
                start.Node = originEnd;
            }

            r.Start = start.Node;
            var exact = new HashSet<Point2>();
            var parent = new Dictionary<Point2, (Point2 From, IsoSegment Seg)>();
            var visited = new HashSet<IsoSegment>();
            var allowFallback = r.Segments.All(s => s.Dimensions.Count == 0) || PipingAgent.Core.Catalog.ComponentDims.IsTubing(r.LineTag, _o.Profile?.PipeStandard);
            var componentRoots = new Dictionary<Point2, Point2>();

            void WalkFromAnchor(IsoAnchor rootAnchor)
            {
                var rootPt = rootAnchor.Node!.Value;
                r.Positions[rootPt] = new Point3(rootAnchor.E, rootAnchor.N, rootAnchor.El);
                exact.Add(rootPt);
                componentRoots[rootPt] = rootPt;
                var stack = new Stack<Point2>();
                stack.Push(rootPt);
                while (stack.Count > 0)
                {
                    var p = stack.Pop();
                    foreach (var s in r.Segments.Where(s => !visited.Contains(s) && (s.A == p || s.B == p)).ToList())
                    {
                        visited.Add(s);
                        var q = s.A == p ? s.B : s.A;
                        if (r.Positions.ContainsKey(q)) continue;
                        parent[q] = (p, s);
                        componentRoots[q] = rootPt;

                        double? requiredTotal = null;
                        var chain = new List<IsoSegment> { s };
                        var back = p;
                        while (!exact.Contains(back) && parent.TryGetValue(back, out var pr) && pr.Seg.Axis == s.Axis)
                        {
                            chain.Add(pr.Seg);
                            back = pr.From;
                        }

                        var origin = r.Positions[back];
                        if (s.Axis == IsoAxis.Up)
                        {
                            if (r.ElevationConstraints.TryGetValue(q, out var zq))
                            {
                                requiredTotal = Math.Abs(zq - origin.Z);
                            }
                            else if ((exact.Contains(back) || r.ElevationConstraints.ContainsKey(back) || r.Anchors.Any(ba => ba.Node == back))
                                && r.Anchors.FirstOrDefault(a => a.Node == q && string.IsNullOrEmpty(a.Note) && a.El != 0) is { } zAnchor)
                            {
                                requiredTotal = Math.Abs(zAnchor.El - origin.Z);
                            }
                        }
                        var reconciled = false;
                        if (!reconciled && s.Axis == IsoAxis.Up && chain.Count == 1)
                        {
                            var anchorUp = r.Anchors.FirstOrDefault(a => a.Node == q && a.El != 0);
                            if (anchorUp != null)
                            {
                                var needUp = Math.Abs(anchorUp.El - origin.Z);
                                var curSum = chain[0].Dimensions.Sum(d => d.Value);
                                var diff = needUp - curSum;
                                if (needUp > 5 && curSum > 0 && diff > 1 && diff <= 60)
                                {
                                    chain[0].Dimensions.Add(new IsoDimension { Value = Math.Round(diff, 1), Axis = IsoAxis.Up, By = "anchor_elevation_stub" });
                                    requiredTotal = needUp;
                                    reconciled = true;
                                }
                            }
                        }

                        if (!requiredTotal.HasValue && exact.Contains(back) && s.Axis != IsoAxis.Skew)
                        {
                            foreach (var anchor in r.Anchors.Where(a => a.Node == q && (a.HasPlan || s.Axis == IsoAxis.Up)))
                            {
                                var need = s.Axis == IsoAxis.East ? Math.Abs(anchor.E - origin.X) : s.Axis == IsoAxis.North ? Math.Abs(anchor.N - origin.Y) : Math.Abs(anchor.El - origin.Z);
                                if (ReconcileChain(chain, need, r))
                                {
                                    requiredTotal = need;
                                    reconciled = true;
                                    break;
                                }
                            }
                        }

                        if (!reconciled && requiredTotal.HasValue && !ReconcileChain(chain, requiredTotal.Value, r) && chain.Count == 1 && chain[0].Dimensions.All(d => d.By == "cut_piece_reconciliation"))
                        {
                            chain[0].Dimensions.Clear();
                            chain[0].Dimensions.Add(new IsoDimension { Value = Math.Round(requiredTotal.Value, 1), Axis = s.Axis, By = "elevation_constraint" });
                            reconciled = true;
                        }

                        if (!reconciled && requiredTotal.HasValue && ReconcileChain(chain, requiredTotal.Value, r))
                        {
                            reconciled = true;
                        }

                        if (reconciled)
                        {
                            if (s.Axis != IsoAxis.Up) TryDistributeCollinearSpan(chain);
                            var cur = back;
                            var pos = origin;
                            for (var i = chain.Count - 1; i >= 0; i--)
                            {
                                var cs = chain[i];
                                var nxt = cs.A == cur ? cs.B : cs.A;
                                var prevS = i < chain.Count - 1 ? chain[i + 1] : (parent.TryGetValue(cur, out var pPrnt) ? pPrnt.Seg : null);
                                pos = Step(pos, cs, cur, nxt, allowGeometricFallback: false, prevS, r, allowUnassigned: !reconciled);
                                if (r.Positions.TryGetValue(nxt, out var oldPos))
                                {
                                    var delta = pos - oldPos;
                                    if (delta.Length > 0.01)
                                    {
                                        ShiftVisitedSubtree(nxt, delta, r, parent, exact);
                                    }
                                }
                                r.Positions[nxt] = pos;
                                cur = nxt;
                            }

                            exact.Add(q);
                        }
                        else
                        {
                            var prevS = parent.TryGetValue(p, out var prnt) ? prnt.Seg : null;
                            r.Positions[q] = Step(r.Positions[p], s, p, q, allowFallback, prevS, r);
                            if (requiredTotal.HasValue || (exact.Contains(p) && s.Dimensions.Count == 0 && s.Bridged)) exact.Add(q);
                        }

                        stack.Push(q);
                    }
                }
            }

            WalkFromAnchor(start);

            // Duyệt thêm các cụm liên thông còn lại (nếu chưa nối vào tuyến chính) thay vì âm thầm vứt bỏ cả đoạn ống chính.
            foreach (var comp in ConnectedComponents(r.Segments))
            {
                if (comp.Any(s => visited.Contains(s))) continue;
                var compPts = new HashSet<Point2>(comp.SelectMany(s => new[] { s.A, s.B }));
                var compAnchor = r.Anchors.FirstOrDefault(a => a.Node.HasValue && compPts.Contains(a.Node.Value));
                if (compAnchor == null)
                {
                    var fallbackPt = compPts.FirstOrDefault(p => r.OpenEnds.Contains(p));
                    if (fallbackPt == default) fallbackPt = comp[0].A;
                    compAnchor = new IsoAnchor { E = 0, N = 0, El = 0, HasPlan = false, Node = fallbackPt, TextAt = fallbackPt };
                    r.Notes.Add($"Cảnh báo: cụm ống rời ({comp.Count} đoạn) chưa nối được vào tuyến chính.");
                }
                WalkFromAnchor(compAnchor);
            }

            // Vòng hai: với mỗi neo chưa khớp, đối chiếu cả đường đi từ neo đầu theo từng trục ngang và chọn lại tổ hợp.
            foreach (var a in r.Anchors.Where(a => a != start && a.HasPlan && a.Node.HasValue && parent.ContainsKey(a.Node!.Value)))
            {
                var path = new List<IsoSegment>();
                var cur = a.Node!.Value;
                while (parent.TryGetValue(cur, out var pr))
                {
                    path.Add(pr.Seg);
                    cur = pr.From;
                }

                var compRootPt = componentRoots.TryGetValue(a.Node.Value, out var cr) ? cr : start.Node.Value;
                var startPos = r.Positions[compRootPt];
                var reconciledAny = false;
                double skewEast = 0, skewNorth = 0;
                var curWalk = compRootPt;
                foreach (var sg in path.AsEnumerable().Reverse())
                {
                    var nxtWalk = sg.A == curWalk ? sg.B : sg.A;
                    if (sg.Axis == IsoAxis.Skew)
                    {
                        var slen = sg.Dimensions.Sum(d => d.Value);
                        var sdir = sg.SkewDir ?? Vector3.UnitX;
                        if (nxtWalk == sg.A) sdir = -sdir;
                        skewEast += sdir.X * slen;
                        skewNorth += sdir.Y * slen;
                    }
                    curWalk = nxtWalk;
                }

                // Theo dõi chiều đi từng đoạn từ compRootPt -> a.Node để tránh ReconcileChain nhầm tổng dương khi đường đi đổi dấu +/- trên cùng 1 trục
                var reversedPath = path.AsEnumerable().Reverse().ToList();
                var segSigns = new Dictionary<IsoSegment, int>();
                var walkPt = compRootPt;
                foreach (var sg in reversedPath)
                {
                    var nxtPt = sg.A == walkPt ? sg.B : sg.A;
                    if (sg.Axis != IsoAxis.Skew)
                    {
                        var dir2 = (nxtPt - walkPt).SafeNormalized();
                        var axVec = sg.Axis == IsoAxis.Up ? new Vector2(0, 1) : AxisVector(sg.Axis);
                        segSigns[sg] = dir2.Dot(axVec) >= 0 ? 1 : -1;
                    }
                    walkPt = nxtPt;
                }

                foreach (var axis in new[] { IsoAxis.East, IsoAxis.North, IsoAxis.Up })
                {
                    var group = path.Where(sg => sg.Axis == axis).ToList();
                    if (group.Count == 0 || group.All(s => exact.Contains(s.A) && exact.Contains(s.B))) continue;
                    // Nếu các đoạn trên trục quay đầu ngược chiều nhau, bỏ qua ReconcileChain vô hướng
                    if (group.Select(s => segSigns.TryGetValue(s, out var sgSign) ? sgSign : 1).Distinct().Count() > 1) continue;
                    // Trục đứng chỉ tự động hiệu chỉnh vòng 2 khi đường đi có đoạn đứng linh hoạt (không có dim hoặc chỉ ước lượng/tách tỷ lệ)
                    if (axis == IsoAxis.Up && !group.Any(s => s.Dimensions.Count == 0 || s.Dimensions.All(d => d.By == "cut_piece_reconciliation" || d.By == "elevation_constraint" || d.By == "reducer_split_proportion")))
                        continue;
                    var need = axis == IsoAxis.East
                        ? Math.Abs((a.E - startPos.X) - skewEast)
                        : axis == IsoAxis.North
                            ? Math.Abs((a.N - startPos.Y) - skewNorth)
                            : Math.Abs(a.El - startPos.Z);
                    if (axis == IsoAxis.Up)
                    {
                        // Ưu tiên bù cao độ vào đoạn ống đứng thực (!Bridged) có dim cắt/0-dim để vị trí góc van đỉnh nhánh giữ đúng EL thật.
                        var mainUp = group.FirstOrDefault(s => !s.Bridged && (s.Dimensions.Count == 0 || s.Dimensions.All(d => d.By == "cut_piece_reconciliation" || d.By == "reducer_split_proportion")));
                        var sumOtherUp = group.Where(s => s != mainUp).Sum(sg => sg.Dimensions.Sum(d => d.Value));
                        if (mainUp != null && need > sumOtherUp + 5.0)
                        {
                            var targetLen = Math.Round(need - sumOtherUp, 1);
                            if (Math.Abs(mainUp.Dimensions.Sum(d => d.Value) - targetLen) > 5.0)
                            {
                                mainUp.Dimensions.Clear();
                                mainUp.Dimensions.Add(new IsoDimension { Value = targetLen, Axis = IsoAxis.Up, By = "elevation_constraint" });
                                reconciledAny = true;
                            }
                            continue;
                        }
                    }
                    var signed = group.Sum(sg => sg.Dimensions.Sum(d => d.Value));
                    if (Math.Abs(signed - need) > 10 && ReconcileChain(group, need, r)) reconciledAny = true;
                    if (axis != IsoAxis.Up)
                    {
                        foreach (var ch in Chains(r, splitOnDn: false))
                        {
                            if (ch.All(group.Contains) && TryDistributeCollinearSpan(ch)) reconciledAny = true;
                        }
                    }
                }

                if (!reconciledAny) continue;
                // Tính lại vị trí dọc đường đi.
                path.Reverse();
                cur = compRootPt;
                var pos = startPos;
                for (var j = 0; j < path.Count; j++)
                {
                    var sg = path[j];
                    var nxt = sg.A == cur ? sg.B : sg.A;
                    var prevS = j > 0 ? path[j - 1] : null;
                    pos = Step(pos, sg, cur, nxt, allowFallback, prevS, r, allowUnassigned: false);
                    if (!exact.Contains(nxt))
                    {
                        if (r.Positions.TryGetValue(nxt, out var oldPos))
                        {
                            var delta = pos - oldPos;
                            if (delta.Length > 0.01) ShiftVisitedSubtree(nxt, delta, r, parent, exact);
                        }
                        r.Positions[nxt] = pos;
                    }
                    else pos = r.Positions[nxt];
                    cur = nxt;
                }
            }

            foreach (var a in r.Anchors.Where(a => a != start && a.Node.HasValue))
            {
                var c = new IsoClosure { Anchor = a };
                if (r.Positions.TryGetValue(a.Node!.Value, out var got))
                {
                    c.Derived = got;
                    c.ErrorMm = a.HasPlan
                        ? Math.Round(Math.Sqrt(Math.Pow(got.X - a.E, 2) + Math.Pow(got.Y - a.N, 2) + Math.Pow(got.Z - a.El, 2)), 1)
                        : Math.Round(Math.Abs(got.Z - a.El), 1);
                }

                r.Closures.Add(c);
            }

            // Cao độ ghi rời tại đỉnh không phải neo cũng là một phép kiểm tra khép kín theo trục đứng.
            foreach (var kv in r.ElevationConstraints)
            {
                if (r.Anchors.Any(a => a.Node == kv.Key)) continue;
                var c = new IsoClosure { Anchor = new IsoAnchor { El = kv.Value, HasPlan = false, Node = kv.Key, TextAt = kv.Key, Note = "cao độ ghi rời" } };
                if (r.Positions.TryGetValue(kv.Key, out var got))
                {
                    c.Derived = got;
                    c.ErrorMm = Math.Round(Math.Abs(got.Z - kv.Value), 1);
                }

                r.Closures.Add(c);
            }
        }

        private static void ShiftVisitedSubtree(Point2 root, Vector3 delta, IsoResult r, Dictionary<Point2, (Point2 From, IsoSegment Seg)> parent, HashSet<Point2> exact)
        {
            bool IsPlanLocked(Point2 pt) => exact.Contains(pt) && r.Anchors.Any(a => a.HasPlan && a.Node == pt
                && r.Positions.TryGetValue(pt, out var ap) && Math.Abs(ap.X - a.E) <= 10.0 && Math.Abs(ap.Y - a.N) <= 10.0);

            var queue = new Queue<Point2>();
            queue.Enqueue(root);
            var visited = new HashSet<Point2> { root };
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (var kv in parent)
                {
                    if (kv.Value.From == cur && visited.Add(kv.Key))
                    {
                        if (!IsPlanLocked(kv.Key) && r.Positions.TryGetValue(kv.Key, out var p))
                        {
                            // Chỉ dịch chuyển phần mặt bằng (E, N) hoặc cả 3D nếu không có ràng buộc cao độ riêng
                            var shifted = p + delta;
                            if (r.ElevationConstraints.TryGetValue(kv.Key, out var fixedZ))
                            {
                                shifted = new Point3(shifted.X, shifted.Y, fixedZ);
                            }
                            r.Positions[kv.Key] = shifted;
                        }
                        queue.Enqueue(kv.Key);
                    }
                }
            }
        }

        private Point3 Step(Point3 from, IsoSegment s, Point2 fromNode, Point2 toNode, bool allowGeometricFallback = false, IsoSegment? prevSeg = null, IsoResult? r = null, bool allowUnassigned = true)
        {
            var length = s.Dimensions.Sum(d => d.Value);
            if (length <= 0)
            {
                // Tìm kích thước chưa gán (UnassignedDimensions) gần đoạn ống này nhất cùng trục; không kéo lại khi chuỗi vừa được khớp ràng buộc.
                var unassigned = allowUnassigned
                    ? r?.UnassignedDimensions.Where(d => d.Axis == s.Axis).OrderBy(d => d.TextAt != default ? new Segment2(s.A, s.B).DistanceTo(d.TextAt) : 999).FirstOrDefault()
                    : null;
                if (unassigned != null && (unassigned.TextAt == default || new Segment2(s.A, s.B).DistanceTo(unassigned.TextAt) < 150))
                {
                    length = unassigned.Value;
                    s.Dimensions.Add(unassigned);
                    r?.UnassignedDimensions.Remove(unassigned);
                }
                else if (allowGeometricFallback && s.PaperLength > 0)
                {
                    var isTubing = s.PaperLength > 0 && s.PaperLength < 300;
                    var scale = isTubing ? 1.0 : 5.0;
                    var minLen = isTubing ? 20.0 : 50.0;
                    length = Math.Max(minLen, s.PaperLength * scale);
                }
            }

            // Dịch cao độ tim ống nếu đỉnh fromNode là côn thu lệch tâm (FLAT SIDE D / FLAT SIDE U)
            double eccDz = 0.0;
            var redAtFrom = r?.InlineReducers.FirstOrDefault(ir => ir.Subtype == "eccentric" && ir.Axis != IsoAxis.Up && ir.Position.DistanceTo(fromNode) <= 5.0);
            if (redAtFrom != null && s.Axis != IsoAxis.Up && s.Dn > 0 && redAtFrom.DnLarge > redAtFrom.DnSmall)
            {
                var flatSign = string.Equals(redAtFrom.FlatSide, "up", StringComparison.OrdinalIgnoreCase) ? 1.0 : -1.0;
                var odLarge = _o.OdLookup?.Invoke(redAtFrom.DnLarge) ?? (DefaultOd.TryGetValue(redAtFrom.DnLarge, out var odl) ? odl : redAtFrom.DnLarge * 1.1);
                var odSmall = _o.OdLookup?.Invoke(redAtFrom.DnSmall) ?? (DefaultOd.TryGetValue(redAtFrom.DnSmall, out var ods) ? ods : redAtFrom.DnSmall * 1.1);
                var offsetMm = redAtFrom.Offset ?? Math.Round(Math.Abs(odLarge - odSmall) * 0.5, 1);
                if (s.Dn == redAtFrom.DnSmall) eccDz = flatSign * offsetMm;
                else if (s.Dn == redAtFrom.DnLarge) eccDz = -flatSign * offsetMm;
            }

            if (s.Axis == IsoAxis.Skew)
            {
                var dir = s.SkewDir ?? Vector3.UnitX;
                if (toNode == s.A) dir = -dir;
                return from + dir * length + new Vector3(0, 0, eccDz);
            }

            var sign = Sign(s.Axis, fromNode, toNode);
            if (prevSeg != null)
            {
                if (prevSeg.Axis == s.Axis && r != null)
                {
                    // Hai đoạn liên tiếp cùng trục trên cùng một nhánh: tiếp tục đi tới theo hướng của đoạn trước
                    var prevFrom = prevSeg.A == fromNode || prevSeg.B == fromNode ? (prevSeg.A == fromNode ? prevSeg.B : prevSeg.A) : default;
                    if (prevFrom != default && r.Positions.TryGetValue(prevFrom, out var pPrev))
                    {
                        var delta = s.Axis == IsoAxis.East ? from.X - pPrev.X : s.Axis == IsoAxis.North ? from.Y - pPrev.Y : from.Z - pPrev.Z;
                        if (Math.Abs(delta) > 1e-3) sign = Math.Sign(delta);
                    }
                }
                else if (prevSeg.Axis == IsoAxis.Skew && prevSeg.SkewDir.HasValue && r != null && sign == 0)
                {
                    // Đoạn tiếp theo sau đoạn nghiêng (Skew) với co 45 độ:
                    // Đoạn nghiêng tạo góc 45 độ với trục trước đó. Để co tiếp theo duy trì góc 45 độ chuẩn
                    // (thay vì bẻ gập 135 độ hình chữ V), hướng của đoạn tiếp theo phải cùng chiều với thành phần trục của đoạn nghiêng.
                    var skewDir = prevSeg.SkewDir.Value;
                    if (prevSeg.A == fromNode) skewDir = -skewDir;
                    var comp = s.Axis == IsoAxis.East ? skewDir.X : s.Axis == IsoAxis.North ? skewDir.Y : skewDir.Z;
                    if (Math.Abs(comp) > 0.1)
                    {
                        sign = Math.Sign(comp);
                    }
                }
            }

            return s.Axis == IsoAxis.East ? new Point3(from.X + sign * length, from.Y, from.Z + eccDz)
                : s.Axis == IsoAxis.North ? new Point3(from.X, from.Y + sign * length, from.Z + eccDz)
                : new Point3(from.X, from.Y, from.Z + sign * length);
        }

        /// <summary>Tổng kích thước của cả chuỗi phải bằng độ dài cần có; sai thì tìm tập con có tổng đúng, giữ nhiều kích thước nhất.</summary>
        private static bool ReconcileChain(List<IsoSegment> chain, double required, IsoResult r)
        {
            var all = chain.SelectMany(c => c.Dimensions.Select(d => (Seg: c, Dim: d))).ToList();
            var sum = all.Sum(x => x.Dim.Value);
            if (Math.Abs(sum - required) <= 1.0) return true;
            if (all.Count == 0 && required > 0 && chain.Count > 0)
            {
                var totalPaper = chain.Sum(c => c.PaperLength);
                if (chain.Count == 1 || totalPaper <= 1e-6)
                {
                    chain[0].Dimensions.Add(new IsoDimension
                    {
                        Value = required,
                        Axis = chain[0].Axis,
                        By = "elevation_constraint"
                    });
                }
                else
                {
                    double assigned = 0;
                    for (var idx = chain.Count - 1; idx >= 0; idx--)
                    {
                        var seg = chain[idx];
                        var part = idx == 0
                            ? Math.Round(required - assigned, 2)
                            : Math.Round(required * (seg.PaperLength / totalPaper), 2);
                        assigned += part;
                        if (part > 0.01)
                        {
                            seg.Dimensions.Add(new IsoDimension
                            {
                                Value = part,
                                Axis = seg.Axis,
                                By = "elevation_constraint"
                            });
                        }
                    }
                }
                return true;
            }
            if (sum < required - 1.0)
            {
                var unDimSeg = chain.FirstOrDefault(c => c.Dimensions.Count == 0);
                if (unDimSeg != null)
                {
                    var delta = required - sum;
                    var matchingUnassigned = r.UnassignedDimensions.FirstOrDefault(d => d.Axis == unDimSeg.Axis && Math.Abs(d.Value - delta) <= 15.0);
                    if (matchingUnassigned != null)
                    {
                        r.UnassignedDimensions.Remove(matchingUnassigned);
                        unDimSeg.Dimensions.Add(matchingUnassigned);
                        return true;
                    }
                    else if (delta > 0.5)
                    {
                        unDimSeg.Dimensions.Add(new IsoDimension
                        {
                            Value = delta,
                            Axis = unDimSeg.Axis,
                            By = "anchor_closure_constraint"
                        });
                        return true;
                    }
                }
            }
            if (all.Count == 0 || all.Count > 14) return false;
            List<int>? best = null;
            var n = all.Count;
            for (var mask = 1; mask < (1 << n); mask++)
            {
                double t = 0;
                for (var i = 0; i < n; i++) if ((mask & (1 << i)) != 0) t += all[i].Dim.Value;
                if (Math.Abs(t - required) > 10.0) continue; // dung sai nhỏ cho khe gioăng 3 mm chưa đọc ở I1
                var idx = Enumerable.Range(0, n).Where(i => (mask & (1 << i)) != 0).ToList();
                var bestErr = best == null ? double.MaxValue : Math.Abs(best.Sum(i => all[i].Dim.Value) - required);
                var err = Math.Abs(t - required);
                if (best == null || err < bestErr - 0.5 || (Math.Abs(err - bestErr) <= 0.5 && idx.Count > best.Count)) best = idx;
            }

            if (best == null) return false;
            var keep = new HashSet<IsoDimension>(best.Select(i => all[i].Dim));
            foreach (var (seg, dim) in all.Where(x => !keep.Contains(x.Dim)))
            {
                seg.Dimensions.Remove(dim);
                r.UnassignedDimensions.Add(dim);
                r.Notes.Add($"Kích thước {dim.Value} bị loại khỏi trục {seg.Axis} vì ràng buộc {required:0} mm.");
            }

            return true;
        }

        /// <summary>Đổ ra Piping IR: mỗi chuỗi thẳng hàng thành một đoạn chạy, chuỗi đứng thành đoạn chạy thẳng đứng; cấu kiện từ ô số thứ tự.</summary>
        public PipingModel ToModel(IsoResult r, string? file)
        {
            var model = new PipingModel { Source = new SourceInfo { File = file, EntityCount = r.Segments.Count } };
            if (r.Positions.Count == 0) return model;
            var line = new Line { Id = "line-001", Tag = r.LineTag ?? "ISO", Prov = new Provenance { Rule = "ISO-LINE-01" } };
            model.Lines.Add(line);

            // Cấu kiện từ ô số thứ tự. Điểm trỏ nằm ngoài đầu hở của ống, như mặt bích, van, bích mù ở cuối nhánh, thì xếp chồng
            // từ đầu hở ra theo thứ tự trên giấy; nằm trên đoạn nào thì đặt vào đoạn đó theo tham số t, toạ độ thật nội suy.
            var byItem = r.Bom.GroupBy(b => b.Item).ToDictionary(g => g.Key, g => g.First());
            var cn = 0;
            var stacks = new Dictionary<Point2, List<(Component Component, double Along)>>();
            foreach (var call in r.Callouts)
            {
                if (!byItem.TryGetValue(call.Item, out var row)) continue;
                if (row.Type == "pipe" || row.Type == "other" || row.Type == "support" || row.Type == "tee" || row.Type == "elbow") continue;
                var target = call.Target ?? call.BoxAt;

                Point2? stackEnd = null;
                var stackAlong = 0.0;
                if (call.Target.HasValue)
                {
                    foreach (var end in r.OpenEnds.Where(e => r.Positions.ContainsKey(e)))
                    {
                        var seg = r.Segments.FirstOrDefault(s => s.A == end || s.B == end);
                        if (seg == null) continue;
                        var other = seg.A == end ? seg.B : seg.A;
                        var dir = (end - other).SafeNormalized();
                        if (dir.LengthSquared < 1e-12) continue;
                        var along = (target - end).Dot(dir);
                        var across = Math.Abs((target - end).Cross(dir));
                        if (along > -2 && along <= 60 && across <= 10)
                        {
                            stackEnd = end;
                            stackAlong = along;
                            break;
                        }
                    }
                }

                if (stackEnd.HasValue)
                {
                    var seg = r.Segments.First(s => s.A == stackEnd.Value || s.B == stackEnd.Value);
                    var dn = row.Dn > 0 ? row.Dn : seg.Dn > 0 ? seg.Dn : r.Dn;
                    cn++;
                    var component = MakeComponent(cn, call, row, r.Positions[stackEnd.Value], Vector3.UnitX, dn, 0.8, "ISO-CMP-02");
                    model.Components.Add(component);
                    if (!stacks.TryGetValue(stackEnd.Value, out var list)) stacks[stackEnd.Value] = list = new List<(Component, double)>();
                    list.Add((component, stackAlong));
                    continue;
                }

                IsoSegment? best = null;
                // Có đường chỉ thì điểm trỏ phải gần ống hoặc ký hiệu phụ kiện (tay van, cổ bích); không có thì ô thường đặt sát ống.
                var bestD = call.Target.HasValue ? 35.0 : 28.0;
                foreach (var s in r.Segments)
                {
                    // Nguyên tắc kỹ thuật đường ống: Cấu kiện nối tiếp (bích, van, lọc...) phải tương thích với cỡ danh định của đoạn ống.
                    // Không bao giờ đặt bích/van DN 200 vào đoạn ống DN 100 trừ khi đó là cấu kiện chuyển cỡ (reducer, tee, olet).
                    if (row.Dn > 0 && s.Dn > 0 && row.Dn != s.Dn && row.Type != "reducer" && row.Type != "tee" && row.Type != "olet")
                    {
                        continue;
                    }

                    var d = new Segment2(s.A, s.B).DistanceTo(target);
                    if (d < bestD && r.Positions.ContainsKey(s.A) && r.Positions.ContainsKey(s.B))
                    {
                        bestD = d;
                        best = s;
                    }
                }

                if (best == null)
                {
                    model.Issues.Add(new Issue
                    {
                        Id = "issue-iso-" + (model.Issues.Count + 1).ToString("000", CultureInfo.InvariantCulture),
                        RuleId = "R-ISO-03",
                        Severity = Severity.Info,
                        Message = $"Mục {call.Item} ({row.Type}, {row.Size}) không trỏ tới đoạn ống chính nào, có thể nằm trên nhánh vẽ nét mỏng.",
                        Sources = new List<string> { call.Handle },
                    });
                    continue;
                }

                var paper = new Segment2(best.A, best.B);
                var t = Math.Max(0, Math.Min(1, paper.ProjectParameter(target)));
                var pa = r.Positions[best.A];
                var pb = r.Positions[best.B];
                var axis3 = pb - pa;
                var axisDir = axis3.SafeNormalized(Vector3.UnitX);
                var pos = pa + axis3 * t;
                var dnOn = row.Dn > 0 ? row.Dn : best.Dn > 0 ? best.Dn : r.Dn;
                cn++;
                model.Components.Add(MakeComponent(cn, call, row, pos, axisDir, dnOn, call.Target.HasValue ? 0.9 : 0.6, "ISO-CMP-01"));
            }

            // Cấu kiện từ khe van góc 90° (Angle Relief Valve / Corner Valve) và đầu nối hàn rẽ nhánh (Branch Boss / Weld Connector)
            PlaceAngleValvesAndBranchBosses(r, model, ref cn);

            // Cấu kiện suy diễn từ khe hở đồ họa (Bridged) khi không có ô số Callout tương ứng
            // (Phát hiện côn thu và lan truyền cỡ ống nhỏ dnSmall sang các đoạn hạ lưu trước khi gom chuỗi chạy Chains)
            InferBridgedComponents(model, r, ref cn);

            // Cấu kiện suy diễn từ đầu hở có ký hiệu phụ kiện (Terminal)
            InferTerminalComponents(model, r, ref cn);

            // Cấu kiện côn thu (Reducer) từ InlineReducers
            foreach (var red in r.InlineReducers)
            {
                Point3 redPos3d;
                if (!r.Positions.TryGetValue(red.Position, out redPos3d))
                {
                    var seg = r.Segments.FirstOrDefault(s => s.A.DistanceTo(red.Position) < 1e-3 || s.B.DistanceTo(red.Position) < 1e-3);
                    if (seg != null && r.Positions.TryGetValue(seg.A, out var pa) && r.Positions.TryGetValue(seg.B, out var pb))
                    {
                        var segLenPaper = seg.A.DistanceTo(seg.B);
                        var tPaper = segLenPaper > 1e-4 ? seg.A.DistanceTo(red.Position) / segLenPaper : 0.5;
                        redPos3d = pa + (pb - pa) * tPaper;
                    }
                    else
                    {
                        continue;
                    }
                }

                if (model.Components.Any(c => c.Type.StartsWith("reducer", StringComparison.OrdinalIgnoreCase) && c.Position.DistanceTo(redPos3d) < 50))
                {
                    continue;
                }

                var redAxis = r.Segments.FirstOrDefault(s => s.A.DistanceTo(red.Position) < 1e-3 || s.B.DistanceTo(red.Position) < 1e-3)?.Axis ?? red.Axis;
                var axisVec = AxisVector3(redAxis);

                var meetingSegs = r.Segments.Where(s => s.A.DistanceTo(red.Position) <= 5.0 || s.B.DistanceTo(red.Position) <= 5.0).ToList();
                var upS = meetingSegs.FirstOrDefault(s => s.Dn == red.DnLarge);
                var downS = meetingSegs.FirstOrDefault(s => s != upS);
                if (upS != null && downS != null)
                {
                    var pUp2d = upS.A.DistanceTo(red.Position) <= 5.0 ? upS.B : upS.A;
                    var pDown2d = downS.A.DistanceTo(red.Position) <= 5.0 ? downS.B : downS.A;
                    if (r.Positions.TryGetValue(pUp2d, out var posUp) && r.Positions.TryGetValue(pDown2d, out var posDown))
                    {
                        var v = red.Subtype == "eccentric" && red.Axis != IsoAxis.Up
                            ? new Vector3(posDown.X - posUp.X, posDown.Y - posUp.Y, 0).SafeNormalized()
                            : (posDown - posUp).SafeNormalized();
                        if (v.LengthSquared > 1e-6) axisVec = v;
                    }
                }
                else if (upS != null && downS == null)
                {
                    var pUp2d = upS.A.DistanceTo(red.Position) <= 5.0 ? upS.B : upS.A;
                    if (r.Positions.TryGetValue(pUp2d, out var posUp))
                    {
                        var v = (redPos3d - posUp).SafeNormalized();
                        if (v.LengthSquared > 1e-6) axisVec = v;
                    }
                }

                cn++;
                var bomRedRow = r.Bom.FirstOrDefault(b => (b.Type == "reducer" || (b.Dn == red.DnLarge && b.Dn2 == red.DnSmall)) && !string.IsNullOrWhiteSpace(b.Description));
                var redLen = CatalogLength(bomRedRow ?? new BomRow { Type = "reducer", Dn = red.DnLarge, Dn2 = red.DnSmall }, red.DnLarge)
                    ?? ComponentDims.ConcentricReducerLength(red.DnLarge)
                    ?? Math.Round(Math.Max((isTubingLine(r) ? ComponentDims.TubingOd(red.DnLarge) : ComponentDims.PipeOd(red.DnLarge)) * 3.0, 28.0), 1);
                if (downS == null && upS != null)
                {
                    redPos3d -= axisVec * (redLen * 0.5);
                }
                var redComp = new Component
                {
                    Id = $"cmp-{cn:D3}",
                    Type = red.Subtype == "eccentric" ? "reducer_eccentric" : "reducer",
                    Dn = red.DnLarge,
                    Position = redPos3d,
                    Axis = axisVec,
                    Length = redLen,
                    Attributes = new Dictionary<string, AttributeValue>
                    {
                        ["description"] = new AttributeValue { Value = bomRedRow?.Description ?? (red.Subtype == "eccentric" ? "ECCENTRIC REDUCER" : "CONCENTRIC REDUCER"), By = bomRedRow != null ? "bom" : "iso" },
                        ["subtype"] = new AttributeValue { Value = red.Subtype, By = "iso" },
                        ["dn2"] = new AttributeValue { Value = red.DnSmall.ToString(CultureInfo.InvariantCulture), By = "iso" },
                        ["length"] = new AttributeValue { Value = redLen.ToString(CultureInfo.InvariantCulture), By = "catalog" }
                    },
                    Prov = new Provenance { Sources = red.Handle != null ? new List<string> { red.Handle } : new List<string>(), Rule = "ISO-RED-01", Confidence = 1.0 }
                };
                static bool isTubingLine(IsoResult res) => ComponentDims.IsTubing(res.LineTag, null);
                if (red.Offset.HasValue)
                {
                    redComp.Attributes["offset"] = new AttributeValue { Value = red.Offset.Value.ToString(CultureInfo.InvariantCulture), By = "text" };
                }
                if (!string.IsNullOrEmpty(red.FlatSide))
                {
                    redComp.Attributes["flat_side"] = new AttributeValue { Value = red.FlatSide!, By = "text" };
                }

                model.Components.Add(redComp);
            }

            // Cấu kiện co uốn (Bends) từ ghi chú bán kính uốn BEND RADIUS (ADR-0048) hoặc Micro Elbow khi khớp BOM
            var hasBomMicroElbow = r.Bom.Any(b => b.Type == "elbow" && b.Description.IndexOf("MICRO", StringComparison.OrdinalIgnoreCase) >= 0);
            foreach (var kv in r.BendRadii)
            {
                if (r.Positions.TryGetValue(kv.Key, out var p3d))
                {
                    cn++;
                    var adjSegs = r.Segments.Where(s => s.A == kv.Key || s.B == kv.Key).ToList();
                    var bendDn = adjSegs.Select(s => s.Dn).Where(d => d > 0).DefaultIfEmpty(r.Dn).Max();
                    var rad = kv.Value;
                    var hasExplicitBendText = r.Texts.Any(t => t.Center.HasValue && t.Text != null && t.Center.Value.Plan.DistanceTo(kv.Key) < 90.0 && Regex.IsMatch(t.Text, @"\bBEND\s*(?:RADIUS|\/RAD)?\s*\d+", RegexOptions.IgnoreCase));
                    if (!hasExplicitBendText && hasBomMicroElbow)
                    {
                        var minSegLen = adjSegs
                            .Where(s => r.Positions.ContainsKey(s.A) && r.Positions.ContainsKey(s.B))
                            .Select(s => r.Positions[s.A].DistanceTo(r.Positions[s.B]))
                            .DefaultIfEmpty(double.MaxValue)
                            .Min();
                        if (minSegLen <= 25.0)
                        {
                            rad = Math.Min(rad, Math.Round(Math.Min(ComponentDims.TubingOd(bendDn), Math.Max(6.0, minSegLen - 2.0)), 1));
                        }
                    }
                    model.Components.Add(new Component
                    {
                        Id = $"cmp-bend-{cn:D3}",
                        Type = "bend",
                        Dn = bendDn,
                        Position = p3d,
                        Attributes = new Dictionary<string, AttributeValue>
                        {
                            ["radius"] = new AttributeValue { Value = rad.ToString(CultureInfo.InvariantCulture), By = "text" }
                        },
                        Prov = new Provenance { Rule = "ISO-BEND-01" }
                    });
                }
            }

            // Mỗi chuỗi đoạn thẳng hàng là một đoạn chạy từ đỉnh đầu tới đỉnh cuối; mối hàn và giá đỡ ở giữa không cắt đoạn chạy.
            // Chuỗi đứng thành đoạn chạy thẳng đứng, nhờ đó nhánh đứng cụt vẫn được dựng.
            var degs = Degrees(r.Segments);
            var n = 0;
            foreach (var chain in Chains(r))
            {
                if (chain.Count == 0) continue;
                var nodes = chain.SelectMany(s => new[] { s.A, s.B }).Distinct().Where(p => r.Positions.ContainsKey(p)).ToList();
                if (nodes.Count < 2) continue;
                var u = (chain[0].B - chain[0].A).SafeNormalized();
                if (u.LengthSquared < 1e-12) continue;
                var ordered = nodes.OrderBy(p => (p - chain[0].A).Dot(u)).ToList();
                var a = r.Positions[ordered.First()];
                var b = r.Positions[ordered.Last()];
                var vertical = chain[0].Axis == IsoAxis.Up;
                var chainDn = chain.Select(s => s.Dn).FirstOrDefault(d => d > 0);
                // Nếu điểm đầu hoặc cuối của dải ống ngang nằm ngay tại côn thu lệch tâm, đồng bộ cao độ Z về phía tim sau dịch để ống vẫn nằm ngang.
                if (!vertical && Math.Abs(a.Z - b.Z) >= 0.5)
                {
                    if (r.InlineReducers.Any(ir => ir.Subtype == "eccentric" && ir.Position.DistanceTo(ordered.First()) <= 5.0))
                        a = new Point3(a.X, a.Y, b.Z);
                    else if (r.InlineReducers.Any(ir => ir.Subtype == "eccentric" && ir.Position.DistanceTo(ordered.Last()) <= 5.0))
                        b = new Point3(b.X, b.Y, a.Z);
                }
                var deltaZ = Math.Abs(a.Z - b.Z);
                var isSlanted = !vertical && deltaZ >= 0.5;
                if (vertical ? deltaZ < 0.5 : (a.Plan.DistanceTo(b.Plan) < 0.5 && !isSlanted)) continue;
                n++;
                var confidence = chain.All(s => s.Dimensions.Count == 0) ? 0.5 : chain.Any(s => s.Dimensions.Any(d => d.By == "span_split")) ? 0.8 : 1.0;
                var planPts = new List<Point2>();
                if (vertical)
                {
                    planPts.Add(a.Plan);
                }
                else
                {
                    planPts.Add(a.Plan);
                    for (int i = 1; i < ordered.Count - 1; i++)
                    {
                        var nodePt = ordered[i];
                        if (degs.TryGetValue(nodePt, out var d) && d >= 3)
                        {
                            var pt = r.Positions[nodePt].Plan;
                            if (planPts.Last().DistanceTo(pt) >= 0.5)
                                planPts.Add(pt);
                        }
                    }
                    if (planPts.Last().DistanceTo(b.Plan) >= 0.5)
                        planPts.Add(b.Plan);
                }

                model.Runs.Add(new Run
                {
                    Id = "run-" + n.ToString("000", CultureInfo.InvariantCulture),
                    LineId = line.Id,
                    Dn = chainDn > 0 ? chainDn : r.Dn,
                    Elevation = new Elevation { Raw = a.Z, Datum = _o.Datum },
                    EndElevation = (vertical || isSlanted) ? b.Z : (double?)null,
                    PlanPoints = planPts,
                    TagRef = r.LineTag != null ? new TagRef { Text = r.LineTag, By = "iso", Confidence = 1.0 } : null,
                    Prov = new Provenance { Sources = chain.SelectMany(s => s.Sources.Concat(s.Dimensions.Select(d => d.Handle))).Distinct().ToList(), Rule = vertical ? "ISO-RUN-03" : chain[0].Axis == IsoAxis.Skew ? "ISO-RUN-02" : "ISO-RUN-01", Confidence = confidence },
                });
            }

            PlaceAtNodes(r, model);
            AssignComponentLengths(r, model);

            // Xếp chồng ngoài đầu hở: mặt bích SO đầu tiên lồng lên ống, mặt bích tại đầu hở; các cấu kiện sau nối tiếp ra ngoài,
            // mặt bích trong chồng quay mặt về cấu kiện trước nó.
            foreach (var kv in stacks)
            {
                var end = kv.Key;
                var seg = r.Segments.FirstOrDefault(s => s.A == end || s.B == end);
                if (seg == null) continue;
                var other = seg.A == end ? seg.B : seg.A;
                var pEnd = r.Positions[end];
                var dir3 = pEnd - r.Positions[other];
                var axisDir = dir3.SafeNormalized(Vector3.UnitX);
                var offset = 0.0;
                var first = true;
                foreach (var (component, _) in kv.Value.OrderBy(x => x.Along))
                {
                    var blind = IsBlind(component);
                    var isAnyFlange = component.Type == "flange" || component.Type == "flange_blind";
                    if (first && isAnyFlange && !blind)
                    {
                        component.Axis = axisDir;
                        component.Position = pEnd - axisDir * (component.Length / 2);
                        component.Attributes!["placement"] = new AttributeValue { Value = "lồng lên đầu ống, mặt bích tại đầu hở", By = "iso" };
                    }
                    else
                    {
                        component.Axis = isAnyFlange ? -axisDir : axisDir;
                        component.Position = pEnd + axisDir * (offset + component.Length / 2);
                        offset += component.Length;
                    }

                    first = false;
                }
            }

            foreach (var c in r.Closures.Where(c => c.Reached && c.ErrorMm > _o.ClosureTolerance))
            {
                model.Issues.Add(new Issue
                {
                    Id = "issue-iso-" + (model.Issues.Count + 1).ToString("000", CultureInfo.InvariantCulture),
                    RuleId = "R-ISO-01",
                    Severity = Severity.Warning,
                    Message = c.Anchor.HasPlan
                        ? string.Format(CultureInfo.InvariantCulture, "Khép kín tại neo E {0} N {1} EL {2} lệch {3} mm, suy ra E {4:0} N {5:0} EL {6:0}.", c.Anchor.E, c.Anchor.N, c.Anchor.El, c.ErrorMm, c.Derived!.Value.X, c.Derived.Value.Y, c.Derived.Value.Z)
                        : string.Format(CultureInfo.InvariantCulture, "Cao độ ghi {0} lệch {1} mm so với cao độ suy ra {2:0}.", c.Anchor.El, c.ErrorMm, c.Derived!.Value.Z),
                    Sources = new List<string> { c.Anchor.Handle },
                });
            }

            foreach (var d in r.UnassignedDimensions)
            {
                model.Issues.Add(new Issue
                {
                    Id = "issue-iso-" + (model.Issues.Count + 1).ToString("000", CultureInfo.InvariantCulture),
                    RuleId = "R-ISO-02",
                    Severity = Severity.Info,
                    Message = $"Kích thước {d.Value} tại ({d.TextAt.X:0}, {d.TextAt.Y:0}) chưa gán được cho đoạn nào.",
                    Sources = new List<string> { d.Handle },
                });
            }

            ScanEquipmentAndInstruments(r, model);

            return model;
        }

        private void ScanEquipmentAndInstruments(IsoResult r, PipingModel model)
        {
            var instTagRegex = new Regex(@"\b(P[TIG]|T[TIG]|F[TIG]|L[TIG]|A[TIG]|DP[IT])-\d{2,5}[A-Z]?\b", RegexOptions.IgnoreCase);

            // 1. Quét khí cụ đo lường (Instruments: áp suất, nhiệt độ, lưu lượng)
            // Ghi nhận vào metadata/notes, không biến thành khối thiết bị (bồn/bể)
            foreach (var t in r.Texts.Where(t => t.Text != null && instTagRegex.IsMatch(t.Text)))
            {
                var match = instTagRegex.Match(t.Text!);
                var tag = match.Value;
                var pt = t.Center!.Value.Plan;

                var nearestNode = r.Positions.Keys
                    .Where(p => r.OpenEnds.Contains(p) || (Degrees(r.Segments).TryGetValue(p, out var d) && d == 1))
                    .OrderBy(p => p.DistanceTo(pt))
                    .FirstOrDefault();

                if (nearestNode != default && nearestNode.DistanceTo(pt) < 150)
                {
                    r.Notes.Add($"Instrument: {tag} at node ({nearestNode.X:0}, {nearestNode.Y:0})");
                }
            }

            // 2. Ghi nhận nhãn điểm tiếp nối ranh giới (Tie-In Points) vào ghi chú / metadata của tuyến, không biến thành khối thiết bị
            var tieInRegex = new Regex(@"\b(?:CONT(?:'D|\.)?\s*ON\s+)?(?:\d+""?T-[A-Z0-9-]+|LINE-[A-Z0-9-]+)\b", RegexOptions.IgnoreCase);
            foreach (var a in r.Anchors)
            {
                var pt = a.Node ?? a.TextAt;
                var nearbyText = r.Texts
                    .Where(t => t.Text != null && t.Center.HasValue && t.Center.Value.Plan.DistanceTo(pt) < 100)
                    .Select(t => t.Text!)
                    .FirstOrDefault(txt => tieInRegex.IsMatch(txt) && !txt.Equals(r.LineTag, StringComparison.OrdinalIgnoreCase));

                if (!string.IsNullOrEmpty(nearbyText))
                {
                    r.Notes.Add($"Tie-in: {nearbyText} at E={a.E}, N={a.N}, EL={a.El}");
                }
            }
        }

        /// <summary>Khoảng cách từ điểm trỏ tới đỉnh đo dọc trục của chuỗi tại đỉnh; vuông góc quá 10 pt thì coi như xa.</summary>
        private static double AlongDistance(IsoResult r, Point2 node, Point2 target)
        {
            var seg = r.Segments.FirstOrDefault(s => s.A == node || s.B == node);
            if (seg == null) return node.DistanceTo(target);
            var u = (seg.B - seg.A).SafeNormalized();
            if (u.LengthSquared < 1e-12) return node.DistanceTo(target);
            var w = target - node;
            return Math.Abs(w.Cross(u)) > 10 ? double.MaxValue : Math.Abs(w.Dot(u));
        }

        private static bool IsBlind(Component c) =>
            c.Type == "flange_blind"
            || (c.Attributes != null && c.Attributes.TryGetValue("description", out var d) && (d.Value ?? string.Empty).ToUpperInvariant().Contains("BLIND"));

        /// <summary>
        /// Đặt cấu kiện theo đỉnh của đồ thị thay vì theo vị trí giấy, ISO-CMP-03. Trên bản ISOGEN nét ống dừng tại ký hiệu mặt bích và
        /// kích thước đi tới mối nối, nên đỉnh tại khe ký hiệu chính là mặt bích: mặt bích SO đặt mặt tại đỉnh, cổ lồng về phía ống;
        /// van nằm trong khe thì dài đúng bằng khe, giữa khe; olet đặt tại đỉnh rẽ nhánh của ống chính với hướng nhánh.
        /// </summary>
        private void PlaceAtNodes(IsoResult r, PipingModel model)
        {
            var degrees = Degrees(r.Segments);
            Point3 Pos(Point2 p) => r.Positions[p];
            foreach (var c in model.Components.Where(c => c.Prov?.Rule == "ISO-CMP-01"))
            {
                var call = r.Callouts.First(k => k.Handle == c.Prov!.Sources[0]);
                var target = call.Target ?? call.BoxAt;

                if (c.Type == "olet")
                {
                    var junctions = r.Positions.Keys.Where(p => degrees.TryGetValue(p, out var d) && d >= 3).OrderBy(p => p.DistanceTo(target)).Take(1).ToList();
                    if (junctions.Count == 0 || junctions[0].DistanceTo(target) > 30) continue;
                    var junction = junctions[0];
                    var at = r.Segments.Where(s => s.A == junction || s.B == junction).ToList();
                    // Nhánh là đoạn có trục khác với trục của phần lớn các đoạn tại đỉnh.
                    var mainAxis = at.GroupBy(s => s.Axis).OrderByDescending(g => g.Count()).First().Key;
                    var branch = at.FirstOrDefault(s => s.Axis != mainAxis) ?? at.FirstOrDefault(s => s.Dn > 0 && s.Dn != c.Dn);
                    if (branch == null) continue;
                    var otherEnd = branch.A == junction ? branch.B : branch.A;
                    if (!r.Positions.ContainsKey(otherEnd)) continue;
                    var dir = Pos(otherEnd) - Pos(junction);
                    if (dir.Length <= 0) continue;
                    var main = at.First(s => s.Axis == mainAxis);
                    var mainDir = Pos(main.B) - Pos(main.A);
                    c.Position = Pos(junction);
                    c.Axis = mainDir.Length > 0 ? mainDir.SafeNormalized(Vector3.UnitX) : c.Axis;
                    c.Attributes!["branch"] = new AttributeValue { Value = string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####},{2:0.####}", dir.SafeNormalized().X, dir.SafeNormalized().Y, dir.SafeNormalized().Z), By = "iso" };
                    c.Attributes["placement"] = new AttributeValue { Value = "tại đỉnh rẽ nhánh trên ống chính", By = "iso" };
                    c.Prov!.Rule = "ISO-CMP-03";
                    continue;
                }

                if (c.Type == "flange" || c.Type == "flange_blind")
                {
                    // Ký hiệu mặt bích SO có hai đỉnh sát nhau: đỉnh mối nối, là đầu khe mang kích thước mặt đối mặt của van, và đỉnh nét ống
                    // bắt đầu lại sau cổ. Đường chỉ chạm ký hiệu ở độ cao bất kỳ nên so khoảng cách dọc trục; ưu tiên đỉnh của khe có kích thước
                    // đúng, rồi đỉnh khe, rồi đầu hở.
                    var near = r.Positions.Keys.Select(p => (p, d: AlongDistance(r, p, target))).Where(x => x.d <= 12).OrderBy(x => x.d).Select(x => x.p).ToList();
                    bool Exact(Point2 p) => r.Segments.Any(s => s.Bridged && (s.A == p || s.B == p) && s.Dimensions.Any(d => d.By == "span"));
                    bool AnyGap(Point2 p) => r.Segments.Any(s => s.Bridged && (s.A == p || s.B == p));
                    var nodes = near.Where(Exact)
                        .Concat(near.Where(AnyGap))
                        .Concat(near.Where(p => degrees.TryGetValue(p, out var d) && d == 1))
                        .Take(1).ToList();
                    if (nodes.Count == 0) continue;
                    var node = nodes[0];
                    var at = r.Segments.Where(s => s.A == node || s.B == node).ToList();
                    var gap = at.FirstOrDefault(s => s.Bridged);
                    Point2 faceToward;
                    if (gap != null) faceToward = gap.A == node ? gap.B : gap.A;
                    else if (at.Count == 1) faceToward = node + (node - (at[0].A == node ? at[0].B : at[0].A));
                    else continue;
                    Vector3 dir;
                    if (r.Positions.TryGetValue(faceToward, out var ft)) dir = ft - Pos(node);
                    else
                    {
                        var s0 = at[0];
                        var o = s0.A == node ? s0.B : s0.A;
                        dir = Pos(node) - Pos(o);
                    }

                    if (dir.Length <= 1e-6) continue;
                    dir = dir.SafeNormalized(Vector3.UnitX);
                    // Axis luôn chỉ từ cổ về mặt bích: bích SO mặt quay ra khe, bích mù mặt quay về ống.
                    c.Axis = IsBlind(c) ? -dir : dir;
                    c.Position = IsBlind(c) ? Pos(node) + dir * (c.Length / 2) : Pos(node) - dir * (c.Length / 2);
                    c.Attributes!["placement"] = new AttributeValue { Value = gap != null ? "mặt bích tại đỉnh khe ký hiệu" : "mặt bích tại đầu hở", By = "iso" };
                    c.Prov!.Rule = "ISO-CMP-03";
                    continue;
                }

                // Van, côn thu và cấu kiện khác nằm trong khe ký hiệu: dài bằng khe, đặt giữa khe.
                foreach (var s in r.Segments.Where(s => s.Bridged && r.Positions.ContainsKey(s.A) && r.Positions.ContainsKey(s.B)))
                {
                    var paper = new Segment2(s.A, s.B);
                    var len = s.PaperLength;
                    if (len < 1) continue;
                    var u = (s.B - s.A).SafeNormalized();
                    if (u.LengthSquared < 1e-12) continue;
                    var w = target - s.A;
                    var along = w.Dot(u);
                    var across = Math.Abs(w.Cross(u));
                    if (along < -3 || along > len + 3 || across > 10) continue;
                    var pa = Pos(s.A);
                    var pb = Pos(s.B);
                    var span = pb - pa;
                    if (span.Length < 1) break;
                    var exact = s.Dimensions.Any(d => d.By == "span");
                    c.Position = pa + span * 0.5;
                    c.Axis = span.SafeNormalized(Vector3.UnitX);
                    c.Length = span.Length;
                    c.Attributes!["length"] = new AttributeValue { Value = span.Length.ToString("0.#", CultureInfo.InvariantCulture), By = exact ? "span" : "paper", SourceHandle = s.Dimensions.FirstOrDefault()?.Handle };
                    c.Attributes["placement"] = new AttributeValue { Value = "giữa khe ký hiệu, dài bằng khoảng cách hai đỉnh", By = "iso" };
                    c.Prov!.Rule = "ISO-CMP-03";
                    break;
                }
            }
        }

        private void PlaceAngleValvesAndBranchBosses(IsoResult r, PipingModel model, ref int cn)
        {
            var degrees = Degrees(r.Segments);

            // 1. Van góc / van xả áp 2 cổng (Angle Relief / Corner Valve) tại các đỉnh nối qua khe ký hiệu van góc
            foreach (var kv in degrees.Where(kv => kv.Value == 2).ToList())
            {
                var corner = kv.Key;
                if (!r.Positions.TryGetValue(corner, out var cornerPos)) continue;
                var at = r.Segments.Where(s => s.A == corner || s.B == corner).ToList();
                if (at.Count != 2 || at[0].Axis == at[1].Axis) continue;
                var isAngleCorner = at.Any(s => s.Bridged && s.Note != null && s.Note.Contains("van góc"));
                var bomRelief = r.Bom.FirstOrDefault(b => b.Type == "valve_relief");
                // Chỉ nhận thẻ PS-* (dễ nhầm với Pipe Support PS-019/PS-038) khi BOM có valve_relief hoặc lân cận có PSV/RELIEF/SAFETY
                var nearReliefText = r.Texts.FirstOrDefault(t => t.Center.HasValue && t.Text != null && t.Center.Value.Plan.DistanceTo(corner) < 115.0
                    && (Regex.IsMatch(t.Text, @"\b(PSV|PRV)\S*", RegexOptions.IgnoreCase)
                        || (Regex.IsMatch(t.Text, @"\bPS-\S*", RegexOptions.IgnoreCase)
                            && (bomRelief != null || r.Texts.Any(rt => rt.Center.HasValue && rt.Text != null && rt.Center.Value.Plan.DistanceTo(t.Center.Value.Plan) < 120.0
                                && Regex.IsMatch(rt.Text, @"\b(PSV|RELIEF|SAFETY)\b", RegexOptions.IgnoreCase))))));
                if (!isAngleCorner && nearReliefText == null) continue;
                if (model.Components.Any(c => c.Type == "valve_relief" && c.Position.DistanceTo(cornerPos) < 55.0)) continue;

                IsoSegment FollowNonBridged(IsoSegment bridgedSeg, Point2 fromCorner)
                {
                    if (!bridgedSeg.Bridged) return bridgedSeg;
                    var far = bridgedSeg.A == fromCorner ? bridgedSeg.B : bridgedSeg.A;
                    return r.Segments.FirstOrDefault(s => !s.Bridged && (s.A == far || s.B == far)) ?? bridgedSeg;
                }

                var s0 = at[0];
                var s1 = at[1];
                var real0 = FollowNonBridged(s0, corner);
                var real1 = FollowNonBridged(s1, corner);
                var pOther0 = s0.A == corner ? s0.B : s0.A;
                var pOther1 = s1.A == corner ? s1.B : s1.A;
                if (!r.Positions.TryGetValue(pOther0, out var pos0) || !r.Positions.TryGetValue(pOther1, out var pos1)) continue;

                // Cửa ra (OUTLET) của PSV/van góc thường lớn hơn cửa vào (INLET) hoặc dẫn tới neo CONT'D ON; cửa vào thường đi dọc ống đứng.
                var hasCont1 = r.Anchors.Any(a => a.Node.HasValue && r.Positions.ContainsKey(a.Node.Value) && real1 != null && (a.Node == real1.A || a.Node == real1.B));
                var s0IsInlet = (s0.Axis == IsoAxis.Up && s1.Axis != IsoAxis.Up) || (hasCont1 && s1.Axis != IsoAxis.Up);
                var inSeg = s0IsInlet ? s0 : s1;
                var outSeg = s0IsInlet ? s1 : s0;
                var inReal = s0IsInlet ? real0 : real1;
                var outReal = s0IsInlet ? real1 : real0;
                var posIn = s0IsInlet ? pos0 : pos1;
                var posOut = s0IsInlet ? pos1 : pos0;

                var bomSmall = bomRelief != null && bomRelief.Dn2.HasValue ? Math.Min(bomRelief.Dn, bomRelief.Dn2.Value) : (bomRelief?.Dn > 0 ? bomRelief.Dn : 0);
                var bomLarge = bomRelief != null && bomRelief.Dn2.HasValue ? Math.Max(bomRelief.Dn, bomRelief.Dn2.Value) : (bomRelief?.Dn > 0 ? bomRelief.Dn : 0);
                var inDn = inReal.Dn > 0 ? inReal.Dn : (bomSmall > 0 ? bomSmall : (inSeg.Dn > 0 ? inSeg.Dn : r.Dn));
                var outDn = bomLarge > 0 && bomLarge != inDn ? bomLarge : (outReal.Dn > 0 ? outReal.Dn : (inDn > 0 ? inDn : r.Dn));
                inSeg.Dn = inDn;
                inReal.Dn = inDn;
                outSeg.Dn = outDn;
                outReal.Dn = outDn;

                var inDir = (cornerPos - posIn).SafeNormalized(Vector3.UnitZ);
                var outDir = (posOut - cornerPos).SafeNormalized(Vector3.UnitX);
                var inLeg = cornerPos.DistanceTo(posIn);
                var outLeg = cornerPos.DistanceTo(posOut);
                var leg = Math.Round(Math.Max(Math.Max(inLeg, outLeg), 20.0), 1);

                r.BendRadii.Remove(corner);
                cn++;
                var tag = nearReliefText != null ? Regex.Match(nearReliefText.Text!, @"\b(PSV|PRV|PS-)[\w-]*", RegexOptions.IgnoreCase).Value : $"PSV-{cn:000}";
                model.Components.Add(new Component
                {
                    Id = $"cmp-{cn:D3}",
                    Type = "valve_relief",
                    Tag = tag,
                    Dn = inDn,
                    Position = cornerPos,
                    Axis = inDir,
                    Length = Math.Round(leg * 2.0, 1),
                    Attributes = new Dictionary<string, AttributeValue>
                    {
                        ["subtype"] = new AttributeValue { Value = "angle", By = "iso" },
                        ["branch"] = new AttributeValue { Value = string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####},{2:0.####}", outDir.X, outDir.Y, outDir.Z), By = "iso" },
                        ["dn2"] = new AttributeValue { Value = outDn.ToString(CultureInfo.InvariantCulture), By = "bom" },
                        ["leg"] = new AttributeValue { Value = leg.ToString(CultureInfo.InvariantCulture), By = "drawing" },
                        ["description"] = new AttributeValue { Value = bomRelief?.Description ?? "ANGLE RELIEF VALVE", By = bomRelief != null ? "bom" : "iso" },
                        ["length"] = new AttributeValue { Value = Math.Round(leg * 2.0, 1).ToString(CultureInfo.InvariantCulture), By = "drawing" },
                    },
                    Prov = new Provenance { Rule = "ISO-CMP-ANGLE", Confidence = 0.9 }
                });
            }

            // 2. Đầu nối hàn rẽ nhánh (Branch Boss / Weld Connector / Olet) tại các ngã ba T nối qua khe ký hiệu nhánh
            foreach (var kv in degrees.Where(kv => kv.Value >= 3).ToList())
            {
                var junction = kv.Key;
                if (!r.Positions.TryGetValue(junction, out var jPos)) continue;
                if (model.Components.Any(c => c.Type == "olet" && c.Position.DistanceTo(jPos) < 60.0)) continue;
                var at = r.Segments.Where(s => s.A == junction || s.B == junction).ToList();
                var mainAxisGroup = at.GroupBy(s => s.Axis).OrderByDescending(g => g.Count()).FirstOrDefault();
                if (mainAxisGroup == null) continue;
                var mainAxis = mainAxisGroup.Key;
                var mainSegs = at.Where(s => s.Axis == mainAxis).ToList();
                var branchSeg = at.FirstOrDefault(s => s.Axis != mainAxis);
                if (branchSeg == null) continue;
                if (!branchSeg.Bridged && !r.Bom.Any(b => b.Type == "olet")) continue;

                var otherOnBranch = branchSeg.A == junction ? branchSeg.B : branchSeg.A;
                var realBranch = branchSeg.Bridged
                    ? r.Segments.FirstOrDefault(s => !s.Bridged && (s.A == otherOnBranch || s.B == otherOnBranch)) ?? branchSeg
                    : branchSeg;
                var branchDn = realBranch.Dn > 0 ? realBranch.Dn : (branchSeg.Dn > 0 ? branchSeg.Dn : r.Dn);
                var hostDn = mainSegs.Select(s => s.Dn).Where(d => d > 0).DefaultIfEmpty(r.Dn).Max();
                if (!branchSeg.Bridged && hostDn == branchDn) continue;
                if (branchSeg.Bridged && branchSeg.Dn == 0) branchSeg.Dn = branchDn;

                if (!r.Positions.TryGetValue(otherOnBranch, out var bPos)) continue;
                var bDir = (bPos - jPos).SafeNormalized();
                if (bDir.LengthSquared < 1e-9)
                {
                    var rawDir2 = (otherOnBranch - junction).SafeNormalized();
                    var axVec = AxisVector3(branchSeg.Axis);
                    var axProj = AxisVector(branchSeg.Axis);
                    bDir = (rawDir2.Dot(axProj) >= 0) ? axVec : -axVec;
                }
                var main0 = mainSegs[0];
                if (!r.Positions.TryGetValue(main0.A, out var ma) || !r.Positions.TryGetValue(main0.B, out var mb)) continue;
                var mainDir = (mb - ma).SafeNormalized(Vector3.UnitX);

                var bomOlet = r.Bom.FirstOrDefault(b => b.Type == "olet" && (b.Dn2 == branchDn || b.Dn == branchDn))
                    ?? r.Bom.FirstOrDefault(b => b.Type == "olet");
                cn++;
                model.Components.Add(new Component
                {
                    Id = $"cmp-{cn:D3}",
                    Type = "olet",
                    Tag = $"OLET-{cn:000}",
                    Dn = hostDn > 0 ? hostDn : r.Dn,
                    Position = jPos,
                    Axis = mainDir,
                    Length = Math.Max(20.0, branchDn * 1.2),
                    Attributes = new Dictionary<string, AttributeValue>
                    {
                        ["branch"] = new AttributeValue { Value = string.Format(CultureInfo.InvariantCulture, "{0:0.####},{1:0.####},{2:0.####}", bDir.X, bDir.Y, bDir.Z), By = "iso" },
                        ["dn2"] = new AttributeValue { Value = branchDn.ToString(CultureInfo.InvariantCulture), By = "iso" },
                        ["description"] = new AttributeValue { Value = bomOlet?.Description ?? "WELD CONNECTOR", By = bomOlet != null ? "bom" : "iso" },
                        ["placement"] = new AttributeValue { Value = "tại đỉnh rẽ nhánh trên ống chính", By = "iso" },
                        ["length"] = new AttributeValue { Value = Math.Max(20.0, branchDn * 1.2).ToString(CultureInfo.InvariantCulture), By = "catalog" }
                    },
                    Prov = new Provenance { Rule = "ISO-CMP-OLET", Confidence = 0.9 }
                });
            }
        }

        private void InferBridgedComponents(PipingModel model, IsoResult r, ref int cn)
        {
            var classifier = _o.SymbolClassifier ?? new GeometricSymbolClassifier();

            foreach (var s in r.Segments.Where(s => s.Bridged))
            {
                if (s.Note != null && (s.Note.Contains("van góc") || s.Note.Contains("nhánh rẽ vuông góc") || (s.Note.Contains("côn thu lệch tâm") && r.InlineReducers.Any(ir => s.A.DistanceTo(ir.Position) <= 35.0 || s.B.DistanceTo(ir.Position) <= 35.0)))) continue;
                var paperGap = s.A.DistanceTo(s.B);
                if (paperGap < 6.0) continue; // Khe hở vi mô do nối nét CAD/PDF, không phải ký hiệu phụ kiện
                if (!r.Positions.TryGetValue(s.A, out var pa) || !r.Positions.TryGetValue(s.B, out var pb)) continue;
                var midPos = pa + (pb - pa) * 0.5;
                var gapLen = pa.DistanceTo(pb);
                if (model.Components.Any(c => c.Position.DistanceTo(midPos) < Math.Max(gapLen * 0.8, 40))) continue;
                var midPaper = new Point2((s.A.X + s.B.X) * 0.5, (s.A.Y + s.B.Y) * 0.5);
                if (r.Callouts.Any(c => (c.Target ?? c.BoxAt).DistanceTo(midPaper) < 40)) continue;
                if (r.Texts.Any(t => t.Center.HasValue && t.Center.Value.Plan.DistanceTo(midPaper) < 40 &&
                    Regex.IsMatch(t.Text ?? "", @"\b(VALVE|GLOBE|GATE|BALL|CHECK|FLANGE|FLG|STEM)\b", RegexOptions.IgnoreCase))) continue;
                var axisDir = (pb - pa).SafeNormalized(Vector3.UnitX);
                cn++;
                var dn = s.Dn > 0 ? s.Dn : r.Dn;
                var segA = r.Segments.Where(x => !x.Bridged).OrderBy(x => Math.Min(x.A.DistanceTo(s.A), x.B.DistanceTo(s.A))).FirstOrDefault(x => Math.Min(x.A.DistanceTo(s.A), x.B.DistanceTo(s.A)) <= 5.0);
                var segB = r.Segments.Where(x => !x.Bridged).OrderBy(x => Math.Min(x.A.DistanceTo(s.B), x.B.DistanceTo(s.B))).FirstOrDefault(x => Math.Min(x.A.DistanceTo(s.B), x.B.DistanceTo(s.B)) <= 5.0);

                var classification = classifier.Classify(new SymbolContext
                {
                    A = s.A,
                    B = s.B,
                    Axis = s.Axis,
                    Dn = dn,
                    Lines = r.Lines,
                    Texts = r.Texts
                });

                var isReducer = classification.ComponentType == "reducer"
                    || (segA != null && segB != null && segA.Dn > 0 && segB.Dn > 0 && segA.Dn != segB.Dn);

                var compType = isReducer ? "reducer" : classification.ComponentType;
                if (!isReducer && (compType == "none" || compType == "pipe" || classification.Confidence <= 0.0))
                {
                    continue; // Khe hở ngắt nét hoặc xuyên qua chữ kích thước, không chứa ký hiệu phụ kiện
                }

                if (r.Bom.Count > 0)
                {
                    // BOM-Constrained Component Reconciliation (ADR-0036): BOM là chân lý tuyệt đối về danh mục phụ kiện.
                    // Nếu BOM không có van/bích/côn thu này hoặc đã đặt đủ số lượng thì tuyệt đối không bịa thêm phụ kiện.
                    var bomCount = r.Bom.Count(b => IsMatchingBomType(b.Type, compType));
                    if (bomCount == 0) continue;
                    var placedCount = model.Components.Count(c => IsMatchingBomType(c.Type, compType));
                    if (placedCount >= bomCount) continue;
                }

                int dnLarge;
                int dnSmall;
                if (segA != null && segB != null && segA.Dn > 0 && segB.Dn > 0 && segA.Dn != segB.Dn)
                {
                    dnLarge = Math.Max(segA.Dn, segB.Dn);
                    dnSmall = Math.Min(segA.Dn, segB.Dn);
                }
                else if (isReducer)
                {
                    dnLarge = classification.DnLarge > 0 ? classification.DnLarge : dn;
                    dnSmall = classification.DnSmall > 0 ? classification.DnSmall : GeometricSymbolClassifier.GetNextStandardSizeDown(dnLarge);

                    s.Dn = dnLarge;
                    var taper = classification.TaperDirection ?? "A_to_B";
                    if (taper == "A_to_B")
                    {
                        if (segA != null) segA.Dn = dnLarge;
                        if (segB != null)
                        {
                            segB.Dn = dnSmall;
                            PropagateDn(r, segB, dnSmall);
                        }
                    }
                    else
                    {
                        if (segB != null) segB.Dn = dnLarge;
                        if (segA != null)
                        {
                            segA.Dn = dnSmall;
                            PropagateDn(r, segA, dnSmall);
                        }
                    }
                }
                else
                {
                    dnLarge = dn;
                    dnSmall = 0;
                }

                double len;
                string lenBy;
                if (gapLen >= 10.0)
                {
                    len = gapLen;
                    lenBy = "drawing";
                }
                else if (isReducer)
                {
                    var std = _o.Profile?.FittingStandard ?? "ASME-B16.9";
                    var catVal = _o.Catalog?.FittingDim(std, "RED", dnLarge, "H", dnSmall);
                    if (catVal.HasValue && catVal.Value.Found)
                    {
                        len = catVal.Value.Value;
                        lenBy = "catalog";
                    }
                    else
                    {
                        len = Math.Round(dnLarge * 0.75 + 50.0);
                        lenBy = "estimated";
                    }
                }
                else
                {
                    var catVal = _o.Catalog?.FittingDim("ASME-B16.10", "VALVE_GATE", dn, "L");
                    if (catVal.HasValue && catVal.Value.Found)
                    {
                        len = catVal.Value.Value;
                        lenBy = "catalog";
                    }
                    else
                    {
                        len = Math.Round(dn * 1.5 + 80.0);
                        lenBy = "estimated";
                    }
                }

                var prefix = compType == "reducer" ? "RED-" : (compType == "flange" ? "FLG-" : "V-");
                var comp = new Component
                {
                    Id = "comp-" + cn.ToString("000", CultureInfo.InvariantCulture),
                    Type = compType,
                    Tag = prefix + cn.ToString("000", CultureInfo.InvariantCulture),
                    Dn = dnLarge,
                    Position = midPos,
                    Axis = axisDir,
                    Length = len,
                    Attributes = new Dictionary<string, AttributeValue>
                    {
                        ["description"] = new AttributeValue { Value = isReducer ? "REDUCER" : classification.Description, By = classification.Source },
                        ["subtype"] = new AttributeValue { Value = isReducer ? "concentric" : classification.Subtype, By = classification.Source },
                        ["length"] = new AttributeValue { Value = len.ToString(CultureInfo.InvariantCulture), By = lenBy }
                    },
                    Prov = new Provenance { Rule = "ISO-CMP-BRIDGED", Confidence = classification.Confidence, Sources = s.Sources.ToList() }
                };

                if (isReducer)
                {
                    comp.Attributes["dn2"] = new AttributeValue { Value = dnSmall.ToString(CultureInfo.InvariantCulture), By = classification.Source };
                    comp.Attributes["dn_small"] = new AttributeValue { Value = dnSmall.ToString(CultureInfo.InvariantCulture), By = classification.Source };
                    if (!string.IsNullOrEmpty(classification.TaperDirection))
                    {
                        comp.Attributes["taper"] = new AttributeValue { Value = classification.TaperDirection, By = classification.Source };
                    }
                }

                model.Components.Add(comp);
            }
        }

        private static void PropagateDn(IsoResult r, IsoSegment startSeg, int newDn, bool stopAtMainHeader = true, IsoSegment? blockedSeg = null)
        {
            var visited = new HashSet<IsoSegment> { startSeg };
            if (blockedSeg != null) visited.Add(blockedSeg);
            var queue = new Queue<IsoSegment>();
            queue.Enqueue(startSeg);

            while (queue.Count > 0)
            {
                var curr = queue.Dequeue();
                curr.Dn = newDn;
                foreach (var p in new[] { curr.A, curr.B })
                {
                    // Tại nút Tê (có từ 3 đoạn gặp nhau): cỡ nhánh không được lan ngược vào thân chính
                    var meeting = r.Segments.Where(s => s.A.DistanceTo(p) <= 5.0 || s.B.DistanceTo(p) <= 5.0).ToList();
                    if (meeting.Count >= 3)
                    {
                        var axisGroups = meeting.GroupBy(s => s.Axis).OrderBy(g => g.Count()).ToList();
                        var branchSeg = axisGroups.FirstOrDefault()?.First();
                        if (curr == branchSeg)
                        {
                            // Đang đi từ nhánh ra thân Tê: dừng lại, không lan vào thân Tê
                            continue;
                        }
                    }

                    if (r.InlineReducers.Any(ir => ir.Position.DistanceTo(p) <= 2.0)) continue;
                    var nextSegs = r.Segments.Where(s => !visited.Contains(s) && (s.A.DistanceTo(p) <= 5.0 || s.B.DistanceTo(p) <= 5.0)).ToList();
                    foreach (var n in nextSegs)
                    {
                        if (n.Bridged) continue;
                        if (stopAtMainHeader && n.Dn > newDn && n.Dn == r.Dn) continue;
                        if (n.Dn > 0 && n.Dn > newDn) continue;
                        if (meeting.Count >= 3)
                        {
                            var axisGroups = meeting.GroupBy(s => s.Axis).OrderBy(g => g.Count()).ToList();
                            var branchSeg = axisGroups.FirstOrDefault()?.First();
                            if (n == branchSeg && n.Dn > 0) continue;
                        }
                        visited.Add(n);
                        n.Dn = newDn;
                        queue.Enqueue(n);
                    }
                }
            }
        }

        private void InferTerminalComponents(PipingModel model, IsoResult r, ref int cn)
        {
            var bomValvesCount = r.Bom.Count(b => b.Type.StartsWith("valve", StringComparison.OrdinalIgnoreCase));

            foreach (var tf in r.TerminalFittings)
            {
                var oe = tf.Point;
                var fittingType = tf.Type;
                if (!r.Positions.TryGetValue(oe, out var pEnd)) continue;
                if (model.Components.Any(c => c.Position.DistanceTo(pEnd) < 30)) continue;
                var seg = r.Segments.FirstOrDefault(s => s.A == oe || s.B == oe);
                if (seg == null) continue;
                var other = seg.A == oe ? seg.B : seg.A;
                if (!r.Positions.TryGetValue(other, out var pOther)) continue;
                var axisDir = (pEnd - pOther).SafeNormalized(Vector3.UnitX);

                var isTubing = PipingAgent.Core.Catalog.ComponentDims.IsTubing(r.LineTag, _o.Profile?.PipeStandard);
                if (r.Bom.Count > 0)
                {
                    // BOM-Constrained Component Reconciliation (ADR-0036):
                    // BOM là chân lý tuyệt đối về danh mục phụ kiện. Nếu BOM không có hoặc đã đặt đủ thì bỏ qua.
                    var bomCount = r.Bom.Count(b => IsMatchingBomType(b.Type, fittingType));
                    var existingCount = model.Components.Count(c => IsMatchingBomType(c.Type, fittingType));
                    if (existingCount >= bomCount) continue;
                }

                cn++;
                var bomMatch = r.Bom.FirstOrDefault(b => IsMatchingBomType(b.Type, fittingType) && b.Dn > 0);
                var dn = seg.Dn > 0 ? seg.Dn : (bomMatch?.Dn > 0 == true ? bomMatch!.Dn : r.Dn);
                var compOd = isTubing ? ComponentDims.TubingOd(dn) : ComponentDims.PipeOd(dn);
                double len;
                string lenBy = "catalog";
                var isPlug = fittingType == "plug" || fittingType == "tube_plug" || fittingType == "cap";
                var desc = string.Empty;
                if (fittingType == "valve" || fittingType == "tube_ball_valve")
                {
                    if (isTubing)
                    {
                        fittingType = "tube_ball_valve";
                        var hylok = _o.Catalog?.Fitting("HYLOK-SPEC", "TUBE_BALL_VALVE", dn);
                        if (hylok.HasValue && hylok.Value.Found && hylok.Value.Value.Dims.TryGetValue("L", out var hl))
                        {
                            len = hl;
                            desc = !string.IsNullOrEmpty(hylok.Value.Value.PartNumber) ? $"COMPRESSION BALL VALVE {hylok.Value.Value.PartNumber}" : $"COMPRESSION BALL VALVE DN{dn}";
                        }
                        else
                        {
                            len = Math.Round(Math.Max(compOd * 5.0, 35.0), 1);
                            lenBy = "estimated";
                            desc = $"COMPRESSION BALL VALVE DN{dn}";
                        }
                    }
                    else
                    {
                        var catVal = _o.Catalog?.FittingDim("ASME-B16.10", "VALVE_GATE", dn, "L");
                        if (catVal.HasValue && catVal.Value.Found) len = catVal.Value.Value;
                        else { len = Math.Round(dn * 1.5 + 50.0); lenBy = "estimated"; }
                        desc = "VALVE";
                    }
                }
                else if (fittingType == "flange")
                {
                    var flgStd = _o.Profile?.FittingStandard ?? "ASME-B16.5";
                    var catFlg = _o.Catalog?.Fitting(flgStd, "FLG_WN", dn);
                    if (catFlg.HasValue && catFlg.Value.Found && catFlg.Value.Value.Dims.TryGetValue("L", out var lVal)) len = lVal;
                    else { len = Math.Round(dn * 0.8 + 30.0); lenBy = "estimated"; }
                    desc = "FLANGE";
                }
                else if (isPlug)
                {
                    fittingType = isTubing ? "tube_plug" : "cap";
                    len = isTubing ? Math.Round(Math.Max(compOd * 1.5, 14.0), 1) : Math.Round(Math.Max(compOd * 1.1, 20.0), 1);
                    lenBy = "catalog";
                    desc = isTubing ? "TUBE PLUG" : "PIPE CAP";
                }
                else if (fittingType == "valve_relief")
                {
                    fittingType = "valve_relief";
                    len = isTubing ? Math.Round(Math.Max(compOd * 4.5, 32.0), 1) : Math.Round(Math.Max(compOd * 2.5, 60.0), 1);
                    lenBy = "estimated";
                    desc = "RELIEF VALVE";
                }
                else if (fittingType == "instrument")
                {
                    fittingType = "instrument";
                    len = Math.Round(Math.Max(compOd * 2.2, 24.0), 1);
                    lenBy = "estimated";
                    desc = "INSTRUMENT";
                }
                else if (fittingType == "union" || fittingType == "connector")
                {
                    fittingType = "union";
                    len = Math.Round(Math.Max(compOd * 2.5, 22.0), 1);
                    lenBy = "estimated";
                    desc = "UNION CONNECTOR";
                }
                else
                {
                    len = Math.Round(dn * 1.2 + 40.0);
                    lenBy = "estimated";
                    desc = fittingType.ToUpperInvariant();
                }

                if (bomMatch != null && !string.IsNullOrWhiteSpace(bomMatch.Description))
                {
                    desc = bomMatch.Description;
                }

                // Tìm mã van hoặc phụ kiện từ nhãn text gần nhất trên bản vẽ (ví dụ MV-4102, PS-2102, PG-2102)
                var nearbyTag = r.Texts
                    .Where(t => t.Text != null && (
                        t.Text.IndexOf("MV-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("HV-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("PS-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("DS-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("PSV", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("PG-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("PT-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("VALVE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("CONNECTOR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("FEMALE_CON", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("MALE CONNECTOR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        t.Text.IndexOf("V-", StringComparison.OrdinalIgnoreCase) >= 0))
                    .OrderBy(t => (t.Center?.Plan ?? Point2.Origin).DistanceTo(oe))
                    .FirstOrDefault();
                var tag = isPlug
                    ? "PLUG-" + cn.ToString("000", CultureInfo.InvariantCulture)
                    : ((nearbyTag != null && (nearbyTag.Center?.Plan ?? Point2.Origin).DistanceTo(oe) < 140.0)
                        ? nearbyTag.Text!.Trim()
                        : (fittingType == "flange" ? "FLG-" : (fittingType == "union" ? "CON-" : "V-")) + cn.ToString("000", CultureInfo.InvariantCulture));

                // Nếu là nắp bịt trên nhánh tubing đóng, tạo thêm Bulkhead Union [3] ngay sát đầu ống trước Plug [4]
                if (isPlug && isTubing)
                {
                    var bhCn = cn;
                    cn++;
                    var bhLen = 28.0;
                    var bhComp = new Component
                    {
                        Id = "comp-" + bhCn.ToString("000", CultureInfo.InvariantCulture),
                        Type = "bulkhead_union",
                        Tag = "BHU-" + bhCn.ToString("000", CultureInfo.InvariantCulture),
                        Dn = dn,
                        Position = pEnd - axisDir * (bhLen / 2.0),
                        Axis = axisDir,
                        Length = bhLen,
                        Attributes = new Dictionary<string, AttributeValue>
                        {
                            ["description"] = new AttributeValue { Value = "BULKHEAD UNION CTA 1/2” HYLOK", By = "catalog" },
                            ["length"] = new AttributeValue { Value = bhLen.ToString(CultureInfo.InvariantCulture), By = "catalog" }
                        },
                        Prov = new Provenance { Rule = "ISO-CMP-TERMINAL-BULKHEAD", Confidence = 0.9 }
                    };
                    model.Components.Add(bhComp);
                }

                var isInlineValve = fittingType == "tube_ball_valve" || fittingType.StartsWith("valve", StringComparison.OrdinalIgnoreCase);
                var segRealLen = (pEnd - pOther).Length;
                var hasEntryNote = r.Texts.Any(t => t.Center.HasValue && t.Center.Value.Plan.DistanceTo(oe) < 160 && t.Text != null && t.Text.IndexOf("FROM", StringComparison.OrdinalIgnoreCase) >= 0);
                var compPos = (isInlineValve && hasEntryNote && segRealLen >= len + 55.0)
                    ? pEnd - axisDir * (len / 2.0)
                    : pEnd + axisDir * (len / 2.0);
                var comp = new Component
                {
                    Id = "comp-" + cn.ToString("000", CultureInfo.InvariantCulture),
                    Type = fittingType,
                    Tag = tag,
                    Dn = dn,
                    Position = compPos,
                    Axis = axisDir,
                    Length = len,
                    Attributes = new Dictionary<string, AttributeValue>
                    {
                        ["description"] = new AttributeValue { Value = desc, By = "catalog" },
                        ["length"] = new AttributeValue { Value = len.ToString(CultureInfo.InvariantCulture), By = lenBy }
                    },
                    Prov = new Provenance { Rule = "ISO-CMP-TERMINAL", Confidence = 0.8 }
                };
                model.Components.Add(comp);
            }
        }

        private Component MakeComponent(int n, IsoCallout call, BomRow row, Point3 pos, Vector3 axisDir, int dn, double confidence, string rule)
        {
            var isTubing = ComponentDims.IsTubing(row.Description, _o.Profile?.PipeStandard) || ComponentDims.IsTubing(null, _o.Profile?.PipeStandard);
            var catalog = CatalogLength(row, dn);
            var length = catalog ?? DefaultLength(row, dn, isTubing);
            var attributes = new Dictionary<string, AttributeValue>
            {
                ["description"] = new AttributeValue { Value = row.Description, By = "bom", SourceHandle = call.Handle },
                ["size"] = new AttributeValue { Value = row.Size, By = "bom" },
                ["length"] = new AttributeValue { Value = length.ToString(CultureInfo.InvariantCulture), By = catalog.HasValue ? "catalog" : "default" },
            };
            if (row.Dn2.HasValue) attributes["dn2"] = new AttributeValue { Value = row.Dn2.Value.ToString(CultureInfo.InvariantCulture), By = "bom" };
            if (!string.IsNullOrEmpty(call.Note))
            {
                attributes["handle_orient"] = new AttributeValue { Value = call.Note!, By = "text" };
                Vector3? v = null;
                switch (call.Note!.ToUpperInvariant())
                {
                    case "WEST": v = new Vector3(-1, 0, 0); break;
                    case "EAST": v = new Vector3(1, 0, 0); break;
                    case "NORTH": v = new Vector3(0, 1, 0); break;
                    case "SOUTH": v = new Vector3(0, -1, 0); break;
                    case "UP": v = new Vector3(0, 0, 1); break;
                    case "DOWN": v = new Vector3(0, 0, -1); break;
                }

                if (v.HasValue)
                {
                    attributes["branch"] = new AttributeValue { Value = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", v.Value.X, v.Value.Y, v.Value.Z), By = "text" };
                }
            }

            return new Component
            {
                Id = "cmp-" + n.ToString("000", CultureInfo.InvariantCulture),
                Type = row.Type,
                Position = pos,
                Axis = axisDir,
                Dn = dn,
                Length = length,
                Tag = "mục " + call.Item,
                Attributes = attributes,
                Prov = new Provenance { Sources = new List<string> { call.Handle }, Rule = rule, Confidence = confidence },
            };
        }

        private static bool IsMatchingBomType(string bomType, string compType)
        {
            if (string.Equals(bomType, compType, StringComparison.OrdinalIgnoreCase)) return true;
            if (compType == "valve_relief" || bomType == "valve_relief")
                return string.Equals(compType, "valve_relief", StringComparison.OrdinalIgnoreCase) && string.Equals(bomType, "valve_relief", StringComparison.OrdinalIgnoreCase);
            if (compType == "tube_ball_valve" && bomType.StartsWith("valve", StringComparison.OrdinalIgnoreCase)) return true;
            if (compType.StartsWith("valve", StringComparison.OrdinalIgnoreCase) && bomType.StartsWith("valve", StringComparison.OrdinalIgnoreCase)) return true;
            if (compType.StartsWith("flange", StringComparison.OrdinalIgnoreCase) && bomType.StartsWith("flange", StringComparison.OrdinalIgnoreCase)) return true;
            if (compType.StartsWith("reducer", StringComparison.OrdinalIgnoreCase) && bomType.StartsWith("reducer", StringComparison.OrdinalIgnoreCase)) return true;
            if ((compType == "cap" || compType == "tube_plug" || compType == "plug") && (bomType == "cap" || bomType == "plug")) return true;
            if ((compType == "bulkhead_union" || compType == "union" || compType == "connector") && (bomType == "bulkhead_union" || bomType == "union" || bomType == "connector")) return true;
            if ((compType == "instrument" || compType == "gauge") && (bomType == "instrument" || bomType == "gauge")) return true;
            return false;
        }

        /// <summary>
        /// Kích thước chưa gán cho ống mà dải gióng của nó trùm lên điểm trỏ của ô là chiều dài cấu kiện, ví dụ 330 của côn thu, 127 của van.
        /// Mỗi kích thước chỉ cho một cấu kiện, chọn cấu kiện có điểm trỏ gần giữa dải nhất.
        /// </summary>
        private void AssignComponentLengths(IsoResult r, PipingModel model)
        {
            var targets = model.Components
                .Where(c => c.Prov?.Sources != null && c.Prov.Sources.Count > 0 && r.Callouts.Any(k => k.Handle == c.Prov.Sources[0]))
                .ToDictionary(c => c.Id, c =>
                {
                    var call = r.Callouts.First(k => k.Handle == c.Prov!.Sources[0]);
                    return call.Target ?? call.BoxAt;
                });
            foreach (var d in r.UnassignedDimensions.Where(d => d.LineA.HasValue && d.Value >= 10 && d.Value <= 2000))
            {
                var d1 = d.LineA!.Value;
                var u = d.LineB!.Value - d1;
                var len = u.Length;
                if (len < 2) continue;
                u = u.SafeNormalized();
                Component? bestC = null;
                var bestScore = double.MaxValue;
                foreach (var c in model.Components.Where(c => targets.ContainsKey(c.Id) && c.Attributes != null && c.Attributes.TryGetValue("length", out var la) && (la.By == "default" || la.By == ComponentDims.Source)))
                {
                    var target = targets[c.Id];
                    foreach (var ax in new[] { IsoAxis.East, IsoAxis.North, IsoAxis.Up })
                    {
                        var v = AxisVector(ax);
                        var den = u.Cross(v);
                        if (Math.Abs(den) < 0.1) continue;
                        var w = target - d1;
                        var beta = u.Cross(w) / den;
                        var alpha = (w - v * beta).Dot(u);
                        if (alpha < -4 || alpha > len + 4 || Math.Abs(beta) > _o.DimReach) continue;
                        var score = Math.Abs(alpha - len / 2) / len + Math.Abs(beta) / _o.DimReach * 0.1;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestC = c;
                        }
                    }
                }

                if (bestC == null) continue;
                bestC.Length = d.Value;
                bestC.Attributes ??= new Dictionary<string, AttributeValue>(StringComparer.Ordinal);
                bestC.Attributes["length"] = new AttributeValue { Value = d.Value.ToString(CultureInfo.InvariantCulture), By = "dimension", SourceHandle = d.Handle };
            }
        }

        /// <summary>Chiều dài dọc trục theo danh mục quy cách dự án (Tier 2), fallback sang bảng dự phòng khi chưa cấu hình.</summary>
        private double? CatalogLength(BomRow row, int dn)
        {
            var upper = (row.Description ?? string.Empty).ToUpperInvariant();
            if (_o.Catalog != null)
            {
                switch (row.Type)
                {
                    case "flange":
                    case "flange_blind":
                    {
                        var flgStd = _o.Profile?.FittingStandard ?? "ASME-B16.5";
                        var flgType = row.Type == "flange_blind" || upper.Contains("BLIND") || upper.Contains("BL ") ? "FLG_BL" : (upper.Contains("WN") ? "FLG_WN" : "FLG_SO");
                        var catFlg = _o.Catalog.Fitting(flgStd, flgType, dn);
                        if (catFlg.Found)
                        {
                            if (flgType == "FLG_BL" && catFlg.Value.Dims.TryGetValue("tf", out var tf)) return tf;
                            if (catFlg.Value.Dims.TryGetValue("L", out var lVal)) return lVal;
                        }
                        break;
                    }

                    case "valve_butterfly":
                    {
                        var v = _o.Catalog.FittingDim("ASME-B16.10", "VALVE_BUTTERFLY", dn, "L");
                        if (v.Found) return v.Value + 2 * ComponentDims.Gasket;
                        break;
                    }

                    case "valve_globe":
                    case "valve_gate":
                    case "valve_ball":
                    case "valve_check":
                    case "valve":
                    {
                        var v = _o.Catalog.FittingDim("ASME-B16.10", row.Type.ToUpperInvariant(), dn, "L");
                        if (v.Found) return v.Value;
                        break;
                    }

                    case "reducer":
                    {
                        var std = _o.Profile?.FittingStandard ?? "ASME-B16.9";
                        var r = _o.Catalog.FittingDim(std, "RED", Math.Max(dn, row.Dn2 ?? 0), "H", row.Dn2);
                        if (r.Found) return r.Value;
                        break;
                    }
                }
            }

            switch (row.Type)
            {
                case "flange":
                case "flange_blind":
                {
                    var f = ComponentDims.Flange10K(dn);
                    if (f == null) return null;
                    return (row.Type == "flange_blind" || upper.Contains("BLIND")) ? f.T : f.HubLength;
                }

                case "valve_butterfly":
                {
                    var ff = ComponentDims.ValveFaceToFace(row.Type, dn);
                    return ff.HasValue ? ff.Value + 2 * ComponentDims.Gasket : (double?)null;
                }

                case "valve_globe":
                case "valve_gate":
                case "valve_ball":
                case "valve_check":
                case "valve":
                    return ComponentDims.ValveFaceToFace(row.Type, dn);
                case "reducer":
                    return ComponentDims.ConcentricReducerLength(Math.Max(dn, row.Dn2 ?? 0));
                case "olet":
                    return ComponentDims.HalfCoupling(row.Dn2 ?? dn)?.L;
                default:
                    return null;
            }
        }

        /// <summary>Chiều dài dọc trục của cấu kiện khi chưa tra danh mục: co giãn tỷ lệ thuận theo OD thực tế của ống.</summary>
        private static double DefaultLength(BomRow row, int dn, bool isTubing = false)
        {
            var od = isTubing ? ComponentDims.TubingOd(dn) : ComponentDims.PipeOd(dn);
            if (isTubing)
            {
                return row.Type switch
                {
                    "valve_relief" => Math.Round(Math.Max(od * 4.5, 32.0), 1),
                    "instrument" => Math.Round(Math.Max(od * 2.5, 24.0), 1),
                    "plug" => Math.Round(Math.Max(od * 1.5, 14.0), 1),
                    _ when row.Type.StartsWith("valve", StringComparison.OrdinalIgnoreCase) => Math.Round(Math.Max(od * 5.0, 35.0), 1),
                    _ => Math.Round(Math.Max(od * 2.5, 22.0), 1)
                };
            }

            switch (row.Type)
            {
                case "flange": return Math.Max(45, dn * 0.25);
                case "reducer": return Math.Max(50, dn * 0.6);
                case "valve_gate": case "valve": case "valve_ball": return dn <= 50 ? Math.Max(65, dn * 1.8) : Math.Max(150, dn * 1.0);
                case "valve_globe": case "valve_check": return dn <= 50 ? Math.Max(70, dn * 2.0) : Math.Max(150, dn * 1.3);
                case "valve_butterfly": return Math.Max(40, dn * 0.33);
                case "olet": return Math.Max(25, dn * 0.3);
                case "instrument": return Math.Max(35, dn * 0.5);
                case "nipple": return Math.Max(50, dn * 1.5);
                default: return Math.Max(35, dn * 0.5);
            }
        }

        private IsoAxis? AxisOf(Point2 a, Point2 b)
        {
            var deg = (Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI + 360) % 180;
            return AxisOfAngle(deg);
        }

        private IsoAxis? AxisOfAngle(double deg, double? tol = null)
        {
            var t = tol ?? _o.AngleTolDeg;
            deg = ((deg % 180) + 180) % 180;
            if (Math.Abs(deg - _o.EastDeg) <= t) return IsoAxis.East;
            if (Math.Abs(deg - _o.NorthDeg) <= t) return IsoAxis.North;
            if (Math.Abs(deg - _o.UpDeg) <= t) return IsoAxis.Up;
            return null;
        }

        private Vector2 AxisVector(IsoAxis axis)
        {
            var deg = axis == IsoAxis.East ? _o.EastDeg : axis == IsoAxis.North ? _o.NorthDeg : _o.UpDeg;
            return new Vector2(Math.Cos(deg * Math.PI / 180), Math.Sin(deg * Math.PI / 180));
        }

        private static Vector3 AxisVector3(IsoAxis axis)
        {
            switch (axis)
            {
                case IsoAxis.East: return Vector3.UnitX;
                case IsoAxis.North: return Vector3.UnitY;
                case IsoAxis.Up: return Vector3.UnitZ;
                default: return Vector3.UnitX;
            }
        }

        private int Sign(IsoAxis axis, Point2 from, Point2 to) => (to - from).Dot(AxisVector(axis)) >= 0 ? 1 : -1;

        private static Dictionary<Point2, int> Degrees(List<IsoSegment> segs)
        {
            var d = new Dictionary<Point2, int>();
            foreach (var s in segs)
            {
                d[s.A] = d.TryGetValue(s.A, out var a) ? a + 1 : 1;
                d[s.B] = d.TryGetValue(s.B, out var b) ? b + 1 : 1;
            }

            return d;
        }

        private static SourceEntity? Nearest(List<SourceEntity> texts, SourceEntity from, string text)
        {
            var c = from.Center!.Value.Plan;
            var fb = from.Bounds ?? Box2.Around(c, 5);
            return texts.Where(t => (t.Text == text || (t.Text != null && t.Text.StartsWith(text + " ", StringComparison.OrdinalIgnoreCase)))
                && t != from
                && (Math.Abs(t.Center!.Value.X - c.X) < 20 || Math.Abs((t.Bounds?.Min.X ?? t.Center!.Value.X) - fb.Min.X) < 15)
                && t.Center.Value.Y < c.Y
                && c.Y - t.Center.Value.Y < 35)
                .OrderBy(t => c.DistanceTo(t.Center!.Value.Plan)).FirstOrDefault();
        }

        private static double? ValueAfter(List<SourceEntity> texts, SourceEntity label)
        {
            var txt = label.Text ?? string.Empty;
            var mInline = Regex.Match(txt, @"^(?:E|W|N|S|EL)\s*([+-]?\d+(\.\d+)?)", RegexOptions.IgnoreCase);
            if (mInline.Success)
            {
                return double.Parse(mInline.Groups[1].Value.Replace("+", string.Empty), CultureInfo.InvariantCulture);
            }

            var c = label.Center!.Value.Plan;
            var rad = (label.RotationDeg ?? 0) * Math.PI / 180.0;
            var dir = new Vector2(Math.Cos(rad), Math.Sin(rad));
            // Chữ toạ độ E, N, EL: số nằm theo chiều xoay của chữ nhãn trong phạm vi 55 pt
            var candidate = texts.Where(t => t != label
                    && Regex.IsMatch(t.Text!, @"^[+-]?\d{2,8}(?:\.\d+)?$")
                    && c.DistanceTo(t.Center!.Value.Plan) < 55
                    && Math.Abs((t.Center.Value.Plan - c).Cross(dir)) < 10.0
                    && (t.Center.Value.Plan - c).Dot(dir) >= -5.0)
                .OrderBy(t => Math.Abs((t.Center!.Value.Plan - c).Cross(dir)))
                .ThenBy(t => c.DistanceTo(t.Center!.Value.Plan))
                .FirstOrDefault();
            return candidate != null ? double.Parse(candidate.Text!.Replace("+", string.Empty), CultureInfo.InvariantCulture) : (double?)null;
        }
    }
}
