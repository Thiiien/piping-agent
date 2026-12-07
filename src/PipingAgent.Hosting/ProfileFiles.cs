using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Profile;

namespace PipingAgent.Hosting
{
    /// <summary>Đọc hồ sơ quy ước từ đĩa. Hồ sơ cha nằm cùng thư mục, tên <c>&lt;id&gt;.json</c>.</summary>
    public static class ProfileFiles
    {
        public static ProfileLoadResult Load(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (!File.Exists(path))
            {
                var missing = new ProfileLoadResult();
                missing.Errors.Add(new ProfileError("$", $"Không tìm thấy tệp hồ sơ: {path}"));
                return missing;
            }

            var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
            return ProfileLoader.Load(File.ReadAllText(path, Encoding.UTF8), id =>
            {
                var parent = Path.Combine(dir, id + ".json");
                return File.Exists(parent) ? File.ReadAllText(parent, Encoding.UTF8) : null;
            });
        }

        /// <summary>Các tệp hồ sơ trong một thư mục, bỏ hồ sơ nền có tên bắt đầu bằng <c>base-</c>.</summary>
        public static List<string> List(string directory)
        {
            if (!Directory.Exists(directory)) return new List<string>();
            return Directory.GetFiles(directory, "*.json")
                .Where(p => !Path.GetFileName(p).StartsWith("base-", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    /// <summary>Nạp danh mục ống và phụ kiện theo mô hình 3 tầng: mặc định, công ty, dự án (ADR-16). Tệp tầng sau ghi đè hoặc bổ sung tầng trước.</summary>
    public static class CatalogFiles
    {
        public static PipeCatalog LoadDirectory(string directory) => LoadLayers(directory);

        public static PipeCatalog LoadLayers(params string?[] directories)
        {
            var catalog = new PipeCatalog();
            if (directories == null || directories.Length == 0) return catalog;

            foreach (var dir in directories)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                foreach (var path in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.Equals(Path.GetFileName(path), LibraryLayers.ManifestFileName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!LibraryLayers.IsFileEnabled(path)) continue;
                    try
                    {
                        catalog.AddJson(File.ReadAllText(path, Encoding.UTF8));
                    }
                    catch (Exception)
                    {
                        // Bỏ qua tệp danh mục lỗi để không làm gián đoạn
                    }
                }
            }

            return catalog;
        }
    }
}

namespace PipingAgent.Hosting
{
    /// <summary>Nạp thư viện thiết bị theo ba lớp thư mục: mặc định, công ty, dự án. Lớp sau ghi đè lớp trước theo id.</summary>
    public static class EquipmentFiles
    {
        public static PipingAgent.Core.Equipment.EquipmentLibrary LoadLayers(params string?[] directories)
        {
            var library = new PipingAgent.Core.Equipment.EquipmentLibrary();
            var names = new[] { "default", "company", "project" };
            for (var i = 0; i < directories.Length; i++)
            {
                var dir = directories[i];
                if (string.IsNullOrEmpty(dir) || !System.IO.Directory.Exists(dir)) continue;
                var layer = i < names.Length ? names[i] : "layer" + i;
                foreach (var path in System.IO.Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    library.AddJson(System.IO.File.ReadAllText(path, Encoding.UTF8), layer, System.IO.Path.GetFileName(path));
                }
            }

            return library;
        }
    }

    /// <summary>Nạp dữ liệu PMS theo mô hình đa tầng: mặc định, công ty, dự án (ADR-0055).</summary>
    public static class PmsFiles
    {
        public static PipingAgent.Core.Pms.PmsLibrary LoadDirectory(string directory) => LoadLayers(directory);

        public static PipingAgent.Core.Pms.PmsLibrary LoadLayers(params string?[] directories)
        {
            var library = new PipingAgent.Core.Pms.PmsLibrary();
            if (directories == null || directories.Length == 0) return library;

            foreach (var dir in directories)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                foreach (var path in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.Equals(Path.GetFileName(path), LibraryLayers.ManifestFileName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!LibraryLayers.IsFileEnabled(path)) continue;
                    try
                    {
                        library.AddJson(File.ReadAllText(path, Encoding.UTF8));
                    }
                    catch (Exception)
                    {
                        // Bỏ qua tệp PMS lỗi để không làm gián đoạn phiên
                    }
                }
            }

            return library;
        }
    }

    /// <summary>Nạp khuôn hình học tham số (Shape Recipe) đa tầng: mặc định, công ty, dự án (ADR-0019 &amp; ADR-0055).</summary>
    public static class ShapeFiles
    {
        public static PipingAgent.Core.Shapes.ShapeLibrary LoadDirectory(string directory) => LoadLayers(directory);

        public static PipingAgent.Core.Shapes.ShapeLibrary LoadLayers(params string?[] directories)
        {
            var library = new PipingAgent.Core.Shapes.ShapeLibrary();
            if (directories == null || directories.Length == 0) return library;

            var names = new[] { "default", "company", "project" };
            for (var i = 0; i < directories.Length; i++)
            {
                var dir = directories[i];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                var layer = i < names.Length ? names[i] : "layer" + i;
                foreach (var path in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.Equals(Path.GetFileName(path), LibraryLayers.ManifestFileName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!LibraryLayers.IsFileEnabled(path)) continue;
                    try
                    {
                        library.AddJson(File.ReadAllText(path, Encoding.UTF8), layer, Path.GetFileName(path));
                    }
                    catch (Exception)
                    {
                        // Bỏ qua tệp shape lỗi để không làm gián đoạn phiên
                    }
                }
            }

            return library;
        }
    }
}
