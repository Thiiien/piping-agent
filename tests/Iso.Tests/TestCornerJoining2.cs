using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class TestCornerJoining2
    {
        private readonly ITestOutputHelper _output;

        public TestCornerJoining2(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Test_Skipping_Bevels_Joins_Corners()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

            // Filter out bevel lines < 16 pt that have no axis
            var filteredEntities = p.Entities.Where(e =>
            {
                if (e.Kind == SourceKind.Line && (e.LineWidth ?? 0) >= 15.0 && e.Points != null && e.Points.Count == 2)
                {
                    var a = e.Points[0].Plan;
                    var b = e.Points[1].Plan;
                    var dx = b.X - a.X;
                    var dy = b.Y - a.Y;
                    var deg = ((Math.Atan2(dy, dx) * 180 / Math.PI) + 360) % 360;
                    var deg180 = deg % 180;
                    bool isIso = Math.Abs(deg180 - 30) <= 6 || Math.Abs(deg180 - 150) <= 6 || Math.Abs(deg180 - 90) <= 6;
                    if (!isIso && a.DistanceTo(b) < 16.0)
                    {
                        return false; // skip bevel!
                    }
                }
                return true;
            }).ToList();

            var graph = new IsoGraph();
            var res = graph.Analyze(filteredEntities, p.Width, p.Height);
            _output.WriteLine($"Analyzed with bevels skipped: Segments={res.Segments.Count}, Corners={res.Corners}, Bridged={res.Bridged}");
            foreach (var s in res.Segments)
            {
                _output.WriteLine($"  Seg: ({s.A.X:0.0},{s.A.Y:0.0}) -> ({s.B.X:0.0},{s.B.Y:0.0}) Axis={s.Axis} Dims=[{string.Join(",", s.Dimensions.Select(d => d.Value))}]");
            }

            var model = graph.ToModel(res, "LIN-150A-1123-01.pdf");
            _output.WriteLine($"Model Nodes={model.Nodes.Count}, Segments={model.Segments.Count}, Runs={model.Runs.Count}");
            foreach (var n in model.Nodes)
            {
                _output.WriteLine($"  Node {n.Id} Kind={n.Kind} Pos=({n.Position.X:0.0},{n.Position.Y:0.0},{n.Position.Z:0.0}) Segs={string.Join(",", n.Segments)}");
            }
            foreach (var s in model.Segments)
            {
                _output.WriteLine($"  ModelSeg {s.Id}: {s.NodeA} -> {s.NodeB}, Length={s.Length:0.0}");
            }
            var plan = PipingAgent.Core.Build.BuildPlan.FromModel(model, new PipingAgent.Core.Build.BuildOptions());
            _output.WriteLine($"BuildPlan: Pipes={plan.Pipes.Count}, Elbows={plan.Elbows.Count}, Tees={plan.Tees.Count}, Skipped={plan.Skipped.Count}");
            foreach (var e in plan.Elbows)
            {
                _output.WriteLine($"  Elbow {e.IrId}: Angle={e.AngleDeg:0.0} deg, Corner=({e.Corner.X:0.0},{e.Corner.Y:0.0},{e.Corner.Z:0.0})");
            }
        }
    }
}
