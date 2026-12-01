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
    public class InspectGhe002LinesTests
    {
        private readonly ITestOutputHelper _output;

        public InspectGhe002LinesTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Thick_Lines()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            var lines = page.Entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2).ToList();
            var widths = lines.GroupBy(l => Math.Round(l.LineWidth ?? 0, 2)).OrderByDescending(g => g.Key);
            _output.WriteLine("=== LINE WIDTH DISTRIBUTION ===");
            foreach (var g in widths)
            {
                _output.WriteLine($"Width {g.Key}: {g.Count()} lines");
            }

            var thickLines = lines.Where(l => Math.Round(l.LineWidth ?? 0, 2) == 17).ToList();
            _output.WriteLine($"\n=== PIPING LINES WIDTH 17 (count={thickLines.Count}) ===");
            for (int i = 0; i < thickLines.Count; i++)
            {
                var l = thickLines[i];
                var p1 = l.Points![0].Plan;
                var p2 = l.Points[1].Plan;
                var len = p1.DistanceTo(p2);
                var ang = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X) * 180 / Math.PI;
                _output.WriteLine($"L[{i:02d}]: ({p1.X:F1},{p1.Y:F1}) -> ({p2.X:F1},{p2.Y:F1}), Len={len:F1}, Ang={ang:F1}");
            }
        }
    }
}
