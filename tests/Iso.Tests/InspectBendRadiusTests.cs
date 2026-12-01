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
    public class InspectBendRadiusTests
    {
        private readonly ITestOutputHelper _output;

        public InspectBendRadiusTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Bend_Radius_Entities()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            _output.WriteLine($"Total page entities: {page.Entities.Count}");

            var kinds = page.Entities.GroupBy(e => e.Kind).Select(g => $"{g.Key}: {g.Count()}");
            _output.WriteLine($"Entity kinds: {string.Join(", ", kinds)}");

            var bendPts = new[]
            {
                new Point2(231.2, 564.8),
                new Point2(327.5, 428.8),
                new Point2(174.5, 357.8)
            };

            for (int b = 0; b < bendPts.Length; b++)
            {
                var pt = bendPts[b];
                _output.WriteLine($"\n================== BEND POINT #{b+1} near ({pt.X}, {pt.Y}) ==================");
                var nearby = page.Entities.Where(e => {
                    if (Math.Round(e.LineWidth ?? 0, 2) != 17) return false;
                    if (e.Points != null && e.Points.Count > 0)
                        return e.Points.Any(p => p.Plan.DistanceTo(pt) < 150);
                    return false;
                }).ToList();

                _output.WriteLine($"Found {nearby.Count} nearby PIPING lines (W=17) within R=150:");
                foreach (var e in nearby)
                {
                    if (e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2)
                    {
                        var p1 = e.Points[0].Plan;
                        var p2 = e.Points[1].Plan;
                        var ang = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X) * 180 / Math.PI;
                        _output.WriteLine($"  PIPING LINE: ({p1.X:F1},{p1.Y:F1}) -> ({p2.X:F1},{p2.Y:F1}), Len={p1.DistanceTo(p2):F1}, Ang={ang:F1}");
                    }
                }
            }
        }
    }
}
