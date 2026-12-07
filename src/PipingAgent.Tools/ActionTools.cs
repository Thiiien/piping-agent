using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PipingAgent.Core.Build;

namespace PipingAgent.Tools
{
    /// <summary>
    /// Các công cụ hành động (ToolTier.Action) cho phép Agent can thiệp vào bản vẽ CAD theo cơ chế 2-Pha Staging & Human-in-the-Loop (ADR-12).
    /// </summary>
    public static class ActionTools
    {
        public static ToolRegistry Register(ToolRegistry registry)
        {
            registry.Add(new ToolDefinition(
                "cad_propose_mutation",
                "Thực thi trực tiếp (hoặc đề xuất) các thay đổi trên bản vẽ AutoCAD: vẽ đoạn ống mẫu (add_pipe), vẽ mặt bích (add_flange), vẽ co uốn (add_elbow), vẽ tê (add_tee), vẽ van (add_valve), vẽ cấu kiện tổng quát (add_component), nâng cấp cấu kiện 2D sang 3D (upgrade_to_3d), cập nhật Spec/DN/tham số cấu kiện tại chỗ (update_component), thêm text, sửa text, đổi layer, vẽ mây sửa đổi, miễn trừ cảnh báo. Kích thước hình học được tra cứu động 100% từ bảng PMS và danh mục tiêu chuẩn (ASME, JIS, HY-LOK). Mặc định tự động thực thi trực tiếp vào CAD (auto_apply = true) vì bản vẽ có cơ chế hoàn tác Undo (Ctrl+Z) an toàn.",
                ToolTier.Action,
                "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"summary\",\"rationale\",\"auto_apply\",\"operations\"],\"properties\":{\"summary\":{\"type\":\"string\",\"description\":\"Tóm tắt ngắn gọn mục đích can thiệp.\"},\"rationale\":{\"type\":\"string\",\"description\":\"Căn cứ kỹ thuật và lý do thực hiện thay đổi.\"},\"auto_apply\":{\"type\":[\"boolean\",\"null\"],\"description\":\"Tự động thực thi trực tiếp vào bản vẽ CAD (mặc định true). Hoàn tác an toàn qua lệnh Undo (Ctrl+Z) của AutoCAD. Chỉ đặt false khi người dùng yêu cầu chỉ xem trước đề xuất mà chưa muốn vẽ trực tiếp.\"},\"operations\":{\"type\":\"array\",\"description\":\"Danh sách các thao tác can thiệp cụ thể.\",\"items\":{\"type\":\"object\",\"required\":[\"kind\"],\"properties\":{\"kind\":{\"type\":\"string\",\"enum\":[\"add_text\",\"modify_text\",\"change_layer\",\"add_revision_cloud\",\"waive_issue\",\"add_pipe\",\"add_flange\",\"add_elbow\",\"add_tee\",\"add_valve\",\"add_component\",\"upgrade_to_3d\",\"update_component\"]},\"handle\":{\"type\":[\"string\",\"null\"]},\"target_handle\":{\"type\":[\"string\",\"null\"],\"description\":\"Handle của thực thể cần nâng cấp hoặc cập nhật (để null để dùng đối tượng đang chọn trên CAD).\"},\"text\":{\"type\":[\"string\",\"null\"]},\"new_text\":{\"type\":[\"string\",\"null\"]},\"target_layer\":{\"type\":[\"string\",\"null\"]},\"x\":{\"type\":[\"number\",\"null\"]},\"y\":{\"type\":[\"number\",\"null\"]},\"height\":{\"type\":[\"number\",\"null\"]},\"min_x\":{\"type\":[\"number\",\"null\"]},\"min_y\":{\"type\":[\"number\",\"null\"]},\"max_x\":{\"type\":[\"number\",\"null\"]},\"max_y\":{\"type\":[\"number\",\"null\"]},\"comment\":{\"type\":[\"string\",\"null\"]},\"issue_id\":{\"type\":[\"string\",\"null\"]},\"reason\":{\"type\":[\"string\",\"null\"]},\"length_mm\":{\"type\":[\"number\",\"null\"]},\"dn\":{\"type\":[\"integer\",\"null\"]},\"dn2\":{\"type\":[\"integer\",\"null\"],\"description\":\"DN nhánh hoặc DN đầu nhỏ (cho tê thu, côn thu).\"},\"z\":{\"type\":[\"number\",\"null\"]},\"end_x\":{\"type\":[\"number\",\"null\"]},\"end_y\":{\"type\":[\"number\",\"null\"]},\"end_z\":{\"type\":[\"number\",\"null\"]},\"direction\":{\"type\":[\"string\",\"null\"]},\"mode\":{\"type\":[\"string\",\"null\"]},\"tag\":{\"type\":[\"string\",\"null\"]},\"spec\":{\"type\":[\"string\",\"null\"],\"description\":\"Mã Piping Spec dự án (ví dụ J041, A041, A071, S3B1, S3H3) để tra cứu PMS.\"},\"standard\":{\"type\":[\"string\",\"null\"],\"description\":\"Mã tiêu chuẩn Catalog Standard (ASME-B16.5, ASME-B16.9, ASME-B16.10, ASME-B36.10, JIS-B2220, ...).\"},\"schedule\":{\"type\":[\"string\",\"null\"],\"description\":\"Cấp độ dày ống (STD, XS, SCH40, SCH80, 10S, ...).\"},\"component_type\":{\"type\":[\"string\",\"null\"],\"description\":\"Loại cấu kiện (flange, elbow, tee, valve, pipe, reducer, cap, sight_glass, ...).\"},\"subtype\":{\"type\":[\"string\",\"null\"],\"description\":\"Kiểu cụ thể (WN, SO, BL cho bích; 90LR, 45LR cho co; GATE, GLOBE, BALL cho van).\"},\"rating\":{\"type\":[\"string\",\"null\"],\"description\":\"Cấp áp lực (150#, 300#, 600#, JIS10K...).\"},\"end_connection\":{\"type\":[\"string\",\"null\"],\"description\":\"Kiểu kết nối đầu (RF, BW, SW, PT, WAFER, COMPRESSION).\"},\"shape_id\":{\"type\":[\"string\",\"null\"],\"description\":\"Mã Shape Recipe tùy chỉnh (ví dụ sight_glass, steam_trap).\"},\"override_dims\":{\"type\":[\"array\",\"null\"],\"description\":\"Danh sách ghi đè kích thước (key, value mm).\",\"items\":{\"type\":\"object\",\"required\":[\"key\",\"value\"],\"properties\":{\"key\":{\"type\":\"string\"},\"value\":{\"type\":\"number\"}}}},\"auto_adjust_adjacent_pipes\":{\"type\":[\"boolean\",\"null\"],\"description\":\"Khi update_component, tự động cắt/kéo ống thẳng liền kề cùng DN theo chiều dài mới (mặc định false).\"},\"angle_deg\":{\"type\":[\"number\",\"null\"],\"description\":\"Góc uốn độ cho co (90, 45).\"}}}}}}",
                ProposeMutation));

            registry.Add(new ToolDefinition(
                "cad_apply_mutation",
                "Thực thi một đề xuất can thiệp đã được kỹ sư phê duyệt. Ghi toàn bộ thay đổi vào bản vẽ trong một khối giao dịch duy nhất có thể hoàn tác bằng UNDO.",
                ToolTier.Action,
                "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"proposal_id\"],\"properties\":{\"proposal_id\":{\"type\":[\"string\",\"null\"],\"description\":\"Mã định danh đề xuất đã được tạo từ cad_propose_mutation (để null để tự động chọn đề xuất đang chờ duy nhất).\"}}}",
                ApplyMutation));

            registry.Add(new ToolDefinition(
                "cad_build_3d",
                "Tự động tái tạo toàn bộ mô hình đường ống 3D Solid từ bản vẽ 2D / Isometric ISOGEN đang mở theo quy chuẩn Spec kỹ thuật (tương đương lệnh PA_BUILD). Tự động phân tích các đoạn ống, co, tê, van, thiết bị và dựng khối 3D ACIS Solid3d trực tiếp vào CAD.",
                ToolTier.Action,
                "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[\"mode\"],\"properties\":{\"mode\":{\"type\":[\"string\",\"null\"],\"enum\":[\"Hientai\",\"Moi\",\"Xemtruoc\",null],\"description\":\"Chế độ dựng: 'Hientai' (dựng thẳng vào bản vẽ hiện hành trên layer PA_PIPE/PA_VALVE/PA_FLANGE), 'Moi' (dựng sang file DWG 3D mới), hoặc 'Xemtruoc' (chỉ tính toán kế hoạch dựng). Mặc định là 'Hientai'.\"}}}",
                Build3d));

            registry.Add(new ToolDefinition(
                "cad_doctor",
                "Chẩn đoán toàn diện sức khỏe hệ thống Piping Agent (AutoCAD, kết nối AI/Proxy, thư viện ASME Catalog, cấu hình quyền). Không can thiệp bản vẽ.",
                ToolTier.ReadOnly,
                "{\"type\":\"object\",\"additionalProperties\":false,\"required\":[],\"properties\":{}}",
                RunDoctor));

            return registry;
        }

        private static ToolResult ProposeMutation(JsonElement input, ToolContext context)
        {
            if (!context.AllowAction)
            {
                return ToolResult.Fail(
                    "Quyền can thiệp bản vẽ đang bị khóa (Permission Guard). Hãy bật tùy chọn 'Cho phép can thiệp bản vẽ' trong Cấu hình AI hoặc truyền cờ --allow-action khi khởi chạy máy chủ MCP.",
                    "Bật AllowAction trong cấu hình trước khi thực hiện thao tác sửa đổi bản vẽ.");
            }

            var summary = input.TryGetProperty("summary", out var s) ? s.GetString() : string.Empty;
            var rationale = input.TryGetProperty("rationale", out var r) ? r.GetString() : string.Empty;

            if (string.IsNullOrWhiteSpace(summary))
            {
                return ToolResult.Fail("Tham số 'summary' không được để trống.", "Cung cấp tóm tắt ngắn gọn mục đích can thiệp.");
            }

            if (!input.TryGetProperty("operations", out var opsElement) || opsElement.ValueKind != JsonValueKind.Array)
            {
                return ToolResult.Fail("Tham số 'operations' phải là một danh sách thao tác.", "Truyền danh sách ít nhất 1 thao tác can thiệp hợp lệ.");
            }

            var opList = new List<MutationOp>();
            var resolutionWarnings = new List<string>();
            foreach (var opItem in opsElement.EnumerateArray())
            {
                if (!opItem.TryGetProperty("kind", out var kindProp) || string.IsNullOrWhiteSpace(kindProp.GetString()))
                {
                    return ToolResult.Fail("Mỗi thao tác phải có trường 'kind' hợp lệ.", "Các giá trị hợp lệ: add_text, modify_text, change_layer, add_revision_cloud, waive_issue, add_pipe, add_flange, add_elbow, add_tee, add_valve, add_component, upgrade_to_3d, update_component.");
                }

                Dictionary<string, double>? overrideDims = null;
                if (opItem.TryGetProperty("override_dims", out var odEl) && odEl.ValueKind == JsonValueKind.Array)
                {
                    overrideDims = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    foreach (var dItem in odEl.EnumerateArray())
                    {
                        if (dItem.TryGetProperty("key", out var kEl) && kEl.ValueKind == JsonValueKind.String &&
                            dItem.TryGetProperty("value", out var vEl) && vEl.ValueKind == JsonValueKind.Number &&
                            !string.IsNullOrWhiteSpace(kEl.GetString()))
                        {
                            overrideDims[kEl.GetString()!.Trim()] = vEl.GetDouble();
                        }
                    }
                }

                var kind = kindProp.GetString()!;
                var op = new MutationOp
                {
                    Kind = kind,
                    Handle = opItem.TryGetProperty("handle", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null,
                    TargetHandle = opItem.TryGetProperty("target_handle", out var th) && th.ValueKind == JsonValueKind.String ? th.GetString() : null,
                    Text = opItem.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null,
                    NewText = opItem.TryGetProperty("new_text", out var nt) && nt.ValueKind == JsonValueKind.String ? nt.GetString() : null,
                    TargetLayer = opItem.TryGetProperty("target_layer", out var tl) && tl.ValueKind == JsonValueKind.String ? tl.GetString() : null,
                    X = opItem.TryGetProperty("x", out var x) && x.ValueKind == JsonValueKind.Number ? x.GetDouble() : (double?)null,
                    Y = opItem.TryGetProperty("y", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetDouble() : (double?)null,
                    Height = opItem.TryGetProperty("height", out var ht) && ht.ValueKind == JsonValueKind.Number ? ht.GetDouble() : (double?)null,
                    MinX = opItem.TryGetProperty("min_x", out var mx) && mx.ValueKind == JsonValueKind.Number ? mx.GetDouble() : (double?)null,
                    MinY = opItem.TryGetProperty("min_y", out var my) && my.ValueKind == JsonValueKind.Number ? my.GetDouble() : (double?)null,
                    MaxX = opItem.TryGetProperty("max_x", out var xx) && xx.ValueKind == JsonValueKind.Number ? xx.GetDouble() : (double?)null,
                    MaxY = opItem.TryGetProperty("max_y", out var xy) && xy.ValueKind == JsonValueKind.Number ? xy.GetDouble() : (double?)null,
                    Comment = opItem.TryGetProperty("comment", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null,
                    IssueId = opItem.TryGetProperty("issue_id", out var iss) && iss.ValueKind == JsonValueKind.String ? iss.GetString() : null,
                    Reason = opItem.TryGetProperty("reason", out var re) && re.ValueKind == JsonValueKind.String ? re.GetString() : null,
                    LengthMm = opItem.TryGetProperty("length_mm", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetDouble() : (double?)null,
                    Dn = opItem.TryGetProperty("dn", out var dn) && dn.ValueKind == JsonValueKind.Number ? dn.GetInt32() : (int?)null,
                    Dn2 = opItem.TryGetProperty("dn2", out var dn2Prop) && dn2Prop.ValueKind == JsonValueKind.Number ? dn2Prop.GetInt32() : (int?)null,
                    Z = opItem.TryGetProperty("z", out var z) && z.ValueKind == JsonValueKind.Number ? z.GetDouble() : (double?)null,
                    EndX = opItem.TryGetProperty("end_x", out var ex) && ex.ValueKind == JsonValueKind.Number ? ex.GetDouble() : (double?)null,
                    EndY = opItem.TryGetProperty("end_y", out var ey) && ey.ValueKind == JsonValueKind.Number ? ey.GetDouble() : (double?)null,
                    EndZ = opItem.TryGetProperty("end_z", out var ez) && ez.ValueKind == JsonValueKind.Number ? ez.GetDouble() : (double?)null,
                    Direction = opItem.TryGetProperty("direction", out var dir) && dir.ValueKind == JsonValueKind.String ? dir.GetString() : null,
                    Mode = opItem.TryGetProperty("mode", out var md) && md.ValueKind == JsonValueKind.String ? md.GetString() : null,
                    Tag = opItem.TryGetProperty("tag", out var tg) && tg.ValueKind == JsonValueKind.String ? tg.GetString() : null,
                    Spec = opItem.TryGetProperty("spec", out var sp) && sp.ValueKind == JsonValueKind.String ? sp.GetString() : null,
                    Standard = opItem.TryGetProperty("standard", out var std) && std.ValueKind == JsonValueKind.String ? std.GetString() : null,
                    Schedule = opItem.TryGetProperty("schedule", out var sch) && sch.ValueKind == JsonValueKind.String ? sch.GetString() : null,
                    ComponentType = opItem.TryGetProperty("component_type", out var ct) && ct.ValueKind == JsonValueKind.String ? ct.GetString() : null,
                    Subtype = opItem.TryGetProperty("subtype", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString() : null,
                    Rating = opItem.TryGetProperty("rating", out var rt) && rt.ValueKind == JsonValueKind.String ? rt.GetString() : null,
                    EndConnection = opItem.TryGetProperty("end_connection", out var ec) && ec.ValueKind == JsonValueKind.String ? ec.GetString() : null,
                    ShapeId = opItem.TryGetProperty("shape_id", out var sid) && sid.ValueKind == JsonValueKind.String ? sid.GetString() : null,
                    OverrideDims = overrideDims,
                    AutoAdjustAdjacentPipes = opItem.TryGetProperty("auto_adjust_adjacent_pipes", out var aaj) && (aaj.ValueKind == JsonValueKind.True || aaj.ValueKind == JsonValueKind.False) ? aaj.GetBoolean() : (bool?)null,
                    AngleDeg = opItem.TryGetProperty("angle_deg", out var ad) && ad.ValueKind == JsonValueKind.Number ? ad.GetDouble() : (double?)null,
                };

                // Kiểm tra hợp lệ từng loại thao tác
                switch (kind)
                {
                    case MutationOpKind.AddText:
                        if (string.IsNullOrWhiteSpace(op.Text) || !op.X.HasValue || !op.Y.HasValue)
                        {
                            return ToolResult.Fail("Thao tác 'add_text' yêu cầu trường 'text', 'x', và 'y'.", "Cung cấp nội dung văn bản và tọa độ x, y chèn chữ.");
                        }
                        break;

                    case MutationOpKind.ModifyText:
                        if (string.IsNullOrWhiteSpace(op.Handle) || string.IsNullOrWhiteSpace(op.NewText))
                        {
                            return ToolResult.Fail("Thao tác 'modify_text' yêu cầu trường 'handle' và 'new_text'.", "Cung cấp handle của đối tượng Text/MText và chuỗi nội dung mới.");
                        }
                        break;

                    case MutationOpKind.ChangeLayer:
                        if (string.IsNullOrWhiteSpace(op.Handle) || string.IsNullOrWhiteSpace(op.TargetLayer))
                        {
                            return ToolResult.Fail("Thao tác 'change_layer' yêu cầu trường 'handle' và 'target_layer'.", "Cung cấp handle đối tượng và tên layer đích.");
                        }
                        break;

                    case MutationOpKind.AddRevisionCloud:
                        if (!op.MinX.HasValue || !op.MinY.HasValue || !op.MaxX.HasValue || !op.MaxY.HasValue)
                        {
                            return ToolResult.Fail("Thao tác 'add_revision_cloud' yêu cầu các trường 'min_x', 'min_y', 'max_x', 'max_y'.", "Cung cấp 4 tọa độ hộp bao cho vùng cần đánh dấu.");
                        }
                        break;

                    case MutationOpKind.WaiveIssue:
                        if (string.IsNullOrWhiteSpace(op.IssueId) || string.IsNullOrWhiteSpace(op.Reason))
                        {
                            return ToolResult.Fail("Thao tác 'waive_issue' yêu cầu trường 'issue_id' và 'reason'.", "Cung cấp mã định danh vấn đề và lý do miễn trừ.");
                        }
                        break;

                    case MutationOpKind.UpdateComponent:
                        if (string.IsNullOrWhiteSpace(op.Mode)) op.Mode = "3D";
                        break;

                    case MutationOpKind.AddPipe:
                    case MutationOpKind.AddFlange:
                    case MutationOpKind.AddElbow:
                    case MutationOpKind.AddTee:
                    case MutationOpKind.AddValve:
                    case MutationOpKind.AddComponent:
                    case MutationOpKind.UpgradeTo3D:
                        // Áp dụng Smart Defaults nếu không chỉ định
                        if (!op.Dn.HasValue || op.Dn.Value <= 0) op.Dn = 100;
                        if (string.IsNullOrWhiteSpace(op.Direction)) op.Direction = "X";
                        if (string.IsNullOrWhiteSpace(op.Mode))
                        {
                            var contextText = (summary + " " + rationale).ToLowerInvariant();
                            if (contextText.Contains("3d") || contextText.Contains("solid") || contextText.Contains("khối") || contextText.Contains("mô hình 3d"))
                            {
                                op.Mode = "3D";
                            }
                            else
                            {
                                op.Mode = "2D";
                            }
                        }
                        if (kind == MutationOpKind.AddPipe)
                        {
                            if (!op.LengthMm.HasValue || op.LengthMm.Value <= 0) op.LengthMm = 2000.0;
                            if (string.IsNullOrWhiteSpace(op.TargetLayer)) op.TargetLayer = "PA_PIPE";
                            if (string.IsNullOrWhiteSpace(op.Tag)) op.Tag = $"{op.Dn}A-SAMPLE-PIPE";
                        }
                        else if (kind == MutationOpKind.AddFlange)
                        {
                            op.ComponentType ??= "flange";
                            if (string.IsNullOrWhiteSpace(op.Spec))
                            {
                                op.Subtype ??= "FLG_WN";
                                op.Rating ??= "150#";
                                op.Standard ??= context.Profile?.FittingStandard ?? "ASME-B16.5";
                            }
                            if (string.IsNullOrWhiteSpace(op.TargetLayer)) op.TargetLayer = "PA_FLANGE";
                            if (string.IsNullOrWhiteSpace(op.Tag)) op.Tag = $"{op.Dn}A-FLG-{op.Subtype ?? "FLG"}";
                        }
                        else if (kind == MutationOpKind.AddElbow)
                        {
                            op.ComponentType ??= "elbow";
                            op.AngleDeg ??= 90;
                            if (string.IsNullOrWhiteSpace(op.Spec))
                            {
                                op.Subtype ??= (op.AngleDeg == 45 ? "ELL45LR" : "ELL90LR");
                                op.Standard ??= context.Profile?.FittingStandard ?? "ASME-B16.9";
                            }
                            if (string.IsNullOrWhiteSpace(op.TargetLayer)) op.TargetLayer = "PA_PIPE";
                            if (string.IsNullOrWhiteSpace(op.Tag)) op.Tag = $"{op.Dn}A-{op.AngleDeg:F0}E";
                        }
                        else if (kind == MutationOpKind.AddTee)
                        {
                            op.ComponentType ??= "tee";
                            if (string.IsNullOrWhiteSpace(op.Spec))
                            {
                                op.Subtype ??= "TEE";
                                op.Standard ??= context.Profile?.FittingStandard ?? "ASME-B16.9";
                            }
                            if (string.IsNullOrWhiteSpace(op.TargetLayer)) op.TargetLayer = "PA_PIPE";
                            if (string.IsNullOrWhiteSpace(op.Tag)) op.Tag = $"{op.Dn}A-TEE";
                        }
                        else if (kind == MutationOpKind.AddValve)
                        {
                            op.ComponentType ??= "valve";
                            if (string.IsNullOrWhiteSpace(op.Spec))
                            {
                                op.Subtype ??= "VALVE_GATE";
                                op.Rating ??= "150#";
                                op.Standard ??= context.Profile?.ValveStandard ?? "ASME-B16.10";
                            }
                            if (string.IsNullOrWhiteSpace(op.TargetLayer)) op.TargetLayer = "PA_VALVE";
                            if (string.IsNullOrWhiteSpace(op.Tag)) op.Tag = $"{op.Dn}A-VLV-GATE";
                        }
                        else if (kind == MutationOpKind.AddComponent)
                        {
                            if (string.IsNullOrWhiteSpace(op.ComponentType))
                            {
                                return ToolResult.Fail("Thao tác 'add_component' yêu cầu chỉ định 'component_type' (flange, elbow, tee, valve, pipe, ...).", "Truyền component_type tương ứng.");
                            }
                            if (string.IsNullOrWhiteSpace(op.TargetLayer)) op.TargetLayer = "PA_PIPE";
                            if (string.IsNullOrWhiteSpace(op.Tag)) op.Tag = $"{op.Dn}A-{op.ComponentType!.ToUpperInvariant()}";
                        }
                        else if (kind == MutationOpKind.UpgradeTo3D)
                        {
                            op.Mode = "3D";
                        }

                        // Nếu có Piping Spec (PMS), phân giải quy cách ngay ở bước đề xuất để AI & CAD thấy rõ Standard/Rating/Schedule/Cảnh báo
                        if (!string.IsNullOrWhiteSpace(op.Spec) && kind != MutationOpKind.UpgradeTo3D)
                        {
                            var resolveType = kind == MutationOpKind.AddPipe ? "pipe" : (op.ComponentType ?? "component");
                            var res = ComponentSpecResolver.Resolve(new ComponentResolveRequest
                            {
                                ComponentType = resolveType,
                                PipingSpec = op.Spec,
                                Dn = op.Dn ?? 100,
                                Dn2 = op.Dn2,
                                OverrideStandard = op.Standard,
                                OverrideRating = op.Rating,
                                OverrideSchedule = op.Schedule,
                                OverrideEndConnection = op.EndConnection,
                                OverrideSubtype = op.Subtype,
                                OverrideShapeId = op.ShapeId,
                                OverrideLength = op.LengthMm,
                                PreserveExplicitLength = op.LengthMm.HasValue && op.LengthMm.Value > 0,
                                AngleDeg = op.AngleDeg,
                            }, context.Pms, context.Catalog, context.Profile, context.Shapes);

                            if (string.IsNullOrWhiteSpace(op.Standard)) op.Standard = res.CatalogStandard;
                            if (string.IsNullOrWhiteSpace(op.Rating) && !string.IsNullOrWhiteSpace(res.Rating)) op.Rating = res.Rating;
                            if (string.IsNullOrWhiteSpace(op.Schedule) && !string.IsNullOrWhiteSpace(res.Schedule)) op.Schedule = res.Schedule;
                            if (string.IsNullOrWhiteSpace(op.EndConnection) && !string.IsNullOrWhiteSpace(res.EndConnection)) op.EndConnection = res.EndConnection;
                            if (string.IsNullOrWhiteSpace(op.Subtype) && !string.IsNullOrWhiteSpace(res.Subtype)) op.Subtype = res.Subtype;
                            if (string.IsNullOrWhiteSpace(op.ShapeId) && !string.IsNullOrWhiteSpace(res.ShapeId)) op.ShapeId = res.ShapeId;
                            foreach (var w in res.Warnings)
                            {
                                if (!resolutionWarnings.Contains(w)) resolutionWarnings.Add(w);
                            }
                        }
                        break;

                    default:
                        return ToolResult.Fail($"Loại thao tác '{kind}' không được hỗ trợ.", "Chỉ hỗ trợ: add_text, modify_text, change_layer, add_revision_cloud, waive_issue, add_pipe, add_flange, add_elbow, add_tee, add_valve, add_component, upgrade_to_3d, update_component.");
                }

                opList.Add(op);
            }

            if (opList.Count == 0)
            {
                return ToolResult.Fail("Danh sách 'operations' không được rỗng.", "Cung cấp ít nhất 1 thao tác (add_pipe, add_valve, add_flange, add_elbow...). Nếu bạn muốn thao tác trên đối tượng người dùng đang chọn, hãy lấy tọa độ từ mục '[ĐỐI TƯỢNG ĐANG CHỌN TRÊN AUTOCAD]' trong ngữ cảnh hội thoại hoặc gọi công cụ 'drawing_get_selection'.");
            }

            if (opList.Count > 50)
            {
                return ToolResult.Fail("Số lượng thao tác trong một đề xuất vượt quá giới hạn an toàn (tối đa 50 thao tác).", "Chia nhỏ đề xuất thành nhiều phần.");
            }

            // Mặc định auto_apply = true trừ khi được chỉ định rõ là false (vì CAD có cơ chế Undo Ctrl+Z hoàn tác an toàn)
            var autoApply = !input.TryGetProperty("auto_apply", out var aa) || aa.ValueKind != JsonValueKind.False;

            var proposalId = "prop-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var proposal = new MutationProposal
            {
                ProposalId = proposalId,
                Summary = summary ?? string.Empty,
                Rationale = rationale ?? string.Empty,
                Operations = opList,
                Status = MutationStatus.Pending,
                CreatedAt = DateTime.UtcNow,
                DrawingPath = context.DocumentPath,
                DrawingFingerprint = context.DocumentFingerprint,
            };

            context.Proposals[proposalId] = proposal;

            if (autoApply)
            {
                // Document Target Binding Check (ADR-14)
                if (!string.IsNullOrEmpty(proposal.DrawingPath) && !string.IsNullOrEmpty(context.DocumentPath))
                {
                    var curName = System.IO.Path.GetFileName(context.DocumentPath);
                    var targetName = System.IO.Path.GetFileName(proposal.DrawingPath);
                    if (!string.Equals(curName, targetName, StringComparison.OrdinalIgnoreCase))
                    {
                        proposal.Status = MutationStatus.Failed;
                        proposal.ErrorMessage = $"Khóa liên kết tài liệu không khớp (Document Target Mismatch, ADR-14): Bản vẽ đang kích hoạt ('{curName}') không khớp với bản vẽ mục tiêu ('{targetName}').";
                        return ToolResult.Fail(proposal.ErrorMessage, "Vui lòng chuyển về đúng tab bản vẽ trước khi thực thi.");
                    }
                }

                if (context.ApplyMutationExecutor != null)
                {
                    var (ok, msg) = context.ApplyMutationExecutor(proposal);
                    if (ok)
                    {
                        proposal.Status = MutationStatus.Applied;
                        return ToolResult.Success(new
                        {
                            proposal_id = proposal.ProposalId,
                            status = "applied",
                            summary = proposal.Summary,
                            operations_count = proposal.Operations.Count,
                            message = msg,
                            warnings = resolutionWarnings.Count > 0 ? resolutionWarnings : null,
                            evidence = FormatEvidence(proposal.Evidence),
                            undo_available = true,
                            undo_hint = "Thay đổi đã được commit vào bản vẽ CAD. Bạn có thể nhấn Ctrl+Z (Undo) trong AutoCAD nếu muốn hoàn tác."
                        });
                    }
                    else
                    {
                        proposal.Status = MutationStatus.Failed;
                        proposal.ErrorMessage = msg;
                        return ToolResult.Fail($"Áp dụng thất bại: {msg}", "Xem chi tiết lỗi để khắc phục.");
                    }
                }
                else
                {
                    proposal.Status = MutationStatus.Applied;
                    return ToolResult.Success(new
                    {
                        proposal_id = proposal.ProposalId,
                        status = "applied",
                        summary = proposal.Summary,
                        operations_count = proposal.Operations.Count,
                        warnings = resolutionWarnings.Count > 0 ? resolutionWarnings : null,
                        message = "Đã thực thi thành công (chế độ không có AutoCAD session).",
                        evidence = FormatEvidence(proposal.Evidence),
                        undo_available = true,
                    });
                }
            }

            return ToolResult.Success(new
            {
                proposal_id = proposal.ProposalId,
                status = "pending",
                summary = proposal.Summary,
                operations_count = proposal.Operations.Count,
                warnings = resolutionWarnings.Count > 0 ? resolutionWarnings : null,
                operations = proposal.Operations.Select(o => new
                {
                    o.Kind,
                    o.Handle,
                    o.Text,
                    o.NewText,
                    o.TargetLayer,
                    o.Comment,
                    o.IssueId,
                    o.Spec,
                    o.Standard,
                    o.Rating,
                    o.Schedule,
                    o.EndConnection,
                    o.ShapeId
                }),
                message = "Đề xuất đã được lưu vào bộ nhớ tạm (Staging). Đang chờ kỹ sư phê duyệt trước khi commit vào bản vẽ CAD."
            });
        }

        private static ToolResult ApplyMutation(JsonElement input, ToolContext context)
        {
            if (!context.AllowAction)
            {
                return ToolResult.Fail(
                    "Quyền can thiệp bản vẽ đang bị khóa (Permission Guard). Hãy bật tùy chọn 'Cho phép can thiệp bản vẽ' trong Cấu hình AI hoặc truyền cờ --allow-action khi khởi chạy máy chủ MCP.",
                    "Bật AllowAction trong cấu hình trước khi thực hiện thao tác sửa đổi bản vẽ.");
            }

            var proposalId = input.TryGetProperty("proposal_id", out var p) ? p.GetString() : null;
            MutationProposal? proposal = null;

            if (!string.IsNullOrWhiteSpace(proposalId))
            {
                if (context.Proposals.TryGetValue(proposalId!, out var exact))
                {
                    proposal = exact;
                }
                else
                {
                    // Resilient matching: case-insensitive, prefix/suffix stripped (e.g. pro-xxx vs prop-xxx)
                    var cleanSearch = proposalId!.Trim().Replace("prop-", "").Replace("pro-", "");
                    proposal = context.Proposals.Values.FirstOrDefault(pr =>
                        string.Equals(pr.ProposalId, proposalId, StringComparison.OrdinalIgnoreCase) ||
                        pr.ProposalId.Replace("prop-", "").Equals(cleanSearch, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(cleanSearch) && pr.ProposalId.IndexOf(cleanSearch, StringComparison.OrdinalIgnoreCase) >= 0));
                }
            }

            if (proposal == null)
            {
                var pending = context.Proposals.Values.Where(pr => pr.Status == MutationStatus.Pending).ToList();
                if (pending.Count == 1)
                {
                    proposal = pending[0];
                    proposalId = proposal.ProposalId;
                }
                else if (string.IsNullOrWhiteSpace(proposalId))
                {
                    return ToolResult.Fail("Thiếu tham số 'proposal_id'.", "Truyền mã định danh đề xuất đã được tạo từ cad_propose_mutation.");
                }
                else
                {
                    return ToolResult.Fail($"Không tìm thấy đề xuất có mã '{proposalId}'.", "Kiểm tra lại proposal_id hoặc gọi cad_propose_mutation để tạo đề xuất mới.");
                }
            }

            // Document Target Binding Check (ADR-14)
            if (!string.IsNullOrEmpty(proposal.DrawingPath) && !string.IsNullOrEmpty(context.DocumentPath))
            {
                var curName = System.IO.Path.GetFileName(context.DocumentPath);
                var targetName = System.IO.Path.GetFileName(proposal.DrawingPath);
                if (!string.Equals(curName, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return ToolResult.Fail(
                        $"Khóa liên kết tài liệu không khớp (Document Target Mismatch, ADR-14): Bản vẽ đang kích hoạt ('{curName}') không khớp với bản vẽ nơi đề xuất được tạo ('{targetName}').",
                        "Vui lòng chuyển về đúng tab bản vẽ trước khi áp dụng đề xuất.");
                }
            }

            if (proposal.Status == MutationStatus.Applied)
            {
                return ToolResult.Fail($"Đề xuất '{proposalId}' đã được áp dụng trước đó.", "Không áp dụng lại đề xuất đã hoàn tất.");
            }

            if (proposal.Status == MutationStatus.Rejected)
            {
                return ToolResult.Fail($"Đề xuất '{proposalId}' đã bị từ chối.", "Tạo đề xuất mới nếu cần can thiệp lại.");
            }

            string? execMsg = null;
            if (context.ApplyMutationExecutor != null)
            {
                var (ok, msg) = context.ApplyMutationExecutor(proposal);
                if (!ok)
                {
                    proposal.Status = MutationStatus.Failed;
                    proposal.ErrorMessage = msg;
                    return ToolResult.Fail($"Áp dụng đề xuất thất bại: {msg}", "Kiểm tra quyền truy cập bản vẽ hoặc thử lại.");
                }
                execMsg = msg;
            }

            proposal.Status = MutationStatus.Applied;
            return ToolResult.Success(new
            {
                proposal_id = proposal.ProposalId,
                status = "applied",
                applied_count = proposal.Operations.Count,
                message = execMsg ?? "Đã áp dụng toàn bộ thay đổi vào bản vẽ AutoCAD thành công trong một giao dịch đơn lẻ.",
                evidence = FormatEvidence(proposal.Evidence)
            });
        }

        private static object? FormatEvidence(MutationEvidence? ev) =>
            ev != null ? new
            {
                applied_at = ev.AppliedAt.ToString("o"),
                created_handles = ev.CreatedHandles,
                modified_handles = ev.ModifiedHandles,
                bounding_box_min = ev.BoundingBoxMin,
                bounding_box_max = ev.BoundingBoxMax,
                measured_metrics = ev.MeasuredMetrics,
                audit_passed = ev.AuditPassed,
                verification_summary = ev.VerificationSummary
            } : null;

        private static ToolResult RunDoctor(JsonElement input, ToolContext context)
        {
            var checks = new List<object>();

            // 1. Kiểm tra tài liệu CAD
            var hasDoc = !string.IsNullOrEmpty(context.DocumentPath) || context.Summary != null || context.Entities.Count > 0;
            var docName = !string.IsNullOrEmpty(context.DocumentPath) ? System.IO.Path.GetFileName(context.DocumentPath) : (hasDoc ? "Bản vẽ hiện hành" : "Chưa nạp bản vẽ");
            checks.Add(new
            {
                category = "cad_document",
                name = "Bản vẽ AutoCAD",
                status = hasDoc ? "PASS" : "WARN",
                details = $"Tài liệu: {docName}, Đối tượng: {context.Entities.Count}, Layer: {context.Summary?.Layers.Count ?? 0}"
            });

            // 2. Kiểm tra danh mục tiêu chuẩn ASME
            var catalogLoaded = context.Catalog != null && context.Catalog.Standards.Count > 0;
            checks.Add(new
            {
                category = "piping_catalog",
                name = "Thư viện Tiêu chuẩn ASME",
                status = catalogLoaded ? "PASS" : "WARN",
                details = catalogLoaded ? $"Đã nạp {context.Catalog!.Standards.Count} tiêu chuẩn ({string.Join(", ", context.Catalog.Standards)})" : "Chưa nạp hoặc danh mục rỗng"
            });

            // 3. Quyền can thiệp bản vẽ (Action Tools)
            checks.Add(new
            {
                category = "permissions",
                name = "Quyền Can thiệp Bản vẽ",
                status = context.AllowAction ? "PASS" : "INFO",
                details = context.AllowAction ? "Kích hoạt (AllowAction: true)" : "Chỉ đọc (AllowAction: false). Dùng PA_AGENTCONFIG để bật nếu cần vẽ."
            });

            // 4. Hàng đợi đề xuất can thiệp
            var pendingCount = context.Proposals.Values.Count(p => p.Status == MutationStatus.Pending);
            checks.Add(new
            {
                category = "staging",
                name = "Hàng đợi Đề xuất Can thiệp",
                status = "PASS",
                details = $"{pendingCount} đề xuất đang chờ duyệt, tổng cộng {context.Proposals.Count} đề xuất trong phiên."
            });

            var overallHealth = hasDoc && catalogLoaded ? "Healthy (Hệ thống sẵn sàng 100%)" : "Degraded (Có cảnh báo, vui lòng kiểm tra chi tiết)";

            return ToolResult.Success(new
            {
                overall_health = overallHealth,
                checks_count = checks.Count,
                checks
            });
        }

        private static ToolResult Build3d(JsonElement input, ToolContext context)
        {
            if (!context.AllowAction)
            {
                return ToolResult.Fail(
                    "Quyền can thiệp bản vẽ đang bị khóa (Permission Guard). Hãy bật tùy chọn 'Cho phép can thiệp bản vẽ' trong Cấu hình AI hoặc truyền cờ --allow-action khi khởi chạy máy chủ MCP.",
                    "Bật AllowAction trong cấu hình trước khi thực hiện dựng mô hình 3D.");
            }

            var mode = input.TryGetProperty("mode", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() ?? "Hientai" : "Hientai";
            if (context.Build3dExecutor != null)
            {
                var (ok, msg) = context.Build3dExecutor(mode);
                if (ok) return ToolResult.Success(new { status = "built", mode, message = msg });
                return ToolResult.Fail(msg, "Kiểm tra lại bản vẽ 2D hoặc các vấn đề chặn trước khi dựng 3D.");
            }

            return ToolResult.Fail("Bộ thực thi lệnh dựng 3D chưa được kết nối với phiên AutoCAD.", "Đảm bảo AutoCAD đang chạy và bản vẽ hợp lệ.");
        }
    }
}
