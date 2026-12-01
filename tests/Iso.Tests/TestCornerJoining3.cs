using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class TestCornerJoining3
    {
        private readonly ITestOutputHelper _output;

        public TestCornerJoining3(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Test_Complete_Runs_With_Bevels_Skipped()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

            var catalog = IsoPipelineTests.LoadCatalog();
            var graph = new IsoGraph();
            var res = graph.Analyze(p.Entities, p.Width, p.Height);
            var model = graph.ToModel(res, "LIN-150A-1123-01.pdf");
            IsoPipeline.Complete(model, catalog);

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
                _output.WriteLine($"  Elbow {e.IrId}: Angle={e.AngleDeg:0.0} deg, Dn={e.Dn}, Corner=({e.Corner.X:0.0},{e.Corner.Y:0.0},{e.Corner.Z:0.0})");
            }
            foreach (var t in plan.Tees)
            {
                _output.WriteLine($"  Tee {t.IrId}: Dn={t.Dn}, BranchOd={t.BranchOd}, Center=({t.Center.X:0.0},{t.Center.Y:0.0},{t.Center.Z:0.0})");
            }
            _output.WriteLine($"Components={model.Components.Count}:");
            foreach (var c in model.Components)
            {
                _output.WriteLine($"  Comp {c.Id}: Type={c.Type}, Tag={c.Tag}, Dn={c.Dn}, Pos=({c.Position.X:0.0},{c.Position.Y:0.0},{c.Position.Z:0.0}), Length={c.Length}");
            }
            _output.WriteLine($"Issues={model.Issues.Count}:");
            foreach (var iss in model.Issues)
            {
                _output.WriteLine($"  Issue {iss.Id} ({iss.RuleId}): {iss.Message}");
            }
        }
    }
}
