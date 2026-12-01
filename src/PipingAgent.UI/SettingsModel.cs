using System.Collections.Generic;

namespace PipingAgent.UI
{
    public sealed class LanguageOption
    {
        public string Code { get; set; } = "vi";

        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;
    }

    public sealed class ProfileOption
    {
        public string Path { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;
    }

    public sealed class SystemSettingsDto
    {
        public string Language { get; set; } = "vi";

        public string DefaultOutputDirectory { get; set; } = string.Empty;

        public string DefaultPipeStandard { get; set; } = "AUTO";

        public int DefaultDn { get; set; } = 25;

        public bool AutoOpenResult { get; set; } = true;

        public bool ShowPortMarkers { get; set; } = false;

        public bool ReadBomAndCutList { get; set; } = true;

        public bool MatchContinuations { get; set; } = true;

        public string DefaultProfilePath { get; set; } = string.Empty;
    }

    public interface ISettingsHost
    {
        SystemSettingsDto LoadSettings();

        void SaveSettings(SystemSettingsDto settings);

        IReadOnlyList<ProfileOption> GetAvailableProfiles();

        string? PickFolder(string? initialFolder);

        void OpenAgentConfig();

        void OpenLogsFolder();
    }
}
