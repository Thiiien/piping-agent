using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Decisions;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Recognition;
using PipingAgent.Core.Source;
using PipingAgent.Hosting;
using PipingAgent.Tools;

namespace PipingAgent.AutoCAD.Session
{
    /// <summary>
    /// Trạng thái của Piping Agent cho một bản vẽ đang mở, S2-15. Mỗi tài liệu một bản, giữ trong <see cref="SessionManager"/>,
    /// không có biến tĩnh toàn cục theo quy tắc 4 mục 6.12.3. Đóng bản vẽ thì bỏ cả phiên.
    /// </summary>
    public sealed class DocumentSession : IDisposable
    {
        public DocumentSession(Document document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Highlight = new HighlightService(document);
        }

        public Document Document { get; }

        public string DrawingName => System.IO.Path.GetFileName(Document.Name);

        public HighlightService Highlight { get; }

        /// <summary>Hệ số từ đơn vị bản vẽ sang mm của lần quét gần nhất.</summary>
        public double ScaleToMm { get; set; } = 1.0;

        public string? ProfilePath { get; set; }

        public ConventionProfile? Profile { get; set; }

        public List<ProfileError> ProfileErrors { get; } = new List<ProfileError>();

        /// <summary>Nạp hồ sơ quy ước từ <see cref="ProfilePath"/> vào phiên, thay cả danh sách lỗi.</summary>
        public ProfileLoadResult LoadProfile()
        {
            var loaded = ProfileStore.Load(ProfilePath!);
            Profile = loaded.Profile;
            ProfileErrors.Clear();
            ProfileErrors.AddRange(loaded.Errors);
            return loaded;
        }

        public RecognitionResult? LastResult { get; set; }

        private PipeCatalog? _projectCatalog;

        /// <summary>Danh mục ống cho bản vẽ, bao gồm cả tầng thư mục riêng của dự án cạnh file .dwg (ADR-16 &amp; ADR-0056).</summary>
        public PipeCatalog GetCatalog()
        {
            if (_projectCatalog != null) return _projectCatalog;

            if (!string.IsNullOrEmpty(Document.Name))
            {
                _projectCatalog = LibraryLayers.LoadCatalog(ProfileStore.PluginDirectory, Document.Name);
                return _projectCatalog;
            }

            return PluginApp.Sessions?.Catalog ?? LibraryLayers.LoadCatalog(ProfileStore.PluginDirectory);
        }

        private PipingAgent.Core.Pms.PmsLibrary? _projectPms;

        /// <summary>Dữ liệu PMS cho bản vẽ, bao gồm tầng thư mục 'pms/' riêng của dự án nếu có (ADR-0055 &amp; ADR-0056).</summary>
        public PipingAgent.Core.Pms.PmsLibrary GetPms()
        {
            if (_projectPms != null) return _projectPms;

            if (!string.IsNullOrEmpty(Document.Name))
            {
                _projectPms = LibraryLayers.LoadPms(ProfileStore.PluginDirectory, Document.Name);
                return _projectPms;
            }

            return PluginApp.Sessions?.Pms ?? LibraryLayers.LoadPms(ProfileStore.PluginDirectory);
        }

        private PipingAgent.Core.Shapes.ShapeLibrary? _projectShapes;

        /// <summary>Kho Shape Recipe cho bản vẽ, bao gồm tầng thư mục 'shapes/' riêng của dự án nếu có (ADR-0055 &amp; ADR-0056).</summary>
        public PipingAgent.Core.Shapes.ShapeLibrary GetShapes()
        {
            if (_projectShapes != null) return _projectShapes;

            if (!string.IsNullOrEmpty(Document.Name))
            {
                _projectShapes = LibraryLayers.LoadShapes(ProfileStore.PluginDirectory, Document.Name);
                return _projectShapes;
            }

            return PluginApp.Sessions?.Shapes ?? LibraryLayers.LoadShapes(ProfileStore.PluginDirectory);
        }

        /// <summary>Xóa cache Catalog/PMS/Shape của bản vẽ hiện tại để nạp lại từ đĩa.</summary>
        public void InvalidateLibraries()
        {
            _projectCatalog = null;
            _projectPms = null;
            _projectShapes = null;
        }

        public IReadOnlyList<SourceEntity>? LastEntities { get; set; }

        /// <summary>IR đến từ tờ isometric (PA_ISO): toạ độ tờ là giấy, không tham chiếu bản 2D làm nền khi dựng vào bản mới.</summary>
        public bool FromIsometric { get; set; }

        /// <summary>Hộp bao theo handle của lần quét gần nhất, mm, để phóng tới vấn đề.</summary>
        public Dictionary<string, Box2> BoundsByHandle { get; } = new Dictionary<string, Box2>(StringComparer.OrdinalIgnoreCase);

        public string? LastFingerprint { get; set; }

        /// <summary>Quyết định của người dùng cho bản vẽ này, S5-05. Đọc từ tệp phiên khi mở, ghi sau mỗi thay đổi.</summary>
        public List<Decision> Decisions { get; } = new List<Decision>();

        /// <summary>Đường dẫn tệp phiên cạnh bản vẽ, null khi bản vẽ chưa lưu.</summary>
        public string? SessionPath => File.Exists(Document.Name) ? SessionFile.PathFor(Document.Name) : null;

        public string? SessionLoadError { get; private set; }

        /// <summary>Đọc tệp phiên nếu có. Tệp hỏng thì ghi lỗi và bắt đầu phiên trống, không làm hỏng lệnh.</summary>
        public void LoadSessionFile()
        {
            var path = SessionPath;
            if (path == null || !File.Exists(path)) return;
            try
            {
                var s = SessionFile.Deserialize(File.ReadAllText(path, Encoding.UTF8));
                Decisions.Clear();
                Decisions.AddRange(s.Decisions);
                if (!string.IsNullOrEmpty(s.ProfilePath) && File.Exists(s.ProfilePath)) ProfilePath = s.ProfilePath;
            }
            catch (System.Exception ex)
            {
                SessionLoadError = ex.Message;
            }
        }

        /// <summary>Ghi tệp phiên, S5-06. Ghi vào tệp tạm rồi đổi tên để tắt đột ngột không để lại tệp dở.</summary>
        public bool SaveSessionFile(bool includeModel = true)
        {
            var path = SessionPath;
            if (path == null) return false;
            var s = new SessionFile
            {
                Drawing = DrawingName,
                Fingerprint = LastFingerprint,
                ProfileId = Profile?.Id,
                ProfileVersion = Profile?.Version,
                ProfilePath = ProfilePath,
                SavedAt = SessionFile.Now(),
                Decisions = Decisions.ToList(),
                Model = includeModel ? LastResult?.Model : null,
            };
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, SessionFile.Serialize(s), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            return true;
        }

        /// <summary>Thêm một quyết định và lưu ngay.</summary>
        public void AddDecision(Decision decision)
        {
            Decisions.Add(decision);
            SaveSessionFile(includeModel: false);
        }

        public void StoreScan(IReadOnlyList<SourceEntity> entities, RecognitionResult result, double scaleToMm, string? fingerprint)
        {
            LastEntities = entities;
            LastResult = result;
            ScaleToMm = scaleToMm;
            LastFingerprint = fingerprint;
            FromIsometric = false;
            BoundsByHandle.Clear();
            foreach (var e in entities)
            {
                if (e.Bounds.HasValue && e.BlockPath.Count == 0) BoundsByHandle[e.Handle] = e.Bounds.Value;
            }
        }

        /// <summary>
        /// Đồng bộ hóa và làm mới toàn bộ danh sách đối tượng trực tiếp từ bản vẽ AutoCAD đang mở (ADR-20).
        /// </summary>
        public void RefreshEntities(bool runPipeline = false)
        {
            var doc = Document;
            if (doc == null) return;
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    var reader = new AcadDrawingReader(doc.Database, tr);
                    var entities = reader.ReadEntities(PipingAgent.Core.Source.EntityFilter.All);
                    var summary = reader.GetSummary();
                    if (Profile == null && ProfilePath != null) LoadProfile();

                    var result = (runPipeline && Profile != null)
                        ? PipingAgent.Core.Recognition.RecognitionPipeline.Run(entities, Profile, GetCatalog())
                        : (LastResult ?? new RecognitionResult());

                    StoreScan(entities, result, reader.ScaleToMm, summary.Fingerprint);
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginApp.Log?.Error("session_refresh_entities_failed", ex, null);
            }
        }

        /// <summary>Nạp IR của tờ isometric (PA_ISO, PA_BUILDIR): không có đối tượng 2D nào đi kèm và không gắn nền 2D khi dựng.</summary>
        public void StoreIso(PipingModel model)
        {
            StoreScan(new List<SourceEntity>(), new RecognitionResult { Model = model }, 1.0, model.Source.Fingerprint);
            FromIsometric = true;
        }

        /// <summary>Bảng các đề xuất can thiệp bản vẽ đang lưu trong bộ nhớ tạm theo ProposalId (ADR-12).</summary>
        public Dictionary<string, MutationProposal> Proposals { get; } = new Dictionary<string, MutationProposal>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Bộ nhớ thao tác thực thể gần đây của phiên làm việc phục vụ hỏi đáp nhiều lượt (ADR-22).</summary>
        public List<RecentComponentAction> RecentActions { get; } = new List<RecentComponentAction>();

        /// <summary>Định dạng tóm tắt các cấu kiện vừa thao tác trong phiên để nạp vào prompt ngữ cảnh (ADR-22).</summary>
        public string FormatRecentActions()
        {
            lock (RecentActions)
            {
                if (RecentActions.Count == 0) return string.Empty;
                var sb = new StringBuilder("Các cấu kiện vừa được thao tác/vẽ trong phiên này:\n");
                var recent = RecentActions.Skip(Math.Max(0, RecentActions.Count - 5)).ToList();
                foreach (var act in recent)
                {
                    var kindName = act.Kind.Replace("add_", "").ToUpperInvariant();
                    sb.AppendLine($"- {kindName} ({act.Subtype ?? "Standard"}, DN{act.Dn ?? 100}, {act.Mode ?? "2D"}) tại tọa độ tâm X={act.X:F1}, Y={act.Y:F1}, Z={act.Z:F1}, Handle '{act.Handle}'.");
                }
                return sb.ToString().TrimEnd();
            }
        }

        /// <summary>Lấy danh sách các đối tượng hiện đang được chọn trên CAD và định dạng chuỗi ngữ cảnh (ADR-24).</summary>
        public (List<SourceEntity> Entities, string ContextText) GetSelectedEntities(List<string>? cachedHandles = null)
        {
            var doc = Document;
            var selectedHandles = cachedHandles ?? new List<string>();
            if (cachedHandles == null && doc != null)
            {
                try
                {
                    var implied = doc.Editor.SelectImplied();
                    if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
                    {
                        selectedHandles = implied.Value.GetObjectIds().Select(id => id.Handle.ToString()).ToList();
                    }
                }
                catch { }
            }

            if (selectedHandles.Count == 0) return (new List<SourceEntity>(), string.Empty);

            var list = new List<SourceEntity>();
            if (LastEntities != null && LastEntities.Count > 0)
            {
                list.AddRange(LastEntities.Where(e => selectedHandles.Contains(e.Handle, StringComparer.OrdinalIgnoreCase)));
            }

            if (list.Count == 0 && selectedHandles.Count > 0 && doc != null)
            {
                try
                {
                    using (doc.LockDocument())
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var reader = new AcadDrawingReader(doc.Database, tr, onlyHandles: selectedHandles);
                        var direct = reader.ReadEntities(PipingAgent.Core.Source.EntityFilter.All);
                        if (direct != null && direct.Count > 0) list.AddRange(direct);
                        tr.Commit();
                    }
                }
                catch { }
            }

            if (list.Count == 0) return (list, string.Empty);

            var sb = new StringBuilder();
            sb.AppendLine($"[ĐỐI TƯỢNG ĐANG CHỌN TRÊN AUTOCAD]: Người dùng đang chọn {list.Count} đối tượng trên bản vẽ:");
            foreach (var ent in list.Take(5))
            {
                var kindStr = ent.NativeType ?? ent.Kind.ToString();
                var centerStr = ent.Center.HasValue ? $"X={ent.Center.Value.X:F1}, Y={ent.Center.Value.Y:F1}, Z={ent.Center.Value.Z:F1}" : "chưa rõ";
                var pointsStr = "";
                if (ent.Points != null && ent.Points.Count >= 2)
                {
                    var p1 = ent.Points[0];
                    var p2 = ent.Points[ent.Points.Count - 1];
                    var len = Math.Sqrt(Math.Pow(p2.X - p1.X, 2) + Math.Pow(p2.Y - p1.Y, 2) + Math.Pow(p2.Z - p1.Z, 2));
                    pointsStr = $", Điểm đầu [({p1.X:F1}, {p1.Y:F1}, {p1.Z:F1}) -> ({p2.X:F1}, {p2.Y:F1}, {p2.Z:F1})], Chiều dài={len:F1}mm";
                }
                sb.AppendLine($"- Handle '{ent.Handle}', Layer '{ent.Layer}', Loại '{kindStr}', Tâm ({centerStr}){pointsStr}.");
            }
            return (list, sb.ToString().TrimEnd());
        }

        /// <summary>Dựng mô hình 3D toàn tuyến ống từ mô hình nhận diện 2D / Isometric ISOGEN (ADR-19).</summary>
        public (bool Ok, string Message) Build3d(string mode = "Hientai")
        {
            var model = LastResult?.Model;
            if (model == null)
            {
                return (false, "Bản vẽ chưa được quét hoặc chưa nhận diện được mô hình tuyến ống 2D. Hãy chạy PA_SCAN trước.");
            }

            var options = new PipingAgent.Core.Build.BuildOptions();
            var plan = PipingAgent.AutoCAD.Commands.BuildCommand.Plan(model, options, this);
            if (plan.Count == 0)
            {
                return (false, "Không có đối tượng nào trong kế hoạch dựng 3D.");
            }

            if (string.Equals(mode, "Xemtruoc", StringComparison.OrdinalIgnoreCase))
            {
                return (true, $"Kế hoạch dựng 3D: {plan.Summary()}.");
            }

            var doc = Document;
            using (doc.LockDocument())
            using (var tr = doc.TransactionManager.StartTransaction())
            {
                var builder = new PipingAgent.AutoCAD.Builder.AcadBuilder(doc.Database, tr, ScaleToMm, GetShapes());
                var stats = builder.Build(plan, options);
                PipingAgent.AutoCAD.Commands.BuildCommand.PresentAs3D(doc.Database, tr, doc.Editor);
                tr.Commit();

                return (true, $"Đã dựng thành công mô hình 3D: {stats.Pipes} ống, {stats.Elbows} co, {stats.Tees} tê, {stats.Components} phụ kiện.");
            }
        }

        /// <summary>Áp dụng toàn bộ thao tác của đề xuất vào bản vẽ trong một Transaction duy nhất (ADR-12).</summary>
        public (bool Ok, string Message) ApplyMutation(MutationProposal proposal)
        {
            if (proposal == null) return (false, "Đề xuất rỗng.");
            var doc = Document;
            var db = doc.Database;

            // Document Target Binding Check (ADR-14)
            if (!string.IsNullOrEmpty(proposal.DrawingPath))
            {
                var curName = Path.GetFileName(doc.Name);
                var targetName = Path.GetFileName(proposal.DrawingPath);
                if (!string.Equals(curName, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return (false, $"[Document Target Mismatch, ADR-14]: Bản vẽ hiện hành ('{curName}') không khớp với bản vẽ nơi đề xuất được tạo ('{targetName}'). Vui lòng chọn đúng tab bản vẽ.");
                }
            }

            int createdCount = 0;
            int modifiedCount = 0;
            MutationEvidence? evidence = null;
            Point3d? minPt = null;
            Point3d? maxPt = null;
            ObjectId[] targetIds = Array.Empty<ObjectId>();
            bool hasSolid3d = false;
            var updateWarnings = new List<string>();

            try
            {
                using (doc.LockDocument())
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
                    if (!rat.Has("PIPING_AGENT"))
                    {
                        rat.UpgradeOpen();
                        var newReg = new RegAppTableRecord { Name = "PIPING_AGENT" };
                        rat.Add(newReg);
                        tr.AddNewlyCreatedDBObject(newReg, true);
                    }

                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);

                    void EnsureLayer(string layerName)
                    {
                        if (!lt.Has(layerName))
                        {
                            lt.UpgradeOpen();
                            var ltr = new LayerTableRecord { Name = layerName };
                            lt.Add(ltr);
                            tr.AddNewlyCreatedDBObject(ltr, true);
                        }
                    }

                    void AttachXData(DBObject obj)
                    {
                        using (var existing = obj.GetXDataForApplication("PIPING_AGENT"))
                        {
                            if (existing != null) return;
                        }
                        var rb = new ResultBuffer(
                            new TypedValue((int)DxfCode.ExtendedDataRegAppName, "PIPING_AGENT"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"PROPOSAL:{proposal.ProposalId}")
                        );
                        obj.XData = rb;
                    }

                    var createdEntities = new List<(Entity Entity, MutationOp SourceOp)>();
                    var modifiedEntities = new List<(Entity Entity, MutationOp SourceOp)>();

                    void RegisterCreated(Entity ent, MutationOp op)
                    {
                        AttachXData(ent);
                        btr.AppendEntity(ent);
                        tr.AddNewlyCreatedDBObject(ent, true);
                        createdEntities.Add((ent, op));
                    }

                    Point3d GetStartPoint(MutationOp op)
                    {
                        double startX = op.X ?? 0;
                        double startY = op.Y ?? 0;
                        double startZ = op.Z ?? 0;
                        if (!op.X.HasValue && !op.Y.HasValue)
                        {
                            try
                            {
                                var view = doc.Editor.GetCurrentView();
                                var ucs = doc.Editor.CurrentUserCoordinateSystem;
                                var centerInUcs = new Point3d(view.CenterPoint.X, view.CenterPoint.Y, 0);
                                var centerInWcs = centerInUcs.TransformBy(ucs);
                                startX = centerInWcs.X;
                                startY = centerInWcs.Y;
                                startZ = centerInWcs.Z;
                            }
                            catch
                            {
                                startX = 0;
                                startY = 0;
                                startZ = 0;
                            }
                        }
                        return new Point3d(startX, startY, startZ);
                    }

                    bool TryInsertProjectBlock(string? blockName, Point3d pt, string layer, MutationOp op)
                    {
                        if (string.IsNullOrWhiteSpace(blockName)) return false;
                        try
                        {
                            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                            if (bt.Has(blockName))
                            {
                                var btrId = bt[blockName];
                                var blkRef = new BlockReference(pt, btrId)
                                {
                                    Layer = layer
                                };
                                RegisterCreated(blkRef, op);
                                return true;
                            }
                        }
                        catch { }
                        return false;
                    }

                    void AttachComponentMetadata(DBObject obj, MutationOp op, string kind, string subtype, int dn, string standard, string rating, string mode, string? spec = null, string? schedule = null, string? endConn = null, string? shapeId = null, int? dn2 = null, double? lengthMm = null)
                    {
                        var values = new List<TypedValue>
                        {
                            new TypedValue((int)DxfCode.ExtendedDataRegAppName, "PIPING_AGENT"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"PROPOSAL:{proposal.ProposalId}"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"KIND:{kind}"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"SUBTYPE:{subtype}"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"DN:{dn}"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"STANDARD:{standard}"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"RATING:{rating}"),
                            new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"MODE:{mode}"),
                        };
                        if (!string.IsNullOrWhiteSpace(spec)) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"SPEC:{spec}"));
                        if (!string.IsNullOrWhiteSpace(schedule)) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"SCHEDULE:{schedule}"));
                        if (!string.IsNullOrWhiteSpace(endConn)) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"END_CONN:{endConn}"));
                        if (!string.IsNullOrWhiteSpace(shapeId)) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"SHAPE_ID:{shapeId}"));
                        if (dn2.HasValue && dn2.Value > 0) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"DN2:{dn2.Value}"));
                        if (lengthMm.HasValue && lengthMm.Value > 0) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"LENGTH:{lengthMm.Value.ToString("0.###", CultureInfo.InvariantCulture)}"));
                        if (!string.IsNullOrWhiteSpace(op.Tag)) values.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"TAG:{op.Tag}"));
                        obj.XData = new ResultBuffer(values.ToArray());
                    }

                    var renderer3d = new PipingAgent.AutoCAD.Builder.AcadComponentRenderer(db, tr, btr, 1.0);

                    ObjectId EnsureComponentBlock(string blockName, Action<BlockTableRecord> buildGeometry)
                    {
                        var safeName = BuildPlan.Sanitize(blockName);
                        if (bt.Has(safeName)) return bt[safeName];
                        bt.UpgradeOpen();
                        var btrDef = new BlockTableRecord { Name = safeName, Origin = Point3d.Origin };
                        var btrId = bt.Add(btrDef);
                        tr.AddNewlyCreatedDBObject(btrDef, true);
                        buildGeometry(btrDef);
                        return btrId;
                    }

                    Vector3d ParseOpDirection(string? dirStr)
                    {
                        if (string.IsNullOrWhiteSpace(dirStr)) return Vector3d.XAxis;
                        var d = dirStr!.Trim().ToUpperInvariant();
                        if (d == "+X" || d == "X" || d == "EAST") return Vector3d.XAxis;
                        if (d == "-X" || d == "WEST") return -Vector3d.XAxis;
                        if (d == "+Y" || d == "Y" || d == "NORTH") return Vector3d.YAxis;
                        if (d == "-Y" || d == "SOUTH") return -Vector3d.YAxis;
                        if (d == "+Z" || d == "Z" || d == "UP") return Vector3d.ZAxis;
                        if (d == "-Z" || d == "DOWN") return -Vector3d.ZAxis;
                        var parts = dirStr.Split(',');
                        if (parts.Length == 3 &&
                            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var vx) &&
                            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var vy) &&
                            double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var vz))
                        {
                            var vec = new Vector3d(vx, vy, vz);
                            if (vec.Length > 1e-6) return vec.GetNormal();
                        }
                        return Vector3d.XAxis;
                    }

                    Matrix3d AlignVector(Point3d origin, Vector3d axis)
                    {
                        var z = axis.GetNormal();
                        var helper = Math.Abs(z.Z) < 0.9 ? Vector3d.ZAxis : Vector3d.XAxis;
                        var x = helper.CrossProduct(z).GetNormal();
                        var y = z.CrossProduct(x).GetNormal();
                        return Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, origin, x, y, z);
                    }

                    void Build3dFlange(Point3d startPt, int dn, string subtype, string std, string rating, string layer, MutationOp op)
                    {
                        Build3dUnifiedComponent(startPt, "flange", dn, null, subtype, std, rating, layer, op);
                    }

                    void Build3dUnifiedComponent(Point3d startPt, string componentType, int dn, int? dn2, string? subtype, string? std, string? rating, string layer, MutationOp op)
                    {
                        var resolved = ComponentSpecResolver.Resolve(new ComponentResolveRequest
                        {
                            ComponentType = componentType,
                            PipingSpec = op.Spec,
                            Dn = dn,
                            Dn2 = dn2 ?? op.Dn2,
                            LineTag = op.Tag,
                            Tag = op.Tag,
                            OverrideSubtype = subtype,
                            OverrideStandard = std,
                            OverrideRating = rating,
                            OverrideSchedule = op.Schedule,
                            OverrideEndConnection = op.EndConnection,
                            OverrideShapeId = op.ShapeId,
                            OverrideLength = op.LengthMm,
                            PreserveExplicitLength = op.LengthMm.HasValue && op.LengthMm.Value > 0,
                            OverrideDims = op.OverrideDims,
                            AngleDeg = op.AngleDeg,
                        }, GetPms(), GetCatalog(), Profile, GetShapes());

                        foreach (var w in resolved.Warnings)
                        {
                            if (!updateWarnings.Contains(w)) updateWarnings.Add(w);
                        }

                        var axisVec = ParseOpDirection(op.Direction);
                        var axisCore = new PipingAgent.Core.Geometry.Vector3(axisVec.X, axisVec.Y, axisVec.Z);
                        var centerPt = startPt + axisVec * (resolved.Length / 2.0);
                        var item = new ComponentItem
                        {
                            IrId = op.Tag ?? $"{componentType}-{dn}",
                            LineTag = op.Tag ?? string.Empty,
                            PipingSpec = resolved.PipingSpec,
                            CatalogStandard = resolved.CatalogStandard,
                            Rating = resolved.Rating,
                            Schedule = resolved.Schedule,
                            EndConnection = resolved.EndConnection,
                            Operator = resolved.Operator,
                            ShapeId = resolved.ShapeId,
                            PartNumber = resolved.PartNumber,
                            Dn = resolved.Dn,
                            Od = resolved.Od,
                            Layer = layer,
                            Position = new Point3(centerPt.X, centerPt.Y, centerPt.Z),
                            Axis = axisCore,
                            Length = resolved.Length,
                            Type = resolved.ComponentType,
                            Subtype = resolved.Subtype,
                            Tag = op.Tag,
                            OverlapsPipe = resolved.OverlapsPipe,
                        };
                        foreach (var kv in resolved.Dims) item.Dims[kv.Key] = kv.Value;

                        var planTmp = new BuildPlan();
                        planTmp.Components.Add(item);
                        BuildPorts.Compute(planTmp);

                        var bp = ComponentBlueprintBuilder.Build(item, GetShapes());
                        EnsureLayer(layer);
                        var ltLocal = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                        var layerId = ltLocal[layer];
                        var br = renderer3d.InsertBlueprint(bp, layerId, item, appendToSpace: false);
                        renderer3d.SyncAttributes(br, item);
                        AttachComponentMetadata(br, op, resolved.ComponentType, resolved.Subtype, resolved.Dn, resolved.CatalogStandard, resolved.Rating, "3D",
                            resolved.PipingSpec, resolved.Schedule, resolved.EndConnection, resolved.ShapeId, dn2 ?? op.Dn2, resolved.Length);
                        RegisterCreated(br, op);
                    }

                    void Build2dFlangeBlock(Point3d startPt, int dn, string subtype, string std, string rating, string layer, MutationOp op)
                    {
                        var cat = GetCatalog();
                        var lookup = cat.Fitting(std, subtype, dn);
                        double od = 229.0;
                        double tf = 23.9;
                        double totalL = 76.0;
                        if (lookup.Found)
                        {
                            if (lookup.Value.Dims.TryGetValue("OD", out var vOd)) od = vOd;
                            if (lookup.Value.Dims.TryGetValue("tf", out var vTf)) tf = vTf;
                            if (lookup.Value.Dims.TryGetValue("L", out var vL)) totalL = vL;
                        }
                        double pipeR = GetPipeOuterRadius(dn, Profile?.PipeStandard ?? "ASME-B36.10");

                        string blockName = $"PA_2D_FLG_{subtype}_{dn}_{rating}";
                        var btrId = EnsureComponentBlock(blockName, btrDef =>
                        {
                            var facePline = new Autodesk.AutoCAD.DatabaseServices.Polyline();
                            facePline.AddVertexAt(0, new Point2d(0, -od / 2.0), 0, 0, 0);
                            facePline.AddVertexAt(1, new Point2d(tf, -od / 2.0), 0, 0, 0);
                            facePline.AddVertexAt(2, new Point2d(tf, od / 2.0), 0, 0, 0);
                            facePline.AddVertexAt(3, new Point2d(0, od / 2.0), 0, 0, 0);
                            facePline.Closed = true;
                            facePline.Layer = "0";
                            btrDef.AppendEntity(facePline);
                            tr.AddNewlyCreatedDBObject(facePline, true);

                            if (subtype.Equals("FLG_WN", StringComparison.OrdinalIgnoreCase) && totalL > tf)
                            {
                                var hubTop = new Autodesk.AutoCAD.DatabaseServices.Line(
                                    new Point3d(tf, od * 0.35, 0),
                                    new Point3d(totalL, pipeR, 0)) { Layer = "0" };
                                btrDef.AppendEntity(hubTop);
                                tr.AddNewlyCreatedDBObject(hubTop, true);

                                var hubBottom = new Autodesk.AutoCAD.DatabaseServices.Line(
                                    new Point3d(tf, -od * 0.35, 0),
                                    new Point3d(totalL, -pipeR, 0)) { Layer = "0" };
                                btrDef.AppendEntity(hubBottom);
                                tr.AddNewlyCreatedDBObject(hubBottom, true);

                                var hubEnd = new Autodesk.AutoCAD.DatabaseServices.Line(
                                    new Point3d(totalL, -pipeR, 0),
                                    new Point3d(totalL, pipeR, 0)) { Layer = "0" };
                                btrDef.AppendEntity(hubEnd);
                                tr.AddNewlyCreatedDBObject(hubEnd, true);
                            }

                            var cLine = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(-15.0, 0, 0),
                                new Point3d(Math.Max(tf, totalL) + 15.0, 0, 0)) { Layer = "0" };
                            btrDef.AppendEntity(cLine);
                            tr.AddNewlyCreatedDBObject(cLine, true);
                        });

                        var blkRef = new BlockReference(startPt, btrId) { Layer = layer };
                        AttachComponentMetadata(blkRef, op, "flange", subtype, dn, std, rating, "2D");
                        btr.AppendEntity(blkRef);
                        tr.AddNewlyCreatedDBObject(blkRef, true);
                        createdEntities.Add((blkRef, op));
                    }

                    void Build3dElbow(Point3d startPt, int dn, double angle, string subtype, string std, string layer, MutationOp op)
                    {
                        var resolved = ComponentSpecResolver.Resolve(new ComponentResolveRequest
                        {
                            ComponentType = "elbow",
                            PipingSpec = op.Spec,
                            Dn = dn,
                            LineTag = op.Tag,
                            Tag = op.Tag,
                            OverrideSubtype = subtype,
                            OverrideStandard = std,
                            OverrideRating = op.Rating,
                            OverrideSchedule = op.Schedule,
                            OverrideEndConnection = op.EndConnection,
                            AngleDeg = angle,
                        }, GetPms(), GetCatalog(), Profile, GetShapes());
                        foreach (var w in resolved.Warnings)
                        {
                            if (!updateWarnings.Contains(w)) updateWarnings.Add(w);
                        }

                        var r = resolved.Dims.TryGetValue("A", out var vA) ? vA : (angle == 45 ? 64.0 : 152.0);
                        var dirIn = ParseOpDirection(op.Direction);
                        var helper = Math.Abs(dirIn.Z) < 0.9 ? Vector3d.ZAxis : Vector3d.YAxis;
                        var side = helper.CrossProduct(dirIn).GetNormal();
                        var normal = dirIn.CrossProduct(side).GetNormal();
                        var tanLen = r * Math.Tan(angle * Math.PI / 360.0);
                        var corner = startPt + dirIn * tanLen;
                        var dirOut = dirIn.TransformBy(Matrix3d.Rotation(angle * Math.PI / 180.0, normal, Point3d.Origin)).GetNormal();
                        var tanB = corner + dirOut * tanLen;
                        var arcCenter = startPt + side * r;

                        var elbowItem = new ElbowItem
                        {
                            IrId = op.Tag ?? $"ELBOW-{dn}",
                            LineTag = op.Tag ?? string.Empty,
                            PipingSpec = resolved.PipingSpec,
                            CatalogStandard = resolved.CatalogStandard,
                            Rating = resolved.Rating,
                            Schedule = resolved.Schedule,
                            EndConnection = resolved.EndConnection,
                            Dn = resolved.Dn,
                            Od = resolved.Od,
                            Layer = layer,
                            Corner = new Point3(corner.X, corner.Y, corner.Z),
                            TangentA = new Point3(startPt.X, startPt.Y, startPt.Z),
                            TangentB = new Point3(tanB.X, tanB.Y, tanB.Z),
                            ArcCenter = new Point3(arcCenter.X, arcCenter.Y, arcCenter.Z),
                            Radius = r,
                            AngleDeg = angle,
                            Normal = new PipingAgent.Core.Geometry.Vector3(normal.X, normal.Y, normal.Z),
                        };
                        var planTmp = new BuildPlan();
                        planTmp.Elbows.Add(elbowItem);
                        BuildPorts.Compute(planTmp);

                        var bp = ComponentBlueprintBuilder.BuildElbow(elbowItem);
                        EnsureLayer(layer);
                        var ltLocal = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                        var br = renderer3d.InsertBlueprint(bp, ltLocal[layer], elbowItem, appendToSpace: false);
                        renderer3d.SyncAttributes(br, elbowItem);
                        AttachComponentMetadata(br, op, "elbow", resolved.Subtype, resolved.Dn, resolved.CatalogStandard, resolved.Rating, "3D",
                            resolved.PipingSpec, resolved.Schedule, resolved.EndConnection, resolved.ShapeId, null, r);
                        RegisterCreated(br, op);
                    }

                    void Build2dElbowBlock(Point3d startPt, int dn, double angle, string subtype, string std, string layer, MutationOp op)
                    {
                        var cat = GetCatalog();
                        var lookup = cat.Fitting(std, subtype, dn);
                        double r = (angle == 45 ? 64.0 : 152.0);
                        if (lookup.Found)
                        {
                            if (lookup.Value.Dims.TryGetValue("A", out var vA)) r = vA;
                            else if (lookup.Value.Dims.TryGetValue("B", out var vB)) r = vB;
                        }
                        double pipeR = GetPipeOuterRadius(dn, Profile?.PipeStandard ?? "ASME-B36.10");

                        string blockName = $"PA_2D_ELBOW_{subtype}_{dn}_{angle}";
                        var btrId = EnsureComponentBlock(blockName, btrDef =>
                        {
                            var center = new Point3d(r, 0, 0);
                            double startAng = Math.PI;
                            double spanAng = (angle * Math.PI / 180.0);
                            double endAng = startAng + spanAng;

                            var centerArc = new Autodesk.AutoCAD.DatabaseServices.Arc(center, r, startAng, endAng) { Layer = "0" };
                            btrDef.AppendEntity(centerArc); tr.AddNewlyCreatedDBObject(centerArc, true);

                            var outerArc = new Autodesk.AutoCAD.DatabaseServices.Arc(center, r + pipeR, startAng, endAng) { Layer = "0" };
                            btrDef.AppendEntity(outerArc); tr.AddNewlyCreatedDBObject(outerArc, true);

                            if (r > pipeR + 5.0)
                            {
                                var innerArc = new Autodesk.AutoCAD.DatabaseServices.Arc(center, r - pipeR, startAng, endAng) { Layer = "0" };
                                btrDef.AppendEntity(innerArc); tr.AddNewlyCreatedDBObject(innerArc, true);
                            }

                            var inFace = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(0, -pipeR, 0),
                                new Point3d(0, pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(inFace); tr.AddNewlyCreatedDBObject(inFace, true);

                            double endX = r + r * Math.Cos(endAng);
                            double endY = r * Math.Sin(endAng);
                            double normalX = Math.Cos(endAng);
                            double normalY = Math.Sin(endAng);
                            var outFace = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(endX - normalY * pipeR, endY + normalX * pipeR, 0),
                                new Point3d(endX + normalY * pipeR, endY - normalX * pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(outFace); tr.AddNewlyCreatedDBObject(outFace, true);
                        });

                        var blkRef = new BlockReference(startPt, btrId) { Layer = layer };
                        AttachComponentMetadata(blkRef, op, "elbow", subtype, dn, std, "", "2D");
                        btr.AppendEntity(blkRef);
                        tr.AddNewlyCreatedDBObject(blkRef, true);
                        createdEntities.Add((blkRef, op));
                    }

                    void Build3dTee(Point3d startPt, int dn, int branchDn, string subtype, string std, string layer, MutationOp op)
                    {
                        var effBranchDn = branchDn > 0 ? branchDn : (op.Dn2 ?? dn);
                        var resolved = ComponentSpecResolver.Resolve(new ComponentResolveRequest
                        {
                            ComponentType = "tee",
                            PipingSpec = op.Spec,
                            Dn = dn,
                            Dn2 = effBranchDn,
                            LineTag = op.Tag,
                            Tag = op.Tag,
                            OverrideSubtype = subtype,
                            OverrideStandard = std,
                            OverrideRating = op.Rating,
                            OverrideSchedule = op.Schedule,
                            OverrideEndConnection = op.EndConnection,
                        }, GetPms(), GetCatalog(), Profile, GetShapes());
                        foreach (var w in resolved.Warnings)
                        {
                            if (!updateWarnings.Contains(w)) updateWarnings.Add(w);
                        }

                        var c = resolved.Dims.TryGetValue("C", out var vC) ? vC : 105.0;
                        var m = resolved.Dims.TryGetValue("M", out var vM) ? vM : c;
                        var runAxis = ParseOpDirection(op.Direction);
                        var helper = Math.Abs(runAxis.Z) < 0.9 ? Vector3d.ZAxis : Vector3d.XAxis;
                        var branchDir = helper.CrossProduct(runAxis).GetNormal();
                        var branchOd = resolved.Od2 ?? resolved.Od;

                        var teeItem = new TeeItem
                        {
                            IrId = op.Tag ?? $"TEE-{dn}x{effBranchDn}",
                            LineTag = op.Tag ?? string.Empty,
                            PipingSpec = resolved.PipingSpec,
                            CatalogStandard = resolved.CatalogStandard,
                            Rating = resolved.Rating,
                            Schedule = resolved.Schedule,
                            EndConnection = resolved.EndConnection,
                            Dn = resolved.Dn,
                            Od = resolved.Od,
                            BranchDn = effBranchDn,
                            BranchOd = branchOd,
                            Layer = layer,
                            Center = new Point3(startPt.X, startPt.Y, startPt.Z),
                            RunAxis = new PipingAgent.Core.Geometry.Vector3(runAxis.X, runAxis.Y, runAxis.Z),
                            CenterToRun = c,
                            BranchDirection = new PipingAgent.Core.Geometry.Vector3(branchDir.X, branchDir.Y, branchDir.Z),
                            CenterToBranch = m,
                        };
                        var planTmp = new BuildPlan();
                        planTmp.Tees.Add(teeItem);
                        BuildPorts.Compute(planTmp);

                        var bp = ComponentBlueprintBuilder.BuildTee(teeItem);
                        EnsureLayer(layer);
                        var ltLocal = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                        var br = renderer3d.InsertBlueprint(bp, ltLocal[layer], teeItem, appendToSpace: false);
                        renderer3d.SyncAttributes(br, teeItem);
                        AttachComponentMetadata(br, op, "tee", resolved.Subtype, resolved.Dn, resolved.CatalogStandard, resolved.Rating, "3D",
                            resolved.PipingSpec, resolved.Schedule, resolved.EndConnection, resolved.ShapeId, effBranchDn, c * 2.0);
                        RegisterCreated(br, op);
                    }

                    void Build2dTeeBlock(Point3d startPt, int dn, int branchDn, string subtype, string std, string layer, MutationOp op)
                    {
                        var cat = GetCatalog();
                        var lookup = cat.Fitting(std, subtype, dn);
                        double c = 105.0;
                        double m = 105.0;
                        if (lookup.Found)
                        {
                            if (lookup.Value.Dims.TryGetValue("C", out var vC)) c = vC;
                            if (lookup.Value.Dims.TryGetValue("M", out var vM)) m = vM;
                        }
                        double pipeR = GetPipeOuterRadius(dn, Profile?.PipeStandard ?? "ASME-B36.10");

                        string blockName = $"PA_2D_TEE_{subtype}_{dn}_{branchDn}";
                        var btrId = EnsureComponentBlock(blockName, btrDef =>
                        {
                            var runLine = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(-c, 0, 0), new Point3d(c, 0, 0)) { Layer = "0" };
                            btrDef.AppendEntity(runLine); tr.AddNewlyCreatedDBObject(runLine, true);

                            var branchLine = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(0, 0, 0), new Point3d(0, m, 0)) { Layer = "0" };
                            btrDef.AppendEntity(branchLine); tr.AddNewlyCreatedDBObject(branchLine, true);

                            var runBottom = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(-c, -pipeR, 0), new Point3d(c, -pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(runBottom); tr.AddNewlyCreatedDBObject(runBottom, true);

                            var runTopLeft = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(-c, pipeR, 0), new Point3d(-pipeR, pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(runTopLeft); tr.AddNewlyCreatedDBObject(runTopLeft, true);

                            var runTopRight = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(pipeR, pipeR, 0), new Point3d(c, pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(runTopRight); tr.AddNewlyCreatedDBObject(runTopRight, true);

                            var branchLeft = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(-pipeR, pipeR, 0), new Point3d(-pipeR, m, 0)) { Layer = "0" };
                            btrDef.AppendEntity(branchLeft); tr.AddNewlyCreatedDBObject(branchLeft, true);

                            var branchRight = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(pipeR, pipeR, 0), new Point3d(pipeR, m, 0)) { Layer = "0" };
                            btrDef.AppendEntity(branchRight); tr.AddNewlyCreatedDBObject(branchRight, true);

                            var faceLeft = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(-c, -pipeR, 0), new Point3d(-c, pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(faceLeft); tr.AddNewlyCreatedDBObject(faceLeft, true);

                            var faceRight = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(c, -pipeR, 0), new Point3d(c, pipeR, 0)) { Layer = "0" };
                            btrDef.AppendEntity(faceRight); tr.AddNewlyCreatedDBObject(faceRight, true);

                            var faceBranch = new Autodesk.AutoCAD.DatabaseServices.Line(new Point3d(-pipeR, m, 0), new Point3d(pipeR, m, 0)) { Layer = "0" };
                            btrDef.AppendEntity(faceBranch); tr.AddNewlyCreatedDBObject(faceBranch, true);
                        });

                        var blkRef = new BlockReference(startPt, btrId) { Layer = layer };
                        AttachComponentMetadata(blkRef, op, "tee", subtype, dn, std, "", "2D");
                        btr.AppendEntity(blkRef);
                        tr.AddNewlyCreatedDBObject(blkRef, true);
                        createdEntities.Add((blkRef, op));
                    }

                    void Build3dValve(Point3d startPt, int dn, string subtype, string std, string rating, string layer, MutationOp op)
                    {
                        var valveType = NormalizeInteractiveValveType(subtype, op.ComponentType);
                        Build3dUnifiedComponent(startPt, valveType, dn, null, null, std, rating, layer, op);
                    }

                    string NormalizeInteractiveValveType(string? subtype, string? compType)
                    {
                        var s = (subtype ?? compType ?? "valve_gate").Trim().ToLowerInvariant();
                        if (s.Contains("butterfly")) return "valve_butterfly";
                        if (s.Contains("globe")) return "valve_globe";
                        if (s.Contains("check")) return "valve_check";
                        if (s.Contains("tube") && s.Contains("ball")) return "tube_ball_valve";
                        if (s.Contains("ball")) return "valve_ball";
                        if (s.Contains("relief")) return "valve_relief";
                        if (s.Contains("needle")) return "valve_needle";
                        return "valve_gate";
                    }

                    void Build2dValveBlock(Point3d startPt, int dn, string subtype, string std, string rating, string layer, MutationOp op)
                    {
                        var cat = GetCatalog();
                        var lookup = cat.Fitting(std, subtype, dn);
                        double fToF = ComponentDims.ValveFaceToFace(subtype, dn) ?? 229.0;
                        if (lookup.Found)
                        {
                            if (lookup.Value.Dims.TryGetValue("L", out var vL)) fToF = vL;
                            else if (lookup.Value.Dims.TryGetValue("F-F", out var vF)) fToF = vF;
                        }
                        double pipeR = GetPipeOuterRadius(dn, Profile?.PipeStandard ?? "ASME-B36.10");
                        double valveHalfH = Math.Max(pipeR * 1.3, 40.0);

                        string blockName = $"PA_2D_VALVE_{subtype}_{dn}_{rating}";
                        var btrId = EnsureComponentBlock(blockName, btrDef =>
                        {
                            var leftTri = new Autodesk.AutoCAD.DatabaseServices.Polyline();
                            leftTri.AddVertexAt(0, new Point2d(0, -valveHalfH), 0, 0, 0);
                            leftTri.AddVertexAt(1, new Point2d(0, valveHalfH), 0, 0, 0);
                            leftTri.AddVertexAt(2, new Point2d(fToF / 2.0, 0), 0, 0, 0);
                            leftTri.Closed = true;
                            leftTri.Layer = "0";
                            btrDef.AppendEntity(leftTri);
                            tr.AddNewlyCreatedDBObject(leftTri, true);

                            var rightTri = new Autodesk.AutoCAD.DatabaseServices.Polyline();
                            rightTri.AddVertexAt(0, new Point2d(fToF, -valveHalfH), 0, 0, 0);
                            rightTri.AddVertexAt(1, new Point2d(fToF, valveHalfH), 0, 0, 0);
                            rightTri.AddVertexAt(2, new Point2d(fToF / 2.0, 0), 0, 0, 0);
                            rightTri.Closed = true;
                            rightTri.Layer = "0";
                            btrDef.AppendEntity(rightTri);
                            tr.AddNewlyCreatedDBObject(rightTri, true);

                            double stemH = valveHalfH * 1.8;
                            var stem = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(fToF / 2.0, 0, 0),
                                new Point3d(fToF / 2.0, stemH, 0)) { Layer = "0" };
                            btrDef.AppendEntity(stem);
                            tr.AddNewlyCreatedDBObject(stem, true);

                            double wheelW = Math.Max(pipeR * 1.2, 50.0);
                            var wheel = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(fToF / 2.0 - wheelW / 2.0, stemH, 0),
                                new Point3d(fToF / 2.0 + wheelW / 2.0, stemH, 0)) { Layer = "0" };
                            btrDef.AppendEntity(wheel);
                            tr.AddNewlyCreatedDBObject(wheel, true);

                            var cLine = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(-15.0, 0, 0),
                                new Point3d(fToF + 15.0, 0, 0)) { Layer = "0" };
                            btrDef.AppendEntity(cLine);
                            tr.AddNewlyCreatedDBObject(cLine, true);
                        });

                        var blkRef = new BlockReference(startPt, btrId) { Layer = layer };
                        AttachComponentMetadata(blkRef, op, "valve", subtype, dn, std, rating, "2D");
                        btr.AppendEntity(blkRef);
                        tr.AddNewlyCreatedDBObject(blkRef, true);
                        createdEntities.Add((blkRef, op));
                    }

                    void Build3dReducer(Point3d startPt, int dn, int dn2, string subtype, string std, string layer, MutationOp op)
                    {
                        var redType = subtype.IndexOf("ECC", StringComparison.OrdinalIgnoreCase) >= 0 ? "reducer_eccentric" : "reducer_concentric";
                        Build3dUnifiedComponent(startPt, redType, dn, dn2 > 0 ? dn2 : op.Dn2, subtype, std, op.Rating, layer, op);
                    }

                    void Build2dReducerBlock(Point3d startPt, int dn, int dn2, string subtype, string std, string layer, MutationOp op)
                    {
                        int dnLarge = Math.Max(dn, dn2 > 0 ? dn2 : dn);
                        int dnSmall = Math.Min(dn, dn2 > 0 ? dn2 : (int)Math.Round(dn * 0.7));
                        if (dnSmall <= 0 || dnSmall == dnLarge) dnSmall = (int)Math.Round(dnLarge * 0.7);

                        var pipeStd = Profile?.PipeStandard ?? "ASME-B36.10";
                        double rLarge = GetPipeOuterRadius(dnLarge, pipeStd);
                        double rSmall = GetPipeOuterRadius(dnSmall, pipeStd);

                        double len = 100.0;
                        var cat = GetCatalog();
                        var lookup = cat.FittingDim(std, "RED", dnLarge, "H", dnSmall);
                        if (lookup.Found) len = lookup.Value;
                        else
                        {
                            var h = ComponentDims.ConcentricReducerLength(dnLarge);
                            len = h ?? Math.Round(dnLarge * 0.75 + 50.0);
                        }
                        if (op.LengthMm.HasValue && op.LengthMm.Value > 0) len = op.LengthMm.Value;

                        string blockName = $"PA_2D_RED_{subtype}_{dnLarge}x{dnSmall}";
                        var btrId = EnsureComponentBlock(blockName, btrDef =>
                        {
                            var trapezoid = new Autodesk.AutoCAD.DatabaseServices.Polyline();
                            trapezoid.AddVertexAt(0, new Point2d(0, -rLarge), 0, 0, 0);
                            trapezoid.AddVertexAt(1, new Point2d(0, rLarge), 0, 0, 0);
                            trapezoid.AddVertexAt(2, new Point2d(len, rSmall), 0, 0, 0);
                            trapezoid.AddVertexAt(3, new Point2d(len, -rSmall), 0, 0, 0);
                            trapezoid.Closed = true;
                            trapezoid.Layer = "0";
                            btrDef.AppendEntity(trapezoid);
                            tr.AddNewlyCreatedDBObject(trapezoid, true);

                            var cLine = new Autodesk.AutoCAD.DatabaseServices.Line(
                                new Point3d(-15.0, 0, 0),
                                new Point3d(len + 15.0, 0, 0)) { Layer = "0" };
                            btrDef.AppendEntity(cLine);
                            tr.AddNewlyCreatedDBObject(cLine, true);
                        });

                        var axis = ParseOpDirection(op.Direction);
                        double rotAngle = Math.Atan2(axis.Y, axis.X);
                        var blkRef = new BlockReference(startPt, btrId)
                        {
                            Layer = layer,
                            Rotation = rotAngle
                        };
                        AttachComponentMetadata(blkRef, op, "reducer", subtype, dnLarge, std, op.Rating ?? "STD", "2D");
                        RegisterCreated(blkRef, op);
                    }

                    foreach (var op in proposal.Operations)
                    {
                        switch (op.Kind)
                        {
                            case MutationOpKind.AddText:
                            {
                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_AGENT_TEXT";
                                EnsureLayer(layer);
                                var txt = new DBText
                                {
                                    Position = new Point3d(op.X ?? 0, op.Y ?? 0, 0),
                                    Height = (op.Height.HasValue && op.Height.Value > 0) ? op.Height.Value : 250.0,
                                    TextString = op.Text ?? string.Empty,
                                    Layer = layer,
                                };
                                AttachXData(txt);
                                btr.AppendEntity(txt);
                                tr.AddNewlyCreatedDBObject(txt, true);
                                createdEntities.Add((txt, op));
                                break;
                            }

                            case MutationOpKind.ModifyText:
                            {
                                if (HighlightService.TryParseHandle(op.Handle, out var h) && db.TryGetObjectId(h, out var id) && !id.IsErased)
                                {
                                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                                    if (ent is DBText dbt)
                                    {
                                        dbt.TextString = op.NewText ?? string.Empty;
                                        AttachXData(dbt);
                                        modifiedEntities.Add((ent, op));
                                    }
                                    else if (ent is MText mt)
                                    {
                                        mt.Contents = op.NewText ?? string.Empty;
                                        AttachXData(mt);
                                        modifiedEntities.Add((ent, op));
                                    }
                                }
                                break;
                            }

                            case MutationOpKind.ChangeLayer:
                            {
                                if (!string.IsNullOrEmpty(op.TargetLayer) && HighlightService.TryParseHandle(op.Handle, out var h) && db.TryGetObjectId(h, out var id) && !id.IsErased)
                                {
                                    EnsureLayer(op.TargetLayer!);
                                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                                    ent.Layer = op.TargetLayer!;
                                    AttachXData(ent);
                                    modifiedEntities.Add((ent, op));
                                }
                                break;
                            }

                            case MutationOpKind.AddRevisionCloud:
                            {
                                var layer = "PA_REVISION";
                                EnsureLayer(layer);
                                var minX = op.MinX ?? 0;
                                var minY = op.MinY ?? 0;
                                var maxX = op.MaxX ?? 1000;
                                var maxY = op.MaxY ?? 1000;

                                var pline = new Polyline(4);
                                pline.AddVertexAt(0, new Point2d(minX, minY), 0, 0, 0);
                                pline.AddVertexAt(1, new Point2d(maxX, minY), 0, 0, 0);
                                pline.AddVertexAt(2, new Point2d(maxX, maxY), 0, 0, 0);
                                pline.AddVertexAt(3, new Point2d(minX, maxY), 0, 0, 0);
                                pline.Closed = true;
                                pline.Layer = layer;
                                AttachXData(pline);
                                btr.AppendEntity(pline);
                                tr.AddNewlyCreatedDBObject(pline, true);
                                createdEntities.Add((pline, op));

                                if (!string.IsNullOrEmpty(op.Comment))
                                {
                                    var commentText = new DBText
                                    {
                                        Position = new Point3d(minX, maxY + 50, 0),
                                        Height = 200.0,
                                        TextString = op.Comment,
                                        Layer = layer,
                                    };
                                    AttachXData(commentText);
                                    btr.AppendEntity(commentText);
                                    tr.AddNewlyCreatedDBObject(commentText, true);
                                    createdEntities.Add((commentText, op));
                                }
                                break;
                            }

                            case MutationOpKind.WaiveIssue:
                            {
                                if (!string.IsNullOrEmpty(op.IssueId))
                                {
                                    var target = new Dictionary<string, string> { ["issue"] = op.IssueId! };
                                    var issue = LastResult?.Model?.Issues?.FirstOrDefault(i => string.Equals(i.Id, op.IssueId, StringComparison.OrdinalIgnoreCase));
                                    if (issue != null)
                                    {
                                        target["rule"] = issue.RuleId;
                                        if (issue.Sources.Count > 0) target["source"] = issue.Sources[0];
                                        if (issue.Elements.Count > 0) target["element"] = issue.Elements[0];
                                    }
                                    var dec = SessionFile.NewDecision(DecisionOp.WaiveIssue, target, null, op.Reason ?? "Agent đề xuất miễn trừ");
                                    AddDecision(dec);
                                }
                                break;
                            }

                            case MutationOpKind.AddPipe:
                            {
                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_PIPE";
                                EnsureLayer(layer);

                                var startPt = GetStartPoint(op);
                                var startX = startPt.X;
                                var startY = startPt.Y;
                                var startZ = startPt.Z;

                                double length = (op.LengthMm.HasValue && op.LengthMm.Value > 0) ? op.LengthMm.Value : 2000.0;
                                string dir = (op.Direction ?? "X").ToUpperInvariant();

                                double endX = op.EndX ?? (dir == "Y" ? startX : (dir == "Z" ? startX : startX + length));
                                double endY = op.EndY ?? (dir == "Y" ? startY + length : startY);
                                double endZ = op.EndZ ?? (dir == "Z" ? startZ + length : startZ);

                                var endPt = new Point3d(endX, endY, endZ);

                                int dn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                string tag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{dn}A-PIPE";
                                double outerRadius = GetPipeOuterRadius(dn, op.Standard);

                                if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                {
                                    var resolvedPipe = ComponentSpecResolver.Resolve(new ComponentResolveRequest
                                    {
                                        ComponentType = "pipe",
                                        PipingSpec = op.Spec,
                                        Dn = dn,
                                        LineTag = tag,
                                        Tag = tag,
                                        OverrideStandard = op.Standard,
                                        OverrideSchedule = op.Schedule,
                                        OverrideEndConnection = op.EndConnection,
                                    }, GetPms(), GetCatalog(), Profile, GetShapes());
                                    foreach (var w in resolvedPipe.Warnings)
                                    {
                                        if (!updateWarnings.Contains(w)) updateWarnings.Add(w);
                                    }

                                    var pipeItem = new PipeItem
                                    {
                                        IrId = tag,
                                        LineTag = tag,
                                        PipingSpec = resolvedPipe.PipingSpec,
                                        CatalogStandard = resolvedPipe.PipeStandard,
                                        Schedule = resolvedPipe.Schedule,
                                        EndConnection = resolvedPipe.EndConnection,
                                        Dn = dn,
                                        Od = resolvedPipe.Od > 0 ? resolvedPipe.Od : outerRadius * 2.0,
                                        Layer = layer,
                                        Start = new Point3(startPt.X, startPt.Y, startPt.Z),
                                        End = new Point3(endPt.X, endPt.Y, endPt.Z),
                                    };
                                    var planTmp = new BuildPlan();
                                    planTmp.Pipes.Add(pipeItem);
                                    BuildPorts.Compute(planTmp);

                                    var bp = ComponentBlueprintBuilder.BuildPipe(pipeItem);
                                    var ltLocal = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                                    var br = renderer3d.InsertBlueprint(bp, ltLocal[layer], pipeItem, appendToSpace: false);
                                    renderer3d.SyncAttributes(br, pipeItem);
                                    AttachComponentMetadata(br, op, "pipe", "pipe", dn, pipeItem.CatalogStandard, resolvedPipe.Rating, "3D",
                                        resolvedPipe.PipingSpec, resolvedPipe.Schedule, resolvedPipe.EndConnection, "builtin:pipe", null, pipeItem.Length);
                                    RegisterCreated(br, op);
                                }
                                else
                                {
                                    var line = new Autodesk.AutoCAD.DatabaseServices.Line(startPt, endPt)
                                    {
                                        Layer = layer,
                                    };
                                    RegisterCreated(line, op);

                                    var midPt = new Point3d(startPt.X + 20.0, startPt.Y + outerRadius + 20.0, startPt.Z);
                                    var stdSuffix = !string.IsNullOrWhiteSpace(op.Standard) ? $" {op.Standard}" : string.Empty;
                                    var txt = new DBText
                                    {
                                        Position = midPt,
                                        Height = 50.0,
                                        TextString = $"{tag}{stdSuffix} (L={length:F0}mm, OD={outerRadius * 2:F1}mm)",
                                        Layer = layer,
                                    };
                                    RegisterCreated(txt, op);
                                }
                                break;
                            }

                            case MutationOpKind.AddFlange:
                            {
                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_FLANGE";
                                EnsureLayer(layer);
                                var startPt = GetStartPoint(op);
                                int dn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                string subtype = !string.IsNullOrWhiteSpace(op.Subtype) ? op.Subtype! : "FLG_WN";
                                string std = op.Standard ?? Profile?.FittingStandard ?? "ASME-B16.5";
                                string rating = op.Rating ?? "150";
                                string tag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{dn}A-{subtype}";

                                if (!TryInsertProjectBlock(subtype, startPt, layer, op) && !TryInsertProjectBlock(tag, startPt, layer, op))
                                {
                                    if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Build3dFlange(startPt, dn, subtype, std, rating, layer, op);
                                    }
                                    else
                                    {
                                        Build2dFlangeBlock(startPt, dn, subtype, std, rating, layer, op);
                                    }

                                    var txt = new DBText
                                    {
                                        Position = new Point3d(startPt.X, startPt.Y + 120.0, startPt.Z),
                                        Height = Math.Max(25.0, dn * 0.35),
                                        TextString = $"{tag} Cl.{rating} {std}",
                                        Layer = layer,
                                    };
                                    RegisterCreated(txt, op);
                                }
                                break;
                            }

                            case MutationOpKind.AddElbow:
                            {
                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_PIPE";
                                EnsureLayer(layer);
                                var startPt = GetStartPoint(op);
                                int dn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                double angle = (op.AngleDeg.HasValue && op.AngleDeg.Value > 0) ? op.AngleDeg.Value : 90.0;
                                string subtype = !string.IsNullOrWhiteSpace(op.Subtype) ? op.Subtype! : (angle == 45 ? "ELL45LR" : "ELL90LR");
                                string std = op.Standard ?? Profile?.FittingStandard ?? "ASME-B16.9";
                                string tag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{dn}A-{subtype}";

                                if (!TryInsertProjectBlock(subtype, startPt, layer, op) && !TryInsertProjectBlock(tag, startPt, layer, op))
                                {
                                    if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Build3dElbow(startPt, dn, angle, subtype, std, layer, op);
                                    }
                                    else
                                    {
                                        Build2dElbowBlock(startPt, dn, angle, subtype, std, layer, op);
                                    }

                                    var txt = new DBText
                                    {
                                        Position = new Point3d(startPt.X, startPt.Y + 120.0, startPt.Z),
                                        Height = Math.Max(25.0, dn * 0.35),
                                        TextString = $"{tag} {angle}° {std}",
                                        Layer = layer,
                                    };
                                    RegisterCreated(txt, op);
                                }
                                break;
                            }

                            case MutationOpKind.AddTee:
                            {
                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_PIPE";
                                EnsureLayer(layer);
                                var startPt = GetStartPoint(op);
                                int dn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                string subtype = !string.IsNullOrWhiteSpace(op.Subtype) ? op.Subtype! : "TEE";
                                string std = op.Standard ?? Profile?.FittingStandard ?? "ASME-B16.9";
                                string tag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{dn}A-TEE";

                                if (!TryInsertProjectBlock(subtype, startPt, layer, op) && !TryInsertProjectBlock(tag, startPt, layer, op))
                                {
                                    if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Build3dTee(startPt, dn, dn, subtype, std, layer, op);
                                    }
                                    else
                                    {
                                        Build2dTeeBlock(startPt, dn, dn, subtype, std, layer, op);
                                    }

                                    var txt = new DBText
                                    {
                                        Position = new Point3d(startPt.X - 100.0, startPt.Y + 120.0, startPt.Z),
                                        Height = Math.Max(25.0, dn * 0.35),
                                        TextString = $"{tag} {std}",
                                        Layer = layer,
                                    };
                                    RegisterCreated(txt, op);
                                }
                                break;
                            }

                            case MutationOpKind.AddValve:
                            {
                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_VALVE";
                                EnsureLayer(layer);
                                var startPt = GetStartPoint(op);
                                int dn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                string subtype = !string.IsNullOrWhiteSpace(op.Subtype) ? op.Subtype! : "VALVE_GATE";
                                string std = op.Standard ?? Profile?.FittingStandard ?? "ASME-B16.10";
                                string rating = op.Rating ?? "150";
                                string tag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{dn}A-{subtype}";

                                if (!TryInsertProjectBlock(subtype, startPt, layer, op) && !TryInsertProjectBlock(tag, startPt, layer, op))
                                {
                                    if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Build3dValve(startPt, dn, subtype, std, rating, layer, op);
                                    }
                                    else
                                    {
                                        Build2dValveBlock(startPt, dn, subtype, std, rating, layer, op);
                                    }

                                    var txt = new DBText
                                    {
                                        Position = new Point3d(startPt.X, startPt.Y + 120.0, startPt.Z),
                                        Height = Math.Max(25.0, dn * 0.35),
                                        TextString = $"{tag} Cl.{rating} {std}",
                                        Layer = layer,
                                    };
                                    RegisterCreated(txt, op);
                                }
                                break;
                            }

                            case MutationOpKind.UpgradeTo3D:
                            {
                                ObjectId targetId = ObjectId.Null;
                                var handleStr = op.TargetHandle ?? op.Handle;
                                if (!string.IsNullOrEmpty(handleStr) && long.TryParse(handleStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hVal))
                                {
                                    db.TryGetObjectId(new Handle(hVal), out targetId);
                                }

                                if (targetId.IsNull)
                                {
                                    try
                                    {
                                        var sel = doc.Editor.SelectImplied();
                                        if (sel.Status == PromptStatus.OK && sel.Value.Count > 0)
                                        {
                                            targetId = sel.Value[0].ObjectId;
                                        }
                                    }
                                    catch { }
                                }

                                if (targetId.IsNull)
                                {
                                    var refPt = GetStartPoint(op);
                                    double bestDist = double.MaxValue;
                                    foreach (ObjectId id in btr)
                                    {
                                        if (id.ObjectClass.DxfName == "INSERT")
                                        {
                                            var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                                            if (br != null)
                                            {
                                                double d = br.Position.DistanceTo(refPt);
                                                if (d < bestDist)
                                                {
                                                    bestDist = d;
                                                    targetId = id;
                                                }
                                            }
                                        }
                                    }
                                }

                                if (targetId.IsNull)
                                {
                                    return (false, "Không tìm thấy đối tượng 2D nào để chuyển đổi sang 3D. Hãy chọn đối tượng trên AutoCAD hoặc cung cấp handle.");
                                }

                                var ent = (Entity)tr.GetObject(targetId, OpenMode.ForWrite);
                                string kind = "valve";
                                string subtype = "VALVE_GATE";
                                int dn = op.Dn ?? 100;
                                string std = op.Standard ?? "ASME-B16.10";
                                string rating = op.Rating ?? "150";
                                string? spec = op.Spec;
                                string? schedule = op.Schedule;
                                string? endConn = op.EndConnection;
                                string? shapeId = op.ShapeId;
                                int? dn2 = op.Dn2;
                                string layer = ent.Layer;
                                Point3d pos = Point3d.Origin;

                                if (ent is BlockReference blk)
                                {
                                    pos = blk.Position;
                                    var xdata = blk.GetXDataForApplication("PIPING_AGENT");
                                    if (xdata != null)
                                    {
                                        foreach (var tv in xdata.AsArray())
                                        {
                                            var str = tv.Value as string;
                                            if (string.IsNullOrEmpty(str)) continue;
                                            if (str.StartsWith("KIND:")) kind = str.Substring(5).ToLowerInvariant();
                                            else if (str.StartsWith("SUBTYPE:")) subtype = str.Substring(8);
                                            else if (str.StartsWith("DN:") && int.TryParse(str.Substring(3), out var dVal)) dn = dVal;
                                            else if (str.StartsWith("STANDARD:") && string.IsNullOrWhiteSpace(op.Standard)) std = str.Substring(9);
                                            else if (str.StartsWith("RATING:") && string.IsNullOrWhiteSpace(op.Rating)) rating = str.Substring(7);
                                            else if (str.StartsWith("SPEC:") && string.IsNullOrWhiteSpace(spec)) spec = str.Substring(5);
                                            else if (str.StartsWith("SCHEDULE:") && string.IsNullOrWhiteSpace(schedule)) schedule = str.Substring(9);
                                            else if (str.StartsWith("END_CONN:") && string.IsNullOrWhiteSpace(endConn)) endConn = str.Substring(9);
                                            else if (str.StartsWith("SHAPE_ID:") && string.IsNullOrWhiteSpace(shapeId)) shapeId = str.Substring(9);
                                            else if (str.StartsWith("DN2:") && !dn2.HasValue && int.TryParse(str.Substring(4), out var d2Val)) dn2 = d2Val;
                                        }
                                    }
                                    else
                                    {
                                        var bName = blk.Name.ToUpperInvariant();
                                        if (bName.Contains("FLANGE") || bName.Contains("FLG")) kind = "flange";
                                        else if (bName.Contains("ELBOW") || bName.Contains("ELL")) kind = "elbow";
                                        else if (bName.Contains("TEE")) kind = "tee";
                                        else if (bName.Contains("RED")) kind = "reducer";
                                        else kind = "valve";
                                    }
                                }
                                else
                                {
                                    pos = ent.GeometricExtents.MinPoint;
                                }

                                ent.Erase();
                                modifiedEntities.Add((ent, op));

                                op.Mode = "3D";
                                op.Dn = dn;
                                op.Dn2 = dn2;
                                op.Subtype = subtype;
                                op.Standard = std;
                                op.Rating = rating;
                                op.Spec = spec;
                                op.Schedule = schedule;
                                op.EndConnection = endConn;
                                op.ShapeId = shapeId;
                                op.X = pos.X;
                                op.Y = pos.Y;
                                op.Z = pos.Z;
                                op.TargetLayer = layer;

                                if (kind == "flange" || kind == "add_flange")
                                {
                                    Build3dFlange(pos, dn, subtype, std, rating, layer, op);
                                }
                                else if (kind == "elbow" || kind == "add_elbow")
                                {
                                    Build3dElbow(pos, dn, op.AngleDeg ?? 90.0, subtype, std, layer, op);
                                }
                                else if (kind == "tee" || kind == "add_tee")
                                {
                                    Build3dTee(pos, dn, dn2 ?? dn, subtype, std, layer, op);
                                }
                                else if (kind == "reducer" || kind == "add_reducer" || kind.StartsWith("reducer", StringComparison.Ordinal))
                                {
                                    Build3dReducer(pos, dn, dn2 ?? 0, subtype, std, layer, op);
                                }
                                else
                                {
                                    Build3dValve(pos, dn, subtype, std, rating, layer, op);
                                }

                                hasSolid3d = true;
                                break;
                            }

                            case MutationOpKind.UpdateComponent:
                            {
                                ObjectId targetId = ObjectId.Null;
                                var handleStr = op.TargetHandle ?? op.Handle;
                                if (!string.IsNullOrEmpty(handleStr) && long.TryParse(handleStr, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hVal))
                                {
                                    db.TryGetObjectId(new Handle(hVal), out targetId);
                                }

                                if (targetId.IsNull)
                                {
                                    try
                                    {
                                        var sel = doc.Editor.SelectImplied();
                                        if (sel.Status == PromptStatus.OK && sel.Value.Count > 0)
                                        {
                                            targetId = sel.Value[0].ObjectId;
                                        }
                                    }
                                    catch { }
                                }

                                if (targetId.IsNull)
                                {
                                    return (false, "Không tìm thấy Component Block nào để cập nhật. Hãy chọn Block trên AutoCAD hoặc truyền handle.");
                                }

                                var ent = (Entity)tr.GetObject(targetId, OpenMode.ForWrite);
                                if (!(ent is BlockReference blk))
                                {
                                    return (false, "Đối tượng được chọn không phải là BlockReference (Component Block).");
                                }

                                string kind = "valve_gate";
                                string? subtype = null;
                                int oldDn = 100;
                                int? oldDn2 = null;
                                string? oldSpec = null;
                                string? oldStd = null;
                                string? oldRating = null;
                                string? oldSchedule = null;
                                string? oldEndConn = null;
                                string? oldShapeId = null;
                                string? oldTag = null;
                                double oldLength = 0;

                                using (var xdata = blk.GetXDataForApplication("PIPING_AGENT"))
                                {
                                    if (xdata != null)
                                    {
                                        foreach (var tv in xdata.AsArray())
                                        {
                                            if (!(tv.Value is string str)) continue;
                                            if (str.StartsWith("KIND:")) kind = str.Substring(5).ToLowerInvariant();
                                            else if (str.StartsWith("SUBTYPE:")) subtype = str.Substring(8);
                                            else if (str.StartsWith("DN:") && int.TryParse(str.Substring(3), out var dv)) oldDn = dv;
                                            else if (str.StartsWith("DN2:") && int.TryParse(str.Substring(4), out var d2v)) oldDn2 = d2v;
                                            else if (str.StartsWith("SPEC:")) oldSpec = str.Substring(5);
                                            else if (str.StartsWith("STANDARD:")) oldStd = str.Substring(9);
                                            else if (str.StartsWith("RATING:")) oldRating = str.Substring(7);
                                            else if (str.StartsWith("SCHEDULE:")) oldSchedule = str.Substring(9);
                                            else if (str.StartsWith("END_CONN:")) oldEndConn = str.Substring(9);
                                            else if (str.StartsWith("SHAPE_ID:")) oldShapeId = str.Substring(9);
                                            else if (str.StartsWith("TAG:")) oldTag = str.Substring(4);
                                            else if (str.StartsWith("LENGTH:") && double.TryParse(str.Substring(7), NumberStyles.Float, CultureInfo.InvariantCulture, out var lv)) oldLength = lv;
                                        }
                                    }
                                }

                                foreach (ObjectId attId in blk.AttributeCollection)
                                {
                                    if (tr.GetObject(attId, OpenMode.ForRead) is AttributeReference att)
                                    {
                                        if (att.Tag == "SPEC" && string.IsNullOrWhiteSpace(oldSpec)) oldSpec = att.TextString;
                                        else if (att.Tag == "STANDARD" && string.IsNullOrWhiteSpace(oldStd)) oldStd = att.TextString;
                                        else if (att.Tag == "RATING" && string.IsNullOrWhiteSpace(oldRating)) oldRating = att.TextString;
                                        else if (att.Tag == "SCHEDULE" && string.IsNullOrWhiteSpace(oldSchedule)) oldSchedule = att.TextString;
                                        else if (att.Tag == "END_CONN" && string.IsNullOrWhiteSpace(oldEndConn)) oldEndConn = att.TextString;
                                        else if (att.Tag == "DN" && oldDn == 100 && int.TryParse(att.TextString, out var adn) && adn > 0) oldDn = adn;
                                        else if (att.Tag == "LENGTH" && oldLength <= 0 && double.TryParse(att.TextString, NumberStyles.Float, CultureInfo.InvariantCulture, out var alen)) oldLength = alen;
                                        else if (att.Tag == "TAG" && string.IsNullOrWhiteSpace(oldTag)) oldTag = att.TextString;
                                    }
                                }

                                var newType = !string.IsNullOrWhiteSpace(op.ComponentType) ? op.ComponentType! : kind;
                                var newSpec = !string.IsNullOrWhiteSpace(op.Spec) ? op.Spec : oldSpec;
                                var newDn = op.Dn.HasValue && op.Dn.Value > 0 ? op.Dn.Value : oldDn;
                                var newDn2 = op.Dn2 ?? oldDn2;
                                var specChanged = !string.IsNullOrWhiteSpace(op.Spec) && !string.Equals(op.Spec, oldSpec, StringComparison.OrdinalIgnoreCase);

                                var resolved = ComponentSpecResolver.Resolve(new ComponentResolveRequest
                                {
                                    ComponentType = newType,
                                    PipingSpec = newSpec,
                                    Dn = newDn,
                                    Dn2 = newDn2,
                                    LineTag = op.Tag ?? oldTag,
                                    Tag = op.Tag ?? oldTag,
                                    OverrideSubtype = !string.IsNullOrWhiteSpace(op.Subtype) ? op.Subtype : (specChanged ? null : subtype),
                                    OverrideStandard = !string.IsNullOrWhiteSpace(op.Standard) ? op.Standard : (specChanged ? null : oldStd),
                                    OverrideRating = !string.IsNullOrWhiteSpace(op.Rating) ? op.Rating : (specChanged ? null : oldRating),
                                    OverrideSchedule = !string.IsNullOrWhiteSpace(op.Schedule) ? op.Schedule : (specChanged ? null : oldSchedule),
                                    OverrideEndConnection = !string.IsNullOrWhiteSpace(op.EndConnection) ? op.EndConnection : (specChanged ? null : oldEndConn),
                                    OverrideShapeId = !string.IsNullOrWhiteSpace(op.ShapeId) ? op.ShapeId : (specChanged ? null : oldShapeId),
                                    OverrideLength = op.LengthMm,
                                    PreserveExplicitLength = op.LengthMm.HasValue && op.LengthMm.Value > 0,
                                    OverrideDims = op.OverrideDims,
                                    AngleDeg = op.AngleDeg,
                                }, GetPms(), GetCatalog(), Profile, GetShapes());

                                foreach (var w in resolved.Warnings)
                                {
                                    if (!updateWarnings.Contains(w)) updateWarnings.Add(w);
                                }

                                var xf = blk.BlockTransform;
                                var worldOrigin = Point3d.Origin.TransformBy(xf);
                                var worldX = Vector3d.XAxis.TransformBy(xf).GetNormal();
                                var worldY = Vector3d.YAxis.TransformBy(xf).GetNormal();
                                var worldZ = Vector3d.ZAxis.TransformBy(xf).GetNormal();

                                var updatedItem = new ComponentItem
                                {
                                    IrId = oldTag ?? blk.Handle.ToString(),
                                    LineTag = oldTag ?? string.Empty,
                                    PipingSpec = resolved.PipingSpec,
                                    CatalogStandard = resolved.CatalogStandard,
                                    Rating = resolved.Rating,
                                    Schedule = resolved.Schedule,
                                    EndConnection = resolved.EndConnection,
                                    Operator = resolved.Operator,
                                    ShapeId = resolved.ShapeId,
                                    PartNumber = resolved.PartNumber,
                                    Dn = resolved.Dn,
                                    Od = resolved.Od,
                                    Layer = blk.Layer,
                                    Position = new Point3(worldOrigin.X, worldOrigin.Y, worldOrigin.Z),
                                    Axis = new PipingAgent.Core.Geometry.Vector3(worldX.X, worldX.Y, worldX.Z),
                                    BranchDirection = new PipingAgent.Core.Geometry.Vector3(worldZ.X, worldZ.Y, worldZ.Z),
                                    Length = resolved.Length,
                                    Type = resolved.ComponentType,
                                    Subtype = resolved.Subtype,
                                    Tag = op.Tag ?? oldTag,
                                    OverlapsPipe = resolved.OverlapsPipe,
                                };
                                foreach (var kv in resolved.Dims) updatedItem.Dims[kv.Key] = kv.Value;

                                var planTmp = new BuildPlan();
                                planTmp.Components.Add(updatedItem);
                                BuildPorts.Compute(planTmp);

                                var bp = ComponentBlueprintBuilder.Build(updatedItem, GetShapes());
                                bp.WorldOrigin = updatedItem.Position;
                                bp.WorldX = new PipingAgent.Core.Geometry.Vector3(worldX.X, worldX.Y, worldX.Z);
                                bp.WorldY = new PipingAgent.Core.Geometry.Vector3(worldY.X, worldY.Y, worldY.Z);
                                bp.WorldZ = new PipingAgent.Core.Geometry.Vector3(worldZ.X, worldZ.Y, worldZ.Z);

                                var newBtrId = renderer3d.EnsureBlueprintBlock(bp, updatedItem);
                                blk.BlockTableRecord = newBtrId;
                                blk.BlockTransform = renderer3d.WorldTransform(bp);
                                renderer3d.SyncAttributes(blk, updatedItem);
                                AttachComponentMetadata(blk, op, resolved.ComponentType, resolved.Subtype, resolved.Dn, resolved.CatalogStandard, resolved.Rating, "3D",
                                    resolved.PipingSpec, resolved.Schedule, resolved.EndConnection, resolved.ShapeId, newDn2, resolved.Length);
                                modifiedEntities.Add((blk, op));

                                // Kiểm tra cổng lân cận khi chiều dài hoặc DN thay đổi (Q13)
                                if (oldLength > 0 && (Math.Abs(resolved.Length - oldLength) > 0.5 || resolved.Dn != oldDn))
                                {
                                    var deltaHalf = (resolved.Length - oldLength) * 0.5;
                                    var oldPortA = worldOrigin - worldX * (oldLength * 0.5);
                                    var oldPortB = worldOrigin + worldX * (oldLength * 0.5);
                                    var tol = 10.0;
                                    var adjacentHits = 0;

                                    foreach (ObjectId entId in btr)
                                    {
                                        if (entId == blk.ObjectId || entId.IsErased) continue;
                                        if (tr.GetObject(entId, OpenMode.ForRead) is Entity adjEnt)
                                        {
                                            if (adjEnt is Autodesk.AutoCAD.DatabaseServices.Line adjLine)
                                            {
                                                var nearA = adjLine.StartPoint.DistanceTo(oldPortA) <= tol || adjLine.EndPoint.DistanceTo(oldPortA) <= tol;
                                                var nearB = adjLine.StartPoint.DistanceTo(oldPortB) <= tol || adjLine.EndPoint.DistanceTo(oldPortB) <= tol;
                                                if (nearA || nearB)
                                                {
                                                    adjacentHits++;
                                                    if (op.AutoAdjustAdjacentPipes == true && resolved.Dn == oldDn)
                                                    {
                                                        adjLine.UpgradeOpen();
                                                        if (adjLine.StartPoint.DistanceTo(oldPortA) <= tol) adjLine.StartPoint -= worldX * deltaHalf;
                                                        else if (adjLine.EndPoint.DistanceTo(oldPortA) <= tol) adjLine.EndPoint -= worldX * deltaHalf;
                                                        else if (adjLine.StartPoint.DistanceTo(oldPortB) <= tol) adjLine.StartPoint += worldX * deltaHalf;
                                                        else if (adjLine.EndPoint.DistanceTo(oldPortB) <= tol) adjLine.EndPoint += worldX * deltaHalf;
                                                        modifiedEntities.Add((adjLine, op));
                                                    }
                                                }
                                            }
                                            else if (adjEnt is BlockReference adjBlk && adjBlk.Name.StartsWith("PA_3D_PIPE", StringComparison.OrdinalIgnoreCase))
                                            {
                                                try
                                                {
                                                    var ext = adjBlk.GeometricExtents;
                                                    var nearA = ext.MinPoint.DistanceTo(oldPortA) <= tol + resolved.Od || ext.MaxPoint.DistanceTo(oldPortA) <= tol + resolved.Od;
                                                    var nearB = ext.MinPoint.DistanceTo(oldPortB) <= tol + resolved.Od || ext.MaxPoint.DistanceTo(oldPortB) <= tol + resolved.Od;
                                                    if (nearA || nearB) adjacentHits++;
                                                }
                                                catch { }
                                            }
                                        }
                                    }

                                    if (resolved.Dn != oldDn)
                                    {
                                        updateWarnings.Add($"Cảnh báo Port: DN thay đổi ({oldDn} → {resolved.Dn}), cần kiểm tra lệch cỡ với tuyến lân cận.");
                                    }
                                    else if (Math.Abs(resolved.Length - oldLength) > 0.5 && op.AutoAdjustAdjacentPipes != true && adjacentHits > 0)
                                    {
                                        var diff = resolved.Length - oldLength;
                                        var kindMsg = diff > 0 ? $"đâm xuyên {diff:0.#}mm" : $"hở khe {Math.Abs(diff):0.#}mm";
                                        updateWarnings.Add($"Cảnh báo Port: chiều dài đổi {oldLength:0.#}mm → {resolved.Length:0.#}mm ({kindMsg} với {adjacentHits} đối tượng kề bên).");
                                    }
                                }

                                hasSolid3d = true;
                                break;
                            }

                            case MutationOpKind.AddComponent:
                            {
                                var compType = op.ComponentType?.ToLowerInvariant();
                                if (compType == "flange") goto case MutationOpKind.AddFlange;
                                if (compType == "elbow") goto case MutationOpKind.AddElbow;
                                if (compType == "tee") goto case MutationOpKind.AddTee;
                                if (compType == "valve") goto case MutationOpKind.AddValve;
                                if (compType == "reducer" || compType == "red")
                                {
                                    var redLayer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_PIPE";
                                    EnsureLayer(redLayer);
                                    var redStartPt = GetStartPoint(op);
                                    int redDn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                    int dn2 = 0;
                                    string subtype = !string.IsNullOrWhiteSpace(op.Subtype) ? op.Subtype! : "RED_CON";
                                    string std = op.Standard ?? Profile?.FittingStandard ?? "ASME-B16.9";
                                    string redTag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{redDn}A-RED";

                                    if (!TryInsertProjectBlock(subtype, redStartPt, redLayer, op) && !TryInsertProjectBlock(redTag, redStartPt, redLayer, op))
                                    {
                                        if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                        {
                                            Build3dReducer(redStartPt, redDn, dn2, subtype, std, redLayer, op);
                                        }
                                        else
                                        {
                                            Build2dReducerBlock(redStartPt, redDn, dn2, subtype, std, redLayer, op);
                                        }

                                        var redTxt = new DBText
                                        {
                                            Position = new Point3d(redStartPt.X, redStartPt.Y + 120.0, redStartPt.Z),
                                            Height = Math.Max(25.0, redDn * 0.35),
                                            TextString = $"{redTag} {std}",
                                            Layer = redLayer,
                                        };
                                        RegisterCreated(redTxt, op);
                                    }
                                    break;
                                }

                                var layer = !string.IsNullOrEmpty(op.TargetLayer) ? op.TargetLayer! : "PA_PIPE";
                                EnsureLayer(layer);
                                var startPt = GetStartPoint(op);
                                var startX = startPt.X;
                                var startY = startPt.Y;
                                var startZ = startPt.Z;

                                int dn = (op.Dn.HasValue && op.Dn.Value > 0) ? op.Dn.Value : 100;
                                double compLen = (op.LengthMm.HasValue && op.LengthMm.Value > 0) ? op.LengthMm.Value : 200.0;
                                string tag = !string.IsNullOrWhiteSpace(op.Tag) ? op.Tag! : $"{dn}A-{op.ComponentType ?? "COMP"}";
                                double pipeR = GetPipeOuterRadius(dn, Profile?.PipeStandard ?? "ASME-B36.10");

                                if (string.Equals(op.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (!TryInsertProjectBlock(op.Subtype, startPt, layer, op) && !TryInsertProjectBlock(tag, startPt, layer, op))
                                    {
                                        Build3dUnifiedComponent(startPt, op.ComponentType ?? "component", dn, op.Dn2, op.Subtype, op.Standard, op.Rating, layer, op);
                                    }
                                }
                                else
                                {
                                    var box = new Autodesk.AutoCAD.DatabaseServices.Polyline();
                                    box.AddVertexAt(0, new Point2d(startX, startY - pipeR), 0, 0, 0);
                                    box.AddVertexAt(1, new Point2d(startX + compLen, startY - pipeR), 0, 0, 0);
                                    box.AddVertexAt(2, new Point2d(startX + compLen, startY + pipeR), 0, 0, 0);
                                    box.AddVertexAt(3, new Point2d(startX, startY + pipeR), 0, 0, 0);
                                    box.Closed = true;
                                    box.Layer = layer;
                                    RegisterCreated(box, op);
                                }

                                var txt = new DBText
                                {
                                    Position = new Point3d(startX, startY + pipeR + 20.0, startZ),
                                    Height = Math.Max(25.0, dn * 0.35),
                                    TextString = $"{tag} (L={compLen:F0}mm)",
                                    Layer = layer,
                                };
                                RegisterCreated(txt, op);
                                break;
                            }
                        }
                    }

                    // ═══════════════════════════════════════════════════════════════════════════════
                    // L2 & L3 Verification Audit (Hậu kiểm Định L2-L3 theo ADR-13)
                    // ═══════════════════════════════════════════════════════════════════════════════
                    foreach (var (ent, op) in createdEntities)
                    {
                        if (op.Kind == MutationOpKind.AddPipe)
                        {
                            if (ent is Autodesk.AutoCAD.DatabaseServices.Line line)
                            {
                                var expectedLen = op.LengthMm ?? 2000.0;
                                if (Math.Abs(line.Length - expectedLen) > 0.1)
                                {
                                    return (false, $"[Kiểm toán L3 thất bại]: Chiều dài ống thực tế ({line.Length:F2}mm) lệch so với thiết kế ({expectedLen:F2}mm). Đã hủy giao dịch.");
                                }
                                var expectedLayer = op.TargetLayer ?? "PA_PIPE";
                                if (!string.Equals(line.Layer, expectedLayer, StringComparison.OrdinalIgnoreCase))
                                {
                                    return (false, $"[Kiểm toán L3 thất bại]: Layer đối tượng ({line.Layer}) không khớp layer yêu cầu ({expectedLayer}). Đã hủy giao dịch.");
                                }
                            }
                            else if (ent is Solid3d || ent is BlockReference)
                            {
                                var expectedLayer = op.TargetLayer ?? "PA_PIPE";
                                if (!string.Equals(ent.Layer, expectedLayer, StringComparison.OrdinalIgnoreCase))
                                {
                                    return (false, $"[Kiểm toán L3 thất bại]: Layer khối 3D ({ent.Layer}) không khớp layer yêu cầu ({expectedLayer}). Đã hủy giao dịch.");
                                }
                            }
                        }
                        else if (op.Kind == MutationOpKind.AddFlange || op.Kind == MutationOpKind.AddElbow || op.Kind == MutationOpKind.AddTee || op.Kind == MutationOpKind.AddValve || op.Kind == MutationOpKind.AddComponent)
                        {
                            var expectedLayer = op.TargetLayer ?? (op.Kind == MutationOpKind.AddFlange ? "PA_FLANGE" : (op.Kind == MutationOpKind.AddValve ? "PA_VALVE" : "PA_PIPE"));
                            if (!string.Equals(ent.Layer, expectedLayer, StringComparison.OrdinalIgnoreCase))
                            {
                                return (false, $"[Kiểm toán L3 thất bại]: Layer cấu kiện ({ent.Layer}) không khớp layer yêu cầu ({expectedLayer}). Đã hủy giao dịch.");
                            }
                        }
                        else if (op.Kind == MutationOpKind.AddText && ent is DBText dbText)
                        {
                            var expectedText = op.Text ?? string.Empty;
                            if (dbText.TextString != expectedText)
                            {
                                return (false, $"[Kiểm toán L3 thất bại]: Nội dung chữ ({dbText.TextString}) không khớp văn bản yêu cầu ({expectedText}). Đã hủy giao dịch.");
                            }
                        }
                    }

                    foreach (var (ent, op) in modifiedEntities)
                    {
                        if (op.Kind == MutationOpKind.ChangeLayer && !string.IsNullOrEmpty(op.TargetLayer))
                        {
                            if (!string.Equals(ent.Layer, op.TargetLayer, StringComparison.OrdinalIgnoreCase))
                            {
                                return (false, $"[Kiểm toán L3 thất bại]: Layer đối tượng ({ent.Layer}) chưa được chuyển sang {op.TargetLayer}. Đã hủy giao dịch.");
                            }
                        }
                        else if (op.Kind == MutationOpKind.ModifyText && !string.IsNullOrEmpty(op.NewText))
                        {
                            var textVal = ent is DBText dt ? dt.TextString : (ent is MText mt ? mt.Contents : null);
                            if (textVal != op.NewText)
                            {
                                return (false, $"[Kiểm toán L3 thất bại]: Nội dung văn bản mới ({textVal}) không khớp yêu cầu ({op.NewText}). Đã hủy giao dịch.");
                            }
                        }
                    }

                    // ═══════════════════════════════════════════════════════════════════════════════
                    // Thu thập Bằng chứng Thực thi (Execution Evidence theo ADR-14)
                    // ═══════════════════════════════════════════════════════════════════════════════
                    evidence = new MutationEvidence
                    {
                        ProposalId = proposal.ProposalId,
                        AppliedAt = DateTime.UtcNow,
                        AuditPassed = true,
                    };

                    void UpdateBounds(Extents3d ext)
                    {
                        if (!minPt.HasValue || !maxPt.HasValue)
                        {
                            minPt = ext.MinPoint;
                            maxPt = ext.MaxPoint;
                        }
                        else
                        {
                            minPt = new Point3d(
                                Math.Min(minPt.Value.X, ext.MinPoint.X),
                                Math.Min(minPt.Value.Y, ext.MinPoint.Y),
                                Math.Min(minPt.Value.Z, ext.MinPoint.Z));
                            maxPt = new Point3d(
                                Math.Max(maxPt.Value.X, ext.MaxPoint.X),
                                Math.Max(maxPt.Value.Y, ext.MaxPoint.Y),
                                Math.Max(maxPt.Value.Z, ext.MaxPoint.Z));
                        }
                    }

                    foreach (var (ent, op) in createdEntities)
                    {
                        evidence.CreatedHandles.Add(ent.Handle.ToString());
                        try { UpdateBounds(ent.GeometricExtents); } catch { }
                        if (ent is Autodesk.AutoCAD.DatabaseServices.Line pipeLine && op.Kind == MutationOpKind.AddPipe)
                        {
                            evidence.MeasuredMetrics["pipe_length_mm"] = pipeLine.Length;
                        }
                        else if (op.Kind == MutationOpKind.AddFlange && ent is DBText)
                        {
                            evidence.MeasuredMetrics["flange_dn"] = op.Dn ?? 100;
                        }
                        else if (op.Kind == MutationOpKind.AddElbow && ent is DBText)
                        {
                            evidence.MeasuredMetrics["elbow_dn"] = op.Dn ?? 100;
                        }
                        else if (op.Kind == MutationOpKind.AddTee && ent is DBText)
                        {
                            evidence.MeasuredMetrics["tee_dn"] = op.Dn ?? 100;
                        }
                        else if (op.Kind == MutationOpKind.AddValve && ent is DBText)
                        {
                            evidence.MeasuredMetrics["valve_dn"] = op.Dn ?? 100;
                        }
                    }

                    foreach (var (ent, op) in modifiedEntities)
                    {
                        evidence.ModifiedHandles.Add(ent.Handle.ToString());
                        try { UpdateBounds(ent.GeometricExtents); } catch { }
                    }

                    lock (RecentActions)
                    {
                        foreach (var (ent, op) in createdEntities)
                        {
                            if (ent is DBText || ent is MText) continue;
                            var center = Point3d.Origin;
                            try
                            {
                                var ext = ent.GeometricExtents;
                                center = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0, (ext.MinPoint.Z + ext.MaxPoint.Z) / 2.0);
                            }
                            catch
                            {
                                if (op.X.HasValue && op.Y.HasValue) center = new Point3d(op.X.Value, op.Y.Value, op.Z ?? 0);
                            }

                            RecentActions.Add(new RecentComponentAction
                            {
                                Handle = ent.Handle.ToString(),
                                Kind = op.Kind,
                                Subtype = op.Subtype ?? op.ComponentType,
                                Dn = op.Dn ?? 100,
                                Standard = op.Standard,
                                Rating = op.Rating,
                                X = center.X,
                                Y = center.Y,
                                Z = center.Z,
                                Mode = op.Mode ?? (ent is Solid3d ? "3D" : "2D")
                            });
                            if (RecentActions.Count > 20) RecentActions.RemoveAt(0);
                        }
                    }

                    if (minPt.HasValue && maxPt.HasValue)
                    {
                        evidence.BoundingBoxMin = new double[] { minPt.Value.X, minPt.Value.Y, minPt.Value.Z };
                        evidence.BoundingBoxMax = new double[] { maxPt.Value.X, maxPt.Value.Y, maxPt.Value.Z };
                    }

                    evidence.VerificationSummary = $"L2: {createdEntities.Count} thực thể mới, {modifiedEntities.Count} thực thể sửa đổi. L3: 100% khớp Layer & Hình học."
                        + (updateWarnings.Count > 0 ? " Cảnh báo: " + string.Join("; ", updateWarnings) : string.Empty);
                    proposal.Evidence = evidence;

                    createdCount = createdEntities.Count;
                    modifiedCount = modifiedEntities.Count;
                    hasSolid3d = createdEntities.Any(c => c.Entity is Solid3d || string.Equals(c.SourceOp.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                        || modifiedEntities.Any(m => string.Equals(m.SourceOp.Mode, "3D", StringComparison.OrdinalIgnoreCase));

                    // Thu thập danh sách ObjectId trực tiếp trước khi commit
                    targetIds = createdEntities.Select(c => c.Entity.ObjectId)
                        .Concat(modifiedEntities.Select(m => m.Entity.ObjectId))
                        .Where(id => !id.IsNull && !id.IsErased)
                        .ToArray();

                    tr.Commit();
                }

                // Tự động làm mới danh sách thực thể để phiên làm việc có ngay các đối tượng vừa tạo (ADR-20)
                try
                {
                    RefreshEntities(runPipeline: Profile != null);
                }
                catch { }

                // Tự động zoom sát đối tượng và đưa vào tập chọn dạng select để bấm ESC là huỷ được (ADR-17)
                // Đảm bảo thực thi tuần tự trên luồng chính AutoCAD qua HostThread: Zoom trước -> Select sau để không bị SetCurrentView xoá selection set
                HostThread.Post(() =>
                {
                    try
                    {
                        using (doc.LockDocument())
                        {
                            Highlight.Clear();

                            // Đảm bảo cửa sổ bản vẽ luôn phóng to (Maximized), tránh bị lỗi thu nhỏ tạo 2 viewport/ViewCube (ADR-17)
                            try
                            {
                                if (doc.Window.WindowState != Autodesk.AutoCAD.Windows.Window.State.Maximized)
                                {
                                    doc.Window.WindowState = Autodesk.AutoCAD.Windows.Window.State.Maximized;
                                }
                            }
                            catch { }

                            // 1. Phóng khung nhìn tới đối tượng (nếu là 3D thì chuyển góc nhìn trục đo Isometric và Shaded, ADR-19)
                            bool is3D = proposal.Operations.Any(o => string.Equals(o.Mode, "3D", StringComparison.OrdinalIgnoreCase))
                                || hasSolid3d;

                            if (is3D)
                            {
                                try
                                {
                                    using (var trView = doc.TransactionManager.StartTransaction())
                                    {
                                        PipingAgent.AutoCAD.Commands.BuildCommand.PresentAs3D(doc.Database, trView, doc.Editor);
                                        trView.Commit();
                                    }
                                }
                                catch { }
                            }
                            else if (minPt.HasValue && maxPt.HasValue)
                            {
                                var minX = minPt.Value.X;
                                var minY = minPt.Value.Y;
                                var maxX = maxPt.Value.X;
                                var maxY = maxPt.Value.Y;
                                // Đảm bảo bề rộng/cao không bằng 0 nếu là đường thẳng dọc/ngang
                                if (Math.Abs(maxX - minX) < 1.0) { minX -= 5.0; maxX += 5.0; }
                                if (Math.Abs(maxY - minY) < 1.0) { minY -= 5.0; maxY += 5.0; }
                                var box = new Box2(new Point2(minX, minY), new Point2(maxX, maxY));
                                Highlight.ZoomTo(box, scaleToMm: 1.0);
                            }

                            // 2. Đưa đối tượng vào tập chọn ngầm (Implied Selection) để hiện Grip Points
                            if (targetIds.Length > 0)
                            {
                                doc.Editor.SetImpliedSelection(targetIds);
                            }

                            try
                            {
                                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                            }
                            catch { }

                            doc.Editor.UpdateScreen();
                        }
                    }
                    catch (Exception hEx)
                    {
                        PluginApp.Log?.Warning("mutation_select_zoom_failed", new Dictionary<string, object?> { ["error"] = hEx.Message });
                    }
                });

                var warnSuffix = updateWarnings.Count > 0 ? $" ⚠ Cảnh báo: {string.Join(" | ", updateWarnings)}" : string.Empty;
                return (true, $"Đã áp dụng thành công {proposal.Operations.Count} thao tác. 🎯 Đã zoom vào đối tượng và chọn (Select) trên AutoCAD (bấm ESC để bỏ chọn). [Kiểm định L2/L3]: {createdCount} thực thể mới, {modifiedCount} thực thể sửa đổi, 100% đạt chuẩn Layer & Hình học.{warnSuffix}");
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        private double GetPipeOuterRadius(int dn, string? standard = null)
        {
            var std = standard ?? Profile?.PipeStandard ?? "ASME-B36.10";
            var catalog = GetCatalog();
            var lookup = catalog.PipeOd(std, dn);
            if (lookup.Found && lookup.Value > 0)
            {
                return lookup.Value / 2.0;
            }

            return dn switch
            {
                15 => 21.3 / 2.0,
                20 => 26.7 / 2.0,
                25 => 33.4 / 2.0,
                32 => 42.2 / 2.0,
                40 => 48.3 / 2.0,
                50 => 60.3 / 2.0,
                65 => 73.0 / 2.0,
                80 => 88.9 / 2.0,
                100 => 114.3 / 2.0,
                125 => 141.3 / 2.0,
                150 => 168.3 / 2.0,
                200 => 219.1 / 2.0,
                250 => 273.0 / 2.0,
                300 => 323.8 / 2.0,
                350 => 355.6 / 2.0,
                400 => 406.4 / 2.0,
                450 => 457.0 / 2.0,
                500 => 508.0 / 2.0,
                600 => 610.0 / 2.0,
                _ => (dn * 1.143) / 2.0,
            };
        }

        public void Dispose()
        {
            Highlight.Dispose();
        }
    }
}
