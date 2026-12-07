using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Profile;
using PipingAgent.Hosting;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace PipingAgent.AutoCAD.Session
{
    /// <summary>
    /// Giữ một <see cref="DocumentSession"/> cho mỗi bản vẽ đang mở, S2-15. Lắng nghe sự kiện đóng và chuyển bản vẽ
    /// để bỏ phiên cũ và báo cho bảng điều khiển đổi dữ liệu. Tạo một bản ở <see cref="PluginApp"/>, huỷ khi plug-in thoát.
    /// </summary>
    public sealed class SessionManager : IDisposable
    {
        private readonly Dictionary<Document, DocumentSession> _sessions = new Dictionary<Document, DocumentSession>();
        private PipeCatalog? _catalog;

        public SessionManager()
        {
            var dm = AcApp.DocumentManager;
            dm.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            dm.DocumentActivated += OnDocumentActivated;
        }

        /// <summary>Bản vẽ đang hoạt động đổi. Bảng điều khiển đăng ký để hiện dữ liệu của phiên tương ứng.</summary>
        public event EventHandler<DocumentSession?>? ActiveSessionChanged;

        public DocumentSession? Active
        {
            get
            {
                var doc = AcApp.DocumentManager.MdiActiveDocument;
                return doc == null ? null : GetOrCreate(doc);
            }
        }

        public DocumentSession GetOrCreate(Document document)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (!_sessions.TryGetValue(document, out var session))
            {
                session = new DocumentSession(document) { ProfilePath = ProfileStore.LastProfilePath() };
                session.LoadSessionFile();
                _sessions[document] = session;
            }

            return session;
        }

        /// <summary>Thông báo khi người dùng nạp thêm hoặc bật/tắt tài liệu Catalog/PMS/Shape (hot-reload, ADR-0056).</summary>
        public event EventHandler? LibrariesReloaded;

        /// <summary>Danh mục ống đa tầng: đi kèm plug-in, %PROGRAMDATA%, %LOCALAPPDATA% (ADR-16 &amp; ADR-0056).</summary>
        public PipeCatalog Catalog => _catalog ??= LibraryLayers.LoadCatalog(ProfileStore.PluginDirectory);

        private PipingAgent.Core.Equipment.EquipmentLibrary? _equipment;

        /// <summary>Thư viện thiết bị ba lớp: đi kèm plug-in, công ty ở %PROGRAMDATA%, dự án ở %LOCALAPPDATA%.</summary>
        public PipingAgent.Core.Equipment.EquipmentLibrary Equipment => _equipment ??= EquipmentFiles.LoadLayers(
            ProfileStore.EquipmentDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PipingAgent", "equipment"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", "equipment"));

        private PipingAgent.Core.Pms.PmsLibrary? _pms;

        /// <summary>Bảng quy cách PMS đa tầng (ADR-0055 &amp; ADR-0056).</summary>
        public PipingAgent.Core.Pms.PmsLibrary Pms => _pms ??= LibraryLayers.LoadPms(ProfileStore.PluginDirectory);

        private PipingAgent.Core.Shapes.ShapeLibrary? _shapes;

        /// <summary>Kho khuôn hình học tham số (Shape Recipe) đa tầng (ADR-0019, ADR-0055 &amp; ADR-0056).</summary>
        public PipingAgent.Core.Shapes.ShapeLibrary Shapes => _shapes ??= LibraryLayers.LoadShapes(ProfileStore.PluginDirectory);

        /// <summary>Xóa cache và nạp lại ngay Catalog/PMS/Shape cho toàn bộ bản vẽ đang mở (ADR-0056).</summary>
        public void ReloadLibraries()
        {
            _catalog = null;
            _pms = null;
            _shapes = null;
            foreach (var session in _sessions.Values)
            {
                session.InvalidateLibraries();
            }

            LibrariesReloaded?.Invoke(this, EventArgs.Empty);
        }

        private void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            if (_sessions.TryGetValue(e.Document, out var session))
            {
                _sessions.Remove(e.Document);
                session.Dispose();
                PluginApp.Log?.Info("session_closed", new Dictionary<string, object?> { ["drawing"] = session.DrawingName, ["open"] = _sessions.Count });
            }
        }

        private void OnDocumentActivated(object sender, DocumentCollectionEventArgs e)
        {
            ActiveSessionChanged?.Invoke(this, e.Document == null ? null : GetOrCreate(e.Document));
        }

        public void Dispose()
        {
            var dm = AcApp.DocumentManager;
            dm.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
            dm.DocumentActivated -= OnDocumentActivated;
            foreach (var s in _sessions.Values) s.Dispose();
            _sessions.Clear();
        }
    }

    /// <summary>Tìm hồ sơ quy ước và danh mục đi kèm plug-in, nhớ hồ sơ đã chọn lần trước.</summary>
    public static class ProfileStore
    {
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent", "settings.json");

        public static string PluginDirectory => Path.GetDirectoryName(typeof(ProfileStore).Assembly.Location) ?? ".";

        public static string ProfileDirectory => Path.Combine(PluginDirectory, "profiles");

        public static string CatalogDirectory => Path.Combine(PluginDirectory, "catalog");

        public static string EquipmentDirectory => Path.Combine(PluginDirectory, "equipment");

        public static string PmsDirectory => Path.Combine(PluginDirectory, "pms");

        public static string ShapeDirectory => Path.Combine(PluginDirectory, "shapes");

        /// <summary>Các tệp hồ sơ đi kèm, bỏ hồ sơ nền chỉ dùng để kế thừa.</summary>
        public static List<string> AvailableProfiles()
        {
            return ProfileFiles.List(ProfileDirectory);
        }

        public static string? LastProfilePath()
        {
            var saved = PipingAgent.Hosting.AppSettings.Load(SettingsPath).LastProfile;
            if (!string.IsNullOrEmpty(saved) && File.Exists(saved)) return saved;
            return AvailableProfiles().FirstOrDefault();
        }

        public static void RememberProfile(string path) =>
            PipingAgent.Hosting.AppSettings.UpdateLastProfile(path, SettingsPath);

        public static ProfileLoadResult Load(string path) => ProfileFiles.Load(path);
    }
}
