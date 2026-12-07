using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Recognition;

namespace PipingAgent.UI
{
    /// <summary>
    /// Việc mà bảng điều khiển nhờ ứng dụng chủ làm. Bảng không gọi API CAD trực tiếp, S2-11,
    /// nên cùng một bảng dùng lại được cho Smart 3D ở mức tích hợp A, mục 6.12.1.
    /// </summary>
    public interface IHostActions
    {
        /// <summary>Tô sáng các đối tượng theo handle bằng đồ hoạ tạm thời, không đổi bản vẽ.</summary>
        void Highlight(IReadOnlyList<string> handles);

        void ClearHighlight();

        /// <summary>Phóng khung nhìn tới vùng này, mm.</summary>
        void ZoomTo(Box2 region);

        /// <summary>Quét lại bản vẽ đang mở với hồ sơ đang chọn.</summary>
        void Rescan();

        /// <summary>Mở hộp thoại chọn tệp hồ sơ, trả về đường dẫn hoặc null nếu huỷ.</summary>
        string? PickProfileFile();

        /// <summary>Bỏ qua một vấn đề với lý do, S5-10. Ứng dụng chủ ghi quyết định, chạy lại và cập nhật bảng.</summary>
        void WaiveIssue(string issueId, string reason);

        /// <summary>Chạy một lệnh của ứng dụng chủ, ví dụ PA_FIX, S5-08.</summary>
        void RunCommand(string command);

        /// <summary>Thử một mẫu nhãn trên chữ của bản vẽ đang mở, S5-13. Trả về dòng tóm tắt.</summary>
        string TestTagPattern(string regex);

        /// <summary>Ghi hồ sơ do trình soạn tạo ra tệp, hỏi đường dẫn. Trả về đường dẫn hoặc null.</summary>
        string? SaveProfileFile(string json);

        /// <summary>Khởi chạy phiên làm việc với Agent (hỏi đáp hoặc đề xuất hồ sơ), S8-08.</summary>
        void RunAgent(string mode, string? question);

        /// <summary>Duyệt và lưu hồ sơ quy ước nháp vào tệp, nạp vào phiên làm việc, S8-09.</summary>
        string? AcceptDraftProfile(string json);
    }

    public sealed class ChatMessageItem
    {
        public string Sender { get; set; } = string.Empty;

        public string Text { get; set; } = string.Empty;

        public string Timestamp { get; set; } = DateTime.Now.ToString("HH:mm:ss");

        public string Role { get; set; } = "user";

        public bool IsUser => Role == "user";

        public bool IsAgent => Role == "agent";

        public bool IsTool => Role == "tool";

        public bool IsError => Role == "error";

        public bool IsSystem => !IsUser && !IsAgent && !IsTool && !IsError;

        public string Badge =>
            IsUser ? "👤 Bạn" :
            IsAgent ? "🤖 Piping AI" :
            IsTool ? "⚙️ Công cụ CAD" :
            IsError ? "⚠️ Lỗi hệ thống" : "ℹ️ Hệ thống";

        public string DisplayHeader => $"{Badge} • {Timestamp}";
    }

    public sealed class DraftProfileSummaryItem : ObservableObject
    {
        public string ProfileId { get; set; } = string.Empty;

        public string PipeStandard { get; set; } = string.Empty;

        public int RolesCount { get; set; }

        public int BlocksCount { get; set; }

        public int TagPatternsCount { get; set; }

        public double ClassificationRatio { get; set; }

        public double TagMatchRatio { get; set; }

        public int UnlabeledRuns { get; set; }

        public int IssuesCount { get; set; }

        public string RawJson { get; set; } = string.Empty;

        public string ClassificationText => string.Format(CultureInfo.InvariantCulture, "{0:0.0%}", ClassificationRatio);

        public string TagMatchText => string.Format(CultureInfo.InvariantCulture, "{0:0.0%}", TagMatchRatio);

        public string Description =>
            string.Format(CultureInfo.InvariantCulture,
                "{0} ({1}): {2} vai trò, {3} block, {4} mẫu nhãn.\nChỉ số: Phân loại {5:0.0%}, Nhãn khớp {6:0.0%}, Chạy không nhãn {7}, Vấn đề {8}.",
                ProfileId, PipeStandard, RolesCount, BlocksCount, TagPatternsCount, ClassificationRatio, TagMatchRatio, UnlabeledRuns, IssuesCount);
    }

    public sealed class LineRow
    {
        public string Tag { get; set; } = string.Empty;

        public string Dn { get; set; } = string.Empty;

        public string Length { get; set; } = string.Empty;

        public int Runs { get; set; }

        public int Issues { get; set; }

        public List<string> Handles { get; set; } = new List<string>();

        public Box2? Region { get; set; }
    }

    /// <summary>Một layer hoặc block của bản vẽ và vai trò người dùng gán trong trình soạn hồ sơ, S5-12.</summary>
    public sealed class LayerRoleRow : ObservableObject
    {
        private string _role = EntityRoles.Unclassified;

        public string Name { get; set; } = string.Empty;

        public bool IsBlock { get; set; }

        public int Count { get; set; }

        public string Types { get; set; } = string.Empty;

        public string Role { get => _role; set => Set(ref _role, value); }
    }

    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return true;
        }

        protected void Raise([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed class RoleRow
    {
        public string Role { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        public int Count { get; set; }

        public string Share { get; set; } = string.Empty;
    }

    public sealed class LayerRowItem
    {
        public string Layer { get; set; } = string.Empty;

        public int Total { get; set; }

        public int Unclassified { get; set; }

        public string Share { get; set; } = string.Empty;

        public string Types { get; set; } = string.Empty;
    }

    public sealed class IssueRow
    {
        public string Id { get; set; } = string.Empty;

        public string Severity { get; set; } = string.Empty;

        public string Rule { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        public string Line { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string Suggestions { get; set; } = string.Empty;

        public List<string> Handles { get; set; } = new List<string>();

        public Box2? Region { get; set; }
    }

    public sealed class RunRow
    {
        public string Id { get; set; } = string.Empty;

        public string Line { get; set; } = string.Empty;

        public string Dn { get; set; } = string.Empty;

        public string Elevation { get; set; } = string.Empty;

        public string Tag { get; set; } = string.Empty;

        public string Method { get; set; } = string.Empty;

        public string Confidence { get; set; } = string.Empty;

        public string Length { get; set; } = string.Empty;

        public List<string> Handles { get; set; } = new List<string>();

        public Box2? Region { get; set; }
    }

    public sealed class ProfileChoice
    {
        public string Path { get; set; } = string.Empty;

        public string Label { get; set; } = string.Empty;

        public override string ToString() => Label;
    }

    /// <summary>Dữ liệu của bảng điều khiển. Không phụ thuộc WPF lẫn CAD, kiểm thử được bằng xUnit.</summary>
    public sealed class PanelViewModel : ObservableObject
    {
        private string _status = "Chưa có bản vẽ nào được quét. Gõ PA_SCAN hoặc bấm Quét.";
        private string _drawingName = string.Empty;
        private string _overviewSummary = string.Empty;
        private string _profileSummary = "Chưa chọn hồ sơ.";
        private string _profileErrors = string.Empty;
        private ProfileChoice? _selectedProfile;
        private RunRow? _selectedRun;
        private IssueRow? _selectedIssue;
        private bool _busy;
        private double _progress;
        private string _progressText = string.Empty;
        private string _buildPreview = string.Empty;
        private string _issueSeverityFilter = "Tất cả";
        private string _issueRuleFilter = string.Empty;
        private string _issueLineFilter = string.Empty;
        private string _issueStatusFilter = "Tất cả";
        private readonly List<IssueRow> _allIssues = new List<IssueRow>();
        private LineRow? _selectedLine;
        private string _waiveReason = string.Empty;
        private string _tagPatternText = string.Empty;
        private string _tagPatternResult = string.Empty;
        private string _editorProfileId = "ho-so-moi";
        private ILibraryHost? _libraryHost;
        private string _selectedLibraryScope = "workstation";
        private string _selectedLibraryKind = "auto";
        private string _importPageRange = string.Empty;
        private bool _hasImportPreview;
        private string _importSourcePath = string.Empty;
        private string _importPreviewKind = "catalog";
        private string _importPreviewFileName = string.Empty;
        private string _importPreviewSummary = string.Empty;
        private string _importPreviewWarnings = string.Empty;
        private string _importPreviewJson = string.Empty;
        private bool _importPreviewVerified;
        private string _libraryStatus = "Bấm 'Nạp lại' để xem các tệp Catalog, Spec (PMS) và Shape đang nạp.";
        private LibraryEntryDto? _selectedLibraryEntry;

        public PanelViewModel(IHostActions? host)
        {
            Host = host;
            try
            {
                System.Windows.Data.BindingOperations.EnableCollectionSynchronization(ChatMessages, _chatMessagesLock);
            }
            catch
            {
                // Cho môi trường kiểm thử unit không có WPF
            }
        }

        public IHostActions? Host { get; }

        public string Status { get => _status; set => Set(ref _status, value); }

        public string DrawingName { get => _drawingName; set => Set(ref _drawingName, value); }

        public string OverviewSummary { get => _overviewSummary; set => Set(ref _overviewSummary, value); }

        public ObservableCollection<RoleRow> Roles { get; } = new ObservableCollection<RoleRow>();

        public ObservableCollection<LayerRowItem> UnclassifiedLayers { get; } = new ObservableCollection<LayerRowItem>();

        /// <summary>Danh sách vấn đề sau khi lọc, S4-13. Lọc theo mức, mã luật, tuyến, trạng thái, kết hợp được.</summary>
        public ObservableCollection<IssueRow> Issues { get; } = new ObservableCollection<IssueRow>();

        public string[] SeverityChoices { get; } = { "Tất cả", "CHẶN", "CẢNH BÁO", "THÔNG TIN" };

        public string[] StatusChoices { get; } = { "Tất cả", "Mở", "Đã sửa", "Miễn trừ" };

        public string IssueSeverityFilter { get => _issueSeverityFilter; set { if (Set(ref _issueSeverityFilter, value)) ApplyIssueFilter(); } }

        public string IssueRuleFilter { get => _issueRuleFilter; set { if (Set(ref _issueRuleFilter, value)) ApplyIssueFilter(); } }

        public string IssueLineFilter { get => _issueLineFilter; set { if (Set(ref _issueLineFilter, value)) ApplyIssueFilter(); } }

        public string IssueStatusFilter { get => _issueStatusFilter; set { if (Set(ref _issueStatusFilter, value)) ApplyIssueFilter(); } }

        public int IssueTotal => _allIssues.Count;

        /// <summary>Xem trước số đối tượng sẽ dựng, S4-14, do ứng dụng chủ tính từ kế hoạch dựng.</summary>
        public string BuildPreview { get => _buildPreview; set => Set(ref _buildPreview, value); }

        public void ApplyIssueFilter()
        {
            Issues.Clear();
            foreach (var i in _allIssues)
            {
                if (IssueSeverityFilter != "Tất cả" && i.Severity != IssueSeverityFilter) continue;
                if (IssueRuleFilter.Length > 0 && i.Rule.IndexOf(IssueRuleFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (IssueLineFilter.Length > 0 && i.Line.IndexOf(IssueLineFilter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (IssueStatusFilter != "Tất cả" && i.Status != IssueStatusFilter) continue;
                Issues.Add(i);
            }

            Raise(nameof(IssueTotal));
        }

        public ObservableCollection<RunRow> Runs { get; } = new ObservableCollection<RunRow>();

        /// <summary>Thẻ Tuyến ống, S5-11: mỗi tuyến kèm DN, chiều dài, số vấn đề.</summary>
        public ObservableCollection<LineRow> Lines { get; } = new ObservableCollection<LineRow>();

        public LineRow? SelectedLine
        {
            get => _selectedLine;
            set
            {
                if (Set(ref _selectedLine, value) && value != null) Focus(value.Handles, value.Region);
            }
        }

        /// <summary>Lý do bỏ qua vấn đề đang chọn. Bắt buộc, FR-CHK-06.</summary>
        public string WaiveReason { get => _waiveReason; set => Set(ref _waiveReason, value); }

        public string WaiveSelected()
        {
            if (SelectedIssue == null) return "Chưa chọn vấn đề.";
            if (string.IsNullOrWhiteSpace(WaiveReason)) return "Phải nhập lý do mới bỏ qua được.";
            if (Host == null) return "Không có ứng dụng chủ.";
            Host.WaiveIssue(SelectedIssue.Id, WaiveReason.Trim());
            WaiveReason = string.Empty;
            return "Đã ghi quyết định bỏ qua.";
        }

        // Trình soạn hồ sơ, S5-12 và S5-13.
        public ObservableCollection<LayerRoleRow> EditorRows { get; } = new ObservableCollection<LayerRoleRow>();

        public string[] RoleChoices { get; } = EntityRoles.All.Concat(new[] { EntityRoles.Unclassified }).ToArray();

        public string EditorProfileId { get => _editorProfileId; set => Set(ref _editorProfileId, value); }

        public string TagPatternText { get => _tagPatternText; set => Set(ref _tagPatternText, value); }

        public string TagPatternResult { get => _tagPatternResult; set => Set(ref _tagPatternResult, value); }

        public void TestTagPattern()
        {
            TagPatternResult = Host == null ? "Không có ứng dụng chủ." : Host.TestTagPattern(TagPatternText);
        }

        /// <summary>Đổ layer và block của lần quét gần nhất vào trình soạn, giữ vai trò đã gán nếu tên trùng.</summary>
        public void LoadEditorRows(IEnumerable<LayerRoleRow> rows)
        {
            var previous = EditorRows.ToDictionary(r => (r.Name, r.IsBlock), r => r.Role);
            EditorRows.Clear();
            foreach (var r in rows)
            {
                if (previous.TryGetValue((r.Name, r.IsBlock), out var role)) r.Role = role;
                EditorRows.Add(r);
            }
        }

        /// <summary>Hồ sơ từ các vai trò đã gán và mẫu nhãn đã thử, dạng JSON để ghi ra tệp.</summary>
        public string BuildProfileJson()
        {
            var p = new ConventionProfile { Id = string.IsNullOrWhiteSpace(EditorProfileId) ? "ho-so-moi" : EditorProfileId.Trim(), Extends = "base-default", PipeStandard = "ASME-B36.10", FittingStandard = "ASME-B16.9" };
            foreach (var r in EditorRows.Where(r => r.Role != EntityRoles.Unclassified))
            {
                var match = r.IsBlock ? new EntityMatch { Block = r.Name } : new EntityMatch { Layer = r.Name };
                p.Roles.Add(new RoleRule { Role = r.Role, Match = match });
            }

            if (!string.IsNullOrWhiteSpace(TagPatternText))
            {
                p.TagPatterns.Add(new TagPattern { Name = "mau-1", Regex = TagPatternText.Trim(), ElevationDatum = ElevationDatum.CL });
            }

            return ProfileLoader.Serialize(p);
        }

        public string SaveEditorProfile()
        {
            if (Host == null) return "Không có ứng dụng chủ.";
            var errors = ProfileLoader.Parse(BuildProfileJson()).Errors;
            if (errors.Count > 0) return "Hồ sơ chưa hợp lệ: " + errors[0];
            var path = Host.SaveProfileFile(BuildProfileJson());
            return path == null ? "Đã huỷ." : "Đã ghi " + path;
        }

        // Thẻ Trò chuyện & Đề xuất hồ sơ, S8-08 và S8-09.
        private string _chatInput = string.Empty;
        private bool _isAgentRunning;
        private string _agentCurrentStep = string.Empty;
        private string _connectionStatusText = "🟢 MCP: 12 công cụ | Solar mini4 (Hermes)";
        private DraftProfileSummaryItem? _draftProfile;

        private readonly object _chatMessagesLock = new object();
        public ObservableCollection<ChatMessageItem> ChatMessages { get; } = new ObservableCollection<ChatMessageItem>();

        public string ChatInput { get => _chatInput; set => Set(ref _chatInput, value); }

        public bool IsAgentRunning { get => _isAgentRunning; set => Set(ref _isAgentRunning, value); }

        public string AgentCurrentStep { get => _agentCurrentStep; set => Set(ref _agentCurrentStep, value); }

        public string ConnectionStatusText { get => _connectionStatusText; set => Set(ref _connectionStatusText, value); }

        public DraftProfileSummaryItem? DraftProfile
        {
            get => _draftProfile;
            set
            {
                if (Set(ref _draftProfile, value)) Raise(nameof(HasDraftProfile));
            }
        }

        public bool HasDraftProfile => _draftProfile != null;

        public void SendChatMessage()
        {
            if (string.IsNullOrWhiteSpace(ChatInput) || IsAgentRunning) return;
            var q = ChatInput.Trim();
            ChatInput = string.Empty;
            AddChatMessage("Người dùng", q, "user");
            IsAgentRunning = true;
            AgentCurrentStep = "Đang gửi câu hỏi...";
            Host?.RunAgent("qa", q);
        }

        public void SendSuggestedQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query) || IsAgentRunning) return;
            ChatInput = query.Trim();
            SendChatMessage();
        }

        public void ClearChat()
        {
            lock (_chatMessagesLock)
            {
                ChatMessages.Clear();
            }
            AgentCurrentStep = string.Empty;
            DraftProfile = null;
        }

        public void ProposeProfile()
        {
            if (IsAgentRunning) return;
            AddChatMessage("Người dùng", "Đề xuất hồ sơ quy ước cho bản vẽ này.", "user");
            IsAgentRunning = true;
            AgentCurrentStep = "Bắt đầu khảo sát và đề xuất hồ sơ...";
            Host?.RunAgent("profile", "Khảo sát bản vẽ và đề xuất hồ sơ quy ước tối ưu.");
        }

        public void AcceptDraftProfile()
        {
            if (DraftProfile == null) return;
            var json = DraftProfile.RawJson;
            var res = Host?.AcceptDraftProfile(json);
            if (!string.IsNullOrEmpty(res))
            {
                AddChatMessage("Hệ thống", "Đã duyệt và áp dụng hồ sơ mới: " + res, "system");
                DraftProfile = null;
            }
        }

        public void RejectDraftProfile()
        {
            DraftProfile = null;
            AddChatMessage("Hệ thống", "Đã từ chối hồ sơ đề xuất.", "system");
        }

        public void AddChatMessage(string sender, string text, string? role = null)
        {
            var r = role;
            if (string.IsNullOrEmpty(r))
            {
                if (sender.IndexOf("Người dùng", StringComparison.OrdinalIgnoreCase) >= 0 || sender.IndexOf("User", StringComparison.OrdinalIgnoreCase) >= 0)
                    r = "user";
                else if (sender.IndexOf("Agent", StringComparison.OrdinalIgnoreCase) >= 0 || sender.IndexOf("AI", StringComparison.OrdinalIgnoreCase) >= 0)
                    r = "agent";
                else if (sender.IndexOf("Công cụ", StringComparison.OrdinalIgnoreCase) >= 0 || sender.IndexOf("Tool", StringComparison.OrdinalIgnoreCase) >= 0)
                    r = "tool";
                else if (sender.IndexOf("Lỗi", StringComparison.OrdinalIgnoreCase) >= 0 || sender.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                    r = "error";
                else
                    r = "system";
            }

            lock (_chatMessagesLock)
            {
                ChatMessages.Add(new ChatMessageItem
                {
                    Sender = sender,
                    Text = text,
                    Role = r!,
                    Timestamp = DateTime.Now.ToString("HH:mm:ss")
                });
            }
        }

        /// <summary>
        /// Trích xuất lịch sử các lượt hội thoại gần nhất (loại bỏ tool call và log hệ thống) phục vụ đàm thoại nhiều lượt (ADR-22).
        /// </summary>
        public List<(string Role, string Content)> GetRecentConversation(int maxTurns = 10)
        {
            lock (_chatMessagesLock)
            {
                var eligible = ChatMessages
                    .Where(m => (m.IsUser || m.IsAgent) && !string.IsNullOrWhiteSpace(m.Text))
                    .ToList();

                // Nếu tin nhắn cuối cùng là câu hỏi của người dùng vừa thêm vào (câu hỏi hiện tại đang xử lý), loại trừ nó ra khỏi lịch sử
                if (eligible.Count > 0 && eligible.Last().IsUser)
                {
                    eligible = eligible.Take(eligible.Count - 1).ToList();
                }

                return eligible
                    .Skip(Math.Max(0, eligible.Count - maxTurns))
                    .Select(m => (m.IsUser ? "user" : "assistant", m.Text))
                    .ToList();
            }
        }

        public void SetDraftProfile(string profileId, string pipeStandard, int rolesCount, int blocksCount, int tagPatternsCount, double classificationRatio, double tagMatchRatio, int unlabeledRuns, int issuesCount, string rawJson)
        {
            DraftProfile = new DraftProfileSummaryItem
            {
                ProfileId = profileId,
                PipeStandard = pipeStandard,
                RolesCount = rolesCount,
                BlocksCount = blocksCount,
                TagPatternsCount = tagPatternsCount,
                ClassificationRatio = classificationRatio,
                TagMatchRatio = tagMatchRatio,
                UnlabeledRuns = unlabeledRuns,
                IssuesCount = issuesCount,
                RawJson = rawJson,
            };
        }

        public ObservableCollection<ProfileChoice> Profiles { get; } = new ObservableCollection<ProfileChoice>();

        public ObservableCollection<string> LogLines { get; } = new ObservableCollection<string>();

        public string ProfileSummary { get => _profileSummary; set => Set(ref _profileSummary, value); }

        public string ProfileErrors { get => _profileErrors; set => Set(ref _profileErrors, value); }

        public ProfileChoice? SelectedProfile
        {
            get => _selectedProfile;
            set
            {
                if (Set(ref _selectedProfile, value)) ProfileSelected?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Người dùng vừa chọn hồ sơ khác. Ứng dụng chủ nạp hồ sơ và gọi <see cref="ShowProfile"/>.</summary>
        public event EventHandler? ProfileSelected;

        public bool Busy { get => _busy; set => Set(ref _busy, value); }

        public double Progress { get => _progress; set => Set(ref _progress, value); }

        public string ProgressText { get => _progressText; set => Set(ref _progressText, value); }

        public RunRow? SelectedRun
        {
            get => _selectedRun;
            set
            {
                if (Set(ref _selectedRun, value) && value != null) Focus(value.Handles, value.Region);
            }
        }

        public IssueRow? SelectedIssue
        {
            get => _selectedIssue;
            set
            {
                if (Set(ref _selectedIssue, value) && value != null) Focus(value.Handles, value.Region);
            }
        }

        public void ReportProgress(ProgressInfo info)
        {
            Progress = info.Fraction;
            ProgressText = info.Detail != null ? $"{info.Step}: {info.Detail}" : info.Step;
        }

        public void Focus(IReadOnlyList<string> handles, Box2? region)
        {
            if (Host == null) return;
            Host.ClearHighlight();
            if (region.HasValue) Host.ZoomTo(region.Value.Expand(Math.Max(region.Value.Width, region.Value.Height) * 0.25 + 500));
            if (handles.Count > 0) Host.Highlight(handles);
        }

        public void ShowProfile(ConventionProfile? profile, IEnumerable<ProfileError>? errors, string? path)
        {
            if (profile != null)
            {
                ProfileSummary = $"{profile.Id} v{profile.Version}: {profile.Roles.Count} quy tắc vai trò, {profile.TagPatterns.Count} mẫu nhãn, " +
                    $"{profile.ElevationPatterns.Count} mẫu cao độ, {profile.Blocks.Count} ánh xạ block. Tệp: {path}";
            }
            else
            {
                ProfileSummary = path != null ? $"Không nạp được hồ sơ {path}." : "Chưa chọn hồ sơ.";
            }

            ProfileErrors = errors == null ? string.Empty : string.Join(Environment.NewLine, errors.Select(e => e.ToString()));
        }

        /// <summary>Đổ kết quả nhận diện vào các thẻ. Gọi trên luồng giao diện.</summary>
        public void ShowResult(RecognitionResult result, string drawingName, IReadOnlyDictionary<string, Box2>? boundsByHandle = null, string? buildPreview = null)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            DrawingName = drawingName;
            BuildPreview = buildPreview ?? string.Empty;
            var r = result.Classification.Report;
            var m = result.Model;
            OverviewSummary = string.Format(CultureInfo.CurrentCulture,
                "{0} đối tượng, {1} chưa phân loại ({2:P1}). {3} tuyến, {4} đoạn chạy, {5} có nhãn. {6} vấn đề. {7:0.00} s.",
                r.Total, r.Unclassified, r.UnclassifiedRatio, m.Lines.Count, m.Runs.Count, m.Runs.Count(x => x.TagRef != null), m.Issues.Count, result.Elapsed.TotalSeconds);

            Roles.Clear();
            foreach (var kv in r.ByRole.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal))
            {
                Roles.Add(new RoleRow
                {
                    Role = kv.Key,
                    Label = RecognitionReport.RoleText(kv.Key),
                    Count = kv.Value,
                    Share = r.Total == 0 ? "0 %" : ((double)kv.Value / r.Total).ToString("P1", CultureInfo.CurrentCulture),
                });
            }

            UnclassifiedLayers.Clear();
            foreach (var l in r.Layers.Where(x => x.Unclassified > 0))
            {
                UnclassifiedLayers.Add(new LayerRowItem
                {
                    Layer = l.Layer,
                    Total = l.Total,
                    Unclassified = l.Unclassified,
                    Share = l.UnclassifiedRatio.ToString("P0", CultureInfo.CurrentCulture),
                    Types = string.Join(", ", l.UnclassifiedByType.OrderByDescending(t => t.Value).Take(4).Select(t => $"{t.Key} {t.Value}")),
                });
            }

            var lines = m.Lines.ToDictionary(l => l.Id, l => l.Tag, StringComparer.Ordinal);
            var runLine = m.Runs.ToDictionary(r => r.Id, r => lines.TryGetValue(r.LineId, out var t) ? t : string.Empty, StringComparer.Ordinal);
            _allIssues.Clear();
            foreach (var i in m.Issues.OrderBy(i => i.Severity).ThenBy(i => i.Id, StringComparer.Ordinal))
            {
                _allIssues.Add(new IssueRow
                {
                    Id = i.Id,
                    Severity = RecognitionReport.SeverityText(i.Severity),
                    Rule = i.RuleId,
                    Message = i.Message,
                    Line = string.Join(", ", i.Elements.Select(e => runLine.TryGetValue(e, out var t) ? t : string.Empty).Where(t => t.Length > 0).Distinct()),
                    Status = i.Status == IssueStatus.Open ? "Mở" : i.Status == IssueStatus.Fixed ? "Đã sửa" : "Miễn trừ",
                    Suggestions = string.Join("; ", i.Suggestions.Select(s => s.Label ?? s.Op.ToString())),
                    Handles = i.Sources.ToList(),
                    Region = RegionOf(i, m, boundsByHandle),
                });
            }

            ApplyIssueFilter();

            Runs.Clear();
            foreach (var run in m.Runs)
            {
                var length = 0.0;
                for (var k = 1; k < run.PlanPoints.Count; k++) length += run.PlanPoints[k - 1].DistanceTo(run.PlanPoints[k]);
                Runs.Add(new RunRow
                {
                    Id = run.Id,
                    Line = lines.TryGetValue(run.LineId, out var tag) ? tag : string.Empty,
                    Dn = run.Dn > 0 ? "DN" + run.Dn.ToString(CultureInfo.InvariantCulture) : string.Empty,
                    Elevation = run.Elevation.Datum == ElevationDatum.Unknown
                        ? string.Empty
                        : string.Format(CultureInfo.InvariantCulture, "{0:0} {1}", run.Elevation.Raw, run.Elevation.Datum),
                    Tag = run.TagRef?.Text ?? string.Empty,
                    Method = run.TagRef?.By ?? string.Empty,
                    Confidence = run.TagRef?.Confidence?.ToString("0.00", CultureInfo.InvariantCulture) ?? string.Empty,
                    Length = string.Format(CultureInfo.InvariantCulture, "{0:0.0} m", length / 1000.0),
                    Handles = run.Prov?.Sources.ToList() ?? new List<string>(),
                    Region = run.PlanPoints.Count > 0 ? Box2.FromPoints(run.PlanPoints) : (Box2?)null,
                });
            }

            Lines.Clear();
            foreach (var line in m.Lines.OrderBy(l => l.Tag, StringComparer.OrdinalIgnoreCase))
            {
                var runs = m.Runs.Where(r => r.LineId == line.Id).ToList();
                var runIds = new HashSet<string>(runs.Select(r => r.Id), StringComparer.Ordinal);
                var length = m.Segments.Where(s => s.LineId == line.Id).Sum(s => s.Length);
                if (length <= 0) length = runs.Sum(r => r.PlanPoints.Zip(r.PlanPoints.Skip(1), (a, b) => a.DistanceTo(b)).Sum());
                var pts = runs.SelectMany(r => r.PlanPoints).ToList();
                Lines.Add(new LineRow
                {
                    Tag = line.Tag,
                    Dn = string.Join(", ", runs.Where(r => r.Dn > 0).Select(r => r.Dn).Distinct().OrderBy(d => d).Select(d => "DN" + d)),
                    Length = string.Format(CultureInfo.InvariantCulture, "{0:0.0} m", length / 1000.0),
                    Runs = runs.Count,
                    Issues = m.Issues.Count(i => i.Status == IssueStatus.Open && i.Elements.Any(runIds.Contains)),
                    Handles = runs.SelectMany(r => r.Prov?.Sources ?? new List<string>()).Distinct().ToList(),
                    Region = pts.Count > 0 ? Box2.FromPoints(pts) : (Box2?)null,
                });
            }

            Status = result.Cancelled ? "Đã hủy giữa chừng, kết quả không đầy đủ." : $"Đã quét {drawingName}.";
        }

        public void SetLog(IEnumerable<string> lines)
        {
            LogLines.Clear();
            foreach (var l in lines) LogLines.Add(l);
        }

        private static Box2? RegionOf(Issue issue, PipingModel model, IReadOnlyDictionary<string, Box2>? boundsByHandle)
        {
            Box2? box = null;
            if (boundsByHandle != null)
            {
                foreach (var h in issue.Sources)
                {
                    if (boundsByHandle.TryGetValue(h, out var b)) box = box.HasValue ? box.Value.Union(b) : b;
                }
            }

            foreach (var id in issue.Elements)
            {
                var run = model.Runs.FirstOrDefault(x => x.Id == id);
                if (run != null && run.PlanPoints.Count > 0)
                {
                    var b = Box2.FromPoints(run.PlanPoints);
                    box = box.HasValue ? box.Value.Union(b) : b;
                }
            }

            if (!box.HasValue && issue.Position.HasValue) box = Box2.Around(issue.Position.Value.Plan, 1000);
            return box;
        }

        // --- Thư viện Catalog / PMS / Shape (ADR-0056) ---

        public ILibraryHost? LibraryHost
        {
            get => _libraryHost;
            set { _libraryHost = value; RefreshLibraries(); }
        }

        public ObservableCollection<LibraryEntryDto> LibraryEntries { get; } = new ObservableCollection<LibraryEntryDto>();

        public IReadOnlyList<LibraryScopeOption> LibraryScopeOptions { get; } = new[]
        {
            new LibraryScopeOption { Code = "workstation", DisplayName = UiText.T("Cá nhân (%LOCALAPPDATA%)", "Workstation (%LOCALAPPDATA%)") },
            new LibraryScopeOption { Code = "company", DisplayName = UiText.T("Công ty (%PROGRAMDATA%)", "Company (%PROGRAMDATA%)") },
            new LibraryScopeOption { Code = "project", DisplayName = UiText.T("Riêng dự án (cạnh .dwg)", "Project (next to .dwg)") },
        };

        public IReadOnlyList<LibraryKindOption> LibraryKindOptions { get; } = new[]
        {
            new LibraryKindOption { Code = "auto", DisplayName = UiText.T("Tự nhận diện", "Auto-detect") },
            new LibraryKindOption { Code = "catalog", DisplayName = "Catalog (mm)" },
            new LibraryKindOption { Code = "pms", DisplayName = "Spec (PMS)" },
            new LibraryKindOption { Code = "shape", DisplayName = "Shape Recipe" },
        };

        public string SelectedLibraryScope { get => _selectedLibraryScope; set => Set(ref _selectedLibraryScope, string.IsNullOrWhiteSpace(value) ? "workstation" : value); }

        public string SelectedLibraryKind { get => _selectedLibraryKind; set => Set(ref _selectedLibraryKind, string.IsNullOrWhiteSpace(value) ? "auto" : value); }

        public string ImportPageRange { get => _importPageRange; set => Set(ref _importPageRange, value ?? string.Empty); }

        public bool HasImportPreview { get => _hasImportPreview; set => Set(ref _hasImportPreview, value); }

        public string ImportSourcePath { get => _importSourcePath; set => Set(ref _importSourcePath, value ?? string.Empty); }

        public string ImportPreviewKind { get => _importPreviewKind; set => Set(ref _importPreviewKind, value ?? "catalog"); }

        public string ImportPreviewFileName { get => _importPreviewFileName; set => Set(ref _importPreviewFileName, value ?? string.Empty); }

        public string ImportPreviewSummary { get => _importPreviewSummary; set => Set(ref _importPreviewSummary, value ?? string.Empty); }

        public string ImportPreviewWarnings { get => _importPreviewWarnings; set => Set(ref _importPreviewWarnings, value ?? string.Empty); }

        public string ImportPreviewJson { get => _importPreviewJson; set => Set(ref _importPreviewJson, value ?? string.Empty); }

        public string LibraryStatus { get => _libraryStatus; set => Set(ref _libraryStatus, value ?? string.Empty); }

        public LibraryEntryDto? SelectedLibraryEntry { get => _selectedLibraryEntry; set => Set(ref _selectedLibraryEntry, value); }

        public void RefreshLibraries()
        {
            LibraryEntries.Clear();
            if (LibraryHost == null) return;
            foreach (var item in LibraryHost.ListLibraryEntries())
            {
                LibraryEntries.Add(item);
            }
            LibraryStatus = $"Đang nạp {LibraryEntries.Count(e => e.Enabled)}/{LibraryEntries.Count} tệp thư viện (Catalog / PMS / Shape).";
        }

        public void ReloadLibrariesFromDisk()
        {
            if (LibraryHost == null) return;
            LibraryHost.ReloadLibraries();
            RefreshLibraries();
            LibraryStatus = $"Đã nạp nóng lại {LibraryEntries.Count(e => e.Enabled)} tệp từ 4 tầng thư viện.";
        }

        public void PickAndPrepareImport()
        {
            if (LibraryHost == null) return;
            var path = LibraryHost.PickLibrarySourceFile();
            if (string.IsNullOrWhiteSpace(path)) return;
            PrepareImportFile(path!);
        }

        public void PrepareImportFile(string filePath)
        {
            if (LibraryHost == null || string.IsNullOrWhiteSpace(filePath)) return;
            var kindHint = SelectedLibraryKind == "auto" ? null : SelectedLibraryKind;
            var preview = LibraryHost.PrepareLibraryImport(filePath, kindHint, string.IsNullOrWhiteSpace(ImportPageRange) ? null : ImportPageRange.Trim());
            if (!preview.Ok)
            {
                HasImportPreview = false;
                LibraryStatus = preview.Errors.Count > 0 ? string.Join(" ", preview.Errors) : "Không đọc được tệp nguồn.";
                return;
            }

            ImportSourcePath = preview.SourcePath;
            ImportPreviewKind = preview.KindCode;
            ImportPreviewFileName = preview.SuggestedFileName;
            ImportPreviewSummary = preview.Summary;
            ImportPreviewWarnings = preview.Warnings.Count > 0 ? string.Join("\n", preview.Warnings) : string.Empty;
            ImportPreviewJson = preview.GeneratedJson;
            _importPreviewVerified = preview.Verified;
            HasImportPreview = true;
            LibraryStatus = "Kiểm tra bảng xem trước bên dưới rồi bấm 'Lưu & Nạp nóng'.";
        }

        public void CommitImport()
        {
            if (LibraryHost == null || !HasImportPreview || string.IsNullOrWhiteSpace(ImportPreviewJson)) return;
            try
            {
                var savedPath = LibraryHost.SaveLibraryImport(
                    SelectedLibraryScope,
                    ImportPreviewKind,
                    ImportPreviewFileName,
                    ImportPreviewJson,
                    System.IO.Path.GetFileName(ImportSourcePath),
                    _importPreviewVerified);
                HasImportPreview = false;
                RefreshLibraries();
                LibraryStatus = $"Đã lưu & nạp nóng: {savedPath}";
            }
            catch (Exception ex)
            {
                LibraryStatus = $"Lỗi lưu thư viện: {ex.Message}";
            }
        }

        public void CancelImport()
        {
            HasImportPreview = false;
            ImportPreviewJson = string.Empty;
            ImportPreviewWarnings = string.Empty;
            LibraryStatus = "Đã hủy xem trước nạp tài liệu.";
        }

        public void ToggleEntryEnabled(LibraryEntryDto entry, bool enabled)
        {
            if (LibraryHost == null || entry == null) return;
            LibraryHost.SetLibraryEntryEnabled(entry, enabled);
            RefreshLibraries();
            LibraryStatus = enabled ? $"Đã bật '{entry.FileName}' và nạp nóng." : $"Đã tạm tắt '{entry.FileName}'.";
        }

        public void RemoveSelectedEntry()
        {
            if (LibraryHost == null || SelectedLibraryEntry == null) return;
            var target = SelectedLibraryEntry;
            if (!target.IsEditable)
            {
                LibraryStatus = "Không thể xóa tệp mặc định đi kèm gói cài; hãy bỏ tick để tạm tắt.";
                return;
            }
            if (LibraryHost.RemoveLibraryEntry(target))
            {
                RefreshLibraries();
                LibraryStatus = $"Đã gỡ tệp '{target.FileName}' và nạp lại thư viện.";
            }
        }

        public void ExportLibraryTemplate(string format)
        {
            if (LibraryHost == null) return;
            var kind = SelectedLibraryKind == "pms" ? "pms" : "catalog";
            var ext = format.ToLowerInvariant() == "xlsx" ? "xlsx" : "csv";
            var defName = $"mau-{kind}.{ext}";
            var filter = ext == "xlsx" ? "Excel (*.xlsx)|*.xlsx" : "CSV (*.csv)|*.csv";
            var targetPath = LibraryHost.PickTemplateSavePath(defName, filter);
            if (string.IsNullOrWhiteSpace(targetPath)) return;
            LibraryHost.ExportTemplate(kind, ext, targetPath!);
            LibraryStatus = $"Đã xuất tệp mẫu tại: {targetPath}";
        }

        public void OpenActiveLibraryFolder()
        {
            if (LibraryHost == null) return;
            var kind = SelectedLibraryKind == "auto" ? "catalog" : SelectedLibraryKind;
            LibraryHost.OpenLibraryFolder(SelectedLibraryScope, kind);
        }
    }
}
