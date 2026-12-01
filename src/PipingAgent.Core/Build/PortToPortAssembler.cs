using System;
using System.Collections.Generic;
using System.Linq;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;

namespace PipingAgent.Core.Build
{
    /// <summary>
    /// Kiến trúc Lắp ráp Cổng nối Cổng (Port-to-Port Assembly Architecture), ADR-0035:
    /// Triệt tiêu hoàn toàn khe hở bằng cách căn chỉnh đoạn ống theo đúng tọa độ mặt cổng của các cấu kiện lân cận.
    /// Nếu khoảng cách giữa 2 cổng <= snapTolerance (5mm): tự động snap dính mặt (0 ống).
    /// Nếu khoảng cách > snapTolerance: sinh ống spool điền kín tuyệt đối từ cổng A đến cổng B.
    /// </summary>
    public static class PortToPortAssembler
    {
        public const double DefaultSnapTolerance = 5.0; // mm

        public static void Assemble(BuildPlan plan, PipingModel model, double snapTolerance = DefaultSnapTolerance)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));

            // 1. Tính toán cổng cho toàn bộ phụ kiện và cấu kiện hiện có
            BuildPorts.Compute(plan);

            // 2. Thu thập các cổng của các cấu kiện cố định (không phải ống)
            var componentPorts = plan.Items
                .Where(i => !(i is PipeItem))
                .SelectMany(i => i.Ports.Select(p => (item: i, port: p)))
                .ToList();

            // 3. Căn chỉnh từng đoạn ống theo các cổng của phụ kiện lân cận
            var pipesToRemove = new List<PipeItem>();
            foreach (var pipe in plan.Pipes)
            {
                var origStart = pipe.Start;
                var origEnd = pipe.End;
                var dir = (origEnd - origStart);
                if (dir.Length <= 1e-4)
                {
                    pipesToRemove.Add(pipe);
                    continue;
                }
                var n = dir.Normalized();

                // Chỉ ghép cổng cùng trục với ống (dot > 0.85) và không vượt quá đầu kia để tránh đảo ngược ống qua phụ kiện ngắn.
                static double PerpDist(Point3 p, Point3 origin, Vector3 axis)
                {
                    var v = p - origin;
                    return (v - axis * v.Dot(axis)).Length;
                }

                var nearStart = componentPorts
                    .Where(cp => cp.port.At.DistanceTo(origStart) < 70.0)
                    .Where(cp => cp.port.Direction.Dot(n) > 0.85)
                    .Where(cp => PerpDist(cp.port.At, origStart, n) <= 25.0)
                    .Where(cp => (origEnd - cp.port.At).Dot(n) > -snapTolerance)
                    .OrderBy(cp => pipe.Dn > 0 && cp.port.Dn > 0 && cp.port.Dn == pipe.Dn ? 0 : 1)
                    .ThenBy(cp => cp.port.At.DistanceTo(origStart))
                    .FirstOrDefault();

                var nearEnd = componentPorts
                    .Where(cp => nearStart.item == null || !ReferenceEquals(cp.item, nearStart.item))
                    .Where(cp => cp.port.At.DistanceTo(origEnd) < 70.0)
                    .Where(cp => cp.port.Direction.Dot(-n) > 0.85)
                    .Where(cp => PerpDist(cp.port.At, origStart, n) <= 25.0)
                    .Where(cp => (cp.port.At - origStart).Dot(n) > -snapTolerance)
                    .OrderBy(cp => pipe.Dn > 0 && cp.port.Dn > 0 && cp.port.Dn == pipe.Dn ? 0 : 1)
                    .ThenBy(cp => cp.port.At.DistanceTo(origEnd))
                    .FirstOrDefault();

                if (nearStart.port != null && nearEnd.port != null && (nearEnd.port.At - nearStart.port.At).Dot(n) < -snapTolerance)
                {
                    if (nearStart.port.At.DistanceTo(origStart) <= nearEnd.port.At.DistanceTo(origEnd))
                        nearEnd = default;
                    else
                        nearStart = default;
                }

                if (nearStart.port != null)
                {
                    pipe.Start = nearStart.port.At;
                    if (pipe.Dn <= 0 && nearStart.port.Dn > 0) pipe.Dn = nearStart.port.Dn;
                    if (pipe.Od <= 0 && nearStart.port.Od > 0) pipe.Od = nearStart.port.Od;
                }

                if (nearEnd.port != null)
                {
                    pipe.End = nearEnd.port.At;
                    if (pipe.Dn <= 0 && nearEnd.port.Dn > 0) pipe.Dn = nearEnd.port.Dn;
                    if (pipe.Od <= 0 && nearEnd.port.Od > 0) pipe.Od = nearEnd.port.Od;
                }

                // Kiểm tra chiều dài sau khi snap vào cổng
                var newLen = (pipe.End - pipe.Start).Length;
                if (newLen <= snapTolerance)
                {
                    // Khoảng cách <= 5mm: dính cổng trực tiếp, loại bỏ ống rác (micro-spool)
                    pipesToRemove.Add(pipe);
                    if (nearStart.port != null && nearEnd.port != null)
                    {
                        var mid = new Point3(
                            (nearStart.port.At.X + nearEnd.port.At.X) * 0.5,
                            (nearStart.port.At.Y + nearEnd.port.At.Y) * 0.5,
                            (nearStart.port.At.Z + nearEnd.port.At.Z) * 0.5);
                        nearStart.port.At = mid;
                        nearEnd.port.At = mid;
                    }
                }
            }

            foreach (var p in pipesToRemove)
            {
                plan.Pipes.Remove(p);
            }

            // 4. Safety Net: Quét các cặp cổng phụ kiện đối diện thẳng hàng mà chưa có ống nối
            BuildPorts.Compute(plan);
            BuildPorts.Connect(plan, snapTolerance);

            // Tìm các cổng mở đối diện trên cùng trục (khoảng cách > snapTolerance nhưng < 600mm)
            var openPorts = plan.Items
                .Where(i => !(i is PipeItem))
                .SelectMany(i => i.Ports.Where(p => !p.Connected && p.Kind == "end").Select(p => (item: i, port: p)))
                .ToList();

            for (var i = 0; i < openPorts.Count; i++)
            {
                var (itemA, portA) = openPorts[i];
                if (portA.Connected) continue;

                for (var j = i + 1; j < openPorts.Count; j++)
                {
                    var (itemB, portB) = openPorts[j];
                    if (portB.Connected) continue;

                    var v = portB.At - portA.At;
                    var dist = v.Length;
                    if (dist <= 0.1 || dist > 600.0) continue;

                    var vDir = v.Normalized();
                    // Hai cổng phải đối diện và thẳng hàng chặt chẽ trên cùng một trục
                    if (portA.Direction.Dot(vDir) > 0.95 && portB.Direction.Dot(-vDir) > 0.95 && portA.Direction.Dot(-portB.Direction) > 0.95)
                    {
                        if (dist <= snapTolerance)
                        {
                            // Snap dính nhau
                            var mid = new Point3(
                                (portA.At.X + portB.At.X) * 0.5,
                                (portA.At.Y + portB.At.Y) * 0.5,
                                (portA.At.Z + portB.At.Z) * 0.5);
                            portA.At = mid;
                            portB.At = mid;
                            portA.MateIrId = itemB.IrId;
                            portA.MatePort = portB.Name;
                            portB.MateIrId = itemA.IrId;
                            portB.MatePort = portA.Name;
                        }
                        else
                        {
                            // Tạo đoạn ống spool điền kín khoảng cách
                            var dn = portA.Dn > 0 ? portA.Dn : (portB.Dn > 0 ? portB.Dn : itemA.Dn);
                            var od = portA.Od > 0 ? portA.Od : (portB.Od > 0 ? portB.Od : itemA.Od);
                            var lineTag = !string.IsNullOrEmpty(itemA.LineTag) ? itemA.LineTag : itemB.LineTag;

                            var spool = new PipeItem
                            {
                                IrId = $"spool-{itemA.IrId}-{itemB.IrId}",
                                LineTag = lineTag,
                                Dn = dn,
                                Od = od,
                                Layer = BuildPlan.LayerName("PA-{line}-{kind}", lineTag, "PIPE", dn),
                                Start = portA.At,
                                End = portB.At
                            };
                            plan.Pipes.Add(spool);

                            portA.MateIrId = spool.IrId;
                            portA.MatePort = "A";
                            portB.MateIrId = spool.IrId;
                            portB.MatePort = "B";
                        }
                    }
                }
            }

            // Tính toán lần cuối cổng và kết nối
            BuildPorts.Compute(plan);
            BuildPorts.Connect(plan, snapTolerance);
        }
    }
}
