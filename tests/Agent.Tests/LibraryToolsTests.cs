using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PipingAgent.Hosting;
using PipingAgent.Tools;
using PipingAgent.UI;
using Xunit;

namespace Agent.Tests;

public class LibraryToolsTests : IDisposable
{
    private readonly string _tempDir;

    public LibraryToolsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pa_libtool_tests_" + Guid.NewGuid().ToString("N"));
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
    public void LibraryTools_Registers_StrictSchema_And_Lists_Active_Catalog_Pms_Shapes()
    {
        var baseDir = AppContext.BaseDirectory;
        var registry = LibraryTools.Register(new ToolRegistry());
        var tool = Assert.Single(registry.Tools);
        Assert.Equal("library_list_active", tool.Name);
        Assert.Equal(ToolTier.ReadOnly, tool.Tier);
        Assert.Empty(ToolSchema.ValidateSchemaShape(tool.InputSchema));

        var context = new ToolContext
        {
            Catalog = LibraryLayers.LoadCatalog(baseDir),
            Pms = LibraryLayers.LoadPms(baseDir),
            Shapes = LibraryLayers.LoadShapes(baseDir),
        };

        var allInput = JsonDocument.Parse("{\"kind\":null,\"spec\":null}").RootElement;
        var allRes = registry.Invoke("library_list_active", allInput, context);
        Assert.True(allRes.Ok, allRes.Error);
        var docAll = JsonDocument.Parse(allRes.ToModelText()).RootElement;
        Assert.Contains("ASME-B16.5", docAll.GetProperty("catalog").GetProperty("standards").ToString());
        Assert.Contains("A071", docAll.GetProperty("pms").GetProperty("specs").ToString());
        Assert.Contains("sight_glass", docAll.GetProperty("shapes").ToString());

        var specInput = JsonDocument.Parse("{\"kind\":\"pms\",\"spec\":\"J041\"}").RootElement;
        var specRes = registry.Invoke("library_list_active", specInput, context);
        Assert.True(specRes.Ok, specRes.Error);
        var docSpec = JsonDocument.Parse(specRes.ToModelText()).RootElement;
        Assert.Equal("J041", docSpec.GetProperty("pms").GetProperty("specDetail").GetProperty("spec").GetString());
    }

    [Fact]
    public void PanelViewModel_LibraryManager_Prepares_Preview_Commits_And_HotReloads()
    {
        var dwgPath = Path.Combine(_tempDir, "plant.dwg");
        File.WriteAllText(dwgPath, "");
        var csvPath = Path.Combine(_tempDir, "custom-pms.csv");
        DocumentImporter.ExportPmsCsvTemplate(csvPath);

        var reloadedCount = 0;
        var host = new FakeLibraryHost(_tempDir, dwgPath, () => reloadedCount++);
        var vm = new PanelViewModel(null)
        {
            SelectedLibraryScope = "project",
            LibraryHost = host,
        };

        vm.PrepareImportFile(csvPath);
        Assert.True(vm.HasImportPreview);
        Assert.Equal("pms", vm.ImportPreviewKind);
        Assert.Contains("P901", vm.ImportPreviewJson);

        vm.CommitImport();
        Assert.False(vm.HasImportPreview);
        Assert.Equal(1, reloadedCount);
        Assert.Contains(vm.LibraryEntries, e => e.ScopeCode == "project" && e.KindCode == "pms" && e.Enabled);

        var pms = LibraryLayers.LoadPms(AppContext.BaseDirectory, dwgPath);
        Assert.True(pms.HasSpec("P901"));
    }

    private sealed class FakeLibraryHost : ILibraryHost
    {
        private readonly string _tempDir;
        private readonly string _dwgPath;
        private readonly Action _onReload;

        public FakeLibraryHost(string tempDir, string dwgPath, Action onReload)
        {
            _tempDir = tempDir;
            _dwgPath = dwgPath;
            _onReload = onReload;
        }

        public IReadOnlyList<LibraryEntryDto> ListLibraryEntries()
        {
            return LibraryLayers.ListEntries(AppContext.BaseDirectory, _dwgPath)
                .Select(e => new LibraryEntryDto
                {
                    ScopeCode = e.Scope.ToString().ToLowerInvariant(),
                    ScopeDisplay = e.ScopeDisplay,
                    KindCode = e.Kind.ToString().ToLowerInvariant(),
                    KindDisplay = e.KindDisplay,
                    FileName = e.FileName,
                    FilePath = e.FilePath,
                    DirectoryPath = e.DirectoryPath,
                    Enabled = e.Enabled,
                    IsEditable = e.IsEditable,
                    Verified = e.Verified,
                    Summary = e.Summary,
                    SourceDocument = e.SourceDocument,
                }).ToList();
        }

        public LibraryPreviewDto PrepareLibraryImport(string filePath, string? kindCode, string? pageRange)
        {
            var res = DocumentImporter.InspectAndPrepare(filePath, null, pageRange);
            var dto = new LibraryPreviewDto
            {
                Ok = res.Ok,
                KindCode = res.DetectedKind.ToString().ToLowerInvariant(),
                SourcePath = res.SourcePath,
                SuggestedFileName = res.SuggestedFileName,
                Summary = res.Summary,
                GeneratedJson = res.GeneratedJson,
                Verified = res.Verified,
            };
            dto.Warnings.AddRange(res.Warnings);
            dto.Errors.AddRange(res.Errors);
            return dto;
        }

        public string SaveLibraryImport(string scopeCode, string kindCode, string fileName, string jsonContent, string? sourceDocument, bool verified)
        {
            var path = LibraryLayers.SaveLibraryFile(LibraryLayerScope.Project, LibraryKind.Pms, fileName, jsonContent, sourceDocument, verified, null, _dwgPath);
            _onReload();
            return path;
        }

        public void SetLibraryEntryEnabled(LibraryEntryDto entry, bool enabled) { }
        public bool RemoveLibraryEntry(LibraryEntryDto entry) => false;
        public void ReloadLibraries() => _onReload();
        public string? PickLibrarySourceFile() => null;
        public string? PickTemplateSavePath(string defaultFileName, string filter) => Path.Combine(_tempDir, defaultFileName);
        public void ExportTemplate(string kindCode, string format, string targetPath) { }
        public void OpenLibraryFolder(string scopeCode, string kindCode) { }
    }
}
