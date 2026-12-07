using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PipingAgent.AgentHost;
using PipingAgent.Core.Pid;
using PipingAgent.UI;

namespace Agent.Tests;

public class PidScanViewModelTests
{
    private sealed class FakePidHost : IPidScanHost
    {
        public List<string> FilesToPick { get; } = new() { @"C:\tmp\sample-pid.pdf" };
        public string? LastExportExcelPath { get; private set; }
        public string? LastExportPdfPath { get; private set; }

        public string DefaultVisionModel => "test-vision-v1";
        public string? SavedVisionModel { get; private set; }
        public IReadOnlyList<string> ListVisionModels() => new[] { "stealth/tinsel-alpha", "qwen/qwen3.7-flash" };
        public void SavePreferredVisionModel(string? visionModel) => SavedVisionModel = visionModel;

        public IReadOnlyList<string> PickPidSourceFiles() => FilesToPick;
        public string? PickSessionOpenPath() => null;
        public string? PickSessionSavePath(string defaultName) => null;
        public string? PickExportPath(string defaultName, string filter) => filter.Contains(".xlsx") ? @"C:\tmp\out.xlsx" : @"C:\tmp\out.pdf";

        public IReadOnlyList<PidPagePlan> InspectPidFile(string filePath) => new List<PidPagePlan>
        {
            new() { FilePath = filePath, FileName = Path.GetFileName(filePath), PageNumber = 1, Category = PidDocumentCategory.Cover, Selected = false },
            new() { FilePath = filePath, FileName = Path.GetFileName(filePath), PageNumber = 2, Category = PidDocumentCategory.Diagram, Selected = true },
        };

        public Task<PidScanSession> ScanPagesAsync(
            IReadOnlyList<PidPagePlan> pages,
            PidScanMode mode,
            string? visionModel,
            bool normalizeWithLibrary,
            Action<string, int, int> onProgress,
            CancellationToken cancellationToken)
        {
            onProgress("Done", 1, 1);
            return Task.FromResult(new PidScanSession
            {
                Mode = mode,
                VisionModelUsed = visionModel ?? DefaultVisionModel,
                Items = new List<PidExtractedItem>
                {
                    new() { Category = PidItemCategory.Valve, Type = "valve_gate", Tag = "HV-01", SizeText = "2\"", Dn = 50, Quantity = 1, ScopeStatus = PidScopeStatus.InScope, PageNumber = 2, Confidence = 0.95 },
                    new() { Category = PidItemCategory.Instrument, Type = "instrument_gauge", Tag = "PG-01", SizeText = "1/2\"", Dn = 15, Quantity = 1, ScopeStatus = PidScopeStatus.ByOthers, PageNumber = 2, Confidence = 0.60 },
                },
            });
        }

        public void NormalizeItemsWithLibrary(IList<PidExtractedItem> items) { }
        public void SaveSession(PidScanSession session, string path) { }
        public PidScanSession LoadSession(string path) => new();
        public void ExportExcel(PidScanSession session, IReadOnlyList<PidSummaryRow> summary, IReadOnlyList<PidExtractedItem> items, string path) => LastExportExcelPath = path;
        public void ExportPdf(PidScanSession session, IReadOnlyList<PidSummaryRow> summary, IReadOnlyList<PidExtractedItem> items, string path) => LastExportPdfPath = path;
        public void OpenFileWithShell(string path) { }
    }

    [Fact]
    public async Task ViewModel_AddScanEditFilterAndExport_UpdatesSummaryLive()
    {
        var host = new FakePidHost();
        var vm = new PidScanViewModel(host);

        vm.AddFiles();
        Assert.Equal(2, vm.Pages.Count);
        Assert.True(vm.CanStartScan);

        await vm.StartScanAsync();
        Assert.Equal(2, vm.AllItems.Count);
        Assert.Equal(2, vm.SummaryRows.Count);
        Assert.True(vm.CanExport);

        // Sửa số lượng trực tiếp trên dòng -> SummaryRows tự cập nhật
        vm.AllItems[0].Quantity = 4;
        Assert.Equal(5, vm.SummaryRows.Sum(s => s.TotalQuantity));

        // Bỏ lọc ByOthers -> chỉ còn 1 dòng InScope
        vm.IncludeByOthers = false;
        Assert.Single(vm.FilteredItems);
        Assert.Equal(4, vm.SummaryRows.Sum(s => s.TotalQuantity));

        vm.ExportExcel();
        vm.ExportPdf();
        Assert.Equal(@"C:\tmp\out.xlsx", host.LastExportExcelPath);
        Assert.Equal(@"C:\tmp\out.pdf", host.LastExportPdfPath);
    }

    [Fact]
    public async Task PidScanWindow_ConstructsMeasuresAndShowsOnStaThread()
    {
        var host = new FakePidHost();
        var vm = new PidScanViewModel(host);
        vm.AddFiles();
        await vm.StartScanAsync();

        Exception? uiError = null;
        var t = new Thread(() =>
        {
            try
            {
                var win = new PidScanWindow(vm)
                {
                    ShowInTaskbar = false,
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                    Left = -10000,
                    Top = -10000,
                };
                win.Loaded += (_, __) =>
                {
                    // Chuyển qua lại cả 2 tab (Tổng hợp & Chi tiết) để kiểm tra toàn bộ binding DataGrid
                    if (win.Content is PidScanView view &&
                        view.Content is System.Windows.Controls.Grid root &&
                        root.Children.OfType<System.Windows.Controls.TabControl>().FirstOrDefault() is { } tabs)
                    {
                        tabs.SelectedIndex = 1;
                        win.UpdateLayout();
                        tabs.SelectedIndex = 0;
                        win.UpdateLayout();
                    }
                    win.Close();
                };
                win.ShowDialog();
            }
            catch (Exception ex)
            {
                uiError = ex;
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Null(uiError);
    }

    [Fact]
    public void OpenAiCompatibleProvider_BuildImagePart_CreatesDataUrl()
    {
        var tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(tmp, new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        try
        {
            var part = OpenAiCompatibleProvider.BuildImagePart(tmp);
            var json = JsonSerializer.Serialize(part);
            Assert.Contains("image_url", json);
            Assert.Contains("data:image/png;base64,", json);
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }
}
