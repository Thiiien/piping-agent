using System.IO.Compression;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Pid;
using PipingAgent.Core.Pms;
using PipingAgent.Hosting;
using UglyToad.PdfPig;

namespace Core.Tests.Pid;

public class PidMtoAndExportTests
{
    [Fact]
    public void ParseAiResponse_Deduplicate_Normalize_And_AggregateSummary_WorkEndToEnd()
    {
        var tile1Json = """
            ```json
            {
              "items": [
                { "category": "Valve", "type": "Gate Valve", "tag": "HV-001", "size": "", "line_number": "2\"-N2-J041", "quantity": 1, "scope_status": "InScope", "confidence": 0.91, "norm_x": 0.90, "norm_y": 0.50, "notes": "" },
                { "category": "Valve", "type": "Gate Valve", "tag": "HV-999", "size": "2\"", "quantity": 1, "scope_status": "InScope", "notes": "DELETED per Rev 005" },
                { "category": "InlineComponent", "type": "SPEC_BREAK", "tag": "SB-1", "quantity": 1 },
                { "category": "Instrument", "type": "Pressure Transmitter", "tag": "PT-101", "size": "3/4\"", "line_number": "3/4\"-N2-J041", "quantity": 1, "scope_status": "ByOthers", "confidence": 0.88, "norm_x": 0.20, "norm_y": 0.30, "notes": "5-WAY MANIFOLD" }
              ]
            }
            ```
            """;

        // Ô lưới chồng lấn thấy lại cùng HV-001 ở góc trái (tương ứng x toàn trang ~0.49)
        var tile2Json = """
            {
              "items": [
                { "category": "Valve", "type": "valve_gate", "tag": "HV-001", "size": "2\"", "piping_spec": "J041", "quantity": 1, "scope_status": "InScope", "confidence": 0.95, "norm_x": 0.10, "norm_y": 0.50 },
                { "category": "InlineComponent", "type": "Y Strainer", "tag": "", "size": "2\"", "line_number": "2\"-N2-J041", "quantity": 1, "scope_status": "Hold", "confidence": 0.72, "norm_x": 0.60, "norm_y": 0.40, "notes": "TYP." }
              ]
            }
            """;

        var parsed = new List<PidExtractedItem>();
        parsed.AddRange(PidMtoEngine.ParseAiResponse(tile1Json, "P&ID.pdf", 4, 0.0, 0.0, 0.56, 0.56));
        parsed.AddRange(PidMtoEngine.ParseAiResponse(tile2Json, "P&ID.pdf", 4, 0.44, 0.0, 1.0, 0.56));

        var deduped = PidMtoEngine.DeduplicateTileItems(parsed);
        Assert.Equal(3, deduped.Count); // DELETED và SPEC_BREAK bị loại, HV-001 được gộp 1 lần

        var pms = LibraryLayers.LoadPms(AppContext.BaseDirectory);
        PidMtoEngine.NormalizeAndEnrich(deduped, new PipeCatalog(), pms);

        var gate = Assert.Single(deduped, x => x.Tag == "HV-001");
        Assert.Equal("valve_gate", gate.Type);
        Assert.Equal(50, gate.Dn);
        Assert.Equal("J041", gate.PipingSpec);
        Assert.Equal("JIS10K", gate.Rating);

        var summaryAll = PidMtoEngine.AggregateSummary(deduped, includeByOthers: true, includeHold: true);
        Assert.Equal(3, summaryAll.Count);
        Assert.Equal(3, summaryAll.Sum(s => s.TotalQuantity));

        var summaryInScopeOnly = PidMtoEngine.AggregateSummary(deduped, includeByOthers: false, includeHold: false);
        Assert.Single(summaryInScopeOnly);
        Assert.Equal("HV-001", summaryInScopeOnly[0].TagsPreview);
    }

    [Fact]
    public void ExportXlsx_ExportPdf_And_SessionRoundtrip_ProduceValidReadableFiles()
    {
        var session = new PidScanSession
        {
            ProjectTitle = "Nitrogen Package MTO",
            SourceFiles = new List<string> { @"C:\tmp\P&ID.pdf" },
            Mode = PidScanMode.HighAccuracyTiles,
            VisionModelUsed = "test-vision",
            Items = new List<PidExtractedItem>
            {
                new() { Category = PidItemCategory.Valve, Type = "valve_gate", Tag = "HV-101", SizeText = "2\"", Dn = 50, PipingSpec = "J041", Rating = "JIS10K", EndConnection = "RF", Quantity = 2, PageNumber = 4, SourceFile = "P&ID.pdf", Notes = "Cửa nạp" },
                new() { Category = PidItemCategory.Instrument, Type = "instrument_transmitter", Tag = "PT-101", SizeText = "3/4\"", Dn = 20, PipingSpec = "J041", Rating = "150#", Quantity = 1, ScopeStatus = PidScopeStatus.ByOthers, PageNumber = 5, SourceFile = "P&ID.pdf", Notes = "5-WAY MANIFOLD" },
            },
        };
        var summary = PidMtoEngine.AggregateSummary(session.Items);

        var dir = Path.Combine(Path.GetTempPath(), "PidExportTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var xlsxPath = Path.Combine(dir, "mto.xlsx");
            var pdfPath = Path.Combine(dir, "mto.pdf");
            var jsonPath = Path.Combine(dir, "session.pid-mto.json");

            PidReportExporter.ExportXlsx(session, summary, session.Items, xlsxPath);
            PidReportExporter.ExportPdf(session, summary, session.Items, pdfPath);
            PidReportExporter.SaveSession(session, jsonPath);

            Assert.True(File.Exists(xlsxPath));
            using (var zip = ZipFile.OpenRead(xlsxPath))
            {
                Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
                Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));
                using var sr = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open());
                var wbXml = sr.ReadToEnd();
                Assert.Contains("TongHop_MTO", wbXml);
                Assert.Contains("ChiTiet_ThietBi", wbXml);
            }

            Assert.True(File.Exists(pdfPath));
            using (var pdf = PdfDocument.Open(pdfPath))
            {
                Assert.True(pdf.NumberOfPages >= 1);
                var p1 = pdf.GetPage(1).Text;
                Assert.Contains("MTO", p1);
                Assert.Contains("valve_gate", p1);
                Assert.Contains("HV-101", p1);
            }

            var reloaded = PidReportExporter.LoadSession(jsonPath);
            Assert.Equal("Nitrogen Package MTO", reloaded.ProjectTitle);
            Assert.Equal(2, reloaded.Items.Count);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void InspectSourceFile_OnSamplePidPdf_TriagesCoverRevisionLegendAndDiagrams()
    {
        var pidPath = FindSamplePid();
        if (pidPath == null) return;

        var plans = PidPdfService.InspectSourceFile(pidPath);
        Assert.Equal(11, plans.Count);
        Assert.Equal(PidDocumentCategory.Cover, plans[0].Category);
        Assert.False(plans[0].Selected);
        Assert.Equal(PidDocumentCategory.RevisionLog, plans[1].Category);
        Assert.False(plans[1].Selected);
        Assert.Equal(PidDocumentCategory.Legend, plans[2].Category);
        Assert.False(plans[2].Selected);

        for (var i = 3; i < 11; i++)
        {
            Assert.Equal(PidDocumentCategory.Diagram, plans[i].Category);
            Assert.True(plans[i].Selected);
        }
    }

    private static string? FindSamplePid()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var cand = Path.Combine(dir.FullName, "docs", "dataTemplate", "P&ID.pdf");
            if (File.Exists(cand)) return cand;
            dir = dir.Parent;
        }
        return null;
    }
}
