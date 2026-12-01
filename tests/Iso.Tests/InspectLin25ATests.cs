using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class InspectLin25ATests
    {
        private readonly ITestOutputHelper _output;

        public InspectLin25ATests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Lin25A_1147_02()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-25A-1147-02.pdf");
            Assert.True(File.Exists(pdfPath), $"PDF must exist at {pdfPath}");

            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];
            _output.WriteLine($"Page: {p.Width} x {p.Height}, Entities={p.Entities.Count}");

            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text).ToList();
            var left = p.Width * 0.66;
            var words = texts.Where(t => t.Center.HasValue && t.Center.Value.X > left && !string.IsNullOrWhiteSpace(t.Text)).ToList();
            var header = words.FirstOrDefault(w => w.Text!.IndexOf("DESCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0 || w.Text.IndexOf("DISCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0);
            var sizeHeader = words.FirstOrDefault(w => w.Text!.StartsWith("SIZE", StringComparison.OrdinalIgnoreCase) || w.Text == "ND");
            var qtyHeader = words.FirstOrDefault(w => System.Text.RegularExpressions.Regex.IsMatch(w.Text!, @"^Q['’]?TY", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            _output.WriteLine($"header: '{header?.Text}' at {header?.Center?.X},{header?.Center?.Y}");
            _output.WriteLine($"sizeHeader: '{sizeHeader?.Text}' at {sizeHeader?.Center?.X},{sizeHeader?.Center?.Y}");
            _output.WriteLine($"qtyHeader: '{qtyHeader?.Text}' at {qtyHeader?.Center?.X},{qtyHeader?.Center?.Y}");
            var bom = IsoBom.ReadRows(texts, p.Width);
            _output.WriteLine($"=== BOM ROWS ({bom.Count}) ===");
            foreach (var b in bom)
            {
                _output.WriteLine($"  Item={b.Item,2}, Type={b.Type,-15}, DN={b.Dn,3}, DN2={b.Dn2,3}, Size='{b.Size}', Qty='{b.Quantity}', Desc='{b.Description}'");
            }

            var catalog = IsoPipelineTests.LoadCatalog();
            var runRes = IsoPipeline.Run(pdfPath!, catalog);

            _output.WriteLine($"=== ANALYSIS ===");
            _output.WriteLine($"Dn={runRes.Analysis.Dn}, LineTag='{runRes.Analysis.LineTag}'");
            _output.WriteLine($"Callouts count={runRes.Analysis.Callouts.Count}");
            foreach (var c in runRes.Analysis.Callouts)
            {
                _output.WriteLine($"  Callout Item={c.Item}, BoxAt=({c.BoxAt.X:0.1},{c.BoxAt.Y:0.1}), Target={c.Target}");
            }
            _output.WriteLine($"Anchors count={runRes.Analysis.Anchors.Count}");
            foreach (var a in runRes.Analysis.Anchors)
            {
                _output.WriteLine($"  Anchor TextAt=({a.TextAt.X:0.1},{a.TextAt.Y:0.1}) Node={a.Node?.X:0.1},{a.Node?.Y:0.1} E={a.E} N={a.N} EL={a.El} Note='{a.Note}'");
            }
            _output.WriteLine($"OpenEnds count={runRes.Analysis.OpenEnds.Count}");
            foreach (var oe in runRes.Analysis.OpenEnds)
            {
                _output.WriteLine($"  OpenEnd ({oe.X:0.1},{oe.Y:0.1})");
            }
            _output.WriteLine($"ElevationConstraints count={runRes.Analysis.ElevationConstraints.Count}");
            foreach (var n in runRes.Analysis.Notes.Where(x => x.StartsWith("[ELEV-MATCH]")))
            {
                _output.WriteLine($"  {n}");
            }
            foreach (var ec in runRes.Analysis.ElevationConstraints)
            {
                _output.WriteLine($"  ElevConstraint Node=({ec.Key.X:0.1},{ec.Key.Y:0.1}) -> El={ec.Value}");
            }
            _output.WriteLine($"UnassignedDims count={runRes.Analysis.UnassignedDimensions.Count}");
            foreach (var ud in runRes.Analysis.UnassignedDimensions)
            {
                _output.WriteLine($"  Unassigned: Value={ud.Value} Axis={ud.Axis} TextAt=({ud.TextAt.X:0.1},{ud.TextAt.Y:0.1}) By={ud.By}");
            }
            _output.WriteLine($"=== TEXTS NEAR RISER (x:400-500, y:480-660) ===");
            foreach (var t in texts.Where(t => t.Center.HasValue && t.Center.Value.X >= 400 && t.Center.Value.X <= 500 && t.Center.Value.Y >= 480 && t.Center.Value.Y <= 660))
            {
                _output.WriteLine($"  Text='{t.Text}' Center=({t.Center?.X:0.1},{t.Center?.Y:0.1}) Rot={t.RotationDeg:0.1} H={t.TextHeight:0.1}");
            }
            _output.WriteLine($"Segments count={runRes.Analysis.Segments.Count}");
            foreach (var s in runRes.Analysis.Segments)
            {
                var dims = string.Join(", ", s.Dimensions.Select(d => $"{d.Value}({d.By})"));
                _output.WriteLine($"  Seg ({s.A.X:0.1},{s.A.Y:0.1}) -> ({s.B.X:0.1},{s.B.Y:0.1}) Axis={s.Axis} Dn={s.Dn} Dims=[{dims}]");
            }

            _output.WriteLine($"=== MODEL ===");
            _output.WriteLine($"Runs count={runRes.Model.Runs.Count}");
            foreach (var r in runRes.Model.Runs)
            {
                var pts = string.Join(" -> ", r.PlanPoints.Select(pt => $"({pt.X:0.1},{pt.Y:0.1})"));
                _output.WriteLine($"  Run {r.Id} Dn={r.Dn} Elev={r.Elevation.Raw:0.1} EndElev={r.EndElevation:0.1}: {pts}");
            }
            _output.WriteLine($"Nodes count={runRes.Model.Nodes.Count}");
            foreach (var nd in runRes.Model.Nodes)
            {
                _output.WriteLine($"  Node {nd.Id} Pos=({nd.Position.X:0.1},{nd.Position.Y:0.1},{nd.Position.Z:0.1}) Segs=[{string.Join(",", nd.Segments)}]");
            }
            _output.WriteLine($"Segments count={runRes.Model.Segments.Count}");
            foreach (var s in runRes.Model.Segments)
            {
                _output.WriteLine($"  Seg {s.Id} Dn={s.Dn} Od={s.Od:0.1} Len={s.Length:0.1} NodeA={s.NodeA} NodeB={s.NodeB}");
            }
            _output.WriteLine($"Components count={runRes.Model.Components.Count}");
            foreach (var c in runRes.Model.Components)
            {
                _output.WriteLine($"  Comp {c.Id} Type={c.Type} Dn={c.Dn} Pos=({c.Position.X:0.1},{c.Position.Y:0.1},{c.Position.Z:0.1}) SegId='{c.SegmentId}' Tag='{c.Tag}'");
            }

            var plan = BuildPlan.FromModel(runRes.Model, new BuildOptions());
            plan.AddExtras(runRes.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");

            _output.WriteLine($"=== BUILD PLAN ===");
            _output.WriteLine($"Summary: {plan.Summary()}");
            _output.WriteLine($"Pipes count={plan.Pipes.Count}");
            foreach (var bp in plan.Pipes)
            {
                _output.WriteLine($"  Pipe {bp.IrId} Dn={bp.Dn} L={bp.Length:0.1}: ({bp.Start.X:0.1},{bp.Start.Y:0.1},{bp.Start.Z:0.1}) -> ({bp.End.X:0.1},{bp.End.Y:0.1},{bp.End.Z:0.1})");
            }
            _output.WriteLine($"Elbows count={plan.Elbows.Count}");
            foreach (var be in plan.Elbows)
            {
                _output.WriteLine($"  Elbow {be.IrId} Dn={be.Dn} Corner=({be.Corner.X:0.1},{be.Corner.Y:0.1},{be.Corner.Z:0.1}) Angle={be.AngleDeg:0.1}");
            }
            _output.WriteLine($"Tees count={plan.Tees.Count}");
            foreach (var bt in plan.Tees)
            {
                _output.WriteLine($"  Tee {bt.IrId} Dn={bt.Dn}/{bt.BranchDn} Center=({bt.Center.X:0.1},{bt.Center.Y:0.1},{bt.Center.Z:0.1})");
            }
            _output.WriteLine($"Components count={plan.Components.Count}");
            foreach (var bc in plan.Components)
            {
                _output.WriteLine($"  Comp {bc.IrId} Type={bc.Type} Tag={bc.Tag} Dn={bc.Dn} Pos=({bc.Position.X:0.1},{bc.Position.Y:0.1},{bc.Position.Z:0.1}) Axis=({bc.Axis.X:0.2},{bc.Axis.Y:0.2},{bc.Axis.Z:0.2}) L={bc.Length:0.1}");
            }
            _output.WriteLine($"Skipped count={plan.Skipped.Count}");
            foreach (var sk in plan.Skipped)
            {
                _output.WriteLine($"  Skipped: {sk}");
            }
        }
    }
}
