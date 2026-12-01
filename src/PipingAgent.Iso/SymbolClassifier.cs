using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;

namespace PipingAgent.Iso;

/// <summary>Ngữ cảnh hình học và văn bản quanh một ký hiệu trên bản vẽ isometric.</summary>
public sealed class SymbolContext
{
    public Point2 A { get; set; }

    public Point2 B { get; set; }

    public IsoAxis Axis { get; set; }

    public int Dn { get; set; }

    public IReadOnlyList<SourceEntity> Lines { get; set; } = Array.Empty<SourceEntity>();

    public IReadOnlyList<SourceEntity> Texts { get; set; } = Array.Empty<SourceEntity>();

    public bool IsTerminal { get; set; }

    public Point2? TerminalEnd { get; set; }

    public Vector2? TerminalDir { get; set; }

    /// <summary>Ảnh cắt nhỏ dạng Base64 quanh ký hiệu nếu đã render.</summary>
    public string? ImageBase64 { get; set; }
}

/// <summary>Kết quả phân loại ký hiệu (loại cấu kiện, kiểu phụ, hướng thu phóng, kích thước).</summary>
public sealed class SymbolClassificationResult
{
    public string ComponentType { get; set; } = "valve";

    public string Subtype { get; set; } = "flanged";

    public string Description { get; set; } = "VALVE";

    /// <summary>Hướng thu phóng nếu là côn thu: A_to_B (đầu A lớn, đầu B nhỏ) hoặc B_to_A.</summary>
    public string? TaperDirection { get; set; }

    public int DnLarge { get; set; }

    public int DnSmall { get; set; }

    public double Confidence { get; set; } = 1.0;

    /// <summary>Nguồn gốc phân loại: geometric (hình học), agent (AI thị giác), rule (luật).</summary>
    public string Source { get; set; } = "geometric";
}

/// <summary>Giao diện phân loại ký hiệu theo kiến trúc Neuro-Symbolic (ADR-0032).</summary>
public interface ISymbolClassifier
{
    SymbolClassificationResult Classify(SymbolContext context);

    Task<SymbolClassificationResult> ClassifyAsync(SymbolContext context, CancellationToken cancellation = default);
}

/// <summary>
/// Bộ phân loại hình học đa giác (Deterministic Geometric Classifier):
/// Nhận diện hình thang (Trapezoid) -> Reducer, hai tam giác đối đỉnh (Bowtie) -> Valve, nét song song -> Flange.
/// </summary>
public class GeometricSymbolClassifier : ISymbolClassifier
{
    public virtual SymbolClassificationResult Classify(SymbolContext context)
    {
        if (context.IsTerminal)
        {
            return ClassifyTerminal(context);
        }

        return ClassifyBridged(context);
    }

    public virtual Task<SymbolClassificationResult> ClassifyAsync(SymbolContext context, CancellationToken cancellation = default)
    {
        return Task.FromResult(Classify(context));
    }

    private static SymbolClassificationResult ClassifyBridged(SymbolContext ctx)
    {
        var pa = ctx.A;
        var pb = ctx.B;
        var vPipe = pb - pa;
        var gap = pa.DistanceTo(pb);
        var mid = new Point2((pa.X + pb.X) * 0.5, (pa.Y + pb.Y) * 0.5);

        if (gap < 1e-4)
        {
            return DefaultValve(ctx.Dn);
        }

        var uPipe = new Vector2(vPipe.X / gap, vPipe.Y / gap);
        var searchRadius = Math.Max(gap * 0.85 + 10.0, 25.0);

        // 1. Thu thập các nét vẽ trong vùng lân cận
        var nearby = ctx.Lines.Where(l =>
        {
            if (l.Points == null || l.Points.Count != 2) return false;
            var p0 = l.Points[0].Plan;
            var p1 = l.Points[1].Plan;
            var m = new Point2((p0.X + p1.X) * 0.5, (p0.Y + p1.Y) * 0.5);
            return m.DistanceTo(mid) <= searchRadius || p0.DistanceTo(mid) <= searchRadius || p1.DistanceTo(mid) <= searchRadius;
        }).ToList();

        // 2. Tìm các nét vẽ ngang (transverse) - gần vuông góc với trục ống trong 2D isometric
        var transverseLines = new List<(SourceEntity Entity, Point2 P0, Point2 P1, Point2 Mid, Vector2 Dir, double Length)>();
        foreach (var l in nearby)
        {
            var p0 = l.Points![0].Plan;
            var p1 = l.Points[1].Plan;
            var len = p0.DistanceTo(p1);
            if (len < 1.0) continue;
            var dir = new Vector2((p1.X - p0.X) / len, (p1.Y - p0.Y) / len);
            var dot = Math.Abs(dir.Dot(uPipe));
            // Trong isometric, góc giữa 2 trục là 60° hoặc 120° (dot ≈ 0.5) hoặc 90° (dot ≈ 0)
            if (dot <= 0.65)
            {
                var m = new Point2((p0.X + p1.X) * 0.5, (p0.Y + p1.Y) * 0.5);
                transverseLines.Add((l, p0, p1, m, dir, len));
            }
        }

        // 3. Kiểm tra HÌNH THANG (Trapezoid -> Reducer):
        // Tìm 2 nét ngang song song có chiều dài chênh lệch rõ rệt (tỷ lệ >= 1.35)
        for (var i = 0; i < transverseLines.Count; i++)
        {
            var t1 = transverseLines[i];
            for (var j = i + 1; j < transverseLines.Count; j++)
            {
                var t2 = transverseLines[j];
                var parallelDot = Math.Abs(t1.Dir.Dot(t2.Dir));
                if (parallelDot < 0.82) continue; // Không song song

                var vBetween = t2.Mid - t1.Mid;
                var sepAlongPipe = Math.Abs(vBetween.Dot(uPipe));
                if (sepAlongPipe < 1.5) continue; // Trùng vị trí dọc trục

                var lenMax = Math.Max(t1.Length, t2.Length);
                var lenMin = Math.Min(t1.Length, t2.Length);
                var ratio = lenMax / lenMin;

                if (ratio >= 1.35)
                {
                    // Kiểm tra nếu nhãn xung quanh có từ khóa van (STEM, VALVE, GLOBE, GATE, BALL, CHECK) thì không phải côn thu
                    if (ctx.Texts != null && ctx.Texts.Any(t =>
                    {
                        var txt = (t.Text ?? "").ToUpperInvariant();
                        return (txt.Contains("STEM") || txt.Contains("VALVE") || txt.Contains("GLOBE") || txt.Contains("GATE") || txt.Contains("BALL") || txt.Contains("CHECK"))
                            && TextPos(t).DistanceTo(mid) < 80.0;
                    }))
                    {
                        continue;
                    }

                    // Phát hiện cặp đáy hình thang!
                    var largeT = t1.Length >= t2.Length ? t1 : t2;
                    var smallT = t1.Length >= t2.Length ? t2 : t1;

                    // Xác định chiều thu phóng: đáy to nằm gần đầu A hay đầu B hơn?
                    var distLargeA = largeT.Mid.DistanceTo(pa);
                    var distLargeB = largeT.Mid.DistanceTo(pb);
                    var nearIsLarge = distLargeA <= distLargeB;

                    var dnLarge = ctx.Dn > 0 ? ctx.Dn : 15;
                    var dnSmall = GetNextStandardSizeDown(dnLarge);

                    // Tier 1: Quét các nhãn text kề bên hình thang (ví dụ: 1/2"x1/4", 1/2"×1/4"NS, RED 1/2x1/4)
                    if (ctx.Texts != null && ctx.Texts.Count > 0)
                    {
                        var midTrap = new Point2((largeT.Mid.X + smallT.Mid.X) * 0.5, (largeT.Mid.Y + smallT.Mid.Y) * 0.5);
                        var nearbyTxts = ctx.Texts.Where(t => TextPos(t).DistanceTo(midTrap) < 100.0).ToList();
                        foreach (var t in nearbyTxts)
                        {
                            var m = System.Text.RegularExpressions.Regex.Match(t.Text ?? "", @"(1/2|1/4|3/8|3/4|1/8|1|\d+)[""']?\s*(?:x|×|X)\s*(1/2|1/4|3/8|3/4|1/8|1|\d+)[""']?");
                            if (m.Success)
                            {
                                var dL = ParseFractionToDn(m.Groups[1].Value);
                                var dS = ParseFractionToDn(m.Groups[2].Value);
                                if (dL > 0 && dS > 0)
                                {
                                    dnLarge = Math.Max(dL, dS);
                                    dnSmall = Math.Min(dL, dS);
                                    break;
                                }
                            }
                        }
                    }

                    return new SymbolClassificationResult
                    {
                        ComponentType = "reducer",
                        Subtype = "concentric",
                        Description = "REDUCER",
                        TaperDirection = nearIsLarge ? "A_to_B" : "B_to_A",
                        DnLarge = dnLarge,
                        DnSmall = dnSmall,
                        Confidence = 0.95,
                        Source = "geometric"
                    };
                }
            }
        }

        // 4. Kiểm tra MẶT BÍCH (Flange): hai nét song song bằng nhau và rất sát nhau
        for (var i = 0; i < transverseLines.Count; i++)
        {
            var t1 = transverseLines[i];
            for (var j = i + 1; j < transverseLines.Count; j++)
            {
                var t2 = transverseLines[j];
                var parallelDot = Math.Abs(t1.Dir.Dot(t2.Dir));
                if (parallelDot < 0.85) continue;
                var vBetween = t2.Mid - t1.Mid;
                var sep = Math.Abs(vBetween.Dot(uPipe));
                var ratio = Math.Max(t1.Length, t2.Length) / Math.Min(t1.Length, t2.Length);
                if (ratio < 1.25 && sep < 4.0 && sep >= 0.5)
                {
                    return new SymbolClassificationResult
                    {
                        ComponentType = "flange",
                        Subtype = "so",
                        Description = "FLANGE",
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
                        Confidence = 0.90,
                        Source = "geometric"
                    };
                }
            }
        }

        // 4b. Kiểm tra 2 nét ngang cách nhau (end lines của van ký hiệu schematic):
        for (var i = 0; i < transverseLines.Count; i++)
        {
            var t1 = transverseLines[i];
            for (var j = i + 1; j < transverseLines.Count; j++)
            {
                var t2 = transverseLines[j];
                var parallelDot = Math.Abs(t1.Dir.Dot(t2.Dir));
                if (parallelDot < 0.85) continue;
                var vBetween = t2.Mid - t1.Mid;
                var sep = Math.Abs(vBetween.Dot(uPipe));
                var ratio = Math.Max(t1.Length, t2.Length) / Math.Min(t1.Length, t2.Length);
                if (ratio < 1.3 && sep >= 4.0)
                {
                    return new SymbolClassificationResult
                    {
                        ComponentType = "valve",
                        Subtype = "flanged",
                        Description = "VALVE",
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
                        Confidence = 0.85,
                        Source = "geometric"
                    };
                }
            }
        }

        // 5. Mặc định: Nếu không phát hiện hình học van (bowtie/stem), côn thu hay mặt bích:
        // Đây chỉ là khoảng trống do chữ kích thước/vạch cắt ngang ống, tuyệt đối không tự bịa van.
        return new SymbolClassificationResult
        {
            ComponentType = "none",
            Subtype = "none",
            Description = "NONE",
            DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
            DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
            Confidence = 0.0,
            Source = "geometric"
        };
    }

    private static Point2 TextPos(SourceEntity t)
    {
        if (t.Center.HasValue) return t.Center.Value.Plan;
        if (t.Bounds.HasValue) return t.Bounds.Value.Center;
        return Point2.Origin;
    }

    private static bool TextContains(SourceEntity t, string sub)
    {
        if (string.IsNullOrEmpty(t.Text)) return false;
        return t.Text!.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static SymbolClassificationResult ClassifyTerminal(SymbolContext ctx)
    {
        var oe = ctx.TerminalEnd ?? ctx.A;
        var dir = ctx.TerminalDir ?? new Vector2(1, 0);

        // Tier 1: Kiểm tra nhãn text kề bên đầu hở để phân biệt Tiếp nối (Continuation) vs Khí cụ (PG-) vs Van an toàn (PSV) vs Van chặn (MV-)
        if (ctx.Texts != null && ctx.Texts.Count > 0)
        {
            var nearbyTexts = ctx.Texts
                .Select(t => new { Entity = t, Pos = TextPos(t), Dist = TextPos(t).DistanceTo(oe) })
                .Where(x => x.Dist < 140.0)
                .OrderBy(x => x.Dist)
                .ToList();

            // Duyệt tuần tự các nhãn văn bản theo thứ tự từ gần nhất đến xa nhất (distance-driven)
            foreach (var item in nearbyTexts)
            {
                var ent = item.Entity;

                // 1. Tiếp nối bản vẽ (Continuation arrow / Vent / Drain / Cont'd / DWG# / Match)
                if (TextContains(ent, "CONT") || TextContains(ent, "CONTINUE") || TextContains(ent, "DWG#") ||
                    TextContains(ent, "DWG") || TextContains(ent, "VENT") || TextContains(ent, "DRAIN") ||
                    TextContains(ent, "TO ") || TextContains(ent, "MATCH"))
                {
                    return new SymbolClassificationResult
                    {
                        ComponentType = "open_end",
                        Subtype = "continuation",
                        Description = "CONTINUATION",
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
                        Confidence = 0.95,
                        Source = "text_annotation"
                    };
                }

                // 2. Khí cụ đo lường (PG-, PT-, TI-, PI-, GAUGE)
                if (TextContains(ent, "PG-") || TextContains(ent, "PT-") || TextContains(ent, "TI-") ||
                    TextContains(ent, "PI-") || TextContains(ent, "GAUGE"))
                {
                    var tag = ent.Text?.Trim() ?? "PG";
                    return new SymbolClassificationResult
                    {
                        ComponentType = "instrument",
                        Subtype = "threaded",
                        Description = tag,
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 8,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 8,
                        Confidence = 0.98,
                        Source = "text_annotation"
                    };
                }

                // 3. Van an toàn / Xả áp (PSV, PRV, PS-, DS-, RELIEF, SAFETY)
                if (TextContains(ent, "PSV") || TextContains(ent, "PRV") || TextContains(ent, "PS-") ||
                    TextContains(ent, "DS-") || TextContains(ent, "RELIEF") || TextContains(ent, "SAFETY"))
                {
                    var tag = ent.Text?.Trim() ?? "PSV";
                    return new SymbolClassificationResult
                    {
                        ComponentType = "valve_relief",
                        Subtype = "compression",
                        Description = tag,
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
                        Confidence = 0.98,
                        Source = "text_annotation"
                    };
                }

                // 4. Nhãn van tay / van chặn (MV-, HV-, V-, VALVE, BV-)
                if (TextContains(ent, "MV-") || TextContains(ent, "HV-") || TextContains(ent, "V-") ||
                    TextContains(ent, "VALVE") || TextContains(ent, "BV-"))
                {
                    var tag = ent.Text?.Trim() ?? "MV-4102";
                    return new SymbolClassificationResult
                    {
                        ComponentType = "valve",
                        Subtype = "compression",
                        Description = tag,
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 8,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 8,
                        Confidence = 0.98,
                        Source = "text_annotation"
                    };
                }

                // 5. Khớp nối / Đầu nối ren (FEMALE_CON, MALE_CON, CONNECTOR, UNION, CFC_, CMC_)
                if (TextContains(ent, "FEMALE_CON") || TextContains(ent, "MALE CONNECTOR") || TextContains(ent, "MALE_CON") ||
                    TextContains(ent, "CFC_") || TextContains(ent, "CMC_") || TextContains(ent, "BULKHEAD"))
                {
                    var tag = ent.Text?.Trim() ?? "CONNECTOR";
                    return new SymbolClassificationResult
                    {
                        ComponentType = "union",
                        Subtype = "compression",
                        Description = tag,
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
                        Confidence = 0.95,
                        Source = "text_annotation"
                    };
                }

                // 6. Nắp bịt (Plug / CPA / Closed / Cap)
                if (TextContains(ent, "PLUG") || TextContains(ent, "CPA") || TextContains(ent, "CLOSED") || TextContains(ent, "CAP"))
                {
                    return new SymbolClassificationResult
                    {
                        ComponentType = "plug",
                        Subtype = "compression",
                        Description = "PLUG",
                        DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
                        DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
                        Confidence = 0.95,
                        Source = "text_annotation"
                    };
                }
            }
        }

        // Mặc định đầu hở không có nhãn van: là tiếp nối / hở tự nhiên, tuyệt đối không suy diễn thành van (Q1)
        return new SymbolClassificationResult
        {
            ComponentType = "open_end",
            Subtype = "continuation",
            Description = "CONTINUATION",
            DnLarge = ctx.Dn > 0 ? ctx.Dn : 15,
            DnSmall = ctx.Dn > 0 ? ctx.Dn : 15,
            Confidence = 0.90,
            Source = "geometric"
        };
    }

    public static int ParseFractionToDn(string fraction)
    {
        if (string.IsNullOrWhiteSpace(fraction)) return 0;
        var clean = fraction.Trim().Trim('"', '\'');
        return clean switch
        {
            "1/8" => 6,
            "1/4" => 8,
            "3/8" => 10,
            "1/2" => 15,
            "3/4" => 20,
            "1" => 25,
            "1-1/4" or "1 1/4" => 32,
            "1-1/2" or "1 1/2" => 40,
            "2" => 50,
            _ => int.TryParse(clean, out var d) ? d : 0
        };
    }

    private static SymbolClassificationResult DefaultValve(int dn)
    {
        var d = dn > 0 ? dn : 15;
        return new SymbolClassificationResult
        {
            ComponentType = "valve",
            Subtype = "flanged",
            Description = "VALVE",
            DnLarge = d,
            DnSmall = d,
            Confidence = 0.80,
            Source = "geometric"
        };
    }

    public static int GetNextStandardSizeDown(int dn)
    {
        int[] stds = { 600, 500, 450, 400, 350, 300, 250, 200, 150, 125, 100, 80, 65, 50, 40, 32, 25, 20, 15, 10, 8 };
        for (var i = 0; i < stds.Length - 1; i++)
        {
            if (dn >= stds[i]) return stds[i + 1];
        }
        return Math.Max(8, (int)Math.Round(dn * 0.7));
    }
}

/// <summary>
/// Bộ phân loại ký hiệu lai Neuro-Symbolic: Thử phân loại bằng Agent LLM/Vision nếu có kết nối,
/// tự động fallback về GeometricSymbolClassifier khi offline (ADR-0032).
/// </summary>
public sealed class HybridSymbolClassifier : ISymbolClassifier
{
    private readonly ISymbolClassifier _geometric;
    private readonly Func<SymbolContext, CancellationToken, Task<SymbolClassificationResult?>>? _agentClassifier;

    public HybridSymbolClassifier(
        ISymbolClassifier? geometric = null,
        Func<SymbolContext, CancellationToken, Task<SymbolClassificationResult?>>? agentClassifier = null)
    {
        _geometric = geometric ?? new GeometricSymbolClassifier();
        _agentClassifier = agentClassifier;
    }

    public SymbolClassificationResult Classify(SymbolContext context)
    {
        // Đồng bộ: chạy phân loại hình học nhanh và chính xác
        return _geometric.Classify(context);
    }

    public async Task<SymbolClassificationResult> ClassifyAsync(SymbolContext context, CancellationToken cancellation = default)
    {
        if (_agentClassifier != null)
        {
            try
            {
                var agentResult = await _agentClassifier(context, cancellation).ConfigureAwait(false);
                if (agentResult != null && !string.IsNullOrEmpty(agentResult.ComponentType))
                {
                    agentResult.Source = "agent";
                    return agentResult;
                }
            }
            catch
            {
                // Fallback xuống hình học khi agent lỗi hoặc timeout
            }
        }

        return _geometric.Classify(context);
    }
}
