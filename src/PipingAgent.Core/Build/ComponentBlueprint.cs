using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Shapes;

namespace PipingAgent.Core.Build
{
    public enum LocalSolidOp
    {
        Unite,
        Subtract,
    }

    public enum LocalSolidKind
    {
        Cylinder,
        Frustum,
        Box,
        Sphere,
        Ring,
        RevolvedElbow,
        EccentricLoft,
    }

    /// <summary>Khối hình học cơ bản trong hệ tọa độ địa phương của Component Block (đơn vị mm, tâm gốc 0,0,0).</summary>
    public sealed class LocalSolidPrimitive
    {
        public LocalSolidKind Kind { get; set; }

        public LocalSolidOp Op { get; set; } = LocalSolidOp.Unite;

        public Point3 Center { get; set; }

        public Vector3 Axis { get; set; } = Vector3.UnitX;

        public Vector3 XAxis { get; set; } = Vector3.UnitX;

        public Vector3 YAxis { get; set; } = Vector3.UnitY;

        public Vector3 ZAxis { get; set; } = Vector3.UnitZ;

        public Vector3 Size { get; set; }

        public double Radius { get; set; }

        public double Radius2 { get; set; }

        public double Length { get; set; }

        // Tham số riêng cho RevolvedElbow
        public Point3 ArcCenter { get; set; }

        public Point3 TangentA { get; set; }

        public Vector3 Normal { get; set; } = Vector3.UnitZ;

        public double AngleDeg { get; set; }

        // Tham số riêng cho EccentricLoft
        public Point3 PointNear { get; set; }

        public Point3 PointFar { get; set; }
    }

    /// <summary>
    /// Bản thiết kế hình học địa phương (tại gốc 0,0,0) cho một cấu kiện, ống, co hoặc tê (ADR-0055).
    /// Độc lập hoàn toàn với CAD API; cả batch build (<c>AcadBuilder</c>) và interactive (<c>DocumentSession</c>) đều dựng từ đây.
    /// </summary>
    public sealed class ComponentBlueprint
    {
        public string BlockKey { get; set; } = string.Empty;

        public string Kind { get; set; } = "COMPONENT";

        public Point3 WorldOrigin { get; set; }

        public Vector3 WorldX { get; set; } = Vector3.UnitX;

        public Vector3 WorldY { get; set; } = Vector3.UnitY;

        public Vector3 WorldZ { get; set; } = Vector3.UnitZ;

        public List<LocalSolidPrimitive> Primitives { get; } = new List<LocalSolidPrimitive>();

        /// <summary>Nhánh phụ rời khi ACIS Unite không hợp nhất được (ví dụ nhánh Tê theo ADR-0042).</summary>
        public List<LocalSolidPrimitive> SecondaryPrimitives { get; } = new List<LocalSolidPrimitive>();
    }

    public static class ComponentBlueprintBuilder
    {
        public static ComponentBlueprint Build(BuildItem item, ShapeLibrary? shapes = null)
        {
            switch (item)
            {
                case PipeItem p: return BuildPipe(p);
                case ElbowItem e: return BuildElbow(e);
                case TeeItem t: return BuildTee(t);
                case ComponentItem c: return BuildComponent(c, shapes);
                default: throw new ArgumentException($"Không hỗ trợ tạo blueprint cho {item?.Kind}.");
            }
        }

        public static ComponentBlueprint BuildPipe(PipeItem p)
        {
            var axis = p.End - p.Start;
            var len = axis.Length;
            if (len <= 0) throw new ArgumentException("ống dài 0");

            var (wx, wy, wz) = OrthonormalFrame(axis.Normalized(), null);
            var mid = new Point3((p.Start.X + p.End.X) * 0.5, (p.Start.Y + p.End.Y) * 0.5, (p.Start.Z + p.End.Z) * 0.5);

            var bp = new ComponentBlueprint
            {
                Kind = "PIPE",
                BlockKey = SanitizeKey($"PA_3D_PIPE_{p.CatalogStandard}_{p.Schedule}_DN{p.Dn}_L{len.ToString("0.#", CultureInfo.InvariantCulture)}"),
                WorldOrigin = mid,
                WorldX = wx,
                WorldY = wy,
                WorldZ = wz,
            };
            bp.Primitives.Add(Cylinder(Point3.Origin, Vector3.UnitX, p.Od / 2.0, len));
            return bp;
        }

        public static ComponentBlueprint BuildElbow(ElbowItem e)
        {
            var tA = e.TangentA - e.Corner;
            var axisIn = tA.Length > 1e-6 ? (-tA).Normalized() : Vector3.UnitX;
            var tB = e.TangentB - e.Corner;
            var normal = e.Normal.Length > 1e-6 ? e.Normal.Normalized() : Vector3.UnitZ;

            // Đảm bảo hướng rẽ của TangentB nằm phía +Y cục bộ để mọi co cùng (DN, R, Angle) dùng chung đúng 1 BlockTableRecord
            var wy = normal.Cross(axisIn);
            if (wy.Length < 1e-6)
            {
                var helper = Math.Abs(axisIn.Z) < 0.9 ? Vector3.UnitZ : Vector3.UnitX;
                normal = axisIn.Cross(helper).Normalized();
                wy = normal.Cross(axisIn);
            }
            wy = wy.Normalized();
            if (tB.Dot(wy) < 0)
            {
                normal = -normal;
                wy = -wy;
            }

            var radAngle = e.AngleDeg * Math.PI / 180.0;
            var tanLen = tA.Length;
            var localTanA = new Point3(-tanLen, 0, 0);
            var localArcCenter = new Point3(-tanLen, e.Radius, 0);

            // Kiểm tra chiều quay local (+Z hoặc -Z) đưa localTanA tới localTanB = (tanLen*cos(ang), tanLen*sin(ang), 0)
            var rA = localTanA - localArcCenter; // (0, -R, 0)
            var cos = Math.Cos(radAngle);
            var sin = Math.Sin(radAngle);
            var localTanBExpected = new Point3(tanLen * cos, tanLen * sin, 0);
            var candPlus = localArcCenter + new Vector3(rA.X * cos - rA.Y * sin, rA.X * sin + rA.Y * cos, 0);
            var candMinus = localArcCenter + new Vector3(rA.X * cos + rA.Y * sin, -rA.X * sin + rA.Y * cos, 0);
            var revNormal = candMinus.DistanceTo(localTanBExpected) < candPlus.DistanceTo(localTanBExpected) ? -Vector3.UnitZ : Vector3.UnitZ;

            var bp = new ComponentBlueprint
            {
                Kind = "ELBOW",
                BlockKey = SanitizeKey($"PA_3D_ELBOW_{e.CatalogStandard}_DN{e.Dn}_A{e.AngleDeg.ToString("0.#", CultureInfo.InvariantCulture)}_R{e.Radius.ToString("0.#", CultureInfo.InvariantCulture)}"),
                WorldOrigin = e.Corner,
                WorldX = axisIn,
                WorldY = wy,
                WorldZ = normal,
            };
            bp.Primitives.Add(new LocalSolidPrimitive
            {
                Kind = LocalSolidKind.RevolvedElbow,
                Center = localTanA,
                TangentA = localTanA,
                ArcCenter = localArcCenter,
                Axis = Vector3.UnitX,
                Normal = revNormal,
                AngleDeg = e.AngleDeg,
                Radius = e.Od / 2.0,
            });
            return bp;
        }

        public static ComponentBlueprint BuildTee(TeeItem t)
        {
            var runAxis = t.RunAxis.Length > 1e-6 ? t.RunAxis.Normalized() : Vector3.UnitX;
            var branchDir = t.BranchDirection.Length > 1e-6 ? t.BranchDirection.Normalized() : Vector3.UnitZ;
            var (wx, wy, wz) = OrthonormalFrame(runAxis, branchDir);

            // Chiếu branchDir vào hệ trục địa phương (cho cả tê 90° lẫn tê chéo/lateral)
            var localBranchDir = new Vector3(branchDir.Dot(wx), branchDir.Dot(wy), branchDir.Dot(wz)).Normalized();
            var isPerp = Math.Abs(localBranchDir.X) < 1e-3;
            var angleTag = isPerp ? string.Empty : $"_A{Math.Round(Math.Acos(Math.Max(-1, Math.Min(1, localBranchDir.X))) * 180.0 / Math.PI)}";

            var brDn = t.BranchDn > 0 ? t.BranchDn : t.Dn;
            var brOd = t.BranchOd > 0 ? t.BranchOd : t.Od;

            var bp = new ComponentBlueprint
            {
                Kind = "TEE",
                BlockKey = SanitizeKey($"PA_3D_TEE_{t.CatalogStandard}_DN{t.Dn}x{brDn}_C{t.CenterToRun.ToString("0.#", CultureInfo.InvariantCulture)}_M{t.CenterToBranch.ToString("0.#", CultureInfo.InvariantCulture)}{angleTag}"),
                WorldOrigin = t.Center,
                WorldX = wx,
                WorldY = wy,
                WorldZ = wz,
            };

            bp.Primitives.Add(Cylinder(Point3.Origin, Vector3.UnitX, t.Od / 2.0, 2.0 * t.CenterToRun));
            var sink = Math.Min(t.Od / 4.0, 10.0);
            var totalBranchLen = t.CenterToBranch + sink;
            var branchPrim = Cylinder(
                Point3.Origin + localBranchDir * (t.CenterToBranch - totalBranchLen / 2.0),
                localBranchDir,
                brOd / 2.0,
                totalBranchLen);
            bp.SecondaryPrimitives.Add(branchPrim);
            return bp;
        }

        public static ComponentBlueprint BuildComponent(ComponentItem c, ShapeLibrary? shapes = null)
        {
            var axis = c.Axis.Length > 1e-6 ? c.Axis.Normalized() : Vector3.UnitX;
            Vector3? upHint = c.BranchDirection;

            // Với côn thu lệch tâm không có BranchDirection, dùng đúng hướng mặt phẳng (FlatSide) để chuẩn hóa trục Z cục bộ
            if (!upHint.HasValue && c.Type == "reducer_eccentric")
            {
                var flatMode = c.Dims.TryGetValue("FLAT_SIDE", out var fm) ? fm : 1.0;
                upHint = BuildPorts.EccentricFlatDirection(axis, flatMode);
            }

            var (wx, wy, wz) = OrthonormalFrame(axis, upHint);

            var bp = new ComponentBlueprint
            {
                Kind = "COMPONENT",
                BlockKey = BuildComponentBlockKey(c),
                WorldOrigin = c.Position,
                WorldX = wx,
                WorldY = wy,
                WorldZ = wz,
            };

            // 1. Ưu tiên JSON Shape Recipe nếu ShapeId tồn tại trong ShapeLibrary
            if (!string.IsNullOrWhiteSpace(c.ShapeId) && shapes != null)
            {
                var recipe = shapes.Find(c.ShapeId);
                if (recipe != null)
                {
                    EvaluateRecipe(bp, recipe, c);
                    return bp;
                }
            }

            // 2. Builtin Parametric Shapes (tổng hợp toàn bộ khối 3D chuẩn hóa tại tâm (0,0,0) trục X = Axis, Z = Up)
            BuildBuiltinComponent(bp, c);
            return bp;
        }

        private static void EvaluateRecipe(ComponentBlueprint bp, ShapeRecipe recipe, ComponentItem c)
        {
            var values = ShapeLibrary.BindParams(recipe, c.Dn, c.Od, c.Length, c.Dims);
            foreach (var p in recipe.Primitives)
            {
                var op = string.Equals(p.Op, "subtract", StringComparison.OrdinalIgnoreCase)
                    ? LocalSolidOp.Subtract
                    : LocalSolidOp.Unite;
                var axis = p.Axis?.ToLowerInvariant() switch
                {
                    "y" => Vector3.UnitY,
                    "z" => Vector3.UnitZ,
                    _ => Vector3.UnitX,
                };
                var center = p.Center != null && p.Center.Count >= 3
                    ? new Point3(p.Center[0].Evaluate(values), p.Center[1].Evaluate(values), p.Center[2].Evaluate(values))
                    : Point3.Origin;

                switch (p.Shape.ToLowerInvariant())
                {
                    case "box":
                    {
                        var sx = p.Size != null && p.Size.Count >= 1 ? Math.Max(1.0, p.Size[0].Evaluate(values)) : Math.Max(c.Length, 10.0);
                        var sy = p.Size != null && p.Size.Count >= 2 ? Math.Max(1.0, p.Size[1].Evaluate(values)) : Math.Max(c.Od, 10.0);
                        var sz = p.Size != null && p.Size.Count >= 3 ? Math.Max(1.0, p.Size[2].Evaluate(values)) : Math.Max(c.Od, 10.0);
                        bp.Primitives.Add(Box(center, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, sx, sy, sz, op));
                        break;
                    }
                    case "sphere":
                    {
                        var r = Math.Max(0.5, (p.Diameter.IsEmpty ? c.Od : p.Diameter.Evaluate(values)) / 2.0);
                        bp.Primitives.Add(new LocalSolidPrimitive { Kind = LocalSolidKind.Sphere, Op = op, Center = center, Radius = r });
                        break;
                    }
                    case "cone":
                    {
                        var rBase = Math.Max(0.5, (p.Diameter.IsEmpty ? c.Od : p.Diameter.Evaluate(values)) / 2.0);
                        var rTop = Math.Max(0.0, p.TopDiameter.IsEmpty ? 0.0 : p.TopDiameter.Evaluate(values) / 2.0);
                        var len = Math.Max(1.0, p.Length.IsEmpty ? c.Length : p.Length.Evaluate(values));
                        bp.Primitives.Add(new LocalSolidPrimitive { Kind = LocalSolidKind.Frustum, Op = op, Center = center, Axis = axis, Radius = rBase, Radius2 = rTop, Length = len });
                        break;
                    }
                    case "ring":
                    {
                        var rOut = Math.Max(1.0, (p.Diameter.IsEmpty ? c.Od * 1.5 : p.Diameter.Evaluate(values)) / 2.0);
                        var tubeD = p.TubeDiameter.IsEmpty ? Math.Max(4.0, rOut * 0.15) : p.TubeDiameter.Evaluate(values);
                        var rIn = Math.Max(0.5, rOut - tubeD);
                        var len = Math.Max(1.0, p.Length.IsEmpty ? tubeD : p.Length.Evaluate(values));
                        bp.Primitives.Add(Ring(center, axis, rOut, rIn, len, op));
                        break;
                    }
                    default:
                    {
                        var r = Math.Max(0.5, (p.Diameter.IsEmpty ? c.Od : p.Diameter.Evaluate(values)) / 2.0);
                        var len = Math.Max(1.0, p.Length.IsEmpty ? c.Length : p.Length.Evaluate(values));
                        bp.Primitives.Add(Cylinder(center, axis, r, len, op));
                        break;
                    }
                }
            }
        }

        private static Point3 Pt(Vector3 v) => Point3.Origin + v;

        private static void BuildBuiltinComponent(ComponentBlueprint bp, ComponentItem c)
        {
            double Dim(string key, double fallback) => c.Dims.TryGetValue(key, out var v) && v > 0 ? v : fallback;
            var length = Math.Max(c.Length, 1.0);
            var pipeR = Math.Max(c.Od / 2.0, 0.5);
            var xAxis = Vector3.UnitX;
            var yAxis = Vector3.UnitY;
            var zAxis = Vector3.UnitZ;

            var isTubeValve = c.Type == "tube_ball_valve"
                || (c.Type != "valve_relief" && (c.Type.StartsWith("valve", StringComparison.Ordinal) || c.Type == "valve")
                    && (c.Subtype == "compression" || ComponentDims.IsTubing(c.LineTag)));

            if (isTubeValve)
            {
                BuildTubeBallValve(bp, c, length, pipeR, Dim);
                return;
            }

            switch (c.Type)
            {
                case "flange":
                case "flange_blind":
                    BuildFlange(bp, c, length, pipeR, Dim);
                    break;

                case "spectacle_blind":
                {
                    var d = Dim("D", pipeR * 2 * 1.8);
                    var t = Math.Max(length, 12.0);
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, d / 2.0, t));
                    var earLen = d * 0.45;
                    var earW = d * 0.25;
                    bp.Primitives.Add(Box(Pt(zAxis * (d / 2.0 + earLen / 2.0)), xAxis, yAxis, zAxis, t, earW, earLen));
                    if (c.Subtype != "blind")
                    {
                        bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, pipeR, t * 1.5, LocalSolidOp.Subtract));
                    }
                    break;
                }

                case "strainer":
                {
                    var d = Dim("D", pipeR * 2 * 1.8);
                    var flgT = Math.Min(Dim("T", pipeR * 0.2), length / 4.0);
                    var bodyR = pipeR * 1.25;
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyR, Math.Max(length - 2 * flgT, 1.0)));
                    bp.Primitives.Add(Cylinder(Pt(-xAxis * ((length - flgT) / 2.0)), xAxis, d / 2.0, flgT));
                    bp.Primitives.Add(Cylinder(Pt(xAxis * ((length - flgT) / 2.0)), xAxis, d / 2.0, flgT));
                    var yDir = new Vector3(0.7071, 0, 0.7071).Normalized();
                    var basketLen = pipeR * 2.2;
                    var basketR = bodyR * 0.9;
                    bp.Primitives.Add(Cylinder(Pt(yDir * (bodyR * 0.5 + basketLen / 2.0)), yDir, basketR, basketLen));
                    bp.Primitives.Add(Cylinder(Pt(yDir * (bodyR * 0.5 + basketLen + 6.0)), yDir, basketR * 1.2, 12.0));
                    break;
                }

                case "union":
                {
                    var nutOd = Dim("NUT_OD", pipeR * 2 * 1.5);
                    var nutLen = Math.Max(length * 0.45, 15.0);
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, nutOd / 2.0, nutLen));
                    var collarR = pipeR * 1.2;
                    var collarLen = Math.Max((length - nutLen) / 2.0, 8.0);
                    bp.Primitives.Add(Cylinder(Pt(-xAxis * (nutLen / 2.0 + collarLen / 2.0)), xAxis, collarR, collarLen));
                    bp.Primitives.Add(Cylinder(Pt(xAxis * (nutLen / 2.0 + collarLen / 2.0)), xAxis, collarR, collarLen));
                    break;
                }

                case "expansion_joint":
                {
                    var d = Dim("D", pipeR * 2 * 1.6);
                    var flgT = 12.0;
                    var bellowsOd = Dim("BELLOWS_OD", pipeR * 2 * 1.35);
                    bp.Primitives.Add(Cylinder(Pt(-xAxis * ((length - flgT) / 2.0)), xAxis, d / 2.0, flgT));
                    bp.Primitives.Add(Cylinder(Pt(xAxis * ((length - flgT) / 2.0)), xAxis, d / 2.0, flgT));
                    var sleeveLen = Math.Max(length - 2 * flgT, 1.0);
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, pipeR * 1.05, sleeveLen));
                    var numRings = Math.Max(3, (int)Math.Round(sleeveLen / 15.0));
                    var step = sleeveLen / (numRings + 1);
                    for (var i = 1; i <= numRings; i++)
                    {
                        var rCenter = Pt(-xAxis * (sleeveLen / 2.0) + xAxis * (i * step));
                        bp.Primitives.Add(Cylinder(rCenter, xAxis, bellowsOd / 2.0, 5.0));
                    }
                    break;
                }

                case "valve_butterfly":
                    BuildButterflyValve(bp, c, length, pipeR, Dim);
                    break;

                case "plug":
                case "tube_plug":
                {
                    var plugOd = Dim("BODY_OD", Math.Max(c.Od * 1.35, 16.0));
                    var plugLen = Math.Max(length, 16.0);
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, plugOd / 2.0, plugLen));
                    break;
                }

                case "cap":
                {
                    var capLen = Math.Max(length, pipeR * 0.8);
                    var straightLen = capLen * 0.4;
                    bp.Primitives.Add(Cylinder(Pt(-xAxis * (capLen / 2.0 - straightLen / 2.0)), xAxis, pipeR, straightLen));
                    bp.Primitives.Add(new LocalSolidPrimitive
                    {
                        Kind = LocalSolidKind.Sphere,
                        Center = Pt(-xAxis * (capLen / 2.0 - straightLen)),
                        Radius = pipeR,
                    });
                    break;
                }

                case "bulkhead_union":
                {
                    var nutOd = Dim("NUT_OD", Math.Max(c.Od * 1.8, 22.0));
                    var bodyLen = Math.Max(length, 28.0);
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, pipeR * 1.25, bodyLen));
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, nutOd / 2.0, 7.0));
                    break;
                }

                case "reducer":
                case "reducer_concentric":
                {
                    var rNear = Math.Max(Dim("ODNEAR", c.Od) / 2.0, 0.5);
                    var rFar = Math.Max(Dim("ODFAR", c.Od * 0.7) / 2.0, 0.5);
                    bp.Primitives.Add(new LocalSolidPrimitive
                    {
                        Kind = LocalSolidKind.Frustum,
                        Center = Point3.Origin,
                        Axis = xAxis,
                        Radius = rNear,
                        Radius2 = rFar,
                        Length = length,
                    });
                    break;
                }

                case "reducer_eccentric":
                {
                    var rNear = Math.Max(Dim("ODNEAR", c.Od) / 2.0, 0.5);
                    var rFar = Math.Max(Dim("ODFAR", c.Od * 0.7) / 2.0, 0.5);
                    var offsetDist = Dim("OFFSET", Math.Abs(rNear - rFar));
                    if (offsetDist <= 0) offsetDist = Math.Abs(rNear - rFar);
                    var pNear = Pt(-xAxis * (length * 0.5));
                    var pFar = Pt(xAxis * (length * 0.5));
                    if (rNear > rFar) pFar = new Point3(pFar.X, pFar.Y, pFar.Z + offsetDist);
                    else if (rFar > rNear) pNear = new Point3(pNear.X, pNear.Y, pNear.Z + offsetDist);

                    bp.Primitives.Add(new LocalSolidPrimitive
                    {
                        Kind = LocalSolidKind.EccentricLoft,
                        Center = Point3.Origin,
                        Axis = xAxis,
                        PointNear = new Point3(pNear.X, pNear.Y, pNear.Z),
                        PointFar = new Point3(pFar.X, pFar.Y, pFar.Z),
                        Radius = rNear,
                        Radius2 = rFar,
                        Length = length,
                    });
                    break;
                }

                case "olet":
                {
                    var bossR = Dim("BOSSOD", Math.Max(c.Od * 0.3, 30.0)) / 2.0;
                    var bossLen = Dim("BOSSLEN", Math.Max(20.0, c.Dn * 0.5));
                    var runR = Dim("RUNOD", c.Od) / 2.0;
                    var sink = Math.Min(bossR * 0.6, runR * 0.5);
                    var total = bossLen + sink;
                    bp.Primitives.Add(Cylinder(Pt(zAxis * (runR - sink + total / 2.0)), zAxis, bossR, total));
                    break;
                }

                case "nipple":
                {
                    var bodyR = Dim("BODY_OD", pipeR * 2.0) / 2.0;
                    bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyR, length));
                    break;
                }

                case "instrument":
                case "instrument_gauge":
                    BuildInstrument(bp, c, length, pipeR, Dim);
                    break;

                case "valve_relief":
                {
                    var bodyR = Dim("BODY_OD", pipeR * 2.0 * 1.45) / 2.0;
                    var stemH = Dim("STEM_H", pipeR * 2.0 * 2.2);
                    if (c.Subtype == "angle" && c.BranchDirection.HasValue)
                    {
                        var leg = Dim("LEG", Math.Max(length / 2.0, bodyR * 1.8));
                        var outR = Dim("OD_OUT", pipeR * 2.0) / 2.0;
                        var outBodyR = Math.Max(bodyR, outR * 1.45);
                        bp.Primitives.Add(Cylinder(Pt(-xAxis * (leg / 2.0)), xAxis, bodyR, leg));
                        bp.Primitives.Add(Cylinder(Pt(zAxis * (leg / 2.0)), zAxis, outBodyR, leg));
                        bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyR * 1.15, bodyR * 2.0));
                        var bonnetR = Math.Max(bodyR, outBodyR) * 0.65;
                        bp.Primitives.Add(Cylinder(Pt(xAxis * (bodyR + stemH / 2.0)), xAxis, bonnetR, stemH));
                    }
                    else
                    {
                        bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyR, length));
                        bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.8 + stemH / 2.0)), zAxis, bodyR * 0.65, stemH));
                    }
                    break;
                }

                default:
                    if (c.Subtype == "threaded" || c.Subtype == "socket_weld")
                    {
                        BuildCompactValve(bp, c, length, pipeR, Dim);
                    }
                    else
                    {
                        BuildFlangedValve(bp, c, length, pipeR, Dim);
                    }
                    break;
            }
        }

        private static void BuildFlange(ComponentBlueprint bp, ComponentItem c, double length, double pipeR, Func<string, double, double> dim)
        {
            var xAxis = Vector3.UnitX;
            var d = dim("D", Math.Max(c.Od * 1.8, 45.0));
            var t = Math.Min(dim("T", Math.Max(12.0, c.Od * 0.09)), length);
            var face = Pt(xAxis * (length / 2.0));
            bp.Primitives.Add(Cylinder(face - xAxis * (t / 2.0), xAxis, d / 2.0, t));

            // Mặt nâng RF nhô 2 mm
            var rf = dim("RF", d * 0.78);
            bp.Primitives.Add(Cylinder(face + xAxis * 1.0, xAxis, rf / 2.0, 2.0));

            // Lỗ bu lông
            var bc = dim("C", d * 0.85);
            var n = (int)Math.Round(dim("N", 8));
            var hole = dim("HOLE", d * 0.06);
            if (n > 0 && n <= 48 && hole > 0)
            {
                var discCenter = face - xAxis * (t / 2.0);
                var offset = Math.PI / n;
                for (var i = 0; i < n; i++)
                {
                    var ang = offset + 2.0 * Math.PI * i / n;
                    var p = new Point3(discCenter.X, bc / 2.0 * Math.Cos(ang), bc / 2.0 * Math.Sin(ang));
                    bp.Primitives.Add(Cylinder(p, xAxis, hole / 2.0, t * 1.5, LocalSolidOp.Subtract));
                }
            }

            // Cổ mặt bích SO / WN
            if (c.Subtype != "blind" && length > t + 0.01)
            {
                var hubOd = dim("HUBOD", c.Od * 1.2);
                var hubLen = length - t;
                bp.Primitives.Add(new LocalSolidPrimitive
                {
                    Kind = LocalSolidKind.Frustum,
                    Center = face - xAxis * (t + hubLen / 2.0),
                    Axis = -xAxis,
                    Radius = hubOd / 2.0,
                    Radius2 = Math.Max(pipeR * 1.02, hubOd / 2.0 * 0.85),
                    Length = hubLen,
                });
            }

            if (c.Subtype != "blind")
            {
                bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, pipeR, length * 1.5 + 20.0, LocalSolidOp.Subtract));
            }
        }

        private static void BuildButterflyValve(ComponentBlueprint bp, ComponentItem c, double length, double pipeR, Func<string, double, double> dim)
        {
            var xAxis = Vector3.UnitX;
            var yAxis = Vector3.UnitY;
            var zAxis = Vector3.UnitZ;
            var d = dim("D", pipeR * 2.0 * 1.6);
            var bodyD = Math.Max(dim("C", d * 0.88) - dim("HOLE", d * 0.06) - 4.0, pipeR * 2.2);
            bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyD / 2.0, length));

            var neckR = Math.Max(pipeR * 0.18, 12.0);
            var neckLen = Math.Max(pipeR * 0.9, 25.0);
            bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyD / 2.0 * 0.8 + neckLen / 2.0)), zAxis, neckR, neckLen));

            var opMode = c.Operator?.ToLowerInvariant();
            if (opMode == "lever")
            {
                var handleLen = Math.Max(pipeR * 2.5, d * 0.95);
                var handleW = Math.Max(pipeR * 0.3, 12.0);
                var handleT = Math.Max(pipeR * 0.14, 5.0);
                bp.Primitives.Add(Box(Pt(zAxis * (bodyD / 2.0 * 0.8 + neckLen + handleT / 2.0) + xAxis * (handleLen * 0.35)), xAxis, yAxis, zAxis, handleLen, handleW, handleT));
                return;
            }

            var boxL = Math.Max(pipeR * 0.9, 60.0);
            var boxW = boxL * 0.6;
            var boxH = boxL * 0.55;
            var boxCenter = Pt(zAxis * (bodyD / 2.0 * 0.8 + neckLen + boxH / 2.0));
            bp.Primitives.Add(Box(boxCenter, xAxis, yAxis, zAxis, boxL, boxW, boxH));

            var wheelD = Math.Max(pipeR * 1.6, 150.0);
            var wheelT = Math.Max(wheelD * 0.05, 6.0);
            var wheelAxisLen = boxW / 2.0 + 25.0;
            bp.Primitives.Add(Cylinder(boxCenter + yAxis * (wheelAxisLen / 2.0), yAxis, neckR * 0.5, wheelAxisLen));
            bp.Primitives.Add(Ring(boxCenter + yAxis * wheelAxisLen, yAxis, wheelD / 2.0, wheelD / 2.0 - wheelT * 1.5, wheelT));
        }

        private static void BuildTubeBallValve(ComponentBlueprint bp, ComponentItem c, double length, double pipeR, Func<string, double, double> dim)
        {
            var xAxis = Vector3.UnitX;
            var yAxis = Vector3.UnitY;
            var zAxis = Vector3.UnitZ;
            var bodyOd = dim("BODY_OD", pipeR * 2.0 * 1.45);
            var nutOd = dim("NUT_OD", pipeR * 2.0 * 1.25);
            var stemH = dim("STEM_H", Math.Max(bodyOd * 1.05, 10.0));
            var handleLen = dim("HANDLE_LEN", Math.Max(22.0, bodyOd * 2.1));
            var nutLen = Math.Min(length * 0.22, Math.Max(pipeR * 1.2, 4.0));
            var bodyLen = Math.Max(length - 2.0 * nutLen, length * 0.45);

            bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyOd / 2.0, bodyLen));
            var nutOffset = (bodyLen + nutLen) / 2.0;
            bp.Primitives.Add(Cylinder(Pt(-xAxis * nutOffset), xAxis, nutOd / 2.0, nutLen));
            bp.Primitives.Add(Cylinder(Pt(xAxis * nutOffset), xAxis, nutOd / 2.0, nutLen));

            var stemR = Math.Max(pipeR * 0.38, 2.5);
            bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyOd / 2.0 + stemH / 2.0)), zAxis, stemR, stemH));

            var leverT = Math.Max(pipeR * 0.22, 2.0);
            var leverW = Math.Max(pipeR * 0.9, 6.0);
            bp.Primitives.Add(Box(Pt(zAxis * (bodyOd / 2.0 + stemH + leverT / 2.0) + xAxis * (handleLen * 0.35)), xAxis, yAxis, zAxis, handleLen, leverW, leverT));
        }

        private static void BuildCompactValve(ComponentBlueprint bp, ComponentItem c, double length, double pipeR, Func<string, double, double> dim)
        {
            var xAxis = Vector3.UnitX;
            var yAxis = Vector3.UnitY;
            var zAxis = Vector3.UnitZ;
            var bodyOd = dim("BODY_OD", pipeR * 2.0 * 1.45);
            var bodyR = bodyOd / 2.0;
            var collarR = dim("NUT_OD", pipeR * 2.0 * 1.22) / 2.0;
            var collarLen = Math.Min(length * 0.2, Math.Max(pipeR * 0.9, 6.0));
            var midLen = Math.Max(length - 2.0 * collarLen, length * 0.5);

            if (c.Type == "valve_globe")
            {
                bp.Primitives.Add(new LocalSolidPrimitive { Kind = LocalSolidKind.Sphere, Center = Point3.Origin, Radius = Math.Min(bodyR * 1.15, midLen / 2.0) });
                bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, pipeR * 1.15, midLen));
            }
            else
            {
                bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyR, midLen));
            }

            var collarOffset = (midLen + collarLen) / 2.0;
            bp.Primitives.Add(Cylinder(Pt(-xAxis * collarOffset), xAxis, collarR, collarLen));
            bp.Primitives.Add(Cylinder(Pt(xAxis * collarOffset), xAxis, collarR, collarLen));

            if (c.Type == "valve_check")
            {
                var coverH = bodyR * 0.4;
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.65 + coverH / 2.0)), zAxis, bodyR * 0.78, coverH));
            }
            else if (c.Type == "valve_ball")
            {
                var stemH = bodyR * 0.85;
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.65 + stemH / 2.0)), zAxis, Math.Max(pipeR * 0.25, 3.0), stemH));
                var handleLen = Math.Max(pipeR * 2.8, bodyOd * 1.6);
                var handleT = Math.Max(pipeR * 0.2, 2.5);
                var handleW = Math.Max(pipeR * 0.5, 6.0);
                bp.Primitives.Add(Box(Pt(zAxis * (bodyR * 0.65 + stemH + handleT / 2.0) + xAxis * (handleLen * 0.35)), xAxis, yAxis, zAxis, handleLen, handleW, handleT));
            }
            else
            {
                var bonnetLen = bodyR * 1.1;
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.65 + bonnetLen / 2.0)), zAxis, bodyR * 0.68, bonnetLen));
                var stemLen = bodyR * 1.4;
                var stemTop = Pt(zAxis * (bodyR * 0.65 + bonnetLen + stemLen));
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.65 + bonnetLen + stemLen / 2.0)), zAxis, Math.Max(pipeR * 0.2, 3.0), stemLen));
                var wheelD = Math.Max(bodyR * 2.4, pipeR * 3.2);
                var wheelT = Math.Max(wheelD * 0.06, 3.0);
                bp.Primitives.Add(Ring(stemTop, zAxis, wheelD / 2.0, wheelD / 2.0 - wheelT * 1.5, wheelT));
                bp.Primitives.Add(Box(stemTop, xAxis, yAxis, zAxis, wheelD * 0.92, wheelT, wheelT * 0.8));
                bp.Primitives.Add(Box(stemTop, xAxis, yAxis, zAxis, wheelT, wheelD * 0.92, wheelT * 0.8));
            }
        }

        private static void BuildFlangedValve(ComponentBlueprint bp, ComponentItem c, double length, double pipeR, Func<string, double, double> dim)
        {
            var xAxis = Vector3.UnitX;
            var yAxis = Vector3.UnitY;
            var zAxis = Vector3.UnitZ;
            var d = dim("D", pipeR * 2.0 * 1.8);
            var t = Math.Min(dim("T", pipeR * 0.2), length / 3.0);
            var bodyR = pipeR * (c.Type == "valve_globe" || c.Type == "valve_check" ? 1.35 : 1.2);

            if (c.Type == "valve_globe")
            {
                bp.Primitives.Add(new LocalSolidPrimitive { Kind = LocalSolidKind.Sphere, Center = Point3.Origin, Radius = Math.Min(bodyR * 1.25, Math.Max(1.0, length / 2.0 - t)) });
                bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, pipeR * 1.1, Math.Max(length - 2.0 * t, 1.0)));
            }
            else
            {
                bp.Primitives.Add(Cylinder(Point3.Origin, xAxis, bodyR, Math.Max(length - 2.0 * t, 1.0)));
            }

            bp.Primitives.Add(Cylinder(Pt(-xAxis * ((length - t) / 2.0)), xAxis, d / 2.0, t));
            bp.Primitives.Add(Cylinder(Pt(xAxis * ((length - t) / 2.0)), xAxis, d / 2.0, t));

            if (c.Type == "valve_check")
            {
                var coverH = bodyR * 0.4;
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.6 + coverH / 2.0)), zAxis, bodyR * 0.8, coverH));
            }
            else if (c.Type == "valve_ball")
            {
                var stemH = bodyR * 0.8;
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.6 + stemH / 2.0)), zAxis, Math.Max(pipeR * 0.25, 4.0), stemH));
                var handleLen = Math.Max(pipeR * 2.5, d * 0.9);
                var handleT = Math.Max(pipeR * 0.12, 3.5);
                var handleW = Math.Max(pipeR * 0.35, 10.0);
                bp.Primitives.Add(Box(Pt(zAxis * (bodyR * 0.6 + stemH + handleT / 2.0) + xAxis * (handleLen * 0.35)), xAxis, yAxis, zAxis, handleLen, handleW, handleT));
            }
            else
            {
                var bonnetLen = bodyR * 1.2;
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.6 + bonnetLen / 2.0)), zAxis, bodyR * 0.7, bonnetLen));
                var stemLen = bodyR * 1.5;
                var stemTop = Pt(zAxis * (bodyR * 0.6 + bonnetLen + stemLen));
                bp.Primitives.Add(Cylinder(Pt(zAxis * (bodyR * 0.6 + bonnetLen + stemLen / 2.0)), zAxis, Math.Max(bodyR * 0.12, 4.0), stemLen));
                var wheelD = Math.Max(bodyR * 2.4, d * 0.85);
                var wheelT = Math.Max(wheelD * 0.05, 4.5);
                bp.Primitives.Add(Ring(stemTop, zAxis, wheelD / 2.0, wheelD / 2.0 - wheelT * 1.5, wheelT));
                bp.Primitives.Add(Box(stemTop, xAxis, yAxis, zAxis, wheelD * 0.95, wheelT, wheelT * 0.8));
                bp.Primitives.Add(Box(stemTop, xAxis, yAxis, zAxis, wheelT, wheelD * 0.95, wheelT * 0.8));
            }
        }

        private static void BuildInstrument(ComponentBlueprint bp, ComponentItem c, double length, double pipeR, Func<string, double, double> dim)
        {
            var xAxis = Vector3.UnitX;
            var yAxis = Vector3.UnitY;
            var zAxis = Vector3.UnitZ;
            var stemDir = zAxis;
            var faceDir = yAxis;

            var adapterR = Math.Max(pipeR * 1.12, 4.5);
            var adapterLen = c.OverlapsPipe ? Math.Min(length, 20.0) : Math.Max(length * 0.5 + adapterR, 16.0);
            var adapterStart = c.OverlapsPipe ? Point3.Origin : Pt(-xAxis * (length / 2.0));
            var adapterAxis = c.OverlapsPipe ? stemDir : xAxis;
            bp.Primitives.Add(Cylinder(adapterStart + adapterAxis * (adapterLen / 2.0), adapterAxis, adapterR, adapterLen));

            var hexR = dim("HEX_OD", Math.Max(c.Od * 1.4, 14.0)) / 2.0;
            var flatW = hexR * 1.73205;
            var boxW = flatW / 1.73205;
            var nutLen = Math.Min(adapterLen * 0.45, 9.0);
            var nutCenter = c.OverlapsPipe ? Pt(stemDir * (adapterR * 1.2)) : Pt(-xAxis * (length * 0.15));
            var nutU = c.OverlapsPipe ? xAxis : yAxis;
            var nutV = adapterAxis.Cross(nutU).Normalized();
            for (var i = 0; i < 3; i++)
            {
                var ang = i * Math.PI / 3.0;
                var bx = nutU * Math.Cos(ang) + nutV * Math.Sin(ang);
                var by = adapterAxis.Cross(bx).Normalized();
                bp.Primitives.Add(Box(nutCenter, bx, by, adapterAxis, flatW, boxW, nutLen));
            }

            var stemH = dim("STEM_H", Math.Max(28.0, c.Od * 1.8));
            var stemR = dim("STEM_OD", Math.Max(8.0, c.Od * 0.7)) / 2.0;
            var stemBase = c.OverlapsPipe ? Pt(stemDir * (dim("RUNOD", c.Od) / 2.0 * 0.85)) : Point3.Origin;
            bp.Primitives.Add(Cylinder(stemBase + stemDir * (stemH / 2.0), stemDir, stemR, stemH));

            var dialR = dim("DIAL_D", 50.0) / 2.0;
            var dialT = dim("DIAL_T", 16.0);
            var dialCenter = stemBase + stemDir * (stemH + dialR * 0.85);
            bp.Primitives.Add(Cylinder(dialCenter, faceDir, dialR, dialT));
            bp.Primitives.Add(Ring(dialCenter + faceDir * (dialT * 0.45), faceDir, dialR * 1.06, dialR * 0.86, dialT * 0.22));
        }

        public static string BuildComponentBlockKey(ComponentItem c)
        {
            var dnPart = c.Dims.TryGetValue("DN_NEAR", out var dnNear) && c.Dims.TryGetValue("DN_FAR", out var dnFar)
                ? $"DN{(int)dnNear}x{(int)dnFar}"
                : (c.Dims.TryGetValue("DN_OUT", out var dnOut) && (int)dnOut != c.Dn ? $"DN{c.Dn}x{(int)dnOut}" : $"DN{c.Dn}");
            var parts = new List<string>
            {
                "PA_3D",
                c.Type,
                c.Subtype,
                c.CatalogStandard,
                c.Rating,
                c.EndConnection,
                c.Operator,
                dnPart,
                $"L{c.Length.ToString("0.#", CultureInfo.InvariantCulture)}",
            };
            if (!string.IsNullOrWhiteSpace(c.PartNumber)) parts.Add(c.PartNumber!);
            return SanitizeKey(string.Join("_", parts.Where(s => !string.IsNullOrWhiteSpace(s))));
        }

        public static (Vector3 X, Vector3 Y, Vector3 Z) OrthonormalFrame(Vector3 axis, Vector3? upHint)
        {
            var wx = axis.Length > 1e-6 ? axis.Normalized() : Vector3.UnitX;
            var helper = upHint.HasValue && upHint.Value.Length > 1e-6
                ? upHint.Value.Normalized()
                : (Math.Abs(wx.Z) < 0.9 ? Vector3.UnitZ : Vector3.UnitX);
            var wy = helper.Cross(wx);
            if (wy.Length < 1e-6)
            {
                helper = Math.Abs(wx.X) < 0.9 ? Vector3.UnitX : Vector3.UnitY;
                wy = helper.Cross(wx);
            }
            wy = wy.Normalized();
            var wz = wx.Cross(wy).Normalized();
            return (wx, wy, wz);
        }

        public static string SanitizeKey(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "PA_3D_BLOCK";
            var chars = new List<char>(raw.Length);
            var lastUnderscore = false;
            foreach (var ch in raw.Trim().ToUpperInvariant())
            {
                var ok = (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9');
                if (ok)
                {
                    chars.Add(ch);
                    lastUnderscore = false;
                }
                else if (!lastUnderscore)
                {
                    chars.Add('_');
                    lastUnderscore = true;
                }
            }
            var s = new string(chars.ToArray()).Trim('_');
            if (s.Length == 0) return "PA_3D_BLOCK";
            if (s.Length > 120)
            {
                unchecked
                {
                    uint h = 2166136261;
                    foreach (var ch in s) h = (h ^ ch) * 16777619;
                    s = s.Substring(0, 108) + "_" + h.ToString("X8", CultureInfo.InvariantCulture);
                }
            }
            return s;
        }

        private static LocalSolidPrimitive Cylinder(Point3 center, Vector3 axis, double r, double len, LocalSolidOp op = LocalSolidOp.Unite) =>
            new LocalSolidPrimitive
            {
                Kind = LocalSolidKind.Cylinder,
                Op = op,
                Center = center,
                Axis = axis.Length > 1e-6 ? axis.Normalized() : Vector3.UnitX,
                Radius = Math.Max(r, 0.25),
                Length = Math.Max(len, 0.01),
            };

        private static LocalSolidPrimitive Ring(Point3 center, Vector3 axis, double rOuter, double rInner, double thickness, LocalSolidOp op = LocalSolidOp.Unite) =>
            new LocalSolidPrimitive
            {
                Kind = LocalSolidKind.Ring,
                Op = op,
                Center = center,
                Axis = axis.Length > 1e-6 ? axis.Normalized() : Vector3.UnitX,
                Radius = Math.Max(rOuter, 0.5),
                Radius2 = Math.Max(rInner, 0.0),
                Length = Math.Max(thickness, 0.5),
            };

        private static LocalSolidPrimitive Box(Point3 center, Vector3 x, Vector3 y, Vector3 z, double lx, double ly, double lz, LocalSolidOp op = LocalSolidOp.Unite) =>
            new LocalSolidPrimitive
            {
                Kind = LocalSolidKind.Box,
                Op = op,
                Center = center,
                XAxis = x,
                YAxis = y,
                ZAxis = z,
                Size = new Vector3(Math.Max(lx, 0.01), Math.Max(ly, 0.01), Math.Max(lz, 0.01)),
            };
    }
}
