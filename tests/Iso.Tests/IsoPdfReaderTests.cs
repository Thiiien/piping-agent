using System.Linq;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests;

public class IsoPdfReaderTests
{
    private readonly ITestOutputHelper _output;

    public IsoPdfReaderTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Read_VectorPdf_ExtractsPageAndEntities()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "335-PA-286.pdf");
        Assert.True(pdfPath != null, "Sample PDF file should exist.");

        var pages = IsoPdfReader.Read(pdfPath!);
        Assert.NotEmpty(pages);
        var page = pages[0];
        Assert.Equal(1, page.Number);
        Assert.NotEmpty(page.Entities);
        Assert.True(page.Width > 0);
        Assert.True(page.Height > 0);

        var lines = page.Entities.Where(e => e.Kind == SourceKind.Line).ToList();
        var widths = lines.GroupBy(l => l.LineWidth ?? 0).OrderByDescending(g => g.Count());
        _output.WriteLine("335-PA-286.pdf LineWidths:");
        foreach (var w in widths)
        {
            _output.WriteLine($"LineWidth {w.Key:0.00}: {w.Count()} lines");
        }
    }

    [Fact]
    public void Read_VectorPdf_LIN25A114701_EndToEnd()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-25A-1147-01.pdf");
        if (pdfPath == null) return;

        var run = IsoPipeline.Run(pdfPath, null);
        Assert.NotNull(run);
        Assert.Equal(25, run.Analysis.Dn);
        Assert.Equal(13, run.Analysis.Segments.Count);
        Assert.Equal(2, run.Analysis.OpenEnds.Count);
        Assert.Equal(14, run.Analysis.Positions.Count);
        foreach (var r in run.Model.Runs) _output.WriteLine($"Run {r.Id}: Dn={r.Dn}, pts={r.PlanPoints.Count}, elv={r.Elevation.Raw}, endElv={r.EndElevation}");
        foreach (var s in run.Model.Segments) _output.WriteLine($"Seg {s.Id}: Dn={s.Dn}, Od={s.Od}, len={s.Length}");
        Assert.Equal(5, run.Model.Runs.Count);
        Assert.Equal(6, run.Model.Segments.Count);
        _output.WriteLine($"LIN-25A-1147-01 verified: DN={run.Analysis.Dn}, Runs={run.Model.Runs.Count}, Segments={run.Model.Segments.Count}, Positions={run.Analysis.Positions.Count}");
    }

    [Fact]
    public void Read_VectorPdf_Container1_Air001_Diagnose()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf");
        Assert.True(pdfPath != null, "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf should exist.");

        var pages = IsoPdfReader.Read(pdfPath!);
        _output.WriteLine($"PDF Pages: {pages.Count}");
        foreach (var p in pages)
        {
            _output.WriteLine($"Page {p.Number}: {p.Width:0.0} x {p.Height:0.0}, {p.Entities.Count} entities");
            var lines = p.Entities.Where(e => e.Kind == SourceKind.Line).ToList();
            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text).ToList();
            _output.WriteLine($"  Lines: {lines.Count}, Texts: {texts.Count}");
            foreach (var t in texts.Take(30))
            {
                _output.WriteLine($"    Text: '{t.Text}' at ({t.Center?.X:0.0}, {t.Center?.Y:0.0})");
            }
        }

        var catalog = IsoPipelineTests.LoadCatalog();
        var run = IsoPipeline.Run(pdfPath!, catalog);
        _output.WriteLine($"Pipeline Run OK: LineTag={run.Analysis.LineTag}, DN={run.Analysis.Dn}, AnalysisSegments={run.Analysis.Segments.Count}, ModelSegments={run.Model.Segments.Count}, ModelRuns={run.Model.Runs.Count}, ModelNodes={run.Model.Nodes.Count}, ModelComponents={run.Model.Components.Count}");
        _output.WriteLine($"GraphStats: {run.GraphStats}");

        Assert.Equal(15, run.Analysis.Dn);
        Assert.True(run.Model.Segments.Count > 0);

        var plan = PipingAgent.Core.Build.BuildPlan.FromModel(run.Model, new PipingAgent.Core.Build.BuildOptions());
        _output.WriteLine($"BuildPlan Pipes={plan.Pipes.Count}, Elbows={plan.Elbows.Count}, Tees={plan.Tees.Count}, Skipped={plan.Skipped.Count}");
        foreach (var p in plan.Pipes)
        {
            _output.WriteLine($"  Pipe: {p.IrId}, Dn={p.Dn}, Od={p.Od:0.0}, Length={p.Length:0.0} mm, Layer={p.Layer}");
        }
        _output.WriteLine($"Analysis Positions: {run.Analysis.Positions.Count}");
        foreach (var kvp in run.Analysis.Positions)
        {
            _output.WriteLine($"  Pos ({kvp.Key.X:0.0}, {kvp.Key.Y:0.0}) -> 3D ({kvp.Value.X:0.0}, {kvp.Value.Y:0.0}, {kvp.Value.Z:0.0})");
        }
        _output.WriteLine($"Analysis Segments: {run.Analysis.Segments.Count}");
        foreach (var s in run.Analysis.Segments)
        {
            _output.WriteLine($"  Seg ({s.A.X:0.0}, {s.A.Y:0.0}) - ({s.B.X:0.0}, {s.B.Y:0.0}), Axis={s.Axis}, Dims={string.Join(",", s.Dimensions.Select(d => d.Value))}");
        }
        foreach (var s in run.Model.Segments)
        {
            _output.WriteLine($"  Model Segment: {s.Id}, NodeA={s.NodeA}, NodeB={s.NodeB}, TrimA={s.TrimA}, TrimB={s.TrimB}, Length={s.Length}");
        }
        foreach (var n in run.Model.Nodes)
        {
            _output.WriteLine($"  Model Node: {n.Id}, Kind={n.Kind}, Pos=({n.Position.X:0.0}, {n.Position.Y:0.0}, {n.Position.Z:0.0}), Segs={string.Join(",", n.Segments)}");
        }
        foreach (var e in plan.Elbows)
        {
            _output.WriteLine($"  Elbow: {e.IrId}, Dn={e.Dn}, Od={e.Od:0.0}, Radius={e.Radius:0.0} mm, Angle={e.AngleDeg:0.0}, Corner=({e.Corner.X:0.0}, {e.Corner.Y:0.0}, {e.Corner.Z:0.0}), TangentA=({e.TangentA.X:0.0}, {e.TangentA.Y:0.0}, {e.TangentA.Z:0.0}), TangentB=({e.TangentB.X:0.0}, {e.TangentB.Y:0.0}, {e.TangentB.Z:0.0}), Center=({e.ArcCenter.X:0.0}, {e.ArcCenter.Y:0.0}, {e.ArcCenter.Z:0.0}), Normal=({e.Normal.X:0.0}, {e.Normal.Y:0.0}, {e.Normal.Z:0.0})");
        }
        foreach (var t in plan.Tees)
        {
            _output.WriteLine($"  Tee: {t.IrId}, Dn={t.Dn}, Od={t.Od:0.0}");
        }
        foreach (var s in plan.Skipped)
        {
            _output.WriteLine($"  Skipped: {s}");
        }

        Assert.True(plan.Pipes.Count >= 8);
        Assert.Equal(4, plan.Elbows.Count);
        Assert.Equal(2, plan.Tees.Count);

        // Góc co uốn nhận diện chuẩn xác theo ADR-0037
        var eb45 = plan.Elbows.FirstOrDefault(e => e.IrId == "node-001");
        Assert.NotNull(eb45);
        Assert.True(Math.Abs(eb45!.AngleDeg - 45.0) <= 1.0, $"Expected e1 angle ~45°, got {eb45.AngleDeg}");

        // Khi có AddExtras, cấu kiện được chèn và đoạn ống có van được phân tách
        PipingAgent.Core.Build.BuildPlanExtras.AddExtras(plan, run.Model, new PipingAgent.Core.Build.BuildOptions(), null, 300, catalog, "ASME-B16.5");
        _output.WriteLine("=== COMPONENTS IN PLAN ===");
        foreach (var c in plan.Components)
        {
            _output.WriteLine($"  Comp: {c.IrId}, Type={c.Type}, Subtype={c.Subtype}, Dn={c.Dn}, Od={c.Od:0.0}, Len={c.Length:0.0}, Pos=({c.Position.X:0.0}, {c.Position.Y:0.0}, {c.Position.Z:0.0}), Dims=[{string.Join(", ", c.Dims.Select(kv => $"{kv.Key}={kv.Value:0.0}"))}]");
        }
        _output.WriteLine("=== ELBOWS IN PLAN ===");
        foreach (var e in plan.Elbows)
        {
            _output.WriteLine($"  Elbow: {e.IrId}, Dn={e.Dn}, Od={e.Od:0.0}, Radius={e.Radius:0.0}, Angle={e.AngleDeg:0.0}, Corner=({e.Corner.X:0.0}, {e.Corner.Y:0.0}, {e.Corner.Z:0.0})");
        }
        Assert.Equal(4, plan.Elbows.Count);
        Assert.Equal(2, plan.Tees.Count);

        var valve = plan.Components.FirstOrDefault(c => c.Type.Contains("valve"));
        Assert.NotNull(valve);
        Assert.True(valve!.Length > 0);

        var eb = plan.Elbows.FirstOrDefault(e => e.IrId == "node-005");
        Assert.NotNull(eb);
        Assert.True(eb!.Radius > 0);

        foreach (var c in plan.Components)
        {
            Assert.True(c.Length > 0, $"{c.IrId} length must be positive.");
            if (c.Type == "reducer")
            {
                Assert.True(c.Dims.ContainsKey("ODNEAR"), $"{c.IrId} must have ODNEAR.");
                Assert.True(c.Dims.ContainsKey("ODFAR"), $"{c.IrId} must have ODFAR.");
            }
            else if (c.Type == "tube_ball_valve" || c.Type == "tube_plug")
            {
                Assert.True(c.Dims.ContainsKey("BODY_OD"), $"{c.IrId} must have BODY_OD.");
            }
            else if (c.Type == "bulkhead_union")
            {
                Assert.True(c.Dims.ContainsKey("NUT_OD"), $"{c.IrId} must have NUT_OD.");
            }
            else
            {
                Assert.True(c.Dims.ContainsKey("D"), $"{c.IrId} must have flange OD 'D'.");
                Assert.True(c.Dims.ContainsKey("T"), $"{c.IrId} must have flange thickness 'T'.");
            }
        }
    }

    [Fact]
    public void Read_VectorPdf_LIN150A112301_Diagnose()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
        Assert.True(pdfPath != null, "LIN-150A-1123-01.pdf should exist.");

        var pages = IsoPdfReader.Read(pdfPath!);
        _output.WriteLine($"PDF Pages: {pages.Count}");
        foreach (var p in pages)
        {
            _output.WriteLine($"Page {p.Number}: {p.Width:0.0} x {p.Height:0.0}, {p.Entities.Count} entities");
            var lines = p.Entities.Where(e => e.Kind == SourceKind.Line).ToList();
            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text).ToList();
            _output.WriteLine($"  Lines: {lines.Count}, Texts: {texts.Count}");
            var w24Lines = lines.Where(l => Math.Abs((l.LineWidth ?? 0) - 24.0) < 0.5).ToList();
            var w12Lines = lines.Where(l => Math.Abs((l.LineWidth ?? 0) - 12.0) < 0.5).ToList();
            _output.WriteLine($"w24 lines count: {w24Lines.Count}, sample lines:");
            foreach (var l in w24Lines.Take(5)) _output.WriteLine($"  24: ({l.Points![0].X:0.0},{l.Points[0].Y:0.0}) -> ({l.Points[1].X:0.0},{l.Points[1].Y:0.0})");
            _output.WriteLine($"w12 lines count: {w12Lines.Count}, sample lines:");
            foreach (var l in w12Lines.Take(5)) _output.WriteLine($"  12: ({l.Points![0].X:0.0},{l.Points[0].Y:0.0}) -> ({l.Points[1].X:0.0},{l.Points[1].Y:0.0})");

            _output.WriteLine("  Sample texts (first 30):");
            foreach (var t in texts.Take(30))
            {
                _output.WriteLine($"    '{t.Text}' at ({t.Center?.X:0.0}, {t.Center?.Y:0.0})");
            }
        }

        try
        {
            var catalog = IsoPipelineTests.LoadCatalog();
            var run = IsoPipeline.Run(pdfPath!, catalog);
            _output.WriteLine($"Pipeline Run OK: LineTag={run.Analysis.LineTag}, DN={run.Analysis.Dn}, AnalysisSegments={run.Analysis.Segments.Count}, ModelSegments={run.Model.Segments.Count}, ModelRuns={run.Model.Runs.Count}, ModelNodes={run.Model.Nodes.Count}, ModelComponents={run.Model.Components.Count}");
            _output.WriteLine($"Unassigned Dimensions: {run.Analysis.UnassignedDimensions.Count}");
            foreach (var d in run.Analysis.UnassignedDimensions)
            {
                _output.WriteLine($"  Unassigned Dim: {d.Value} at ({d.TextAt.X:0.0}, {d.TextAt.Y:0.0}), Axis={d.Axis}, By={d.By}");
            }
            _output.WriteLine($"Spans: {run.Analysis.Spans.Count}");
            foreach (var sp in run.Analysis.Spans)
            {
                _output.WriteLine($"  Span: Dim={sp.Dim.Value}, From={sp.From}, To={sp.To}");
            }
            _output.WriteLine($"GraphStats: {run.GraphStats}");
            _output.WriteLine($"Positions: {run.Analysis.Positions.Count}");
            foreach (var kvp in run.Analysis.Positions)
            {
                _output.WriteLine($"  Pos ({kvp.Key.X:0.0}, {kvp.Key.Y:0.0}) -> 3D ({kvp.Value.X:0.0}, {kvp.Value.Y:0.0}, {kvp.Value.Z:0.0})");
            }
            _output.WriteLine($"Analysis Segments: {run.Analysis.Segments.Count}");
            foreach (var s in run.Analysis.Segments)
            {
                _output.WriteLine($"  Seg ({s.A.X:0.0}, {s.A.Y:0.0}) - ({s.B.X:0.0}, {s.B.Y:0.0}), Axis={s.Axis}, Dims={string.Join(",", s.Dimensions.Select(d => d.Value))}");
            }
            foreach (var s in run.Model.Segments)
            {
                _output.WriteLine($"  Model Segment: {s.Id}, NodeA={s.NodeA}, NodeB={s.NodeB}, Length={s.Length}");
            }
            foreach (var n in run.Model.Nodes)
            {
                _output.WriteLine($"  Model Node: {n.Id}, Kind={n.Kind}, Pos=({n.Position.X:0.0}, {n.Position.Y:0.0}, {n.Position.Z:0.0}), Segs={string.Join(",", n.Segments)}");
            }
            var plan = PipingAgent.Core.Build.BuildPlan.FromModel(run.Model, new PipingAgent.Core.Build.BuildOptions());
            _output.WriteLine($"BuildPlan Pipes={plan.Pipes.Count}, Elbows={plan.Elbows.Count}, Tees={plan.Tees.Count}, Skipped={plan.Skipped.Count}");
        }
        catch (System.Exception ex)
        {
            _output.WriteLine($"IsoPipeline.Run EXCEPTION: {ex}");
        }
    }
}
