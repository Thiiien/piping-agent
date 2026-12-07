using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PipingAgent.Core.Pms
{
    /// <summary>Tệp dữ liệu Piping Material Specification (PMS) theo dự án hoặc công ty (ADR-0055).</summary>
    public sealed class PmsFile
    {
        [JsonRequired]
        public string SchemaVersion { get; set; } = CoreInfo.PmsSchemaVersion;

        public string? Title { get; set; }

        public string? Project { get; set; }

        public string? Note { get; set; }

        /// <summary>Bảng quy đổi dùng chung từ vật liệu/cấp áp lực/kiểu nối sang Catalog Standard (ví dụ SGP → JIS-G3452).</summary>
        public List<MaterialStandardRule> MaterialStandards { get; set; } = new List<MaterialStandardRule>();

        /// <summary>Các bảng rẽ nhánh (Branch Table) dùng chung theo tên (ví dụ T1, T2, T4).</summary>
        public Dictionary<string, BranchTable> BranchTables { get; set; } = new Dictionary<string, BranchTable>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Danh sách các Piping Spec (Piping Material Classes) trong tài liệu.</summary>
        public List<PmsClass> Classes { get; set; } = new List<PmsClass>();
    }

    /// <summary>Ánh xạ dùng chung từ Vật liệu / Rating / Kiểu nối / Nhóm cấu kiện sang Catalog Standard.</summary>
    public sealed class MaterialStandardRule
    {
        public string? Material { get; set; }

        public string? Rating { get; set; }

        public string? EndConnection { get; set; }

        /// <summary>Nhóm cấu kiện: <c>pipe</c>, <c>flange</c>, <c>fitting</c>, <c>valve</c>, hoặc null (mọi nhóm).</summary>
        public string? ComponentCategory { get; set; }

        [JsonRequired]
        public string CatalogStandard { get; set; } = string.Empty;
    }

    public sealed class BranchTable
    {
        public string? Name { get; set; }

        public List<BranchRule> Entries { get; set; } = new List<BranchRule>();
    }

    public sealed class BranchRule
    {
        public int RunMinDn { get; set; }

        public int RunMaxDn { get; set; }

        public int BranchMinDn { get; set; }

        public int BranchMaxDn { get; set; }

        /// <summary>Loại cấu kiện rẽ nhánh: <c>tee</c>, <c>tee_reducing</c>, <c>olet</c>, <c>boss</c>.</summary>
        public string Component { get; set; } = "tee";

        public string? ShapeHint { get; set; }

        public string? EndConnection { get; set; }
    }

    public sealed class PmsClass
    {
        [JsonRequired]
        public string Spec { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string? BaseMaterial { get; set; }

        public string? DefaultRating { get; set; }

        public string? BranchTable { get; set; }

        public List<PmsItemRule> Items { get; set; } = new List<PmsItemRule>();
    }

    public sealed class PmsItemRule
    {
        /// <summary>Loại cấu kiện: <c>pipe</c>, <c>flange</c>, <c>flange_blind</c>, <c>spectacle_blind</c>, <c>elbow</c>, <c>tee</c>, <c>reducer</c>, <c>valve_gate</c>...</summary>
        [JsonRequired]
        public string Component { get; set; } = string.Empty;

        public int MinDn { get; set; }

        public int MaxDn { get; set; } = int.MaxValue;

        public string? Material { get; set; }

        public string? EndConnection { get; set; }

        public string? Rating { get; set; }

        public string? Schedule { get; set; }

        /// <summary>Gợi ý hình thái Shape Recipe (ví dụ <c>wn</c>, <c>so</c>, <c>blind</c>, <c>lever</c>, <c>gear</c>, <c>8-fig</c>, <c>blk_spc</c>).</summary>
        public string? ShapeHint { get; set; }

        /// <summary>Ghi đè trực tiếp Catalog Standard cho dòng này; để trống sẽ tra qua bảng <see cref="PmsFile.MaterialStandards"/>.</summary>
        public string? CatalogStandard { get; set; }

        public string? PartNumber { get; set; }

        public string? Operator { get; set; }

        public bool? IsDefault { get; set; }

        public int Priority { get; set; }

        public string? Notes { get; set; }
    }

    /// <summary>Gợi ý tường minh từ bản vẽ / BOM / người dùng dùng để phân giải đúng dòng khi cùng một Spec+Size có nhiều lựa chọn.</summary>
    public sealed class PmsQueryHints
    {
        public string? ExplicitEndConnection { get; set; }

        public string? ExplicitRating { get; set; }

        public string? ExplicitSchedule { get; set; }

        public string? ExplicitShapeHint { get; set; }

        public string? ExplicitStandard { get; set; }

        public string? ExplicitPartNumber { get; set; }

        public string? Description { get; set; }
    }

    public sealed class PmsResolution
    {
        public bool Found { get; set; }

        public string? Spec { get; set; }

        public string? CatalogStandard { get; set; }

        public string? Rating { get; set; }

        public string? Schedule { get; set; }

        public string? EndConnection { get; set; }

        public string? ShapeHint { get; set; }

        public string? Material { get; set; }

        public string? PartNumber { get; set; }

        public string? Operator { get; set; }

        public string? Reason { get; set; }

        public PmsItemRule? MatchedRule { get; set; }
    }
}
