using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class DebugBomLines
    {
        private readonly ITestOutputHelper _output;

        public DebugBomLines(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Debug_Lines()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text).ToList();
            var left = p.Width * 0.66;
            var words = texts.Where(t => t.Center.HasValue && t.Center.Value.X > left && !string.IsNullOrWhiteSpace(t.Text)).ToList();
            var header = words.FirstOrDefault(w => w.Text!.IndexOf("DESCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0 || w.Text.IndexOf("DISCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0);
            var sizeHeader = words.FirstOrDefault(w => w.Text!.StartsWith("SIZE", StringComparison.OrdinalIgnoreCase) || w.Text == "ND");
            var headerY = header!.Center!.Value.Y;
            var height = header.TextHeight ?? 6;

            var floor = words.Where(w => w.Center!.Value.Y < headerY - 5 && Regex.IsMatch(w.Text!, "^(PIECE|CUT PIPE|CUT PIECE|LENGTH|SPOOL|WELD)", RegexOptions.IgnoreCase))
                .Select(w => w.Center!.Value.Y).DefaultIfEmpty(double.NegativeInfinity).Max();

            _output.WriteLine($"headerY={headerY:0.0}, floor={floor:0.0}");

            var lines = words.Where(w => w.Center!.Value.Y < headerY - height * 0.5 && (double.IsNegativeInfinity(floor) || w.Center.Value.Y > floor + height * 0.5))
                .GroupBy(w => Math.Round(w.Center!.Value.Y / 3)).OrderByDescending(g => g.Key);

            foreach (var l in lines)
            {
                var ws = l.OrderBy(w => w.Center!.Value.X).ToList();
                var txts = string.Join(" | ", ws.Select(w => $"'{w.Text}' at X={w.Center!.Value.X:0.0},Y={w.Center.Value.Y:0.0}"));
                _output.WriteLine($"Line Y~{l.Key * 3:0.0}: {txts}");
            }
        }
    }
}
