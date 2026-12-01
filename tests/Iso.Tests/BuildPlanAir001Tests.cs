using System;
using System.IO;
using System.Linq;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class BuildPlanAir001Tests
    {
        private readonly ITestOutputHelper _output;

        public BuildPlanAir001Tests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Test_BuildPlan_Pipes_And_Elbows()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf");
            Assert.NotNull(pdfPath);
            var catalog = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(pdfPath!, catalog);

            var plan = BuildPlan.FromModel(res.Model, new BuildOptions());
            plan.AddExtras(res.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");
            _output.WriteLine($"BuildPlan Pipes: {plan.Pipes.Count}, Elbows: {plan.Elbows.Count}, Tees: {plan.Tees.Count}, Components: {plan.Components.Count}");

            _output.WriteLine("\n=== ELBOWS ===");
            foreach (var e in plan.Elbows)
            {
                _output.WriteLine($"Elbow: IrId={e.IrId} Angle={e.AngleDeg:F1} R={e.Radius:F1} Corner=({e.Corner.X:F1},{e.Corner.Y:F1},{e.Corner.Z:F1}) TangentA=({e.TangentA.X:F1},{e.TangentA.Y:F1},{e.TangentA.Z:F1}) TangentB=({e.TangentB.X:F1},{e.TangentB.Y:F1},{e.TangentB.Z:F1})");
            }

            _output.WriteLine("\n=== PIPES ===");
            foreach (var p in plan.Pipes)
            {
                _output.WriteLine($"Pipe: IrId={p.IrId} Start=({p.Start.X:F1},{p.Start.Y:F1},{p.Start.Z:F1}) End=({p.End.X:F1},{p.End.Y:F1},{p.End.Z:F1}) DN={p.Dn} OD={p.Od:F1} Len={p.Length:F1}");
            }

            _output.WriteLine("\n=== COMPONENTS ===");
            foreach (var c in plan.Components)
            {
                _output.WriteLine($"Comp: IrId={c.IrId} Type={c.Type} Tag={c.Tag} Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}) Axis=({c.Axis.X:F1},{c.Axis.Y:F1},{c.Axis.Z:F1}) Ports={c.Ports.Count}");
            }

            // Assertions for offset tube bends (ADR-0037: standard 45° bends with R=45mm)
            var e1 = Assert.Single(plan.Elbows.Where(e => e.IrId == "node-001"));
            var e2 = Assert.Single(plan.Elbows.Where(e => e.IrId == "node-002"));
            Assert.True(Math.Abs(e1.AngleDeg - 45.0) <= 1.0, $"Expected e1 angle ~45.0°, got {e1.AngleDeg}");
            Assert.Equal(45.0, Math.Round(e1.Radius, 1));
            Assert.True(Math.Abs(e2.AngleDeg - 135.0) <= 1.0, $"Expected e2 angle ~135.0°, got {e2.AngleDeg}");
            Assert.True(Math.Abs(e2.Radius - 45.0) <= 1.0 || Math.Abs(e2.Radius - 24.0) <= 1.0, $"Expected e2 radius 45 or 24, got {e2.Radius}");

            // Assertions for terminal fittings (Bulkhead Union [3] and Tube Plug [4] pointing West -E)
            var bhu = Assert.Single(plan.Components.Where(c => c.Type == "bulkhead_union"));
            var plug = Assert.Single(plan.Components.Where(c => c.Type == "tube_plug"));
            Assert.NotNull(bhu);
            Assert.NotNull(plug);
            Assert.True(bhu.Axis.X < -0.9, $"Expected BHU axis pointing West (-X), got {bhu.Axis}");
            Assert.True(plug.Axis.X < -0.9, $"Expected Plug axis pointing West (-X), got {plug.Axis}");

            // Exactly 1 valve (MV-4102 on left branch)
            var valves = plan.Components.Where(c => c.Type.Contains("valve")).ToList();
            Assert.Single(valves);
            Assert.Equal("MV-4102", valves[0].Tag);
        }
    }
}
