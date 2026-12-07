using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PipingAgent.Core.Pid;

namespace PipingAgent.UI
{
    public interface IPidScanHost
    {
        string DefaultVisionModel { get; }

        IReadOnlyList<string> ListVisionModels();

        void SavePreferredVisionModel(string? visionModel);

        IReadOnlyList<string> PickPidSourceFiles();

        string? PickSessionOpenPath();

        string? PickSessionSavePath(string defaultName);

        string? PickExportPath(string defaultName, string filter);

        IReadOnlyList<PidPagePlan> InspectPidFile(string filePath);

        Task<PidScanSession> ScanPagesAsync(
            IReadOnlyList<PidPagePlan> pages,
            PidScanMode mode,
            string? visionModel,
            bool normalizeWithLibrary,
            Action<string, int, int> onProgress,
            CancellationToken cancellationToken);

        void NormalizeItemsWithLibrary(IList<PidExtractedItem> items);

        void SaveSession(PidScanSession session, string path);

        PidScanSession LoadSession(string path);

        void ExportExcel(PidScanSession session, IReadOnlyList<PidSummaryRow> summary, IReadOnlyList<PidExtractedItem> items, string path);

        void ExportPdf(PidScanSession session, IReadOnlyList<PidSummaryRow> summary, IReadOnlyList<PidExtractedItem> items, string path);

        void OpenFileWithShell(string path);
    }

    public sealed class PidPageRow : INotifyPropertyChanged
    {
        private bool _selected;
        private PidDocumentCategory _category;

        public PidPageRow(PidPagePlan plan)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            _selected = plan.Selected;
            _category = plan.Category;
        }

        public PidPagePlan Plan { get; }

        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Plan.Selected = value;
                OnPropertyChanged();
            }
        }

        public PidDocumentCategory Category
        {
            get => _category;
            set
            {
                if (_category == value) return;
                _category = value;
                Plan.Category = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CategoryDisplay));
            }
        }

        public string FileName => Plan.FileName;

        public int PageNumber => Plan.PageNumber;

        public string CategoryDisplay => Category.ToString();

        public string SizeSummary => Plan.WidthPt > 0 ? $"{Plan.WidthPt:0}×{Plan.HeightPt:0} pt" : "Image";

        public string SuggestedReason => Plan.SuggestedReason;

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class PidItemRow : INotifyPropertyChanged
    {
        private readonly Action? _onEdited;

        public PidItemRow(PidExtractedItem item, Action? onEdited)
        {
            Item = item ?? throw new ArgumentNullException(nameof(item));
            _onEdited = onEdited;
        }

        public PidExtractedItem Item { get; }

        public PidItemCategory Category
        {
            get => Item.Category;
            set { if (Item.Category != value) { Item.Category = value; MarkEdited(); } }
        }

        public string Type
        {
            get => Item.Type;
            set { if (Item.Type != value) { Item.Type = value ?? string.Empty; MarkEdited(); } }
        }

        public string Tag
        {
            get => Item.Tag;
            set { if (Item.Tag != value) { Item.Tag = value ?? string.Empty; MarkEdited(); } }
        }

        public string SizeText
        {
            get => Item.SizeText;
            set
            {
                if (Item.SizeText != value)
                {
                    Item.SizeText = string.IsNullOrWhiteSpace(value) ? "Unknown" : value.Trim();
                    Item.Dn = PidMtoEngine.ParseDn(Item.SizeText) ?? Item.Dn;
                    MarkEdited(nameof(SizeText));
                    OnPropertyChanged(nameof(Dn));
                }
            }
        }

        public int? Dn
        {
            get => Item.Dn;
            set { if (Item.Dn != value) { Item.Dn = value; MarkEdited(); } }
        }

        public string LineNumber
        {
            get => Item.LineNumber;
            set { if (Item.LineNumber != value) { Item.LineNumber = value ?? string.Empty; MarkEdited(); } }
        }

        public string PipingSpec
        {
            get => Item.PipingSpec;
            set { if (Item.PipingSpec != value) { Item.PipingSpec = value ?? string.Empty; MarkEdited(); } }
        }

        public string Rating
        {
            get => Item.Rating;
            set { if (Item.Rating != value) { Item.Rating = value ?? string.Empty; MarkEdited(); } }
        }

        public string EndConnection
        {
            get => Item.EndConnection;
            set { if (Item.EndConnection != value) { Item.EndConnection = value ?? string.Empty; MarkEdited(); } }
        }

        public int Quantity
        {
            get => Item.Quantity;
            set { var q = value <= 0 ? 1 : value; if (Item.Quantity != q) { Item.Quantity = q; MarkEdited(); } }
        }

        public PidScopeStatus ScopeStatus
        {
            get => Item.ScopeStatus;
            set { if (Item.ScopeStatus != value) { Item.ScopeStatus = value; MarkEdited(); } }
        }

        public string SourceFile => Item.SourceFile;

        public int PageNumber => Item.PageNumber;

        public double Confidence => Item.Confidence;

        public string Notes
        {
            get => Item.Notes;
            set { if (Item.Notes != value) { Item.Notes = value ?? string.Empty; MarkEdited(); } }
        }

        private void MarkEdited([CallerMemberName] string? prop = null)
        {
            Item.IsManuallyEdited = true;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
            _onEdited?.Invoke();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
