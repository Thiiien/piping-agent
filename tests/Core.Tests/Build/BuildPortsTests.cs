using PipingAgent.Core.Build;
using PipingAgent.Core.Geometry;

namespace Core.Tests.Build;

/// <summary>S4-12: cổng nối và mối nối giữa các khối, thay cho khái niệm nối của S3D mà AutoCAD thuần không có.</summary>
public class BuildPortsTests
{
    private static BuildPlan Chain()
    {
        // Ống 0..1000 theo X, bích SO lồng lên đầu ống mặt tại x=1000 (L=50, Axis +X, Position 975),
        // van wafer dài 100 đặt 1000..1100, bích SO thứ hai mặt tại 1100 quay ngược, ống tiếp 1100..2000, olet tại x=500 nhánh +Z.
        var plan = new BuildPlan();
        plan.Pipes.Add(new PipeItem { IrId = "p1", Dn = 250, Od = 273, Start = new Point3(0, 0, 0), End = new Point3(1000, 0, 0) });
        plan.Components.Add(new ComponentItem { IrId = "f1", Type = "flange", Subtype = "so", Dn = 250, Od = 273, Length = 50, Axis = Vector3.UnitX, Position = new Point3(975, 0, 0), OverlapsPipe = true });
        plan.Components.Add(new ComponentItem { IrId = "v1", Type = "valve_butterfly", Subtype = "wafer", Dn = 250, Od = 273, Length = 100, Axis = Vector3.UnitX, Position = new Point3(1050, 0, 0) });
        plan.Components.Add(new ComponentItem { IrId = "f2", Type = "flange", Subtype = "so", Dn = 250, Od = 273, Length = 50, Axis = -Vector3.UnitX, Position = new Point3(1125, 0, 0), OverlapsPipe = true });
        plan.Pipes.Add(new PipeItem { IrId = "p2", Dn = 250, Od = 273, Start = new Point3(1100, 0, 0), End = new Point3(2000, 0, 0) });
        plan.Components.Add(new ComponentItem { IrId = "o1", Type = "olet", Dn = 25, Od = 34, Length = 25, Axis = Vector3.UnitX, Position = new Point3(500, 0, 0), BranchDirection = Vector3.UnitZ, OverlapsPipe = true });
        plan.Pipes.Add(new PipeItem { IrId = "b1", Dn = 25, Od = 34, Start = new Point3(500, 0, 0), End = new Point3(500, 0, 300) });
        return plan;
    }

    [Fact]
    public void Flange_valve_flange_chain_connects_every_face()
    {
        var plan = Chain();
        BuildPorts.Compute(plan);
        var connections = BuildPorts.Connect(plan);

        string? Mate(string id, string port) => plan.Items.First(i => i.IrId == id).Ports.First(p => p.Name == port).MateIrId;
        Assert.Equal("f1", Mate("p1", "B"));
        Assert.Equal("v1", Mate("f1", "FACE"));
        Assert.Equal("f2", Mate("v1", "B"));
        Assert.Equal("p2", Mate("f2", "PIPE"));
        Assert.Equal("b1", Mate("o1", "BRANCH"));
        Assert.Equal("p1", Mate("o1", "HOST"));
        // Hai đầu tuyến và đầu nhánh hở thật.
        Assert.Equal(3, BuildPorts.OpenPorts(plan));
        Assert.Null(Mate("p1", "A"));
        Assert.Null(Mate("p2", "B"));
        Assert.Null(Mate("b1", "B"));
        Assert.Equal(6, connections.Count);
    }

    [Fact]
    public void Gap_beyond_tolerance_stays_open()
    {
        var plan = new BuildPlan();
        plan.Pipes.Add(new PipeItem { IrId = "p1", Dn = 100, Od = 114, Start = new Point3(0, 0, 0), End = new Point3(1000, 0, 0) });
        plan.Pipes.Add(new PipeItem { IrId = "p2", Dn = 100, Od = 114, Start = new Point3(1010, 0, 0), End = new Point3(2000, 0, 0) });
        BuildPorts.Compute(plan);
        Assert.Empty(BuildPorts.Connect(plan));
        Assert.Single(BuildPorts.Connect(plan, tolerance: 12));
    }

    [Fact]
    public void Same_direction_ports_do_not_mate()
    {
        // Hai ống nối đuôi nhau cùng chiều: cổng B của p1 (+X) và cổng A của p2 (−X) khớp; cổng A của p1 và A của p2 không bao giờ khớp.
        var plan = new BuildPlan();
        plan.Pipes.Add(new PipeItem { IrId = "p1", Dn = 100, Od = 114, Start = new Point3(1000, 0, 0), End = new Point3(0, 0, 0) });
        plan.Pipes.Add(new PipeItem { IrId = "p2", Dn = 100, Od = 114, Start = new Point3(1000, 0, 0), End = new Point3(2000, 0, 0) });
        BuildPorts.Compute(plan);
        var c = Assert.Single(BuildPorts.Connect(plan));
        Assert.Equal("A", c.APort);
        Assert.Equal("A", c.BPort);
    }

    [Fact]
    public void Describe_lists_ports_with_mates()
    {
        var plan = Chain();
        BuildPorts.Compute(plan);
        BuildPorts.Connect(plan);
        var s = BuildPorts.Describe(plan.Items.First(i => i.IrId == "f1"));
        Assert.Contains("FACE@1000,0,0>v1:A", s);
        Assert.Contains("PIPE@1000,0,0>p1:B", s);
    }

    [Fact]
    public void Nipple_connects_inline_along_axis()
    {
        var plan = new BuildPlan();
        plan.Pipes.Add(new PipeItem { IrId = "p1", Dn = 50, Od = 60.3, Start = new Point3(0, 0, 0), End = new Point3(962.5, 0, 0) });
        plan.Components.Add(new ComponentItem { IrId = "n1", Type = "nipple", Subtype = "threaded_or_sw", Dn = 50, Od = 60.3, Length = 75, Axis = Vector3.UnitX, Position = new Point3(1000, 0, 0) });
        plan.Pipes.Add(new PipeItem { IrId = "p2", Dn = 50, Od = 60.3, Start = new Point3(1037.5, 0, 0), End = new Point3(2000, 0, 0) });

        BuildPorts.Compute(plan);
        var conns = BuildPorts.Connect(plan);

        var nipple = plan.Components.Single();
        Assert.Equal(new[] { "A", "B" }, nipple.Ports.Select(p => p.Name).ToArray());
        Assert.Equal("p1", nipple.Ports[0].MateIrId);
        Assert.Equal("p2", nipple.Ports[1].MateIrId);
        Assert.Equal(2, conns.Count);
    }

    [Fact]
    public void BuildPlanExtras_preserves_eccentric_dedup_blind_subtypes_and_stacked_blind_flange()
    {
        var model = new PipingAgent.Core.Ir.PipingModel();
        model.Lines.Add(new PipingAgent.Core.Ir.Line { Id = "line-1", Tag = "TEST-100" });
        model.Nodes.Add(new PipingAgent.Core.Ir.Node { Id = "node-1", Kind = PipingAgent.Core.Ir.NodeKind.OpenEnd, Position = new Point3(0, 0, 0), Segments = new List<string> { "seg-1" } });
        model.Nodes.Add(new PipingAgent.Core.Ir.Node { Id = "node-2", Kind = PipingAgent.Core.Ir.NodeKind.Reducer, Position = new Point3(1000, 0, 0), Segments = new List<string> { "seg-1", "seg-2" }, Params = new Dictionary<string, double> { ["dnLarge"] = 100, ["dnSmall"] = 50, ["H"] = 102 } });
        model.Nodes.Add(new PipingAgent.Core.Ir.Node { Id = "node-3", Kind = PipingAgent.Core.Ir.NodeKind.OpenEnd, Position = new Point3(2000, 0, 0), Segments = new List<string> { "seg-2" } });
        model.Segments.Add(new PipingAgent.Core.Ir.Segment { Id = "seg-1", LineId = "line-1", NodeA = "node-1", NodeB = "node-2", Dn = 100, Od = 114.3, Length = 1000, TrimB = 51 });
        model.Segments.Add(new PipingAgent.Core.Ir.Segment { Id = "seg-2", LineId = "line-1", NodeA = "node-2", NodeB = "node-3", Dn = 50, Od = 60.3, Length = 1000, TrimA = 51 });
        model.Runs.Add(new PipingAgent.Core.Ir.Run { Id = "run-1", Dn = 100 });

        model.Components.Add(new PipingAgent.Core.Ir.Component
        {
            Id = "cmp-blind", Type = "flange_blind", Dn = 50, Length = 20, Position = new Point3(2200, 0, 0), Axis = -Vector3.UnitX,
            Attributes = new Dictionary<string, PipingAgent.Core.Ir.AttributeValue> { ["length"] = new() { Value = "20", By = "catalog" } }
        });
        model.Components.Add(new PipingAgent.Core.Ir.Component
        {
            Id = "cmp-valve", Type = "valve_globe", Dn = 50, Length = 200, Position = new Point3(2090, 0, 0), Axis = Vector3.UnitX,
            Attributes = new Dictionary<string, PipingAgent.Core.Ir.AttributeValue> { ["length"] = new() { Value = "200", By = "catalog" } }
        });
        model.Components.Add(new PipingAgent.Core.Ir.Component
        {
            Id = "cmp-ecc", Type = "reducer_eccentric", SegmentId = "seg-1", Dn = 100, Length = 102, Position = new Point3(1000, 0, 0), Axis = Vector3.UnitX,
            Attributes = new Dictionary<string, PipingAgent.Core.Ir.AttributeValue>
            {
                ["subtype"] = new() { Value = "eccentric" },
                ["dn2"] = new() { Value = "50" },
                ["offset"] = new() { Value = "27" },
                ["flat_side"] = new() { Value = "down" },
            }
        });
        model.Components.Add(new PipingAgent.Core.Ir.Component
        {
            Id = "cmp-sb", Type = "spectacle_blind", SegmentId = "seg-1", Dn = 100, Length = 15, Position = new Point3(400, 0, 0), Axis = Vector3.UnitX,
            Attributes = new Dictionary<string, PipingAgent.Core.Ir.AttributeValue> { ["description"] = new() { Value = "SPADE BLIND 150#" } }
        });
        model.Components.Add(new PipingAgent.Core.Ir.Component
        {
            Id = "cmp-inst", Type = "instrument", SegmentId = "seg-1", Dn = 15, Length = 35, Position = new Point3(600, 0, 0), Axis = Vector3.UnitX,
            Attributes = new Dictionary<string, PipingAgent.Core.Ir.AttributeValue> { ["branch"] = new() { Value = "0,0,1" } }
        });

        var plan = BuildPlan.FromModel(model, new BuildOptions());
        plan.AddExtras(model, new BuildOptions(), null, 300, null, "ASME-B16.5");
        BuildPorts.Compute(plan);
        BuildPorts.Connect(plan);

        Assert.DoesNotContain(plan.Skipped, s => s.Contains("cmp-blind", StringComparison.Ordinal));
        var blind = Assert.Single(plan.Components, c => c.Type == "flange_blind");
        Assert.Equal("cmp-valve", blind.Ports.Single().MateIrId);

        var ecc = Assert.Single(plan.Components, c => c.Type == "reducer_eccentric");
        Assert.Equal("eccentric", ecc.Subtype);
        Assert.Equal(27.0, ecc.Dims["OFFSET"]);

        var sb = Assert.Single(plan.Components, c => c.Type == "spectacle_blind");
        Assert.Equal("blind", sb.Subtype);

        var inst = Assert.Single(plan.Components, c => c.Type == "instrument");
        Assert.True(inst.OverlapsPipe);
    }
}
