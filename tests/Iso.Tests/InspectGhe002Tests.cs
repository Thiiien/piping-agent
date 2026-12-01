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
    public class InspectGhe002Tests
    {
        private readonly ITestOutputHelper _output;

        public InspectGhe002Tests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Ghe_002_SH2()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
            Assert.True(File.Exists(pdfFile), "File must exist");

            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];

            _output.WriteLine($"Entities count: {page.Entities.Count}, Width={page.Width}, Height={page.Height}");

            var pTarget2 = new Point2(463.5, 260.8);
            var nearbyEntities2 = page.Entities.Where(e => (e.Points != null && e.Points.Any(pt => pt.Plan.DistanceTo(pTarget2) < 50))
                || (e.Center.HasValue && e.Center.Value.Plan.DistanceTo(pTarget2) < 50)).ToList();
            _output.WriteLine($"\n=== ENTITIES NEAR PSV (463.5, 260.8) ({nearbyEntities2.Count}) ===");
            foreach (var e in nearbyEntities2)
            {
                _output.WriteLine($"Entity: Kind={e.Kind}, LineWidth={e.LineWidth}, Text='{e.Text}', Layer='{e.Layer}', Points={string.Join(" ", e.Points?.Select(p => $"({p.Plan.X:F1},{p.Plan.Y:F1})") ?? Array.Empty<string>())}");
            }

            var graph = new IsoGraph();
            var res = graph.Analyze(page.Entities, page.Width, page.Height);

            _output.WriteLine($"\n=== LINE TAG: {res.LineTag}, DN: {res.Dn} ===");
            _output.WriteLine($"=== BOM ROWS ({res.Bom.Count}) ===");
            foreach (var b in res.Bom)
            {
                _output.WriteLine($"BOM #{b.Item}: Type={b.Type}, Desc={b.Description}, Size={b.Size}, Dn={b.Dn}");
            }

            _output.WriteLine($"\n=== CALLOUTS ({res.Callouts.Count}) ===");
            foreach (var c in res.Callouts)
            {
                _output.WriteLine($"Callout #{c.Item} at ({c.BoxAt.X:F1},{c.BoxAt.Y:F1}), Leader Target={c.Target.HasValue}");
            }

            _output.WriteLine($"\n=== ANCHORS ({res.Anchors.Count}) ===");
            foreach (var a in res.Anchors)
            {
                _output.WriteLine($"Anchor E={a.E}, N={a.N}, EL={a.El} at Node={a.Node}");
            }

            _output.WriteLine($"\n=== SEGMENTS ({res.Segments.Count}) ===");
            for (int i = 0; i < res.Segments.Count; i++)
            {
                var s = res.Segments[i];
                var dims = string.Join(",", s.Dimensions.Select(d => $"{d.Value}({d.By})"));
                _output.WriteLine($"Seg [{i}]: A=({s.A.X:F1},{s.A.Y:F1}) -> B=({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Dn={s.Dn}, PaperLen={s.PaperLength:F1}, Dims=[{dims}]");
            }

            _output.WriteLine($"\n=== POSITIONS ({res.Positions.Count}) ===");
            foreach (var kv in res.Positions)
            {
                _output.WriteLine($"2D=({kv.Key.X:F1},{kv.Key.Y:F1}) -> 3D=({kv.Value.X:F1},{kv.Value.Y:F1},{kv.Value.Z:F1})");
            }

            _output.WriteLine($"\n=== TERMINAL FITTINGS ({res.TerminalFittings.Count}) ===");
            foreach (var tf in res.TerminalFittings)
            {
                _output.WriteLine($"TerminalFitting: Type={tf.Type} at ({tf.Point.X:F1},{tf.Point.Y:F1})");
            }

            _output.WriteLine($"\n=== GRAPH POSITIONS ({res.Positions.Count}) ===");
            foreach (var kv in res.Positions)
            {
                _output.WriteLine($"Node 2D=({kv.Key.X:F1},{kv.Key.Y:F1}) -> 3D=({kv.Value.X:F1},{kv.Value.Y:F1},{kv.Value.Z:F1})");
            }

            var catalog = IsoPipelineTests.LoadCatalog();
            var pipeRes = IsoPipeline.Run(pdfFile, catalog);

            _output.WriteLine($"\n=== MODEL RUNS ({pipeRes.Model.Runs.Count}) ===");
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
            _output.WriteLine($"\n=== MODEL SEGMENTS ({pipeRes.Model.Segments.Count}) ===");
            foreach (var s in pipeRes.Model.Segments)
            {
                _output.WriteLine($"Seg {s.Id}: A={s.NodeA} -> B={s.NodeB}, Kind={s.Kind}, Dn={s.Dn}, Len={s.Length:F1}, TrimA={s.TrimA:F1}, TrimB={s.TrimB:F1}");
            }

            _output.WriteLine($"\n=== MODEL NODES ({pipeRes.Model.Nodes.Count}) ===");
            foreach (var n in pipeRes.Model.Nodes)
            {
                _output.WriteLine($"Node {n.Id}: Kind={n.Kind}, Pos=({n.Position.X:F1},{n.Position.Y:F1},{n.Position.Z:F1}), Segs=[{string.Join(", ", n.Segments)}]");
            }

            var plan = BuildPlan.FromModel(pipeRes.Model, new BuildOptions());
            plan.AddExtras(pipeRes.Model, new BuildOptions(), equipment, 300, catalog, "ASME-B16.5");

            _output.WriteLine($"\n=== BUILD PLAN PIPES ({plan.Pipes.Count}) ===");
            for (int i = 0; i < plan.Pipes.Count; i++)
            {
                var p = plan.Pipes[i];
                _output.WriteLine($"Pipe [{i}] {p.IrId}: Dn={p.Dn}, Start=({p.Start.X:F1},{p.Start.Y:F1},{p.Start.Z:F1}) -> End=({p.End.X:F1},{p.End.Y:F1},{p.End.Z:F1}), Len={p.Start.DistanceTo(p.End):F1}");
            }

            _output.WriteLine($"\n=== BUILD PLAN ELBOWS ({plan.Elbows.Count}) ===");
            foreach (var e in plan.Elbows)
            {
                _output.WriteLine($"Elbow: Corner=({e.Corner.X:F1},{e.Corner.Y:F1},{e.Corner.Z:F1}), Angle={e.AngleDeg:F1}");
            }

            _output.WriteLine($"\n=== BUILD PLAN TEES ({plan.Tees.Count}) ===");
            foreach (var t in plan.Tees)
            {
                _output.WriteLine($"Tee: Center=({t.Center.X:F1},{t.Center.Y:F1},{t.Center.Z:F1}), RunAxis=({t.RunAxis.X:F2},{t.RunAxis.Y:F2},{t.RunAxis.Z:F2}), Branch=({t.BranchDirection.X:F2},{t.BranchDirection.Y:F2},{t.BranchDirection.Z:F2})");
            }

            _output.WriteLine($"\n=== BUILD PLAN COMPONENTS ({plan.Components.Count}) ===");
            foreach (var c in plan.Components)
            {
                _output.WriteLine($"Comp {c.IrId}: Type={c.Type}, Subtype={c.Subtype}, Dn={c.Dn}, Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}), Tag='{c.Tag}'");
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
            _output.WriteLine($"\n=== ALL PORTS ({allPorts.Count}) ===");
            foreach (var item in plan.Items)
            {
                var typeStr = item is ComponentItem ci ? ci.Type : item.GetType().Name;
                foreach (var p in item.Ports)
                {
                    _output.WriteLine($"Item {item.IrId} ({typeStr}): Port '{p.Name}' at ({p.At.X:F1},{p.At.Y:F1},{p.At.Z:F1}), Dir=({p.Direction.X:F1},{p.Direction.Y:F1},{p.Direction.Z:F1}), Connected={p.Connected}, Mate={p.MateIrId}:{p.MatePort}");
                }
            }

            _output.WriteLine($"\n=== PORTS: Total={allPorts.Count}, Connections={conns.Count}, Open={openPorts.Count} ===");
            foreach (var op in openPorts)
            {
                _output.WriteLine($"  Open Port '{op.Name}': At=({op.At.X:F1},{op.At.Y:F1},{op.At.Z:F1}), Dir=({op.Direction.X:F1},{op.Direction.Y:F1},{op.Direction.Z:F1})");
            }
        }
        [Fact]
        public void Inspect_Ghe_001_SH4()
        {
            var pdfFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-GHe-001-S6G3-N(Cont.1)_SH4-Model.pdf");
            Assert.True(File.Exists(pdfFile), "File must exist");

            var pages = IsoPdfReader.Read(pdfFile);
            var page = pages[0];
            var graph = new IsoGraph();
            var res = graph.Analyze(page.Entities, page.Width, page.Height);

            _output.WriteLine($"\n=== LINE TAG: {res.LineTag}, DN: {res.Dn} ===");
            _output.WriteLine($"=== BOM ROWS ({res.Bom.Count}) ===");
            foreach (var b in res.Bom)
            {
                _output.WriteLine($"BOM #{b.Item}: Type={b.Type}, Desc={b.Description}, Size={b.Size}, Dn={b.Dn}");
            }

            _output.WriteLine($"\n=== CALLOUTS ({res.Callouts.Count}) ===");
            foreach (var c in res.Callouts)
            {
                _output.WriteLine($"Callout #{c.Item} at ({c.BoxAt.X:F1},{c.BoxAt.Y:F1}), Target={c.Target.HasValue}");
            }

            _output.WriteLine($"\n=== ANCHORS ({res.Anchors.Count}) ===");
            foreach (var a in res.Anchors)
            {
                _output.WriteLine($"Anchor E={a.E}, N={a.N}, EL={a.El} at Node={a.Node}");
            }

            _output.WriteLine($"\n=== SEGMENTS ({res.Segments.Count}) ===");
            for (int i = 0; i < res.Segments.Count; i++)
            {
                var s = res.Segments[i];
                var dims = string.Join(",", s.Dimensions.Select(d => $"{d.Value}({d.By})"));
                _output.WriteLine($"Seg [{i}]: A=({s.A.X:F1},{s.A.Y:F1}) -> B=({s.B.X:F1},{s.B.Y:F1}), Axis={s.Axis}, Dn={s.Dn}, PaperLen={s.PaperLength:F1}, Dims=[{dims}]");
            }

            _output.WriteLine($"\n=== POSITIONS ({res.Positions.Count}) ===");
            foreach (var kv in res.Positions)
            {
                _output.WriteLine($"2D=({kv.Key.X:F1},{kv.Key.Y:F1}) -> 3D=({kv.Value.X:F1},{kv.Value.Y:F1},{kv.Value.Z:F1})");
            }

            var catalog = IsoPipelineTests.LoadCatalog();
            var pipeRes = IsoPipeline.Run(pdfFile, catalog);

            _output.WriteLine($"\n=== MODEL RUNS ({pipeRes.Model.Runs.Count}) ===");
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
                _output.WriteLine($"Comp {c.Id}: Type={c.Type}, Dn={c.Dn}, Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}), Len={c.Length}");
            }

            _output.WriteLine($"\n=== MODEL SEGMENTS ({pipeRes.Model.Segments.Count}) ===");
            foreach (var s in pipeRes.Model.Segments)
            {
                _output.WriteLine($"Seg {s.Id}: A={s.NodeA} -> B={s.NodeB}, Kind={s.Kind}, Dn={s.Dn}, Len={s.Length:F1}, TrimA={s.TrimA:F1}, TrimB={s.TrimB:F1}");
            }

            _output.WriteLine($"\n=== MODEL NODES ({pipeRes.Model.Nodes.Count}) ===");
            foreach (var n in pipeRes.Model.Nodes)
            {
                _output.WriteLine($"Node {n.Id}: Kind={n.Kind}, Pos=({n.Position.X:F1},{n.Position.Y:F1},{n.Position.Z:F1}), Segs=[{string.Join(", ", n.Segments)}]");
            }

            var plan = BuildPlan.FromModel(pipeRes.Model, new BuildOptions());
            plan.AddExtras(pipeRes.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");

            _output.WriteLine($"\n=== BUILD PLAN PIPES ({plan.Pipes.Count}) ===");
            for (int i = 0; i < plan.Pipes.Count; i++)
            {
                var p = plan.Pipes[i];
                _output.WriteLine($"Pipe [{i}] {p.IrId}: Dn={p.Dn}, Start=({p.Start.X:F1},{p.Start.Y:F1},{p.Start.Z:F1}) -> End=({p.End.X:F1},{p.End.Y:F1},{p.End.Z:F1}), Len={p.Start.DistanceTo(p.End):F1}");
            }

            _output.WriteLine($"\n=== BUILD PLAN ELBOWS ({plan.Elbows.Count}) ===");
            foreach (var e in plan.Elbows)
            {
                _output.WriteLine($"Elbow {e.IrId}: Corner=({e.Corner.X:F1},{e.Corner.Y:F1},{e.Corner.Z:F1}), TangentA=({e.TangentA.X:F1},{e.TangentA.Y:F1},{e.TangentA.Z:F1}), TangentB=({e.TangentB.X:F1},{e.TangentB.Y:F1},{e.TangentB.Z:F1}), Angle={e.AngleDeg:F1}");
            }

            _output.WriteLine($"\n=== BUILD PLAN TEES ({plan.Tees.Count}) ===");
            foreach (var t in plan.Tees)
            {
                _output.WriteLine($"Tee {t.IrId}: Center=({t.Center.X:F1},{t.Center.Y:F1},{t.Center.Z:F1}), RunAxis=({t.RunAxis.X:F2},{t.RunAxis.Y:F2},{t.RunAxis.Z:F2}), Branch=({t.BranchDirection.X:F2},{t.BranchDirection.Y:F2},{t.BranchDirection.Z:F2}), CenterToRun={t.CenterToRun}, CenterToBranch={t.CenterToBranch}");
            }

            _output.WriteLine($"\n=== BUILD PLAN COMPONENTS ({plan.Components.Count}) ===");
            foreach (var c in plan.Components)
            {
                _output.WriteLine($"Comp {c.IrId}: Type={c.Type}, Subtype={c.Subtype}, Dn={c.Dn}, Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}), Len={c.Length}, Layer='{c.Layer}', Tag='{c.Tag}'");
            }

            BuildPorts.Compute(plan);
            var conns = BuildPorts.Connect(plan);
            var allPorts = plan.Items.SelectMany(i => i.Ports).ToList();
            var openPorts = allPorts.Where(p => p.MatePort == null).ToList();

            _output.WriteLine($"\n=== ALL PORTS ({allPorts.Count}) ===");
            foreach (var item in plan.Items)
            {
                var typeStr = item is ComponentItem ci ? ci.Type : item.GetType().Name;
                foreach (var p in item.Ports)
                {
                    _output.WriteLine($"Item {item.IrId} ({typeStr}): Port '{p.Name}' at ({p.At.X:F1},{p.At.Y:F1},{p.At.Z:F1}), Dir=({p.Direction.X:F1},{p.Direction.Y:F1},{p.Direction.Z:F1}), Connected={p.Connected}, Mate={p.MateIrId}:{p.MatePort}");
                }
            }

            _output.WriteLine($"\n=== PORTS: Total={allPorts.Count}, Connections={conns.Count}, Open={openPorts.Count} ===");
            foreach (var op in openPorts)
            {
                _output.WriteLine($"  Open Port '{op.Name}': At=({op.At.X:F1},{op.At.Y:F1},{op.At.Z:F1}), Dir=({op.Direction.X:F1},{op.Direction.Y:F1},{op.Direction.Z:F1})");
            }

            // Regression assertions for CAD 3D fixes (Q1, Q2, Q3):
            var inst = Assert.Single(plan.Components, c => c.Type == "instrument");
            Assert.EndsWith("-INSTRUMENT", inst.Layer);
            var tee004 = Assert.Single(plan.Tees, t => t.IrId == "node-004");
            Assert.True(Math.Abs(tee004.BranchDirection.Z - 1.0) < 0.01, $"Expected vertical +Z branch on node-004, got {tee004.BranchDirection}");
            var seg003PortB = plan.Pipes.Single(p => p.IrId == "seg-003").Ports.Single(p => p.Name == "B");
            Assert.True(seg003PortB.Connected && seg003PortB.MateIrId == "node-004", "Vertical riser seg-003 must connect to node-004");
            var tee002Branch = plan.Tees.Single(t => t.IrId == "node-002").Ports.Single(p => p.Name == "BRANCH");
            Assert.True(tee002Branch.Connected && tee002Branch.MateIrId == "node-005", "Skew branch on node-002 must connect to elbow node-005");
            Assert.Equal(3, openPorts.Count);
        }
    }
}
