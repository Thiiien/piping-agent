using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Profile;

namespace PipingAgent.Iso
{
    /// <summary>Tờ bản vẽ đưa vào quy trình ghép nối tuyến.</summary>
    public sealed class StitchTarget
    {
        public string FilePath { get; set; } = string.Empty;

        public string SheetName { get; set; } = string.Empty;

        public int SheetNumber { get; set; } = 1;

        public PipingModel Model { get; set; } = new PipingModel();
    }

    /// <summary>
    /// Thuật toán ghép nối không gian đa tờ bản vẽ Isometric (Continuous Isometric Stitching), ADR-28.
    /// Tự động liên kết các phân đoạn mô hình đường ống từ nhiều tờ bản vẽ liên tiếp vào một không gian 3D thống nhất.
    /// </summary>
    public static class IsoStitcher
    {
        private static readonly char[] ExtraInvalidFileChars = { '"', '/', '\\', ':', '*', '?', '<', '>', '|' };

        private static string StripModelSuffix(string fileNameWithoutExt) =>
            Regex.Replace(fileNameWithoutExt, @"[-_\s]*Model$", "", RegexOptions.IgnoreCase);

        /// <summary>Làm sạch tên tệp/tuyến trước khi ghép vào đường dẫn lưu DWG trên Windows.</summary>
        public static string SanitizeFileName(string? name, string fallback = "Piping-3D")
        {
            if (string.IsNullOrWhiteSpace(name)) return fallback;
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new System.Text.StringBuilder(name!.Length);
            foreach (var ch in name)
            {
                if (Array.IndexOf(invalid, ch) >= 0 || Array.IndexOf(ExtraInvalidFileChars, ch) >= 0 || char.IsControl(ch))
                {
                    sb.Append('_');
                }
                else
                {
                    sb.Append(ch);
                }
            }
            var cleaned = Regex.Replace(sb.ToString(), @"_+", "_").Trim(' ', '.', '_');
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }

        /// <summary>Trích xuất số hiệu tuyến (Line Tag) từ tên tệp hoặc đường dẫn.</summary>
        public static string ExtractLineTag(string filenameOrTag)
        {
            if (string.IsNullOrWhiteSpace(filenameOrTag)) return "UNKNOWN_LINE";
            var name = StripModelSuffix(Path.GetFileNameWithoutExtension(filenameOrTag));
            // Khớp các mẫu kết thúc bằng số tờ: -01, _01, -1, _1, Sheet1, Sh01, (1)...
            var match = Regex.Match(
                name,
                @"^(.*?)[-_\s]*(?:sheet|sh)?[-_\s]*0*(\d+)(?:\s*\(\d+\))?$",
                RegexOptions.IgnoreCase);
            if (match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
            {
                return match.Groups[1].Value.TrimEnd('-', '_', ' ');
            }
            return name;
        }

        /// <summary>Trích xuất số thứ tự tờ (Sheet Number) từ tên tệp.</summary>
        public static int ExtractSheetNumber(string filenameOrTag)
        {
            if (string.IsNullOrWhiteSpace(filenameOrTag)) return 1;
            var name = StripModelSuffix(Path.GetFileNameWithoutExtension(filenameOrTag));
            var match = Regex.Match(
                name,
                @"(?:sheet|sh)?[-_\s]*0*(\d+)(?:\s*\(\d+\))?$",
                RegexOptions.IgnoreCase);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var sheet))
            {
                return sheet;
            }
            return 1;
        }

        /// <summary>Lấy điểm đầu tuyến của mô hình.</summary>
        public static Point3? GetStartPoint(PipingModel model)
        {
            if (model.Runs.Count == 0) return null;
            var r = model.Runs[0];
            if (r.PlanPoints.Count == 0) return null;
            var z = r.Elevation.Raw;
            return new Point3(r.PlanPoints[0].X, r.PlanPoints[0].Y, z);
        }

        /// <summary>Lấy điểm kết thúc tuyến của mô hình.</summary>
        public static Point3? GetEndPoint(PipingModel model)
        {
            if (model.Runs.Count == 0) return null;
            var r = model.Runs[model.Runs.Count - 1];
            if (r.PlanPoints.Count == 0) return null;
            var z = r.EndElevation ?? r.Elevation.Raw;
            var p = r.PlanPoints[r.PlanPoints.Count - 1];
            return new Point3(p.X, p.Y, z);
        }

        /// <summary>
        /// Ghép nối liên tục danh sách các mô hình isometric của cùng một tuyến ống thành một PipingModel 3D duy nhất.
        /// </summary>
        public static PipingModel StitchContinuous(
            IReadOnlyList<StitchTarget> targets,
            PipeCatalog? catalog,
            ConventionProfile? profile = null) =>
            StitchContinuous(targets, catalog, profile, matchContinuations: true);

        /// <summary>
        /// Ghép nối danh sách các mô hình isometric của cùng một tuyến ống thành một PipingModel 3D duy nhất.
        /// Khi <paramref name="matchContinuations"/> là false, giữ nguyên tọa độ gốc từng tờ thay vì tịnh tiến theo đầu mút nối tiếp.
        /// </summary>
        public static PipingModel StitchContinuous(
            IReadOnlyList<StitchTarget> targets,
            PipeCatalog? catalog,
            ConventionProfile? profile,
            bool matchContinuations)
        {
            if (targets == null || targets.Count == 0) return new PipingModel();
            if (targets.Count == 1) return targets[0].Model;

            var ordered = targets.OrderBy(t => t.SheetNumber).ToList();
            var sheets = new List<MergeSheet>();
            Point3? previousExit = null;

            for (var i = 0; i < ordered.Count; i++)
            {
                var target = ordered[i];
                var m = target.Model;
                var currentOffset = Vector3.Zero;

                if (i == 0 || !matchContinuations)
                {
                    if (i == 0) previousExit = GetEndPoint(m);
                    sheets.Add(new MergeSheet
                    {
                        Name = string.IsNullOrEmpty(target.SheetName) ? $"Sheet {target.SheetNumber}" : target.SheetName,
                        Model = m,
                        Offset = Vector3.Zero,
                        OffsetBy = i == 0 ? "tờ gốc (Sheet 1)" : "giữ nguyên tọa độ gốc"
                    });
                }
                else
                {
                    var entrance = GetStartPoint(m);
                    if (previousExit.HasValue && entrance.HasValue)
                    {
                        var dx = previousExit.Value.X - entrance.Value.X;
                        var dy = previousExit.Value.Y - entrance.Value.Y;
                        var dz = previousExit.Value.Z - entrance.Value.Z;
                        var distSq = dx * dx + dy * dy + dz * dz;

                        // Nếu khoảng cách > 50mm, tức tờ sau chưa ở tọa độ trắc địa chung, thực hiện tịnh tiến để nối khớp mút
                        if (distSq > 2500)
                        {
                            currentOffset = new Vector3(dx, dy, dz);
                        }
                    }

                    var exit = GetEndPoint(m);
                    if (exit.HasValue)
                    {
                        previousExit = exit.Value + currentOffset;
                    }

                    sheets.Add(new MergeSheet
                    {
                        Name = string.IsNullOrEmpty(target.SheetName) ? $"Sheet {target.SheetNumber}" : target.SheetName,
                        Model = m,
                        Offset = currentOffset,
                        OffsetBy = currentOffset == Vector3.Zero ? "toạ độ trắc địa chung" : "nối tiếp đầu mút tờ trước"
                    });
                }
            }

            var mergedTag = ExtractLineTag(ordered[0].FilePath);
            var merged = IsoMerge.Merge(sheets, Array.Empty<ReferenceStub>(), mergedTag);
            IsoPipeline.Complete(merged, catalog, profile);
            return merged;
        }
    }
}
