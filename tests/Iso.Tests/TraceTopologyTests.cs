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
    public class TraceTopologyTests
    {
        private readonly ITestOutputHelper _output;

        public TraceTopologyTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Trace_Anchor_Paths()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "1_-GN2-031-S1B1-N(VENT)-1_SH3-Model.pdf");
            var catalog = IsoPipelineTests.LoadCatalog();
            var res = IsoPipeline.Run(pdfPath!, catalog);

            _output.WriteLine("=== BOM ROWS ===");
            foreach (var b in res.Analysis.Bom) _output.WriteLine($"BOM #{b.Item}: Type={b.Type} Desc='{b.Description}' Size='{b.Size}' DN={b.Dn}");
            _output.WriteLine("=== CALLOUTS ===");
            foreach (var c in res.Analysis.Callouts) _output.WriteLine($"Callout #{c.Item} at ({c.BoxAt.X:F1},{c.BoxAt.Y:F1}) Target={c.Target.HasValue}");
            _output.WriteLine("=== COMPONENTS IN MODEL ===");
            foreach (var c in res.Model.Components) _output.WriteLine($"Comp {c.Id}: Type={c.Type} Tag={c.Tag} Pos=({c.Position.X:F1},{c.Position.Y:F1},{c.Position.Z:F1}) Len={c.Length}");

            var plan = BuildPlan.FromModel(res.Model, new BuildOptions());
            plan.AddExtras(res.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");
            BuildPorts.Compute(plan);
            var conns = BuildPorts.Connect(plan);
            var open = plan.Items.SelectMany(i => i.Ports).Where(p => p.MatePort == null).ToList();
            _output.WriteLine("\n=== ALL BUILD PLAN ITEMS ===");
            foreach (var item in plan.Items)
            {
                _output.WriteLine($"Item {item.GetType().Name} {item.IrId}: Ports={item.Ports.Count}");
                foreach (var p in item.Ports)
                {
                    _output.WriteLine($"   Port {p.Name} at ({p.At.X:F1},{p.At.Y:F1},{p.At.Z:F1}) Dir=({p.Direction.X:F1},{p.Direction.Y:F1},{p.Direction.Z:F1}) Mate={p.MateIrId}:{p.MatePort}");
                }
            }
        }
    }
}
