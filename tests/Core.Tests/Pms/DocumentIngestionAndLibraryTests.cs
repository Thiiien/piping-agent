using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Hosting;

namespace Core.Tests.Pms;

public class DocumentIngestionAndLibraryTests : IDisposable
{
    private readonly string _tempDir;

    public DocumentIngestionAndLibraryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pa_lib_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
        }
        catch { }
    }

    [Fact]
    public void DocumentImporter_Csv_Converts_Inch_And_Nps_To_Mm_And_Dn_With_Warnings()
    {
        var csvPath = Path.Combine(_tempDir, "flanges-600.csv");
        File.WriteAllText(csvPath, string.Join("\n",
            "Standard,Kind,Type,NPS,Rating,EndConnection,OD(in),tf(in),L(in),BC(in),N,hole(in)",
            "ASME-B16.5,fitting,FLG_WN,4\",600#,RF,10.75,1.5,4.0,8.5,8,1.0"));

        var preview = DocumentImporter.InspectAndPrepare(csvPath);

        Assert.True(preview.Ok, string.Join("; ", preview.Errors));
        Assert.False(preview.RequiresAi);
        Assert.Equal(LibraryKind.Catalog, preview.DetectedKind);
        Assert.False(preview.Verified);
        Assert.Contains(preview.Warnings, w => w.Contains("NPS", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(preview.Warnings, w => w.Contains("inch", StringComparison.OrdinalIgnoreCase));

        var catalog = new PipeCatalog();
        catalog.AddJson(preview.GeneratedJson);
        var flg = catalog.Fitting("ASME-B16.5", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "600#", endConnection: "RF");
        Assert.True(flg.Found);
        Assert.False(flg.Verified);
        Assert.Equal(Math.Round(10.75 * 25.4, 2), flg.Value.Dims["OD"]);
        Assert.Equal(8.0, flg.Value.Dims["N"]); // Bolt count N must not be multiplied by 25.4
    }

    [Fact]
    public void DocumentImporter_Xlsx_Templates_Roundtrip_Offline_For_Catalog_And_Pms()
    {
        var catXlsx = Path.Combine(_tempDir, "sample-catalog.xlsx");
        var pmsXlsx = Path.Combine(_tempDir, "sample-pms.xlsx");
        DocumentImporter.ExportCatalogXlsxTemplate(catXlsx);
        DocumentImporter.ExportPmsXlsxTemplate(pmsXlsx);

        var catPreview = DocumentImporter.InspectAndPrepare(catXlsx);
        Assert.True(catPreview.Ok, string.Join("; ", catPreview.Errors));
        Assert.Equal(LibraryKind.Catalog, catPreview.DetectedKind);
        Assert.Equal(2, catPreview.ItemCount);

        var cat = new PipeCatalog();
        cat.AddJson(catPreview.GeneratedJson);
        var flg600 = cat.Fitting("ASME-B16.5", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "600#");
        Assert.True(flg600.Found);
        Assert.Equal(273.0, flg600.Value.Dims["OD"]);

        var pmsPreview = DocumentImporter.InspectAndPrepare(pmsXlsx);
        Assert.True(pmsPreview.Ok, string.Join("; ", pmsPreview.Errors));
        Assert.Equal(LibraryKind.Pms, pmsPreview.DetectedKind);
        Assert.Equal(2, pmsPreview.ItemCount);

        var pms = new PipingAgent.Core.Pms.PmsLibrary();
        pms.AddJson(pmsPreview.GeneratedJson);
        var res = pms.Resolve("P901", "flange", 100);
        Assert.True(res.Found);
        Assert.Equal("600#", res.Rating);
        Assert.Equal("ASME-B16.5", res.CatalogStandard);
    }

    [Fact]
    public void DocumentImporter_Pdf_Handles_PageRange_ScannedErrors_And_AiJsonValidation()
    {
        var fakePdf = Path.Combine(_tempDir, "vendor-spec.pdf");
        File.WriteAllText(fakePdf, "%PDF-dummy");

        // 1. Scanned PDF (empty/near-empty text) fails clearly
        var scanned = DocumentImporter.InspectAndPrepare(
            fakePdf,
            LibraryKind.Catalog,
            null,
            _ => (true, new[] { "   ", "\n" }, null));
        Assert.False(scanned.Ok);
        Assert.Contains(scanned.Errors, e => e.Contains("scan", StringComparison.OrdinalIgnoreCase));

        // 2. Multi-page PDF with pageRange extracts only requested pages and marks RequiresAi
        var vector = DocumentImporter.InspectAndPrepare(
            fakePdf,
            LibraryKind.Pms,
            "2-3",
            _ => (true, new[] { "Cover page", "SPEC B901 PIPE DN100 SCH40", "FLANGE 300# ASME B16.5", "Appendix" }, null));
        Assert.True(vector.Ok);
        Assert.True(vector.RequiresAi);
        Assert.Contains("[Trang 2]", vector.ExtractedText);
        Assert.Contains("[Trang 3]", vector.ExtractedText);
        Assert.DoesNotContain("Cover page", vector.ExtractedText);
        Assert.DoesNotContain("Appendix", vector.ExtractedText);

        // 3. AI JSON response inside markdown fences is cleaned, forced verified=false, and validated
        var aiJson = "```json\n{\"schemaVersion\":\"1.0\",\"standard\":\"HY-LOK-EXT\",\"units\":\"mm\",\"verified\":true,\"fittings\":[{\"type\":\"UNION\",\"dn\":15,\"dims\":{\"L\":45}}]}\n```";
        var checkedRes = DocumentImporter.ValidateAiExtractedJson(aiJson, fakePdf, LibraryKind.Catalog);
        Assert.True(checkedRes.Ok, string.Join("; ", checkedRes.Errors));
        Assert.False(checkedRes.Verified);
        Assert.Contains("vendor-spec.pdf", checkedRes.GeneratedJson);
    }

    [Fact]
    public void DocumentImporter_Markdown_Parses_Structured_Table_Offline_And_FreeForm_Via_Ai()
    {
        var mdTablePath = Path.Combine(_tempDir, "b165-600.md");
        File.WriteAllText(mdTablePath, string.Join("\n",
            "# Flange Table",
            "| Standard | Type | DN | Rating | EndConnection | OD | tf | L |",
            "| --- | --- | --- | --- | --- | --- | --- | --- |",
            "| ASME-B16.5 | FLG_WN | 100 | 600# | RF | 273 | 38.1 | 102 |"));

        var tablePreview = DocumentImporter.InspectAndPrepare(mdTablePath);
        Assert.True(tablePreview.Ok);
        Assert.False(tablePreview.RequiresAi);
        Assert.Equal(LibraryKind.Catalog, tablePreview.DetectedKind);

        var mdFreePath = Path.Combine(_tempDir, "pms-notes.md");
        File.WriteAllText(mdFreePath, "PIPING MATERIAL SPECIFICATION B901\nService: Steam\nPipe 15-300: ASTM A106-B SCH 80");
        var freePreview = DocumentImporter.InspectAndPrepare(mdFreePath);
        Assert.True(freePreview.Ok);
        Assert.True(freePreview.RequiresAi);
        Assert.Equal(LibraryKind.Pms, freePreview.DetectedKind);
    }

    [Fact]
    public void LibraryLayers_Loads_Both_Catalog_Folders_Supports_Manual_Json_And_Manifest_Toggle()
    {
        var projDir = Path.Combine(_tempDir, "proj");
        var dwgPath = Path.Combine(projDir, "demo.dwg");
        Directory.CreateDirectory(projDir);
        File.WriteAllText(dwgPath, "");

        // 1. Chép tay 1 file vào thư mục 'catalog' (số ít) cạnh DWG không cần manifest -> vẫn tự nạp
        var singularCatDir = Path.Combine(projDir, "catalog");
        Directory.CreateDirectory(singularCatDir);
        File.WriteAllText(Path.Combine(singularCatDir, "manual-std.json"), @"{
          ""schemaVersion"": ""1.0"",
          ""standard"": ""MANUAL-STD"",
          ""units"": ""mm"",
          ""verified"": false,
          ""fittings"": [{ ""type"": ""FLG_WN"", ""dn"": 100, ""rating"": ""600#"", ""dims"": { ""OD"": 275 } }]
        }");

        var cat1 = LibraryLayers.LoadCatalog(AppContext.BaseDirectory, dwgPath);
        Assert.True(cat1.HasStandard("MANUAL-STD"));
        Assert.Equal(275.0, cat1.Fitting("MANUAL-STD", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "600#").Value.Dims["OD"]);

        // 2. Lưu qua SaveLibraryFile (lưu vào 'catalogs' + ghi manifest), kiểm tra liệt kê, tắt và bật lại
        var savedJson = @"{
          ""schemaVersion"": ""1.0"",
          ""standard"": ""SAVED-STD"",
          ""units"": ""mm"",
          ""verified"": false,
          ""fittings"": [{ ""type"": ""CAP"", ""dn"": 100, ""dims"": { ""E"": 38 } }]
        }";
        var savedPath = LibraryLayers.SaveLibraryFile(LibraryLayerScope.Project, LibraryKind.Catalog, "saved-std.json", savedJson, "src.csv", false, null, dwgPath);
        Assert.True(File.Exists(savedPath));

        var entries = LibraryLayers.ListEntries(AppContext.BaseDirectory, dwgPath);
        Assert.Contains(entries, e => e.Scope == LibraryLayerScope.Project && e.FileName == "manual-std.json" && e.Enabled);
        Assert.Contains(entries, e => e.Scope == LibraryLayerScope.Project && e.FileName == "saved-std.json" && e.Enabled && e.SourceDocument == "src.csv");

        Assert.True(LibraryLayers.LoadCatalog(AppContext.BaseDirectory, dwgPath).HasStandard("SAVED-STD"));

        // Tắt entry qua manifest -> không còn nạp vào Catalog
        LibraryLayers.SetEntryEnabled(LibraryLayerScope.Project, LibraryKind.Catalog, savedPath, false, dwgPath);
        Assert.False(LibraryLayers.LoadCatalog(AppContext.BaseDirectory, dwgPath).HasStandard("SAVED-STD"));

        // Bật lại -> nạp bình thường
        LibraryLayers.SetEntryEnabled(LibraryLayerScope.Project, LibraryKind.Catalog, savedPath, true, dwgPath);
        Assert.True(LibraryLayers.LoadCatalog(AppContext.BaseDirectory, dwgPath).HasStandard("SAVED-STD"));

        // Gỡ file người dùng -> mất file và hết nạp; xóa tầng Default phải ném lỗi
        Assert.True(LibraryLayers.RemoveUserFile(LibraryLayerScope.Project, LibraryKind.Catalog, savedPath, dwgPath));
        Assert.False(File.Exists(savedPath));
        Assert.Throws<InvalidOperationException>(() =>
            LibraryLayers.RemoveUserFile(LibraryLayerScope.Default, LibraryKind.Catalog, Path.Combine(AppContext.BaseDirectory, "catalog", "asme-b16.5.json")));
    }
}
