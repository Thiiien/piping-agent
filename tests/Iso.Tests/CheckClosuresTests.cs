using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class CheckClosuresTests
    {
        private readonly ITestOutputHelper _output;

        public CheckClosuresTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Print_Closures()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf");
            var catalog = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(pdfPath!, catalog);

            _output.WriteLine("=== CLOSURES ===");
            foreach (var c in res.Analysis.Closures)
            {
                var d = c.Derived.HasValue ? $"({c.Derived.Value.X:F1}, {c.Derived.Value.Y:F1}, {c.Derived.Value.Z:F1})" : "null";
                _output.WriteLine($"Anchor ({c.Anchor.E}, {c.Anchor.N}, {c.Anchor.El}) Derived={d} Error={c.ErrorMm}");
            }

            _output.WriteLine("\n=== ISSUES ===");
            foreach (var iss in res.Model.Issues)
            {
                _output.WriteLine($"Issue [{iss.Severity}]: {iss.Message}");
            }
        }
        [Fact]
        public void CheckClosures_250A()
        {
            var dwgPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "3E204-1-250A-SUS-Sheet1.DWG");
            var catalog = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(dwgPath!, catalog);

            _output.WriteLine("=== SEGMENTS IN 250A ===");
            for (int i = 0; i < res.Analysis.Segments.Count; i++)
            {
                var s = res.Analysis.Segments[i];
                var dims = string.Join(",", s.Dimensions.Select(d => d.Value));
                _output.WriteLine($"Seg [{i}]: ({s.A.X:F1},{s.A.Y:F1}) -> ({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Dn={s.Dn}, Dims=[{dims}], Sources=[{string.Join(",", s.Sources)}]");
            }

            _output.WriteLine($"Anchor 0: El={res.Analysis.Anchors[0].El}, Node={res.Analysis.Anchors[0].Node}");
            _output.WriteLine($"Pos at start node: {res.Analysis.Positions[res.Analysis.Anchors[0].Node!.Value]}");

            _output.WriteLine("\n=== RUNS IN 250A ===");
            foreach (var r in res.Model.Runs)
            {
                _output.WriteLine($"Run {r.Id}: Dn={r.Dn}, Elev={r.Elevation.Raw}, EndElev={r.EndElevation}, Conf={r.Prov?.Confidence}");
            }

            _output.WriteLine("\n=== ELEVATION CONSTRAINTS IN 250A ===");
            foreach (var kv in res.Analysis.ElevationConstraints)
            {
                _output.WriteLine($"Elev at ({kv.Key.X:F1},{kv.Key.Y:F1}) = {kv.Value}");
            }

            _output.WriteLine("\n=== NOTES IN 250A ===");
            foreach (var n in res.Analysis.Notes)
            {
                _output.WriteLine($"Note: {n}");
            }

            _output.WriteLine("\n=== DIMENSION 3605 DETAILS ===");
            var page = IsoDxfReader.Read(dwgPath!);
            var dim3605 = page.Entities.FirstOrDefault(e => e.Text == "3605");
            if (dim3605 != null)
            {
                _output.WriteLine($"3605: Center=({dim3605.Center?.X:F1},{dim3605.Center?.Y:F1}), Points={string.Join("; ", dim3605.Points?.Select(p => $"({p.X:F1},{p.Y:F1})") ?? Array.Empty<string>())}");
            }
            foreach (var d in res.Analysis.Segments.SelectMany(s => s.Dimensions).Where(d => d.Value == 3605))
            {
                _output.WriteLine($"IsoDim 3605: TextAt=({d.TextAt.X:F1},{d.TextAt.Y:F1}), LineA={d.LineA}, LineB={d.LineB}");
            }

            _output.WriteLine("\n=== ALL TEXTS IN 250A ===");
            foreach (var t in res.Analysis.Texts)
            {
                _output.WriteLine($"Text: '{t.Text}' at ({t.Center!.Value.X:F1},{t.Center!.Value.Y:F1}) layer={t.Layer}");
            }

            var gaps = res.Extraction.Checks.Where(c => c.Status == "gap").ToList();
            foreach (var g in gaps)
            {
                _output.WriteLine($"GAP: Group={g.Group}, Subject={g.Subject}, Exp={g.Expected}, Found={g.Found}, Note={g.Note}");
            }
            Assert.True(res.Extraction.Complete, "Bản vẽ 250A phải đủ để dựng (Complete = true): " + string.Join("; ", gaps.Select(g => $"{g.Subject}: {g.Found} ({g.Note})")));
            Assert.All(res.Analysis.Closures, c => Assert.True(c.ErrorMm <= 5.0));
        }
    }
}
