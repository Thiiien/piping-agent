using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class TraceGhe004Details
    {
        private readonly ITestOutputHelper _output;

        public TraceGhe004Details(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Trace_Ghe_004_Graph()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-004-S6G3-N-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            var graph = new IsoGraph();
            var res = graph.Analyze(page.Entities, page.Width, page.Height);

            _output.WriteLine($"=== CLEANSED SEGMENTS ({res.Segments.Count}) ===");
            for (int i = 0; i < res.Segments.Count; i++)
            {
                var s = res.Segments[i];
                var dText = string.Join("; ", s.Dimensions.Select(d => $"{d.Value} (by {d.By})"));
                _output.WriteLine($"Seg [{i:02d}]: ({s.A.X:F1},{s.A.Y:F1}) -> ({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Len={s.PaperLength:F1}, Dims=[{dText}], Note={s.Note}");
            }

            _output.WriteLine($"\n=== NODES POSITIONS ({res.Positions.Count}) ===");
            foreach (var kv in res.Positions.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X))
            {
                _output.WriteLine($"Node ({kv.Key.X:F1},{kv.Key.Y:F1}) => 3D: ({kv.Value.X:F1}, {kv.Value.Y:F1}, {kv.Value.Z:F1})");
            }
        }
    }
}
