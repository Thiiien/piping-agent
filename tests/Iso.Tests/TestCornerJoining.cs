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
    public class TestCornerJoining
    {
        private readonly ITestOutputHelper _output;

        public TestCornerJoining(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Test_Bevel_Corner_Joining()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var options = new IsoOptions
            {
                CornerGap = 25.0
            };
            var catalog = IsoPipelineTests.LoadCatalog();
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

            // Let's test with CornerGap = 25
            var graph = new IsoGraph(options);
            var res = graph.Analyze(p.Entities, p.Width, p.Height);
            _output.WriteLine($"Analyzed with CornerGap=25: Segments={res.Segments.Count}, Corners={res.Corners}, Bridged={res.Bridged}");
            foreach (var s in res.Segments)
            {
                _output.WriteLine($"  Seg: ({s.A.X:0.0},{s.A.Y:0.0}) -> ({s.B.X:0.0},{s.B.Y:0.0}) Axis={s.Axis} Dims=[{string.Join(",", s.Dimensions.Select(d => d.Value))}]");
            }
        }
    }
}
