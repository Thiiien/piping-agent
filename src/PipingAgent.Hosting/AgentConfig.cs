using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PipingAgent.Hosting
{
    /// <summary>
    /// Cấu hình kết nối mô hình ngôn ngữ, S7-07 và S7-09: ba cấp máy, người dùng, dự án; cấp sau ghi đè cấp trước theo từng trường.
    /// Khoá truy cập không nằm trong tệp ở dạng đọc được: lưu bằng DPAPI theo người dùng Windows, hoặc tên biến môi trường.
    /// </summary>
    public sealed class AgentConfig
    {
        public const string FileName = "agent.json";

        /// <summary><c>openai-compatible</c> hoặc <c>off</c>.</summary>
        public string? Provider { get; set; }

        /// <summary>Điểm cuối gốc, ví dụ <c>http://127.0.0.1:8645/v1</c> của Hermes proxy.</summary>
        public string? Endpoint { get; set; }

        public string? Model { get; set; }

        /// <summary>Mô hình Vision tùy chọn dùng khi quét ảnh bản vẽ P&amp;ID (để trống = dùng <see cref="Model"/>).</summary>
        public string? VisionModel { get; set; }

        /// <summary>Khoá đã mã hoá bằng DPAPI người dùng hiện tại, base64. Chỉ giải mã được trên cùng tài khoản Windows.</summary>
        public string? ApiKeyProtected { get; set; }

        /// <summary>Tên biến môi trường chứa khoá, thay cho <see cref="ApiKeyProtected"/>.</summary>
        public string? ApiKeyEnv { get; set; }

        public int? MaxSteps { get; set; }

        public int? MaxOutputTokens { get; set; }

        public int? TimeoutSec { get; set; }

        public double? Temperature { get; set; }

        /// <summary>Cho phép Agent đề xuất và thực hiện các thao tác can thiệp thay đổi bản vẽ (Action Tools), mặc định false.</summary>
        public bool? AllowAction { get; set; }

        /// <summary>Đường dẫn tệp thực thi Agent Host, mặc định thư mục <c>agenthost</c> cạnh plug-in.</summary>
        public string? HostExePath { get; set; }

        [JsonIgnore]
        public List<string> LoadedFrom { get; } = new List<string>();

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        public static string MachinePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PipingAgent", FileName);

        public static string UserPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", FileName);

        public static string ProjectPath(string? drawingPath) =>
            string.IsNullOrEmpty(drawingPath) ? string.Empty : Path.Combine(Path.GetDirectoryName(drawingPath) ?? ".", "pipingagent." + FileName);

        /// <summary>Đọc ba cấp và gộp. Tệp thiếu thì bỏ qua, tệp hỏng thì ghi vào <see cref="LoadedFrom"/> kèm chữ lỗi và bỏ qua.</summary>
        public static AgentConfig Load(string? drawingPath = null)
        {
            var merged = Defaults();
            foreach (var path in new[] { MachinePath, UserPath, ProjectPath(drawingPath) })
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                try
                {
                    var layer = JsonSerializer.Deserialize<AgentConfig>(File.ReadAllText(path, Encoding.UTF8), Options);
                    if (layer == null) continue;
                    merged.Merge(layer);
                    merged.LoadedFrom.Add(path);
                }
                catch (Exception ex)
                {
                    merged.LoadedFrom.Add(path + " (lỗi: " + ex.Message + ")");
                }
            }

            return merged;
        }

        public static AgentConfig Defaults() => new AgentConfig
        {
            Provider = "off",
            Endpoint = "http://127.0.0.1:8645/v1",
            Model = "anthropic/claude-sonnet-5.5",
            MaxSteps = 20,
            MaxOutputTokens = 4000,
            TimeoutSec = 180,
            Temperature = 0,
            AllowAction = false,
        };

        public void Merge(AgentConfig other)
        {
            if (other.Provider != null) Provider = other.Provider;
            if (other.Endpoint != null) Endpoint = other.Endpoint;
            if (other.Model != null) Model = other.Model;
            if (other.VisionModel != null) VisionModel = other.VisionModel;
            if (other.ApiKeyProtected != null) ApiKeyProtected = other.ApiKeyProtected;
            if (other.ApiKeyEnv != null) ApiKeyEnv = other.ApiKeyEnv;
            if (other.MaxSteps.HasValue) MaxSteps = other.MaxSteps;
            if (other.MaxOutputTokens.HasValue) MaxOutputTokens = other.MaxOutputTokens;
            if (other.TimeoutSec.HasValue) TimeoutSec = other.TimeoutSec;
            if (other.Temperature.HasValue) Temperature = other.Temperature;
            if (other.AllowAction.HasValue) AllowAction = other.AllowAction;
            if (other.HostExePath != null) HostExePath = other.HostExePath;
        }

        public bool Enabled => string.Equals(Provider, "openai-compatible", StringComparison.OrdinalIgnoreCase);

        [JsonIgnore]
        public string EffectiveVisionModel => !string.IsNullOrWhiteSpace(VisionModel) ? VisionModel! : (Model ?? string.Empty);

        /// <summary>Khoá ở dạng rõ, chỉ giữ trong bộ nhớ. Không ghi vào nhật ký.</summary>
        public string ResolveApiKey()
        {
            if (!string.IsNullOrEmpty(ApiKeyEnv))
            {
                var v = Environment.GetEnvironmentVariable(ApiKeyEnv);
                if (!string.IsNullOrEmpty(v)) return v!;
            }

            if (!string.IsNullOrEmpty(ApiKeyProtected))
            {
                try
                {
                    return Unprotect(ApiKeyProtected!);
                }
                catch (CryptographicException)
                {
                    return string.Empty;
                }
            }

            return string.Empty;
        }

        public static string Protect(string plain) =>
            Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain ?? string.Empty), Entropy, DataProtectionScope.CurrentUser));

        public static string Unprotect(string protectedBase64) =>
            Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedBase64), Entropy, DataProtectionScope.CurrentUser));

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PipingAgent.agent.json.v1");

        /// <summary>Ghi một cấp. Chỉ ghi các trường có giá trị.</summary>
        public static void Save(string path, AgentConfig layer)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(layer, Options), new UTF8Encoding(false));
        }

        public static AgentConfig? ReadLayer(string path) =>
            File.Exists(path) ? JsonSerializer.Deserialize<AgentConfig>(File.ReadAllText(path, Encoding.UTF8), Options) : null;

        public string Describe() =>
            $"provider={Provider}, endpoint={Endpoint}, model={Model}, visionModel={(string.IsNullOrWhiteSpace(VisionModel) ? "(mặc định)" : VisionModel)}, key={(string.IsNullOrEmpty(ApiKeyProtected) && string.IsNullOrEmpty(ApiKeyEnv) ? "không" : "có")}, maxSteps={MaxSteps}, nguồn: {(LoadedFrom.Count == 0 ? "mặc định" : string.Join("; ", LoadedFrom))}";

        public static void SaveUserVisionModel(string? visionModel)
        {
            var layer = ReadLayer(UserPath) ?? new AgentConfig();
            layer.VisionModel = string.IsNullOrWhiteSpace(visionModel) ? null : visionModel!.Trim();
            Save(UserPath, layer);
        }

        /// <summary>Truy vấn danh sách mô hình hỗ trợ ảnh (Vision) từ điểm cuối <c>/models</c> kiểu OpenAI.</summary>
        public static List<string> FetchAvailableVisionModels(AgentConfig config, int timeoutMs = 4000)
        {
            var result = new List<string>();
            if (config == null || !config.Enabled || string.IsNullOrWhiteSpace(config.Endpoint)) return result;

            try
            {
                var url = config.Endpoint!.TrimEnd('/') + "/models";
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                var key = config.ResolveApiKey();
                req.Headers["Authorization"] = "Bearer " + (string.IsNullOrEmpty(key) ? "none" : key);

                using var resp = (HttpWebResponse)req.GetResponse();
                using var stream = resp.GetResponseStream();
                if (stream == null) return result;
                using var doc = JsonDocument.Parse(stream);
                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                    return result;

                var visionIds = new List<string>();
                var allIds = new List<string>();
                foreach (var item in data.EnumerateArray())
                {
                    if (!item.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.String) continue;
                    var id = idEl.GetString();
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    allIds.Add(id!);

                    if (item.TryGetProperty("architecture", out var arch) &&
                        arch.TryGetProperty("input_modalities", out var mods) &&
                        mods.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var m in mods.EnumerateArray())
                        {
                            if (string.Equals(m.GetString(), "image", StringComparison.OrdinalIgnoreCase))
                            {
                                visionIds.Add(id!);
                                break;
                            }
                        }
                    }
                }

                var chosen = visionIds.Count > 0 ? visionIds : allIds;
                var preferred = new[]
                {
                    "stealth/tinsel-alpha",
                    "qwen/qwen3.7-flash",
                    "openai/gpt-5-nano",
                    "google/gemini-3.8-flash",
                    "google/gemini-3.5-flash-lite",
                    "anthropic/claude-sonnet-5",
                };

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in preferred)
                {
                    var hit = chosen.FirstOrDefault(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
                    if (hit != null && seen.Add(hit)) result.Add(hit);
                }
                foreach (var id in chosen.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (seen.Add(id)) result.Add(id);
                }
            }
            catch
            {
                // Bỏ qua lỗi mạng khi lấy gợi ý model; người dùng vẫn nhập tay được.
            }

            return result;
        }
    }
}
