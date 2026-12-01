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
    public class InspectModelRuns
    {
        private readonly ITestOutputHelper _output;

        public InspectModelRuns(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Runs()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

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
                    if (!isIso && a.DistanceTo(b) < 16.0) return false;
                }
                return true;
            }).ToList();

            var graph = new IsoGraph();
            var res = graph.Analyze(filteredEntities, p.Width, p.Height);
            var model = graph.ToModel(res, "LIN-150A-1123-01.pdf");

            _output.WriteLine($"=== RUNS COUNT = {model.Runs.Count} ===");
            foreach (var r in model.Runs)
            {
                var pts = string.Join(" -> ", r.PlanPoints.Select(pt => $"({pt.X:0.0},{pt.Y:0.0})"));
                _output.WriteLine($"  Run {r.Id}: DN={r.Dn}, El={r.Elevation.Raw}, EndEl={r.EndElevation}, Plan=[{pts}]");
            }
        }
    }
}
