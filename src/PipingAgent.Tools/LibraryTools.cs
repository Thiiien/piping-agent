using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace PipingAgent.Tools
{
    /// <summary>
    /// Công cụ chỉ đọc cho phép Agent kiểm tra danh sách Catalog, PMS (Piping Spec) và Shape Recipe đang được nạp (ADR-0056).
    /// Tách riêng khỏi <see cref="ReadOnlyTools.Register"/> để giữ nguyên hợp đồng số lượng công cụ cơ bản.
    /// </summary>
    public static class LibraryTools
    {
        public static ToolRegistry Register(ToolRegistry registry)
        {
            registry.Add(new ToolDefinition(
                "library_list_active",
                "Liệt kê các Catalog Standard, Piping Spec (PMS) và Shape Recipe đang được nạp trong phiên làm việc hiện tại (bao gồm dữ liệu người dùng tự nạp thêm). Nếu truyền spec, trả về chi tiết quy cách từng loại linh kiện của Spec đó.",
                ToolTier.ReadOnly,
                "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"kind\",\"spec\"],\"properties\":{\"kind\":{\"type\":[\"string\",\"null\"],\"enum\":[\"catalog\",\"pms\",\"shape\",null],\"description\":\"Lọc theo loại thư viện (null = xem cả 3).\"},\"spec\":{\"type\":[\"string\",\"null\"],\"description\":\"Mã Piping Spec cần xem chi tiết quy tắc (vd: J041, A041, S3B1). Null để chỉ liệt kê danh sách.\" }}}",
                ListActiveLibraries));

            return registry;
        }

        private static ToolResult ListActiveLibraries(JsonElement a, ToolContext c)
        {
            var kind = a.TryGetProperty("kind", out var kEl) && kEl.ValueKind == JsonValueKind.String ? kEl.GetString() : null;
            var spec = a.TryGetProperty("spec", out var sEl) && sEl.ValueKind == JsonValueKind.String ? sEl.GetString() : null;

            var catalogStds = c.Catalog?.Standards?.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            var pmsSpecs = c.Pms?.Specs?.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            var shapeIds = c.Shapes?.Recipes?.Select(r => new { id = r.Id, title = r.Title, layer = r.Layer }).ToList();

            object? specDetail = null;
            if (!string.IsNullOrWhiteSpace(spec) && c.Pms != null)
            {
                var cls = c.Pms.FindClass(spec);
                if (cls == null)
                {
                    return ToolResult.Fail($"Piping Spec '{spec}' chưa có trong PMS đang nạp.", "Các Spec hiện có: " + string.Join(", ", pmsSpecs));
                }

                specDetail = new
                {
                    spec = cls.Spec,
                    description = cls.Description,
                    baseMaterial = cls.BaseMaterial,
                    defaultRating = cls.DefaultRating,
                    branchTable = cls.BranchTable,
                    rules = cls.Items.Select(i => new
                    {
                        i.Component,
                        i.MinDn,
                        i.MaxDn,
                        i.Material,
                        i.Rating,
                        i.Schedule,
                        i.EndConnection,
                        i.ShapeHint,
                        i.CatalogStandard,
                        i.Operator,
                        i.IsDefault,
                    }),
                };
            }

            var hasUnverifiedCatalog = c.Catalog != null && catalogStds.Count > 0 && !c.Catalog.AllVerified;
            return ToolResult.Success(new
            {
                catalog = kind == null || kind == "catalog"
                    ? new
                    {
                        standards = catalogStds,
                        allVerified = c.Catalog?.AllVerified ?? false,
                        note = hasUnverifiedCatalog ? "Một số nguồn Catalog có verified=false (chưa ký kiểm chuyên gia) nhưng vẫn được dùng để tra cứu và dựng 3D kèm cảnh báo." : null,
                    }
                    : null,
                pms = kind == null || kind == "pms"
                    ? new
                    {
                        specs = pmsSpecs,
                        materialMappingsCount = c.Pms?.MaterialStandards?.Count ?? 0,
                        specDetail,
                    }
                    : null,
                shapes = kind == null || kind == "shape" ? shapeIds : null,
            });
        }
    }
}
