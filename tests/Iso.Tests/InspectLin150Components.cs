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
    public class InspectLin150Components
    {
        private readonly ITestOutputHelper _output;

        public InspectLin150Components(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Inspect_Parsed_BOM_Rows()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text).ToList();
            var left = p.Width * 0.66;
            var words = texts.Where(t => t.Center.HasValue && t.Center.Value.X > left && !string.IsNullOrWhiteSpace(t.Text)).ToList();
            var header = words.FirstOrDefault(w => w.Text!.IndexOf("DESCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0 || w.Text.IndexOf("DISCRIPTION", StringComparison.OrdinalIgnoreCase) >= 0);
            var sizeHeader = words.FirstOrDefault(w => w.Text!.StartsWith("SIZE", StringComparison.OrdinalIgnoreCase) || w.Text == "ND");
            var qtyHeader = words.FirstOrDefault(w => System.Text.RegularExpressions.Regex.IsMatch(w.Text!, @"^Q['’]?TY", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            _output.WriteLine($"Header: '{header?.Text}' at {header?.Center?.X}, SizeHeader: '{sizeHeader?.Text}' at {sizeHeader?.Center?.X}, QtyHeader: '{qtyHeader?.Text}' at {qtyHeader?.Center?.X}");
            var bom = IsoBom.ReadRows(texts, p.Width);

            _output.WriteLine($"=== BOM ROWS COUNT = {bom.Count} ===");
            foreach (var b in bom)
            {
                _output.WriteLine($"  Item={b.Item,2}, Type={b.Type,-15}, DN={b.Dn,3}, DN2={b.Dn2,3}, Size='{b.Size}', Qty='{b.Quantity}', Desc='{b.Description}'");
            }
        }

        [Fact]
        public void Inspect_Size_Texts()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];
            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text).ToList();
            var t601 = texts.FirstOrDefault(t => t.Text == "601")!;

            var graph = new IsoGraph();
            // Let's inspect t601 properties
            _output.WriteLine($"t601: Text='{t601.Text}', Center=({t601.Center?.X},{t601.Center?.Y}), Rot={t601.RotationDeg}, H={t601.TextHeight}, Layer='{t601.Layer}'");
            
            // Let's check how texts are filtered in Analyze
            var textsInAnalyze = p.Entities.Where(e => e.Kind == SourceKind.Text && !string.IsNullOrWhiteSpace(e.Text) && e.Center.HasValue).ToList();
            _output.WriteLine($"t601 in textsInAnalyze: {textsInAnalyze.Contains(t601)}");

            // Let's run a manual check of AssignDimensions on t601
            var m = System.Text.RegularExpressions.Regex.Match(t601.Text!, "^(\\d{1,5})(\\(\\*\\))?$");
            _output.WriteLine($"Regex match: {m.Success}");
            var value = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            _output.WriteLine($"Value: {value}");

            var r = new IsoResult();
            // Let's populate r with segments from Analyze
            var fullRes = graph.Analyze(p.Entities, p.Width, p.Height);
            var anchorValues = new HashSet<double>(fullRes.Anchors.SelectMany(a => new[] { a.E, a.N, a.El }));
            _output.WriteLine($"anchorValues contains 601: {anchorValues.Contains(value)}");
            _output.WriteLine($"textHeight < MinDim: {(t601.TextHeight ?? 0) < 4.0}");

            var box = t601.Bounds ?? Box2.Around(t601.Center!.Value.Plan, 1);
            _output.WriteLine($"table cutoff check: box.Center.X={box.Center.X} vs {p.Width * 0.66}, box.Center.Y={box.Center.Y} vs {p.Height * 0.18}");
            
            // Check IsBoxed with fullRes.Lines
            var lines = p.Entities.Where(e => e.Kind == SourceKind.Line && e.Points != null && e.Points.Count == 2).ToList();
            var effectiveLineWidth = 1.8;
            bool IsPipeLine(SourceEntity l) => (l.LineWidth ?? 0) >= effectiveLineWidth;
            var thin = lines.Where(l => !IsPipeLine(l) && l.Points![0].Plan.DistanceTo(l.Points[1].Plan) > 3)
                .Select(l => (A: l.Points![0].Plan, B: l.Points[1].Plan, Axis: (IsoAxis?)null)).ToList();
            var isBoxedMethod = typeof(IsoGraph).GetMethod("IsBoxed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var isBoxed = (bool)isBoxedMethod!.Invoke(graph, new object[] { box, thin })!;
            _output.WriteLine($"IsBoxed: {isBoxed}");

            _output.WriteLine($"=== RES NOTES count={fullRes.Notes.Count} ===");
            foreach (var note in fullRes.Notes)
            {
                _output.WriteLine($"  Note: {note}");
            }
        }

        [Fact]
        public void Inspect_Anchors()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];
            var graph = new IsoGraph();
            var res = graph.Analyze(p.Entities, p.Width, p.Height);
            _output.WriteLine($"=== ANCHORS COUNT = {res.Anchors.Count} ===");
            foreach (var a in res.Anchors)
            {
                _output.WriteLine($"  Anchor TextAt=({a.TextAt.X:0.1},{a.TextAt.Y:0.1}) Node=({a.Node?.X:0.1},{a.Node?.Y:0.1}) E={a.E} N={a.N} EL={a.El} HasPlan={a.HasPlan} Note='{a.Note}'");
            }
        }

        [Fact]
        public void Inspect_Callouts_And_Components()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];

            var graph = new IsoGraph();
            var res = graph.Analyze(p.Entities, p.Width, p.Height);
            _output.WriteLine($"=== CALLOUTS COUNT = {res.Callouts.Count} ===");
            foreach (var c in res.Callouts)
            {
                _output.WriteLine($"  Callout Item={c.Item}, BoxAt=({c.BoxAt.X:0.0},{c.BoxAt.Y:0.0}), Target={c.Target}");
            }

            var model = graph.ToModel(res, "LIN-150A-1123-01.pdf");
            var target16 = res.Callouts.First(c => c.Item == 16).Target!.Value;
            _output.WriteLine($"Target 16 at ({target16.X:0.0},{target16.Y:0.0})");
            foreach (var s in res.Segments)
            {
                var d = new Segment2(s.A, s.B).DistanceTo(target16);
                if (d < 50)
                {
                    var hasPa = res.Positions.ContainsKey(s.A);
                    var hasPb = res.Positions.ContainsKey(s.B);
                    _output.WriteLine($"  Nearby seg: ({s.A.X:0.0},{s.A.Y:0.0}) -> ({s.B.X:0.0},{s.B.Y:0.0}) Axis={s.Axis} Bridged={s.Bridged} Dist={d:0.0} hasPa={hasPa} hasPb={hasPb}");
                }
            }
            _output.WriteLine($"=== SEGMENTS COUNT = {res.Segments.Count} ===");
            foreach (var s in res.Segments)
            {
                var dims = string.Join(", ", s.Dimensions.Select(d => $"{d.Value}({d.By})"));
                _output.WriteLine($"  Seg ({s.A.X:0.0},{s.A.Y:0.0}) -> ({s.B.X:0.0},{s.B.Y:0.0}) Axis={s.Axis} Bridged={s.Bridged} Dn={s.Dn} Dims=[{dims}]");
            }
            _output.WriteLine($"=== MODEL RUNS COUNT = {model.Runs.Count} ===");
            foreach (var r_run in model.Runs)
            {
                var pts = string.Join(" -> ", r_run.PlanPoints.Select(pt => $"({pt.X:0.0}, {pt.Y:0.0})"));
                _output.WriteLine($"  Run {r_run.Id} Dn={r_run.Dn} Elev={r_run.Elevation.Raw:0.0} EndElev={r_run.EndElevation:0.0}: {pts}");
            }
            _output.WriteLine($"=== MODEL NODES COUNT = {model.Nodes.Count} ===");
            foreach (var nd in model.Nodes)
            {
                _output.WriteLine($"  Node {nd.Id} Pos=({nd.Position.X:0.0},{nd.Position.Y:0.0},{nd.Position.Z:0.0})");
            }
        }

        [Fact]
        public void Inspect_Full_IsoPipeline_Run()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var catalog = IsoPipelineTests.LoadCatalog();
            var run = IsoPipeline.Run(pdfPath!, catalog);

            _output.WriteLine($"=== ANALYSIS: Dn={run.Analysis.Dn}, LineTag='{run.Analysis.LineTag}' ===");
            foreach (var seg in run.Analysis.Segments.Where(s => s.Dn > 0))
            {
                _output.WriteLine($"  Seg ({seg.A.X:0.0},{seg.A.Y:0.0})->({seg.B.X:0.0},{seg.B.Y:0.0}) Dn={seg.Dn} Note={seg.Note}");
            }
            foreach (var r_run in run.Model.Runs)
            {
                _output.WriteLine($"  Run {r_run.Id} Dn={r_run.Dn}");
            }
            _output.WriteLine($"=== FULL RUN GRAPH STATS: {run.GraphStats} ===");
            _output.WriteLine($"=== NODES COUNT = {run.Model.Nodes.Count} ===");
            foreach (var nd in run.Model.Nodes)
            {
                _output.WriteLine($"  Node {nd.Id} Pos=({nd.Position.X:0.0},{nd.Position.Y:0.0},{nd.Position.Z:0.0}) Segs=[{string.Join(",", nd.Segments)}]");
            }

            _output.WriteLine($"=== SEGMENTS COUNT = {run.Model.Segments.Count} ===");
            foreach (var s in run.Model.Segments)
            {
                var na = run.Model.Nodes.FirstOrDefault(n => n.Id == s.NodeA);
                var nb = run.Model.Nodes.FirstOrDefault(n => n.Id == s.NodeB);
                var pa = na != null ? $"({na.Position.X:0.0},{na.Position.Y:0.0},{na.Position.Z:0.0})" : "?";
                var pb = nb != null ? $"({nb.Position.X:0.0},{nb.Position.Y:0.0},{nb.Position.Z:0.0})" : "?";
                _output.WriteLine($"  Seg {s.Id} Dn={s.Dn} Od={s.Od:0.1} Len={s.Length:0.0}: {pa} -> {pb}");
            }

            var plan = BuildPlan.FromModel(run.Model, new BuildOptions());
            plan.AddExtras(run.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");
            var seg3Pipe = plan.Pipes.First(p => p.IrId == "seg-003");
            Assert.Equal(100, seg3Pipe.Dn);
            Assert.Equal(114.3, seg3Pipe.Od, 1);
            var seg8Pipe = plan.Pipes.First(p => p.IrId == "seg-008");
            Assert.Equal(100, seg8Pipe.Dn);
            Assert.Equal(114.3, seg8Pipe.Od, 1);
            _output.WriteLine($"=== MODEL COMPONENTS COUNT = {run.Model.Components.Count} ===");
            foreach (var c in run.Model.Components)
            {
                _output.WriteLine($"  Comp {c.Id} Type={c.Type} Dn={c.Dn} Pos=({c.Position.X:0.0},{c.Position.Y:0.0},{c.Position.Z:0.0}) SegId='{c.SegmentId}'");
            }
            _output.WriteLine($"=== PLAN SKIPPED COUNT = {plan.Skipped.Count} ===");
            foreach (var sk in plan.Skipped)
            {
                _output.WriteLine($"  Skipped: {sk}");
            }
            _output.WriteLine($"=== BUILD PLAN COUNT = {plan.Count} ===");
            foreach (var item in plan.Items)
            {
                if (item is PipeItem bp)
                {
                    _output.WriteLine($"  Pipe {bp.IrId} Dn={bp.Dn} L={bp.Length:0.0}: ({bp.Start.X:0.0},{bp.Start.Y:0.0},{bp.Start.Z:0.0}) -> ({bp.End.X:0.0},{bp.End.Y:0.0},{bp.End.Z:0.0})");
                }
                else if (item is ElbowItem be)
                {
                    _output.WriteLine($"  Elbow {be.IrId} Dn={be.Dn} Corner=({be.Corner.X:0.0},{be.Corner.Y:0.0},{be.Corner.Z:0.0}) Angle={be.AngleDeg:0.0}");
                }
                else if (item is TeeItem bt)
                {
                    _output.WriteLine($"  Tee {bt.IrId} Dn={bt.Dn} Od={bt.Od} BranchDn={bt.BranchDn} BranchOd={bt.BranchOd} C2Run={bt.CenterToRun} C2Branch={bt.CenterToBranch} RunAxis=({bt.RunAxis.X:0.2},{bt.RunAxis.Y:0.2},{bt.RunAxis.Z:0.2}) BranchDir=({bt.BranchDirection.X:0.2},{bt.BranchDirection.Y:0.2},{bt.BranchDirection.Z:0.2}) Center=({bt.Center.X:0.0},{bt.Center.Y:0.0},{bt.Center.Z:0.0})");
                }
                else if (item is ComponentItem bc)
                {
                    var dims = string.Join(", ", bc.Dims.Select(kv => $"{kv.Key}={kv.Value:0.1}"));
                    _output.WriteLine($"  Comp {bc.IrId} Type={bc.Type} Tag={bc.Tag} Dn={bc.Dn} Od={bc.Od} L={bc.Length:0.1} Pos=({bc.Position.X:0.0},{bc.Position.Y:0.0},{bc.Position.Z:0.0}) Axis=({bc.Axis.X:0.2},{bc.Axis.Y:0.2},{bc.Axis.Z:0.2}) Dims=[{dims}]");
                }
                else
                {
                    _output.WriteLine($"  Item Kind={item.Kind} IrId={item.IrId} Dn={item.Dn}");
                }
            }
        }

        [Fact]
        public void Inspect_Branch_Texts()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var pages = IsoPdfReader.Read(pdfPath!);
            var p = pages[0];
            var texts = p.Entities.Where(e => e.Kind == SourceKind.Text && e.Center.HasValue).ToList();
            var valveTexts = texts.Where(t => t.Center!.Value.X < 260 && t.Center.Value.Y > 640).OrderByDescending(t => t.Center!.Value.Y).ThenBy(t => t.Center!.Value.X).ToList();
            _output.WriteLine($"=== Texts near Valve Assembly (count={valveTexts.Count}) ===");
            foreach (var t in valveTexts)
            {
                _output.WriteLine($"  '{t.Text}' at ({t.Center?.X:0.1},{t.Center?.Y:0.1}) Bounds=[{t.Bounds?.Min.X:0.1},{t.Bounds?.Min.Y:0.1} -> {t.Bounds?.Max.X:0.1},{t.Bounds?.Max.Y:0.1}] H={t.TextHeight}");
            }
        }

        [Fact]
        public void Inspect_BuildStudio_Execution()
        {
            var pdfPath = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-150A-1123-01.pdf");
            var catalog = IsoPipelineTests.LoadCatalog();
            var profile = IsoPipeline.DefaultProfile();
            
            var runRes = IsoPipeline.Run(pdfPath!, catalog, profile);
            _output.WriteLine($"=== PIPELINE RUN: Segments={runRes.Model.Segments.Count}, Runs={runRes.Model.Runs.Count}, Components={runRes.Model.Components.Count} ===");
            foreach (var c in runRes.Model.Components)
            {
                _output.WriteLine($"  Model Comp {c.Id} Type={c.Type} Dn={c.Dn} Pos=({c.Position.X:0.1},{c.Position.Y:0.1},{c.Position.Z:0.1}) SegId={c.SegmentId}");
            }

            var targets = new List<StitchTarget>
            {
                new StitchTarget
                {
                    FilePath = pdfPath!,
                    SheetName = Path.GetFileName(pdfPath!),
                    SheetNumber = 1,
                    Model = runRes.Model
                }
            };

            var stitchedModel = IsoStitcher.StitchContinuous(targets, catalog, profile);
            _output.WriteLine($"=== STITCHED MODEL: Segments={stitchedModel.Segments.Count}, Runs={stitchedModel.Runs.Count}, Components={stitchedModel.Components.Count} ===");
            foreach (var c in stitchedModel.Components)
            {
                _output.WriteLine($"  Stitched Comp {c.Id} Type={c.Type} Dn={c.Dn} Pos=({c.Position.X:0.1},{c.Position.Y:0.1},{c.Position.Z:0.1}) SegId={c.SegmentId}");
            }

            var plan = BuildPlan.FromModel(stitchedModel, new BuildOptions());
            plan.AddExtras(stitchedModel, new BuildOptions(), null, profile?.Tolerances.DefaultSectionSize ?? 300, catalog, profile?.FittingStandard ?? "ASME-B16.5");

            _output.WriteLine($"=== BUILD PLAN: Pipes={plan.Pipes.Count}, Elbows={plan.Elbows.Count}, Tees={plan.Tees.Count}, Components={plan.Components.Count}, Skipped={plan.Skipped.Count} ===");
            _output.WriteLine($"Summary: {plan.Summary()}");
            foreach (var sk in plan.Skipped)
            {
                _output.WriteLine($"  Skipped: {sk}");
            }
            foreach (var t in plan.Tees)
            {
                _output.WriteLine($"  Tee {t.IrId} Center=({t.Center.X:0.1},{t.Center.Y:0.1},{t.Center.Z:0.1}) Dn={t.Dn} BranchDn={t.BranchDn} RunAxis=({t.RunAxis.X:0.2},{t.RunAxis.Y:0.2},{t.RunAxis.Z:0.2}) BranchDir=({t.BranchDirection.X:0.2},{t.BranchDirection.Y:0.2},{t.BranchDirection.Z:0.2})");
            }
            foreach (var c in plan.Components)
            {
                _output.WriteLine($"  Comp {c.IrId} Type={c.Type} Dn={c.Dn} Pos=({c.Position.X:0.1},{c.Position.Y:0.1},{c.Position.Z:0.1}) Axis=({c.Axis.X:0.2},{c.Axis.Y:0.2},{c.Axis.Z:0.2}) Len={c.Length:0.1}");
            }
        }
    }
}
