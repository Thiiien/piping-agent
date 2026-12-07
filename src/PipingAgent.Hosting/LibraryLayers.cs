using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Ir.Json;
using PipingAgent.Core.Pms;
using PipingAgent.Core.Shapes;

namespace PipingAgent.Hosting
{
    public enum LibraryLayerScope
    {
        Default,
        Company,
        Workstation,
        Project,
    }

    public enum LibraryKind
    {
        Catalog,
        Pms,
        Shape,
    }

    public sealed class LibraryManifest
    {
        public string SchemaVersion { get; set; } = "1.0";

        public List<LibraryManifestEntry> Entries { get; set; } = new List<LibraryManifestEntry>();
    }

    public sealed class LibraryManifestEntry
    {
        public string Kind { get; set; } = "catalog";

        public string FileName { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;

        public bool Verified { get; set; }

        public string? SourceDocument { get; set; }

        public string? ImportedAtUtc { get; set; }

        public string? Note { get; set; }
    }

    public sealed class LibraryEntryInfo
    {
        public LibraryLayerScope Scope { get; set; }

        public LibraryKind Kind { get; set; }

        public string FileName { get; set; } = string.Empty;

        public string FilePath { get; set; } = string.Empty;

        public string DirectoryPath { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;

        public bool IsEditable => Scope != LibraryLayerScope.Default;

        public bool Verified { get; set; }

        public string Summary { get; set; } = string.Empty;

        public string? SourceDocument { get; set; }

        public string? ImportedAtUtc { get; set; }

        public string? Note { get; set; }

        public string ScopeDisplay => Scope switch
        {
            LibraryLayerScope.Default => "Mặc định",
            LibraryLayerScope.Company => "Công ty",
            LibraryLayerScope.Workstation => "Cá nhân",
            LibraryLayerScope.Project => "Dự án (.dwg)",
            _ => Scope.ToString()
        };

        public string KindDisplay => Kind switch
        {
            LibraryKind.Catalog => "Catalog",
            LibraryKind.Pms => "Spec (PMS)",
            LibraryKind.Shape => "Shape",
            _ => Kind.ToString()
        };
    }

    /// <summary>
    /// Quản lý 4 tầng thư viện (Default → Company → Workstation → Project), manifest bật/tắt tùy chọn
    /// và nạp lại đồng bộ cho mọi host (AutoCAD, AgentHost, McpServer, Cli) theo ADR-0056.
    /// </summary>
    public static class LibraryLayers
    {
        public const string ManifestFileName = "library-manifest.json";
        private static readonly JsonSerializerOptions JsonOptions = IrJson.CreateOptions(indented: true);

        public static string CompanyRoot =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PipingAgent");

        public static string WorkstationRoot =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PipingAgent");

        public static string? ResolveLayerRoot(LibraryLayerScope scope, string? builtInRoot, string? drawingPath)
        {
            return scope switch
            {
                LibraryLayerScope.Default => string.IsNullOrWhiteSpace(builtInRoot) ? AppContext.BaseDirectory : builtInRoot,
                LibraryLayerScope.Company => CompanyRoot,
                LibraryLayerScope.Workstation => WorkstationRoot,
                LibraryLayerScope.Project => string.IsNullOrWhiteSpace(drawingPath)
                    ? null
                    : (File.Exists(drawingPath) ? Path.GetDirectoryName(Path.GetFullPath(drawingPath))
                        : (Directory.Exists(drawingPath) ? Path.GetFullPath(drawingPath) : Path.GetDirectoryName(drawingPath))),
                _ => null
            };
        }

        public static IReadOnlyList<string> GetKindDirectories(string root, LibraryKind kind)
        {
            if (string.IsNullOrWhiteSpace(root)) return Array.Empty<string>();
            if (kind == LibraryKind.Catalog)
            {
                var plural = Path.Combine(root, "catalogs");
                var singular = Path.Combine(root, "catalog");
                return string.Equals(plural, singular, StringComparison.OrdinalIgnoreCase)
                    ? new[] { plural }
                    : new[] { plural, singular };
            }

            if (kind == LibraryKind.Pms) return new[] { Path.Combine(root, "pms") };
            return new[] { Path.Combine(root, "shapes") };
        }

        public static string GetPrimaryKindDirectory(LibraryLayerScope scope, LibraryKind kind, string? builtInRoot, string? drawingPath)
        {
            var root = ResolveLayerRoot(scope, builtInRoot, drawingPath)
                ?? throw new InvalidOperationException("Chưa có thư mục dự án (bản vẽ hiện hành chưa được lưu trên đĩa).");

            var folderName = kind switch
            {
                LibraryKind.Catalog => scope == LibraryLayerScope.Default ? "catalog" : "catalogs",
                LibraryKind.Pms => "pms",
                LibraryKind.Shape => "shapes",
                _ => "catalogs"
            };
            return Path.Combine(root, folderName);
        }

        public static string EnsureWritableDirectory(LibraryLayerScope scope, LibraryKind kind, string? drawingPath = null)
        {
            if (scope == LibraryLayerScope.Default) scope = LibraryLayerScope.Workstation;
            var dir = GetPrimaryKindDirectory(scope, kind, null, drawingPath);
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static string[] ResolveDirectories(string? builtInRoot, string? drawingPath, LibraryKind kind)
        {
            var list = new List<string>();
            var scopes = new[]
            {
                LibraryLayerScope.Default,
                LibraryLayerScope.Company,
                LibraryLayerScope.Workstation,
                LibraryLayerScope.Project,
            };

            foreach (var scope in scopes)
            {
                var root = ResolveLayerRoot(scope, builtInRoot, drawingPath);
                if (string.IsNullOrWhiteSpace(root)) continue;
                // Với tầng Default ưu tiên folder số ít trước; các tầng ngoài giữ nguyên thứ tự
                var dirs = GetKindDirectories(root!, kind);
                if (scope == LibraryLayerScope.Default && kind == LibraryKind.Catalog)
                {
                    dirs = dirs.Reverse().ToList();
                }

                foreach (var d in dirs)
                {
                    if (!list.Contains(d, StringComparer.OrdinalIgnoreCase))
                    {
                        list.Add(d);
                    }
                }
            }

            return list.ToArray();
        }

        public static PipeCatalog LoadCatalog(string? builtInRoot = null, string? drawingPath = null)
            => CatalogFiles.LoadLayers(ResolveDirectories(builtInRoot, drawingPath, LibraryKind.Catalog));

        public static PmsLibrary LoadPms(string? builtInRoot = null, string? drawingPath = null)
            => PmsFiles.LoadLayers(ResolveDirectories(builtInRoot, drawingPath, LibraryKind.Pms));

        public static ShapeLibrary LoadShapes(string? builtInRoot = null, string? drawingPath = null)
            => ShapeFiles.LoadLayers(ResolveDirectories(builtInRoot, drawingPath, LibraryKind.Shape));

        public static bool IsFileEnabled(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            var dir = Path.GetDirectoryName(filePath);
            if (string.IsNullOrWhiteSpace(dir)) return true;

            var fileName = Path.GetFileName(filePath);
            var folderName = Path.GetFileName(dir);
            var kind = InferKindFromFolderName(folderName);

            foreach (var candidateRoot in new[] { dir, Path.GetDirectoryName(dir) })
            {
                if (string.IsNullOrWhiteSpace(candidateRoot)) continue;
                var manifestPath = Path.Combine(candidateRoot!, ManifestFileName);
                if (!File.Exists(manifestPath)) continue;

                var manifest = ReadManifest(manifestPath);
                var match = manifest.Entries.FirstOrDefault(e =>
                    string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                    (kind == null || string.Equals(e.Kind, KindKey(kind.Value), StringComparison.OrdinalIgnoreCase)));
                if (match != null) return match.Enabled;
            }

            return true;
        }

        public static List<LibraryEntryInfo> ListEntries(string? builtInRoot = null, string? drawingPath = null)
        {
            var result = new List<LibraryEntryInfo>();
            var scopes = new[]
            {
                LibraryLayerScope.Default,
                LibraryLayerScope.Company,
                LibraryLayerScope.Workstation,
                LibraryLayerScope.Project,
            };
            var kinds = new[] { LibraryKind.Catalog, LibraryKind.Pms, LibraryKind.Shape };

            foreach (var scope in scopes)
            {
                var root = ResolveLayerRoot(scope, builtInRoot, drawingPath);
                if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;

                var manifestPath = Path.Combine(root!, ManifestFileName);
                var manifest = File.Exists(manifestPath) ? ReadManifest(manifestPath) : new LibraryManifest();

                foreach (var kind in kinds)
                {
                    var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var dir in GetKindDirectories(root!, kind))
                    {
                        if (!Directory.Exists(dir)) continue;
                        foreach (var path in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                        {
                            if (!seenPaths.Add(path)) continue;
                            var fileName = Path.GetFileName(path);
                            if (string.Equals(fileName, ManifestFileName, StringComparison.OrdinalIgnoreCase) ||
                                fileName.StartsWith("_", StringComparison.Ordinal))
                            {
                                continue;
                            }

                            var meta = manifest.Entries.FirstOrDefault(e =>
                                string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(e.Kind, KindKey(kind), StringComparison.OrdinalIgnoreCase));

                            var (summary, fileVerified) = InspectFileSummary(path, kind);
                            result.Add(new LibraryEntryInfo
                            {
                                Scope = scope,
                                Kind = kind,
                                FileName = fileName,
                                FilePath = path,
                                DirectoryPath = dir,
                                Enabled = meta?.Enabled ?? true,
                                Verified = meta?.Verified ?? fileVerified,
                                Summary = summary,
                                SourceDocument = meta?.SourceDocument,
                                ImportedAtUtc = meta?.ImportedAtUtc,
                                Note = meta?.Note,
                            });
                        }
                    }
                }
            }

            return result;
        }

        public static string SaveLibraryFile(
            LibraryLayerScope scope,
            LibraryKind kind,
            string fileName,
            string jsonContent,
            string? sourceDocument = null,
            bool verified = false,
            string? note = null,
            string? drawingPath = null)
        {
            if (scope == LibraryLayerScope.Default)
            {
                throw new InvalidOperationException("Không ghi đè vào tầng mặc định của gói cài. Hãy chọn Cá nhân, Công ty hoặc Dự án.");
            }

            var safeName = SanitizeJsonFileName(fileName);
            var targetDir = EnsureWritableDirectory(scope, kind, drawingPath);
            var targetPath = Path.Combine(targetDir, safeName);
            File.WriteAllText(targetPath, jsonContent, new UTF8Encoding(false));

            var root = ResolveLayerRoot(scope, null, drawingPath)!;
            UpdateManifestEntry(root, kind, safeName, entry =>
            {
                entry.Enabled = true;
                entry.Verified = verified;
                if (!string.IsNullOrWhiteSpace(sourceDocument)) entry.SourceDocument = sourceDocument;
                entry.ImportedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(note)) entry.Note = note;
            });

            return targetPath;
        }

        public static void SetEntryEnabled(LibraryLayerScope scope, LibraryKind kind, string filePath, bool enabled, string? drawingPath = null)
        {
            var root = ResolveLayerRoot(scope, null, drawingPath);
            if (string.IsNullOrWhiteSpace(root)) return;
            var fileName = Path.GetFileName(filePath);
            Directory.CreateDirectory(root!);

            UpdateManifestEntry(root!, kind, fileName, entry => entry.Enabled = enabled);
        }

        public static bool RemoveUserFile(LibraryLayerScope scope, LibraryKind kind, string filePath, string? drawingPath = null)
        {
            if (scope == LibraryLayerScope.Default)
            {
                throw new InvalidOperationException("Không xóa tệp mặc định đi kèm phần mềm; chỉ có thể tắt bằng dấu tích.");
            }

            var removed = false;
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
                removed = true;
            }

            var root = ResolveLayerRoot(scope, null, drawingPath);
            if (!string.IsNullOrWhiteSpace(root))
            {
                var manifestPath = Path.Combine(root!, ManifestFileName);
                if (File.Exists(manifestPath))
                {
                    var manifest = ReadManifest(manifestPath);
                    var fileName = Path.GetFileName(filePath);
                    manifest.Entries.RemoveAll(e =>
                        string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(e.Kind, KindKey(kind), StringComparison.OrdinalIgnoreCase));
                    WriteManifest(manifestPath, manifest);
                }
            }

            return removed;
        }

        private static (string Summary, bool Verified) InspectFileSummary(string path, LibraryKind kind)
        {
            try
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                if (kind == LibraryKind.Catalog)
                {
                    var cat = PipeCatalog.ParseFile(json);
                    return ($"{cat.Standard} ({cat.Pipes.Count} ống, {cat.Fittings.Count} phụ kiện)", cat.Verified);
                }

                if (kind == LibraryKind.Pms)
                {
                    var pms = PmsLibrary.ParseFile(json);
                    var classNames = pms.Classes.Select(c => c.Spec).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
                    var preview = classNames.Count > 0 ? string.Join(", ", classNames.Take(4)) + (classNames.Count > 4 ? "..." : "") : $"{pms.MaterialStandards.Count} ánh xạ";
                    return ($"{pms.Classes.Count} Spec [{preview}]", false);
                }

                var lib = new ShapeLibrary();
                var recipe = lib.AddJson(json, "inspect", Path.GetFileName(path));
                return recipe != null
                    ? ($"Shape '{recipe.Id}' ({recipe.Primitives.Count} khối)", true)
                    : ("Shape JSON không hợp lệ", false);
            }
            catch (Exception ex)
            {
                return ($"Lỗi đọc tệp: {ex.Message}", false);
            }
        }

        private static void UpdateManifestEntry(string root, LibraryKind kind, string fileName, Action<LibraryManifestEntry> update)
        {
            var manifestPath = Path.Combine(root, ManifestFileName);
            var manifest = File.Exists(manifestPath) ? ReadManifest(manifestPath) : new LibraryManifest();
            var key = KindKey(kind);
            var existing = manifest.Entries.FirstOrDefault(e =>
                string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Kind, key, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                existing = new LibraryManifestEntry { Kind = key, FileName = fileName };
                manifest.Entries.Add(existing);
            }

            update(existing);
            WriteManifest(manifestPath, manifest);
        }

        private static LibraryManifest ReadManifest(string path)
        {
            try
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                return JsonSerializer.Deserialize<LibraryManifest>(json, JsonOptions) ?? new LibraryManifest();
            }
            catch (Exception)
            {
                return new LibraryManifest();
            }
        }

        private static void WriteManifest(string path, LibraryManifest manifest)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOptions), new UTF8Encoding(false));
        }

        private static string KindKey(LibraryKind kind) => kind switch
        {
            LibraryKind.Catalog => "catalog",
            LibraryKind.Pms => "pms",
            LibraryKind.Shape => "shape",
            _ => "catalog"
        };

        private static LibraryKind? InferKindFromFolderName(string? folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName)) return null;
            var f = folderName!.Trim().ToLowerInvariant();
            if (f == "catalog" || f == "catalogs") return LibraryKind.Catalog;
            if (f == "pms") return LibraryKind.Pms;
            if (f == "shapes" || f == "shape") return LibraryKind.Shape;
            return null;
        }

        private static string SanitizeJsonFileName(string raw)
        {
            var name = Path.GetFileNameWithoutExtension(string.IsNullOrWhiteSpace(raw) ? "custom-library" : raw.Trim());
            var invalid = Path.GetInvalidFileNameChars();
            var clean = new string(name.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray()).Trim('-');
            if (string.IsNullOrEmpty(clean)) clean = "custom-library";
            return clean + ".json";
        }
    }
}
