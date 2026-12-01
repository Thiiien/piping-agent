using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace PipingAgent.UI
{
    public sealed class BuildStudioViewModel : INotifyPropertyChanged
    {
        private bool _isActiveDrawingMode;
        private bool _isBatchMode;
        private bool _activeBuildIntoNewDrawing;
        private BatchAssemblyMode _assemblyMode = BatchAssemblyMode.GroupByLine;
        private string _outputDirectory = string.Empty;
        private int _defaultDn = 25;
        private string _pipeStandard = "AUTO";
        private bool _readBomAndCutList = true;
        private bool _matchContinuations = true;
        private bool _isQuickScanning;
        private bool _isBusy;
        private bool _isBuildFinished;
        private bool _buildSucceeded;
        private string _resultMessage = string.Empty;
        private int _totalSegmentsBuilt;
        private double _progressValue;
        private string _progressText = string.Empty;
        private string _logSummary = string.Empty;
        private BatchFileItem? _selectedItem;

        public BuildStudioViewModel(IBuildStudioHost host)
            : this(host, null)
        {
        }

        public BuildStudioViewModel(IBuildStudioHost host, BatchBuildConfig? defaults)
        {
            Host = host ?? throw new ArgumentNullException(nameof(host));

            if (Host.HasActiveModel)
            {
                _isActiveDrawingMode = true;
                _isBatchMode = false;
            }
            else
            {
                _isActiveDrawingMode = false;
                _isBatchMode = true;
            }

            _outputDirectory = defaults != null && !string.IsNullOrWhiteSpace(defaults.OutputDirectory)
                ? defaults.OutputDirectory
                : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PipingAgent", "Output");

            if (defaults != null)
            {
                if (defaults.DefaultDn > 0) _defaultDn = defaults.DefaultDn;
                if (!string.IsNullOrWhiteSpace(defaults.PipeStandard)) _pipeStandard = defaults.PipeStandard;
                _assemblyMode = defaults.AssemblyMode;
                _readBomAndCutList = defaults.ReadBomAndCutList;
                _matchContinuations = defaults.MatchContinuations;
                AutoOpenResult = defaults.OpenOnComplete;
                ShowPortMarkers = defaults.ShowPortMarkers;
            }

            Files.CollectionChanged += (_, __) =>
            {
                OnPropertyChanged(nameof(FileCountBadge));
                OnPropertyChanged(nameof(FileListHeaderText));
                OnPropertyChanged(nameof(EstimatedDurationText));
                OnPropertyChanged(nameof(CanBuild));
            };

            RefreshActiveComponents();
        }

        public IBuildStudioHost Host { get; }

        public ObservableCollection<ScannedComponentItem> Components { get; } = new ObservableCollection<ScannedComponentItem>();

        public bool HasComponents => Components.Count > 0;

        public string ComponentsBadge => $"{Components.Count} {UiText.T("cấu kiện đã quét", "scanned components")}";

        public void RefreshActiveComponents()
        {
            Components.Clear();
            try
            {
                var list = Host.GetActiveComponents();
                if (list != null)
                {
                    foreach (var c in list) Components.Add(c);
                }
            }
            catch { }
            OnPropertyChanged(nameof(HasComponents));
            OnPropertyChanged(nameof(ComponentsBadge));
        }

        public void UpdateComponent(ScannedComponentItem item)
        {
            if (item == null) return;
            try
            {
                Host.UpdateActiveComponent(item);
            }
            catch { }
        }

        public ObservableCollection<BatchFileItem> Files { get; } = new ObservableCollection<BatchFileItem>();

        public string FileCountBadge => Files.Count > 0 ? $" ({Files.Count})" : string.Empty;

        public string FileListHeaderText => UiText.T($"Danh sách bản vẽ chờ dựng ({Files.Count})", $"Isometric drawing queue ({Files.Count})");

        public string QuickScanStatusText => _isQuickScanning
            ? UiText.T("Đang quét nhanh thông số tuyến ống...", "Quick-scanning piping metadata...")
            : (Files.Count > 0 ? UiText.T("Agent đã quét nhanh thông số tuyến ống", "Agent quick-scan completed") : string.Empty);

        public string EstimatedDurationText => Files.Count == 0
            ? UiText.T("Chưa có bản vẽ chờ dựng", "No isometric drawings queued")
            : UiText.T($"⚡ {Files.Count} bản vẽ hợp lệ · Ước tính ~{Math.Max(3, Files.Count * 8)} giây xử lý", $"⚡ {Files.Count} valid drawing(s) · Est. ~{Math.Max(3, Files.Count * 8)}s");

        public static IReadOnlyList<PipeSpecOption> CreatePipeSpecOptions() => new[]
        {
            new PipeSpecOption { Code = "AUTO", DisplayName = UiText.T("Tự động nhận diện từ BOM / MATLIST (Ưu tiên)", "Auto-detect from BOM / MATLIST (Recommended)") },
            new PipeSpecOption { Code = "ASME-B36.10", DisplayName = UiText.T("ASME B36.10 (Ống công nghiệp)", "ASME B36.10 (Process Pipe)") },
            new PipeSpecOption { Code = "ASTM-A269", DisplayName = UiText.T("ASTM A269 / A632 (Tubing)", "ASTM A269 / A632 (Tubing)") }
        };

        public IReadOnlyList<PipeSpecOption> PipeSpecOptions { get; } = CreatePipeSpecOptions();

        public IReadOnlyList<AssemblyModeOption> AssemblyModeOptions { get; } = new[]
        {
            new AssemblyModeOption { Mode = BatchAssemblyMode.GroupByLine, DisplayName = UiText.T("Gom theo Tuyến (Auto-Route đa tờ)", "Group by Line Tag (Multi-sheet Auto-Route)") },
            new AssemblyModeOption { Mode = BatchAssemblyMode.ActiveDrawing, DisplayName = UiText.T("Dựng trực tiếp vào bản vẽ hiện tại", "Build directly into Active Drawing") },
            new AssemblyModeOption { Mode = BatchAssemblyMode.MergeAll, DisplayName = UiText.T("Gộp tất cả vào 1 DWG duy nhất", "Merge all into a single DWG") },
            new AssemblyModeOption { Mode = BatchAssemblyMode.Separate, DisplayName = UiText.T("Mỗi tệp ra 1 bản vẽ riêng", "One DWG per file (Separate)") }
        };

        public bool ReadBomAndCutList
        {
            get => _readBomAndCutList;
            set { _readBomAndCutList = value; OnPropertyChanged(); }
        }

        public bool MatchContinuations
        {
            get => _matchContinuations;
            set { _matchContinuations = value; OnPropertyChanged(); }
        }

        public bool AutoOpenResult { get; set; } = true;

        public bool ShowPortMarkers { get; set; } = false;

        public BatchFileItem? SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (ReferenceEquals(_selectedItem, value)) return;
                if (_selectedItem != null) _selectedItem.IsSelected = false;
                _selectedItem = value;
                if (_selectedItem != null) _selectedItem.IsSelected = true;
                OnPropertyChanged();
            }
        }

        public bool IsActiveDrawingMode
        {
            get => _isActiveDrawingMode;
            set
            {
                if (_isActiveDrawingMode != value)
                {
                    _isActiveDrawingMode = value;
                    _isBatchMode = !value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsBatchMode));
                    OnPropertyChanged(nameof(CanBuild));
                    OnPropertyChanged(nameof(CanViewSelectedResult));
                }
            }
        }

        public bool IsBatchMode
        {
            get => _isBatchMode;
            set
            {
                if (_isBatchMode != value)
                {
                    _isBatchMode = value;
                    _isActiveDrawingMode = !value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsActiveDrawingMode));
                    OnPropertyChanged(nameof(CanBuild));
                    OnPropertyChanged(nameof(CanViewSelectedResult));
                }
            }
        }

        public bool ActiveBuildIntoNewDrawing
        {
            get => _activeBuildIntoNewDrawing;
            set { _activeBuildIntoNewDrawing = value; OnPropertyChanged(); }
        }

        public BatchAssemblyMode AssemblyMode
        {
            get => _assemblyMode;
            set { _assemblyMode = value; OnPropertyChanged(); }
        }

        public string OutputDirectory
        {
            get => _outputDirectory;
            set { _outputDirectory = value; OnPropertyChanged(); }
        }

        public int DefaultDn
        {
            get => _defaultDn;
            set { _defaultDn = value; OnPropertyChanged(); }
        }

        public string PipeStandard
        {
            get => _pipeStandard;
            set { _pipeStandard = value; OnPropertyChanged(); }
        }

        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                _isBusy = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsBuilding));
                OnPropertyChanged(nameof(IsNotBuilding));
                OnPropertyChanged(nameof(CanBuild));
            }
        }

        public bool IsBuilding => _isBusy;

        public bool IsNotBuilding => !_isBusy;

        public bool IsBuildFinished
        {
            get => _isBuildFinished;
            private set { _isBuildFinished = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanViewSelectedResult)); }
        }

        public bool BuildSucceeded
        {
            get => _buildSucceeded;
            private set { _buildSucceeded = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanViewSelectedResult)); }
        }

        // Footer result bar is strictly reserved for Active Drawing mode;
        // Batch mode renders 3D/folder actions inline next to the left-clicked Completed card.
        public bool CanViewSelectedResult => IsActiveDrawingMode && IsBuildFinished && BuildSucceeded;

        public string ResultMessage
        {
            get => _resultMessage;
            private set { _resultMessage = value; OnPropertyChanged(); }
        }

        public int TotalSegmentsBuilt
        {
            get => _totalSegmentsBuilt;
            private set { _totalSegmentsBuilt = value; OnPropertyChanged(); }
        }

        public List<string> GeneratedDrawingPaths { get; } = new List<string>();

        public double ProgressValue
        {
            get => _progressValue;
            set { _progressValue = value; OnPropertyChanged(); }
        }

        public string ProgressText
        {
            get => _progressText;
            set { _progressText = value; OnPropertyChanged(); }
        }

        public string LogSummary
        {
            get => _logSummary;
            set { _logSummary = value; OnPropertyChanged(); }
        }

        public bool CanBuild => !IsBusy && (IsActiveDrawingMode || Files.Count > 0);

        public void AddFiles(IEnumerable<string> paths)
        {
            if (paths == null) return;
            foreach (var p in paths)
            {
                if (string.IsNullOrWhiteSpace(p) || !File.Exists(p)) continue;
                if (Files.Any(f => string.Equals(f.FilePath, p, StringComparison.OrdinalIgnoreCase))) continue;

                var ext = Path.GetExtension(p).ToLowerInvariant();
                var fmt = ext switch
                {
                    ".pdf" => "PDF",
                    ".dwg" => "DWG",
                    ".dxf" => "DXF",
                    _ => ext.TrimStart('.').ToUpperInvariant()
                };

                var sizeBytes = 0L;
                try { sizeBytes = new FileInfo(p).Length; } catch { }

                var lineTag = ExtractLineTag(p);
                var sheetNo = ExtractSheetNumber(p);
                var item = new BatchFileItem
                {
                    FilePath = p,
                    FileName = Path.GetFileName(p),
                    Format = fmt,
                    FileSizeBytes = sizeBytes,
                    LineTag = lineTag,
                    SheetNumber = sheetNo,
                    ScanSummary = $"Tuyến {lineTag} · Đang quét nhanh thông số...",
                    Status = "Đang quét..."
                };

                Files.Add(item);

                var pathCopy = p;
                _ = Task.Run(() =>
                {
                    var quick = Host.QuickScanFile(pathCopy);
                    if (quick != null)
                    {
                        if (!string.IsNullOrWhiteSpace(quick.LineTag)) item.LineTag = quick.LineTag;
                        if (quick.SheetNumber > 0) item.SheetNumber = quick.SheetNumber;
                        item.ScanSummary = !string.IsNullOrWhiteSpace(quick.Summary)
                            ? quick.Summary
                            : $"Tuyến {item.LineTag} · Tờ {item.SheetNumber}";
                    }
                    else
                    {
                        item.ScanSummary = $"Tuyến {item.LineTag} · Tờ {item.SheetNumber}";
                    }
                    item.Status = "Sẵn sàng";
                    _isQuickScanning = Files.Any(f => f.Status == "Đang quét...");
                    OnPropertyChanged(nameof(QuickScanStatusText));
                });
            }

            _isQuickScanning = Files.Any(f => f.Status == "Đang quét...");
            OnPropertyChanged(nameof(QuickScanStatusText));
            OnPropertyChanged(nameof(CanBuild));
        }

        public void RemoveFile(BatchFileItem? item)
        {
            if (item == null) return;
            var wasSelected = ReferenceEquals(SelectedItem, item);
            Files.Remove(item);
            if (wasSelected) SelectedItem = null;
            OnPropertyChanged(nameof(QuickScanStatusText));
            OnPropertyChanged(nameof(CanBuild));
        }

        public void BrowseFolder()
        {
            var picked = Host.PickFolder(OutputDirectory);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                OutputDirectory = picked;
            }
        }

        public void BrowseFiles()
        {
            var picked = Host.PickFiles(UiText.T(
                "Bản vẽ Isometric (*.pdf;*.dwg;*.dxf)|*.pdf;*.dwg;*.dxf|Tệp PDF (*.pdf)|*.pdf|Bản vẽ AutoCAD (*.dwg;*.dxf)|*.dwg;*.dxf|Mọi tệp (*.*)|*.*",
                "Isometric Drawings (*.pdf;*.dwg;*.dxf)|*.pdf;*.dwg;*.dxf|PDF Files (*.pdf)|*.pdf|AutoCAD Drawings (*.dwg;*.dxf)|*.dwg;*.dxf|All Files (*.*)|*.*"));
            if (picked != null && picked.Length > 0)
            {
                AddFiles(picked);
            }
        }

        public void StartBuild()
        {
            StartBuildAsync().GetAwaiter().GetResult();
        }

        public async Task StartBuildAsync()
        {
            if (!CanBuild) return;

            IsBusy = true;
            IsBuildFinished = false;
            BuildSucceeded = false;
            ResultMessage = string.Empty;
            ProgressValue = 0;
            ProgressText = UiText.T("Bắt đầu xử lý...", "Starting...");
            LogSummary = string.Empty;
            GeneratedDrawingPaths.Clear();

            try
            {
                if (IsActiveDrawingMode)
                {
                    ProgressText = UiText.T("Đang phân tích và dựng mô hình bản vẽ hiện hành...", "Analyzing and building Active Drawing 3D model...");
                    ProgressValue = 0.3;
                    var res = Host.BuildActiveDrawing(ActiveBuildIntoNewDrawing, ShowPortMarkers);
                    ProgressValue = 1.0;
                    BuildSucceeded = res.Success;
                    ResultMessage = res.Message;
                    ProgressText = res.Success
                        ? UiText.T("Dựng thành công!", "Build succeeded!")
                        : UiText.T("Lỗi dựng", "Build failed");
                    LogSummary = res.Message;
                    TotalSegmentsBuilt = res.TotalSegments;
                    if (!string.IsNullOrWhiteSpace(res.OutputDrawingPath))
                    {
                        GeneratedDrawingPaths.Add(res.OutputDrawingPath!);
                    }
                }
                else
                {
                    SelectedItem = null;
                    foreach (var f in Files)
                    {
                        f.Status = "Chờ xử lý...";
                    }

                    var config = new BatchBuildConfig
                    {
                        AssemblyMode = AssemblyMode,
                        OutputDirectory = OutputDirectory,
                        DefaultDn = DefaultDn,
                        PipeStandard = PipeStandard,
                        ReadBomAndCutList = ReadBomAndCutList,
                        MatchContinuations = MatchContinuations,
                        OpenOnComplete = false,
                        ShowPortMarkers = ShowPortMarkers
                    };

                    var syncContext = System.Threading.SynchronizationContext.Current;
                    var fileList = Files.ToList();
                    var res = await Task.Run(() =>
                    {
                        return Host.BuildBatch(
                            fileList,
                            config,
                            (cur, total, msg) =>
                            {
                                void SetProgress()
                                {
                                    ProgressValue = total > 0 ? (double)cur / total : 0;
                                    ProgressText = $"[{cur}/{total}] {msg}";
                                }
                                if (syncContext != null) syncContext.Post(_ => SetProgress(), null);
                                else SetProgress();
                            },
                            logMsg =>
                            {
                                void SetLog()
                                {
                                    var msg = logMsg ?? string.Empty;
                                    LogSummary = string.IsNullOrEmpty(LogSummary) ? msg : LogSummary + "\n" + msg;
                                }
                                if (syncContext != null) syncContext.Post(_ => SetLog(), null);
                                else SetLog();
                            });
                    });

                    ProgressValue = 1.0;
                    BuildSucceeded = res.Success;
                    TotalSegmentsBuilt = res.TotalSegments > 0 ? res.TotalSegments : Files.Sum(f => f.SegmentCount ?? 0);
                    if (res.GeneratedDrawingPaths != null && res.GeneratedDrawingPaths.Count > 0)
                    {
                        GeneratedDrawingPaths.AddRange(res.GeneratedDrawingPaths);
                    }

                    var successCount = Files.Count(f => f.Status.StartsWith("Hoàn tất"));
                    ProgressText = BuildSucceeded
                        ? UiText.T("Hoàn thành xử lý xây dựng 3D!", "3D build processing completed!")
                        : UiText.T("Quá trình dựng có lỗi phát sinh.", "3D build finished with errors.");
                    ResultMessage = UiText.T(
                        $"Hoàn tất: {successCount}/{Files.Count} tệp thành công, {TotalSegmentsBuilt} đoạn ống 3D đã được tạo.",
                        $"Completed: {successCount}/{Files.Count} files succeeded, {TotalSegmentsBuilt} 3D pipe segments created.");
                }
            }
            catch (Exception ex)
            {
                BuildSucceeded = false;
                ProgressText = UiText.T("Lỗi ngoại lệ: ", "Unhandled error: ") + ex.Message;
                ResultMessage = UiText.T("Lỗi trong quá trình dựng: ", "Error during build: ") + ex.Message;
                LogSummary = string.IsNullOrEmpty(LogSummary) ? ex.ToString() : LogSummary + "\n" + ex.ToString();
            }
            finally
            {
                IsBusy = false;
                if (IsBatchMode)
                {
                    // Result card stays collapsed until the user explicitly left-clicks a completed item.
                    SelectedItem = null;
                }
                IsBuildFinished = true;
                OnPropertyChanged(nameof(CanBuild));
            }

            if (BuildSucceeded && AutoOpenResult)
            {
                ProgressText = UiText.T("✓ Dựng thành công! Đang tự động mở bản vẽ 3D...", "✓ Built successfully! Opening 3D drawing...");
                await Task.Delay(400);
                OpenResultDrawing();
                ProgressText = UiText.T("✓ Dựng thành công! Đã mở bản vẽ 3D trong AutoCAD.", "✓ Built successfully! 3D drawing opened in AutoCAD.");
            }
        }

        public void OpenFolder()
        {
            var itemDir = IsBatchMode && SelectedItem?.OutputPath is { Length: > 0 } p
                ? Path.GetDirectoryName(p)
                : null;
            var targetDir = !string.IsNullOrWhiteSpace(itemDir) && Directory.Exists(itemDir)
                ? itemDir
                : OutputDirectory;
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                Host.OpenFolder(targetDir!);
            }
        }

        public void OpenResultDrawing()
        {
            if (IsBatchMode && SelectedItem != null)
            {
                if (!SelectedItem.Status.StartsWith("Hoàn tất")) return;

                if (!string.IsNullOrWhiteSpace(SelectedItem.OutputPath) && File.Exists(SelectedItem.OutputPath))
                {
                    Host.OpenDrawing(SelectedItem.OutputPath!);
                    return;
                }

                if (AssemblyMode == BatchAssemblyMode.ActiveDrawing)
                {
                    Host.Present3D();
                    return;
                }
            }

            if (GeneratedDrawingPaths.Count > 0 && !string.IsNullOrWhiteSpace(GeneratedDrawingPaths[0]))
            {
                Host.OpenDrawing(GeneratedDrawingPaths[0]);
            }
            else if (IsActiveDrawingMode)
            {
                Host.Present3D();
            }
        }

        private static string StripModelSuffix(string fileNameWithoutExt) =>
            Regex.Replace(fileNameWithoutExt, @"[-_\s]*Model$", "", RegexOptions.IgnoreCase);

        private static string ExtractLineTag(string path)
        {
            var name = StripModelSuffix(Path.GetFileNameWithoutExtension(path));
            var match = Regex.Match(name, @"^(.*?)[-_\s]*(?:sheet|sh)?[-_\s]*0*(\d+)(?:\s*\(\d+\))?$", RegexOptions.IgnoreCase);
            if (match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
            {
                return match.Groups[1].Value.TrimEnd('-', '_', ' ');
            }
            return name;
        }

        private static int ExtractSheetNumber(string path)
        {
            var name = StripModelSuffix(Path.GetFileNameWithoutExtension(path));
            var match = Regex.Match(name, @"(?:sheet|sh)?[-_\s]*0*(\d+)(?:\s*\(\d+\))?$", RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var sheet))
            {
                return sheet;
            }
            return 1;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            var handler = PropertyChanged;
            if (handler == null) return;
            var app = System.Windows.Application.Current;
            if (app != null && app.Dispatcher != null && !app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.BeginInvoke(new Action(() => handler(this, new PropertyChangedEventArgs(name))));
            }
            else
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }
    }
}
