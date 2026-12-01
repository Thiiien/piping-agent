using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class InspectGhe004Tests
    {
        private readonly ITestOutputHelper _output;

        public InspectGhe004Tests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Ghe_004()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-004-S6G3-N-Model.pdf");
            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            _output.WriteLine($"Entities count: {page.Entities.Count}, Width={page.Width}, Height={page.Height}");
            var lines = page.Entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2).ToList();
            var widths = lines.GroupBy(l => Math.Round(l.LineWidth ?? 0, 2)).OrderByDescending(g => g.Key);
            _output.WriteLine("=== LINE WIDTH DISTRIBUTION ===");
            foreach (var g in widths)
            {
                _output.WriteLine($"Width {g.Key}: {g.Count()} lines");
            }

            _output.WriteLine("\n=== ALL 27 THICK LINES (Width 17) ===");
            var thickLines = lines.Where(l => Math.Round(l.LineWidth ?? 0, 2) == 17).ToList();
            for (int i = 0; i < thickLines.Count; i++)
            {
                var l = thickLines[i];
                var p1 = l.Points![0].Plan;
                var p2 = l.Points[1].Plan;
                var mid = new Point2((p1.X + p2.X) / 2, (p1.Y + p2.Y) / 2);
                var nearby = page.Entities.Where(e => e.Kind == SourceKind.Text && e.Center.HasValue && e.Center.Value.Plan.DistanceTo(mid) < 50)
                    .Select(e => $"'{e.Text}'").Distinct();
                _output.WriteLine($"L[{i:02d}]: ({p1.X:F1},{p1.Y:F1}) -> ({p2.X:F1},{p2.Y:F1}), Len={p1.DistanceTo(p2):F1}, Angle={Math.Atan2(p2.Y - p1.Y, p2.X - p1.X)*180/Math.PI:F1} | Texts: {string.Join(", ", nearby)}");
            }

            var graph = new IsoGraph();
            var res = graph.Analyze(page.Entities, page.Width, page.Height);

            _output.WriteLine($"\n=== LINE TAG: {res.LineTag}, DN: {res.Dn} ===");
            _output.WriteLine($"Segments count: {res.Segments.Count}");
            for (int i = 0; i < res.Segments.Count; i++)
            {
                var s = res.Segments[i];
                _output.WriteLine($"Seg [{i}]: A=({s.A.X:F1},{s.A.Y:F1}) -> B=({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Dn={s.Dn}, Len={s.A.DistanceTo(s.B):F1}, Bridged={s.Bridged}, Note={s.Note}");
            }

            _output.WriteLine($"\n=== BOM ROWS ({res.Bom.Count}) ===");
            foreach (var b in res.Bom)
            {
                _output.WriteLine($"BOM #{b.Item}: Type={b.Type}, Desc={b.Description}, Size={b.Size}, Dn={b.Dn}");
            }

            _output.WriteLine($"\n=== CALLOUTS ({res.Callouts.Count}) ===");
            foreach (var c in res.Callouts)
            {
                _output.WriteLine($"Callout #{c.Item} at ({c.BoxAt.X:F1},{c.BoxAt.Y:F1})");
            }

            _output.WriteLine($"\n=== ANCHORS ({res.Anchors.Count}) ===");
            foreach (var a in res.Anchors)
            {
                _output.WriteLine($"Anchor E={a.E}, N={a.N}, EL={a.El} at Node={a.Node}");
            }

            _output.WriteLine($"\n=== TEXTS ({res.Texts.Count}) ===");
            foreach (var t in res.Texts.Where(t => t.Center.HasValue))
            {
                _output.WriteLine($"Text: '{t.Text}' at ({t.Center!.Value.Plan.X:F1},{t.Center.Value.Plan.Y:F1})");
            }

            var catalog = IsoPipelineTests.LoadCatalog();
            var pipeRes = IsoPipeline.Run(pdfFile, catalog);

            _output.WriteLine($"\n=== PIPELINE RUNS ({pipeRes.Model.Runs.Count}) ===");
            foreach (var r in pipeRes.Model.Runs)
            {
                _output.WriteLine($"Run {r.Id}: Dn={r.Dn}, Elev={r.Elevation.Raw}, EndElev={r.EndElevation}, Pts={r.PlanPoints.Count}");
                for (int i = 0; i < r.PlanPoints.Count; i++)
                {
                    _output.WriteLine($"  Pt [{i}]: ({r.PlanPoints[i].X:F1}, {r.PlanPoints[i].Y:F1})");
                }
            }

            _output.WriteLine($"\n=== PIPELINE COMPONENTS ({pipeRes.Model.Components.Count}) ===");
            foreach (var c in pipeRes.Model.Components)
            {
                _output.WriteLine($"Comp {c.Id}: Type={c.Type}, Dn={c.Dn}, Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1})");
            }

            var equipFile = IsoTestHelper.FindRepoFile("data", "equipment", "generic_box.json");
            var equipment = EquipmentFiles.LoadLayers(Path.GetDirectoryName(equipFile)!);
            var plan = BuildPlan.FromModel(pipeRes.Model, new BuildOptions());
            plan.AddExtras(pipeRes.Model, new BuildOptions(), equipment, 300, catalog, "ASME-B16.5");

            _output.WriteLine($"\n=== INSPECT POSITIONS FOR SEGMENTS ===");
            var testNodes = res.Segments.SelectMany(s => new[] { s.A, s.B }).Distinct().Take(8).ToList();
            foreach (var node in testNodes)
            {
                if (res.Positions.TryGetValue(node, out var p3))
                {
                    _output.WriteLine($"Node ({node.X:F1}, {node.Y:F1}) => 3D: ({p3.X:F1}, {p3.Y:F1}, {p3.Z:F1})");
                }
                else
                {
                    _output.WriteLine($"Node ({node.X:F1}, {node.Y:F1}) => NOT IN POSITIONS!");
                }
            }

            _output.WriteLine($"\n=== BUILD PLAN PIPES ({plan.Pipes.Count}) ===");
            for (int i = 0; i < plan.Pipes.Count; i++)
            {
                var p = plan.Pipes[i];
                _output.WriteLine($"Pipe [{i}] {p.IrId}: Dn={p.Dn}, Start=({p.Start.X:F1},{p.Start.Y:F1},{p.Start.Z:F1}) -> End=({p.End.X:F1},{p.End.Y:F1},{p.End.Z:F1}), Len={p.Start.DistanceTo(p.End):F1}");
            }

            _output.WriteLine($"\n=== BUILD PLAN ELBOWS ({plan.Elbows.Count}) ===");
            foreach (var e in plan.Elbows)
            {
                _output.WriteLine($"Elbow: Corner=({e.Corner.X:F1},{e.Corner.Y:F1},{e.Corner.Z:F1}), TangentA=({e.TangentA.X:F1},{e.TangentA.Y:F1},{e.TangentA.Z:F1}), TangentB=({e.TangentB.X:F1},{e.TangentB.Y:F1},{e.TangentB.Z:F1}), Radius={e.Radius:F1}, Angle={e.AngleDeg:F1}");
            }

            _output.WriteLine($"\n=== BUILD PLAN TEES ({plan.Tees.Count}) ===");
            foreach (var t in plan.Tees)
            {
                _output.WriteLine($"Tee: Center=({t.Center.X:F1},{t.Center.Y:F1},{t.Center.Z:F1}), RunAxis=({t.RunAxis.X:F2},{t.RunAxis.Y:F2},{t.RunAxis.Z:F2}), Branch=({t.BranchDirection.X:F2},{t.BranchDirection.Y:F2},{t.BranchDirection.Z:F2})");
            }

            _output.WriteLine($"\n=== BUILD PLAN COMPONENTS ({plan.Components.Count}) ===");
            foreach (var c in plan.Components)
            {
                _output.WriteLine($"Comp {c.IrId}: Type={c.Type}, Subtype={c.Subtype}, Dn={c.Dn}, Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}), Axis=({c.Axis.X:F2},{c.Axis.Y:F2},{c.Axis.Z:F2})");
            }

            _output.WriteLine($"\n=== BUILD PLAN EQUIPMENT ({plan.EquipmentItems.Count}) ===");
            foreach (var eq in plan.EquipmentItems)
            {
                _output.WriteLine($"Equipment {eq.IrId}: Tag={eq.Tag}, Type={eq.Type}, Origin=({eq.Origin.X:F1},{eq.Origin.Y:F1},{eq.Origin.Z:F1}), Primitives={eq.Primitives.Count}");
            }

            BuildPorts.Compute(plan);
            var conns = BuildPorts.Connect(plan);
            var allPorts = plan.Items.SelectMany(i => i.Ports).ToList();
            var openPorts = allPorts.Where(p => p.MatePort == null).ToList();
            _output.WriteLine($"\n=== PORTS: Total={allPorts.Count}, Connections={conns.Count}, Open={openPorts.Count} ===");
            foreach (var op in openPorts)
            {
                _output.WriteLine($"  Open Port '{op.Name}': At=({op.At.X:F1},{op.At.Y:F1},{op.At.Z:F1}), Dir=({op.Direction.X:F1},{op.Direction.Y:F1},{op.Direction.Z:F1})");
            }
        }
    }
}
