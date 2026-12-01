using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class ExportVisualAuditData
    {
        private readonly ITestOutputHelper _output;

        public ExportVisualAuditData(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Export_All_Template_Pdfs_For_Visual_Audit()
        {
            var pdfDir = IsoTestHelper.FindRepoPath("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF");
            var containerDir = IsoTestHelper.FindRepoPath("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1");

            var targetFiles = new List<string>();
            if (pdfDir != null && Directory.Exists(pdfDir))
            {
                targetFiles.AddRange(Directory.GetFiles(pdfDir, "*.pdf"));
            }

            // Thêm các file tubing điển hình trong CONTAINER 1
            if (containerDir != null && Directory.Exists(containerDir))
            {
                var ghe002 = Path.Combine(containerDir, "0.5_T-GHe-002-S6J5-N_SH2-Model.pdf");
                var ghe004 = Path.Combine(containerDir, "0.5_T-GHe-004-S6G3-N-Model.pdf");
                if (File.Exists(ghe002)) targetFiles.Add(ghe002);
                if (File.Exists(ghe004)) targetFiles.Add(ghe004);
            }

            var repoDir = IsoTestHelper.FindRepoPath(".");
            var outDir = Path.Combine(repoDir ?? Directory.GetCurrentDirectory(), "scratch", "visual_audit");
            Directory.CreateDirectory(outDir);

            var catalog = IsoPipelineTests.LoadCatalog();
            var equipFile = IsoTestHelper.FindRepoFile("data", "equipment", "generic_box.json");
            var equipment = equipFile != null ? EquipmentFiles.LoadLayers(Path.GetDirectoryName(equipFile)!) : null;

            _output.WriteLine($"Exporting visual audit data for {targetFiles.Count} files to {outDir}...");

            foreach (var pdfPath in targetFiles)
            {
                var baseName = Path.GetFileNameWithoutExtension(pdfPath);
                try
                {
                    var res = IsoPipeline.Run(pdfPath, catalog);
                    var plan = BuildPlan.FromModel(res.Model, new BuildOptions());
                    plan.AddExtras(res.Model, new BuildOptions(), equipment, 300, catalog, "ASME-B16.5");

                    BuildPorts.Compute(plan);
                    var conns = BuildPorts.Connect(plan);
                    var allPorts = plan.Items.SelectMany(i => i.Ports).ToList();
                    var openPorts = allPorts.Where(p => p.MatePort == null).ToList();

                    var auditData = new
                    {
                        FileName = Path.GetFileName(pdfPath),
                        FilePath = pdfPath,
                        LineTag = res.Analysis.LineTag,
                        Dn = res.Analysis.Dn,
                        Pipes = plan.Pipes.Select(p => new
                        {
                            p.IrId,
                            p.Dn,
                            p.Od,
                            Start = new[] { p.Start.X, p.Start.Y, p.Start.Z },
                            End = new[] { p.End.X, p.End.Y, p.End.Z },
                            Length = p.Start.DistanceTo(p.End)
                        }),
                        Elbows = plan.Elbows.Select(e => new
                        {
                            Corner = new[] { e.Corner.X, e.Corner.Y, e.Corner.Z },
                            TangentA = new[] { e.TangentA.X, e.TangentA.Y, e.TangentA.Z },
                            TangentB = new[] { e.TangentB.X, e.TangentB.Y, e.TangentB.Z },
                            Radius = e.Radius,
                            AngleDeg = e.AngleDeg
                        }),
                        Tees = plan.Tees.Select(t => new
                        {
                            Center = new[] { t.Center.X, t.Center.Y, t.Center.Z },
                            RunAxis = new[] { t.RunAxis.X, t.RunAxis.Y, t.RunAxis.Z },
                            BranchDir = new[] { t.BranchDirection.X, t.BranchDirection.Y, t.BranchDirection.Z }
                        }),
                        Components = plan.Components.Select(c => new
                        {
                            c.IrId,
                            c.Type,
                            c.Subtype,
                            c.Dn,
                            Pos = new[] { c.Position.X, c.Position.Y, c.Position.Z },
                            Axis = new[] { c.Axis.X, c.Axis.Y, c.Axis.Z }
                        }),
                        Equipment = plan.EquipmentItems.Select(eq => new
                        {
                            eq.IrId,
                            eq.Tag,
                            eq.Type,
                            Origin = new[] { eq.Origin.X, eq.Origin.Y, eq.Origin.Z }
                        }),
                        OpenPorts = openPorts.Select(op => new
                        {
                            op.Name,
                            At = new[] { op.At.X, op.At.Y, op.At.Z },
                            Dir = new[] { op.Direction.X, op.Direction.Y, op.Direction.Z }
                        }),
                        TotalPorts = allPorts.Count,
                        OpenPortCount = openPorts.Count,
                        Connections = conns.Count,
                        Bom = res.Analysis.Bom.Select(b => new { b.Item, b.Type, b.Description, b.Size, b.Dn })
                    };

                    var jsonPath = Path.Combine(outDir, $"{baseName}.json");
                    File.WriteAllText(jsonPath, JsonSerializer.Serialize(auditData, new JsonSerializerOptions { WriteIndented = true }));
                    _output.WriteLine($"[OK] {baseName}: Pipes={plan.Pipes.Count}, Elbows={plan.Elbows.Count}, OpenPorts={openPorts.Count}");
                }
                catch (Exception ex)
                {
                    _output.WriteLine($"[ERR] {baseName}: {ex.Message}");
                }
            }
        }
    }
}
