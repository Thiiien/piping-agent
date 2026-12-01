using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PipingAgent.AgentHost;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Tools;
using Xunit;

namespace Agent.Tests;

public class AgentLoopTests
{
    private static (ToolRegistry Registry, ToolContext Context) SetupTools()
    {
        var reg = new ToolRegistry();
        ReadOnlyTools.Register(reg);
        ProfileDraftTools.Register(reg);

        var entities = new List<SourceEntity>
        {
            new SourceEntity { Handle = "h1", Layer = "PIPE", Kind = SourceKind.Line, Points = new List<Point3> { new(0, 0, 0), new(1000, 0, 0) } },
            new SourceEntity { Handle = "h2", Layer = "DIMLINES", Kind = SourceKind.Line, Points = new List<Point3> { new(0, 50, 0), new(1000, 50, 0) } },
            new SourceEntity { Handle = "h3", Layer = "ISOTEXT", Kind = SourceKind.Text, Text = "1000", Center = new(500, 60, 0) },
        };

        var context = new ToolContext
        {
            Entities = entities,
            Summary = entities.Summarize(),
        };

        return (reg, context);
    }

    [Fact]
    public async Task RunAsync_DirectAnswer_StopsWithAnswerReason()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();
        mock.EnqueueText("Bản vẽ có 3 layer: PIPE, DIMLINES, ISOTEXT.");

        var logs = new List<object>();
        var loop = new AgentLoop(mock, reg, (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()), l => logs.Add(l), (_, _) => { });

        var req = new SessionRequest { Question = "Bản vẽ có những layer nào?" };
        var res = await loop.RunAsync(req, 10, CancellationToken.None);

        Assert.Equal("answer", res.StopReason);
        Assert.Contains("Bản vẽ có 3 layer", res.Answer);
        Assert.Equal(1, res.Steps);
        Assert.Equal(0, res.ToolCalls);
    }

    [Fact]
    public async Task RunAsync_ToolCallExecution_ExecutesToolAndAnswers()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();

        // Turn 1: Mô hình gọi drawing_list_layers
        mock.EnqueueToolCall("drawing_list_layers", new { limit = 10 });
        // Turn 2: Mô hình trả lời sau khi nhận kết quả
        mock.EnqueueText("Các layer gồm PIPE, DIMLINES và ISOTEXT.");

        var notifications = new List<string>();
        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            _ => { },
            (ev, payload) => notifications.Add(ev));

        var req = new SessionRequest { Question = "Liệt kê các layer" };
        var res = await loop.RunAsync(req, 10, CancellationToken.None);

        Assert.Equal("answer", res.StopReason);
        Assert.Equal(2, res.Steps);
        Assert.Equal(1, res.ToolCalls);
        Assert.Contains("PIPE", res.Answer);
        Assert.Contains("event.step", notifications);
    }

    [Fact]
    public async Task RunAsync_ProfileMode_ExecutesDraftWriteAndTest()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();

        // Turn 1: Khảo sát layers
        mock.EnqueueToolCall("drawing_list_layers", new { limit = 5 });

        // Turn 2: Viết hồ sơ nháp
        var profileJson = "{\"schemaVersion\":\"1.0\",\"id\":\"iso-draft\",\"pipeStandard\":\"ASME-B36.10\",\"roles\":[{\"role\":\"pipe_centerline\",\"match\":{\"layers\":[\"PIPE\"]}}]}";
        mock.EnqueueToolCall("profile_draft_write", new { profile_json = profileJson });

        // Turn 3: Chạy thử hồ sơ nháp
        mock.EnqueueToolCall("profile_draft_test", new { sample_limit = 5 });

        // Turn 4: Kết luận
        mock.EnqueueText("Đã khảo sát và đề xuất hồ sơ iso-draft thành công với tỷ lệ phân loại đạt yêu cầu.");

        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            _ => { },
            (_, _) => { });

        var req = new SessionRequest { Mode = "profile", Question = "Đề xuất hồ sơ cho bản vẽ này" };
        var res = await loop.RunAsync(req, 10, CancellationToken.None);

        Assert.Equal("answer", res.StopReason);
        Assert.Equal(4, res.Steps);
        Assert.Equal(3, res.ToolCalls);
        Assert.NotNull(context.DraftProfile);
        Assert.Equal("iso-draft", context.DraftProfile!.Id);
    }

    [Fact]
    public async Task RunAsync_MaxStepsExceeded_StopsGracefully()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();

        // Các lệnh gọi công cụ với đối số khác nhau để không kích hoạt lặp
        for (var i = 0; i < 5; i++)
        {
            mock.EnqueueToolCall("drawing_list_layers", new { limit = i + 1 }, callId: "c" + i);
        }

        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            _ => { },
            (_, _) => { });

        var req = new SessionRequest { Question = "Nhiều bước" };
        var res = await loop.RunAsync(req, 3, CancellationToken.None);

        Assert.Equal("max_steps", res.StopReason);
        Assert.Equal(3, res.Steps);
    }

    [Fact]
    public async Task RunAsync_RepeatedToolCall_StopsWithRepeatedReason()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();

        // 3 lần gọi cùng một công cụ với cùng đối số
        for (var i = 0; i < 3; i++)
        {
            mock.EnqueueToolCall("drawing_list_layers", new { limit = 2 }, callId: "c" + i);
        }

        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            _ => { },
            (_, _) => { });

        var req = new SessionRequest { Question = "Lặp" };
        var res = await loop.RunAsync(req, 5, CancellationToken.None);

        Assert.Equal("repeated_tool_call", res.StopReason);
        Assert.Contains("lặp", res.Answer);
    }

    [Fact]
    public async Task RunAsync_RefusalOrFilter_StopsWithRefused()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();
        mock.EnqueueTurn(new LlmTurn { FinishReason = "content_filter" });

        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            _ => { },
            (_, _) => { });

        var req = new SessionRequest { Question = "Nội dung nhạy cảm" };
        var res = await loop.RunAsync(req, 5, CancellationToken.None);

        Assert.Equal("refused", res.StopReason);
        Assert.Contains("từ chối", res.Answer);
    }

    [Fact]
    public async Task RunAsync_WithHistory_InjectsHistoryIntoMessages()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();
        mock.EnqueueText("Đã hiểu ngữ cảnh và thực hiện xong.");

        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            _ => { },
            (_, _) => { });

        var req = new SessionRequest
        {
            Question = "Vẽ tiếp con van nữa cách nó 5m",
            Context = "Bản vẽ Drawing1.dwg",
            History = new List<ChatMessageDto>
            {
                new ChatMessageDto { Role = "user", Content = "Vẽ cho tôi một van cổng DN100" },
                new ChatMessageDto { Role = "assistant", Content = "Đã vẽ van cổng DN100 tại tọa độ (0,0,0), Handle '2C5'." }
            }
        };

        var res = await loop.RunAsync(req, 5, CancellationToken.None);

        Assert.Equal("answer", res.StopReason);
        Assert.Single(mock.Requests);
        var messages = mock.Requests[0].Messages;
        Assert.True(messages.Count >= 5); // system prompt, context, user h1, assistant h1, user q
        var json = JsonSerializer.Serialize(messages, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.Contains("Vẽ cho tôi một van cổng DN100", json);
        Assert.Contains("Đã vẽ van cổng DN100 tại tọa độ (0,0,0)", json);
        Assert.Contains("Vẽ tiếp con van nữa cách nó 5m", json);
    }

    [Fact]
    public async Task RunAsync_HallucinatedMutation_InterceptedAndForcedToolCall()
    {
        var (reg, context) = SetupTools();
        var mock = new MockLlmProvider();

        // Bước 1: Mô hình ảo giác, trả về text "Đã vẽ thành công 1 gate valve 3D" mà không gọi tool
        mock.EnqueueText("Đã vẽ thành công 1 gate valve 3D mới.");

        // Bước 2: Sau khi bị Interceptor chấn chỉnh, mô hình gọi tool thật
        mock.EnqueueToolCall("drawing_get_summary", new { });

        // Bước 3: Mô hình trả về kết quả cuối
        mock.EnqueueText("Đã thực sự vẽ xong valve.");

        var logs = new List<object>();
        var loop = new AgentLoop(
            mock,
            reg,
            (name, args) => Task.FromResult(reg.Invoke(name, args, context).ToModelText()),
            l => logs.Add(l),
            (_, _) => { });

        var req = new SessionRequest { Question = "Vẽ cho tôi một gate valve 3D" };
        var res = await loop.RunAsync(req, 5, CancellationToken.None);

        Assert.Equal("answer", res.StopReason);
        Assert.Equal("Đã thực sự vẽ xong valve.", res.Answer);
        Assert.True(res.Steps >= 2);
        Assert.Equal(1, res.ToolCalls);

        // Kiểm tra log có bắt được hallucinated_mutation_intercepted
        var jsonLogs = JsonSerializer.Serialize(logs);
        Assert.Contains("hallucinated_mutation_intercepted", jsonLogs);
    }
}
