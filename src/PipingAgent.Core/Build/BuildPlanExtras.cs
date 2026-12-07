using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Equipment;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Pms;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Shapes;

namespace PipingAgent.Core.Build
{
    /// <summary>Cấu kiện nối tiếp: khối theo chiều dài danh mục đặt trên trục ống, S4-09.</summary>
    public sealed class ComponentItem : BuildItem
    {
        public Point3 Position { get; set; }

        public Vector3 Axis { get; set; }

        public double Length { get; set; }

        public string Type { get; set; } = string.Empty;

        public string? Tag { get; set; }

        /// <summary>Kiểu con để chọn hình: mặt bích <c>so</c> hoặc <c>blind</c>, van bướm <c>wafer</c>, van khác <c>flanged</c>.</summary>
        public string Subtype { get; set; } = string.Empty;

        /// <summary>
        /// Kích thước dựng hình, mm, từ <see cref="Catalog.ComponentDims"/>: mặt bích <c>D</c>, <c>C</c>, <c>N</c>, <c>HOLE</c>, <c>T</c>, <c>HUBOD</c>, <c>RF</c>;
        /// côn thu <c>ODNEAR</c> phía ống đang nối và <c>ODFAR</c>; olet <c>BOSSOD</c>, <c>BOSSLEN</c>, <c>RUNOD</c>.
        /// </summary>
        public Dictionary<string, double> Dims { get; } = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Hướng nhánh của olet, từ tâm ống chính ra ngoài. Null với cấu kiện nối tiếp.</summary>
        public Vector3? BranchDirection { get; set; }

        /// <summary>Đúng khi cấu kiện trùm lên ống, như cổ mặt bích SO hay olet, nên không cắt ống.</summary>
        public bool OverlapsPipe { get; set; }

        public string Operator { get; set; } = string.Empty;

        public string ShapeId { get; set; } = string.Empty;

        public string? PartNumber { get; set; }

        public override string Kind => "COMPONENT";
    }

    /// <summary>Một khối cơ bản đã tính số, trong hệ trục cục bộ của thiết bị.</summary>
    public sealed class PrimitiveItem
    {
        public string Shape { get; set; } = string.Empty;

        public string Axis { get; set; } = "z";

        public double Diameter { get; set; }

        public double TopDiameter { get; set; }

        public double Length { get; set; }

        public double[] Size { get; set; } = new double[3];

        public double[] Center { get; set; } = new double[3];
    }

    /// <summary>Thiết bị: gốc, góc xoay và các khối cơ bản từ định nghĩa, S4-10. Cách dựng theo mục 7.8.5.</summary>
    public sealed class EquipmentItem : BuildItem
    {
        public string Tag { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public Point3 Origin { get; set; }

        public double RotationDeg { get; set; }

        public List<PrimitiveItem> Primitives { get; } = new List<PrimitiveItem>();

        public override string Kind => "EQUIPMENT";
    }

    /// <summary>Cột hoặc dầm dạng hộp theo tiết diện, S4-11.</summary>
    public sealed class StructureItem : BuildItem
    {
        public string Type { get; set; } = string.Empty;

        public Point3 Start { get; set; }

        public Point3 End { get; set; }

        /// <summary>Cạnh tiết diện vuông, mm.</summary>
        public double SectionSize { get; set; }

        public override string Kind => "STRUCTURE";
    }

    public static class BuildPlanExtras
    {
        /// <summary>
        /// Bổ sung cấu kiện, thiết bị, kết cấu vào kế hoạch và cắt ống hai bên cấu kiện. Gọi sau <see cref="BuildPlan.FromModel"/>.
        /// Tra cứu kích thước ưu tiên catalog (ASME B16.5 / B16.10) kèm dự phòng Catalog.ComponentDims.
        /// </summary>
        public static void AddExtras(this BuildPlan plan, PipingModel model, BuildOptions options, EquipmentLibrary? library, double defaultSectionSize = 300, PipeCatalog? catalog = null, string? standard = null)
            => AddExtras(plan, model, options, library, defaultSectionSize, catalog, standard, null, null, null);

        public static void AddExtras(this BuildPlan plan, PipingModel model, BuildOptions options, EquipmentLibrary? library, double defaultSectionSize, PipeCatalog? catalog, string? standard, PmsLibrary? pms, ConventionProfile? profile = null, ShapeLibrary? shapes = null)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (model == null) throw new ArgumentNullException(nameof(model));

            EnrichTopologyItemsFromPms(plan, pms, profile);

            ResolveStackedSegmentIds(model.Components, plan.Pipes);
            foreach (var c in model.Components)
            {
                // Co uốn (bend) hoặc cút (elbow) đã được tạo thành ElbowItem trong plan.Elbows; không tạo ComponentItem trùng lặp làm tách đứt ống
                if (string.Equals(c.Type, "bend", StringComparison.OrdinalIgnoreCase) || string.Equals(c.Type, "elbow", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(c.SegmentId) || c.Dn <= 0)
                {
                    plan.Skipped.Add($"{c.Id}: không nằm trên đoạn ống hoặc thiếu DN");
                    continue;
                }

                // Đoạn ống có thể đã bị cấu kiện trước cắt thành các mảnh <id>-a, <id>-b; lấy mảnh gần vị trí cấu kiện nhất.
                var pipe = plan.Pipes.Where(p => p.IrId == c.SegmentId || p.IrId.StartsWith(c.SegmentId + "-", StringComparison.Ordinal))
                    .OrderBy(p => DistanceToPipe(p, c.Position)).FirstOrDefault();
                if (pipe == null)
                {
                    plan.Skipped.Add($"{c.Id}: đoạn ống {c.SegmentId} không được dựng");
                    continue;
                }

                var isTubingLine = Catalog.ComponentDims.IsTubing(pipe.LineTag, standard)
                    || (c.Dn > 0 && c.Dn <= 25 && pipe.Od > 0
                        && Math.Abs(pipe.Od - Catalog.ComponentDims.TubingOd(c.Dn)) < 1.0
                        && Math.Abs(pipe.Od - Catalog.ComponentDims.PipeOd(c.Dn)) > 2.0);
                var stdPipe = isTubingLine ? "ASTM-TUBING" : "ASME-B36.10";
                var resolvedOd = (c.Dn == pipe.Dn && pipe.Od > 0)
                    ? pipe.Od
                    : (catalog?.PipeOd(stdPipe, c.Dn) is { Found: true } catOd
                        ? catOd.Value
                        : (isTubingLine ? Catalog.ComponentDims.TubingOd(c.Dn) : Catalog.ComponentDims.PipeOd(c.Dn)));

                var length = c.Length > 0 ? c.Length : resolvedOd * 1.5;
                var layerKind = c.Type switch
                {
                    "flange" or "flange_blind" or "spectacle_blind" => "FLANGE",
                    "instrument" or "instrument_gauge" => "INSTRUMENT",
                    "olet" or "plug" or "tube_plug" or "cap" or "bulkhead_union" or "union" or "connector" or "nipple" => "FITTING",
                    var t when t.StartsWith("reducer", StringComparison.OrdinalIgnoreCase) => "FITTING",
                    _ => "VALVE"
                };
                var item = new ComponentItem
                {
                    IrId = c.Id,
                    LineTag = pipe.LineTag,
                    PipingSpec = (c.Attributes != null && c.Attributes.TryGetValue("spec", out var specAttr) && !string.IsNullOrWhiteSpace(specAttr.Value))
                        ? specAttr.Value
                        : pipe.PipingSpec,
                    Dn = c.Dn,
                    Od = resolvedOd,
                    Layer = BuildPlan.LayerName(options.LayerPattern, pipe.LineTag, layerKind, c.Dn),
                    Position = c.Position,
                    Axis = c.Axis,
                    Length = length,
                    Type = c.Type,
                    Tag = c.Tag,
                    SourceHandles = c.Prov?.Sources.ToList() ?? new List<string>(),
                };
                if (ShouldUsePmsResolver(item, c, pms))
                {
                    DescribeWithPmsResolver(item, c, pipe, plan, catalog, standard, pms, profile, shapes);
                }
                else
                {
                    Describe(item, c, pipe, plan, catalog, standard);
                    if (string.IsNullOrEmpty(item.CatalogStandard))
                    {
                        item.CatalogStandard = standard ?? profile?.FittingStandard ?? string.Empty;
                    }
                }
                if (c.Type.StartsWith("reducer", StringComparison.OrdinalIgnoreCase))
                {
                    var dup = plan.Components.FirstOrDefault(p => p.Type.StartsWith("reducer", StringComparison.OrdinalIgnoreCase) && p.Position.DistanceTo(item.Position) < 60);
                    if (dup != null)
                    {
                        var nodeH = model.Nodes.FirstOrDefault(n => n.Id == dup.IrId)?.Params is { } np && np.TryGetValue("H", out var hv) ? hv : 0.0;
                        var wasClamped = nodeH > 0 && dup.Length < nodeH - 0.5;
                        if (dup.IrId.StartsWith("node-", StringComparison.OrdinalIgnoreCase)) dup.IrId = item.IrId;
                        if (!string.IsNullOrEmpty(item.Tag)) dup.Tag = item.Tag;
                        if (item.Length > 0 && !wasClamped) dup.Length = item.Length;
                        if (!dup.Dims.ContainsKey("DN_NEAR"))
                        {
                            foreach (var kv in item.Dims) dup.Dims[kv.Key] = kv.Value;
                        }
                        if (item.Type == "reducer_eccentric")
                        {
                            dup.Type = "reducer_eccentric";
                            dup.Subtype = "eccentric";
                            if (item.Dims.TryGetValue("OFFSET", out var offMerged)) dup.Dims["OFFSET"] = offMerged;
                            if (item.Dims.TryGetValue("FLAT_SIDE", out var fsMerged)) dup.Dims["FLAT_SIDE"] = fsMerged;
                            if (item.Dims.TryGetValue("OFFSET", out var offCheck) && offCheck > 0)
                            {
                                SplitShiftedEccentricPipe(plan, pipe, dup, offCheck);
                            }
                        }
                        continue;
                    }
                }
                plan.Components.Add(item);
                if (!item.OverlapsPipe && item.Subtype != "angle")
                {
                    SplitPipe(plan, pipe, item);
                    if (item.Type == "reducer_eccentric" && item.Dims.TryGetValue("OFFSET", out var offVal) && offVal > 0 && pipe != null)
                    {
                        SplitShiftedEccentricPipe(plan, pipe, item, offVal);
                    }
                }
            }

            foreach (var eq in model.Equipment)
            {
                var item = new EquipmentItem
                {
                    IrId = eq.Id,
                    LineTag = eq.Tag,
                    Tag = eq.Tag,
                    Type = eq.Type,
                    Layer = BuildPlan.LayerName(options.LayerPattern, "EQUIP", eq.Type.ToUpperInvariant(), 0),
                    Origin = eq.Geometry.Origin,
                    RotationDeg = eq.Geometry.RotationDeg,
                    SourceHandles = eq.Prov?.Sources.ToList() ?? new List<string>(),
                };
                var def = library?.Find(eq.Type);
                try
                {
                    if (def != null)
                    {
                        foreach (var b in def.Body) item.Primitives.Add(Evaluate(b, eq.Geometry.Params));
                    }
                    else if (eq.Type == "instrument_gauge")
                    {
                        var p = eq.Geometry.Params;
                        var d = p.TryGetValue("D", out var dd) ? dd : 50.0;
                        var h = p.TryGetValue("H", out var hh) ? hh : 35.0;
                        var stemD = p.TryGetValue("d", out var sd) ? sd : 10.0;
                        item.Primitives.Add(new PrimitiveItem { Shape = "cylinder", Size = new[] { stemD, stemD, 20.0 }, Center = new[] { 0, 0, 10.0 } });
                        item.Primitives.Add(new PrimitiveItem { Shape = "cylinder", Size = new[] { d, d, h }, Center = new[] { 0, 0, 20.0 + h / 2 } });
                    }
                    else
                    {
                        var genericDef = library?.Find(EquipmentLibrary.GenericBox);
                        if (genericDef != null)
                        {
                            foreach (var b in genericDef.Body) item.Primitives.Add(Evaluate(b, eq.Geometry.Params));
                        }
                        else
                        {
                            var p = eq.Geometry.Params;
                            var h = p.TryGetValue("H", out var hh) ? hh : 2000;
                            item.Primitives.Add(new PrimitiveItem { Shape = "box", Size = new[] { p.TryGetValue("L", out var l) ? l : 1000, p.TryGetValue("W", out var w) ? w : 1000, h }, Center = new[] { 0, 0, h / 2 } });
                        }
                    }

                    plan.EquipmentItems.Add(item);
                }
                catch (ExpressionException ex)
                {
                    plan.Skipped.Add($"{eq.Id}: {ex.Message}");
                }
            }

            foreach (var st in model.Structures)
            {
                if (st.Points.Count < 2)
                {
                    plan.Skipped.Add($"{st.Id}: thiếu điểm");
                    continue;
                }

                if (!st.Tos.HasValue)
                {
                    // Không biết cao độ mặt trên thì không dựng, vì hộp ở cao độ mặc định chỉ che ống thật.
                    plan.Skipped.Add($"{st.Id}: chưa có cao độ mặt trên kết cấu");
                    continue;
                }

                plan.Structures.Add(new StructureItem
                {
                    IrId = st.Id,
                    LineTag = "STRUCT",
                    Type = st.Type,
                    Layer = BuildPlan.LayerName(options.LayerPattern, "STRUCT", st.Type.ToUpperInvariant(), 0),
                    Start = st.Points[0],
                    End = st.Points[1],
                    SectionSize = SectionSize(st.Section, defaultSectionSize),
                    SourceHandles = st.Prov?.Sources.ToList() ?? new List<string>(),
                });
            }

            // Port-to-Port Assembly Architecture (ADR-0035): loại bỏ hoàn toàn khe hở bằng cách căn chỉnh pipe spools theo Port
            PortToPortAssembler.Assemble(plan, model);
        }

        /// <summary>
        /// Chọn kiểu con và tra kích thước dựng hình từ <see cref="Catalog.ComponentDims"/>. Chiều dài trong IR giữ nguyên khi đã đọc từ kích thước
        /// hoặc danh mục; chỉ thay chiều dài mặc định bằng số danh mục. Côn thu hướng đầu nhỏ hay đầu lớn về phía ống đang nối theo DN ống đó.
        /// </summary>
        private static void Describe(ComponentItem item, Component c, PipeItem pipe, BuildPlan plan, PipeCatalog? catalog, string? standard)
        {
            string Attr(string key) => c.Attributes != null && c.Attributes.TryGetValue(key, out var a) ? a.Value ?? string.Empty : string.Empty;
            var description = Attr("description").ToUpperInvariant();
            var lengthBy = c.Attributes != null && c.Attributes.TryGetValue("length", out var lb) ? lb.By : "default";
            var fromDefault = lengthBy == "default" || string.IsNullOrEmpty(lengthBy);
            int.TryParse(Attr("dn2"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var dn2);
            if (dn2 == 0 && int.TryParse(Attr("dn_small"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ds))
            {
                dn2 = ds;
            }

            switch (c.Type)
            {
                case "flange":
                case "flange_blind":
                {
                    item.Subtype = (c.Type == "flange_blind" || description.Contains("BLIND") || description.Contains("BL ")) ? "blind" : (description.Contains("WN") ? "wn" : "so");
                    var flgType = item.Subtype == "blind" ? "FLG_BL" : (item.Subtype == "wn" ? "FLG_WN" : "FLG_SO");
                    var flgStd = standard ?? "ASME-B16.5";
                    var catFlg = catalog?.Fitting(flgStd, flgType, c.Dn);
                    if (catFlg.HasValue && catFlg.Value.Found)
                    {
                        var dims = catFlg.Value.Value.Dims;
                        if (dims.TryGetValue("OD", out var odVal)) item.Dims["D"] = odVal;
                        if (dims.TryGetValue("BC", out var bcVal)) item.Dims["C"] = bcVal;
                        if (dims.TryGetValue("tf", out var tfVal)) item.Dims["T"] = tfVal;
                        if (dims.TryGetValue("L", out var lVal) && fromDefault) item.Length = lVal;
                        else if (fromDefault) item.Length = item.Subtype == "blind" ? (dims.TryGetValue("tf", out var tVal) ? tVal : 20) : (item.Subtype == "wn" ? (dims.TryGetValue("L", out var ln) ? ln : 50) : (dims.TryGetValue("tf", out var tso) ? tso + 10 : 30));
                        if (dims.TryGetValue("N", out var nVal)) item.Dims["N"] = nVal;
                        else item.Dims["N"] = c.Dn >= 400 ? 16 : (c.Dn >= 250 ? 12 : (c.Dn >= 100 ? 8 : 4));
                        if (dims.TryGetValue("hole", out var hVal)) item.Dims["HOLE"] = hVal;
                        else item.Dims["HOLE"] = Math.Max(15, item.Dims.TryGetValue("D", out var dVal) ? dVal * 0.07 : 18);
                        item.Dims["HUBOD"] = item.Od * 1.2;
                        item.Dims["RF"] = (item.Dims.TryGetValue("C", out var cVal) ? cVal : 100) - item.Dims["HOLE"] - 6;
                    }
                    else
                    {
                        var f = Catalog.ComponentDims.Flange10K(c.Dn);
                        if (f != null)
                        {
                            item.Dims["D"] = f.D;
                            item.Dims["C"] = f.C;
                            item.Dims["N"] = f.Bolts;
                            item.Dims["HOLE"] = f.Hole;
                            item.Dims["T"] = f.T;
                            item.Dims["HUBOD"] = f.HubOd;
                            item.Dims["RF"] = f.RaisedFace;
                            if (fromDefault) item.Length = item.Subtype == "blind" ? f.T : f.HubLength;
                        }
                    }

                    item.OverlapsPipe = item.Subtype == "so";
                    break;
                }

                case "valve_butterfly":
                {
                    item.Subtype = "wafer";
                    var flgStd = standard ?? "ASME-B16.5";
                    var catFlg = catalog?.Fitting(flgStd, "FLG_SO", c.Dn);
                    if (catFlg.HasValue && catFlg.Value.Found)
                    {
                        var dims = catFlg.Value.Value.Dims;
                        if (dims.TryGetValue("OD", out var odVal)) item.Dims["D"] = odVal;
                        if (dims.TryGetValue("BC", out var bcVal)) item.Dims["C"] = bcVal;
                        if (dims.TryGetValue("hole", out var hVal)) item.Dims["HOLE"] = hVal;
                    }
                    else
                    {
                        var f = Catalog.ComponentDims.Flange10K(c.Dn);
                        if (f != null)
                        {
                            item.Dims["D"] = f.D;
                            item.Dims["C"] = f.C;
                            item.Dims["HOLE"] = f.Hole;
                        }
                    }

                    var vLookup = catalog?.FittingDim("ASME-B16.10", c.Type.ToUpperInvariant(), c.Dn, "L");
                    if (fromDefault && vLookup.HasValue && vLookup.Value.Found)
                    {
                        item.Length = vLookup.Value.Value + 2 * Catalog.ComponentDims.Gasket;
                    }
                    else
                    {
                        var ff = Catalog.ComponentDims.ValveFaceToFace(c.Type, c.Dn);
                        if (fromDefault && ff.HasValue) item.Length = ff.Value + 2 * Catalog.ComponentDims.Gasket;
                    }
                    if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bd)) item.BranchDirection = ParseVector(bd.Value);
                    break;
                }

                case "valve_globe":
                case "valve_gate":
                case "valve_ball":
                case "valve_check":
                case "valve":
                case "tube_ball_valve":
                {
                    var isTubing = Catalog.ComponentDims.IsTubing(pipe.LineTag, standard)
                        || c.Type == "tube_ball_valve"
                        || description.Contains("COMPRESSION")
                        || description.Contains("HYLOK")
                        || description.Contains("SWAGELOK")
                        || (c.Dn > 0 && c.Dn <= 25 && Math.Abs(item.Od - Catalog.ComponentDims.TubingOd(c.Dn)) < 1.0 && Math.Abs(item.Od - Catalog.ComponentDims.PipeOd(c.Dn)) > 2.0);
                    if (isTubing)
                    {
                        item.Type = "tube_ball_valve";
                        item.Subtype = "compression";
                        if (c.Dn > 0) item.Od = Catalog.ComponentDims.TubingOd(c.Dn);

                        // TIER 2: Tìm kiếm theo part number trùng DN từ BOM trước, sau đó tra theo (HYLOK-SPEC, TUBE_BALL_VALVE, DN)
                        var partNo = Attr("part_number");
                        if (string.IsNullOrEmpty(partNo))
                        {
                            var desc = Attr("description");
                            var m = System.Text.RegularExpressions.Regex.Match(desc, @"(HB1H-\w+|CTA-\w+|CTR-\w+|CR-\w+|CPA-\w+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            if (m.Success) partNo = m.Groups[1].Value;
                        }

                        var catLookup = !string.IsNullOrEmpty(partNo) ? catalog?.FindByPartNumber(partNo) : null;
                        if (catLookup.HasValue && catLookup.Value.Found && catLookup.Value.Value.Dn > 0 && c.Dn > 0 && catLookup.Value.Value.Dn != c.Dn)
                        {
                            catLookup = null; // Tránh áp mã của DN khác (như HB1H-4T DN8 cho ống DN6 hay DN20)
                        }
                        if (!catLookup.HasValue || !catLookup.Value.Found)
                        {
                            catLookup = catalog?.Fitting("HYLOK-SPEC", "TUBE_BALL_VALVE", c.Dn);
                        }

                        if (catLookup.HasValue && catLookup.Value.Found)
                        {
                            var dims = catLookup.Value.Value.Dims;
                            foreach (var kv in dims) item.Dims[kv.Key] = kv.Value;
                            if (fromDefault && dims.TryGetValue("L", out var lVal)) item.Length = lVal;
                            else if (fromDefault) item.Length = dims.TryGetValue("BODY_LEN", out var bl) ? bl : Math.Round(Math.Max(item.Od * 5.0, 35.0), 1);
                            item.Dims["BODY_OD"] = dims.TryGetValue("BODY_OD", out var bo) ? bo : (dims.TryGetValue("G", out var g) ? g : Math.Round(item.Od * 1.45, 2));
                            item.Dims["STEM_H"] = dims.TryGetValue("STEM_H", out var sh) ? sh : (dims.TryGetValue("H", out var h) ? h : Math.Round(Math.Max(item.Od * 1.5, 10.0), 2));
                            item.Dims["HANDLE_LEN"] = dims.TryGetValue("HANDLE_LEN", out var hl) ? hl : (dims.TryGetValue("F", out var f) ? f : Math.Round(Math.Max(item.Od * 2.8, 22.0), 2));
                            item.Dims["NUT_OD"] = dims.TryGetValue("NUT_OD", out var no) ? no : (dims.TryGetValue("P", out var p) ? p : Math.Round(item.Od * 1.25, 2));
                        }
                        else
                        {
                            // TIER 3 Fallback tỷ lệ thuận theo item.Od (tuyệt đối không gán hằng số 18mm/75mm cố định cho mọi cỡ)
                            item.Dims["BODY_OD"] = Math.Round(item.Od * 1.45, 2);
                            item.Dims["STEM_H"] = Math.Round(Math.Max(item.Od * 1.5, 10.0), 2);
                            item.Dims["HANDLE_LEN"] = Math.Round(Math.Max(item.Od * 2.8, 22.0), 2);
                            item.Dims["NUT_OD"] = Math.Round(item.Od * 1.25, 2);
                            if (fromDefault) item.Length = Math.Round(Math.Max(item.Od * 5.0, 35.0), 1);
                        }

                        if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bd)) item.BranchDirection = ParseVector(bd.Value);
                        break;
                    }

                    var hasFlangeKw = description.Contains("FLG") || description.Contains("FLANGE")
                        || System.Text.RegularExpressions.Regex.IsMatch(description, @"\b(RF|FF|RJ|WN|SO|150#|300#|600#|10K|20K)\b");
                    var hasCompactKw = description.Contains("NPT") || description.Contains("THD") || description.Contains("THREAD")
                        || description.Contains("SCREW") || description.Contains("SCRD") || description.Contains("SOCKET")
                        || System.Text.RegularExpressions.Regex.IsMatch(description, @"\bSW\b");

                    if (hasCompactKw || (!hasFlangeKw && c.Dn > 0 && c.Dn <= 50))
                    {
                        item.Subtype = (description.Contains("SOCKET") || System.Text.RegularExpressions.Regex.IsMatch(description, @"\bSW\b")) ? "socket_weld" : "threaded";
                        item.Dims["BODY_OD"] = Math.Round(item.Od * 1.45, 1);
                        item.Dims["NUT_OD"] = Math.Round(item.Od * 1.25, 1);
                        if (fromDefault)
                        {
                            var catSmall = catalog?.FittingDim("ASME-B16.10", c.Type.ToUpperInvariant(), c.Dn, "L");
                            item.Length = (catSmall.HasValue && catSmall.Value.Found) ? catSmall.Value.Value : Math.Round(Math.Max(item.Od * 3.0, 50.0), 1);
                        }
                        if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bdCompact)) item.BranchDirection = ParseVector(bdCompact.Value);
                        break;
                    }

                    item.Subtype = "flanged";
                    var flgStd = standard ?? "ASME-B16.5";
                    var catFlg = catalog?.Fitting(flgStd, "FLG_SO", c.Dn);
                    if (catFlg.HasValue && catFlg.Value.Found)
                    {
                        if (catFlg.Value.Value.Dims.TryGetValue("OD", out var odVal)) item.Dims["D"] = odVal;
                        if (catFlg.Value.Value.Dims.TryGetValue("tf", out var tfVal)) item.Dims["T"] = tfVal;
                    }
                    else
                    {
                        var f = Catalog.ComponentDims.Flange10K(c.Dn);
                        if (f != null)
                        {
                            item.Dims["D"] = f.D;
                            item.Dims["T"] = f.T;
                        }
                        else
                        {
                            item.Dims["D"] = Math.Round(Math.Max(item.Od * 1.8, 35.0), 1);
                            item.Dims["T"] = Math.Round(Math.Max(8.0, item.Od * 0.09), 1);
                        }
                    }

                    var vLookup = catalog?.FittingDim("ASME-B16.10", c.Type.ToUpperInvariant(), c.Dn, "L");
                    if (fromDefault && vLookup.HasValue && vLookup.Value.Found)
                    {
                        item.Length = vLookup.Value.Value;
                    }
                    else
                    {
                        var ff = Catalog.ComponentDims.ValveFaceToFace(c.Type, c.Dn);
                        if (fromDefault && ff.HasValue) item.Length = ff.Value;
                    }
                    if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bd2)) item.BranchDirection = ParseVector(bd2.Value);
                    break;
                }

                case "valve_relief":
                {
                    var isTubing = Catalog.ComponentDims.IsTubing(pipe.LineTag, standard)
                        || (c.Dn > 0 && c.Dn <= 25 && Math.Abs(item.Od - Catalog.ComponentDims.TubingOd(c.Dn)) < 1.0 && Math.Abs(item.Od - Catalog.ComponentDims.PipeOd(c.Dn)) > 2.0);
                    item.Type = "valve_relief";
                    if (c.Dn > 0) item.Od = isTubing ? Catalog.ComponentDims.TubingOd(c.Dn) : Catalog.ComponentDims.PipeOd(c.Dn);
                    if (string.Equals(Attr("subtype"), "angle", StringComparison.OrdinalIgnoreCase))
                    {
                        item.Subtype = "angle";
                        var outDn = dn2 > 0 ? dn2 : c.Dn;
                        var outOd = isTubing ? Catalog.ComponentDims.TubingOd(outDn) : Catalog.ComponentDims.PipeOd(outDn);
                        var leg = double.TryParse(Attr("leg"), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedLeg) && parsedLeg > 0
                            ? parsedLeg : Math.Max(item.Length * 0.5, 22.0);
                        item.Dims["LEG"] = leg;
                        item.Dims["DN_OUT"] = outDn;
                        item.Dims["OD_OUT"] = outOd;
                        item.Dims["BODY_OD"] = Math.Round(Math.Max(Math.Max(item.Od, outOd) * 1.55, 16.0), 1);
                        item.Dims["STEM_H"] = Math.Round(Math.Max(Math.Max(item.Od, outOd) * 2.6, 32.0), 1);
                        if (fromDefault) item.Length = Math.Round(leg * 2.0, 1);
                    }
                    else
                    {
                        item.Subtype = isTubing ? "compression" : "flanged";
                        item.Dims["BODY_OD"] = Math.Round(Math.Max(item.Od * 1.55, 12.0), 1);
                        item.Dims["STEM_H"] = Math.Round(Math.Max(item.Od * 2.4, 22.0), 1);
                        if (fromDefault) item.Length = isTubing ? Math.Round(Math.Max(item.Od * 4.5, 32.0), 1) : Math.Round(Math.Max(item.Od * 2.5, c.Dn * 2.0 + 40.0), 1);
                    }
                    if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bdRelief)) item.BranchDirection = ParseVector(bdRelief.Value);
                    break;
                }

                case "instrument":
                case "instrument_gauge":
                {
                    var isTubing = Catalog.ComponentDims.IsTubing(pipe.LineTag, standard);
                    item.Type = "instrument";
                    item.Subtype = "threaded";
                    if (c.Dn > 0) item.Od = isTubing ? Catalog.ComponentDims.TubingOd(c.Dn) : Catalog.ComponentDims.PipeOd(c.Dn);
                    var dialD = Math.Max(50.0, Math.Min(100.0, item.Od * 2.5));
                    item.Dims["DIAL_D"] = dialD;
                    item.Dims["DIAL_T"] = Math.Max(16.0, dialD * 0.3);
                    item.Dims["STEM_H"] = Math.Max(30.0, item.Od * 1.8);
                    item.Dims["STEM_OD"] = Math.Max(8.0, item.Od * 0.7);
                    item.Dims["HEX_OD"] = Math.Max(item.Od * 1.4, 14.0);
                    if (fromDefault) item.Length = 35.0;
                    if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bdInst))
                    {
                        item.BranchDirection = ParseVector(bdInst.Value);
                        if (item.BranchDirection.HasValue && pipe.Dn > c.Dn)
                        {
                            item.OverlapsPipe = true;
                        }
                    }
                    break;
                }

                case "reducer":
                case "reducer_eccentric":
                case "reducer_concentric":
                {
                    var isTubing = Catalog.ComponentDims.IsTubing(pipe.LineTag, standard);
                    var std = standard ?? (isTubing ? "ASTM-TUBING" : "ASME-B16.9");
                    var pipeStd = isTubing ? "ASTM-TUBING" : "ASME-B36.10";
                    var largeDn = Math.Max(c.Dn, dn2);
                    var smallDn = Math.Min(c.Dn, dn2 > 0 ? dn2 : c.Dn);
                    if (smallDn <= 0 || smallDn == largeDn) smallDn = (int)Math.Round(largeDn * 0.7);

                    var largeOd = catalog?.PipeOd(pipeStd, largeDn);
                    var large = (largeOd.HasValue && largeOd.Value.Found) ? largeOd.Value.Value : (isTubing ? Catalog.ComponentDims.TubingOd(largeDn) : Catalog.ComponentDims.PipeOd(largeDn));
                    var smallOd = catalog?.PipeOd(pipeStd, smallDn);
                    var small = (smallOd.HasValue && smallOd.Value.Found) ? smallOd.Value.Value : (isTubing ? Catalog.ComponentDims.TubingOd(smallDn) : Catalog.ComponentDims.PipeOd(smallDn));

                    // Axis luôn định hướng từ đầu lớn (posUp) về đầu nhỏ (posDown), tức Port A (-axis) = đầu lớn, Port B (+axis) = đầu nhỏ.
                    var taper = Attr("taper");
                    var isSmallToLarge = taper == "B_to_A";
                    item.Dims["ODNEAR"] = isSmallToLarge ? small : large;
                    item.Dims["ODFAR"] = isSmallToLarge ? large : small;
                    item.Dims["DN_NEAR"] = isSmallToLarge ? smallDn : largeDn;
                    item.Dims["DN_FAR"] = isSmallToLarge ? largeDn : smallDn;

                    var subtype = Attr("subtype");
                    if (string.Equals(subtype, "eccentric", StringComparison.OrdinalIgnoreCase) || c.Type == "reducer_eccentric")
                    {
                        item.Subtype = "eccentric";
                        item.Type = "reducer_eccentric";
                        var offsetStr = Attr("offset");
                        double offsetVal;
                        if (double.TryParse(offsetStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedOff) && parsedOff > 0)
                        {
                            offsetVal = parsedOff;
                        }
                        else
                        {
                            offsetVal = Math.Abs(large - small) / 2.0;
                        }
                        item.Dims["OFFSET"] = offsetVal;
                        var flatSide = Attr("flat_side")?.ToLowerInvariant() ?? "down";
                        item.Dims["FLAT_SIDE"] = flatSide == "up" ? 2.0 : 1.0;
                    }

                    if (fromDefault)
                    {
                        if (isTubing)
                        {
                            item.Length = 35.0;
                        }
                        else
                        {
                            var hLookup = catalog?.FittingDim(std, "RED", largeDn, "H", smallDn);
                            if (hLookup.HasValue && hLookup.Value.Found)
                            {
                                item.Length = hLookup.Value.Value;
                            }
                            else
                            {
                                var h = Catalog.ComponentDims.ConcentricReducerLength(largeDn);
                                item.Length = h ?? Math.Round(largeDn * 0.75 + 50.0);
                            }
                        }
                    }
                    break;
                }

                case "olet":
                {
                    var branchDn = dn2 > 0 ? dn2 : c.Dn;
                    var hc = Catalog.ComponentDims.HalfCoupling(branchDn);
                    item.Dims["BOSSOD"] = hc?.Od ?? Catalog.ComponentDims.PipeOd(branchDn) * 1.4;
                    item.Dims["BOSSLEN"] = hc?.L ?? Math.Max(20, branchDn * 1.0);
                    // Ống chính: đoạn ống cùng DN với mục olet gần vị trí nhất; không có thì lấy ống đang nối.
                    var run = plan.Pipes.Where(p => p.Dn == c.Dn).OrderBy(p => DistanceToPipe(p, c.Position)).FirstOrDefault();
                    item.Dims["RUNOD"] = run?.Od ?? Catalog.ComponentDims.PipeOd(c.Dn);
                    var branchDir = c.Attributes != null && c.Attributes.TryGetValue("branch", out var bd) ? ParseVector(bd.Value) : null;
                    item.BranchDirection = branchDir ?? (pipe.Dn == branchDn ? AwayFrom(pipe, c.Position) : (Vector3?)null);
                    item.Length = item.Dims["BOSSLEN"];
                    item.OverlapsPipe = true;
                    break;
                }

                case "plug":
                case "tube_plug":
                case "cap":
                {
                    var isTubing = Catalog.ComponentDims.IsTubing(pipe.LineTag, standard) || c.Type == "tube_plug";
                    item.Type = isTubing ? "tube_plug" : "cap";
                    item.Subtype = "compression";
                    if (c.Dn > 0) item.Od = isTubing ? Catalog.ComponentDims.TubingOd(c.Dn) : Catalog.ComponentDims.PipeOd(c.Dn);
                    item.Dims["BODY_OD"] = isTubing ? Math.Max(item.Od * 1.35, 16.0) : Math.Max(item.Od * 1.2, 25.0);
                    item.Length = isTubing ? 18.0 : 25.0;
                    break;
                }

                case "bulkhead_union":
                {
                    item.Type = "bulkhead_union";
                    item.Subtype = "compression";
                    if (c.Dn > 0) item.Od = Catalog.ComponentDims.TubingOd(c.Dn);
                    item.Dims["NUT_OD"] = Math.Max(item.Od * 1.8, 22.0);
                    item.Length = 28.0;
                    break;
                }

                case "spectacle_blind":
                {
                    item.Type = "spectacle_blind";
                    var descSb = Attr("description")?.ToUpperInvariant() ?? string.Empty;
                    var isBlindPlate = string.Equals(Attr("subtype"), "blind", StringComparison.OrdinalIgnoreCase)
                        || descSb.Contains("CLOSED")
                        || (descSb.Contains("BLIND") && !descSb.Contains("SPECTACLE") && !descSb.Contains("SPACER"));
                    item.Subtype = isBlindPlate ? "blind" : "sandwich";
                    var flgStd = standard ?? "ASME-B16.5";
                    var catFlg = catalog?.Fitting(flgStd, "FLG_SO", c.Dn);
                    var dVal = catFlg.HasValue && catFlg.Value.Found && catFlg.Value.Value.Dims.TryGetValue("OD", out var od) ? od : (item.Od * 1.8);
                    item.Dims["D"] = dVal;
                    if (fromDefault) item.Length = 15.0;
                    break;
                }

                case "strainer":
                {
                    item.Type = "strainer";
                    item.Subtype = "y_strainer";
                    item.Dims["D"] = item.Od * 1.65;
                    if (fromDefault) item.Length = Math.Max(item.Od * 3.5, c.Dn * 1.5);
                    if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bd)) item.BranchDirection = ParseVector(bd.Value);
                    break;
                }

                case "union":
                {
                    item.Type = "union";
                    item.Subtype = "threaded_or_sw";
                    item.Dims["NUT_OD"] = item.Od * 1.4;
                    if (fromDefault) item.Length = Math.Round(Math.Max(item.Od * 2.2, 24.0), 1);
                    break;
                }

                case "nipple":
                {
                    item.Type = "nipple";
                    item.Subtype = "threaded_or_sw";
                    item.Dims["BODY_OD"] = item.Od;
                    if (fromDefault) item.Length = Math.Max(50.0, c.Dn * 1.5);
                    break;
                }

                case "expansion_joint":
                {
                    item.Type = "expansion_joint";
                    item.Subtype = "bellows";
                    item.Dims["BELLOWS_OD"] = item.Od * 1.35;
                    if (fromDefault) item.Length = Math.Max(150, c.Dn * 1.2);
                    break;
                }
            }
        }

        private static bool ShouldUsePmsResolver(ComponentItem item, Component c, PmsLibrary? pms)
        {
            if (pms != null && !string.IsNullOrWhiteSpace(item.PipingSpec)) return true;
            if (c.Attributes == null) return false;
            return c.Attributes.ContainsKey("rating")
                || c.Attributes.ContainsKey("end_connection")
                || c.Attributes.ContainsKey("shape_id")
                || c.Attributes.ContainsKey("spec");
        }

        private static void EnrichTopologyItemsFromPms(BuildPlan plan, PmsLibrary? pms, ConventionProfile? profile)
        {
            var seenWarnings = new HashSet<string>(plan.Warnings, StringComparer.Ordinal);
            void WarnOnce(string? w)
            {
                if (!string.IsNullOrWhiteSpace(w) && seenWarnings.Add(w!)) plan.Warnings.Add(w!);
            }

            foreach (var p in plan.Pipes)
            {
                if (pms != null && !string.IsNullOrWhiteSpace(p.PipingSpec))
                {
                    var res = pms.Resolve(p.PipingSpec, "pipe", p.Dn, null);
                    if (res.Found)
                    {
                        p.CatalogStandard = res.CatalogStandard ?? profile?.PipeStandard ?? "ASME-B36.10";
                        p.Schedule = res.Schedule ?? string.Empty;
                        p.EndConnection = res.EndConnection ?? string.Empty;
                        p.Rating = res.Rating ?? string.Empty;
                    }
                    else
                    {
                        p.CatalogStandard = profile?.PipeStandard ?? "ASME-B36.10";
                        WarnOnce(res.Reason);
                    }
                }
                else if (string.IsNullOrEmpty(p.CatalogStandard))
                {
                    p.CatalogStandard = profile?.PipeStandard ?? "ASME-B36.10";
                }
            }

            foreach (var e in plan.Elbows)
            {
                if (pms != null && !string.IsNullOrWhiteSpace(e.PipingSpec))
                {
                    var res = pms.Resolve(e.PipingSpec, "elbow", e.Dn, null);
                    if (res.Found)
                    {
                        e.CatalogStandard = res.CatalogStandard ?? profile?.FittingStandard ?? "ASME-B16.9";
                        e.Schedule = res.Schedule ?? string.Empty;
                        e.EndConnection = res.EndConnection ?? string.Empty;
                        e.Rating = res.Rating ?? string.Empty;
                    }
                    else
                    {
                        e.CatalogStandard = profile?.FittingStandard ?? "ASME-B16.9";
                        WarnOnce(res.Reason);
                    }
                }
                else if (string.IsNullOrEmpty(e.CatalogStandard))
                {
                    e.CatalogStandard = profile?.FittingStandard ?? "ASME-B16.9";
                }
            }

            foreach (var t in plan.Tees)
            {
                if (pms != null && !string.IsNullOrWhiteSpace(t.PipingSpec))
                {
                    var res = pms.Resolve(t.PipingSpec, "tee", t.Dn, null);
                    if (res.Found)
                    {
                        t.CatalogStandard = res.CatalogStandard ?? profile?.FittingStandard ?? "ASME-B16.9";
                        t.Schedule = res.Schedule ?? string.Empty;
                        t.EndConnection = res.EndConnection ?? string.Empty;
                        t.Rating = res.Rating ?? string.Empty;
                    }
                    else
                    {
                        t.CatalogStandard = profile?.FittingStandard ?? "ASME-B16.9";
                        WarnOnce(res.Reason);
                    }
                }
                else if (string.IsNullOrEmpty(t.CatalogStandard))
                {
                    t.CatalogStandard = profile?.FittingStandard ?? "ASME-B16.9";
                }
            }
        }

        private static void DescribeWithPmsResolver(
            ComponentItem item,
            Component c,
            PipeItem pipe,
            BuildPlan plan,
            PipeCatalog? catalog,
            string? standard,
            PmsLibrary? pms,
            ConventionProfile? profile,
            ShapeLibrary? shapes)
        {
            string Attr(string key) => c.Attributes != null && c.Attributes.TryGetValue(key, out var a) ? a.Value ?? string.Empty : string.Empty;

            // Giữ nguyên các hình thái chuyên biệt dựa trên thuộc tính đồ thị (côn lệch tâm, olet, góc xả áp, khí cụ nhánh)
            if (c.Type.StartsWith("reducer", StringComparison.OrdinalIgnoreCase)
                || c.Type == "olet"
                || c.Type == "instrument"
                || c.Type == "instrument_gauge"
                || (c.Type == "valve_relief" && string.Equals(Attr("subtype"), "angle", StringComparison.OrdinalIgnoreCase)))
            {
                var pmsSpecial = (!string.IsNullOrWhiteSpace(item.PipingSpec) && pms != null)
                    ? pms.Resolve(item.PipingSpec, c.Type, c.Dn, new PmsQueryHints { Description = Attr("description") })
                    : null;
                var effStd = pmsSpecial?.Found == true && !string.IsNullOrWhiteSpace(pmsSpecial.CatalogStandard)
                    ? pmsSpecial.CatalogStandard!
                    : standard;
                Describe(item, c, pipe, plan, catalog, effStd);
                if (pmsSpecial?.Found == true)
                {
                    item.CatalogStandard = pmsSpecial.CatalogStandard ?? effStd ?? string.Empty;
                    item.Rating = pmsSpecial.Rating ?? string.Empty;
                    item.Schedule = pmsSpecial.Schedule ?? string.Empty;
                    item.EndConnection = pmsSpecial.EndConnection ?? string.Empty;
                }
                else
                {
                    item.CatalogStandard = effStd ?? string.Empty;
                    if (pmsSpecial != null && !string.IsNullOrWhiteSpace(pmsSpecial.Reason) && !plan.Warnings.Contains(pmsSpecial.Reason!))
                    {
                        plan.Warnings.Add(pmsSpecial.Reason!);
                    }
                }
                return;
            }

            var lengthBy = c.Attributes != null && c.Attributes.TryGetValue("length", out var lb) ? lb.By : "default";
            var fromDefault = lengthBy == "default" || string.IsNullOrEmpty(lengthBy);
            int.TryParse(Attr("dn2"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var dn2);
            if (dn2 == 0 && int.TryParse(Attr("dn_small"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ds)) dn2 = ds;

            var req = new ComponentResolveRequest
            {
                ComponentType = c.Type,
                PipingSpec = item.PipingSpec,
                Dn = c.Dn,
                Dn2 = dn2 > 0 ? dn2 : (int?)null,
                LineTag = pipe.LineTag,
                Tag = c.Tag,
                PipeOdHint = item.Od,
                OverrideLength = !fromDefault && c.Length > 0 ? c.Length : (double?)null,
                PreserveExplicitLength = !fromDefault && c.Length > 0,
                OverrideSubtype = string.IsNullOrWhiteSpace(Attr("subtype")) ? null : Attr("subtype"),
                OverrideStandard = string.IsNullOrWhiteSpace(Attr("standard")) ? null : Attr("standard"),
                OverrideRating = string.IsNullOrWhiteSpace(Attr("rating")) ? null : Attr("rating"),
                OverrideSchedule = string.IsNullOrWhiteSpace(Attr("schedule")) ? null : Attr("schedule"),
                OverrideEndConnection = string.IsNullOrWhiteSpace(Attr("end_connection")) ? null : Attr("end_connection"),
                OverrideShapeId = string.IsNullOrWhiteSpace(Attr("shape_id")) ? null : Attr("shape_id"),
                ExplicitPartNumber = string.IsNullOrWhiteSpace(Attr("part_number")) ? null : Attr("part_number"),
                Description = Attr("description"),
            };

            var resolved = ComponentSpecResolver.Resolve(req, pms, catalog, profile, shapes);
            item.Type = resolved.ComponentType;
            item.Subtype = resolved.Subtype;
            item.CatalogStandard = resolved.CatalogStandard;
            item.Rating = resolved.Rating;
            item.Schedule = resolved.Schedule;
            item.EndConnection = resolved.EndConnection;
            item.Operator = resolved.Operator;
            item.ShapeId = resolved.ShapeId;
            item.PartNumber = resolved.PartNumber;
            item.OverlapsPipe = resolved.OverlapsPipe;
            if (resolved.Od > 0) item.Od = resolved.Od;
            if (resolved.Length > 0 && (fromDefault || item.Length <= 0)) item.Length = resolved.Length;
            foreach (var kv in resolved.Dims) item.Dims[kv.Key] = kv.Value;

            if (c.Attributes != null && c.Attributes.TryGetValue("branch", out var bd))
            {
                item.BranchDirection = ParseVector(bd.Value);
            }

            foreach (var w in resolved.Warnings)
            {
                if (!plan.Warnings.Contains(w)) plan.Warnings.Add(w);
            }
        }

        /// <summary>Gán SegmentId cho cấu kiện chưa có đoạn, lan truyền từ lân cận theo chuỗi xếp ngoài đầu hở.</summary>
        private static void ResolveStackedSegmentIds(IReadOnlyList<Component> components, IReadOnlyList<PipeItem> pipes)
        {
            if (pipes.Count == 0) return;
            foreach (var c in components)
            {
                if (string.Equals(c.Type, "bend", StringComparison.OrdinalIgnoreCase) || string.Equals(c.Type, "elbow", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(c.SegmentId) || c.Position == default) continue;
                var nearestPipe = pipes.OrderBy(p => DistanceToPipe(p, c.Position)).FirstOrDefault(p => DistanceToPipe(p, c.Position) < Math.Max(c.Dn * 2, 100));
                if (nearestPipe != null) c.SegmentId = nearestPipe.IrId;
            }

            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var c in components)
                {
                    if (!string.IsNullOrEmpty(c.SegmentId) || c.Position == default) continue;
                    var neighbor = components
                        .Where(other => !string.IsNullOrEmpty(other.SegmentId) && other.Position != default)
                        .OrderBy(other => other.Position.DistanceTo(c.Position))
                        .FirstOrDefault(other => other.Position.DistanceTo(c.Position) <= other.Length * 0.6 + Math.Max(c.Length, 50.0) + 60.0);
                    if (neighbor == null) continue;
                    c.SegmentId = neighbor.SegmentId;
                    changed = true;
                }
            }
        }

        private static void SplitShiftedEccentricPipe(BuildPlan plan, PipeItem? hostPipe, ComponentItem item, double offVal)
        {
            var axis = item.Axis.LengthSquared > 1e-12 ? item.Axis.Normalized() : Vector3.UnitX;
            var flatMode = item.Dims.TryGetValue("FLAT_SIDE", out var fsm) ? fsm : 1.0;
            var flatDir = BuildPorts.EccentricFlatDirection(axis, flatMode);
            var shiftedEnd = item.Position + flatDir * offVal;
            var shiftedPipe = plan.Pipes.FirstOrDefault(p => p != hostPipe &&
                (p.Start.DistanceTo(shiftedEnd) <= item.Length * 0.65 + 5.0 || p.End.DistanceTo(shiftedEnd) <= item.Length * 0.65 + 5.0));
            if (shiftedPipe == null) return;
            var savedPos = item.Position;
            item.Position = shiftedEnd;
            SplitPipe(plan, shiftedPipe, item);
            item.Position = savedPos;
        }

        private static Vector3? ParseVector(string? text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var parts = text!.Split(',');
            if (parts.Length != 3) return null;
            var v = new double[3];
            for (var i = 0; i < 3; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            }

            var vec = new Vector3(v[0], v[1], v[2]);
            return vec.Length > 0 ? vec.Normalized() : (Vector3?)null;
        }

        /// <summary>Hướng dọc ống nhánh đi ra xa điểm cho trước, lấy từ đầu ống gần điểm đó.</summary>
        private static Vector3 AwayFrom(PipeItem pipe, Point3 p)
        {
            var axis = pipe.End - pipe.Start;
            if (axis.Length <= 0) return Vector3.UnitZ;
            var dir = axis.Normalized();
            return pipe.Start.DistanceTo(p) <= pipe.End.DistanceTo(p) ? dir : dir * -1;
        }

        private static double DistanceToPipe(PipeItem pipe, Point3 p) => BuildPorts.DistanceToSegment(p, pipe.Start, pipe.End);

        private static void SplitPipe(BuildPlan plan, PipeItem pipe, ComponentItem c)
        {
            var axis = (pipe.End - pipe.Start);
            var total = axis.Length;
            if (total <= 0) return;
            var dir = axis.Normalized();
            var t = (c.Position - pipe.Start).Dot(dir);
            var half = c.Length / 2;
            var before = t - half;
            var after = total - (t + half);
            // Cấu kiện nằm ngoài đoạn ống, ví dụ mặt bích, van, bích mù xếp chồng ngoài đầu hở của nhánh: ống giữ nguyên.
            if (before >= total - 0.01 || t + half <= 0.01) return;
            plan.Pipes.Remove(pipe);
            if (before > 0.01)
            {
                var dnA = pipe.Dn;
                var odA = pipe.Od;
                if (c.Type.StartsWith("reducer", StringComparison.OrdinalIgnoreCase) && c.Dims.TryGetValue("DN_NEAR", out var dnNear) && c.Dims.TryGetValue("DN_FAR", out var dnFar))
                {
                    // Port A (NEAR) ở hướng -c.Axis, Port B (FAR) ở hướng +c.Axis
                    // pA ở phía pipe.Start (hướng -dir từ c.Position).
                    // Nếu dir.Dot(c.Axis) >= 0: -dir cùng chiều -c.Axis => pA nối Port A (NEAR), pB nối Port B (FAR)
                    // Nếu dir.Dot(c.Axis) < 0: -dir cùng chiều +c.Axis => pA nối Port B (FAR), pB nối Port A (NEAR)
                    var alongAxis = dir.Dot(c.Axis) >= 0;
                    dnA = alongAxis ? (int)dnNear : (int)dnFar;
                    odA = alongAxis ? (c.Dims.TryGetValue("ODNEAR", out var on) ? on : pipe.Od) : (c.Dims.TryGetValue("ODFAR", out var of) ? of : pipe.Od);
                }
                var pA = Clone(pipe, pipe.IrId + "-a", pipe.Start, pipe.Start + dir * before);
                pA.Dn = dnA;
                pA.Od = odA;
                plan.Pipes.Add(pA);
            }

            if (after > 0.01)
            {
                var dnB = pipe.Dn;
                var odB = pipe.Od;
                if (c.Type.StartsWith("reducer", StringComparison.OrdinalIgnoreCase) && c.Dims.TryGetValue("DN_NEAR", out var dnNear) && c.Dims.TryGetValue("DN_FAR", out var dnFar))
                {
                    var alongAxis = dir.Dot(c.Axis) >= 0;
                    dnB = alongAxis ? (int)dnFar : (int)dnNear;
                    odB = alongAxis ? (c.Dims.TryGetValue("ODFAR", out var of) ? of : pipe.Od) : (c.Dims.TryGetValue("ODNEAR", out var on) ? on : pipe.Od);
                }
                var pB = Clone(pipe, pipe.IrId + "-b", pipe.Start + dir * (t + half), pipe.End);
                pB.Dn = dnB;
                pB.Od = odB;
                plan.Pipes.Add(pB);
            }

            if (before <= 0.01 && after <= 0.01)
            {
                plan.Skipped.Add($"{c.IrId}: cấu kiện dài hơn toàn bộ đoạn ống {pipe.IrId}");
            }
        }

        private static PipeItem Clone(PipeItem p, string id, Point3 start, Point3 end) => new PipeItem
        {
            IrId = id,
            LineTag = p.LineTag,
            PipingSpec = p.PipingSpec,
            CatalogStandard = p.CatalogStandard,
            Rating = p.Rating,
            Schedule = p.Schedule,
            EndConnection = p.EndConnection,
            Dn = p.Dn,
            Od = p.Od,
            Layer = p.Layer,
            Start = start,
            End = end,
            SourceHandles = p.SourceHandles.ToList(),
        };

        private static PrimitiveItem Evaluate(BodyShape b, IReadOnlyDictionary<string, double> p)
        {
            double Eval(Expr e) => e.IsEmpty ? 0 : e.Evaluate(p);
            var item = new PrimitiveItem
            {
                Shape = b.Shape,
                Axis = b.Axis,
                Diameter = Eval(b.Diameter),
                TopDiameter = Eval(b.TopDiameter),
                Length = Eval(b.Length),
            };
            if (b.Size != null && b.Size.Count == 3) item.Size = b.Size.Select(Eval).ToArray();
            if (b.Center != null && b.Center.Count == 3) item.Center = b.Center.Select(Eval).ToArray();
            if (item.Shape == "sphere" && item.Length <= 0) item.Length = item.Diameter;
            if (item.Shape == "dished_head" && item.Length <= 0) item.Length = item.Diameter / 4;
            return item;
        }

        private static double SectionSize(string? section, double fallback)
        {
            if (string.IsNullOrEmpty(section)) return fallback;
            var digits = new string(section!.SkipWhile(ch => !char.IsDigit(ch)).TakeWhile(char.IsDigit).ToArray());
            return double.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : fallback;
        }
    }
}
