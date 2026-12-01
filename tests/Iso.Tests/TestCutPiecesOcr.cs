using System;
using System.IO;
using System.Linq;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class TestCutPiecesOcr
    {
        private readonly ITestOutputHelper _output;

        public TestCutPiecesOcr(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Test_Read_Cut_Pieces()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            var cutPieces = IsoBom.ReadCutPieces(page.Entities);
            _output.WriteLine($"Read {cutPieces.Count} cut pieces:");
            foreach (var cp in cutPieces)
            {
                _output.WriteLine($"  CutPiece #{cp.No}: DN={cp.Dn}, Len={cp.Length}");
            }
        }
    }
}
