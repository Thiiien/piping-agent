using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PipingAgent.Core.Pid;

namespace PipingAgent.UI
{
    public sealed class PidScanViewModel : INotifyPropertyChanged
    {
        private readonly IPidScanHost _host;
        private CancellationTokenSource? _scanCts;
        private bool _isScanning;
        private bool _isHighAccuracy = true;
        private bool _normalizeWithLibrary = true;
        private bool _includeByOthers = true;
        private bool _includeHold = true;
        private bool _lowConfidenceOnly;
        private string _visionModel;
        private string _projectTitle = string.Empty;
        private string _searchText = string.Empty;
        private string _categoryFilter = "All";
        private string _statusMessage;
        private int _progressPercent;
        private readonly List<string> _warnings = new List<string>();

        public PidScanViewModel(IPidScanHost host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _visionModel = host.DefaultVisionModel ?? string.Empty;
            _statusMessage = UiText.T("Thêm bản vẽ P&ID (PDF/ảnh) để phân loại trang và quét MTO.", "Add P&ID drawings (PDF/images) to triage pages and scan MTO.");
            RefreshVisionModelsInBackground();
        }

        public ObservableCollection<string> AvailableVisionModels { get; } = new ObservableCollection<string>();

        public ObservableCollection<PidPageRow> Pages { get; } = new ObservableCollection<PidPageRow>();

        public ObservableCollection<PidItemRow> AllItems { get; } = new ObservableCollection<PidItemRow>();

        public ObservableCollection<PidItemRow> FilteredItems { get; } = new ObservableCollection<PidItemRow>();

        public ObservableCollection<PidSummaryRow> SummaryRows { get; } = new ObservableCollection<PidSummaryRow>();

        public bool IsScanning
        {
            get => _isScanning;
            private set
            {
                if (_isScanning == value) return;
                _isScanning = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanStartScan));
                OnPropertyChanged(nameof(CanExport));
            }
        }

        public bool CanStartScan => !IsScanning && Pages.Any(p => p.Selected);

        public bool CanExport => !IsScanning && FilteredItems.Count > 0;

        public bool IsHighAccuracy
        {
            get => _isHighAccuracy;
            set { if (_isHighAccuracy != value) { _isHighAccuracy = value; OnPropertyChanged(); } }
        }

        public bool NormalizeWithLibrary
        {
            get => _normalizeWithLibrary;
            set { if (_normalizeWithLibrary != value) { _normalizeWithLibrary = value; OnPropertyChanged(); } }
        }

        public bool IncludeByOthers
        {
            get => _includeByOthers;
            set { if (_includeByOthers != value) { _includeByOthers = value; OnPropertyChanged(); RecomputeViews(); } }
        }

        public bool IncludeHold
        {
            get => _includeHold;
            set { if (_includeHold != value) { _includeHold = value; OnPropertyChanged(); RecomputeViews(); } }
        }

        public bool LowConfidenceOnly
        {
            get => _lowConfidenceOnly;
            set { if (_lowConfidenceOnly != value) { _lowConfidenceOnly = value; OnPropertyChanged(); RecomputeViews(); } }
        }

        public string VisionModel
        {
            get => _visionModel;
            set { if (_visionModel != value) { _visionModel = value ?? string.Empty; OnPropertyChanged(); } }
        }

        public string ProjectTitle
        {
            get => _projectTitle;
            set { if (_projectTitle != value) { _projectTitle = value ?? string.Empty; OnPropertyChanged(); } }
        }

        public string SearchText
        {
            get => _searchText;
            set { if (_searchText != value) { _searchText = value ?? string.Empty; OnPropertyChanged(); RecomputeViews(); } }
        }

        public string CategoryFilter
        {
            get => _categoryFilter;
            set { if (_categoryFilter != value) { _categoryFilter = value ?? "All"; OnPropertyChanged(); RecomputeViews(); } }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } }
        }

        public int ProgressPercent
        {
            get => _progressPercent;
            private set { if (_progressPercent != value) { _progressPercent = value; OnPropertyChanged(); } }
        }

        public string TotalsDisplay => UiText.T(
            $"Tổng hợp: {SummaryRows.Count} nhóm | Chi tiết: {FilteredItems.Count} dòng | Tổng SL: {SummaryRows.Sum(s => s.TotalQuantity)}",
            $"Summary: {SummaryRows.Count} groups | Details: {FilteredItems.Count} rows | Total Qty: {SummaryRows.Sum(s => s.TotalQuantity)}");

        public string WarningsDisplay => _warnings.Count == 0 ? string.Empty : string.Join(" | ", _warnings.Take(3));

        public void AddFiles()
        {
            var files = _host.PickPidSourceFiles();
            if (files == null || files.Count == 0) return;

            var addedPages = 0;
            foreach (var file in files)
            {
                if (Pages.Any(p => string.Equals(p.Plan.FilePath, file, StringComparison.OrdinalIgnoreCase)))
                    continue;

                try
                {
                    var plans = _host.InspectPidFile(file);
                    foreach (var plan in plans)
                    {
                        var row = new PidPageRow(plan);
                        row.PropertyChanged += (_, e) =>
                        {
                            if (e.PropertyName == nameof(PidPageRow.Selected))
                                OnPropertyChanged(nameof(CanStartScan));
                        };
                        Pages.Add(row);
                        addedPages++;
                    }
                    if (string.IsNullOrWhiteSpace(ProjectTitle))
                        ProjectTitle = Path.GetFileNameWithoutExtension(file);
                }
                catch (Exception ex)
                {
                    _warnings.Add($"{Path.GetFileName(file)}: {ex.Message}");
                }
            }

            OnPropertyChanged(nameof(CanStartScan));
            OnPropertyChanged(nameof(WarningsDisplay));
            StatusMessage = UiText.T(
                $"Đã nạp {addedPages} trang. Đang chọn sẵn {Pages.Count(p => p.Selected)} trang sơ đồ P&ID.",
                $"Loaded {addedPages} pages. Pre-selected {Pages.Count(p => p.Selected)} P&ID diagram pages.");
        }

        public void ClearPages()
        {
            Pages.Clear();
            OnPropertyChanged(nameof(CanStartScan));
            StatusMessage = UiText.T("Đã xóa danh sách trang đầu vào.", "Cleared input pages.");
        }

        public async Task StartScanAsync()
        {
            var selected = Pages.Where(p => p.Selected).Select(p => p.Plan).ToList();
            if (selected.Count == 0)
            {
                StatusMessage = UiText.T("Hãy chọn ít nhất 1 trang để quét.", "Select at least 1 page to scan.");
                return;
            }

            // Gắn thêm thông tin Legend của cùng tệp (nếu có) để host truyền ngữ cảnh cho AI
            var withContext = new List<PidPagePlan>(selected);
            foreach (var legend in Pages.Where(p => p.Category == PidDocumentCategory.Legend).Select(p => p.Plan))
            {
                if (!withContext.Contains(legend)) withContext.Add(legend);
            }

            _scanCts?.Cancel();
            _scanCts = new CancellationTokenSource();
            IsScanning = true;
            ProgressPercent = 0;
            _warnings.Clear();
            OnPropertyChanged(nameof(WarningsDisplay));

            try
            {
                var mode = IsHighAccuracy ? PidScanMode.HighAccuracyTiles : PidScanMode.FastFullPage;
                var chosenModel = string.IsNullOrWhiteSpace(VisionModel) ? null : VisionModel.Trim();
                if (!string.IsNullOrWhiteSpace(chosenModel))
                {
                    try { _host.SavePreferredVisionModel(chosenModel); } catch { }
                }

                StatusMessage = UiText.T("Đang chuẩn bị render ảnh và phân tích P&ID...", "Preparing image rendering and P&ID analysis...");
                var sync = SynchronizationContext.Current;

                var session = await _host.ScanPagesAsync(
                    withContext,
                    mode,
                    chosenModel,
                    NormalizeWithLibrary,
                    (msg, done, total) =>
                    {
                        void Update()
                        {
                            StatusMessage = msg;
                            ProgressPercent = total > 0 ? (int)Math.Round(done * 100.0 / total) : 0;
                        }
                        if (sync != null) sync.Post(_ => Update(), null);
                        else Update();
                    },
                    _scanCts.Token);

                LoadItemsFromSession(session);
                ProgressPercent = 100;
                if (AllItems.Count == 0 && session.Warnings.Count > 0)
                {
                    StatusMessage = UiText.T("Quét không thu được hạng mục: ", "Scan returned 0 items: ") + session.Warnings[0];
                }
                else
                {
                    StatusMessage = UiText.T(
                        $"Quét hoàn tất: {AllItems.Count} hạng mục ({SummaryRows.Sum(s => s.TotalQuantity)} thiết bị/van).",
                        $"Scan complete: {AllItems.Count} rows ({SummaryRows.Sum(s => s.TotalQuantity)} items).");
                }
            }
            catch (OperationCanceledException)
            {
                StatusMessage = UiText.T("Đã hủy tác vụ quét P&ID.", "P&ID scan canceled.");
            }
            catch (Exception ex)
            {
                _warnings.Add(ex.Message);
                OnPropertyChanged(nameof(WarningsDisplay));
                StatusMessage = UiText.T("Lỗi quét P&ID: ", "P&ID scan failed: ") + ex.Message;
            }
            finally
            {
                IsScanning = false;
            }
        }

        public void CancelScan()
        {
            _scanCts?.Cancel();
        }

        public void AddManualRow()
        {
            var item = new PidExtractedItem
            {
                Category = PidItemCategory.Valve,
                Type = "valve_gate",
                SizeText = "2\"",
                Dn = 50,
                Quantity = 1,
                ScopeStatus = PidScopeStatus.InScope,
                PageNumber = Pages.FirstOrDefault(p => p.Selected)?.PageNumber ?? 1,
                SourceFile = Pages.FirstOrDefault()?.FileName ?? "Manual",
                Confidence = 1.0,
                IsManuallyEdited = true,
            };
            AllItems.Add(new PidItemRow(item, RecomputeViews));
            RecomputeViews();
        }

        public void RemoveRow(PidItemRow? row)
        {
            if (row == null) return;
            AllItems.Remove(row);
            RecomputeViews();
        }

        public void NormalizeCurrentWithLibrary()
        {
            var raw = AllItems.Select(r => r.Item).ToList();
            _host.NormalizeItemsWithLibrary(raw);
            AllItems.Clear();
            foreach (var item in raw) AllItems.Add(new PidItemRow(item, RecomputeViews));
            RecomputeViews();
            StatusMessage = UiText.T("Đã chuẩn hóa tên loại, DN và Rating theo thư viện PMS/Catalog.", "Normalized types, DN and ratings from PMS/Catalog.");
        }

        public void LoadSessionFromFile()
        {
            var path = _host.PickSessionOpenPath();
            if (string.IsNullOrWhiteSpace(path)) return;
            var session = _host.LoadSession(path!);
            LoadItemsFromSession(session);
            StatusMessage = UiText.T($"Đã nạp phiên: {Path.GetFileName(path)}", $"Loaded session: {Path.GetFileName(path)}");
        }

        public void SaveSessionToFile()
        {
            var defaultName = MakeSafeFileName(ProjectTitle, "pid-mto") + ".pid-mto.json";
            var path = _host.PickSessionSavePath(defaultName);
            if (string.IsNullOrWhiteSpace(path)) return;
            _host.SaveSession(BuildSessionSnapshot(), path!);
            StatusMessage = UiText.T($"Đã lưu phiên: {Path.GetFileName(path)}", $"Saved session: {Path.GetFileName(path)}");
        }

        public void ExportExcel()
        {
            var defaultName = MakeSafeFileName(ProjectTitle, "PID_MTO") + ".xlsx";
            var path = _host.PickExportPath(defaultName, "Excel Workbook (*.xlsx)|*.xlsx");
            if (string.IsNullOrWhiteSpace(path)) return;
            var items = FilteredItems.Select(r => r.Item).ToList();
            _host.ExportExcel(BuildSessionSnapshot(), SummaryRows.ToList(), items, path!);
            StatusMessage = UiText.T($"Đã xuất Excel: {path}", $"Exported Excel: {path}");
            _host.OpenFileWithShell(path!);
        }

        public void ExportPdf()
        {
            var defaultName = MakeSafeFileName(ProjectTitle, "PID_MTO") + ".pdf";
            var path = _host.PickExportPath(defaultName, "PDF Document (*.pdf)|*.pdf");
            if (string.IsNullOrWhiteSpace(path)) return;
            var items = FilteredItems.Select(r => r.Item).ToList();
            _host.ExportPdf(BuildSessionSnapshot(), SummaryRows.ToList(), items, path!);
            StatusMessage = UiText.T($"Đã xuất PDF: {path}", $"Exported PDF: {path}");
            _host.OpenFileWithShell(path!);
        }

        public void RecomputeViews()
        {
            var q = (SearchText ?? string.Empty).Trim();
            var matched = AllItems.Where(r =>
            {
                if (!IncludeByOthers && r.ScopeStatus == PidScopeStatus.ByOthers) return false;
                if (!IncludeHold && r.ScopeStatus == PidScopeStatus.Hold) return false;
                if (LowConfidenceOnly && r.Confidence >= 0.75) return false;
                if (!string.Equals(CategoryFilter, "All", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(r.Category.ToString(), CategoryFilter, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (!string.IsNullOrEmpty(q))
                {
                    var hit = (r.Type?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                              (r.Tag?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                              (r.LineNumber?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                              (r.PipingSpec?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                              (r.Notes?.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!hit) return false;
                }
                return true;
            }).ToList();

            FilteredItems.Clear();
            foreach (var r in matched) FilteredItems.Add(r);

            var summary = PidMtoEngine.AggregateSummary(
                matched.Select(r => r.Item),
                includeByOthers: IncludeByOthers,
                includeHold: IncludeHold);

            SummaryRows.Clear();
            foreach (var s in summary) SummaryRows.Add(s);

            OnPropertyChanged(nameof(TotalsDisplay));
            OnPropertyChanged(nameof(CanExport));
        }

        private void LoadItemsFromSession(PidScanSession session)
        {
            if (!string.IsNullOrWhiteSpace(session.ProjectTitle)) ProjectTitle = session.ProjectTitle;
            if (!string.IsNullOrWhiteSpace(session.VisionModelUsed)) VisionModel = session.VisionModelUsed;
            IsHighAccuracy = session.Mode == PidScanMode.HighAccuracyTiles;

            _warnings.Clear();
            _warnings.AddRange(session.Warnings);
            OnPropertyChanged(nameof(WarningsDisplay));

            AllItems.Clear();
            foreach (var item in session.Items) AllItems.Add(new PidItemRow(item, RecomputeViews));
            RecomputeViews();
        }

        private PidScanSession BuildSessionSnapshot()
        {
            var files = Pages.Select(p => p.Plan.FilePath).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count == 0)
            {
                files.AddRange(AllItems.Select(i => i.SourceFile).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
            }
            return new PidScanSession
            {
                ProjectTitle = ProjectTitle,
                SourceFiles = files,
                Mode = IsHighAccuracy ? PidScanMode.HighAccuracyTiles : PidScanMode.FastFullPage,
                VisionModelUsed = VisionModel,
                Items = AllItems.Select(r => r.Item).ToList(),
                Warnings = _warnings.ToList(),
            };
        }

        private void RefreshVisionModelsInBackground()
        {
            var sync = SynchronizationContext.Current;
            Task.Run(() =>
            {
                IReadOnlyList<string> list;
                try { list = _host.ListVisionModels() ?? Array.Empty<string>(); }
                catch { list = Array.Empty<string>(); }

                void Apply()
                {
                    AvailableVisionModels.Clear();
                    foreach (var m in list) AvailableVisionModels.Add(m);
                }

                if (sync != null) sync.Post(_ => Apply(), null);
                else Apply();
            });
        }

        private static string MakeSafeFileName(string? title, string fallback)
        {
            var raw = string.IsNullOrWhiteSpace(title) ? fallback : title!.Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) raw = raw.Replace(c, '_');
            return raw;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
