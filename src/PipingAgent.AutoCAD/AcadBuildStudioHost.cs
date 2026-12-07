using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Microsoft.Win32;
using PipingAgent.AutoCAD.Builder;
using PipingAgent.AutoCAD.Commands;
using PipingAgent.AutoCAD.Session;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Profile;
using PipingAgent.Hosting;
using PipingAgent.Iso;
using PipingAgent.UI;

namespace PipingAgent.AutoCAD
{
    public sealed class AcadBuildStudioHost : IBuildStudioHost
    {
        private readonly CommandContext? _context;

        public AcadBuildStudioHost(CommandContext? context = null)
        {
            _context = context;
        }

        public BatchBuildConfig CreateDefaultBatchConfig()
        {
            var s = AppSettings.Load();
            return new BatchBuildConfig
            {
                OutputDirectory = s.DefaultOutputDirectory ?? AppSettings.DefaultOutputDirectoryPath,
                DefaultDn = s.DefaultDn,
                PipeStandard = s.DefaultPipeStandard,
                OpenOnComplete = s.AutoOpenResult,
                ShowPortMarkers = s.ShowPortMarkers,
                ReadBomAndCutList = s.ReadBomAndCutList,
                MatchContinuations = s.MatchContinuations
            };
        }

        public BuildStudioViewModel CreateViewModel() => new BuildStudioViewModel(this, CreateDefaultBatchConfig());

        private Document? ActiveDoc => Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument ?? _context?.Document;

        public bool HasActiveModel
        {
            get
            {
                var doc = ActiveDoc;
                if (doc == null) return false;
                var session = PluginApp.Sessions?.GetOrCreate(doc);
                return session?.LastResult?.Model != null;
            }
        }

        public string ActiveDrawingName => ActiveDoc?.Name ?? "Chưa có bản vẽ mở";

        public IReadOnlyList<ScannedComponentItem> GetActiveComponents()
        {
            var doc = ActiveDoc;
            if (doc == null) return Array.Empty<ScannedComponentItem>();
            var session = PluginApp.Sessions?.GetOrCreate(doc);
            var model = session?.LastResult?.Model;
            if (model == null) return Array.Empty<ScannedComponentItem>();

            var list = new List<ScannedComponentItem>();
            var idx = 1;

            foreach (var c in model.Components)
            {
                var typeName = c.Type switch
                {
                    "tube_ball_valve" => "Van bi vi sinh",
                    "valve_butterfly" => "Van bướm",
                    "valve_ball" => "Van bi",
                    "valve_gate" => "Van cổng",
                    "valve_globe" => "Van cầu",
                    "valve_check" => "Van một chiều",
                    "valve_relief" => "Van an toàn",
                    "valve" => "Van",
                    "reducer" or "reducer_concentric" => "Côn thu đồng tâm",
                    "reducer_eccentric" => "Côn thu lệch tâm",
                    "flange" => "Mặt bích",
                    "flange_blind" => "Mặt bích mù",
                    "spectacle_blind" => "Bích mù số 8",
                    "strainer" => "Lọc rác",
                    "expansion_joint" => "Khớp giãn nở",
                    "instrument" or "instrument_gauge" => "Thiết bị đo",
                    "union" => "Rắc-co",
                    "bulkhead_union" => "Khớp nối vách",
                    "olet" => "Đầu nối nhánh",
                    "nipple" => "Kép nối",
                    "plug" or "tube_plug" or "cap" => "Nắp bịt",
                    "open_end" => "Đầu chờ",
                    _ => c.Type
                };

                var tag = !string.IsNullOrEmpty(c.Tag) ? c.Tag : (!string.IsNullOrEmpty(c.Type) ? c.Type : c.Id);
                var portsText = c.Attributes != null && c.Attributes.TryGetValue("ports", out var pa) ? pa.Value : $"Ports: A, B (DN{c.Dn})";

                list.Add(new ScannedComponentItem
                {
                    Index = idx++,
                    Id = c.Id,
                    Type = typeName,
                    Tag = tag,
                    Dn = c.Dn,
                    Od = c.Od > 0 ? c.Od : (model.Segments.FirstOrDefault(s => s.Id == c.SegmentId)?.Od ?? (c.Dn > 0 ? PipingAgent.Core.Catalog.ComponentDims.PipeOd(c.Dn) : 0.0)),
                    Length = c.Length,
                    Position = $"{c.Position.X:0.#}, {c.Position.Y:0.#}, {c.Position.Z:0.#}",
                    PortsSummary = portsText
                });
            }

            foreach (var n in model.Nodes)
            {
                if (n.Kind == NodeKind.Elbow)
                {
                    var r = n.Params != null && n.Params.TryGetValue("radius", out var rv) ? rv : 45.0;
                    var ang = n.Params != null && n.Params.TryGetValue("angle", out var av) ? av : 90.0;
                    var dn = n.Segments.Count > 0 ? model.Segments.FirstOrDefault(s => s.Id == n.Segments[0])?.Dn ?? 15 : 15;
                    var od = n.Segments.Count > 0 ? model.Segments.FirstOrDefault(s => s.Id == n.Segments[0])?.Od ?? 12.7 : 12.7;

                    list.Add(new ScannedComponentItem
                    {
                        Index = idx++,
                        Id = n.Id,
                        Type = $"Cút uốn {ang:0}°",
                        Tag = $"BEND_R{r:0}_DN{dn}",
                        Dn = dn,
                        Od = od,
                        Length = r,
                        Position = $"{n.Position.X:0.#}, {n.Position.Y:0.#}, {n.Position.Z:0.#}",
                        PortsSummary = $"R={r:0}mm, Góc={ang:0}° (Ports: TanA, TanB)"
                    });
                }
                else if (n.Kind == NodeKind.Tee)
                {
                    var dn = n.Segments.Count > 0 ? model.Segments.FirstOrDefault(s => s.Id == n.Segments[0])?.Dn ?? 15 : 15;
                    var od = n.Segments.Count > 0 ? model.Segments.FirstOrDefault(s => s.Id == n.Segments[0])?.Od ?? 12.7 : 12.7;
                    var brDn = n.Params != null && n.Params.TryGetValue("branchDn", out var bv) ? (int)bv : dn;

                    list.Add(new ScannedComponentItem
                    {
                        Index = idx++,
                        Id = n.Id,
                        Type = brDn < dn ? "Tê thu (Reducing Tee)" : "Tê đều (Equal Tee)",
                        Tag = $"TEE_DN{dn}" + (brDn < dn ? $"x{brDn}" : ""),
                        Dn = dn,
                        Od = od,
                        Length = n.Params != null && n.Params.TryGetValue("centerToRun", out var ctr) ? ctr * 2 : 50.0,
                        Position = $"{n.Position.X:0.#}, {n.Position.Y:0.#}, {n.Position.Z:0.#}",
                        PortsSummary = $"Ports: RunA, RunB, Branch (DN{brDn})"
                    });
                }
            }

            return list;
        }

        public void UpdateActiveComponent(ScannedComponentItem item)
        {
            var doc = ActiveDoc;
            if (doc == null || item == null) return;
            var session = PluginApp.Sessions?.GetOrCreate(doc);
            var model = session?.LastResult?.Model;
            if (model == null) return;

            var comp = model.Components.FirstOrDefault(c => c.Id == item.Id);
            if (comp != null)
            {
                comp.Tag = item.Tag;
                if (item.Dn > 0) comp.Dn = item.Dn;
                if (item.Od > 0) comp.Od = item.Od;
                if (item.Length > 0) comp.Length = item.Length;
                return;
            }

            var node = model.Nodes.FirstOrDefault(n => n.Id == item.Id);
            if (node != null && node.Params != null)
            {
                if (item.Length > 0 && node.Kind == NodeKind.Elbow) node.Params["radius"] = item.Length;
                if (item.Dn > 0)
                {
                    foreach (var sid in node.Segments)
                    {
                        var seg = model.Segments.FirstOrDefault(s => s.Id == sid);
                        if (seg != null) { seg.Dn = item.Dn; if (item.Od > 0) seg.Od = item.Od; }
                    }
                }
            }
        }

        public BuildStudioResult BuildActiveDrawing(bool intoNewDrawing, bool showPortMarkers)
        {
            var doc = ActiveDoc;
            if (doc == null)
            {
                return new BuildStudioResult { Success = false, Message = "Không tìm thấy bản vẽ AutoCAD đang mở." };
            }

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var session = PluginApp.Sessions?.GetOrCreate(doc);
                var model = session?.LastResult?.Model;
                if (session == null || model == null)
                {
                    // Tự động quét ModelSpace nếu chưa có IR
                    try
                    {
                        var reader = new AcadDrawingReader(doc.Database, tr);
                        var entities = reader.ModelSpace();
                        var catalog = session?.GetCatalog();
                        var runRes = IsoPipeline.RunEntities(entities, doc.Name, 420, 297, catalog, session?.Profile);
                        model = runRes.Model;
                        if (session != null)
                        {
                            session.LastResult = new PipingAgent.Core.Recognition.RecognitionResult
                            {
                                Model = model
                            };
                        }
                    }
                    catch (Exception ex)
                    {
                        return new BuildStudioResult { Success = false, Message = $"Lỗi quét ModelSpace: {ex.Message}" };
                    }
                }

                if (model.Segments.Count == 0 && model.Runs.Count > 0)
                {
                    IsoPipeline.Complete(model, session?.GetCatalog(), session?.Profile);
                }

                if (model.Segments.Count == 0)
                {
                    return new BuildStudioResult { Success = false, Message = "IR chưa có đoạn ống nào để dựng. Kiểm tra lại cao độ hoặc kích thước." };
                }

                var buildOpts = new BuildOptions { ShowPortMarkers = showPortMarkers };
                var plan = BuildCommand.Plan(model, buildOpts, session!);
                if (intoNewDrawing)
                {
                    var outPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "PipingAgent", "Output",
                        $"{Path.GetFileNameWithoutExtension(doc.Name)}-3D.dwg");
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);

                    var actualPath = BuildModelToDwg(model, outPath, session?.GetCatalog(), session?.Profile ?? IsoPipeline.DefaultProfile(), _ => { }, showPortMarkers);
                    tr.Commit();

                    BuildCommand.OpenIfGui(actualPath);

                    return new BuildStudioResult
                    {
                        Success = true,
                        Message = $"Đã dựng và mở bản vẽ mới: {actualPath}",
                        OutputDrawingPath = actualPath,
                        TotalSegments = model.Segments.Count,
                        SucceededFiles = 1
                    };
                }
                else
                {
                    var builder = new AcadBuilder(doc.Database, tr, session!.ScaleToMm, session.GetShapes());
                    var stats = builder.Build(plan, buildOpts);
                    BuildCommand.PresentAs3D(doc.Database, tr, doc.Editor);
                    tr.Commit();
                    doc.Editor.WriteMessage($"\nPiping Agent: đã dựng {stats} vào bản vẽ hiện tại trên layer riêng.");
                    return new BuildStudioResult
                    {
                        Success = true,
                        Message = $"Đã dựng thành công {stats} vào bản vẽ hiện tại.",
                        TotalSegments = model.Segments.Count,
                        SucceededFiles = 1
                    };
                }
            }
        }

        public BuildStudioResult BuildBatch(
            IReadOnlyList<BatchFileItem> items,
            BatchBuildConfig config,
            Action<int, int, string> progress,
            Action<string> log)
        {
            var result = new BuildStudioResult();
            if (items == null || items.Count == 0)
            {
                result.Success = false;
                result.Message = "Danh sách tệp rỗng.";
                return result;
            }

            Directory.CreateDirectory(config.OutputDirectory);
            using (new SilentCadContext())
            {
                var doc = ActiveDoc;
                var session = doc != null ? PluginApp.Sessions?.GetOrCreate(doc) : null;
                var catalog = session?.GetCatalog() ?? PluginApp.Sessions?.Catalog;
                if (catalog == null)
                {
                    try
                    {
                        var bundleCat = ProfileStore.CatalogDirectory;
                        var localCat = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", "catalogs");
                        if (Directory.Exists(bundleCat) || Directory.Exists(localCat))
                        {
                            catalog = CatalogFiles.LoadLayers(bundleCat, localCat);
                        }
                    }
                    catch { }
                }
                var profile = session?.Profile ?? IsoPipeline.DefaultProfile();
                if (!string.IsNullOrWhiteSpace(config.PipeStandard) && !string.Equals(config.PipeStandard, "AUTO", StringComparison.OrdinalIgnoreCase))
                {
                    profile.PipeStandard = config.PipeStandard;
                }

                IsoPipelineResult RunItem(BatchFileItem item) =>
                    IsoPipeline.Run(item.FilePath, catalog, profile, config.ReadBomAndCutList);

                IsoPipelineResult RecognizeItem(BatchFileItem item)
                {
                    var runRes = RunItem(item);
                    if (!string.IsNullOrWhiteSpace(runRes.Page?.OcrFailureMessage))
                    {
                        item.Status = "Lỗi OCR";
                        item.ScanSummary = $"Lỗi OCR ({item.FileName}): {runRes.Page!.OcrFailureMessage}";
                        throw new InvalidOperationException(runRes.Page!.OcrFailureMessage);
                    }
                    EnsureModelDn(runRes, config.DefaultDn, catalog, profile);
                    item.SegmentCount = runRes.Model.Segments.Count;
                    if (!string.IsNullOrWhiteSpace(runRes.Analysis.LineTag))
                    {
                        item.LineTag = runRes.Analysis.LineTag!;
                    }
                    var dnText = runRes.Analysis.Dn > 0 ? $" · DN{runRes.Analysis.Dn}" : string.Empty;
                    item.ScanSummary = $"Tuyến {item.LineTag}{dnText} · {runRes.Model.Segments.Count} đoạn ống 3D · {runRes.Analysis.Bom.Count} hạng mục BOM";
                    item.Status = "Đã nhận diện";
                    return runRes;
                }

                var processedCount = 0;
                var totalCount = items.Count;

                switch (config.AssemblyMode)
                {
                    case BatchAssemblyMode.ActiveDrawing:
                    {
                        log("=== Đang xử lý và dựng trực tiếp vào bản vẽ hiện tại ===");
                        PluginApp.Log?.Info("batch_build_active_drawing_start", new Dictionary<string, object?> { ["itemCount"] = items.Count });
                        var targets = new List<StitchTarget>();
                        foreach (var item in items)
                        {
                            processedCount++;
                            progress(processedCount, totalCount, $"Đang đọc: {item.FileName}...");
                            item.Status = "Đang xử lý...";
                            PluginApp.Log?.Info("batch_item_start", new Dictionary<string, object?> { ["file"] = item.FileName, ["path"] = item.FilePath });
                            try
                            {
                                var runRes = RecognizeItem(item);
                                targets.Add(new StitchTarget
                                {
                                    FilePath = item.FilePath,
                                    SheetName = item.FileName,
                                    SheetNumber = item.SheetNumber,
                                    Model = runRes.Model
                                });
                                log($"  + {item.FileName}: {runRes.Model.Segments.Count} đoạn ống.");
                                PluginApp.Log?.Info("batch_item_recognized", new Dictionary<string, object?> { ["file"] = item.FileName, ["segments"] = runRes.Model.Segments.Count });
                            }
                            catch (Exception ex)
                            {
                                item.Status = "Lỗi: " + ex.Message;
                                log($"  x Lỗi tệp {item.FileName}: {ex.Message}");
                                PluginApp.Log?.Error("batch_item_failed", ex, new Dictionary<string, object?> { ["file"] = item.FileName });
                            }
                        }

                        if (targets.Count > 0)
                        {
                            progress(processedCount, totalCount, "Đang dựng 3D vào bản vẽ hiện tại...");
                            var stitchedModel = targets.Count == 1 ? targets[0].Model : IsoStitcher.StitchContinuous(targets, catalog, profile, config.MatchContinuations);
                            if (stitchedModel.Segments.Count == 0 && stitchedModel.Runs.Count > 0)
                            {
                                IsoPipeline.Complete(stitchedModel, catalog, profile);
                            }

                            if (doc != null)
                            {
                                using (doc.LockDocument())
                                using (var tr = doc.Database.TransactionManager.StartTransaction())
                                {
                                    var buildOpts = new BuildOptions { ShowPortMarkers = config.ShowPortMarkers };
                                    var plan = BuildPlan.FromModel(stitchedModel, buildOpts);
                                    plan.AddExtras(stitchedModel, buildOpts, PluginApp.Sessions?.Equipment, session?.Profile?.Tolerances.DefaultSectionSize ?? 300, catalog, profile?.FittingStandard ?? "ASME-B16.5", session?.GetPms() ?? PluginApp.Sessions?.Pms, profile, session?.GetShapes() ?? PluginApp.Sessions?.Shapes);
                                    var builder = new AcadBuilder(doc.Database, tr, 1.0, session?.GetShapes() ?? PluginApp.Sessions?.Shapes);
                                    var stats = builder.Build(plan, buildOpts);
                                    BuildCommand.PresentAs3D(doc.Database, tr, doc.Editor);
                                    tr.Commit();
                                    log($"✓ Đã dựng thành công {stats} vào bản vẽ hiện tại!");
                                    PluginApp.Log?.Info("batch_build_active_drawing_success", new Dictionary<string, object?> { ["stats"] = stats.ToString(), ["segments"] = stitchedModel.Segments.Count });
                                    result.Message = $"Đã dựng {stats} vào bản vẽ hiện tại.";
                                }
                            }
                            foreach (var item in items) item.Status = "Hoàn tất";
                            result.TotalSegments = stitchedModel.Segments.Count;
                            result.SucceededFiles = items.Count(i => i.Status == "Hoàn tất");
                            result.Success = true;
                        }
                        break;
                    }

                    case BatchAssemblyMode.GroupByLine:
                    {
                        var groups = items.GroupBy(i => i.LineTag).ToList();
                        PluginApp.Log?.Info("batch_build_groupbyline_start", new Dictionary<string, object?> { ["groupCount"] = groups.Count, ["itemCount"] = items.Count });
                        foreach (var g in groups)
                        {
                            var lineTag = g.Key;
                            log($"=== Đang xử lý tuyến: {lineTag} ({g.Count()} tờ) ===");
                            var targets = new List<StitchTarget>();

                            foreach (var item in g.OrderBy(x => x.SheetNumber))
                            {
                                processedCount++;
                                progress(processedCount, totalCount, $"Đang đọc: {item.FileName}...");
                                item.Status = "Đang xử lý...";
                                PluginApp.Log?.Info("batch_item_start", new Dictionary<string, object?> { ["file"] = item.FileName, ["lineTag"] = lineTag });

                                try
                                {
                                    var runRes = RecognizeItem(item);
                                    targets.Add(new StitchTarget
                                    {
                                        FilePath = item.FilePath,
                                        SheetName = item.FileName,
                                        SheetNumber = item.SheetNumber,
                                        Model = runRes.Model
                                    });
                                    log($"  + {item.FileName}: {runRes.Model.Segments.Count} đoạn ống, {runRes.Model.Runs.Count} phân đoạn.");
                                    PluginApp.Log?.Info("batch_item_recognized", new Dictionary<string, object?> { ["file"] = item.FileName, ["segments"] = runRes.Model.Segments.Count, ["runs"] = runRes.Model.Runs.Count });
                                }
                                catch (Exception ex)
                                {
                                    item.Status = "Lỗi: " + ex.Message;
                                    log($"  x Lỗi tệp {item.FileName}: {ex.Message}");
                                    PluginApp.Log?.Error("batch_item_failed", ex, new Dictionary<string, object?> { ["file"] = item.FileName });
                                }
                            }

                            if (targets.Count > 0)
                            {
                                progress(processedCount, totalCount, $"Đang ghép nối và dựng 3D tuyến {lineTag}...");
                                var stitchedModel = IsoStitcher.StitchContinuous(targets, catalog, profile, config.MatchContinuations);
                                var outPath = Path.Combine(config.OutputDirectory, $"{lineTag}-3D.dwg");

                                var actualOutPath = BuildModelToDwg(stitchedModel, outPath, catalog, profile, log, config.ShowPortMarkers);
                                foreach (var item in g)
                                {
                                    item.OutputPath = actualOutPath;
                                    item.Status = "Hoàn tất";
                                }

                                result.GeneratedDrawingPaths.Add(actualOutPath);
                                result.TotalSegments += stitchedModel.Segments.Count;

                                if (config.OpenOnComplete && g == groups.First())
                                {
                                    BuildCommand.OpenIfGui(actualOutPath);
                                }
                            }
                        }
                        result.SucceededFiles = items.Count(i => i.Status == "Hoàn tất");
                        result.Success = result.SucceededFiles > 0;
                        break;
                    }

                    case BatchAssemblyMode.MergeAll:
                    {
                        log("=== Đang gộp toàn bộ tệp vào một bản vẽ 3D duy nhất ===");
                        PluginApp.Log?.Info("batch_build_mergeall_start", new Dictionary<string, object?> { ["itemCount"] = items.Count });
                        var targets = new List<StitchTarget>();

                        foreach (var item in items)
                        {
                            processedCount++;
                            progress(processedCount, totalCount, $"Đang đọc: {item.FileName}...");
                            item.Status = "Đang xử lý...";
                            PluginApp.Log?.Info("batch_item_start", new Dictionary<string, object?> { ["file"] = item.FileName });

                            try
                            {
                                var runRes = RecognizeItem(item);
                                targets.Add(new StitchTarget
                                {
                                    FilePath = item.FilePath,
                                    SheetName = item.FileName,
                                    SheetNumber = item.SheetNumber,
                                    Model = runRes.Model
                                });
                                log($"  + {item.FileName}: {runRes.Model.Segments.Count} đoạn ống.");
                                PluginApp.Log?.Info("batch_item_recognized", new Dictionary<string, object?> { ["file"] = item.FileName, ["segments"] = runRes.Model.Segments.Count });
                            }
                            catch (Exception ex)
                            {
                                item.Status = "Lỗi: " + ex.Message;
                                log($"  x Lỗi tệp {item.FileName}: {ex.Message}");
                                PluginApp.Log?.Error("batch_item_failed", ex, new Dictionary<string, object?> { ["file"] = item.FileName });
                            }
                        }

                        if (targets.Count > 0)
                        {
                            progress(processedCount, totalCount, "Đang ghép nối toàn bộ mô hình...");
                            var stitchedModel = IsoStitcher.StitchContinuous(targets, catalog, profile, config.MatchContinuations);
                            var outPath = Path.Combine(config.OutputDirectory, "Piping-System-3D.dwg");
                            var actualOutPath = BuildModelToDwg(stitchedModel, outPath, catalog, profile, log, config.ShowPortMarkers);

                            foreach (var item in items)
                            {
                                item.OutputPath = actualOutPath;
                                item.Status = "Hoàn tất";
                            }

                            result.GeneratedDrawingPaths.Add(actualOutPath);
                            result.TotalSegments += stitchedModel.Segments.Count;

                            if (config.OpenOnComplete)
                            {
                                BuildCommand.OpenIfGui(actualOutPath);
                            }
                        }
                        result.SucceededFiles = items.Count(i => i.Status == "Hoàn tất");
                        result.Success = result.SucceededFiles > 0;
                        break;
                    }

                    case BatchAssemblyMode.Separate:
                    {
                        PluginApp.Log?.Info("batch_build_separate_start", new Dictionary<string, object?> { ["itemCount"] = items.Count });
                        foreach (var item in items)
                        {
                            processedCount++;
                            progress(processedCount, totalCount, $"Đang dựng {item.FileName}...");
                            item.Status = "Đang xử lý...";
                            PluginApp.Log?.Info("batch_item_start", new Dictionary<string, object?> { ["file"] = item.FileName });

                            try
                            {
                                var runRes = RecognizeItem(item);
                                var baseName = Path.GetFileNameWithoutExtension(item.FilePath);
                                var outPath = Path.Combine(config.OutputDirectory, $"{baseName}-3D.dwg");

                                var actualOutPath = BuildModelToDwg(runRes.Model, outPath, catalog, profile, log, config.ShowPortMarkers);
                                item.OutputPath = actualOutPath;
                                item.Status = "Hoàn tất";
                                log($"✓ Đã dựng xong {item.FileName} -> {actualOutPath}");
                                PluginApp.Log?.Info("batch_item_success", new Dictionary<string, object?> { ["file"] = item.FileName, ["outPath"] = actualOutPath, ["segments"] = runRes.Model.Segments.Count });

                                result.GeneratedDrawingPaths.Add(actualOutPath);
                                result.TotalSegments += runRes.Model.Segments.Count;

                                if (config.OpenOnComplete && item == items.First())
                                {
                                    BuildCommand.OpenIfGui(actualOutPath);
                                }
                            }
                            catch (Exception ex)
                            {
                                item.Status = "Lỗi: " + ex.Message;
                                log($"x Lỗi {item.FileName}: {ex.Message}");
                                PluginApp.Log?.Error("batch_item_failed", ex, new Dictionary<string, object?> { ["file"] = item.FileName });
                            }
                        }
                        result.SucceededFiles = items.Count(i => i.Status == "Hoàn tất");
                        result.Success = result.SucceededFiles > 0;
                        break;
                    }
                }
            }

            return result;
        }

        private static void EnsureModelDn(IsoPipelineResult runRes, int defaultDn, PipeCatalog? catalog, ConventionProfile profile)
        {
            if (runRes.Analysis.Dn == 0 && defaultDn > 0)
            {
                runRes.Analysis.Dn = defaultDn;
            }
            if (defaultDn > 0 && runRes.Model.Runs.Any(r => r.Dn <= 0))
            {
                foreach (var r in runRes.Model.Runs.Where(r => r.Dn <= 0))
                {
                    r.Dn = defaultDn;
                }
                IsoPipeline.Complete(runRes.Model, catalog, profile);
            }
        }

        private string BuildModelToDwg(
            PipingModel model,
            string outPath,
            PipeCatalog? catalog,
            ConventionProfile profile,
            Action<string> log,
            bool showPortMarkers = false)
        {
            if (model.Segments.Count == 0 && model.Runs.Count > 0)
            {
                IsoPipeline.Complete(model, catalog, profile);
            }

            var dir = Path.GetDirectoryName(outPath) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
            var ext = Path.GetExtension(outPath);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".dwg";
            var safeStem = IsoStitcher.SanitizeFileName(Path.GetFileNameWithoutExtension(outPath));
            var actualPath = string.IsNullOrWhiteSpace(dir) ? $"{safeStem}{ext}" : Path.Combine(dir, $"{safeStem}{ext}");

            using (var db = new Database(true, true))
            {
                db.Insunits = ActiveDoc?.Database?.Insunits ?? _context?.Database?.Insunits ?? UnitsValue.Millimeters;
                var previous = HostApplicationServices.WorkingDatabase;
                HostApplicationServices.WorkingDatabase = db;
                try
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var buildOpts = new BuildOptions { ShowPortMarkers = showPortMarkers };
                        var plan = BuildPlan.FromModel(model, buildOpts);
                        plan.AddExtras(model, buildOpts, PluginApp.Sessions?.Equipment, profile?.Tolerances.DefaultSectionSize ?? 300, catalog, profile?.FittingStandard ?? "ASME-B16.5", PluginApp.Sessions?.Pms, profile, PluginApp.Sessions?.Shapes);
                        var builder = new AcadBuilder(db, tr, 1.0, PluginApp.Sessions?.Shapes);
                        var stats = builder.Build(plan, buildOpts);
                        BuildCommand.PresentAs3D(db, tr, null);
                        tr.Commit();

                        void SaveFallback(string warningLog, string metricTag, string? errMsg = null)
                        {
                            var revName = $"{safeStem}_rev{DateTime.Now:HHmmss}{ext}";
                            actualPath = string.IsNullOrWhiteSpace(dir) ? revName : Path.Combine(dir, revName);
                            db.SaveAs(actualPath, DwgVersion.Current);
                            log($"⚠ {warningLog}: {revName} ({stats})");
                            var fields = new Dictionary<string, object?> { ["original"] = outPath, ["fallback"] = actualPath };
                            if (errMsg != null) fields["error"] = errMsg;
                            PluginApp.Log?.Warning(metricTag, fields);
                        }

                        try
                        {
                            db.SaveAs(actualPath, DwgVersion.Current);
                            log($"✓ Đã xuất DWG 3D: {actualPath} ({stats})");
                            if (stats.Failures.Count > 0)
                            {
                                log($"⚠ Có {stats.Failures.Count} phần tử gặp lỗi dựng hình: {string.Join(", ", stats.Failures.Take(3))}");
                            }
                            PluginApp.Log?.Info("dwg_export_success", new Dictionary<string, object?> { ["path"] = actualPath, ["stats"] = stats.ToString() });
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception ex) when (ex.ErrorStatus == Autodesk.AutoCAD.Runtime.ErrorStatus.FilerError)
                        {
                            SaveFallback($"Tệp {Path.GetFileName(actualPath)} đang mở trong AutoCAD hoặc bị khóa. Đã đổi tên lưu thành", "dwg_export_filer_error_fallback");
                        }
                        catch (IOException ioEx)
                        {
                            SaveFallback($"Tệp {Path.GetFileName(actualPath)} bị khóa IO ({ioEx.Message}). Đã đổi tên lưu thành", "dwg_export_io_error_fallback", ioEx.Message);
                        }
                    }
                }
                finally
                {
                    HostApplicationServices.WorkingDatabase = previous;
                }
            }
            return actualPath;
        }

        public void OpenDrawing(string dwgPath)
        {
            BuildCommand.OpenIfGui(dwgPath);
        }

        public void OpenFolder(string folderPath)
        {
            if (Directory.Exists(folderPath))
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = folderPath,
                        UseShellExecute = true
                    });
                }
                catch { }
            }
        }

        public void Present3D()
        {
            try
            {
                var doc = ActiveDoc;
                if (doc != null)
                {
                    using (doc.LockDocument())
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        BuildCommand.PresentAs3D(doc.Database, tr, doc.Editor);
                        tr.Commit();
                    }
                    if (PanelHost.IsGuiAvailable())
                    {
                        BuildCommand.QueueShaded(doc);
                    }
                }
            }
            catch { }
        }

        public string? PickFolder(string? initialFolder)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn thư mục xuất bản vẽ 3D",
                Filter = "Thư mục|*.thisfolderonly",
                FileName = "Chọn thư mục này",
                CheckFileExists = false,
                CheckPathExists = true
            };
            if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder))
            {
                dlg.InitialDirectory = initialFolder;
            }
            if (dlg.ShowDialog() == true)
            {
                return Path.GetDirectoryName(dlg.FileName);
            }
            return null;
        }

        public string[]? PickFiles(string filter)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn tệp bản vẽ Isometric",
                Filter = filter,
                Multiselect = true,
                CheckFileExists = true
            };
            return dlg.ShowDialog() == true ? dlg.FileNames : null;
        }

        public QuickScanInfo? QuickScanFile(string filePath)
        {
            try
            {
                if (filePath.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) && File.Exists(filePath))
                {
                    using (var db = new Database(false, true))
                    {
                        db.ReadDwgFile(filePath, FileOpenMode.OpenForReadAndAllShare, true, null);
                        using (var tr = db.TransactionManager.StartTransaction())
                        {
                            var reader = new AcadDrawingReader(db, tr);
                            var entities = reader.ModelSpace();
                            var quickDwg = IsoPipeline.SummarizeEntities(entities, 420, IsoStitcher.ExtractLineTag(filePath), IsoStitcher.ExtractSheetNumber(filePath));
                            return new QuickScanInfo { LineTag = quickDwg.LineTag, SheetNumber = quickDwg.SheetNumber, Summary = quickDwg.Summary };
                        }
                    }
                }

                var quick = IsoPipeline.QuickScan(filePath);
                return new QuickScanInfo
                {
                    LineTag = quick.LineTag,
                    SheetNumber = quick.SheetNumber,
                    Summary = quick.Summary
                };
            }
            catch
            {
                return null;
            }
        }
    }
}
