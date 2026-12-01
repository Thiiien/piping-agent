using System.Collections.Generic;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Iso;
using Xunit;

namespace Iso.Tests
{
    public class IsoStitcherTests
    {
        [Theory]
        [InlineData("LIN-25A-1147-01.pdf", "LIN-25A-1147", 1)]
        [InlineData("LIN-25A-1147-02.pdf", "LIN-25A-1147", 2)]
        [InlineData("3E204-1-250A-SUS-Sheet1.DWG", "3E204-1-250A-SUS", 1)]
        [InlineData("P-101_sh03.dxf", "P-101", 3)]
        [InlineData("LINE-50A.dwg", "LINE-50A", 1)]
        public void Extraction_ParsesLineTagAndSheetNumber(string filename, string expectedLine, int expectedSheet)
        {
            var line = IsoStitcher.ExtractLineTag(filename);
            var sheet = IsoStitcher.ExtractSheetNumber(filename);

            Assert.Equal(expectedLine, line);
            Assert.Equal(expectedSheet, sheet);
        }

        [Fact]
        public void StitchContinuous_AlignsConsecutiveSheets()
        {
            // Model 1: runs from (0, 0, 1000) to (5000, 0, 1000)
            var m1 = new PipingModel
            {
                Lines = new List<Line> { new Line { Id = "l1", Tag = "TEST-LINE" } },
                Runs = new List<Run>
                {
                    new Run
                    {
                        Id = "r1",
                        LineId = "l1",
                        Dn = 50,
                        Elevation = new Elevation { Raw = 1000, Centerline = 1000 },
                        PlanPoints = new List<Point2> { new Point2(0, 0), new Point2(5000, 0) }
                    }
                }
            };

            // Model 2: relative coords from (0, 0, 1000) to (0, 3000, 1000)
            var m2 = new PipingModel
            {
                Lines = new List<Line> { new Line { Id = "l1", Tag = "TEST-LINE" } },
                Runs = new List<Run>
                {
                    new Run
                    {
                        Id = "r1",
                        LineId = "l1",
                        Dn = 50,
                        Elevation = new Elevation { Raw = 1000, Centerline = 1000 },
                        PlanPoints = new List<Point2> { new Point2(0, 0), new Point2(0, 3000) }
                    }
                }
            };

            var targets = new List<StitchTarget>
            {
                new StitchTarget { FilePath = "TEST-LINE-01.pdf", SheetName = "Sheet 1", SheetNumber = 1, Model = m1 },
                new StitchTarget { FilePath = "TEST-LINE-02.pdf", SheetName = "Sheet 2", SheetNumber = 2, Model = m2 }
            };

            var stitched = IsoStitcher.StitchContinuous(targets, catalog: null);

            Assert.NotNull(stitched);
            // S1 Run: (0, 0) -> (5000, 0)
            // S2 Run should be shifted by (5000, 0, 0): (5000, 0) -> (5000, 3000)
            var s2Run = stitched.Runs.Find(r => r.Id.StartsWith("s2-"));
            Assert.NotNull(s2Run);
            Assert.Equal(5000, s2Run.PlanPoints[0].X);
            Assert.Equal(0, s2Run.PlanPoints[0].Y);
            Assert.Equal(5000, s2Run.PlanPoints[1].X);
            Assert.Equal(3000, s2Run.PlanPoints[1].Y);

            // Graph should have connected them at (5000, 0, 1000)
            var junctionNode = stitched.Nodes.Find(n => Math.Abs(n.Position.X - 5000) < 1 && Math.Abs(n.Position.Y) < 1);
            Assert.NotNull(junctionNode);
            Assert.Equal(NodeKind.Elbow, junctionNode.Kind);
        }
    }
}
