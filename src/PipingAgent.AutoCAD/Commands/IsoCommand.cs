using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using PipingAgent.Core.Ir;
using PipingAgent.Iso;

namespace PipingAgent.AutoCAD.Commands
{
    /// <summary>
    /// PA_ISO: đọc một tờ isometric ISOGEN DWG, DXF hoặc PDF ngay trong AutoCAD, I1 và I3. Bước 1 kiểm kê và ghi
    /// <c>&lt;tên&gt;.kiem-ke.md</c> cạnh tờ; bước 2 chỉ nạp IR vào phiên để PA_BUILD dựng khi kiểm kê không còn khoảng trống,
    /// trừ khi người dùng chọn Dungvan. Enter không nhập đường dẫn thì lấy chính bản vẽ đang mở, để mở tờ ISO rồi gõ PA_ISO, PA_BUILD.
    /// </summary>
    public sealed class IsoCommand : CommandBase
    {
        protected override string Name => "PA_ISO";

        [CommandMethod("PA_ISO")]
        public void Iso() => Execute();

        protected override void Run(CommandContext context)
        {
            var session = PluginApp.Sessions?.GetOrCreate(context.Document);
            if (session == null) return;

            var current = context.Document.Name;
            var docFileName = Path.GetFileName(current);
            var promptStr = $"\nĐường dẫn tờ isometric DWG, DXF hoặc PDF <Enter = Bản vẽ đang mở ({docFileName})>: ";
            var answer = context.Editor.GetString(new PromptStringOptions(promptStr) { AllowSpaces = true });
            if (answer.Status != PromptStatus.OK && answer.Status != PromptStatus.None) return;
            var rawInput = answer.StringResult?.Trim().Trim('"');

            IsoPipelineResult run;
            string effectivePath;
            if (string.IsNullOrWhiteSpace(rawInput) || rawInput.Equals(current, StringComparison.OrdinalIgnoreCase) || rawInput.Equals(docFileName, StringComparison.OrdinalIgnoreCase))
            {
                // Đọc trực tiếp từ ModelSpace bản vẽ AutoCAD đang mở
                effectivePath = current;
                context.Write($"Piping Agent: đang đọc trực tiếp ModelSpace của bản vẽ {docFileName}...");
                var reader = new AcadDrawingReader(context.Document.Database, context.Transaction);
                var entities = reader.ModelSpace();
                if (entities.Count == 0)
                {
                    context.Write("Piping Agent: ModelSpace hiện tại chưa có đối tượng hình học nào. Nếu đã import PDF, hãy kiểm tra lại layer hoặc zoom all.");
                    return;
                }
                var bounds = entities.Where(e => e.Bounds.HasValue).Select(e => e.Bounds!.Value).ToList();
                var width = bounds.Count > 0 ? Math.Max(500, bounds.Max(b => b.Max.X) - bounds.Min(b => b.Min.X)) : 1000.0;
                var height = bounds.Count > 0 ? Math.Max(500, bounds.Max(b => b.Max.Y) - bounds.Min(b => b.Min.Y)) : 1000.0;
                run = IsoPipeline.RunEntities(entities, docFileName, width, height, PluginApp.Sessions?.Catalog);
            }
            else
            {
                effectivePath = Path.GetFullPath(rawInput);
                if (!File.Exists(effectivePath))
                {
                    context.Write($"Piping Agent: không thấy tệp {effectivePath}. Lưu bản vẽ đang mở hoặc nhập đường dẫn đầy đủ.");
                    return;
                }
                run = IsoPipeline.Run(effectivePath, PluginApp.Sessions?.Catalog);
            }

            var r = run.Analysis;
            if (!run.Isogen && r.Segments.Count == 0)
            {
                context.Write("Piping Agent: Bản vẽ không có đặc trưng Isometric ISOGEN. Nếu đây là bình đồ mặt bằng 2D, hãy dùng lệnh PA_SCAN hoặc PA_CONVERT.");
            }
            context.Write($"Piping Agent: {Path.GetFileName(effectivePath)} {(run.IsDwg ? "DWG/DXF" : "PDF")}{(run.Isogen ? " kiểu ISOGEN" : "")}, tuyến {r.LineTag}, DN{r.Dn}, nét ống {r.Segments.Count(s => !s.Bridged)}, góc co {r.Corners}, neo {r.Anchors.Count}.");
            context.Write($"Piping Agent: đồ thị 3D {run.GraphStats}; cấu kiện {run.Model.Components.Count}, bảng vật tư {r.Bom.Count} dòng.");

            string reportPath;
            string irPath;
            var dir = Path.GetDirectoryName(effectivePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                reportPath = IsoPipeline.ReportPathFor(effectivePath);
                irPath = IsoPipeline.IrPathFor(effectivePath);
            }
            else
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent");
                Directory.CreateDirectory(folder);
                var baseName = Path.GetFileNameWithoutExtension(effectivePath);
                reportPath = Path.Combine(folder, baseName + ".kiem-ke.md");
                irPath = Path.Combine(folder, baseName + ".ir.json");
            }

            File.WriteAllText(reportPath, run.Extraction.ToMarkdown());
            var ex = run.Extraction;
            context.Write($"Piping Agent: kiểm kê {(ex.Complete ? "đủ để dựng" : ex.Gaps + " khoảng trống")}, {ex.Warnings} điểm cần xem. Đã ghi {reportPath}.");
            foreach (var c in ex.Checks.Where(c => c.Status != "ok").Take(8))
            {
                context.Write($"  [{(c.Status == "gap" ? "THIẾU" : "xem")}] {c.Group}: {c.Subject}, bản vẽ {c.Expected}, đọc được {c.Found}{(c.Note != null ? ", " + c.Note : "")}");
            }

            foreach (var i in run.Model.Issues.Where(i => i.Severity == Severity.Blocker && i.Status == IssueStatus.Open).Take(5))
            {
                context.Write($"  [chặn] {i.RuleId} {i.Message}");
            }

            if (!ex.Complete)
            {
                // Quy tắc hai bước: còn khoảng trống thì nhắc người dùng nhưng mặc định là nạp để dựng (Dungvan)
                var prompt = new PromptKeywordOptions("\nKiểm kê còn khoảng trống. Vẫn nạp để dựng? [Dungvan/Thoi] <Enter = Dungvan>: ") { AllowNone = true };
                prompt.Keywords.Add("Dungvan");
                prompt.Keywords.Add("Thoi");
                prompt.Keywords.Default = "Dungvan";
                var k = context.Editor.GetKeywords(prompt);
                if (k.Status == PromptStatus.Cancel || (k.Status == PromptStatus.OK && k.StringResult == "Thoi"))
                {
                    context.Write("Piping Agent: chưa nạp IR. Xem bản kiểm kê, bổ sung tờ hoặc sửa, rồi chạy lại PA_ISO.");
                    return;
                }
            }

            if (run.Model.Segments.Count > 0 && run.Model.Segments.All(s => s.Dn <= 0))
            {
                var dnPrompt = new PromptIntegerOptions("\nBản vẽ chưa nhận diện được cỡ ống chính DN. Nhập cỡ DN (ví dụ: 25, 50, 100) <Enter = 25>: ") { AllowNone = true, AllowZero = false, AllowNegative = false };
                dnPrompt.DefaultValue = 25;
                var dnAns = context.Editor.GetInteger(dnPrompt);
                var chosenDn = dnAns.Status == PromptStatus.OK ? dnAns.Value : 25;
                foreach (var s in run.Model.Segments) s.Dn = chosenDn;
                foreach (var r1 in run.Model.Runs) r1.Dn = chosenDn;
                run.Analysis.Dn = chosenDn;
                context.Write($"Piping Agent: đã áp dụng cỡ ống DN{chosenDn} cho toàn tuyến.");
            }

            if (run.Analysis.Anchors.All(a => a.Note != null && a.Note.Contains("tương đối") || !a.HasPlan))
            {
                var anchorPrompt = new PromptStringOptions("\nNhập toạ độ đầu tuyến E, N, EL (ví dụ: 104500, 205600, 102500) <Enter = gốc (0, 0, 0)>: ") { AllowSpaces = true };
                var anchorAns = context.Editor.GetString(anchorPrompt);
                if (anchorAns.Status == PromptStatus.OK && !string.IsNullOrWhiteSpace(anchorAns.StringResult))
                {
                    var parts = anchorAns.StringResult.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3 && double.TryParse(parts[0], out var eVal) && double.TryParse(parts[1], out var nVal) && double.TryParse(parts[2], out var elVal))
                    {
                        var dx = eVal;
                        var dy = nVal;
                        var dz = elVal;
                        foreach (var node in run.Model.Nodes)
                        {
                            node.Position = new PipingAgent.Core.Geometry.Point3(node.Position.X + dx, node.Position.Y + dy, node.Position.Z + dz);
                        }
                        foreach (var r1 in run.Model.Runs)
                        {
                            r1.Elevation.Raw += dz;
                            if (r1.EndElevation.HasValue) r1.EndElevation += dz;
                            for (var i = 0; i < r1.PlanPoints.Count; i++)
                            {
                                r1.PlanPoints[i] = new PipingAgent.Core.Geometry.Point2(r1.PlanPoints[i].X + dx, r1.PlanPoints[i].Y + dy);
                            }
                        }
                        foreach (var cmp in run.Model.Components)
                        {
                            cmp.Position = new PipingAgent.Core.Geometry.Point3(cmp.Position.X + dx, cmp.Position.Y + dy, cmp.Position.Z + dz);
                        }
                        context.Write($"Piping Agent: đã định vị gốc tuyến ống tại E {eVal:0.#}, N {nVal:0.#}, EL {elVal:0.#}.");
                    }
                }
            }

            File.WriteAllText(irPath, PipingAgent.Core.Ir.Json.IrJson.Serialize(run.Model));
            session.StoreIso(run.Model);
            context.Write($"Piping Agent: đã nạp IR {Path.GetFileName(irPath)}: {run.Model.Segments.Count} đoạn ống, {run.Model.Nodes.Count} nút, {run.Model.Components.Count} cấu kiện. Gõ PA_BUILD rồi chọn Hientai hoặc Moi để dựng 3D.");
            context.Log?.Info("iso", new Dictionary<string, object?>
            {
                ["file"] = Path.GetFileName(effectivePath),
                ["isogen"] = run.Isogen,
                ["gaps"] = ex.Gaps,
                ["warnings"] = ex.Warnings,
                ["forced"] = !ex.Complete,
                ["segments"] = run.Model.Segments.Count,
                ["components"] = run.Model.Components.Count,
            });
        }
    }
}
