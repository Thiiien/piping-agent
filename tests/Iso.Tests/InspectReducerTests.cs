using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Iso.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class InspectReducerTests
    {
        private readonly ITestOutputHelper _output;

        public InspectReducerTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_1039()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-100A-1039-01.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            var lines = page.Entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2).ToList();
            var widths = lines.GroupBy(l => Math.Round(l.LineWidth ?? 0, 2)).OrderByDescending(g => g.Key);
            _output.WriteLine("=== LINE WIDTH DISTRIBUTION ===");
            foreach (var g in widths)
            {
                _output.WriteLine($"Width {g.Key}: {g.Count()} lines");
            }

            var graph = new IsoGraph();
            var res = graph.Analyze(page.Entities, page.Width, page.Height);

            _output.WriteLine($"=== SEGMENTS ({res.Segments.Count}) ===");
            for (int i = 0; i < res.Segments.Count; i++)
            {
                var s = res.Segments[i];
                _output.WriteLine($"Seg {i}: A=({s.A.X:F1},{s.A.Y:F1}) -> B=({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Dn={s.Dn}, Len={s.A.DistanceTo(s.B):F1}, Dims={s.Dimensions.Count}");
            }

            _output.WriteLine($"=== BOM ({res.Bom.Count}) ===");
            foreach (var b in res.Bom)
            {
                _output.WriteLine($"BOM #{b.Item}: {b.Type}, {b.Description}, {b.Size}");
            }

            _output.WriteLine($"=== ANCHORS ({res.Anchors.Count}) ===");
            foreach (var a in res.Anchors)
            {
                _output.WriteLine($"Anchor E={a.E}, N={a.N}, EL={a.El} at Node=({a.Node?.X:F1},{a.Node?.Y:F1}), TextAt=({a.TextAt.X:F1},{a.TextAt.Y:F1})");
            }

            _output.WriteLine($"=== CALLOUTS ({res.Callouts.Count}) ===");
            foreach (var c in res.Callouts)
            {
                _output.WriteLine($"Callout #{c.Item} at ({c.BoxAt.X:F1},{c.BoxAt.Y:F1})");
            }
        }

        [Fact]
        public void Inspect_Inline_Reducers()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            var graph = new IsoGraph();
            var res = graph.Analyze(page.Entities, page.Width, page.Height);

            _output.WriteLine($"=== SEGMENTS ({res.Segments.Count}) ===");
            for (int i = 0; i < res.Segments.Count; i++)
            {
                var s = res.Segments[i];
                _output.WriteLine($"Seg {i}: A=({s.A.X:F1},{s.A.Y:F1}) -> B=({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Dn={s.Dn}, Bridged={s.Bridged}, Note={s.Note}");
            }

            _output.WriteLine($"=== BOM ITEMS ({res.Bom.Count}) ===");
            foreach (var b in res.Bom)
            {
                _output.WriteLine($"BOM #{b.Item}: Type={b.Type}, Desc={b.Description}, Size={b.Size}, Dn={b.Dn}, Dn2={b.Dn2}");
            }

            _output.WriteLine($"=== ANCHORS ({res.Anchors.Count}) ===");
            foreach (var a in res.Anchors)
            {
                _output.WriteLine($"Anchor E={a.E}, N={a.N}, EL={a.El} at Node=({a.Node?.X:F1},{a.Node?.Y:F1}), TextAt=({a.TextAt.X:F1},{a.TextAt.Y:F1})");
            }

            _output.WriteLine($"=== CALLOUTS ({res.Callouts.Count}) ===");
            var byItem = res.Bom.GroupBy(b => b.Item).ToDictionary(g => g.Key, g => g.First());
            foreach (var call in res.Callouts)
            {
                byItem.TryGetValue(call.Item, out var row);
                var seg = res.Segments.Where(s => !s.Bridged).OrderBy(s => new Segment2(s.A, s.B).DistanceTo(call.BoxAt)).FirstOrDefault();
                var dist = seg != null ? new Segment2(seg.A, seg.B).DistanceTo(call.BoxAt) : 999;
                _output.WriteLine($"Callout Item {call.Item}: BoxAt=({call.BoxAt.X:F1},{call.BoxAt.Y:F1}), BomType={row?.Type}, BomDn={row?.Dn}, NearestSegDist={dist:F1}");
            }

            _output.WriteLine($"=== DETAILS OF 200X100 TEXTS ===");
            foreach (var t in res.Texts.Where(x => (x.Text ?? "").Contains("200X100")))
            {
                var pt = t.Center!.Value.Plan;
                var nearby = res.Texts.Where(x => x != t && x.Center.HasValue && x.Center.Value.Plan.DistanceTo(pt) < 60)
                    .Select(x => $"'{x.Text}' at ({x.Center!.Value.Plan.X:F1},{x.Center.Value.Plan.Y:F1})");
                var segs = res.Segments.Where(s => new Segment2(s.A, s.B).DistanceTo(pt) < 60)
                    .Select(s => $"Seg Axis={s.Axis} Dn={s.Dn} ({s.A.X:F1},{s.A.Y:F1})->({s.B.X:F1},{s.B.Y:F1})");
                _output.WriteLine($"Text '{t.Text}' at ({pt.X:F1},{pt.Y:F1}):");
                _output.WriteLine($"  Nearby texts: {string.Join("; ", nearby)}");
                _output.WriteLine($"  Nearby segs: {string.Join("; ", segs)}");
            }

            _output.WriteLine($"=== INLINE REDUCERS ({res.InlineReducers.Count}) ===");
            foreach (var red in res.InlineReducers)
            {
                _output.WriteLine($"Reducer: Pos=({red.Position.X:F1},{red.Position.Y:F1}), DnLarge={red.DnLarge}, DnSmall={red.DnSmall}, Offset={red.Offset}, FlatSide={red.FlatSide}, Subtype={red.Subtype}, Axis={red.Axis}");
            }
        }

        [Fact]
        public void Inspect_Full_Pipeline_And_BuildPlan()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var catalog = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(pdfFile, catalog);

            _output.WriteLine($"=== PIPELINE RUNS ({res.Model.Runs.Count}) ===");
            foreach (var r in res.Model.Runs)
            {
                _output.WriteLine($"Run {r.Id}: Dn={r.Dn}, Elev={r.Elevation.Raw}, EndElev={r.EndElevation}, Pts={r.PlanPoints.Count}");
            }

            _output.WriteLine($"=== PIPELINE COMPONENTS ({res.Model.Components.Count}) ===");
            foreach (var c in res.Model.Components)
            {
                _output.WriteLine($"Comp {c.Id}: Type={c.Type}, Dn={c.Dn}, SegId={c.SegmentId}, Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1})");
            }

            var plan = BuildPlan.FromModel(res.Model, new BuildOptions());
            _output.WriteLine($"=== INITIAL BUILD PLAN PIPES ({plan.Pipes.Count}) ===");
            foreach (var p in plan.Pipes)
            {
                _output.WriteLine($"Pipe {p.IrId}: Dn={p.Dn}, Start=({p.Start.X:F1},{p.Start.Y:F1},{p.Start.Z:F1}) -> End=({p.End.X:F1},{p.End.Y:F1},{p.End.Z:F1})");
            }
            plan.AddExtras(res.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.9");
            var pipe11 = plan.Pipes.FirstOrDefault(p => p.IrId == "seg-001-b");
            _output.WriteLine($"Immediately after AddExtras: seg-001-b Dn={pipe11?.Dn}, Od={pipe11?.Od}");

            _output.WriteLine($"=== BUILD PLAN PIPES ({plan.Pipes.Count}) ===");
            for (int i = 0; i < plan.Pipes.Count; i++)
            {
                var p = plan.Pipes[i];
                _output.WriteLine($"Pipe [{i}] {p.IrId}: Dn={p.Dn}, Od={p.Od:F1}, Start=({p.Start.X:F1},{p.Start.Y:F1},{p.Start.Z:F1}) -> End=({p.End.X:F1},{p.End.Y:F1},{p.End.Z:F1}), Len={p.Start.DistanceTo(p.End):F1}");
            }

            _output.WriteLine($"=== BUILD PLAN COMPONENTS ({plan.Components.Count}) ===");
            foreach (var c in plan.Components)
            {
                var near = c.Dims.TryGetValue("DN_NEAR", out var dnN) ? dnN.ToString() : "none";
                var far = c.Dims.TryGetValue("DN_FAR", out var dnF) ? dnF.ToString() : "none";
                _output.WriteLine($"Comp {c.IrId}: Type={c.Type}, Subtype={c.Subtype}, Dn={c.Dn}, Near={near}, Far={far}, Axis=({c.Axis.X:F2},{c.Axis.Y:F2},{c.Axis.Z:F2}), Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1})");
            }

            _output.WriteLine($"=== SKIPPED ({plan.Skipped.Count}) ===");
            foreach (var s in plan.Skipped)
            {
                _output.WriteLine($"Skipped: {s}");
            }
        }

        [Fact]
        public void Inspect_335PA286_Segments()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "335-PA-286.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];
            var g = new IsoGraph();
            var r = g.Analyze(page.Entities, page.Width, page.Height);
            _output.WriteLine($"Segments: {r.Segments.Count}");
            for (int i = 0; i < r.Segments.Count; i++)
            {
                var s = r.Segments[i];
                var dims = string.Join(", ", s.Dimensions.Select(d => $"{d.Value}({d.By})"));
                _output.WriteLine($"Seg [{i}]: A={s.A} -> B={s.B}, Axis={s.Axis}, Dims=[{dims}]");
            }
            _output.WriteLine($"Unassigned dims: {r.UnassignedDimensions.Count}");
            foreach (var d in r.UnassignedDimensions)
            {
                _output.WriteLine($"  Unassigned: {d.Value} at {d.TextAt}, Axis={d.Axis}, By={d.By}");
            }
            _output.WriteLine($"Anchors: {r.Anchors.Count}");
            foreach (var a in r.Anchors)
            {
                _output.WriteLine($"  Anchor: E={a.E} N={a.N} EL={a.El} Node={a.Node} TextAt={a.TextAt} Note={a.Note}");
            }
            _output.WriteLine($"OpenEnds: {string.Join(", ", r.OpenEnds)}");
            _output.WriteLine($"Elevations: {r.ElevationConstraints.Count}");
            foreach (var kv in r.ElevationConstraints)
            {
                _output.WriteLine($"  Elev at {kv.Key} = {kv.Value}");
            }
            _output.WriteLine($"Closures: {r.Closures.Count}");
            foreach (var c in r.Closures)
            {
                _output.WriteLine($"  Closure: {c.Anchor.E} {c.Anchor.N} {c.Anchor.El} -> {c.Derived}, err={c.ErrorMm}");
            }
            _output.WriteLine($"=== CHECK ALL ANCHORS IN 335-PA-286 ===");
            foreach (var a in r.Anchors)
            {
                _output.WriteLine($"Anchor: E={a.E} N={a.N} EL={a.El} Node={a.Node} Note={a.Note}");
            }
            Assert.True(r.Segments.Count > 0);
        }
    }
}
