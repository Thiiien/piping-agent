using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class DetailedBranchInspection
    {
        private readonly ITestOutputHelper _output;

        public DetailedBranchInspection(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Branch_Detail()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf");
            var fullCat = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(pdfPath!, fullCat);

            _output.WriteLine($"Elevation Constraints ({res.Analysis.ElevationConstraints.Count}):");
            foreach (var kv in res.Analysis.ElevationConstraints)
            {
                _output.WriteLine($"  Node {kv.Key} => {kv.Value}");
            }

            _output.WriteLine("\nClosures:");
            foreach (var cl in res.Analysis.Closures)
            {
                _output.WriteLine($"  Anchor ({cl.Anchor.E}, {cl.Anchor.N}, {cl.Anchor.El}) Derived: {cl.Derived} Error: {cl.ErrorMm}");
            }
        }
    }
}
