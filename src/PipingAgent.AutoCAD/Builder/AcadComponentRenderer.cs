using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using PipingAgent.Core.Build;
using AcPoint3d = Autodesk.AutoCAD.Geometry.Point3d;
using AcVector3d = Autodesk.AutoCAD.Geometry.Vector3d;

namespace PipingAgent.AutoCAD.Builder
{
    /// <summary>
    /// Bộ dựng thực thể AutoCAD thống nhất từ <see cref="ComponentBlueprint"/> (ADR-0055).
    /// Đóng gói hình học 3D tại gốc địa phương (0,0,0), tái sử dụng <see cref="BlockTableRecord"/> theo khóa quy cách–kích thước,
    /// và gắn thuộc tính định danh cho từng <see cref="BlockReference"/>.
    /// </summary>
    public sealed class AcadComponentRenderer
    {
        private readonly Database _db;
        private readonly Transaction _tr;
        private readonly BlockTableRecord _space;
        private readonly double _scaleToMm;

        public AcadComponentRenderer(Database db, Transaction tr, BlockTableRecord space, double scaleToMm = 1.0)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _tr = tr ?? throw new ArgumentNullException(nameof(tr));
            _space = space ?? throw new ArgumentNullException(nameof(space));
            _scaleToMm = scaleToMm > 0 ? scaleToMm : 1.0;
        }

        public ObjectId EnsureBlueprintBlock(ComponentBlueprint bp, BuildItem? item = null)
        {
            if (bp == null) throw new ArgumentNullException(nameof(bp));
            var bt = (BlockTable)_tr.GetObject(_db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(bp.BlockKey))
            {
                return bt[bp.BlockKey];
            }

            var solids = BuildSolidsFromBlueprint(bp);
            if (solids.Count == 0)
            {
                throw new InvalidOperationException($"Blueprint '{bp.BlockKey}' không sinh được khối 3D nào.");
            }

            bt.UpgradeOpen();
            var btr = new BlockTableRecord { Name = bp.BlockKey, Origin = AcPoint3d.Origin };
            var btrId = bt.Add(btr);
            _tr.AddNewlyCreatedDBObject(btr, true);

            foreach (var solid in solids)
            {
                // Để hình học bên trong trên layer "0" để BlockReference kế thừa màu và trạng thái bật/tắt layer của từng tuyến
                solid.Layer = "0";
                btr.AppendEntity(solid);
                _tr.AddNewlyCreatedDBObject(solid, true);
            }

            void AddAttDef(string tag, string prompt, string defVal)
            {
                var att = new AttributeDefinition(AcPoint3d.Origin, defVal, tag, prompt, ObjectId.Null)
                {
                    Invisible = true,
                    Verifiable = false,
                    Layer = "0",
                };
                btr.AppendEntity(att);
                _tr.AddNewlyCreatedDBObject(att, true);
            }

            AddAttDef("TAG", "Mã Bản Vẽ / Nhánh", item != null ? TagValue(item) : string.Empty);
            AddAttDef("PART_NUMBER", "Mã Cấu Kiện", item != null ? PartValue(item) : bp.Kind);
            AddAttDef("SPEC", "Piping Spec", item?.PipingSpec ?? string.Empty);
            AddAttDef("STANDARD", "Catalog Standard", item?.CatalogStandard ?? string.Empty);
            AddAttDef("RATING", "Cấp Áp Lực", item?.Rating ?? string.Empty);
            AddAttDef("SCHEDULE", "Độ Dày Ống", item?.Schedule ?? string.Empty);
            AddAttDef("END_CONN", "Kiểu Kết Nối", item?.EndConnection ?? string.Empty);
            AddAttDef("DN", "Cỡ Danh Định", item?.Dn.ToString(CultureInfo.InvariantCulture) ?? "0");
            AddAttDef("OD", "Đường Kính Ngoài", item?.Od.ToString("0.#", CultureInfo.InvariantCulture) ?? "0");
            AddAttDef("LENGTH", "Chiều Dài / R", item != null ? LengthValue(item) : "0");
            AddAttDef("PORT_A", "Thông Số Cổng A", "N/A");
            AddAttDef("PORT_B", "Thông Số Cổng B", "N/A");
            AddAttDef("PORT_BRANCH", "Thông Số Cổng Nhánh", "N/A");
            AddAttDef("COORD_E", "Tọa độ East (E)", bp.WorldOrigin.X.ToString("0.#", CultureInfo.InvariantCulture));
            AddAttDef("COORD_N", "Tọa độ North (N)", bp.WorldOrigin.Y.ToString("0.#", CultureInfo.InvariantCulture));
            AddAttDef("COORD_EL", "Cao độ Elevation (EL)", bp.WorldOrigin.Z.ToString("0.#", CultureInfo.InvariantCulture));

            return btrId;
        }

        public BlockReference InsertBlueprint(ComponentBlueprint bp, ObjectId layerId, BuildItem? item = null, bool appendToSpace = true)
        {
            var btrId = EnsureBlueprintBlock(bp, item);
            var br = new BlockReference(AcPoint3d.Origin, btrId)
            {
                LayerId = layerId,
                BlockTransform = WorldTransform(bp),
            };
            if (appendToSpace)
            {
                _space.AppendEntity(br);
                _tr.AddNewlyCreatedDBObject(br, true);
            }
            return br;
        }

        public void SyncAttributes(BlockReference br, BuildItem item, Core.Geometry.Point3? overrideOrigin = null)
        {
            if (br == null || item == null) return;
            if (!br.IsWriteEnabled) br.UpgradeOpen();
            var btr = (BlockTableRecord)_tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
            var pos = overrideOrigin ?? ItemWorldOrigin(item);

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["TAG"] = TagValue(item),
                ["PART_NUMBER"] = PartValue(item),
                ["SPEC"] = item.PipingSpec ?? string.Empty,
                ["STANDARD"] = item.CatalogStandard,
                ["RATING"] = item.Rating,
                ["SCHEDULE"] = item.Schedule,
                ["END_CONN"] = item.EndConnection,
                ["DN"] = item.Dn.ToString(CultureInfo.InvariantCulture),
                ["OD"] = item.Od.ToString("0.#", CultureInfo.InvariantCulture),
                ["LENGTH"] = LengthValue(item),
                ["PORT_A"] = item.Ports.Count > 0 ? PortAttr(item.Ports[0]) : "N/A",
                ["PORT_B"] = item.Ports.Count > 1 ? PortAttr(item.Ports[1]) : "N/A",
                ["PORT_BRANCH"] = item.Ports.Count > 2 ? PortAttr(item.Ports[2]) : "N/A",
                ["COORD_E"] = pos.X.ToString("0.#", CultureInfo.InvariantCulture),
                ["COORD_N"] = pos.Y.ToString("0.#", CultureInfo.InvariantCulture),
                ["COORD_EL"] = pos.Z.ToString("0.#", CultureInfo.InvariantCulture),
            };

            // Nếu đã có AttributeReference thì cập nhật tại chỗ; nếu chưa thì tạo mới từ AttributeDefinition
            if (br.AttributeCollection.Count > 0)
            {
                foreach (ObjectId attId in br.AttributeCollection)
                {
                    if (_tr.GetObject(attId, OpenMode.ForWrite) is AttributeReference attRef &&
                        values.TryGetValue(attRef.Tag, out var val))
                    {
                        attRef.TextString = val;
                        attRef.LayerId = br.LayerId;
                    }
                }
                return;
            }

            foreach (ObjectId id in btr)
            {
                if (_tr.GetObject(id, OpenMode.ForRead) is AttributeDefinition attDef)
                {
                    var val = values.TryGetValue(attDef.Tag, out var mapped) ? mapped : attDef.TextString;
                    var attRef = new AttributeReference();
                    attRef.SetAttributeFromBlock(attDef, br.BlockTransform);
                    attRef.LayerId = br.LayerId;
                    attRef.TextString = val;
                    br.AttributeCollection.AppendAttribute(attRef);
                    _tr.AddNewlyCreatedDBObject(attRef, true);
                }
            }
        }

        public Matrix3d WorldTransform(ComponentBlueprint bp)
        {
            var k = 1.0 / _scaleToMm;
            var origin = new AcPoint3d(bp.WorldOrigin.X * k, bp.WorldOrigin.Y * k, bp.WorldOrigin.Z * k);
            var x = V(bp.WorldX).GetNormal();
            var y = V(bp.WorldY).GetNormal();
            var z = V(bp.WorldZ).GetNormal();
            return Matrix3d.AlignCoordinateSystem(AcPoint3d.Origin, AcVector3d.XAxis, AcVector3d.YAxis, AcVector3d.ZAxis, origin, x, y, z);
        }

        public List<Solid3d> BuildSolidsFromBlueprint(ComponentBlueprint bp)
        {
            var result = new List<Solid3d>();
            var primary = BuildMergedSolid(bp.Primitives);
            if (primary != null) result.Add(primary);

            if (bp.SecondaryPrimitives.Count > 0)
            {
                var secondary = BuildMergedSolid(bp.SecondaryPrimitives);
                if (secondary != null)
                {
                    if (result.Count > 0)
                    {
                        try
                        {
                            result[0].BooleanOperation(BooleanOperationType.BoolUnite, secondary);
                            secondary.Dispose();
                        }
                        catch
                        {
                            // Giữ cả 2 solid trong cùng BlockTableRecord nếu ACIS unite thất bại (ADR-0042)
                            result.Add(secondary);
                        }
                    }
                    else
                    {
                        result.Add(secondary);
                    }
                }
            }

            return result;
        }

        public Solid3d? BuildMergedSolid(IReadOnlyList<LocalSolidPrimitive> primitives)
        {
            Solid3d? body = null;
            foreach (var p in primitives)
            {
                var solid = CreateSolid(p);
                if (solid == null) continue;

                if (p.Op == LocalSolidOp.Subtract)
                {
                    if (body != null)
                    {
                        using (solid)
                        {
                            try { body.BooleanOperation(BooleanOperationType.BoolSubtract, solid); } catch { }
                        }
                    }
                    else
                    {
                        solid.Dispose();
                    }
                    continue;
                }

                if (body == null)
                {
                    body = solid;
                }
                else
                {
                    using (solid)
                    {
                        try { body.BooleanOperation(BooleanOperationType.BoolUnite, solid); } catch { }
                    }
                }
            }
            return body;
        }

        private Solid3d? CreateSolid(LocalSolidPrimitive p)
        {
            var k = 1.0 / _scaleToMm;
            var center = new AcPoint3d(p.Center.X * k, p.Center.Y * k, p.Center.Z * k);
            var axis = V(p.Axis).GetNormal();

            switch (p.Kind)
            {
                case LocalSolidKind.Box:
                {
                    var s = new Solid3d();
                    s.CreateBox(Math.Max(p.Size.X * k, 0.01), Math.Max(p.Size.Y * k, 0.01), Math.Max(p.Size.Z * k, 0.01));
                    var vx = V(p.XAxis).GetNormal();
                    var vz = V(p.ZAxis).GetNormal();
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

                case LocalSolidKind.Sphere:
                {
                    var s = new Solid3d();
                    s.CreateSphere(Math.Max(p.Radius * k, 0.25));
                    s.TransformBy(Matrix3d.Displacement(center - AcPoint3d.Origin));
                    return s;
                }

                case LocalSolidKind.Frustum:
                {
                    var rBase = Math.Max(p.Radius * k, 0.25);
                    var rTop = Math.Max(p.Radius2 * k, 0.0);
                    var len = Math.Max(p.Length * k, 0.01);
                    var s = new Solid3d();
                    if (rBase >= rTop)
                    {
                        s.CreateFrustum(len, rBase, rBase, rTop);
                        s.TransformBy(Align(center, axis));
                    }
                    else
                    {
                        s.CreateFrustum(len, rTop, rTop, rBase);
                        s.TransformBy(Matrix3d.Rotation(Math.PI, AcVector3d.XAxis, AcPoint3d.Origin));
                        s.TransformBy(Align(center, axis));
                    }
                    return s;
                }

                case LocalSolidKind.Ring:
                {
                    var rOut = Math.Max(p.Radius * k, 0.5);
                    var rIn = Math.Max(p.Radius2 * k, 0.0);
                    var t = Math.Max(p.Length * k, 0.5);
                    var s = new Solid3d();
                    s.CreateFrustum(t, rOut, rOut, rOut);
                    s.TransformBy(Align(center, axis));
                    if (rIn > 0 && rIn < rOut)
                    {
                        try
                        {
                            using (var hole = new Solid3d())
                            {
                                hole.CreateFrustum(t * 1.5, rIn, rIn, rIn);
                                hole.TransformBy(Align(center, axis));
                                s.BooleanOperation(BooleanOperationType.BoolSubtract, hole);
                            }
                        }
                        catch { }
                    }
                    return s;
                }

                case LocalSolidKind.RevolvedElbow:
                {
                    var tangentA = new AcPoint3d(p.TangentA.X * k, p.TangentA.Y * k, p.TangentA.Z * k);
                    var arcCenter = new AcPoint3d(p.ArcCenter.X * k, p.ArcCenter.Y * k, p.ArcCenter.Z * k);
                    var normal = V(p.Normal).GetNormal();
                    var r = Math.Max(p.Radius * k, 0.25);
                    var angle = p.AngleDeg * Math.PI / 180.0;

                    using (var circle = new Circle(tangentA, axis, r))
                    using (var curves = new DBObjectCollection { circle })
                    using (var regions = Region.CreateFromCurves(curves))
                    {
                        var region = (Region)regions[0];
                        var solid = new Solid3d();
                        solid.CreateRevolvedSolid(region, arcCenter, normal, angle, 0, new RevolveOptions());
                        region.Dispose();
                        return solid;
                    }
                }

                case LocalSolidKind.EccentricLoft:
                {
                    var pNear = new AcPoint3d(p.PointNear.X * k, p.PointNear.Y * k, p.PointNear.Z * k);
                    var pFar = new AcPoint3d(p.PointFar.X * k, p.PointFar.Y * k, p.PointFar.Z * k);
                    var rNear = Math.Max(p.Radius * k, 0.25);
                    var rFar = Math.Max(p.Radius2 * k, 0.25);
                    var h = Math.Max(p.Length * k, 0.5);
                    var solid = new Solid3d();
                    var loftSuccess = false;
                    try
                    {
                        using (var circleNear = new Circle(pNear, axis, rNear))
                        using (var circleFar = new Circle(pFar, axis, rFar))
                        using (var loftOpts = new LoftOptions())
                        {
                            solid.CreateLoftedSolid(new Entity[] { circleNear, circleFar }, null, null, loftOpts);
                            loftSuccess = true;
                        }
                    }
                    catch
                    {
                        loftSuccess = false;
                    }

                    if (!loftSuccess)
                    {
                        if (rNear >= rFar)
                        {
                            solid.CreateFrustum(h, rNear, rNear, rFar);
                            solid.TransformBy(Align(center, axis));
                        }
                        else
                        {
                            solid.CreateFrustum(h, rFar, rFar, rNear);
                            solid.TransformBy(Matrix3d.Rotation(Math.PI, AcVector3d.XAxis, AcPoint3d.Origin));
                            solid.TransformBy(Align(center, axis));
                        }
                    }
                    return solid;
                }

                default:
                {
                    var r = Math.Max(p.Radius * k, 0.25);
                    var len = Math.Max(p.Length * k, 0.01);
                    var s = new Solid3d();
                    s.CreateFrustum(len, r, r, r);
                    s.TransformBy(Align(center, axis));
                    return s;
                }
            }
        }

        private static Matrix3d Align(AcPoint3d origin, AcVector3d axis)
        {
            var z = axis.GetNormal();
            var helper = Math.Abs(z.Z) < 0.9 ? AcVector3d.ZAxis : AcVector3d.XAxis;
            var x = helper.CrossProduct(z).GetNormal();
            var y = z.CrossProduct(x).GetNormal();
            return Matrix3d.AlignCoordinateSystem(AcPoint3d.Origin, AcVector3d.XAxis, AcVector3d.YAxis, AcVector3d.ZAxis, origin, x, y, z);
        }

        private static AcVector3d V(Core.Geometry.Vector3 v) => new AcVector3d(v.X, v.Y, v.Z);

        private static string TagValue(BuildItem item) =>
            !string.IsNullOrEmpty(item.LineTag) ? $"{item.LineTag}:{item.IrId}" : item.IrId;

        private static string PartValue(BuildItem item) =>
            (item as ComponentItem)?.PartNumber ?? (item as ComponentItem)?.Tag ?? (item is PipeItem ? $"PIPE_DN{item.Dn}" : item.Kind);

        private static string LengthValue(BuildItem item) =>
            (item as PipeItem)?.Length.ToString("0.#", CultureInfo.InvariantCulture)
            ?? (item as ComponentItem)?.Length.ToString("0.#", CultureInfo.InvariantCulture)
            ?? (item as ElbowItem)?.Radius.ToString("0.#", CultureInfo.InvariantCulture)
            ?? "0";

        private static Core.Geometry.Point3 ItemWorldOrigin(BuildItem item) =>
            (item as ComponentItem)?.Position
            ?? (item as ElbowItem)?.Corner
            ?? (item as TeeItem)?.Center
            ?? (item is PipeItem p
                ? new Core.Geometry.Point3((p.Start.X + p.End.X) * 0.5, (p.Start.Y + p.End.Y) * 0.5, (p.Start.Z + p.End.Z) * 0.5)
                : Core.Geometry.Point3.Origin);

        private static string PortAttr(Port p)
        {
            var mate = p.Connected ? $" -> {p.MateIrId}:{p.MatePort}" : " -> OPEN";
            return $"{p.Name}@{p.At.X:0.#},{p.At.Y:0.#},{p.At.Z:0.#} (DN{p.Dn}, OD{p.Od:0.#}){mate}";
        }
    }
}
