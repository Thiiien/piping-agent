using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class InspectAir001Tests
    {
        private readonly ITestOutputHelper _output;

        public InspectAir001Tests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Segments_And_Geometry()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf");
            Assert.NotNull(pdfPath);
            var catalog = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(pdfPath!, catalog);

            _output.WriteLine("=== ISO SEGMENTS (2D Paper) ===");
            for (int i = 0; i < res.Analysis.Segments.Count; i++)
            {
                var s = res.Analysis.Segments[i];
                var dims = string.Join(",", s.Dimensions.Select(d => d.Value));
                var posA = res.Analysis.Positions.TryGetValue(s.A, out var pa) ? $"({pa.X:F1},{pa.Y:F1},{pa.Z:F1})" : "none";
                var posB = res.Analysis.Positions.TryGetValue(s.B, out var pb) ? $"({pb.X:F1},{pb.Y:F1},{pb.Z:F1})" : "none";
                var deg = Math.Atan2(s.B.Y - s.A.Y, s.B.X - s.A.X) * 180.0 / Math.PI;
                if (deg < 0) deg += 360;
                _output.WriteLine($"Seg[{i:D2}]: ({s.A.X:F1}, {s.A.Y:F1}) [Pos={posA}] -> ({s.B.X:F1}, {s.B.Y:F1}) [Pos={posB}] PaperDeg={deg:F1} Axis={s.Axis} L={s.PaperLength:F1} Dims=[{dims}] SkewDir={s.SkewDir}");
            }

            _output.WriteLine("\n=== MODEL RUNS & PLAN POINTS (3D) ===");
            foreach (var r in res.Model.Runs)
            {
                _output.WriteLine($"Run {r.Id}: DN={r.Dn} El={r.Elevation.Raw} EndEl={r.EndElevation}");
                for (int i = 0; i < r.PlanPoints.Count; i++)
                {
                    _output.WriteLine($"   Pt[{i}]: ({r.PlanPoints[i].X:F2}, {r.PlanPoints[i].Y:F2})");
                }
            }

            _output.WriteLine("\n=== MODEL SEGMENTS (3D) ===");
            foreach (var seg in res.Model.Segments)
            {
                _output.WriteLine($"Seg {seg.Id}: DN={seg.Dn} From={seg.NodeA} To={seg.NodeB} L={seg.Length:F2} TrimA={seg.TrimA:F2} TrimB={seg.TrimB:F2}");
            }

            _output.WriteLine("\n=== DIMENSION LINES NEAR TOP BRANCH ===");
            var thin = res.Page.Entities.Where(e => e.Kind == SourceKind.Line && (e.LineWidth ?? 0) < 0.25).ToList();
            foreach (var l in thin.Where(l => l.Points != null && l.Points.Count == 2 && l.Points[0].Plan.X >= 420 && l.Points[0].Plan.X <= 560 && l.Points[0].Plan.Y >= 680 && l.Points[0].Plan.Y <= 760))
            {
                var p1 = l.Points![0].Plan;
                var p2 = l.Points![1].Plan;
                var len = p1.DistanceTo(p2);
                _output.WriteLine($"ThinLine: ({p1.X:F1},{p1.Y:F1}) -> ({p2.X:F1},{p2.Y:F1}) L={len:F1}");
            }

            _output.WriteLine("\n=== CUT PIECES ===");
            foreach (var cp in res.Analysis.CutPieces)
            {
                _output.WriteLine($"CutPiece: No={cp.No} Length={cp.Length} DN={cp.Dn}");
            }

            _output.WriteLine("\n=== ANCHORS & CONSTRAINTS ===");
            foreach (var a in res.Analysis.Anchors)
            {
                _output.WriteLine($"Anchor: Real=({a.E},{a.N},{a.El}) Node={(a.Node.HasValue ? $"{a.Node.Value.X:F1},{a.Node.Value.Y:F1}" : "none")} TextAt=({a.TextAt.X:F1},{a.TextAt.Y:F1}) Note={a.Note}");
            }
            foreach (var kv in res.Analysis.ElevationConstraints)
            {
                _output.WriteLine($"ElevConstraint: Node=({kv.Key.X:F1},{kv.Key.Y:F1}) El={kv.Value}");
            }

            _output.WriteLine("\n=== BOM ROWS ===");
            foreach (var b in res.Analysis.Bom)
            {
                _output.WriteLine($"BOM[{b.Item}]: Type={b.Type} Size={b.Size} DN={b.Dn} DN2={b.Dn2} Desc={b.Description}");
            }

            _output.WriteLine("\n=== CALLOUTS ===");
            foreach (var c in res.Analysis.Callouts)
            {
                _output.WriteLine($"Callout: Item={c.Item} BoxAt=({c.BoxAt.X:F1},{c.BoxAt.Y:F1}) Target={(c.Target.HasValue ? $"{c.Target.Value.X:F1},{c.Target.Value.Y:F1}" : "none")}");
            }

            _output.WriteLine("\n=== MODEL NODES (3D) ===");
            foreach (var n in res.Model.Nodes)
            {
                var p = n.Params != null ? string.Join(", ", n.Params.Select(kv => $"{kv.Key}={kv.Value:F2}")) : "";
                _output.WriteLine($"Node {n.Id}: Kind={n.Kind} Pos=({n.Position.X:F2}, {n.Position.Y:F2}, {n.Position.Z:F2}) {p}");
            }
        }
    }
}
