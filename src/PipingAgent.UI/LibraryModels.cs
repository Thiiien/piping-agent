using System;
using System.Collections.Generic;

namespace PipingAgent.UI
{
    public sealed class LibraryScopeOption
    {
        public string Code { get; set; } = "workstation";

        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;
    }

    public sealed class LibraryKindOption
    {
        public string Code { get; set; } = "auto";

        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;
    }

    public sealed class LibraryEntryDto : ObservableObject
    {
        private bool _enabled = true;

        public string ScopeCode { get; set; } = string.Empty;

        public string ScopeDisplay { get; set; } = string.Empty;

        public string KindCode { get; set; } = string.Empty;

        public string KindDisplay { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public string FilePath { get; set; } = string.Empty;

        public string DirectoryPath { get; set; } = string.Empty;

        public bool Enabled
        {
            get => _enabled;
            set => Set(ref _enabled, value);
        }

        public bool IsEditable { get; set; }

        public bool Verified { get; set; }

        public string VerifiedText => Verified ? "Đã kiểm" : "Chưa kiểm / Ngoài";

        public string Summary { get; set; } = string.Empty;

        public string? SourceDocument { get; set; }
    }

    public sealed class LibraryPreviewDto
    {
        public bool Ok { get; set; }

        public string KindCode { get; set; } = "catalog";

        public string SourcePath { get; set; } = string.Empty;

        public string SuggestedFileName { get; set; } = string.Empty;

        public string Summary { get; set; } = string.Empty;

        public string GeneratedJson { get; set; } = string.Empty;

        public bool Verified { get; set; }

        public List<string> Warnings { get; } = new List<string>();

        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>Giao tiếp trừu tượng để bảng điều khiển WPF quản lý thư viện Catalog / PMS / Shape ở ứng dụng chủ (ADR-0056).</summary>
    public interface ILibraryHost
    {
        IReadOnlyList<LibraryEntryDto> ListLibraryEntries();

        LibraryPreviewDto PrepareLibraryImport(string filePath, string? kindCode, string? pageRange);

        string SaveLibraryImport(string scopeCode, string kindCode, string fileName, string jsonContent, string? sourceDocument, bool verified);

        void SetLibraryEntryEnabled(LibraryEntryDto entry, bool enabled);

        bool RemoveLibraryEntry(LibraryEntryDto entry);

        void ReloadLibraries();

        string? PickLibrarySourceFile();

        string? PickTemplateSavePath(string defaultFileName, string filter);

        void ExportTemplate(string kindCode, string format, string targetPath);

        void OpenLibraryFolder(string scopeCode, string kindCode);
    }
}
