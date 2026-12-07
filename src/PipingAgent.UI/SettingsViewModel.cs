using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace PipingAgent.UI
{
    public sealed class SettingsViewModel : INotifyPropertyChanged
    {
        private string _language = "vi";
        private string _defaultOutputDirectory = string.Empty;
        private string _defaultPipeStandard = "AUTO";
        private int _defaultDn = 25;
        private bool _autoOpenResult = true;
        private bool _showPortMarkers;
        private bool _readBomAndCutList = true;
        private bool _matchContinuations = true;
        private string _defaultProfilePath = string.Empty;

        public SettingsViewModel(ISettingsHost host)
        {
            Host = host ?? throw new ArgumentNullException(nameof(host));
            ProfileOptions = Host.GetAvailableProfiles() ?? Array.Empty<ProfileOption>();
            ApplyDto(Host.LoadSettings());
        }

        public ISettingsHost Host { get; }

        public IReadOnlyList<LanguageOption> LanguageOptions { get; } = new[]
        {
            new LanguageOption { Code = "vi", DisplayName = "Tiếng Việt (Vietnamese)" },
            new LanguageOption { Code = "en", DisplayName = "English (Tiếng Anh)" }
        };

        public IReadOnlyList<PipeSpecOption> PipeSpecOptions => BuildStudioViewModel.CreatePipeSpecOptions();

        public IReadOnlyList<ProfileOption> ProfileOptions { get; }

        public string Language
        {
            get => _language;
            set { _language = UiText.NormalizeCode(value); OnPropertyChanged(); }
        }

        public string DefaultOutputDirectory
        {
            get => _defaultOutputDirectory;
            set { _defaultOutputDirectory = value ?? string.Empty; OnPropertyChanged(); }
        }

        public string DefaultPipeStandard
        {
            get => _defaultPipeStandard;
            set { _defaultPipeStandard = string.IsNullOrWhiteSpace(value) ? "AUTO" : value; OnPropertyChanged(); }
        }

        public int DefaultDn
        {
            get => _defaultDn;
            set { _defaultDn = value > 0 ? value : 25; OnPropertyChanged(); }
        }

        public bool AutoOpenResult
        {
            get => _autoOpenResult;
            set { _autoOpenResult = value; OnPropertyChanged(); }
        }

        public bool ShowPortMarkers
        {
            get => _showPortMarkers;
            set { _showPortMarkers = value; OnPropertyChanged(); }
        }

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

        public string DefaultProfilePath
        {
            get => _defaultProfilePath;
            set { _defaultProfilePath = value ?? string.Empty; OnPropertyChanged(); }
        }

        public void ApplyDto(SystemSettingsDto dto)
        {
            if (dto == null) return;
            Language = dto.Language;
            DefaultOutputDirectory = !string.IsNullOrWhiteSpace(dto.DefaultOutputDirectory)
                ? dto.DefaultOutputDirectory
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", "Output");
            DefaultPipeStandard = dto.DefaultPipeStandard;
            DefaultDn = dto.DefaultDn > 0 ? dto.DefaultDn : 25;
            AutoOpenResult = dto.AutoOpenResult;
            ShowPortMarkers = dto.ShowPortMarkers;
            ReadBomAndCutList = dto.ReadBomAndCutList;
            MatchContinuations = dto.MatchContinuations;
            DefaultProfilePath = !string.IsNullOrWhiteSpace(dto.DefaultProfilePath)
                ? dto.DefaultProfilePath
                : (ProfileOptions.FirstOrDefault()?.Path ?? string.Empty);
        }

        public SystemSettingsDto ToDto() => new SystemSettingsDto
        {
            Language = Language,
            DefaultOutputDirectory = DefaultOutputDirectory,
            DefaultPipeStandard = DefaultPipeStandard,
            DefaultDn = DefaultDn > 0 ? DefaultDn : 25,
            AutoOpenResult = AutoOpenResult,
            ShowPortMarkers = ShowPortMarkers,
            ReadBomAndCutList = ReadBomAndCutList,
            MatchContinuations = MatchContinuations,
            DefaultProfilePath = DefaultProfilePath
        };

        public void Save()
        {
            var dto = ToDto();
            Host.SaveSettings(dto);
            UiText.SetLanguage(dto.Language);
        }

        public void ResetToDefaults()
        {
            ApplyDto(new SystemSettingsDto
            {
                Language = "vi",
                DefaultOutputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", "Output"),
                DefaultPipeStandard = "AUTO",
                DefaultDn = 25,
                AutoOpenResult = true,
                ShowPortMarkers = false,
                ReadBomAndCutList = true,
                MatchContinuations = true,
                DefaultProfilePath = ProfileOptions.FirstOrDefault()?.Path ?? string.Empty
            });
        }

        public void BrowseOutputFolder()
        {
            var picked = Host.PickFolder(DefaultOutputDirectory);
            if (!string.IsNullOrWhiteSpace(picked))
            {
                DefaultOutputDirectory = picked!;
            }
        }

        public void OpenAgentConfig() => Host.OpenAgentConfig();

        public void OpenLogsFolder() => Host.OpenLogsFolder();

        public Action? OpenLibraryHandler { get; set; }

        public void OpenLibraryManager() => OpenLibraryHandler?.Invoke();

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
