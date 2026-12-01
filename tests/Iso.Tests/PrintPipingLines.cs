using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class PrintPipingLines
    {
        private readonly ITestOutputHelper _output;

        public PrintPipingLines(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Print_LIN150A_Piping_Lines()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var page = pages[0];

            var lines = page.Entities.Where(e => e.Kind == SourceKind.Line).ToList();
            var thick = lines.Where(l => (l.LineWidth ?? 0) >= 15.0).ToList();
            _output.WriteLine($"=== THICK PIPING LINES (LineWidth >= 15.0) COUNT = {thick.Count} ===");
            foreach (var l in thick)
            {
                var p1 = l.Points![0].Plan;
                var p2 = l.Points![1].Plan;
                var len = p1.DistanceTo(p2);
                if (len < 5.0) continue;
                var dx = p2.X - p1.X;
                var dy = p2.Y - p1.Y;
                var deg = (Math.Atan2(dy, dx) * 180.0 / Math.PI + 360) % 360;
                _output.WriteLine($"Line: ({p1.X:F1}, {p1.Y:F1}) -> ({p2.X:F1}, {p2.Y:F1}) L={len:F1} Deg={deg:F1}°");
            }
        }
    }
}
