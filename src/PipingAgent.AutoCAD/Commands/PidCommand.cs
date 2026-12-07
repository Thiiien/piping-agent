using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.AutoCAD.Runtime;
using Microsoft.Win32;
using PipingAgent.AutoCAD.Session;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Pid;
using PipingAgent.Core.Pms;
using PipingAgent.Hosting;
using PipingAgent.UI;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PipingAgent.AutoCAD.Commands
{
    /// <summary>
    /// PA_PID: Mở cửa sổ Modal bóc tách MTO từ bản vẽ P&amp;ID (PDF/ảnh), chỉnh sửa và xuất Excel/PDF (ADR-0057).
    /// Chạy ở CommandFlags.Session để dùng được ngay cả khi AutoCAD chưa mở bản vẽ DWG nào.
    /// </summary>
    public sealed class PidCommand
    {
        [CommandMethod("PA_PID", CommandFlags.Session)]
        public void RunPidScanner()
        {
            if (!PanelHost.IsGuiAvailable())
            {
                var doc = AcApp.DocumentManager.MdiActiveDocument;
                doc?.Editor.WriteMessage("\nPiping Agent: PA_PID cần giao diện đồ họa AutoCAD (không chạy trong accoreconsole).\n");
                return;
            }

            try
            {
                PluginApp.Log?.Info("command_start", new Dictionary<string, object?> { ["command"] = "PA_PID" });
                var host = new AcadPidScanHost();
                var vm = new PidScanViewModel(host);
                var win = new PidScanWindow(vm);
                try
                {
                    Autodesk.AutoCAD.ApplicationServices.Application.ShowModalWindow(win);
                }
                catch
                {
                    win.ShowDialog();
                }
                PluginApp.Log?.Info("command_end", new Dictionary<string, object?> { ["command"] = "PA_PID", ["ok"] = true });
            }
            catch (System.Exception ex)
            {
                PluginApp.Log?.Error("command_failed", ex, new Dictionary<string, object?> { ["command"] = "PA_PID" });
                var doc = AcApp.DocumentManager.MdiActiveDocument;
                doc?.Editor.WriteMessage($"\nPiping Agent: lệnh PA_PID gặp lỗi: {ex.Message}\n");
            }
        }
    }

    internal sealed class AcadPidScanHost : IPidScanHost
    {
        private static string? ActiveDrawingPath => AcApp.DocumentManager.MdiActiveDocument?.Name;

        public string DefaultVisionModel => AgentConfig.Load(ActiveDrawingPath).VisionModel ?? string.Empty;

        public IReadOnlyList<string> ListVisionModels() => AgentConfig.FetchAvailableVisionModels(AgentConfig.Load(ActiveDrawingPath));

        public void SavePreferredVisionModel(string? visionModel) => AgentConfig.SaveUserVisionModel(visionModel);

        public IReadOnlyList<string> PickPidSourceFiles()
        {
            var dlg = new OpenFileDialog
            {
                Title = UiText.T("Chọn bản vẽ P&ID (PDF hoặc ảnh)", "Select P&ID Drawings (PDF or Image)"),
                Multiselect = true,
                Filter = "P&ID (*.pdf;*.png;*.jpg;*.jpeg)|*.pdf;*.png;*.jpg;*.jpeg|PDF (*.pdf)|*.pdf|Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
            };
            return dlg.ShowDialog() == true ? dlg.FileNames : Array.Empty<string>();
        }

        public string? PickSessionOpenPath()
        {
            var dlg = new OpenFileDialog
            {
                Title = UiText.T("Mở phiên P&ID MTO (.pid-mto.json)", "Open P&ID MTO Session"),
                Filter = "P&ID Session (*.pid-mto.json;*.json)|*.pid-mto.json;*.json",
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        public string? PickSessionSavePath(string defaultName)
        {
            var dlg = new SaveFileDialog
            {
                Title = UiText.T("Lưu phiên P&ID MTO", "Save P&ID MTO Session"),
                FileName = defaultName,
                Filter = "P&ID Session (*.pid-mto.json)|*.pid-mto.json|JSON (*.json)|*.json",
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        public string? PickExportPath(string defaultName, string filter)
        {
            var dlg = new SaveFileDialog
            {
                Title = UiText.T("Lưu báo cáo MTO P&ID", "Save P&ID MTO Report"),
                FileName = defaultName,
                Filter = filter,
            };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        public IReadOnlyList<PidPagePlan> InspectPidFile(string filePath)
            => PidPdfService.InspectSourceFile(filePath);

        public Task<PidScanSession> ScanPagesAsync(
            IReadOnlyList<PidPagePlan> pages,
            PidScanMode mode,
            string? visionModel,
            bool normalizeWithLibrary,
            Action<string, int, int> onProgress,
            CancellationToken cancellationToken)
        {
            var drawingPath = ActiveDrawingPath;
            return Task.Run(() =>
            {
                var config = AgentConfig.Load(drawingPath);
                if (!config.Enabled)
                    throw new InvalidOperationException("AI Agent đang tắt (provider=off). Hãy bật và cấu hình mô hình Vision trong PA_AGENTCONFIG.");

                var pms = LibraryLayers.LoadPms(ProfileStore.PluginDirectory, drawingPath);
                var catalog = LibraryLayers.LoadCatalog(ProfileStore.PluginDirectory, drawingPath);

                var diagrams = pages.Where(p => p.Selected && p.Category != PidDocumentCategory.Legend).ToList();
                var legendsByFile = pages.Where(p => p.Category == PidDocumentCategory.Legend)
                    .GroupBy(p => p.FilePath, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

                var session = new PidScanSession
                {
                    Mode = mode,
                    VisionModelUsed = !string.IsNullOrWhiteSpace(visionModel) ? visionModel! : config.EffectiveVisionModel,
                    SourceFiles = diagrams.Select(d => d.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                };

                var workRoot = Path.Combine(Path.GetTempPath(), "PipingAgent_PID_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                var rawItems = new List<PidExtractedItem>();

                try
                {
                    var groupedByFile = diagrams.GroupBy(d => d.FilePath, StringComparer.OrdinalIgnoreCase).ToList();
                    var totalUnits = Math.Max(1, diagrams.Count * (mode == PidScanMode.HighAccuracyTiles ? 4 : 1));
                    var doneUnits = 0;

                    var timeout = TimeSpan.FromSeconds(Math.Max(90, (config.TimeoutSec ?? 180) * 2));
                    using var client = AgentClient.Start(config, drawingPath, TimeSpan.FromSeconds(25));
                    using var reg = cancellationToken.Register(() => { try { client.Dispose(); } catch { } });

                    foreach (var fileGroup in groupedByFile)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var filePath = fileGroup.Key;
                        var filePages = fileGroup.OrderBy(p => p.PageNumber).ToList();
                        legendsByFile.TryGetValue(filePath, out var legendPlan);

                        onProgress(UiText.T($"Đang render ảnh {Path.GetFileName(filePath)}...", $"Rendering {Path.GetFileName(filePath)}..."), doneUnits, totalUnits);
                        var fileWorkDir = Path.Combine(workRoot, Path.GetFileNameWithoutExtension(filePath));
                        var bundle = PidPdfService.RenderPagesForVision(
                            filePath,
                            filePages,
                            mode,
                            fileWorkDir,
                            legendPlan?.PageNumber,
                            ProfileStore.PluginDirectory);

                        var legendText = legendPlan?.ExtractedText;
                        var knownSpecs = pms.Specs.ToList();

                        foreach (var rp in bundle.Pages)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var plan = filePages.FirstOrDefault(p => p.PageNumber == rp.PageNumber);
                            var pageText = !string.IsNullOrWhiteSpace(plan?.ExtractedText) ? plan!.ExtractedText : rp.OcrText;

                            foreach (var tile in rp.Tiles)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                onProgress(
                                    UiText.T(
                                        $"AI Vision đang đọc {Path.GetFileName(filePath)} - Trang {rp.PageNumber} ({tile.Label})...",
                                        $"AI Vision reading {Path.GetFileName(filePath)} - Page {rp.PageNumber} ({tile.Label})..."),
                                    doneUnits,
                                    totalUnits);

                                var prompt = PidMtoEngine.BuildVisionPrompt(
                                    rp.PageNumber,
                                    Path.GetFileName(filePath),
                                    tile.Label,
                                    legendText,
                                    pageText,
                                    knownSpecs);

                                var (items, modelUsed, err) = client.ExtractPidTile(
                                    Path.GetFileName(filePath),
                                    rp.PageNumber,
                                    prompt,
                                    tile.ImagePath,
                                    bundle.LegendImagePath,
                                    visionModel,
                                    tile.X0,
                                    tile.Y0,
                                    tile.X1,
                                    tile.Y1,
                                    timeout);

                                if (!string.IsNullOrWhiteSpace(modelUsed)) session.VisionModelUsed = modelUsed;
                                if (!string.IsNullOrWhiteSpace(err))
                                {
                                    session.Warnings.Add($"Trang {rp.PageNumber} ({tile.Label}): {err}");
                                    if (err!.IndexOf("HTTP 404", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        err.IndexOf("HTTP 401", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        err.IndexOf("HTTP 403", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        err.IndexOf("không hỗ trợ ảnh", StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        throw new InvalidOperationException(err);
                                    }
                                }
                                else
                                    rawItems.AddRange(items);

                                doneUnits++;
                            }
                        }
                    }

                    var deduped = PidMtoEngine.DeduplicateTileItems(rawItems);
                    if (normalizeWithLibrary)
                        PidMtoEngine.NormalizeAndEnrich(deduped, catalog, pms);
                    else
                        PidMtoEngine.NormalizeAndEnrich(deduped, null, null);

                    session.Items.AddRange(deduped);
                    onProgress(UiText.T("Hoàn tất tổng hợp MTO.", "MTO aggregation complete."), totalUnits, totalUnits);
                    return session;
                }
                finally
                {
                    try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, recursive: true); } catch { }
                }
            }, cancellationToken);
        }

        public void NormalizeItemsWithLibrary(IList<PidExtractedItem> items)
        {
            var drawingPath = ActiveDrawingPath;
            var pms = LibraryLayers.LoadPms(ProfileStore.PluginDirectory, drawingPath);
            var catalog = LibraryLayers.LoadCatalog(ProfileStore.PluginDirectory, drawingPath);
            PidMtoEngine.NormalizeAndEnrich(items, catalog, pms);
        }

        public void SaveSession(PidScanSession session, string path) => PidReportExporter.SaveSession(session, path);

        public PidScanSession LoadSession(string path) => PidReportExporter.LoadSession(path);

        public void ExportExcel(PidScanSession session, IReadOnlyList<PidSummaryRow> summary, IReadOnlyList<PidExtractedItem> items, string path)
            => PidReportExporter.ExportXlsx(session, summary, items, path);

        public void ExportPdf(PidScanSession session, IReadOnlyList<PidSummaryRow> summary, IReadOnlyList<PidExtractedItem> items, string path)
            => PidReportExporter.ExportPdf(session, summary, items, path);

        public void OpenFileWithShell(string path)
        {
            try { Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true }); } catch { }
        }
    }
}
