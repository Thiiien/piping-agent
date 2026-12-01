using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Geometry;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class InspectWalkNodesTests
    {
        private readonly ITestOutputHelper _output;

        public InspectWalkNodesTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Walk_And_Positions()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            var graph = new IsoGraph();
            var r = graph.Analyze(page.Entities, page.Width, page.Height);

            var allNodes = r.Segments.SelectMany(s => new[] { s.A, s.B }).Distinct().ToList();
            _output.WriteLine($"Total segments: {r.Segments.Count}, Total unique 2D nodes: {allNodes.Count}, Nodes with 3D Position: {r.Positions.Count}");

            _output.WriteLine("\n=== NODES WITH POSITIONS ===");
            foreach (var kv in r.Positions)
            {
                _output.WriteLine($"2D: ({kv.Key.X:F1},{kv.Key.Y:F1}) -> 3D: ({kv.Value.X:F1},{kv.Value.Y:F1},{kv.Value.Z:F1})");
            }

            _output.WriteLine("\n=== NODES MISSING POSITIONS ===");
            var missing = allNodes.Where(n => !r.Positions.ContainsKey(n)).ToList();
            foreach (var m in missing)
            {
                var connectedSegs = r.Segments.Where(s => s.A == m || s.B == m).ToList();
                _output.WriteLine($"Node ({m.X:F1},{m.Y:F1}) [Segs: {connectedSegs.Count}]:");
                foreach (var s in connectedSegs)
                {
                    var other = s.A == m ? s.B : s.A;
                    _output.WriteLine($"  -> other=({other.X:F1},{other.Y:F1}), Axis={s.Axis}, Dims={s.Dimensions.Count}");
                }
            }

            _output.WriteLine("\n=== CONNECTIVITY COMPONENTS (ISLANDS) ===");
            var visited = new System.Collections.Generic.HashSet<Point2>();
            int compIdx = 0;
            foreach (var root in allNodes)
            {
                if (visited.Contains(root)) continue;
                compIdx++;
                var q = new System.Collections.Generic.Queue<Point2>();
                q.Enqueue(root);
                visited.Add(root);
                var compNodes = new System.Collections.Generic.List<Point2> { root };
                while (q.Count > 0)
                {
                    var curr = q.Dequeue();
                    foreach (var s in r.Segments.Where(s => s.A == curr || s.B == curr))
                    {
                        var nxt = s.A == curr ? s.B : s.A;
                        if (!visited.Contains(nxt))
                        {
                            visited.Add(nxt);
                            compNodes.Add(nxt);
                            q.Enqueue(nxt);
                        }
                    }
                }
                _output.WriteLine($"Island #{compIdx}: {compNodes.Count} nodes");
                foreach (var cn in compNodes)
                {
                    _output.WriteLine($"  Node ({cn.X:F1},{cn.Y:F1}) - HasPos={r.Positions.ContainsKey(cn)}");
                }
            }
        }
    }
}
