using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PipingAgent.Core.Build;
using AcPoint3d = Autodesk.AutoCAD.Geometry.Point3d;
using AcVector3d = Autodesk.AutoCAD.Geometry.Vector3d;

namespace PipingAgent.AutoCAD.Builder
{
    public sealed class BuildStats
    {
        public int Pipes { get; set; }

        public int Elbows { get; set; }

        public int Tees { get; set; }

        public int Components { get; set; }

        public int Equipment { get; set; }

        public int Structures { get; set; }

        public int Layers { get; set; }

        /// <summary>Mối nối giữa hai cổng trùng nhau, S4-12.</summary>
        public int Connections { get; set; }

        /// <summary>Cổng không khớp với khối nào: đầu hở thật hoặc chỗ dựng chưa khít.</summary>
        public int OpenPorts { get; set; }

        public List<string> Failures { get; } = new List<string>();

        public override string ToString() => $"{Pipes} ống, {Elbows} co, {Tees} tê, {Components} cấu kiện, {Equipment} thiết bị, {Structures} kết cấu trên {Layers} layer, {Connections} mối nối, {OpenPorts} cổng hở" + (Failures.Count > 0 ? $", {Failures.Count} phần tử lỗi" : string.Empty);
    }

    /// <summary>
    /// Dựng solid từ kế hoạch dựng vào một không gian mô hình, S3-11 đến S3-15. Toàn bộ trong một giao dịch do bên gọi mở,
    /// nên một lần Undo đưa bản vẽ về trước (S3-16) và lỗi giữa chừng thì bên gọi huỷ giao dịch, không để lại gì.
    /// Toạ độ kế hoạch là mm, chia cho <see cref="ScaleToMm"/> để ra đơn vị bản vẽ.
    /// </summary>
    public sealed class AcadBuilder
    {
        public const string AppName = "PIPINGAGENT";

        private readonly Database _db;
        private readonly Transaction _tr;
        private readonly BlockTableRecord _space;
        private readonly Dictionary<string, ObjectId> _layers = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);

        public AcadBuilder(Database db, Transaction tr, double scaleToMm = 1.0)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _tr = tr ?? throw new ArgumentNullException(nameof(tr));
            ScaleToMm = scaleToMm > 0 ? scaleToMm : 1.0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            _space = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            EnsureRegApp();
        }

        public double ScaleToMm { get; }

        public BuildStats Build(BuildPlan plan, BuildOptions options)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            var stats = new BuildStats();
            var built = 0;
            var placed = new List<(BuildItem item, Entity entity)>();
            foreach (var item in plan.Items)
            {
                if (options?.FailAfterItems.HasValue == true && built >= options.FailAfterItems.Value)
                {
                    throw new InvalidOperationException($"Lỗi tiêm thử sau {built} phần tử.");
                }

                var solids = new List<Solid3d>();
                try
                {
                    switch (item)
                    {
                        case PipeItem p: solids.Add(Pipe(p)); stats.Pipes++; break;
                        case ElbowItem e: solids.Add(Elbow(e)); stats.Elbows++; break;
                        case TeeItem t: solids.AddRange(Tee(t)); stats.Tees++; break;
                        case ComponentItem c: solids.Add(Component(c)); stats.Components++; break;
                        case EquipmentItem q: solids.Add(Equipment(q)); stats.Equipment++; break;
                        case StructureItem st: solids.Add(Structure(st)); stats.Structures++; break;
                    }
                }
                catch (System.Exception ex) when (!(ex is InvalidOperationException))
                {
                    stats.Failures.Add($"{item.IrId}: {ex.Message}");
                    PluginApp.Log?.Error("build_item_failed", ex, new Dictionary<string, object?> { ["item"] = item.IrId, ["kind"] = item.Kind });
                    foreach (var s in solids) s.Dispose();
                    continue;
                }

                if (solids.Count == 0) continue;
                Entity finalEntity;

                // Đóng gói mọi cấu kiện (van, côn thu, bích, co, tê, đoạn ống) thành Block AutoCAD với Block Attributes (ADR-0035, ADR-0036)
                if (item is ComponentItem || item is ElbowItem || item is TeeItem || item is PipeItem)
                {
                    var blockName = GetBlockName(item);
                    var btrId = EnsureComponentBlock(blockName, solids, item);
                    var br = new BlockReference(AcPoint3d.Origin, btrId);
                    br.LayerId = Layer(item.Layer, item.LineTag);
                    _space.AppendEntity(br);
                    _tr.AddNewlyCreatedDBObject(br, true);
                    finalEntity = br;
                }
                else
                {
                    foreach (var s in solids)
                    {
                        s.LayerId = Layer(item.Layer, item.LineTag);
                        _space.AppendEntity(s);
                        _tr.AddNewlyCreatedDBObject(s, true);
                    }
                    finalEntity = solids[0];
                }

                placed.Add((item, finalEntity));
                built++;
            }

            // Cổng và mối nối, S4-12: tính sau khi mọi khối đã dựng, ghi vào xdata và vẽ vòng đánh dấu.
            BuildPorts.Compute(plan);
            var connections = BuildPorts.Connect(plan);
            stats.Connections = connections.Count;
            stats.OpenPorts = BuildPorts.OpenPorts(plan);
            foreach (var (item, entity) in placed)
            {
                entity.XData = XData(item);
                if (entity is BlockReference br)
                {
                    AttachBlockAttributes(br, item);
                }
                foreach (var port in item.Ports) PortRing(item, port, options?.ShowPortMarkers ?? false);
            }

            stats.Layers = _layers.Count;
            return stats;
        }

        /// <summary>Vòng tròn tại cổng, đường kính bằng ống, vuông góc trục: xanh lá khi đã nối, đỏ khi hở, nằm trên layer PIPE_PORTS_OPEN / PIPE_PORTS_CONNECTED để dễ bật/tắt.</summary>
        private void PortRing(BuildItem item, Port port, bool showPortMarkers)
        {
            var layer = port.Connected ? "PIPE_PORTS_CONNECTED" : "PIPE_PORTS_OPEN";
            var ring = new Circle(P(port.At), V(port.Direction).GetNormal(), Math.Max(item.Od / 2 / ScaleToMm, 5));
            ring.LayerId = Layer(layer, item.LineTag, isOff: !showPortMarkers);
            ring.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)(port.Connected ? 3 : 1));
            _space.AppendEntity(ring);
            _tr.AddNewlyCreatedDBObject(ring, true);
            ring.XData = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, AppName),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "port=" + item.IrId + ":" + port.Name),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "mate=" + (port.Connected ? port.MateIrId + ":" + port.MatePort : "hở")),
                new TypedValue((int)DxfCode.ExtendedDataInteger32, port.Dn));
        }

        /// <summary>Ống thẳng: trụ theo đường kính ngoài, đặt theo trục đoạn ống, S3-11.</summary>
        public Solid3d Pipe(PipeItem p)
        {
            var start = P(p.Start);
            var end = P(p.End);
            var axis = end - start;
            var length = axis.Length;
            if (length <= 0) throw new ArgumentException("ống dài 0");
            var r = p.Od / 2 / ScaleToMm;
            var solid = new Solid3d();
            solid.CreateFrustum(length, r, r, r);
            solid.TransformBy(Align(start + axis * 0.5, axis.GetNormal()));
            return solid;
        }

        /// <summary>Co: quét tiết diện tròn theo cung tâm, bằng cách xoay tiết diện quanh trục qua tâm cung, S3-12.</summary>
        public Solid3d Elbow(ElbowItem e)
        {
            var tangentA = P(e.TangentA);
            var corner = P(e.Corner);
            var center = P(e.ArcCenter);
            var normal = V(e.Normal).GetNormal();
            var r = e.Od / 2 / ScaleToMm;
            var axisIn = (corner - tangentA).GetNormal();

            using (var circle = new Circle(tangentA, axisIn, r))
            using (var curves = new DBObjectCollection { circle })
            using (var regions = Region.CreateFromCurves(curves))
            {
                var region = (Region)regions[0];
                var angle = e.AngleDeg * Math.PI / 180.0;
                // Chọn chiều xoay đưa tiết diện từ điểm tiếp A tới điểm tiếp B.
                var rA = tangentA - center;
                var rB = P(e.TangentB) - center;
                var plus = rA.TransformBy(Matrix3d.Rotation(angle, normal, AcPoint3d.Origin));
                var minus = rA.TransformBy(Matrix3d.Rotation(-angle, normal, AcPoint3d.Origin));
                if ((minus - rB).Length < (plus - rB).Length) normal = -normal;

                var solid = new Solid3d();
                solid.CreateRevolvedSolid(region, center, normal, angle, 0, new RevolveOptions());
                region.Dispose();
                return solid;
            }
        }

        /// <summary>Tê: hợp hai hình trụ, S3-13.</summary>
        public List<Solid3d> Tee(TeeItem t)
        {
            var center = P(t.Center);
            var runAxis = V(t.RunAxis).GetNormal();
            var branchDir = V(t.BranchDirection).GetNormal();
            var runLen = 2 * t.CenterToRun / ScaleToMm;
            var branchLen = t.CenterToBranch / ScaleToMm;
            var run = new Solid3d();
            run.CreateFrustum(Math.Max(runLen, 0.01), t.Od / 2 / ScaleToMm, t.Od / 2 / ScaleToMm, t.Od / 2 / ScaleToMm);
            run.TransformBy(Align(center, runAxis));

            // Cho nhánh lún nhẹ vào trong lòng ống chính để mặt đáy trụ nhánh không bị tiếp xúc trùng trục (coincident face)
            // gây lỗi ACIS eModelingOperationFailed khi BoolUnite.
            var sink = Math.Min(t.Od / 4 / ScaleToMm, 10.0);
            var totalBranchLen = branchLen + sink;
            var branch = new Solid3d();
            branch.CreateFrustum(Math.Max(totalBranchLen, 0.01), t.BranchOd / 2 / ScaleToMm, t.BranchOd / 2 / ScaleToMm, t.BranchOd / 2 / ScaleToMm);
            branch.TransformBy(Align(center + branchDir * (branchLen - totalBranchLen / 2), branchDir));
            try
            {
                run.BooleanOperation(BooleanOperationType.BoolUnite, branch);
                branch.Dispose();
                return new List<Solid3d> { run };
            }
            catch
            {
                // Nếu ACIS unite thất bại (lỗi phổ biến khi hai mặt trụ analytical giao nhau trong ACIS),
                // KHÔNG dispose branch! Trả về cả thân chính run và cổ nhánh branch để cùng add vào Block Table Record.
                return new List<Solid3d> { run, branch };
            }
        }

        /// <summary>
        /// Van và cấu kiện nối tiếp, S4-09 và I2: hình theo loại và kích thước danh mục trong <see cref="ComponentItem.Dims"/>.
        /// Mặt bích SO là đĩa có lỗ bu lông cộng cổ về phía ống, mặt bích nằm ở <c>Position + Axis·Length/2</c>; bích mù là đĩa.
        /// Van bướm wafer là thân tròn giữa hai mặt bích, cổ, hộp số và tay quay. Van mặt bích có thân, hai bích đầu, cổ và tay quay.
        /// Côn thu là nón cụt giữa hai đường kính ống. Olet là ống lót ngắn trên mặt ống chính theo hướng nhánh.
        /// </summary>
        public Solid3d Component(ComponentItem c)
        {
            var center = P(c.Position);
            var axis = V(c.Axis).GetNormal();
            var k = 1.0 / ScaleToMm;
            var length = c.Length * k;
            double Dim(string key, double fallback) => c.Dims.TryGetValue(key, out var v) && v > 0 ? v * k : fallback * k;
            var pipeR = c.Od / 2 * k;
            var helper = Math.Abs(axis.Z) < 0.9 ? AcVector3d.ZAxis : AcVector3d.XAxis;
            var rawDir = c.BranchDirection.HasValue ? V(c.BranchDirection.Value) : helper;
            var side = rawDir.CrossProduct(axis);
            if (side.Length < 1e-6)
            {
                helper = Math.Abs(axis.X) < 0.9 ? AcVector3d.XAxis : AcVector3d.YAxis;
                side = helper.CrossProduct(axis);
            }
            side = side.GetNormal();
            var dir = axis.CrossProduct(side).GetNormal();

            var isTubeValve = c.Type == "tube_ball_valve"
                || (c.Type != "valve_relief" && (c.Type.StartsWith("valve") || c.Type == "valve") && (c.Subtype == "compression" || PipingAgent.Core.Catalog.ComponentDims.IsTubing(c.LineTag)));

            if (isTubeValve)
            {
                return TubeBallValve(c, center, axis, dir, length, Dim, pipeR);
            }

            switch (c.Type)
            {
                case "flange":
                case "flange_blind":
                    return Flange(c, center, axis, length, Dim, pipeR);
                case "spectacle_blind":
                {
                    var d = Dim("D", pipeR * 2 * 1.8);
                    var t = Math.Max(length, 12.0 * k);
                    var body = new Solid3d();
                    body.CreateFrustum(t, d / 2, d / 2, d / 2);
                    body.TransformBy(Align(center, axis));
                    var earLen = d * 0.45;
                    var earW = d * 0.25;
                    var earCenter = center + dir * (d / 2 + earLen / 2);
                    Unite(body, Box(earCenter, axis, side, dir, t, earW, earLen));
                    if (c.Subtype != "blind")
                    {
                        using (var bore = Cylinder(center, axis, pipeR, t * 1.5))
                        {
                            try { body.BooleanOperation(BooleanOperationType.BoolSubtract, bore); } catch { }
                        }
                    }
                    return body;
                }
                case "strainer":
                {
                    var d = Dim("D", pipeR * 2 * 1.8);
                    var flgT = Math.Min(Dim("T", pipeR * 0.2), length / 4);
                    var bodyR = pipeR * 1.25;
                    var body = new Solid3d();
                    body.CreateFrustum(length - 2 * flgT, bodyR, bodyR, bodyR);
                    body.TransformBy(Align(center, axis));
                    Unite(body, Cylinder(center - axis * ((length - flgT) / 2), axis, d / 2, flgT));
                    Unite(body, Cylinder(center + axis * ((length - flgT) / 2), axis, d / 2, flgT));
                    var yDir = (axis * 0.7071 + dir * 0.7071).GetNormal();
                    var basketLen = pipeR * 2.2;
                    var basketR = bodyR * 0.9;
                    var basketCenter = center + yDir * (bodyR * 0.5 + basketLen / 2);
                    Unite(body, Cylinder(basketCenter, yDir, basketR, basketLen));
                    var capR = basketR * 1.2;
                    var capT = 12.0 * k;
                    var capCenter = center + yDir * (bodyR * 0.5 + basketLen + capT / 2);
                    Unite(body, Cylinder(capCenter, yDir, capR, capT));
                    return body;
                }
                case "union":
                {
                    var nutOd = Dim("NUT_OD", pipeR * 2 * 1.5);
                    var nutLen = Math.Max(length * 0.45, 15.0 * k);
                    var body = new Solid3d();
                    body.CreateFrustum(nutLen, nutOd / 2, nutOd / 2, nutOd / 2);
                    body.TransformBy(Align(center, axis));
                    var collarR = pipeR * 1.2;
                    var collarLen = Math.Max((length - nutLen) / 2, 8.0 * k);
                    Unite(body, Cylinder(center - axis * (nutLen / 2 + collarLen / 2), axis, collarR, collarLen));
                    Unite(body, Cylinder(center + axis * (nutLen / 2 + collarLen / 2), axis, collarR, collarLen));
                    return body;
                }
                case "expansion_joint":
                {
                    var d = Dim("D", pipeR * 2 * 1.6);
                    var flgT = 12.0 * k;
                    var bellowsOd = Dim("BELLOWS_OD", pipeR * 2 * 1.35);
                    var body = new Solid3d();
                    Unite(body, Cylinder(center - axis * ((length - flgT) / 2), axis, d / 2, flgT));
                    Unite(body, Cylinder(center + axis * ((length - flgT) / 2), axis, d / 2, flgT));
                    var sleeveLen = length - 2 * flgT;
                    Unite(body, Cylinder(center, axis, pipeR * 1.05, sleeveLen));
                    var numRings = Math.Max(3, (int)Math.Round(sleeveLen / (15.0 * k)));
                    var step = sleeveLen / (numRings + 1);
                    for (var i = 1; i <= numRings; i++)
                    {
                        var rCenter = center - axis * (sleeveLen / 2) + axis * (i * step);
                        Unite(body, Cylinder(rCenter, axis, bellowsOd / 2, 5.0 * k));
                    }
                    return body;
                }
                case "valve_butterfly":
                    return ButterflyValve(center, axis, dir, length, Dim, pipeR);
                case "tube_ball_valve":
                    return TubeBallValve(c, center, axis, dir, length, Dim, pipeR);
                case "plug":
                case "tube_plug":
                {
                    var plugOd = Dim("BODY_OD", Math.Max(c.Od * 1.35, 16.0));
                    var plugLen = Math.Max(length, 16.0 * k);
                    var body = new Solid3d();
                    body.CreateFrustum(plugLen, plugOd / 2, plugOd / 2, plugOd / 2);
                    body.TransformBy(Align(center, axis));
                    return body;
                }
                case "cap":
                {
                    var capLen = Math.Max(length, pipeR * 0.8);
                    var body = new Solid3d();
                    var straightLen = capLen * 0.4;
                    body.CreateFrustum(straightLen, pipeR, pipeR, pipeR);
                    body.TransformBy(Align(center - axis * (capLen / 2 - straightLen / 2), axis));
                    using (var dome = new Solid3d())
                    {
                        dome.CreateSphere(pipeR);
                        dome.TransformBy(Matrix3d.Displacement(center - axis * (capLen / 2 - straightLen) - AcPoint3d.Origin));
                        try { body.BooleanOperation(BooleanOperationType.BoolUnite, dome); } catch { }
                    }
                    return body;
                }
                case "bulkhead_union":
                {
                    var nutOd = Dim("NUT_OD", Math.Max(c.Od * 1.8, 22.0));
                    var bodyLen = Math.Max(length, 28.0 * k);
                    var body = new Solid3d();
                    body.CreateFrustum(bodyLen, pipeR * 1.25, pipeR * 1.25, pipeR * 1.25);
                    using (var nut = new Solid3d())
                    {
                        var nutThick = 7.0 * k;
                        nut.CreateFrustum(nutThick, nutOd / 2, nutOd / 2, nutOd / 2);
                        try { body.BooleanOperation(BooleanOperationType.BoolUnite, nut); } catch { }
                    }
                    body.TransformBy(Align(center, axis));
                    return body;
                }
                case "reducer":
                case "reducer_concentric":
                {
                    var rNear = Math.Max(Dim("ODNEAR", c.Od) / 2, 0.5 * k);
                    var rFar = Math.Max(Dim("ODFAR", c.Od * 0.7) / 2, 0.5 * k);
                    var body = new Solid3d();
                    var h = Math.Max(length, 1.0 * k);

                    // AutoCAD ACIS Solid3d.CreateFrustum yêu cầu rBase >= rTop.
                    // Nếu rNear < rFar (côn thu mở rộng dọc theo axis), ta tạo nón cụt rFar -> rNear
                    // rồi quay 180 độ quanh trục phụ trước khi Align để không bao giờ bị lỗi ACIS eInvalidInput.
                    if (rNear >= rFar)
                    {
                        body.CreateFrustum(h, rNear, rNear, rFar);
                        body.TransformBy(Align(center, axis));
                    }
                    else
                    {
                        body.CreateFrustum(h, rFar, rFar, rNear);
                        body.TransformBy(Matrix3d.Rotation(Math.PI, AcVector3d.XAxis, AcPoint3d.Origin));
                        body.TransformBy(Align(center, axis));
                    }
                    return body;
                }

                case "reducer_eccentric":
                {
                    var rNear = Math.Max(Dim("ODNEAR", c.Od) / 2, 0.5 * k);
                    var rFar = Math.Max(Dim("ODFAR", c.Od * 0.7) / 2, 0.5 * k);
                    var body = new Solid3d();
                    var h = Math.Max(length, 1.0 * k);

                    // Xác định hướng mặt phẳng (Flat Side):
                    // 1.0 = Down (mặc định cho đường ống lỏng/ngang để không tạo bọt khí), 2.0 = Up
                    var flatMode = Dim("FLAT_SIDE", 1.0);
                    var offsetDist = Dim("OFFSET", Math.Abs(rNear - rFar));
                    if (offsetDist <= 0) offsetDist = Math.Abs(rNear - rFar);

                    // Tính vector pháp tuyến của mặt phẳng đáy/đỉnh:
                    // Nếu trục ống nằm ngang (axis.Z gần 0), hướng Down là (0, 0, -1), Up là (0, 0, 1).
                    // Nếu trục ống đứng (axis.Z != 0), flat side theo hướng X hoặc Y.
                    AcVector3d flatDir;
                    if (Math.Abs(axis.Z) < 0.8)
                    {
                        flatDir = flatMode >= 1.5 ? AcVector3d.ZAxis : -AcVector3d.ZAxis;
                    }
                    else
                    {
                        flatDir = flatMode >= 1.5 ? AcVector3d.YAxis : -AcVector3d.YAxis;
                    }

                    // Đảm bảo flatDir vuông góc với axis:
                    flatDir = (flatDir - axis * (flatDir.DotProduct(axis)));
                    if (flatDir.Length > 1e-4) flatDir = flatDir.GetNormal();
                    else flatDir = -AcVector3d.ZAxis;

                    var pNear = center - axis * (h * 0.5);
                    var pFar = center + axis * (h * 0.5);

                    // Dịch tâm của đường tròn nhỏ theo hướng flatDir để mép phẳng thẳng hàng hoàn hảo
                    if (rNear > rFar)
                    {
                        pFar += flatDir * offsetDist;
                    }
                    else if (rFar > rNear)
                    {
                        pNear += flatDir * offsetDist;
                    }

                    bool loftSuccess = false;
                    try
                    {
                        using (var circleNear = new Circle(pNear, axis, rNear))
                        using (var circleFar = new Circle(pFar, axis, rFar))
                        {
                            var crossSections = new Entity[] { circleNear, circleFar };
                            using (var loftOpts = new LoftOptions())
                            {
                                body.CreateLoftedSolid(crossSections, null, null, loftOpts);
                                loftSuccess = true;
                            }
                        }
                    }
                    catch
                    {
                        loftSuccess = false;
                    }

                    if (!loftSuccess)
                    {
                        // Fallback an toàn: CreateFrustum đồng tâm nếu ACIS lofting không được hỗ trợ trong môi trường hiện tại
                        if (rNear >= rFar)
                        {
                            body.CreateFrustum(h, rNear, rNear, rFar);
                            body.TransformBy(Align(center, axis));
                        }
                        else
                        {
                            body.CreateFrustum(h, rFar, rFar, rNear);
                            body.TransformBy(Matrix3d.Rotation(Math.PI, AcVector3d.XAxis, AcPoint3d.Origin));
                            body.TransformBy(Align(center, axis));
                        }
                    }

                    return body;
                }

                case "olet":
                case "nipple":
                {
                    var bossR = Dim("BOSSOD", Math.Max(c.Od * 0.3, 30)) / 2;
                    var bossLen = Dim("BOSSLEN", Math.Max(20, c.Dn * 0.5));
                    var runR = Dim("RUNOD", c.Od) / 2;
                    // Bắt đầu hơi lún vào ống chính để không hở khe tại mặt cong.
                    var sink = Math.Min(bossR * 0.6, runR * 0.5);
                    var total = bossLen + sink;
                    var body = new Solid3d();
                    body.CreateFrustum(total, bossR, bossR, bossR);
                    body.TransformBy(Align(center + dir * (runR - sink + total / 2), dir));
                    return body;
                }

                case "instrument":
                case "instrument_gauge":
                    return Instrument(c, center, axis, dir, length, Dim, pipeR);

                case "valve_relief":
                {
                    var bodyR = Dim("BODY_OD", pipeR * 2 * 1.45) / 2;
                    var stemH = Dim("STEM_H", pipeR * 2 * 2.2);
                    if (c.Subtype == "angle" && c.BranchDirection.HasValue)
                    {
                        var br = V(c.BranchDirection.Value).GetNormal();
                        var leg = Dim("LEG", Math.Max(length / 2, bodyR * 1.8));
                        var outR = Dim("OD_OUT", pipeR * 2) / 2;
                        var outBodyR = Math.Max(bodyR, outR * 1.45);
                        var body = Cylinder(center - axis * (leg / 2), axis, bodyR, leg);
                        Unite(body, Cylinder(center + br * (leg / 2), br, outBodyR, leg));
                        // Khối giao góc + mũ lò xo van an toàn hướng lên dọc trục vào (+axis)
                        var cornerBox = new Solid3d();
                        cornerBox.CreateFrustum(bodyR * 2, bodyR * 1.15, bodyR * 1.15, bodyR * 1.15);
                        cornerBox.TransformBy(Align(center, axis));
                        Unite(body, cornerBox);
                        var bonnetR = Math.Max(bodyR, outBodyR) * 0.65;
                        Unite(body, Cylinder(center + axis * (bodyR + stemH / 2), axis, bonnetR, stemH));
                        return body;
                    }
                    var straightBody = new Solid3d();
                    straightBody.CreateFrustum(length, bodyR, bodyR, bodyR);
                    straightBody.TransformBy(Align(center, axis));
                    var bonnetRad = bodyR * 0.65;
                    var bonnetCenter = center + dir * (bodyR * 0.8 + stemH / 2);
                    Unite(straightBody, Cylinder(bonnetCenter, dir, bonnetRad, stemH));
                    return straightBody;
                }

                default:
                    if (c.Subtype == "threaded" || c.Subtype == "socket_weld")
                    {
                        return CompactValve(c, center, axis, dir, length, Dim, pipeR);
                    }
                    return FlangedValve(c, center, axis, dir, length, Dim, pipeR);
            }
        }

        private Solid3d Instrument(ComponentItem c, AcPoint3d center, AcVector3d axis, AcVector3d up, double length, Func<string, double, double> dim, double pipeR)
        {
            var k = 1.0 / ScaleToMm;
            var stemDir = c.BranchDirection.HasValue
                ? V(c.BranchDirection.Value).GetNormal()
                : (Math.Abs(axis.Z) < 0.9 ? AcVector3d.ZAxis : up);
            var side = stemDir.CrossProduct(axis);
            if (side.Length < 1e-4) side = up.CrossProduct(stemDir);
            if (side.Length < 1e-4) side = AcVector3d.YAxis;
            var faceDir = side.GetNormal();
            var orthDir = faceDir.CrossProduct(stemDir).GetNormal();

            var adapterR = Math.Max(pipeR * 1.12, 4.5 * k);
            var adapterLen = c.OverlapsPipe
                ? Math.Min(length, 20.0 * k)
                : Math.Max(length * 0.5 + adapterR, 16.0 * k);
            var portA = center - axis * (length / 2);
            var adapterStart = c.OverlapsPipe ? center : portA;
            var adapterAxis = c.OverlapsPipe ? stemDir : axis;
            var body = Cylinder(adapterStart + adapterAxis * (adapterLen / 2), adapterAxis, adapterR, adapterLen);

            // Đai ốc lục giác (3 hình hộp xoay 0°, 60°, 120° quanh trục kết nối)
            var hexR = dim("HEX_OD", Math.Max(c.Od * 1.4, 14.0)) / 2;
            var flatW = hexR * 1.73205;
            var boxW = flatW / 1.73205;
            var nutLen = Math.Min(adapterLen * 0.45, 9.0 * k);
            var nutCenter = c.OverlapsPipe ? center + stemDir * (adapterR * 1.2) : center - axis * (length * 0.15);
            var nutU = stemDir.CrossProduct(adapterAxis);
            if (nutU.Length < 1e-4) nutU = faceDir;
            nutU = nutU.GetNormal();
            var nutV = adapterAxis.CrossProduct(nutU).GetNormal();
            for (var i = 0; i < 3; i++)
            {
                var ang = i * Math.PI / 3.0;
                var bx = nutU * Math.Cos(ang) + nutV * Math.Sin(ang);
                var by = adapterAxis.CrossProduct(bx).GetNormal();
                Unite(body, Box(nutCenter, bx, by, adapterAxis, flatW, boxW, nutLen));
            }

            // Cổ đứng (Stem) nối lên mặt đồng hồ
            var stemH = dim("STEM_H", Math.Max(28.0, c.Od * 1.8));
            var stemR = dim("STEM_OD", Math.Max(8.0, c.Od * 0.7)) / 2;
            var stemBase = c.OverlapsPipe ? center + stemDir * (dim("RUNOD", c.Od) / 2 * 0.85) : center;
            Unite(body, Cylinder(stemBase + stemDir * (stemH / 2), stemDir, stemR, stemH));

            // Thân đồng hồ tròn + viền bezel phía trước
            var dialR = dim("DIAL_D", 50.0) / 2;
            var dialT = dim("DIAL_T", 16.0);
            var dialCenter = stemBase + stemDir * (stemH + dialR * 0.85);
            Unite(body, Cylinder(dialCenter, faceDir, dialR, dialT));
            Unite(body, Ring(dialCenter + faceDir * (dialT * 0.45), faceDir, dialR * 1.06, dialR * 0.86, dialT * 0.22));
            return body;
        }

        private Solid3d Flange(ComponentItem c, AcPoint3d center, AcVector3d axis, double length, Func<string, double, double> dim, double pipeR)
        {
            var d = dim("D", c.Od * 1.8);
            var t = Math.Min(dim("T", Math.Max(12, c.Od * 0.09)), length);
            var face = center + axis * (length / 2);
            var disc = new Solid3d();
            disc.CreateFrustum(t, d / 2, d / 2, d / 2);
            disc.TransformBy(Align(face - axis * (t / 2), axis));
            // Mặt nâng RF nhô 2 mm.
            var rf = dim("RF", d * 0.78);
            using (var raised = new Solid3d())
            {
                var h = 2.0 / ScaleToMm;
                raised.CreateFrustum(h, rf / 2, rf / 2, rf / 2);
                raised.TransformBy(Align(face + axis * (h / 2), axis));
                try { disc.BooleanOperation(BooleanOperationType.BoolUnite, raised); } catch { }
            }

            BoltHoles(disc, face - axis * (t / 2), axis, dim("C", d * 0.85), (int)Math.Round(dim("N", 8) * ScaleToMm), dim("HOLE", d * 0.06), t);

            // Cổ mặt bích SO từ mặt sau đĩa tới đuôi, trùm lên ống.
            if (c.Subtype != "blind" && length > t + 0.01)
            {
                var hubOd = dim("HUBOD", c.Od * 1.2);
                using (var hub = new Solid3d())
                {
                    var hubLen = length - t;
                    hub.CreateFrustum(hubLen, hubOd / 2, hubOd / 2, Math.Max(pipeR * 1.02, hubOd / 2 * 0.85));
                    // Đầu to của nón cụt nằm ở -Z của solid gốc; đặt đầu to sát đĩa, đầu nhỏ ở đuôi cổ.
                    hub.TransformBy(Align(face - axis * (t + hubLen / 2), -axis));
                    try { disc.BooleanOperation(BooleanOperationType.BoolUnite, hub); } catch { }
                }
            }

            // Khoét lỗ thông tâm (Component Bore) cho bích nối ống (ngoại trừ bích mù - Blind Flange).
            if (c.Subtype != "blind")
            {
                using (var bore = Cylinder(center, axis, pipeR, length * 1.5 + 20.0 / ScaleToMm))
                {
                    try { disc.BooleanOperation(BooleanOperationType.BoolSubtract, bore); } catch { }
                }
            }

            return disc;
        }

        /// <summary>Khoét lỗ bu lông trên vòng tròn C quanh trục, lỗ xuyên hết chiều dày.</summary>
        private void BoltHoles(Solid3d disc, AcPoint3d discCenter, AcVector3d axis, double c, int n, double hole, double t)
        {
            if (n <= 0 || n > 48 || hole <= 0) return;
            var helper = Math.Abs(axis.Z) < 0.9 ? AcVector3d.ZAxis : AcVector3d.XAxis;
            var u = helper.CrossProduct(axis).GetNormal();
            var v = axis.CrossProduct(u).GetNormal();
            // Lỗ lệch nửa bước so với trục đứng, như quy ước đặt bu lông.
            var offset = Math.PI / n;
            for (var i = 0; i < n; i++)
            {
                var ang = offset + 2 * Math.PI * i / n;
                var p = discCenter + u * (c / 2 * Math.Cos(ang)) + v * (c / 2 * Math.Sin(ang));
                try
                {
                    using (var cyl = new Solid3d())
                    {
                        cyl.CreateFrustum(t * 1.5, hole / 2, hole / 2, hole / 2);
                        cyl.TransformBy(Align(p, axis));
                        disc.BooleanOperation(BooleanOperationType.BoolSubtract, cyl);
                    }
                }
                catch { }
            }
        }

        private Solid3d ButterflyValve(AcPoint3d center, AcVector3d axis, AcVector3d up, double length, Func<string, double, double> dim, double pipeR)
        {
            var d = dim("D", pipeR * 2 * 1.6);
            var bodyD = dim("C", d * 0.88) - dim("HOLE", d * 0.06) - 4.0 / ScaleToMm;
            var body = new Solid3d();
            body.CreateFrustum(length, bodyD / 2, bodyD / 2, bodyD / 2);
            body.TransformBy(Align(center, axis));
            // (axis, side, up) thuận tay phải để AlignCoordinateSystem nhận.
            var side = up.CrossProduct(axis).GetNormal();
            // Cổ van lên tới hộp số.
            var neckR = Math.Max(pipeR * 0.18, 12.0 / ScaleToMm);
            var neckLen = pipeR * 0.9;
            Unite(body, Cylinder(center + up * (bodyD / 2 * 0.8 + neckLen / 2), up, neckR, neckLen));
            // Hộp số: hộp đặt trên cổ, dài theo trục ống.
            var boxL = Math.Max(pipeR * 0.9, 60.0 / ScaleToMm);
            var boxW = boxL * 0.6;
            var boxH = boxL * 0.55;
            var boxCenter = center + up * (bodyD / 2 * 0.8 + neckLen + boxH / 2);
            Unite(body, Box(boxCenter, axis, side, up, boxL, boxW, boxH));
            // Tay quay: đĩa mỏng vuông góc với trục ngang của hộp số.
            var wheelD = Math.Max(pipeR * 1.6, 150.0 / ScaleToMm);
            var wheelT = Math.Max(wheelD * 0.05, 6.0 / ScaleToMm);
            var wheelAxisLen = boxW / 2 + 25.0 / ScaleToMm;
            Unite(body, Cylinder(boxCenter + side * (wheelAxisLen / 2), side, neckR * 0.5, wheelAxisLen));
            Unite(body, Ring(boxCenter + side * wheelAxisLen, side, wheelD / 2, wheelD / 2 - wheelT * 1.5, wheelT));
            return body;
        }

        private Solid3d TubeBallValve(ComponentItem c, AcPoint3d center, AcVector3d axis, AcVector3d up, double length, Func<string, double, double> dim, double pipeR)
        {
            // Kích thước chuẩn theo Spec / Catalog hoặc tỷ lệ tương ứng với đường kính ngoài ống:
            var k = 1.0 / ScaleToMm;
            var bodyOd = dim("BODY_OD", pipeR * 2 * 1.45);
            var nutOd = dim("NUT_OD", pipeR * 2 * 1.25);
            var stemH = dim("STEM_H", Math.Max(bodyOd * 1.05, 10.0));
            var handleLen = dim("HANDLE_LEN", Math.Max(22.0 * k, bodyOd * 2.1));
            var nutLen = Math.Min(length * 0.22, Math.Max(pipeR * 1.2, 4.0 * k));
            var bodyLen = Math.Max(length - 2 * nutLen, length * 0.45);

            var body = new Solid3d();
            // 1. Thân chính giữa
            body.CreateFrustum(bodyLen, bodyOd / 2, bodyOd / 2, bodyOd / 2);
            body.TransformBy(Align(center, axis));

            // 2. Hai đầu tán rắc-co hạt bắp (compression nuts)
            var nutOffset = (bodyLen + nutLen) / 2;
            Unite(body, Cylinder(center - axis * nutOffset, axis, nutOd / 2, nutLen));
            Unite(body, Cylinder(center + axis * nutOffset, axis, nutOd / 2, nutLen));

            // 3. Trục cổ van
            var stemR = Math.Max(pipeR * 0.38, 2.5 * k);
            var stemCenter = center + up * (bodyOd / 2 + stemH / 2);
            Unite(body, Cylinder(stemCenter, up, stemR, stemH));

            // 4. Tay gạt đòn bẩy thẳng (lever handle) - kích thước tỷ lệ theo cỡ ống
            var leverT = Math.Max(pipeR * 0.22, 2.0 * k);
            var leverW = Math.Max(pipeR * 0.9, 6.0 * k);
            var side = up.CrossProduct(axis).GetNormal();
            var leverCenter = center + up * (bodyOd / 2 + stemH + leverT / 2) + axis * (handleLen * 0.35);
            Unite(body, Box(leverCenter, axis, side, up, handleLen, leverW, leverT));

            return body;
        }

        private Solid3d CompactValve(ComponentItem c, AcPoint3d center, AcVector3d axis, AcVector3d up, double length, Func<string, double, double> dim, double pipeR)
        {
            // Van nối ren hoặc hàn lồng (Threaded / Socket-Weld): không gắn đĩa mặt bích rộng quá cỡ ống
            var k = 1.0 / ScaleToMm;
            var bodyOd = dim("BODY_OD", pipeR * 2 * 1.45);
            var bodyR = bodyOd / 2;
            var collarR = dim("NUT_OD", pipeR * 2 * 1.22) / 2;
            var collarLen = Math.Min(length * 0.2, Math.Max(pipeR * 0.9, 6.0 * k));
            var midLen = Math.Max(length - 2 * collarLen, length * 0.5);

            var body = new Solid3d();
            if (c.Type == "valve_globe")
            {
                body.CreateSphere(Math.Min(bodyR * 1.15, midLen / 2));
                body.TransformBy(Matrix3d.Displacement(center - AcPoint3d.Origin));
                Unite(body, Cylinder(center, axis, pipeR * 1.15, midLen));
            }
            else
            {
                body.CreateFrustum(midLen, bodyR, bodyR, bodyR);
                body.TransformBy(Align(center, axis));
            }

            var collarOffset = (midLen + collarLen) / 2;
            Unite(body, Cylinder(center - axis * collarOffset, axis, collarR, collarLen));
            Unite(body, Cylinder(center + axis * collarOffset, axis, collarR, collarLen));

            var side = up.CrossProduct(axis).GetNormal();
            if (c.Type == "valve_check")
            {
                var coverR = bodyR * 0.78;
                var coverH = bodyR * 0.4;
                Unite(body, Cylinder(center + up * (bodyR * 0.65 + coverH / 2), up, coverR, coverH));
            }
            else if (c.Type == "valve_ball")
            {
                var stemH = bodyR * 0.85;
                var stemR = Math.Max(pipeR * 0.25, 3.0 * k);
                Unite(body, Cylinder(center + up * (bodyR * 0.65 + stemH / 2), up, stemR, stemH));
                var handleLen = Math.Max(pipeR * 2.8, bodyOd * 1.6);
                var handleT = Math.Max(pipeR * 0.2, 2.5 * k);
                var handleW = Math.Max(pipeR * 0.5, 6.0 * k);
                var handleCenter = center + up * (bodyR * 0.65 + stemH + handleT / 2) + axis * (handleLen * 0.35);
                Unite(body, Box(handleCenter, axis, side, up, handleLen, handleW, handleT));
            }
            else
            {
                var bonnetR = bodyR * 0.68;
                var bonnetLen = bodyR * 1.1;
                Unite(body, Cylinder(center + up * (bodyR * 0.65 + bonnetLen / 2), up, bonnetR, bonnetLen));
                var stemLen = bodyR * 1.4;
                var stemTop = center + up * (bodyR * 0.65 + bonnetLen + stemLen);
                Unite(body, Cylinder(center + up * (bodyR * 0.65 + bonnetLen + stemLen / 2), up, Math.Max(pipeR * 0.2, 3.0 * k), stemLen));
                var wheelD = Math.Max(bodyR * 2.4, pipeR * 3.2);
                var wheelT = Math.Max(wheelD * 0.06, 3.0 * k);
                Unite(body, Ring(stemTop, up, wheelD / 2, wheelD / 2 - wheelT * 1.5, wheelT));
                Unite(body, Box(stemTop, axis, side, up, wheelD * 0.92, wheelT, wheelT * 0.8));
                Unite(body, Box(stemTop, axis, side, up, wheelT, wheelD * 0.92, wheelT * 0.8));
            }

            return body;
        }

        private Solid3d FlangedValve(ComponentItem c, AcPoint3d center, AcVector3d axis, AcVector3d up, double length, Func<string, double, double> dim, double pipeR)
        {
            var d = dim("D", pipeR * 2 * 1.8);
            var t = Math.Min(dim("T", pipeR * 0.2), length / 3);
            var bodyR = pipeR * (c.Type == "valve_globe" || c.Type == "valve_check" ? 1.35 : 1.2);
            var body = new Solid3d();
            if (c.Type == "valve_globe")
            {
                // Van cầu: thân cầu giữa hai đoạn trụ.
                body.CreateSphere(Math.Min(bodyR * 1.25, length / 2 - t));
                body.TransformBy(Matrix3d.Displacement(center - AcPoint3d.Origin));
                Unite(body, Cylinder(center, axis, pipeR * 1.1, length - 2 * t));
            }
            else
            {
                body.CreateFrustum(length - 2 * t, bodyR, bodyR, bodyR);
                body.TransformBy(Align(center, axis));
            }

            // Hai bích đầu.
            Unite(body, Cylinder(center - axis * ((length - t) / 2), axis, d / 2, t));
            Unite(body, Cylinder(center + axis * ((length - t) / 2), axis, d / 2, t));

            var side = up.CrossProduct(axis).GetNormal();
            if (c.Type == "valve_check")
            {
                // Van một chiều: nắp đậy (bonnet cover) phẳng trên thân, tuyệt đối không có trục hay vô-lăng
                var coverR = bodyR * 0.8;
                var coverH = bodyR * 0.4;
                Unite(body, Cylinder(center + up * (bodyR * 0.6 + coverH / 2), up, coverR, coverH));
            }
            else if (c.Type == "valve_ball")
            {
                // Van bi công nghiệp: cổ van ngắn + tay gạt đòn bẩy ngang tỷ lệ thuận với thân bích
                var stemH = bodyR * 0.8;
                var stemR = Math.Max(pipeR * 0.25, 4.0 / ScaleToMm);
                Unite(body, Cylinder(center + up * (bodyR * 0.6 + stemH / 2), up, stemR, stemH));
                var handleLen = Math.Max(pipeR * 2.5, d * 0.9);
                var handleT = Math.Max(pipeR * 0.12, 3.5 / ScaleToMm);
                var handleW = Math.Max(pipeR * 0.35, 10.0 / ScaleToMm);
                var handleCenter = center + up * (bodyR * 0.6 + stemH + handleT / 2) + axis * (handleLen * 0.35);
                Unite(body, Box(handleCenter, axis, side, up, handleLen, handleW, handleT));
            }
            else
            {
                // Van cổng, van cầu hoặc van tiêu chuẩn: cổ, nắp, trục và vô-lăng tròn (handwheel) tỷ lệ thuận với mặt bích
                var bonnetR = bodyR * 0.7;
                var bonnetLen = bodyR * 1.2;
                Unite(body, Cylinder(center + up * (bodyR * 0.6 + bonnetLen / 2), up, bonnetR, bonnetLen));
                var stemLen = bodyR * 1.5;
                var stemTop = center + up * (bodyR * 0.6 + bonnetLen + stemLen);
                Unite(body, Cylinder(center + up * (bodyR * 0.6 + bonnetLen + stemLen / 2), up, Math.Max(bodyR * 0.12, 4.0 / ScaleToMm), stemLen));
                var wheelD = Math.Max(bodyR * 2.4, d * 0.85);
                var wheelT = Math.Max(wheelD * 0.05, 4.5 / ScaleToMm);
                Unite(body, Ring(stemTop, up, wheelD / 2, wheelD / 2 - wheelT * 1.5, wheelT));
                Unite(body, Box(stemTop, axis, side, up, wheelD * 0.95, wheelT, wheelT * 0.8));
                Unite(body, Box(stemTop, axis, side, up, wheelT, wheelD * 0.95, wheelT * 0.8));
            }
            return body;
        }

        private static void Unite(Solid3d target, Solid3d part)
        {
            using (part)
            {
                try
                {
                    target.BooleanOperation(BooleanOperationType.BoolUnite, part);
                }
                catch { }
            }
        }

        private static Solid3d Cylinder(AcPoint3d center, AcVector3d axis, double r, double len)
        {
            var s = new Solid3d();
            s.CreateFrustum(Math.Max(len, 0.01), r, r, r);
            s.TransformBy(Align(center, axis));
            return s;
        }

        private static Solid3d Ring(AcPoint3d center, AcVector3d axis, double rOuter, double rInner, double thickness)
        {
            var s = Cylinder(center, axis, rOuter, thickness);
            if (rInner > 0 && rInner < rOuter)
            {
                try
                {
                    using (var hole = Cylinder(center, axis, rInner, thickness * 1.5))
                    {
                        s.BooleanOperation(BooleanOperationType.BoolSubtract, hole);
                    }
                }
                catch { }
            }

            return s;
        }

        private static Solid3d Box(AcPoint3d center, AcVector3d x, AcVector3d y, AcVector3d z, double lx, double ly, double lz)
        {
            var s = new Solid3d();
            s.CreateBox(Math.Max(lx, 0.01), Math.Max(ly, 0.01), Math.Max(lz, 0.01));
            var vz = z.GetNormal();
            var vx = x.GetNormal();
            var vy = vz.CrossProduct(vx).GetNormal();
            vx = vy.CrossProduct(vz).GetNormal();
            try
            {
                s.TransformBy(Matrix3d.AlignCoordinateSystem(AcPoint3d.Origin, AcVector3d.XAxis, AcVector3d.YAxis, AcVector3d.ZAxis, center, vx, vy, vz));
            }
            catch
            {
                s.TransformBy(Align(center, vz));
            }
            return s;
        }

        /// <summary>Thiết bị từ khối cơ bản, S4-10. Hệ trục cục bộ: gốc tại tâm hình bao, X theo cạnh dài, Z hướng lên.</summary>
        public Solid3d Equipment(EquipmentItem e)
        {
            if (e.Primitives.Count == 0) throw new ArgumentException("thiết bị không có khối nào");
            var local = Matrix3d.Rotation(e.RotationDeg * Math.PI / 180.0, AcVector3d.ZAxis, AcPoint3d.Origin)
                .PreMultiplyBy(Matrix3d.Displacement(P(e.Origin) - AcPoint3d.Origin));
            Solid3d? result = null;
            foreach (var prim in e.Primitives)
            {
                var solid = Primitive(prim);
                solid.TransformBy(local);
                if (result == null)
                {
                    result = solid;
                }
                else
                {
                    try
                    {
                        result.BooleanOperation(BooleanOperationType.BoolUnite, solid);
                    }
                    catch { }
                    solid.Dispose();
                }
            }

            return result!;
        }

        private Solid3d Primitive(PrimitiveItem p)
        {
            var k = 1.0 / ScaleToMm;
            var center = new AcPoint3d(p.Center[0] * k, p.Center[1] * k, p.Center[2] * k);
            var axis = p.Axis == "x" ? AcVector3d.XAxis : p.Axis == "y" ? AcVector3d.YAxis : AcVector3d.ZAxis;
            var solid = new Solid3d();
            switch (p.Shape)
            {
                case "box":
                    solid.CreateBox(Math.Max(p.Size[0], 1) * k, Math.Max(p.Size[1], 1) * k, Math.Max(p.Size[2], 1) * k);
                    solid.TransformBy(Matrix3d.Displacement(center - AcPoint3d.Origin));
                    return solid;
                case "sphere":
                    solid.CreateSphere(p.Diameter / 2 * k);
                    solid.TransformBy(Matrix3d.Displacement(center - AcPoint3d.Origin));
                    return solid;
                case "cone":
                    solid.CreateFrustum(p.Length * k, p.Diameter / 2 * k, p.Diameter / 2 * k, Math.Max(p.TopDiameter, 0) / 2 * k);
                    solid.TransformBy(Align(center, axis));
                    return solid;
                case "dished_head":
                    // Xấp xỉ đáy cong bằng nón cụt đầu nhỏ bằng nửa đường kính, đủ cho định tuyến và va chạm.
                    solid.CreateFrustum(p.Length * k, p.Diameter / 2 * k, p.Diameter / 2 * k, p.Diameter / 4 * k);
                    solid.TransformBy(Align(center, axis));
                    return solid;
                default:
                    solid.CreateFrustum(Math.Max(p.Length, 1) * k, p.Diameter / 2 * k, p.Diameter / 2 * k, p.Diameter / 2 * k);
                    solid.TransformBy(Align(center, axis));
                    return solid;
            }
        }

        /// <summary>Cột và dầm dạng hộp, S4-11. Dầm có mặt trên tại cao độ mặt trên kết cấu.</summary>
        public Solid3d Structure(StructureItem s)
        {
            var a = P(s.Start);
            var b = P(s.End);
            var axis = b - a;
            var length = axis.Length;
            if (length <= 0) throw new ArgumentException("kết cấu dài 0");
            var size = s.SectionSize / ScaleToMm;
            var solid = new Solid3d();
            if (s.Type == "column")
            {
                solid.CreateBox(size, size, length);
                solid.TransformBy(Matrix3d.Displacement((a + axis * 0.5) - AcPoint3d.Origin));
            }
            else
            {
                solid.CreateBox(length, size, size);
                var dir = axis.GetNormal();
                var x = dir;
                var z = AcVector3d.ZAxis;
                var y = z.CrossProduct(x).GetNormal();
                var mid = a + axis * 0.5 - z * (size / 2);
                solid.TransformBy(Matrix3d.AlignCoordinateSystem(AcPoint3d.Origin, AcVector3d.XAxis, AcVector3d.YAxis, AcVector3d.ZAxis, mid, x, y, z));
            }

            return solid;
        }

        /// <summary>Layer theo tuyến và loại, màu theo tuyến, S3-14.</summary>
        public ObjectId Layer(string name, string lineTag, bool isOff = false)
        {
            if (_layers.TryGetValue(name, out var id)) return id;
            var lt = (LayerTable)_tr.GetObject(_db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name))
            {
                id = lt[name];
                if (isOff)
                {
                    var ltrExisting = (LayerTableRecord)_tr.GetObject(id, OpenMode.ForWrite);
                    ltrExisting.IsOff = true;
                }
            }
            else
            {
                lt.UpgradeOpen();
                var ltr = new LayerTableRecord
                {
                    Name = name,
                    Color = Color.FromColorIndex(ColorMethod.ByAci, ColorFor(lineTag, name)),
                    IsOff = isOff
                };
                id = lt.Add(ltr);
                _tr.AddNewlyCreatedDBObject(ltr, true);
            }

            _layers[name] = id;
            return id;
        }

        /// <summary>Dữ liệu gắn vào solid, S3-15: tuyến, DN, loại, mã IR, handle nguồn 2D.</summary>
        public static ResultBuffer XData(BuildItem item) => new ResultBuffer(
            new TypedValue((int)DxfCode.ExtendedDataRegAppName, AppName),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "line=" + item.LineTag),
            new TypedValue((int)DxfCode.ExtendedDataInteger32, item.Dn),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "kind=" + item.Kind),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "ir=" + item.IrId),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "src=" + string.Join(",", item.SourceHandles)),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "ports=" + BuildPorts.Describe(item)));

        /// <summary>Đọc lại năm trường từ xdata của một đối tượng đã dựng. Null nếu không phải của Piping Agent.</summary>
        public static Dictionary<string, string>? ReadXData(DBObject obj)
        {
            using (var rb = obj.GetXDataForApplication(AppName))
            {
                if (rb == null) return null;
                var d = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var tv in rb.AsArray())
                {
                    if (tv.TypeCode == (int)DxfCode.ExtendedDataInteger32) d["dn"] = Convert.ToString(tv.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                    else if (tv.TypeCode == (int)DxfCode.ExtendedDataAsciiString && tv.Value is string s)
                    {
                        var eq = s.IndexOf('=');
                        if (eq > 0) d[s.Substring(0, eq)] = s.Substring(eq + 1);
                    }
                }

                return d;
            }
        }

        private void EnsureRegApp()
        {
            var table = (RegAppTable)_tr.GetObject(_db.RegAppTableId, OpenMode.ForRead);
            if (table.Has(AppName)) return;
            table.UpgradeOpen();
            var rec = new RegAppTableRecord { Name = AppName };
            table.Add(rec);
            _tr.AddNewlyCreatedDBObject(rec, true);
        }

        /// <summary>Bảng màu chuẩn MEP theo loại phần tử: Ống chính Magenta (6), Phụ kiện co/tê Cyan (4), Khí cụ Yellow (2), Van Red (1), Bích Blue (5).</summary>
        private static short ColorFor(string lineTag, string layerName)
        {
            if (string.Equals(layerName, "PIPE_PORTS_OPEN", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(layerName, "PIPE_PORTS_CONNECTED", StringComparison.OrdinalIgnoreCase)) return 3;
            var kind = layerName.Substring(layerName.LastIndexOf('-') + 1).ToUpperInvariant();
            switch (kind)
            {
                case "PIPE": return 6;
                case "ELBOW":
                case "TEE":
                case "FITTING": return 4;
                case "FLANGE": return 5;
                case "INSTRUMENT": return 2;
                case "VALVE": return 1;
                case "EQUIPMENT": return 8;
                case "STRUCTURE": return 252;
                default: return ColorFor(lineTag);
            }
        }

        private static short ColorFor(string lineTag)
        {
            if (string.IsNullOrEmpty(lineTag)) return 8;
            var hash = 0;
            foreach (var c in lineTag) hash = unchecked(hash * 31 + c);
            var palette = new short[] { 1, 2, 3, 4, 5, 6, 30, 40, 50, 90, 130, 170, 210 };
            return palette[Math.Abs(hash) % palette.Length];
        }

        /// <summary>Ma trận đưa trục Z của solid gốc về <paramref name="axis"/> và gốc về <paramref name="origin"/>.</summary>
        private static Matrix3d Align(AcPoint3d origin, AcVector3d axis)
        {
            var z = axis.GetNormal();
            var helper = Math.Abs(z.Z) < 0.9 ? AcVector3d.ZAxis : AcVector3d.XAxis;
            var x = helper.CrossProduct(z).GetNormal();
            var y = z.CrossProduct(x).GetNormal();
            return Matrix3d.AlignCoordinateSystem(AcPoint3d.Origin, AcVector3d.XAxis, AcVector3d.YAxis, AcVector3d.ZAxis, origin, x, y, z);
        }

        private AcPoint3d P(Core.Geometry.Point3 p) => new AcPoint3d(p.X / ScaleToMm, p.Y / ScaleToMm, p.Z / ScaleToMm);

        private static AcVector3d V(Core.Geometry.Vector3 v) => new AcVector3d(v.X, v.Y, v.Z);

        private ObjectId EnsureComponentBlock(string baseBlockName, IEnumerable<Solid3d> solids, BuildItem item)
        {
            var bt = (BlockTable)_tr.GetObject(_db.BlockTableId, OpenMode.ForRead);
            var safeName = SanitizeBlockName(baseBlockName);
            var uniqueName = safeName;
            var suffix = 1;
            while (bt.Has(uniqueName))
            {
                uniqueName = $"{safeName}_{suffix++}";
            }

            bt.UpgradeOpen();
            var btr = new BlockTableRecord { Name = uniqueName, Origin = AcPoint3d.Origin };
            var btrId = bt.Add(btr);
            _tr.AddNewlyCreatedDBObject(btr, true);

            foreach (var solid in solids)
            {
                solid.LayerId = Layer(item.Layer, item.LineTag);
                btr.AppendEntity(solid);
                _tr.AddNewlyCreatedDBObject(solid, true);
            }

            void AddAttDef(string tag, string prompt, string defVal)
            {
                var att = new AttributeDefinition(AcPoint3d.Origin, defVal, tag, prompt, ObjectId.Null)
                {
                    Invisible = true,
                    Verifiable = false,
                    LayerId = Layer(item.Layer, item.LineTag)
                };
                btr.AppendEntity(att);
                _tr.AddNewlyCreatedDBObject(att, true);
            }

            var tagVal = !string.IsNullOrEmpty(item.LineTag) ? $"{item.LineTag}:{item.IrId}" : item.IrId;
            var partVal = (item as ComponentItem)?.Tag ?? (item is PipeItem ? $"PIPE_DN{item.Dn}" : item.Kind);
            var lenVal = (item as PipeItem)?.Length.ToString("0.#") ?? (item as ComponentItem)?.Length.ToString("0.#") ?? (item as ElbowItem)?.Radius.ToString("0.#") ?? "0";

            var pos = (item as ComponentItem)?.Position
                ?? (item as ElbowItem)?.Corner
                ?? (item as TeeItem)?.Center
                ?? (item is PipeItem pipeItem ? new Core.Geometry.Point3((pipeItem.Start.X + pipeItem.End.X) * 0.5, (pipeItem.Start.Y + pipeItem.End.Y) * 0.5, (pipeItem.Start.Z + pipeItem.End.Z) * 0.5) : Core.Geometry.Point3.Origin);

            AddAttDef("TAG", "Mã Bản Vẽ / Nhánh", tagVal);
            AddAttDef("PART_NUMBER", "Mã Cấu Kiện", partVal);
            AddAttDef("DN", "Cỡ Danh Định", item.Dn.ToString());
            AddAttDef("OD", "Đường Kính Ngoài", item.Od.ToString("0.#"));
            AddAttDef("LENGTH", "Chiều Dài / R", lenVal);
            AddAttDef("PORT_A", "Thông Số Cổng A", item.Ports.Count > 0 ? PortAttr(item.Ports[0]) : "N/A");
            AddAttDef("PORT_B", "Thông Số Cổng B", item.Ports.Count > 1 ? PortAttr(item.Ports[1]) : "N/A");
            AddAttDef("PORT_BRANCH", "Thông Số Cổng Nhánh", item.Ports.Count > 2 ? PortAttr(item.Ports[2]) : "N/A");
            AddAttDef("COORD_E", "Tọa độ East (E)", pos.X.ToString("0.#"));
            AddAttDef("COORD_N", "Tọa độ North (N)", pos.Y.ToString("0.#"));
            AddAttDef("COORD_EL", "Cao độ Elevation (EL)", pos.Z.ToString("0.#"));

            return btrId;
        }

        private void AttachBlockAttributes(BlockReference br, BuildItem item)
        {
            if (!br.IsWriteEnabled) br.UpgradeOpen();
            var btr = (BlockTableRecord)_tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
            var pos = (item as ComponentItem)?.Position
                ?? (item as ElbowItem)?.Corner
                ?? (item as TeeItem)?.Center
                ?? (item is PipeItem pipeItem ? new Core.Geometry.Point3((pipeItem.Start.X + pipeItem.End.X) * 0.5, (pipeItem.Start.Y + pipeItem.End.Y) * 0.5, (pipeItem.Start.Z + pipeItem.End.Z) * 0.5) : Core.Geometry.Point3.Origin);

            foreach (ObjectId id in btr)
            {
                var ent = _tr.GetObject(id, OpenMode.ForRead);
                if (ent is AttributeDefinition attDef)
                {
                    var val = attDef.TextString;
                    if (attDef.Tag == "PORT_A" && item.Ports.Count > 0) val = PortAttr(item.Ports[0]);
                    else if (attDef.Tag == "PORT_B" && item.Ports.Count > 1) val = PortAttr(item.Ports[1]);
                    else if (attDef.Tag == "PORT_BRANCH" && item.Ports.Count > 2) val = PortAttr(item.Ports[2]);
                    else if (attDef.Tag == "TAG") val = !string.IsNullOrEmpty(item.LineTag) ? $"{item.LineTag}:{item.IrId}" : item.IrId;
                    else if (attDef.Tag == "PART_NUMBER") val = (item as ComponentItem)?.Tag ?? (item is PipeItem ? $"PIPE_DN{item.Dn}" : item.Kind);
                    else if (attDef.Tag == "DN") val = item.Dn.ToString();
                    else if (attDef.Tag == "OD") val = item.Od.ToString("0.#");
                    else if (attDef.Tag == "LENGTH") val = (item as PipeItem)?.Length.ToString("0.#") ?? (item as ComponentItem)?.Length.ToString("0.#") ?? (item as ElbowItem)?.Radius.ToString("0.#") ?? "0";
                    else if (attDef.Tag == "COORD_E") val = pos.X.ToString("0.#");
                    else if (attDef.Tag == "COORD_N") val = pos.Y.ToString("0.#");
                    else if (attDef.Tag == "COORD_EL") val = pos.Z.ToString("0.#");

                    var attRef = new AttributeReference();
                    attRef.SetAttributeFromBlock(attDef, br.BlockTransform);
                    attRef.LayerId = br.LayerId;
                    attRef.TextString = val;
                    br.AttributeCollection.AppendAttribute(attRef);
                    _tr.AddNewlyCreatedDBObject(attRef, true);
                }
            }
        }

        private static string PortAttr(Port p)
        {
            var mate = p.Connected ? $" -> {p.MateIrId}:{p.MatePort}" : " -> OPEN";
            return $"{p.Name}@{p.At.X:0.#},{p.At.Y:0.#},{p.At.Z:0.#} (DN{p.Dn}, OD{p.Od:0.#}){mate}";
        }

        private string GetBlockName(BuildItem item)
        {
            if (item is ComponentItem c)
            {
                if (!string.IsNullOrEmpty(c.Tag)) return SanitizeBlockName(c.Tag);
                return SanitizeBlockName($"{c.Type}_DN{c.Dn}");
            }
            if (item is ElbowItem e)
            {
                return SanitizeBlockName($"BEND_R{Math.Round(e.Radius)}_DN{e.Dn}");
            }
            if (item is TeeItem t)
            {
                return SanitizeBlockName($"TEE_DN{t.Dn}");
            }
            if (item is PipeItem p)
            {
                var tagPart = !string.IsNullOrEmpty(p.LineTag) ? p.LineTag : "PIPE";
                return SanitizeBlockName($"PIPE_{tagPart}_{p.IrId}");
            }
            return SanitizeBlockName(item.Kind);
        }

        private static string SanitizeBlockName(string name)
        {
            var bad = "<>/\\\":;?*|,=` ".ToCharArray();
            var chars = name.Trim().Select(c => bad.Contains(c) ? '_' : c).ToArray();
            var s = new string(chars).Trim('_');
            return string.IsNullOrEmpty(s) ? "PA_BLOCK" : s;
        }
    }
}
