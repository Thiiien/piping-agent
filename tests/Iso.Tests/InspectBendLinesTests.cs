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
    public class InspectBendLinesTests
    {
        private readonly ITestOutputHelper _output;

        public InspectBendLinesTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Lines_Around_Corner()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            // Corner 1: between (161.7, 548.2) and (173.8, 537.4)
            // Center of interest: (165, 542) within radius 25
            var cornerPt = new Point2(165, 542);
            _output.WriteLine("=== ALL LINES NEAR CORNER 1 (165, 542) R=25 ===");
            var lines = page.Entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2
                && e.Points.Any(p => p.Plan.DistanceTo(cornerPt) < 25)).ToList();

            foreach (var l in lines)
            {
                var p1 = l.Points![0].Plan;
                var p2 = l.Points[1].Plan;
                var ang = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X) * 180 / Math.PI;
                _output.WriteLine($"L: ({p1.X:F2},{p1.Y:F2}) -> ({p2.X:F2},{p2.Y:F2}), Len={p1.DistanceTo(p2):F2}, Ang={ang:F1}, W={l.LineWidth}");
            }
        }
    }
}
