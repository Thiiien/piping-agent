using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;

namespace Iso.Tests;

public class IsoPipelineTests
{
    public static PipeCatalog? LoadCatalog()
    {
        var catalogDir = Path.Combine(AppContext.BaseDirectory, "catalog");
        return Directory.Exists(catalogDir) ? CatalogFiles.LoadDirectory(catalogDir) : null;
    }

    [Fact]
    public void Pipeline_RunsOnVectorPdf_335PA286()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "335-PA-286.pdf");
        Assert.True(pdfPath != null, "335-PA-286.pdf should exist.");

        var catalog = LoadCatalog();
        var result = IsoPipeline.Run(pdfPath!, catalog);

        Assert.NotNull(result);
        Assert.False(result.IsDwg);
        Assert.Contains("335-PA-286", result.Analysis.LineTag);
        Assert.Equal(350, result.Analysis.Dn);
        Assert.NotEmpty(result.Analysis.Anchors);
        Assert.NotEmpty(result.Analysis.Segments);
        Assert.NotEmpty(result.Model.Segments);
        Assert.NotEmpty(result.Model.Components);
        Assert.NotEmpty(result.Model.Nodes);

        // Kiểm tra khép kín: mọi neo và cao độ khép kín dưới 5mm
        var closureChecks = result.Extraction.Checks.Where(c => c.Group == "Khép kín").ToList();
        Assert.NotEmpty(closureChecks);
        var fails = closureChecks.Where(c => c.Status != "ok").Select(c => $"{c.Subject}: Status={c.Status}, Exp={c.Expected}, Found={c.Found}").ToList();
        Assert.True(fails.Count == 0, string.Join("; ", fails));
    }

    [Fact]
    public void Pipeline_RunsOnIsogenDwg_250ASheet1()
    {
        var dwgPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "3E204-1-250A-SUS-Sheet1.DWG");
        Assert.True(dwgPath != null, "3E204-1-250A-SUS-Sheet1.DWG should exist.");

        var catalog = LoadCatalog();
        var result = IsoPipeline.Run(dwgPath!, catalog);

        Assert.NotNull(result);
        Assert.True(result.IsDwg);
        Assert.True(result.Isogen);
        Assert.Equal("3E204-1-250A-SUS", result.Analysis.LineTag);
        Assert.Equal(250, result.Analysis.Dn);
        Assert.True(result.Extraction.Complete, "Bản vẽ 250A phải đủ để dựng (Complete = true).");
        Assert.NotEmpty(result.Analysis.Bom);

        // Có các linh kiện: co, mặt bích, van bướm, côn thu
        Assert.Contains(result.Model.Components, c => c.Type == "valve_butterfly" && c.Dn == 250);
        Assert.Contains(result.Model.Components, c => c.Type == "reducer" && c.Dn == 350);
        Assert.Contains(result.Model.Components, c => c.Type == "flange");
    }

    [Fact]
    public void Pipeline_RunsOnIsogenDwg_350ASheet1_WithSkewedOffset()
    {
        var dwgPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "3E204-1-350A-SUS_02-Sheet1.DWG");
        Assert.True(dwgPath != null, "3E204-1-350A-SUS_02-Sheet1.DWG should exist.");

        var catalog = LoadCatalog();
        var result = IsoPipeline.Run(dwgPath!, catalog);

        Assert.NotNull(result);
        Assert.True(result.IsDwg);
        Assert.True(result.Isogen);
        Assert.Equal("3E204-1-350A-SUS_02", result.Analysis.LineTag);
        Assert.Equal(350, result.Analysis.Dn);
        var gaps350 = result.Extraction.Checks.Where(c => c.Status == "gap").ToList();
        Assert.True(result.Extraction.Complete, "Bản vẽ 350A phải đủ để dựng (Complete = true): " + string.Join("; ", gaps350.Select(g => $"{g.Subject}: {g.Found} ({g.Note})")));

        // Đoạn lệch 45 độ: có đoạn ống 761mm (lệch ngang 538mm x 538mm)
        Assert.Contains(result.Model.Segments, s => Math.Abs(s.Length - 761) < 2);
        // Có co 45 độ trong BOM
        Assert.Contains(result.Analysis.Bom, b => b.Type == "elbow" && b.Description.Contains("45 DEG"));

        // Van bướm có hướng xoay tay van WEST theo ghi chú ORIENT HANDLE WEST
        var valve = result.Model.Components.FirstOrDefault(c => c.Type == "valve_butterfly");
        Assert.NotNull(valve);
        Assert.NotNull(valve!.Attributes);
        Assert.True(valve.Attributes.ContainsKey("handle_orient"));
        Assert.Equal("WEST", valve.Attributes["handle_orient"].Value);
        Assert.Equal("-1,0,0", valve.Attributes["branch"].Value);
    }

    [Fact]
    public void QuickScan_ExtractsLineTagElevationsAndBomSummary()
    {
        var vecPdf = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "335-PA-286.pdf");
        Assert.True(vecPdf != null, "Vector PDF 335-PA-286.pdf must exist.");
        var vecSummary = IsoPipeline.QuickScan(vecPdf!);
        Assert.Contains("335-PA-286", vecSummary.Summary);
        Assert.True(vecSummary.BomCount > 0, $"Expected BOM count > 0, got {vecSummary.BomCount}");

        var shxPdf = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH2-Model.pdf");
        Assert.True(shxPdf != null, "Sample SHX PDF must exist.");
        var shxSummary = IsoPipeline.QuickScan(shxPdf!);
        Assert.Contains("T-AIR-001", shxSummary.LineTag);
        Assert.Equal(2, shxSummary.SheetNumber);

        var ghePdf = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-001-S6G3-N(Cont.1)_SH3-Model.pdf");
        Assert.True(ghePdf != null, "Sample GHe-001 SH3 PDF must exist.");
        var gheSummary = IsoPipeline.QuickScan(ghePdf!);
        Assert.Contains("GHe-001", gheSummary.LineTag, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GHE-007", gheSummary.LineTag, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, gheSummary.SheetNumber);
    }

    [Fact]
    public void SanitizeFileName_ReplacesInvalidWindowsChars_WithoutThrowing()
    {
        Assert.Equal("1_-GHE-007-S1B1-N(VENT)-3D", IsoStitcher.SanitizeFileName("1\"-GHE-007-S1B1-N(VENT)-3D"));
        Assert.Equal("1_2_T-GHe-001-S6G3-N(Cont.1)-3D", IsoStitcher.SanitizeFileName("1/2\"T-GHe-001-S6G3-N(Cont.1)-3D"));
        Assert.Equal("Piping-3D", IsoStitcher.SanitizeFileName("   \"/:*?<>|   "));
    }

    [Fact]
    public void Pipeline_RunsOnContainer1_GHe001_SH5_WithHorizontalCutbackAndTerminalReducer()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-001-S6G3-N(Cont.1)_SH5-Model.pdf");
        Assert.NotNull(pdfPath);

        var catalog = LoadCatalog();
        var profile = IsoPipeline.DefaultProfile();
        var result = IsoPipeline.Run(pdfPath!, catalog, profile, readBomAndCutList: true);

        Assert.Equal("1/2\"T-GHe-001-S6G3-N(Cont.1)", result.Analysis.LineTag);
        Assert.Equal(15, result.Analysis.Dn);
        Assert.Equal(3, result.Analysis.Bom.Count);
        Assert.Contains(result.Analysis.Bom, b => b.Type == "reducer" && b.Dn == 15 && b.Dn2 == 8);

        Assert.Equal(4, result.Model.Segments.Count);
        Assert.All(result.Model.Segments, s =>
        {
            Assert.Equal(15, s.Dn);
            Assert.Equal(12.7, s.Od, 1);
        });
        Assert.Contains(result.Model.Segments, s => Math.Abs(s.Length - 81.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => Math.Abs(s.Length - 129.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => Math.Abs(s.Length - 544.0) <= 1.0);
        Assert.Contains(result.Analysis.Closures, c => c.Reached && c.ErrorMm <= 5.0);

        var plan = PipingAgent.Core.Build.BuildPlan.FromModel(result.Model, new PipingAgent.Core.Build.BuildOptions());
        PipingAgent.Core.Build.BuildPlanExtras.AddExtras(plan, result.Model, new PipingAgent.Core.Build.BuildOptions(), null, profile.Tolerances.DefaultSectionSize, catalog, profile.FittingStandard ?? "ASME-B16.5");

        Assert.Equal(3, plan.Pipes.Count);
        Assert.Equal(3, plan.Elbows.Count);
        Assert.Contains(plan.Elbows, e => Math.Abs(e.AngleDeg - 32.4) <= 1.0 && Math.Abs(e.Radius - 45.0) <= 0.5);
        Assert.DoesNotContain(plan.Elbows, e => e.AngleDeg > 100.0);
        Assert.Contains(plan.Components, c => c.Type == "reducer" && c.Dn == 15 && c.Axis.X > 0.9);
    }

    [Fact]
    public void Pipeline_RunsOnContainer1_Gn2005_SH3_WithMultiDnBranchesAnglePsvAndOlets()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "2_-GN2-005-S3B1-N-1_SH3-Model.pdf");
        Assert.NotNull(pdfPath);

        var catalog = LoadCatalog();
        var profile = IsoPipeline.DefaultProfile();
        var result = IsoPipeline.Run(pdfPath!, catalog, profile, readBomAndCutList: true);

        Assert.Equal("2\"-GN2-005-S3B1-N", result.Analysis.LineTag);
        Assert.Equal(50, result.Analysis.Dn);
        Assert.Equal(13, result.Analysis.Bom.Count);
        Assert.Equal(3, result.Analysis.CutPieces.Count);

        var dns = result.Model.Segments.Select(s => s.Dn).Distinct().OrderBy(d => d).ToArray();
        Assert.Equal(new[] { 8, 15, 20, 50 }, dns);
        Assert.Contains(result.Model.Segments, s => s.Dn == 8 && Math.Abs(s.Length - 93.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 8 && Math.Abs(s.Length - 73.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 8 && Math.Abs(s.Length - 121.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 8 && Math.Abs(s.Length - 147.0) <= 1.0);
        var headerRuns = result.Model.Segments.Where(s => s.Dn == 50 && s.Length > 100.0).ToList();
        Assert.Equal(3, headerRuns.Count);
        Assert.Equal(538.0, headerRuns.Sum(s => s.Length), 1);
        Assert.Contains(result.Model.Segments, s => s.Dn == 50 && Math.Abs(s.Length - 76.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 15 && Math.Abs(s.Length - 252.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 20 && Math.Abs(s.Length - 46.0) <= 1.0);
        Assert.Contains(result.Analysis.Closures, c => c.Reached && c.Anchor.E == 3023 && (c.ErrorMm ?? 999) <= 1.0);

        var plan = PipingAgent.Core.Build.BuildPlan.FromModel(result.Model, new PipingAgent.Core.Build.BuildOptions());
        PipingAgent.Core.Build.BuildPlanExtras.AddExtras(plan, result.Model, new PipingAgent.Core.Build.BuildOptions(), null, profile.Tolerances.DefaultSectionSize, catalog, profile.FittingStandard ?? "ASME-B16.5");
        PipingAgent.Core.Build.BuildPorts.Compute(plan);

        Assert.Equal(8, plan.Pipes.Count);
        Assert.Single(plan.Components, c => c.Type == "flange" && c.Dn == 50);
        Assert.Equal(2, plan.Components.Count(c => c.Type == "olet" && c.Dn == 50));
        Assert.Contains(plan.Components, c => c.Type == "instrument" && c.Dn == 8);
        var psv = Assert.Single(plan.Components, c => c.Type == "valve_relief" && c.Subtype == "angle");
        Assert.Equal(2, psv.Ports.Count);
    }

    [Fact]
    public void Pipeline_RunsOnContainer1_Gn2040_WithMainAnchorLockedAgainstSmallBoreTaps()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "10_-GN2-040-S6A3-N-Model.pdf");
        Assert.NotNull(pdfPath);

        var catalog = LoadCatalog();
        var profile = IsoPipeline.DefaultProfile();
        var result = IsoPipeline.Run(pdfPath!, catalog, profile, readBomAndCutList: true);

        Assert.Equal("10\"-GN2-040-S6A3-N", result.Analysis.LineTag);
        Assert.Equal(250, result.Analysis.Dn);
        var seg = Assert.Single(result.Model.Segments);
        Assert.Equal(250, seg.Dn);
        Assert.InRange(seg.Length, 916.0, 918.0);
        Assert.All(result.Analysis.Closures.Where(c => c.Anchor.HasPlan && c.Reached), c => Assert.True((c.ErrorMm ?? 0) <= 5.0));
    }

    [Fact]
    public void Pipeline_RunsOnIsogen_Lin100A_WithWideBomAndDualElevationClosures()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-100A-1039-01.pdf");
        Assert.NotNull(pdfPath);

        var catalog = LoadCatalog();
        var profile = IsoPipeline.DefaultProfile();
        var result = IsoPipeline.Run(pdfPath!, catalog, profile, readBomAndCutList: true);

        Assert.Equal("LIN-100A-1039-S1-CV", result.Analysis.LineTag);
        Assert.Equal(100, result.Analysis.Dn);
        Assert.Equal(2, result.Analysis.Bom.Count);
        Assert.Equal(3, result.Analysis.CutPieces.Count);
        Assert.Contains(result.Model.Segments, s => s.Dn == 100 && Math.Abs(s.Length - 1711.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 100 && Math.Abs(s.Length - 2277.0) <= 1.0);
        Assert.Contains(result.Analysis.Closures, c => c.Reached && c.Anchor.HasPlan && (c.ErrorMm ?? 999) <= 1.0);
    }

    [Fact]
    public void Pipeline_RunsOnIsogen_Lin150A_WithEccentricReducerOffsetsAndLiveAutoOcr()
    {
        var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
        Assert.NotNull(pdfPath);

        var catalog = LoadCatalog();
        var profile = IsoPipeline.DefaultProfile();
        var result = IsoPipeline.Run(pdfPath!, catalog, profile, readBomAndCutList: true);

        Assert.Equal("LIN-150A-1123-S2-CV", result.Analysis.LineTag);
        Assert.Equal(200, result.Analysis.Dn);
        Assert.Equal(18, result.Analysis.Bom.Count);
        Assert.Equal(13, result.Analysis.CutPieces.Count);

        Assert.Contains(result.Model.Segments, s => s.Dn == 200 && Math.Abs(s.Length - 8987.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 150 && Math.Abs(s.Length - 168.0) <= 1.0);
        Assert.Contains(result.Model.Segments, s => s.Dn == 50 && Math.Abs(s.Length - 230.0) <= 1.0);
        Assert.Contains(result.Model.Components, c => c.Type == "reducer_eccentric" && c.Dn == 200 && c.Attributes != null && c.Attributes.TryGetValue("offset", out var off) && off.Value == "52");
        Assert.Contains(result.Model.Components, c => c.Type == "reducer_eccentric" && c.Dn == 100 && c.Attributes != null && c.Attributes.TryGetValue("offset", out var off) && off.Value == "27");

        Assert.All(result.Analysis.Closures.Where(c => c.Anchor.HasPlan), c =>
        {
            Assert.True(c.Reached);
            Assert.True((c.ErrorMm ?? 999) <= 1.0);
        });

        var plan = PipingAgent.Core.Build.BuildPlan.FromModel(result.Model, new PipingAgent.Core.Build.BuildOptions());
        PipingAgent.Core.Build.BuildPlanExtras.AddExtras(plan, result.Model, new PipingAgent.Core.Build.BuildOptions(), null, profile.Tolerances.DefaultSectionSize, catalog, profile.FittingStandard ?? "ASME-B16.5");
        PipingAgent.Core.Build.BuildPorts.Compute(plan);
        PipingAgent.Core.Build.BuildPorts.Connect(plan);

        Assert.Equal(3, plan.Tees.Count);
        Assert.True(plan.Elbows.Count >= 10);
        Assert.Equal(2, plan.Components.Count(c => c.Type == "reducer_eccentric"));
    }

    [Fact]
    public void Pipeline_On250AAnd350ADwg_BuildsStackedBlindFlange_AndDoesNotMisclassifyPipeSupportsAsReliefValves()
    {
        var catalog = LoadCatalog();
        var profile = IsoPipeline.DefaultProfile();

        var dwg250 = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "3E204-1-250A-SUS-Sheet1.DWG");
        var dwg350 = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "3E204-1-350A-SUS_02-Sheet1.DWG");
        Assert.NotNull(dwg250);
        Assert.NotNull(dwg350);

        var res250 = IsoPipeline.Run(dwg250!, catalog, profile, readBomAndCutList: true);
        Assert.DoesNotContain(res250.Model.Components, c => c.Type == "valve_relief");

        var plan250 = PipingAgent.Core.Build.BuildPlan.FromModel(res250.Model, new PipingAgent.Core.Build.BuildOptions());
        PipingAgent.Core.Build.BuildPlanExtras.AddExtras(plan250, res250.Model, new PipingAgent.Core.Build.BuildOptions(), null, profile.Tolerances.DefaultSectionSize, catalog, profile.FittingStandard ?? "ASME-B16.5");
        PipingAgent.Core.Build.BuildPorts.Compute(plan250);
        PipingAgent.Core.Build.BuildPorts.Connect(plan250);

        var blind250 = Assert.Single(plan250.Components, c => c.Type == "flange_blind" && c.Dn == 25);
        Assert.DoesNotContain(plan250.Skipped, s => s.Contains(blind250.IrId, StringComparison.Ordinal));
        Assert.True(blind250.Ports.Single().Connected);

        var res350 = IsoPipeline.Run(dwg350!, catalog, profile, readBomAndCutList: true);
        Assert.DoesNotContain(res350.Model.Components, c => c.Type == "valve_relief");
    }

    [Fact]
    public void Bom_Classify_ProtectsSupportSpringFromValveTags_AndSupportsExtendedKeywords()
    {
        static PipingAgent.Core.Source.SourceEntity TextAt(string txt, double x, double y) => new()
        {
            Kind = PipingAgent.Core.Source.SourceKind.Text,
            Text = txt,
            Center = new PipingAgent.Core.Geometry.Point3(x, y, 0),
        };

        var texts = new List<PipingAgent.Core.Source.SourceEntity>
        {
            TextAt("BILL OF MATERIALS", 820, 760),
            TextAt("ITEM", 740, 740),
            TextAt("SIZE", 800, 740),
            TextAt("DESCRIPTION", 900, 740),
            TextAt("1", 740, 720), TextAt("14\"", 800, 720), TextAt("STD-411 XV Base Spring", 900, 720),
            TextAt("2", 740, 700), TextAt("4\"", 800, 700), TextAt("ORIFICE PLATE 150#", 900, 700),
            TextAt("3", 740, 680), TextAt("4\"", 800, 680), TextAt("FIG.8 SPADE 150#", 900, 680),
            TextAt("4", 740, 660), TextAt("2\"", 800, 660), TextAt("TAPERED SLEEVE", 900, 660),
            TextAt("5", 740, 640), TextAt("3/4\"", 800, 640), TextAt("THERMOWELL FLANGED", 900, 640),
            TextAt("6", 740, 620), TextAt("1\"", 800, 620), TextAt("STEAM TRAP TD42", 900, 620),
            TextAt("7", 740, 600), TextAt("1/2\"", 800, 600), TextAt("NEEDLE SS316", 900, 600),
        };

        var rows = IsoBom.ReadRows(texts, 1000.0);
        Assert.Equal("support", rows.First(r => r.Item == 1).Type);
        Assert.Equal("spectacle_blind", rows.First(r => r.Item == 2).Type);
        Assert.Equal("spectacle_blind", rows.First(r => r.Item == 3).Type);
        Assert.NotEqual("reducer", rows.First(r => r.Item == 4).Type);
        Assert.Equal("instrument", rows.First(r => r.Item == 5).Type);
        Assert.Equal("valve", rows.First(r => r.Item == 6).Type);
        Assert.Equal("valve", rows.First(r => r.Item == 7).Type);
    }
}
