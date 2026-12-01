using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PipingAgent.Hosting
{
    /// <summary>
    /// Cài đặt hệ thống cấp người dùng, lưu tại <c>%LocalAppData%\PipingAgent\settings.json</c>.
    /// Hợp nhất với khóa <c>lastProfile</c> sẵn có của <c>ProfileStore</c> để không ghi đè lẫn nhau.
    /// </summary>
    public sealed class AppSettings
    {
        public const string FileName = "settings.json";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        public static string DefaultSettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PipingAgent",
            FileName);

        public static string DefaultOutputDirectoryPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PipingAgent",
            "Output");

        public string? LastProfile { get; set; }

        public string Language { get; set; } = "vi";

        public string? DefaultOutputDirectory { get; set; }

        public string DefaultPipeStandard { get; set; } = "AUTO";

        public int DefaultDn { get; set; } = 25;

        public bool AutoOpenResult { get; set; } = true;

        public bool ShowPortMarkers { get; set; } = false;

        public bool ReadBomAndCutList { get; set; } = true;

        public bool MatchContinuations { get; set; } = true;

        public static string NormalizeLanguage(string? language) =>
            string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language?.Trim(), "en-us", StringComparison.OrdinalIgnoreCase)
                ? "en"
                : "vi";

        public static AppSettings Defaults() => new AppSettings
        {
            Language = "vi",
            DefaultOutputDirectory = DefaultOutputDirectoryPath,
            DefaultPipeStandard = "AUTO",
            DefaultDn = 25,
            AutoOpenResult = true,
            ShowPortMarkers = false,
            ReadBomAndCutList = true,
            MatchContinuations = true,
        };

        public static AppSettings Load(string? customPath = null)
        {
            var path = string.IsNullOrWhiteSpace(customPath) ? DefaultSettingsPath : customPath!;
            var settings = Defaults();
            try
            {
                if (!File.Exists(path)) return settings;
                var json = File.ReadAllText(path, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded == null) return settings;

                settings.LastProfile = loaded.LastProfile;
                settings.Language = NormalizeLanguage(loaded.Language);
                if (!string.IsNullOrWhiteSpace(loaded.DefaultOutputDirectory))
                    settings.DefaultOutputDirectory = loaded.DefaultOutputDirectory;
                if (!string.IsNullOrWhiteSpace(loaded.DefaultPipeStandard))
                    settings.DefaultPipeStandard = loaded.DefaultPipeStandard;
                if (loaded.DefaultDn > 0)
                    settings.DefaultDn = loaded.DefaultDn;

                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    if (root.TryGetProperty("autoOpenResult", out var p1) && (p1.ValueKind == JsonValueKind.True || p1.ValueKind == JsonValueKind.False))
                        settings.AutoOpenResult = p1.GetBoolean();
                    if (root.TryGetProperty("showPortMarkers", out var p2) && (p2.ValueKind == JsonValueKind.True || p2.ValueKind == JsonValueKind.False))
                        settings.ShowPortMarkers = p2.GetBoolean();
                    if (root.TryGetProperty("readBomAndCutList", out var p3) && (p3.ValueKind == JsonValueKind.True || p3.ValueKind == JsonValueKind.False))
                        settings.ReadBomAndCutList = p3.GetBoolean();
                    if (root.TryGetProperty("matchContinuations", out var p4) && (p4.ValueKind == JsonValueKind.True || p4.ValueKind == JsonValueKind.False))
                        settings.MatchContinuations = p4.GetBoolean();
                }
            }
            catch
            {
                // Tệp cài đặt hỏng thì quay về mặc định.
            }

            return settings;
        }

        public static void Save(AppSettings settings, string? customPath = null)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var path = string.IsNullOrWhiteSpace(customPath) ? DefaultSettingsPath : customPath!;
            var copy = new AppSettings
            {
                LastProfile = string.IsNullOrWhiteSpace(settings.LastProfile) ? null : settings.LastProfile,
                Language = NormalizeLanguage(settings.Language),
                DefaultOutputDirectory = string.IsNullOrWhiteSpace(settings.DefaultOutputDirectory)
                    ? DefaultOutputDirectoryPath
                    : settings.DefaultOutputDirectory,
                DefaultPipeStandard = string.IsNullOrWhiteSpace(settings.DefaultPipeStandard)
                    ? "AUTO"
                    : settings.DefaultPipeStandard,
                DefaultDn = settings.DefaultDn > 0 ? settings.DefaultDn : 25,
                AutoOpenResult = settings.AutoOpenResult,
                ShowPortMarkers = settings.ShowPortMarkers,
                ReadBomAndCutList = settings.ReadBomAndCutList,
                MatchContinuations = settings.MatchContinuations,
            };

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(copy, JsonOptions), Encoding.UTF8);
        }

        public static void UpdateLastProfile(string? profilePath, string? customPath = null)
        {
            try
            {
                var current = Load(customPath);
                current.LastProfile = profilePath;
                Save(current, customPath);
            }
            catch
            {
                // Lỗi ghi đĩa không cản trở lệnh CAD.
            }
        }

        public static AppSettings UpdateLanguage(string? language, string? customPath = null)
        {
            var current = Load(customPath);
            current.Language = NormalizeLanguage(language);
            try
            {
                Save(current, customPath);
            }
            catch
            {
                // Vẫn áp dụng ngôn ngữ cho phiên làm việc hiện tại.
            }
            return current;
        }
    }
}
