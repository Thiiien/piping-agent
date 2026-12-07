using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PipingAgent.Core.Pid
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PidDocumentCategory
    {
        Cover,
        RevisionLog,
        Legend,
        Diagram,
        Image
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PidScanMode
    {
        HighAccuracyTiles,
        FastFullPage
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PidItemCategory
    {
        Valve,
        InlineComponent,
        Instrument
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PidScopeStatus
    {
        InScope,
        ByOthers,
        Hold
    }

    /// <summary>Kế hoạch xử lý từng trang của tài liệu P&amp;ID sau bước phân loại nhanh.</summary>
    public sealed class PidPagePlan
    {
        public string FilePath { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public int PageNumber { get; set; }

        public PidDocumentCategory Category { get; set; }

        public bool Selected { get; set; }

        public double WidthPt { get; set; }

        public double HeightPt { get; set; }

        public int VectorTextLength { get; set; }

        public bool RequiresOcr { get; set; }

        public string SuggestedReason { get; set; } = string.Empty;

        [JsonIgnore]
        public string ExtractedText { get; set; } = string.Empty;
    }

    /// <summary>Một hạng mục cấu kiện hoặc khí cụ bóc tách từ P&amp;ID (chuẩn thuật ngữ Component/Instrument).</summary>
    public sealed class PidExtractedItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N").Substring(0, 8);

        public PidItemCategory Category { get; set; } = PidItemCategory.Valve;

        public string Type { get; set; } = string.Empty;

        public string Tag { get; set; } = string.Empty;

        public string SizeText { get; set; } = "Unknown";

        public int? Dn { get; set; }

        public string PipingSpec { get; set; } = string.Empty;

        public string LineNumber { get; set; } = string.Empty;

        public string Rating { get; set; } = string.Empty;

        public string EndConnection { get; set; } = string.Empty;

        public int Quantity { get; set; } = 1;

        public PidScopeStatus ScopeStatus { get; set; } = PidScopeStatus.InScope;

        public string SourceFile { get; set; } = string.Empty;

        public int PageNumber { get; set; }

        public double Confidence { get; set; } = 0.85;

        public string Notes { get; set; } = string.Empty;

        public double? NormCoordX { get; set; }

        public double? NormCoordY { get; set; }

        public bool IsManuallyEdited { get; set; }
    }

    /// <summary>Dòng tổng hợp MTO theo nhóm, loại, cỡ và quy cách.</summary>
    public sealed class PidSummaryRow
    {
        public PidItemCategory Category { get; set; }

        public string Type { get; set; } = string.Empty;

        public string SizeText { get; set; } = "Unknown";

        public int? Dn { get; set; }

        public string PipingSpec { get; set; } = string.Empty;

        public string Rating { get; set; } = string.Empty;

        public int TotalQuantity { get; set; }

        public string TagsPreview { get; set; } = string.Empty;
    }

    /// <summary>Phiên làm việc bóc tách P&amp;ID hoàn chỉnh có thể lưu/nạp lại dưới dạng .pid-mto.json.</summary>
    public sealed class PidScanSession
    {
        public string SchemaVersion { get; set; } = "1.0";

        public string CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToString("o");

        public string ProjectTitle { get; set; } = string.Empty;

        public List<string> SourceFiles { get; set; } = new List<string>();

        public PidScanMode Mode { get; set; } = PidScanMode.HighAccuracyTiles;

        public string VisionModelUsed { get; set; } = string.Empty;

        public List<PidExtractedItem> Items { get; set; } = new List<PidExtractedItem>();

        public List<string> Warnings { get; set; } = new List<string>();
    }
}
