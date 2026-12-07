using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PipingAgent.Core.Build;
using PipingAgent.Core.Shapes;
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
        private readonly ShapeLibrary? _shapes;
        private readonly AcadComponentRenderer _renderer;
        private readonly Dictionary<string, ObjectId> _layers = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);

        public AcadBuilder(Database db, Transaction tr, double scaleToMm = 1.0, ShapeLibrary? shapes = null)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _tr = tr ?? throw new ArgumentNullException(nameof(tr));
            ScaleToMm = scaleToMm > 0 ? scaleToMm : 1.0;
            _shapes = shapes;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            _space = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            _renderer = new AcadComponentRenderer(db, tr, _space, ScaleToMm);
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

                Entity finalEntity;
                if (item is ComponentItem || item is ElbowItem || item is TeeItem || item is PipeItem)
                {
                    try
                    {
                        var bp = ComponentBlueprintBuilder.Build(item, _shapes);
                        var layerId = Layer(item.Layer, item.LineTag);
                        finalEntity = _renderer.InsertBlueprint(bp, layerId, item);
                        switch (item)
                        {
                            case PipeItem: stats.Pipes++; break;
                            case ElbowItem: stats.Elbows++; break;
                            case TeeItem: stats.Tees++; break;
                            case ComponentItem: stats.Components++; break;
                        }
                    }
                    catch (System.Exception ex) when (!(ex is InvalidOperationException))
                    {
                        stats.Failures.Add($"{item.IrId}: {ex.Message}");
                        PluginApp.Log?.Error("build_item_failed", ex, new Dictionary<string, object?> { ["item"] = item.IrId, ["kind"] = item.Kind });
                        continue;
                    }
                }
                else
                {
                    var solids = new List<Solid3d>();
                    try
                    {
                        switch (item)
                        {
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
                    _renderer.SyncAttributes(br, item);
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

        /// <summary>Ống thẳng: dựng từ Core Blueprint rồi đưa về tọa độ thế giới.</summary>
        public Solid3d Pipe(PipeItem p) => BuildWorldSolids(ComponentBlueprintBuilder.BuildPipe(p))[0];

        /// <summary>Co: dựng từ Core Blueprint rồi đưa về tọa độ thế giới.</summary>
        public Solid3d Elbow(ElbowItem e) => BuildWorldSolids(ComponentBlueprintBuilder.BuildElbow(e))[0];

        /// <summary>Tê: dựng từ Core Blueprint rồi đưa về tọa độ thế giới.</summary>
        public List<Solid3d> Tee(TeeItem t) => BuildWorldSolids(ComponentBlueprintBuilder.BuildTee(t));

        /// <summary>Van và cấu kiện nối tiếp: dựng từ Core Blueprint rồi đưa về tọa độ thế giới.</summary>
        public Solid3d Component(ComponentItem c) => BuildWorldSolids(ComponentBlueprintBuilder.BuildComponent(c, _shapes))[0];

        private List<Solid3d> BuildWorldSolids(ComponentBlueprint bp)
        {
            var solids = _renderer.BuildSolidsFromBlueprint(bp);
            var xf = _renderer.WorldTransform(bp);
            foreach (var s in solids) s.TransformBy(xf);
            return solids;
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
    }
}
