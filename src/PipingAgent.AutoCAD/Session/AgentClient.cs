using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using PipingAgent.Hosting;
using PipingAgent.Tools;

namespace PipingAgent.AutoCAD.Session
{
    /// <summary>
    /// Đầu plug-in của giao thức nội bộ, S7-06: khởi chạy Agent Host thành tiến trình riêng, kết nối named pipe, gửi phiên,
    /// nhận <c>tool.call</c> và chạy công cụ ngay trên luồng đang chờ, tức luồng chính của AutoCAD, có giới hạn thời gian.
    /// Agent Host chết thì phiên lỗi, AutoCAD không treo vì mọi chờ đợi đều có hạn.
    /// </summary>
    public sealed class AgentClient : IDisposable
    {
        private readonly Process _process;
        private readonly NamedPipeClientStream _pipe;
        private readonly JsonRpcPeer _peer;

        private AgentClient(Process process, NamedPipeClientStream pipe, JsonRpcPeer peer)
        {
            _process = process;
            _pipe = pipe;
            _peer = peer;
        }

        /// <summary>Đường dẫn tệp thực thi Agent Host: cấu hình, hoặc thư mục <c>agenthost</c> cạnh plug-in.</summary>
        public static string ResolveExe(AgentConfig config)
        {
            if (!string.IsNullOrEmpty(config.HostExePath) && File.Exists(config.HostExePath)) return config.HostExePath!;
            return Path.Combine(ProfileStore.PluginDirectory, "agenthost", "PipingAgent.AgentHost.exe");
        }

        public static AgentClient Start(AgentConfig config, string? drawingPath, TimeSpan connectTimeout)
        {
            var exe = ResolveExe(config);
            if (!File.Exists(exe)) throw new FileNotFoundException("Không thấy Agent Host. Dựng lại plug-in hoặc đặt hostExePath trong agent.json.", exe);
            var pipeName = "PipingAgent." + Guid.NewGuid().ToString("N");
            var args = $"--pipe {pipeName} --parent-pid {Process.GetCurrentProcess().Id}";
            if (!string.IsNullOrEmpty(drawingPath)) args += $" --drawing \"{drawingPath}\"";
            var process = Process.Start(new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exe)!,
            }) ?? throw new InvalidOperationException("Không khởi chạy được Agent Host.");

            var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            var deadline = DateTime.UtcNow + connectTimeout;
            while (true)
            {
                try
                {
                    pipe.Connect(500);
                    break;
                }
                catch (TimeoutException)
                {
                    if (process.HasExited)
                    {
                        var err = process.StandardError.ReadToEnd();
                        throw new InvalidOperationException($"Agent Host thoát với mã {process.ExitCode}. {err}".Trim());
                    }

                    if (DateTime.UtcNow > deadline) { TryKill(process); throw new TimeoutException("Agent Host không mở kênh trong thời hạn."); }
                }
            }

            var peer = new JsonRpcPeer(pipe);
            return new AgentClient(process, pipe, peer);
        }

        /// <summary>Chạy một phiên hỏi đáp. Công cụ được chạy bằng <paramref name="registry"/> trên <paramref name="context"/> ngay trên luồng này.</summary>
        public JsonElement RunSession(string question, string mode, string? sessionContext, ToolRegistry registry, ToolContext context, TimeSpan timeout, Action<string>? onStep, Action<string, JsonElement, long>? onToolCall, IReadOnlyList<ChatMessageDto>? history = null)
        {
            _peer.RequestHandler = (method, parameters) =>
            {
                if (method != "tool.call") throw new RpcException(-32601, "Không có phương thức " + method);
                var name = parameters?.GetProperty("name").GetString() ?? string.Empty;
                var args = parameters.HasValue && parameters.Value.TryGetProperty("args", out var a) ? a : JsonDocument.Parse("{}").RootElement;
                var sw = Stopwatch.StartNew();
                var result = registry.Invoke(name, args, context);
                try { onToolCall?.Invoke(name, args, sw.ElapsedMilliseconds); } catch { }
                JsonElement resElement;
                try
                {
                    resElement = JsonDocument.Parse(result.ToModelText()).RootElement;
                }
                catch
                {
                    resElement = JsonRpcPeer.ToElement(new { raw = result.ToModelText() });
                }
                return JsonRpcPeer.ToElement(new { result = resElement });
            };
            _peer.NotificationHandler = (method, parameters) =>
            {
                if (method == "event.step" && onStep != null)
                {
                    try
                    {
                        var tool = parameters.HasValue && parameters.Value.TryGetProperty("tool", out var t) ? t.GetString() : "?";
                        onStep(tool ?? "?");
                    }
                    catch
                    {
                        // Không làm đứt phiên khi callback giao diện gặp lỗi
                    }
                }
            };
            var reply = _peer.RequestAndPump("session.start", new { mode, question, context = sessionContext, history }, timeout);
            return reply.Result ?? JsonDocument.Parse("{}").RootElement;
        }

        /// <summary>Nhờ Agent Host gọi LLM trích xuất văn bản tài liệu thành JSON Catalog/PMS (ADR-0056).</summary>
        public ImportPreviewResult ExtractLibraryJson(string fileName, string text, LibraryKind? kindHint, TimeSpan timeout)
        {
            var reply = _peer.RequestAndPump("library.extract", new
            {
                fileName,
                text,
                kind = kindHint?.ToString().ToLowerInvariant(),
            }, timeout);

            if (!reply.Result.HasValue)
            {
                var res = new ImportPreviewResult();
                res.Errors.Add("Agent Host không trả về kết quả trích xuất.");
                return res;
            }

            return JsonRpcPeer.FromElement<ImportPreviewResult>(reply.Result) ?? new ImportPreviewResult();
        }

        /// <summary>Gọi Agent Host bóc tách một ảnh/ô lưới P&amp;ID bằng Multimodal Vision (ADR-0057).</summary>
        public (List<PipingAgent.Core.Pid.PidExtractedItem> Items, string ModelUsed, string? Error) ExtractPidTile(
            string fileName,
            int pageNumber,
            string prompt,
            string imagePath,
            string? legendImagePath,
            string? modelOverride,
            double tileX0,
            double tileY0,
            double tileX1,
            double tileY1,
            TimeSpan timeout)
        {
            var reply = _peer.RequestAndPump("pid.extract", new
            {
                fileName,
                pageNumber,
                prompt,
                imagePath,
                legendImagePath,
                model = modelOverride,
                tileX0,
                tileY0,
                tileX1,
                tileY1,
            }, timeout);

            if (reply.Error != null)
                return (new List<PipingAgent.Core.Pid.PidExtractedItem>(), modelOverride ?? string.Empty, reply.Error.Message);

            if (!reply.Result.HasValue)
                return (new List<PipingAgent.Core.Pid.PidExtractedItem>(), modelOverride ?? string.Empty, "Agent Host không trả về kết quả pid.extract.");

            var el = reply.Result.Value;
            var modelUsed = el.TryGetProperty("modelUsed", out var m) ? m.GetString() ?? string.Empty : string.Empty;
            var items = el.TryGetProperty("items", out var it)
                ? JsonSerializer.Deserialize<List<PipingAgent.Core.Pid.PidExtractedItem>>(it.GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                  ?? new List<PipingAgent.Core.Pid.PidExtractedItem>()
                : new List<PipingAgent.Core.Pid.PidExtractedItem>();
            return (items, modelUsed, null);
        }

        public void Dispose()
        {
            try { _peer.Notify("host.shutdown", null); } catch (Exception) { }
            try { _peer.Dispose(); _pipe.Dispose(); } catch (Exception) { }
            if (!_process.WaitForExit(1500)) TryKill(_process);
            _process.Dispose();
        }

        private static void TryKill(Process p)
        {
            try { if (!p.HasExited) p.Kill(); } catch (Exception) { }
        }
    }
}
