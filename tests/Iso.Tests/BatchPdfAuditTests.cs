using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using Xunit;
using Xunit.Abstractions;

namespace Iso.Tests
{
    public class BatchPdfAuditTests
    {
        private readonly ITestOutputHelper _output;

        public BatchPdfAuditTests(ITestOutputHelper output)
        {
            _output = output;
        }

        public class AuditReportItem
        {
            public string FileName { get; set; } = string.Empty;
            public string LineTag { get; set; } = string.Empty;
            public int Dn { get; set; }
            public int BomRows { get; set; }
            public int Anchors { get; set; }
            public int ElevConstraints { get; set; }
            public int UnassignedDims { get; set; }
            public int Runs { get; set; }
            public int Nodes { get; set; }
            public int Pipes { get; set; }
            public int Elbows { get; set; }
            public int Tees { get; set; }
            public int Components { get; set; }
            public int Equipment { get; set; }
            public int Connections { get; set; }
            public int OpenPorts { get; set; }
            public int ExpectedOpenPorts { get; set; }
            public int Skipped { get; set; }
            public int CheckOk { get; set; }
            public int CheckGap { get; set; }
            public int CheckWarn { get; set; }
            public string Status { get; set; } = "OK";
            public string ErrorMessage { get; set; } = string.Empty;
        }

        [Fact]
        public void Audit_All_Pdf_Drawings()
        {
            var sampleFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "PDF-20261118T082333Z-1-001", "PDF", "LIN-25A-1147-02.pdf");
            Assert.True(File.Exists(sampleFile), "Sample PDF file must exist");
            var pdfDir = Path.GetDirectoryName(sampleFile)!;

            var catalog = IsoPipelineTests.LoadCatalog();
            var pdfFiles = Directory.GetFiles(pdfDir, "*.pdf").OrderBy(f => Path.GetFileName(f)).ToList();
            _output.WriteLine($"Found {pdfFiles.Count} PDF files in {pdfDir}");

            var reports = new List<AuditReportItem>();

            foreach (var file in pdfFiles)
            {
                var name = Path.GetFileName(file);
                var item = new AuditReportItem { FileName = name };
                try
                {
                    var result = IsoPipeline.Run(file, catalog);
                    item.LineTag = result.Analysis.LineTag;
                    item.Dn = result.Analysis.Dn;
                    item.BomRows = result.Analysis.Bom.Count;
                    item.Anchors = result.Analysis.Anchors.Count;
                    item.ElevConstraints = result.Analysis.ElevationConstraints.Count;
                    item.UnassignedDims = result.Analysis.UnassignedDimensions.Count;
                    item.Runs = result.Model.Runs.Count;
                    item.Nodes = result.Model.Nodes.Count;

                    var plan = BuildPlan.FromModel(result.Model, new BuildOptions());
                    plan.AddExtras(result.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");

                    item.Pipes = plan.Pipes.Count;
                    item.Elbows = plan.Elbows.Count;
                    item.Tees = plan.Tees.Count;
                    item.Components = plan.Components.Count;
                    item.Skipped = plan.Skipped.Count;

                    item.CheckOk = result.Extraction.Checks.Count(c => c.Status == "ok");
                    item.CheckGap = result.Extraction.Checks.Count(c => c.Status == "gap");
                    item.CheckWarn = result.Extraction.Checks.Count(c => c.Status == "warn");
                    item.Status = "PASS";
                }
                catch (Exception ex)
                {
                    item.Status = "FAIL";
                    item.ErrorMessage = ex.Message;
                }
                reports.Add(item);
            }

            _output.WriteLine("\n=== BATCH AUDIT RESULTS TABLE ===");
            _output.WriteLine("| File | LineTag | DN | BOM | Anchors | Elevs | Runs | Pipes | Elbows | Tees | Comps | Unassigned | Status |");
            _output.WriteLine("| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |");
            foreach (var r in reports)
            {
                _output.WriteLine($"| {r.FileName} | {r.LineTag} | {r.Dn} | {r.BomRows} | {r.Anchors} | {r.ElevConstraints} | {r.Runs} | {r.Pipes} | {r.Elbows} | {r.Tees} | {r.Components} | {r.UnassignedDims} | {r.Status} |");
                if (r.Status == "FAIL")
                {
                    _output.WriteLine($"  -> ERROR: {r.ErrorMessage}");
                }
            }

            Assert.All(reports, r => Assert.Equal("PASS", r.Status));
        }

        [Fact]
        public void Audit_Container1_Tubing_All()
        {
            var sampleFile = IsoTestHelper.FindRepoFile("docs", "dataTemplate", "CONTAINER 1-20261118T082526Z-1-001", "CONTAINER 1", "0.5_T-AIR-001-S3H3-N_SH1-Model.pdf");
            Assert.True(File.Exists(sampleFile), "Sample file must exist");
            var containerDir = Path.GetDirectoryName(sampleFile)!;

            var catalog = IsoPipelineTests.LoadCatalog();
            var pdfFiles = Directory.GetFiles(containerDir, "*.pdf").OrderBy(f => Path.GetFileName(f)).ToList();
            _output.WriteLine($"Auditing ALL {pdfFiles.Count} tubing drawings from Container 1...");

            var reports = new List<AuditReportItem>();
            foreach (var file in pdfFiles)
            {
                var name = Path.GetFileName(file);
                var item = new AuditReportItem { FileName = name };
                try
                {
                    var result = IsoPipeline.Run(file, catalog);
                    item.LineTag = result.Analysis.LineTag;
                    item.Dn = result.Analysis.Dn;
                    item.BomRows = result.Analysis.Bom.Count;
                    item.Anchors = result.Analysis.Anchors.Count;
                    item.ElevConstraints = result.Analysis.ElevationConstraints.Count;
                    item.UnassignedDims = result.Analysis.UnassignedDimensions.Count;
                    item.Runs = result.Model.Runs.Count;
                    item.Nodes = result.Model.Nodes.Count;

                    var plan = BuildPlan.FromModel(result.Model, new BuildOptions());
                    plan.AddExtras(result.Model, new BuildOptions(), null, 300, catalog, "ASME-B16.5");

                    item.Pipes = plan.Pipes.Count;
                    item.Elbows = plan.Elbows.Count;
                    item.Tees = plan.Tees.Count;
                    item.Components = plan.Components.Count;
                    item.Equipment = plan.EquipmentItems.Count;
                    item.Skipped = plan.Skipped.Count;

                    BuildPorts.Compute(plan);
                    var conns = BuildPorts.Connect(plan);
                    var allPorts = plan.Items.SelectMany(i => i.Ports).ToList();
                    var openPorts = allPorts.Where(p => p.MatePort == null).ToList();
                    item.Connections = conns.Count;
                    item.OpenPorts = openPorts.Count;
                    // Đường ống chuẩn: 2 đầu mút chính + 1 đầu mỗi nhánh rẽ Tê
                    item.ExpectedOpenPorts = (plan.Pipes.Count > 0 || plan.Elbows.Count > 0) ? (2 + plan.Tees.Count) : 0;

                    item.CheckOk = result.Extraction.Checks.Count(c => c.Status == "ok");
                    item.CheckGap = result.Extraction.Checks.Count(c => c.Status == "gap");
                    item.CheckWarn = result.Extraction.Checks.Count(c => c.Status == "warn");

                    if (item.Equipment > 0)
                    {
                        item.Status = "WARN_EQUIP";
                    }
                    else if (item.OpenPorts > item.ExpectedOpenPorts + 1)
                    {
                        item.Status = "WARN_PORTS";
                    }
                    else
                    {
                        item.Status = "PASS";
                    }
                }
                catch (Exception ex)
                {
                    item.Status = "FAIL";
                    item.ErrorMessage = ex.Message;
                }
                reports.Add(item);
            }

            var passCount = reports.Count(r => r.Status == "PASS");
            var warnPortCount = reports.Count(r => r.Status == "WARN_PORTS");
            var warnEquipCount = reports.Count(r => r.Status == "WARN_EQUIP");
            var failCount = reports.Count(r => r.Status == "FAIL");
            _output.WriteLine($"\n=== AUDIT SUMMARY: {passCount}/{reports.Count} PERFECT PASS ({(double)passCount / reports.Count * 100:F1}%), {warnPortCount} WARN_PORTS, {warnEquipCount} WARN_EQUIP, {failCount} FAILED ===");

            var problematic = reports.Where(r => r.Status != "PASS").ToList();
            if (problematic.Count > 0)
            {
                _output.WriteLine("\n=== PROBLEMATIC FILES ===");
                _output.WriteLine("| File | LineTag | Pipes | Elbows | Tees | Comps | Equip | OpenPorts | Expected | Status | Error |");
                _output.WriteLine("| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :--- |");
                foreach (var p in problematic)
                {
                    _output.WriteLine($"| {p.FileName} | {p.LineTag} | {p.Pipes} | {p.Elbows} | {p.Tees} | {p.Components} | {p.Equipment} | {p.OpenPorts} | {p.ExpectedOpenPorts} | {p.Status} | {p.ErrorMessage} |");
                }
            }

            _output.WriteLine("\n=== TUBING AUDIT RESULTS TABLE (First 20) ===");
            _output.WriteLine("| File | LineTag | DN | BOM | Anchors | Runs | Pipes | Elbows | Tees | Comps | OpenPorts | Status |");
            _output.WriteLine("| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |");
            foreach (var r in reports.Take(20))
            {
                _output.WriteLine($"| {r.FileName} | {r.LineTag} | {r.Dn} | {r.BomRows} | {r.Anchors} | {r.Runs} | {r.Pipes} | {r.Elbows} | {r.Tees} | {r.Components} | {r.OpenPorts} | {r.Status} |");
            }
        }
    }
}
