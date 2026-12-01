using System;

namespace PipingAgent.Tools
{
    /// <summary>
    /// Bản ghi một lượt tin nhắn trong lịch sử đàm thoại nhiều lượt (ADR-22).
    /// </summary>
    public sealed class ChatMessageDto
    {
        public string Role { get; set; } = "user";

        public string Content { get; set; } = string.Empty;
    }

    /// <summary>
    /// Bản ghi thao tác thực thể vừa được tạo hoặc biến đổi trong phiên làm việc hiện tại (ADR-22).
    /// </summary>
    public sealed class RecentComponentAction
    {
        public string Handle { get; set; } = string.Empty;

        public string Kind { get; set; } = string.Empty;

        public string? Subtype { get; set; }

        public int? Dn { get; set; }

        public string? Standard { get; set; }

        public string? Rating { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Z { get; set; }

        public string? Mode { get; set; }

        public DateTime Timestamp { get; set; } = DateTime.Now;
    }
}
