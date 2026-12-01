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
    public class Inspect805Leader
    {
        private readonly ITestOutputHelper _output;

        public Inspect805Leader(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Trace_805_Leader_Assignment()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var page = pages[0];

            var t = page.Entities.FirstOrDefault(e => e.Kind == SourceKind.Text && e.Text == "805" && (e.Center?.X ?? 0) < 300);
            Assert.NotNull(t);
            var box = t.Bounds ?? Box2.Around(t.Center!.Value.Plan, 1);
            _output.WriteLine($"805 Text: box={box.Min}..{box.Max}, Rot={t.RotationDeg}");

            var lines = page.Entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2).ToList();
            var thin = new List<(Point2 A, Point2 B, IsoAxis? Axis)>();
            foreach (var l in lines.Where(l => (l.LineWidth ?? 0) < 15.0))
            {
                var a = l.Points![0].Plan;
                var b = l.Points[1].Plan;
                var dx = b.X - a.X;
                var dy = b.Y - a.Y;
                var deg = ((Math.Atan2(dy, dx) * 180 / Math.PI) + 360) % 360;
                var deg180 = deg % 180;
                IsoAxis? ax = Math.Abs(deg180 - 30) <= 6 ? IsoAxis.East : Math.Abs(deg180 - 150) <= 6 ? IsoAxis.North : Math.Abs(deg180 - 90) <= 6 ? IsoAxis.Up : null;
                thin.Add((a, b, ax));
            }

            var isoThin = thin.Where(x => x.Axis.HasValue).ToList();
            _output.WriteLine($"thin count: {thin.Count}, isoThin count: {isoThin.Count}");

            var grown = box.Expand(10);
            _output.WriteLine($"grown={grown.Min}..{grown.Max}");
            var candidateLeaders = thin.Where(u => !u.Axis.HasValue && (grown.Contains(u.A) ^ grown.Contains(u.B))).ToList();
            _output.WriteLine($"candidateLeaders count: {candidateLeaders.Count}");
            foreach (var cl in candidateLeaders)
            {
                var far = grown.Contains(cl.A) ? cl.B : cl.A;
                var nearPt = grown.Contains(cl.A) ? cl.A : cl.B;
                var hits = isoThin.Where(u => new Segment2(u.A, u.B).DistanceTo(far) <= 4).ToList();
                _output.WriteLine($"  Leader: ({nearPt.X:0.0},{nearPt.Y:0.0}) -> far:({far.X:0.0},{far.Y:0.0}), Len={cl.A.DistanceTo(cl.B):0.0}, hits={hits.Count}");
                foreach (var h in hits)
                {
                    _output.WriteLine($"    Hit: ({h.A.X:0.0},{h.A.Y:0.0}) -> ({h.B.X:0.0},{h.B.Y:0.0}), Axis={h.Axis}");
                }
            }

            var isoGraph = new IsoGraph();
            var res = isoGraph.Analyze(page.Entities, page.Width, page.Height);
            _output.WriteLine($"Segments with 805:");
            foreach (var s in res.Segments.Where(s => s.Dimensions.Any(d => d.Value == 805)))
            {
                _output.WriteLine($"  Seg: ({s.A.X:0.0},{s.A.Y:0.0}) -> ({s.B.X:0.0},{s.B.Y:0.0}), Axis={s.Axis}, Dims={string.Join(", ", s.Dimensions.Select(d => $"{d.Value}({d.By})"))}");
            }
            foreach (var sp in res.Spans)
            {
                _output.WriteLine($"  Span: From={sp.From} To={sp.To} Dim={sp.Dim.Value} By={sp.Dim.By}");
            }
            _output.WriteLine($"Notes count: {res.Notes.Count}");
            foreach (var note in res.Notes)
            {
                _output.WriteLine($"  Note: {note}");
            }
            _output.WriteLine($"Unassigned dims count: {res.UnassignedDimensions.Count}");
            foreach (var ud in res.UnassignedDimensions)
            {
                _output.WriteLine($"  Unassigned {ud.Value} at ({ud.TextAt.X:0.0},{ud.TextAt.Y:0.0}), Axis={ud.Axis}, By={ud.By}");
            }
        }
    }
}
