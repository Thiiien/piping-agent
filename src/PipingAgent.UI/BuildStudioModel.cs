using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace PipingAgent.UI
{
    public enum BatchAssemblyMode
    {
        [Description("Dựng trực tiếp vào bản vẽ hiện tại (Active Drawing)")]
        ActiveDrawing,

        [Description("Tự động gom theo Tuyến (Group by Line - Nối tiếp đa tờ)")]
        GroupByLine,

        [Description("Gộp tất cả vào một bản vẽ duy nhất (Merge All)")]
        MergeAll,

        [Description("Mỗi tệp ra một bản vẽ riêng biệt (Separate per File)")]
        Separate
    }

    public sealed class BatchBuildConfig
    {
        public BatchAssemblyMode AssemblyMode { get; set; } = BatchAssemblyMode.GroupByLine;

        public string OutputDirectory { get; set; } = string.Empty;

        public int DefaultDn { get; set; } = 25;

        public string PipeStandard { get; set; } = "AUTO";

        public bool ReadBomAndCutList { get; set; } = true;

        public bool MatchContinuations { get; set; } = true;

        public bool OpenOnComplete { get; set; } = true;

        public bool ShowPortMarkers { get; set; } = false;
    }

    public sealed class QuickScanInfo
    {
        public string LineTag { get; set; } = string.Empty;

        public int SheetNumber { get; set; } = 1;

        public string Summary { get; set; } = string.Empty;
    }

    public sealed class PipeSpecOption
    {
        public string Code { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;
    }

    public sealed class AssemblyModeOption
    {
        public BatchAssemblyMode Mode { get; set; }

        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;
    }

    public sealed class BatchFileItem : INotifyPropertyChanged
    {
        private string _status = "Sẵn sàng";
        private int? _segmentCount;
        private string? _outputPath;
        private string _lineTag = string.Empty;
        private int _sheetNumber = 1;
        private long _fileSizeBytes;
        private string _scanSummary = string.Empty;
        private bool _isSelected;

        public string FilePath { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public string Format { get; set; } = string.Empty;

        public long FileSizeBytes
        {
            get => _fileSizeBytes;
            set { _fileSizeBytes = value; OnPropertyChanged(); OnPropertyChanged(nameof(FileSizeDisplay)); }
        }

        public string FileSizeDisplay => _fileSizeBytes <= 0
            ? string.Empty
            : _fileSizeBytes >= 1024 * 1024
                ? $"{_fileSizeBytes / (1024.0 * 1024.0):0.0} MB"
                : $"{Math.Max(1, _fileSizeBytes / 1024.0):0} KB";

        public string ScanSummary
        {
            get => _scanSummary;
            set { _scanSummary = value; OnPropertyChanged(); }
        }

        public string LineTag
        {
            get => _lineTag;
            set { _lineTag = value; OnPropertyChanged(); }
        }

        public int SheetNumber
        {
            get => _sheetNumber;
            set { _sheetNumber = value; OnPropertyChanged(); }
        }

        public string Status
        {
            get => _status;
            set
            {
                _status = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsCompleted));
                OnPropertyChanged(nameof(ShowResultActions));
                OnPropertyChanged(nameof(StatusDisplay));
                OnPropertyChanged(nameof(StatusBadgeBackground));
                OnPropertyChanged(nameof(StatusBadgeForeground));
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(ShowResultActions));
                }
            }
        }

        public bool IsCompleted => Status.StartsWith("Hoàn tất");

        public bool ShowResultActions => IsSelected && IsCompleted;

        public int? SegmentCount
        {
            get => _segmentCount;
            set
            {
                _segmentCount = value;
                OnPropertyChanged();
            }
        }

        public string? OutputPath
        {
            get => _outputPath;
            set { _outputPath = value; OnPropertyChanged(); }
        }

        private static SolidColorBrush FreezeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        // Design System light palette tokens
        private static readonly SolidColorBrush PdfBg = FreezeBrush(255, 232, 232);
        private static readonly SolidColorBrush DwgBg = FreezeBrush(230, 240, 250);
        private static readonly SolidColorBrush DxfBg = FreezeBrush(255, 239, 224);
        private static readonly SolidColorBrush DefaultBg = FreezeBrush(236, 238, 245);

        private static readonly SolidColorBrush PdfFg = FreezeBrush(186, 26, 26);       // #BA1A1A Error
        private static readonly SolidColorBrush DwgFg = FreezeBrush(0, 78, 139);        // #004E8B Cobalt Primary
        private static readonly SolidColorBrush DxfFg = FreezeBrush(124, 57, 0);        // #7C3900 Tertiary
        private static readonly SolidColorBrush DefaultFg = FreezeBrush(65, 71, 81);    // #414751 On-surface-variant

        public SolidColorBrush FormatBadgeBackground => Format switch
        {
            "PDF" => PdfBg,
            "DWG" => DwgBg,
            "DXF" => DxfBg,
            _ => DefaultBg
        };

        public SolidColorBrush FormatBadgeForeground => Format switch
        {
            "PDF" => PdfFg,
            "DWG" => DwgFg,
            "DXF" => DxfFg,
            _ => DefaultFg
        };

        private static readonly SolidColorBrush ReadyPillBg = FreezeBrush(21, 108, 54);    // #156C36
        private static readonly SolidColorBrush BusyPillBg = FreezeBrush(0, 78, 139);     // #004E8B
        private static readonly SolidColorBrush ErrorPillBg = FreezeBrush(186, 26, 26);   // #BA1A1A
        private static readonly SolidColorBrush WhiteFg = FreezeBrush(255, 255, 255);

        public SolidColorBrush StatusBadgeBackground => Status switch
        {
            var s when s.StartsWith("Lỗi") => ErrorPillBg,
            var s when s.StartsWith("Đang") || s.StartsWith("Chờ") => BusyPillBg,
            _ => ReadyPillBg
        };

        public SolidColorBrush StatusBadgeForeground => WhiteFg;

        public string StatusDisplay
        {
            get
            {
                if (Status.StartsWith("Hoàn tất")) return UiText.T("✓ Hoàn tất", "✓ Completed");
                if (Status.StartsWith("Lỗi"))
                {
                    var detail = Status.Length > 3 ? Status.Substring(3) : string.Empty;
                    return UiText.T("✕ Lỗi", "✕ Error") + detail;
                }
                if (Status == "Sẵn sàng") return UiText.T("Sẵn sàng", "Ready");
                if (Status == "Đang quét...") return UiText.T("Đang quét...", "Scanning...");
                if (Status == "Chờ xử lý...") return UiText.T("Chờ xử lý...", "Queued...");
                if (Status == "Đang xử lý...") return UiText.T("Đang xử lý...", "Processing...");
                if (Status == "Đã nhận diện") return UiText.T("Đã nhận diện", "Recognized");
                return Status;
            }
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

    public sealed class BuildStudioResult
    {
        public bool Success { get; set; }

        public string Message { get; set; } = string.Empty;

        public string? OutputDrawingPath { get; set; }

        public int TotalSegments { get; set; }

        public int SucceededFiles { get; set; }

        public System.Collections.Generic.List<string> GeneratedDrawingPaths { get; set; } = new System.Collections.Generic.List<string>();
    }

    public sealed class ScannedComponentItem : INotifyPropertyChanged
    {
        private int _index;
        private string _id = string.Empty;
        private string _type = string.Empty;
        private string _tag = string.Empty;
        private int _dn;
        private double _od;
        private double _length;
        private string _position = string.Empty;
        private string _portsSummary = string.Empty;

        public int Index { get => _index; set { _index = value; OnPropertyChanged(); } }
        public string Id { get => _id; set { _id = value; OnPropertyChanged(); } }
        public string Type { get => _type; set { _type = value; OnPropertyChanged(); } }
        public string Tag { get => _tag; set { _tag = value; OnPropertyChanged(); } }
        public int Dn { get => _dn; set { _dn = value; OnPropertyChanged(); } }
        public double Od { get => _od; set { _od = value; OnPropertyChanged(); } }
        public double Length { get => _length; set { _length = value; OnPropertyChanged(); } }
        public string Position { get => _position; set { _position = value; OnPropertyChanged(); } }
        public string PortsSummary { get => _portsSummary; set { _portsSummary = value; OnPropertyChanged(); } }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public interface IBuildStudioHost
    {
        bool HasActiveModel { get; }

        string ActiveDrawingName { get; }

        System.Collections.Generic.IReadOnlyList<ScannedComponentItem> GetActiveComponents();

        void UpdateActiveComponent(ScannedComponentItem item);

        BuildStudioResult BuildActiveDrawing(bool intoNewDrawing, bool showPortMarkers);

        BuildStudioResult BuildBatch(
            System.Collections.Generic.IReadOnlyList<BatchFileItem> items,
            BatchBuildConfig config,
            Action<int, int, string> progress,
            Action<string> log);

        void OpenDrawing(string dwgPath);

        void OpenFolder(string folderPath);

        void Present3D();

        string? PickFolder(string? initialFolder);

        string[]? PickFiles(string filter);

        QuickScanInfo? QuickScanFile(string filePath);
    }
}
