using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PipingAgent.Core;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Ir.Json;
using PipingAgent.Core.Pms;
using PipingAgent.Core.Shapes;

namespace PipingAgent.Hosting
{
    public sealed class ImportPreviewResult
    {
        public bool Ok { get; set; }

        public bool RequiresAi { get; set; }

        public LibraryKind DetectedKind { get; set; }

        public string SourceFormat { get; set; } = string.Empty;

        public string SourcePath { get; set; } = string.Empty;

        public string SuggestedFileName { get; set; } = string.Empty;

        public string GeneratedJson { get; set; } = string.Empty;

        public string Summary { get; set; } = string.Empty;

        public int ItemCount { get; set; }

        public bool Verified { get; set; }

        public string? ExtractedText { get; set; }

        public List<string> Warnings { get; } = new List<string>();

        public List<string> Errors { get; } = new List<string>();
    }

    public delegate (bool Ok, IReadOnlyList<string> Pages, string? Error) PdfPageTextExtractor(string pdfPath);

    /// <summary>
    /// Bộ nạp & chuyển đổi tài liệu kỹ thuật thành Catalog / PMS / Shape JSON (ADR-0056).
    /// Hỗ trợ 100% offline cho JSON, CSV/TSV, XLSX OpenXML thuần, bảng Markdown;
    /// và hỗ trợ trích xuất qua PdfPig + AI cho PDF vector hoặc Markdown tự do.
    /// </summary>
    public static class DocumentImporter
    {
        private static readonly JsonSerializerOptions JsonOptions = IrJson.CreateOptions(indented: true);

        private static readonly Dictionary<string, int> NpsToDnMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["1/8"] = 6,
            ["1/4"] = 8,
            ["3/8"] = 10,
            ["1/2"] = 15,
            ["3/4"] = 20,
            ["1"] = 25,
            ["1-1/4"] = 32,
            ["1.25"] = 32,
            ["1-1/2"] = 40,
            ["1.5"] = 40,
            ["2"] = 50,
            ["2-1/2"] = 65,
            ["2.5"] = 65,
            ["3"] = 80,
            ["3-1/2"] = 90,
            ["3.5"] = 90,
            ["4"] = 100,
            ["5"] = 125,
            ["6"] = 150,
            ["8"] = 200,
            ["10"] = 250,
            ["12"] = 300,
            ["14"] = 350,
            ["16"] = 400,
            ["18"] = 450,
            ["20"] = 500,
            ["24"] = 600,
            ["28"] = 700,
            ["30"] = 750,
            ["32"] = 800,
            ["36"] = 900,
            ["40"] = 1000,
            ["42"] = 1050,
            ["48"] = 1200,
        };

        private static readonly HashSet<string> CatalogMetaColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "standard", "catalogstandard", "title", "type", "fittingtype", "dn", "nps", "size",
            "dn2", "rating", "class", "endconnection", "end", "conn", "schedule", "sch",
            "shapeid", "partnumber", "unit", "units", "od", "wall", "verified", "note"
        };

        private static readonly string[] PipingPageKeywords =
        {
            "DN", "NPS", "SCHEDULE", "SCH", "RATING", "CLASS", "ASME", "JIS", "FLANGE",
            "VALVE", "ELBOW", "TEE", "REDUCER", "PIPE", "SPEC", "PMS", "OD", "MM", "INCH"
        };

        public static ImportPreviewResult InspectAndPrepare(
            string filePath,
            LibraryKind? kindHint = null,
            string? pageRange = null,
            PdfPageTextExtractor? pdfExtractor = null)
        {
            var result = new ImportPreviewResult { SourcePath = filePath ?? string.Empty };
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                result.Errors.Add($"Không tìm thấy tệp nguồn: '{filePath}'.");
                return result;
            }

            var path = filePath!;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var baseName = Path.GetFileNameWithoutExtension(path);
            result.SourceFormat = ext.TrimStart('.');

            try
            {
                switch (ext)
                {
                    case ".json":
                        return PrepareJson(path, kindHint);

                    case ".csv":
                    case ".tsv":
                    {
                        var delim = ext == ".tsv" ? '\t' : ',';
                        var rows = ParseDelimited(File.ReadAllText(path, Encoding.UTF8), delim);
                        return ConvertTabularRows(rows, path, baseName, result.SourceFormat, kindHint);
                    }

                    case ".xlsx":
                    {
                        var rows = ReadXlsxFirstMatchingSheet(path, kindHint);
                        return ConvertTabularRows(rows, path, baseName, "xlsx", kindHint);
                    }

                    case ".md":
                    case ".markdown":
                    case ".txt":
                    {
                        var md = File.ReadAllText(path, Encoding.UTF8);
                        var tableRows = TryExtractFirstMarkdownTable(md);
                        if (tableRows != null && tableRows.Count >= 2 && LooksLikeStructuredLibraryHeader(tableRows[0]))
                        {
                            var tabRes = ConvertTabularRows(tableRows, path, baseName, "md", kindHint);
                            if (tabRes.Ok) return tabRes;
                        }

                        result.Ok = true;
                        result.RequiresAi = true;
                        result.DetectedKind = kindHint ?? InferKindFromText(md);
                        result.SuggestedFileName = baseName + ".json";
                        result.ExtractedText = TruncateForAi(md);
                        result.Summary = $"Tài liệu văn bản/Markdown ({md.Length} ký tự) sẵn sàng trích xuất qua AI.";
                        return result;
                    }

                    case ".pdf":
                        return PreparePdf(path, baseName, kindHint, pageRange, pdfExtractor);

                    default:
                        result.Errors.Add($"Chưa hỗ trợ định dạng '{ext}'. Chỉ hỗ trợ .json, .csv, .tsv, .xlsx, .md, .pdf.");
                        return result;
                }
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Lỗi đọc '{Path.GetFileName(filePath)}': {ex.Message}");
                return result;
            }
        }

        public static string BuildAiExtractionPrompt(LibraryKind? kindHint, string sourceFileName, string extractedText)
        {
            var kindText = kindHint switch
            {
                LibraryKind.Catalog => "Catalog (kích thước hình học mm theo tiêu chuẩn/hãng)",
                LibraryKind.Pms => "PMS - Piping Material Specification (quy cách tuyến ống theo mã Spec và dải DN)",
                LibraryKind.Shape => "Shape Recipe (khuôn khối 3D tham số)",
                _ => "Tự nhận diện xem tài liệu là Catalog kích thước hay PMS (Piping Spec)"
            };

            return
                $"Hãy trích xuất chính xác dữ liệu từ tài liệu kỹ thuật '{sourceFileName}' thành JSON chuẩn cho Piping Agent.\n" +
                $"Mục tiêu loại thư viện: {kindText}.\n\n" +
                "QUY TẮC BẮT BUỘC:\n" +
                "1. CHỈ trả về DUY NHẤT một khối JSON hợp lệ (không giải thích thừa ngoài JSON).\n" +
                "2. Nếu là Catalog (schemaVersion \"1.0\", units \"mm\", verified false):\n" +
                "   - Đổi mọi kích thước từ inch sang mm (× 25.4) và cỡ NPS sang DN nguyên (1/2\"→15, 3/4\"→20, 1\"→25, 1-1/2\"→40, 2\"→50, 3\"→80, 4\"→100, 6\"→150, 8\"→200...).\n" +
                "   - Cấu trúc: { \"schemaVersion\": \"1.0\", \"standard\": \"<MÃ>\", \"title\": \"...\", \"units\": \"mm\", \"verified\": false, \"pipes\": [{ \"dn\": 100, \"schedule\": \"40\", \"od\": 114.3, \"wall\": { \"40\": 6.02 } }], \"fittings\": [{ \"type\": \"FLG_WN|FLG_SO|FLG_BL|ELL90LR|TEE|RED|CAP|VALVE_GATE|...\", \"dn\": 100, \"dn2\": null, \"rating\": \"150#\", \"endConnection\": \"RF\", \"partNumber\": null, \"dims\": { \"OD\": 229, \"tf\": 23.9, \"L\": 102, \"BC\": 190.5, \"N\": 8, \"hole\": 19.0 } }] }.\n" +
                "3. Nếu là PMS (schemaVersion \"1.0\"):\n" +
                "   - Cấu trúc: { \"schemaVersion\": \"1.0\", \"title\": \"...\", \"materialStandards\": [{ \"material\": \"A53-B\", \"rating\": null, \"endConnection\": null, \"componentCategory\": \"pipe\", \"catalogStandard\": \"ASME-B36.10\" }], \"branchTables\": {}, \"classes\": [{ \"spec\": \"A041\", \"description\": \"...\", \"baseMaterial\": \"A53-B\", \"defaultRating\": \"150#\", \"branchTable\": \"T1\", \"items\": [{ \"component\": \"pipe|elbow|tee|reducer|flange|flange_blind|valve_gate|...\", \"minDn\": 15, \"maxDn\": 600, \"material\": \"...\", \"endConnection\": \"RF|BW|SW|BE|PT\", \"rating\": \"150#\", \"schedule\": \"STD\", \"shapeHint\": \"wn|so|blind|flanged|butt_weld|socket_weld\", \"catalogStandard\": null, \"operator\": \"lever|gear|handwheel\", \"isDefault\": true }] }] }.\n\n" +
                "NỘI DUNG TÀI LIỆU NGUỒN:\n" +
                extractedText;
        }

        public static ImportPreviewResult ValidateAiExtractedJson(string rawAiResponse, string sourceFileName, LibraryKind? kindHint = null)
        {
            var res = new ImportPreviewResult
            {
                SourcePath = sourceFileName,
                SourceFormat = Path.GetExtension(sourceFileName).TrimStart('.'),
                SuggestedFileName = Path.GetFileNameWithoutExtension(sourceFileName) + ".json",
            };

            var cleaned = StripJsonCodeFences(rawAiResponse);
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                res.Errors.Add("AI không trả về dữ liệu JSON hợp lệ.");
                return res;
            }

            try
            {
                return ValidateAndStampJson(cleaned, sourceFileName, kindHint, forceUnverifiedExternal: true);
            }
            catch (Exception ex)
            {
                res.Errors.Add($"JSON trích xuất chưa hợp lệ: {ex.Message}");
                res.GeneratedJson = cleaned;
                return res;
            }
        }

        public static ImportPreviewResult ValidateJsonText(string json, string sourceName, LibraryKind? kindHint = null)
            => ValidateAndStampJson(json, sourceName, kindHint, forceUnverifiedExternal: false);

        public static void ExportCatalogCsvTemplate(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Mẫu Catalog Piping Agent — giữ nguyên hàng tiêu đề; hỗ trợ units=mm hoặc inch (tự quy đổi × 25.4 sang mm)");
            sb.AppendLine("Standard,Kind,Type,DN,Dn2,Rating,EndConnection,Schedule,OD,Wall,tf,L,BC,N,hole,C,M,H,Unit,Note");
            sb.AppendLine("ASME-B16.5,fitting,FLG_WN,100,,600#,RF,,273.0,,38.1,102.0,215.9,8,25.4,,,,mm,Mặt bích cổ hàn 600#");
            sb.AppendLine("ASME-B16.5,fitting,FLG_SO,100,,600#,RF,,273.0,,38.1,64.0,215.9,8,25.4,,,,mm,Mặt bích trượt 600#");
            sb.AppendLine("CUSTOM-PIPE,pipe,PIPE,100,,,,80,114.3,8.56,,,,,,,,,mm,Ống SCH80");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        public static void ExportPmsCsvTemplate(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Mẫu Piping Spec (PMS) Piping Agent — hỗ trợ cỡ DN (100) hoặc NPS (4\")");
            sb.AppendLine("Spec,Description,BaseMaterial,DefaultRating,BranchTable,Component,MinDn,MaxDn,Material,Rating,Schedule,EndConnection,ShapeHint,CatalogStandard,Operator,IsDefault,PartNumber,Notes");
            sb.AppendLine("P901,Carbon Steel 600# Process,A106-B,600#,T4,pipe,15,300,A106-B,,80,BE,,ASME-B36.10,,true,,Ống chính");
            sb.AppendLine("P901,Carbon Steel 600# Process,A106-B,600#,T4,elbow,15,40,A105,,80,SW,socket_weld,ASME-B16.9,,true,,Co hàn lồng");
            sb.AppendLine("P901,Carbon Steel 600# Process,A106-B,600#,T4,elbow,50,300,A234-WPB,,80,BW,butt_weld,ASME-B16.9,,true,,Co hàn đối đầu");
            sb.AppendLine("P901,Carbon Steel 600# Process,A106-B,600#,T4,flange,15,300,A105,600#,,RF,wn,ASME-B16.5,,true,,Bích cổ hàn");
            sb.AppendLine("P901,Carbon Steel 600# Process,A106-B,600#,T4,valve_gate,50,300,A216-WCB,600#,,RF,flanged,ASME-B16.10,handwheel,true,,Van cổng");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        public static void ExportCatalogXlsxTemplate(string path)
        {
            var rows = new List<IReadOnlyList<string>>
            {
                new[] { "Standard", "Kind", "Type", "DN", "Dn2", "Rating", "EndConnection", "Schedule", "OD", "Wall", "tf", "L", "BC", "N", "hole", "C", "M", "H", "Unit", "Note" },
                new[] { "ASME-B16.5", "fitting", "FLG_WN", "100", "", "600#", "RF", "", "273.0", "", "38.1", "102.0", "215.9", "8", "25.4", "", "", "", "mm", "Mặt bích cổ hàn 600#" },
                new[] { "CUSTOM-PIPE", "pipe", "PIPE", "100", "", "", "", "80", "114.3", "8.56", "", "", "", "", "", "", "", "", "mm", "Ống SCH80" },
            };
            WriteMinimalXlsx(path, "Catalog", rows);
        }

        public static void ExportPmsXlsxTemplate(string path)
        {
            var rows = new List<IReadOnlyList<string>>
            {
                new[] { "Spec", "Description", "BaseMaterial", "DefaultRating", "BranchTable", "Component", "MinDn", "MaxDn", "Material", "Rating", "Schedule", "EndConnection", "ShapeHint", "CatalogStandard", "Operator", "IsDefault", "PartNumber", "Notes" },
                new[] { "P901", "Carbon Steel 600# Process", "A106-B", "600#", "T4", "pipe", "15", "300", "A106-B", "", "80", "BE", "", "ASME-B36.10", "", "true", "", "Ống chính" },
                new[] { "P901", "Carbon Steel 600# Process", "A106-B", "600#", "T4", "flange", "15", "300", "A105", "600#", "", "RF", "wn", "ASME-B16.5", "", "true", "", "Bích cổ hàn" },
            };
            WriteMinimalXlsx(path, "PMS", rows);
        }

        private static ImportPreviewResult PrepareJson(string filePath, LibraryKind? kindHint)
        {
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            return ValidateAndStampJson(json, Path.GetFileName(filePath), kindHint, forceUnverifiedExternal: false);
        }

        private static ImportPreviewResult PreparePdf(
            string filePath,
            string baseName,
            LibraryKind? kindHint,
            string? pageRange,
            PdfPageTextExtractor? pdfExtractor)
        {
            var res = new ImportPreviewResult
            {
                SourcePath = filePath,
                SourceFormat = "pdf",
                SuggestedFileName = baseName + ".json",
            };

            if (pdfExtractor == null)
            {
                res.Errors.Add("Phiên hiện tại chưa gắn bộ đọc PDF vector text. Vui lòng dùng AutoCAD / Cli hoặc xuất sang Excel/CSV.");
                return res;
            }

            var (ok, pages, error) = pdfExtractor(filePath);
            if (!ok)
            {
                res.Errors.Add(error ?? "Không đọc được tệp PDF.");
                return res;
            }

            if (pages == null || pages.Count == 0)
            {
                res.Errors.Add("Tệp PDF không có trang nào.");
                return res;
            }

            List<int> selectedIndices;
            if (!string.IsNullOrWhiteSpace(pageRange))
            {
                selectedIndices = ParsePageRange(pageRange!, pages.Count);
                if (selectedIndices.Count == 0)
                {
                    res.Errors.Add($"Khoảng trang '{pageRange}' không hợp lệ (tệp có {pages.Count} trang).");
                    return res;
                }
            }
            else
            {
                // Tự lọc các trang có chứa từ khóa bảng thông số đường ống; nếu không khớp thì lấy tối đa 15 trang đầu có chữ
                selectedIndices = new List<int>();
                for (var i = 0; i < pages.Count; i++)
                {
                    var text = pages[i] ?? string.Empty;
                    if (ContainsPipingKeywords(text)) selectedIndices.Add(i + 1);
                }

                if (selectedIndices.Count == 0)
                {
                    for (var i = 0; i < Math.Min(15, pages.Count); i++) selectedIndices.Add(i + 1);
                }
                else if (selectedIndices.Count > 20)
                {
                    res.Warnings.Add($"Tìm thấy {selectedIndices.Count} trang chứa từ khóa bảng; chỉ trích trước 20 trang đầu (hãy nhập khoảng trang hẹp hơn nếu cần).");
                    selectedIndices = selectedIndices.Take(20).ToList();
                }
            }

            var sb = new StringBuilder();
            var totalChars = 0;
            foreach (var pageNo in selectedIndices)
            {
                var text = (pages[pageNo - 1] ?? string.Empty).Trim();
                totalChars += text.Count(c => !char.IsWhiteSpace(c));
                if (text.Length > 0)
                {
                    sb.AppendLine($"--- [Trang {pageNo}] ---");
                    sb.AppendLine(text);
                    sb.AppendLine();
                }
            }

            if (totalChars < Math.Max(20, selectedIndices.Count * 5))
            {
                res.Errors.Add("Tệp PDF không có lớp văn bản (PDF scan ảnh). Vui lòng dùng PDF có text vector, Excel (.xlsx), CSV hoặc JSON.");
                return res;
            }

            var extracted = TruncateForAi(sb.ToString());
            res.Ok = true;
            res.RequiresAi = true;
            res.DetectedKind = kindHint ?? InferKindFromText(extracted);
            res.ExtractedText = extracted;
            res.Summary = $"Đã trích văn bản từ {selectedIndices.Count}/{pages.Count} trang PDF ({totalChars} ký tự), sẵn sàng bóc tách qua AI.";
            return res;
        }

        private static ImportPreviewResult ValidateAndStampJson(string json, string sourceName, LibraryKind? kindHint, bool forceUnverifiedExternal)
        {
            var res = new ImportPreviewResult
            {
                SourcePath = sourceName,
                SourceFormat = Path.GetExtension(sourceName).TrimStart('.'),
                SuggestedFileName = Path.GetFileNameWithoutExtension(sourceName) + ".json",
            };

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                res.Errors.Add("Gốc JSON phải là đối tượng {}.");
                return res;
            }

            var detected = kindHint ?? DetectJsonKind(root);
            res.DetectedKind = detected;

            if (detected == LibraryKind.Catalog)
            {
                var cat = PipeCatalog.ParseFile(json);
                if (forceUnverifiedExternal)
                {
                    cat.Verified = false;
                    cat.Note = AppendSourceNote(cat.Note, sourceName);
                }

                res.Ok = true;
                res.Verified = cat.Verified;
                res.ItemCount = cat.Pipes.Count + cat.Fittings.Count;
                res.SuggestedFileName = !string.IsNullOrWhiteSpace(cat.Standard)
                    ? cat.Standard.ToLowerInvariant().Replace(" ", "-") + ".json"
                    : Path.GetFileNameWithoutExtension(sourceName) + ".json";
                res.GeneratedJson = JsonSerializer.Serialize(cat, JsonOptions);
                res.Summary = $"Catalog '{cat.Standard}': {cat.Pipes.Count} dòng ống, {cat.Fittings.Count} dòng phụ kiện" + (cat.Verified ? " (Verified)" : " (verified=false)");
                if (!cat.Verified) res.Warnings.Add("Dữ liệu đánh dấu verified=false: tra cứu & dựng 3D bình thường kèm cảnh báo nguồn chưa ký kiểm.");
                return res;
            }

            if (detected == LibraryKind.Pms)
            {
                var pms = PmsLibrary.ParseFile(json);
                if (forceUnverifiedExternal)
                {
                    pms.Note = AppendSourceNote(pms.Note, sourceName);
                }

                var ruleCount = pms.Classes.Sum(c => c.Items?.Count ?? 0);
                res.Ok = true;
                res.Verified = !forceUnverifiedExternal;
                res.ItemCount = ruleCount + pms.MaterialStandards.Count + pms.BranchTables.Count;
                res.SuggestedFileName = (!string.IsNullOrWhiteSpace(pms.Project) ? pms.Project!.ToLowerInvariant() + "-" : "") +
                    Path.GetFileNameWithoutExtension(sourceName) + ".json";
                res.GeneratedJson = JsonSerializer.Serialize(pms, JsonOptions);
                res.Summary = $"PMS: {pms.Classes.Count} Spec ({string.Join(", ", pms.Classes.Select(c => c.Spec))}), {ruleCount} quy tắc, {pms.MaterialStandards.Count} ánh xạ";
                return res;
            }

            var shapeLib = new ShapeLibrary();
            var recipe = shapeLib.AddJson(json, "import", sourceName);
            if (recipe == null)
            {
                foreach (var err in shapeLib.Errors) res.Errors.Add(err);
                if (res.Errors.Count == 0) res.Errors.Add("Shape Recipe JSON không hợp lệ.");
                return res;
            }

            res.Ok = true;
            res.Verified = true;
            res.ItemCount = recipe.Primitives.Count;
            res.SuggestedFileName = recipe.Id.ToLowerInvariant() + ".json";
            res.GeneratedJson = JsonSerializer.Serialize(recipe, JsonOptions);
            res.Summary = $"Shape Recipe '{recipe.Id}': {recipe.Primitives.Count} khối cơ bản";
            return res;
        }

        private static ImportPreviewResult ConvertTabularRows(
            List<List<string>> rawRows,
            string sourcePath,
            string baseName,
            string format,
            LibraryKind? kindHint)
        {
            var res = new ImportPreviewResult
            {
                SourcePath = sourcePath,
                SourceFormat = format,
                SuggestedFileName = baseName + ".json",
            };

            // Bỏ các dòng comment (#...) và dòng trắng ở đầu
            var rows = rawRows
                .Where(r => r.Any(c => !string.IsNullOrWhiteSpace(c)))
                .Where(r => !(r[0].TrimStart().StartsWith("#", StringComparison.Ordinal)))
                .ToList();

            if (rows.Count < 2)
            {
                res.Errors.Add("Bảng dữ liệu phải có ít nhất 1 dòng tiêu đề cột và 1 dòng dữ liệu.");
                return res;
            }

            var headers = rows[0].Select(h => h?.Trim() ?? string.Empty).ToList();
            var detectedKind = kindHint ?? DetectTableKind(headers);
            res.DetectedKind = detectedKind;

            if (detectedKind == LibraryKind.Pms)
            {
                return BuildPmsFromTable(headers, rows.Skip(1).ToList(), sourcePath, baseName, format);
            }

            if (detectedKind == LibraryKind.Catalog)
            {
                return BuildCatalogFromTable(headers, rows.Skip(1).ToList(), sourcePath, baseName, format);
            }

            res.Errors.Add("Shape Recipe cần định dạng JSON; bảng CSV/XLSX chỉ dùng cho Catalog hoặc PMS.");
            return res;
        }

        private static ImportPreviewResult BuildCatalogFromTable(
            List<string> headers,
            List<List<string>> dataRows,
            string sourcePath,
            string baseName,
            string format)
        {
            var res = new ImportPreviewResult
            {
                SourcePath = sourcePath,
                SourceFormat = format,
                DetectedKind = LibraryKind.Catalog,
            };

            var colMap = BuildColumnIndex(headers);
            var catalogFile = new CatalogFile
            {
                SchemaVersion = CoreInfo.CatalogSchemaVersion,
                Standard = baseName.ToUpperInvariant(),
                Title = $"Imported from {Path.GetFileName(sourcePath)}",
                Units = "mm",
                Verified = false,
                Note = AppendSourceNote(null, Path.GetFileName(sourcePath)),
            };

            string? dominantStd = null;
            var inchConvertedCount = 0;

            for (var rIdx = 0; rIdx < dataRows.Count; rIdx++)
            {
                var row = dataRows[rIdx];
                string Cell(params string[] names)
                {
                    foreach (var n in names)
                    {
                        var norm = NormalizeHeader(n);
                        if (colMap.TryGetValue(norm, out var ci) && ci < row.Count)
                        {
                            var val = row[ci]?.Trim();
                            if (!string.IsNullOrEmpty(val)) return val!;
                        }
                    }
                    return string.Empty;
                }

                var std = Cell("standard", "catalogstandard", "std");
                if (!string.IsNullOrEmpty(std) && dominantStd == null) dominantStd = std;

                var dnRaw = Cell("dn", "nps", "size");
                if (!TryParseDn(dnRaw, out var dn, out var npsNote))
                {
                    res.Warnings.Add($"Dòng {rIdx + 2}: bỏ qua vì không đọc được DN/NPS '{dnRaw}'.");
                    continue;
                }

                if (!string.IsNullOrEmpty(npsNote))
                {
                    res.Warnings.Add($"Dòng {rIdx + 2}: quy đổi NPS '{dnRaw}' → DN{dn}.");
                }

                var unitStr = Cell("unit", "units").ToLowerInvariant();
                var rowIsInch = unitStr == "in" || unitStr == "inch" || unitStr == "inches";

                var kindCell = Cell("kind").ToLowerInvariant();
                var typeCell = Cell("type", "fittingtype");
                var schedCell = Cell("schedule", "sch");
                var odCell = Cell("od");
                var wallCell = Cell("wall", "wt", "thickness");

                var isPipe = kindCell == "pipe" || string.Equals(typeCell, "PIPE", StringComparison.OrdinalIgnoreCase)
                    || (string.IsNullOrEmpty(typeCell) && !string.IsNullOrEmpty(odCell) && !string.IsNullOrEmpty(wallCell));

                if (isPipe)
                {
                    if (!TryParseDouble(odCell, out var odVal))
                    {
                        res.Warnings.Add($"Dòng {rIdx + 2} (DN{dn}): thiếu OD cho ống.");
                        continue;
                    }

                    if (rowIsInch || HeaderHasInch(headers, colMap, "od"))
                    {
                        odVal = Math.Round(odVal * 25.4, 2);
                        inchConvertedCount++;
                    }

                    Dictionary<string, double>? wallDict = null;
                    if (TryParseDouble(wallCell, out var wVal) && wVal > 0)
                    {
                        if (rowIsInch || HeaderHasInch(headers, colMap, "wall", "wt", "thickness"))
                        {
                            wVal = Math.Round(wVal * 25.4, 2);
                            inchConvertedCount++;
                        }
                        var schedKey = string.IsNullOrEmpty(schedCell) ? "STD" : schedCell;
                        wallDict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { [schedKey] = wVal };
                    }

                    catalogFile.Pipes.Add(new PipeSize
                    {
                        Dn = dn,
                        Schedule = string.IsNullOrEmpty(schedCell) ? null : schedCell,
                        Od = odVal,
                        Wall = wallDict,
                    });
                }
                else
                {
                    if (string.IsNullOrEmpty(typeCell))
                    {
                        res.Warnings.Add($"Dòng {rIdx + 2} (DN{dn}): thiếu cột Type phụ kiện.");
                        continue;
                    }

                    int? dn2 = null;
                    var dn2Raw = Cell("dn2");
                    if (!string.IsNullOrEmpty(dn2Raw) && TryParseDn(dn2Raw, out var parsedDn2, out _))
                    {
                        dn2 = parsedDn2;
                    }

                    var dims = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    for (var c = 0; c < headers.Count && c < row.Count; c++)
                    {
                        var rawHeader = headers[c].Trim();
                        var cleanKey = StripUnitSuffix(rawHeader);
                        if (string.IsNullOrEmpty(cleanKey) || CatalogMetaColumns.Contains(NormalizeHeader(cleanKey))) continue;
                        if (string.Equals(cleanKey, "Kind", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!TryParseDouble(row[c], out var dimVal)) continue;

                        var isInchCol = rowIsInch || HeaderTokenIndicatesInch(rawHeader);
                        var isCountCol = string.Equals(cleanKey, "N", StringComparison.OrdinalIgnoreCase);
                        if (isInchCol && !isCountCol)
                        {
                            dimVal = Math.Round(dimVal * 25.4, 2);
                            inchConvertedCount++;
                        }

                        dims[cleanKey] = dimVal;
                    }

                    if (!dims.ContainsKey("OD") && TryParseDouble(odCell, out var fittingOd))
                    {
                        if (rowIsInch || HeaderHasInch(headers, colMap, "od"))
                        {
                            fittingOd = Math.Round(fittingOd * 25.4, 2);
                            inchConvertedCount++;
                        }
                        dims["OD"] = fittingOd;
                    }

                    catalogFile.Fittings.Add(new FittingSize
                    {
                        Type = typeCell,
                        Dn = dn,
                        Dn2 = dn2,
                        Rating = NullIfEmpty(Cell("rating", "class")),
                        EndConnection = NullIfEmpty(Cell("endconnection", "end", "conn")),
                        ShapeId = NullIfEmpty(Cell("shapeid")),
                        PartNumber = NullIfEmpty(Cell("partnumber")),
                        Dims = dims,
                    });
                }
            }

            if (!string.IsNullOrEmpty(dominantStd)) catalogFile.Standard = dominantStd!;
            if (inchConvertedCount > 0)
            {
                res.Warnings.Add($"Đã tự động quy đổi {inchConvertedCount} giá trị kích thước từ inch sang mm (× 25.4). Hãy kiểm tra lại bảng xem trước.");
            }

            var total = catalogFile.Pipes.Count + catalogFile.Fittings.Count;
            if (total == 0)
            {
                res.Errors.Add("Không đọc được dòng ống hay phụ kiện hợp lệ nào từ bảng.");
                return res;
            }

            res.Ok = true;
            res.Verified = false;
            res.ItemCount = total;
            res.SuggestedFileName = catalogFile.Standard.ToLowerInvariant().Replace(" ", "-") + ".json";
            res.GeneratedJson = JsonSerializer.Serialize(catalogFile, JsonOptions);
            res.Summary = $"Catalog '{catalogFile.Standard}': {catalogFile.Pipes.Count} ống, {catalogFile.Fittings.Count} phụ kiện (chờ xác nhận lưu).";
            return res;
        }

        private static ImportPreviewResult BuildPmsFromTable(
            List<string> headers,
            List<List<string>> dataRows,
            string sourcePath,
            string baseName,
            string format)
        {
            var res = new ImportPreviewResult
            {
                SourcePath = sourcePath,
                SourceFormat = format,
                DetectedKind = LibraryKind.Pms,
                SuggestedFileName = baseName.ToLowerInvariant().Replace(" ", "-") + ".json",
            };

            var colMap = BuildColumnIndex(headers);
            var pmsFile = new PmsFile
            {
                SchemaVersion = CoreInfo.PmsSchemaVersion,
                Title = $"Imported PMS from {Path.GetFileName(sourcePath)}",
                Note = AppendSourceNote(null, Path.GetFileName(sourcePath)),
            };

            var classMap = new Dictionary<string, PmsClass>(StringComparer.OrdinalIgnoreCase);

            for (var rIdx = 0; rIdx < dataRows.Count; rIdx++)
            {
                var row = dataRows[rIdx];
                string Cell(params string[] names)
                {
                    foreach (var n in names)
                    {
                        var norm = NormalizeHeader(n);
                        if (colMap.TryGetValue(norm, out var ci) && ci < row.Count)
                        {
                            var val = row[ci]?.Trim();
                            if (!string.IsNullOrEmpty(val)) return val!;
                        }
                    }
                    return string.Empty;
                }

                var spec = Cell("spec", "pipingspec", "classcode");
                var comp = Cell("component", "type");
                if (string.IsNullOrEmpty(spec) || string.IsNullOrEmpty(comp))
                {
                    res.Warnings.Add($"Dòng {rIdx + 2}: thiếu 'Spec' hoặc 'Component', đã bỏ qua.");
                    continue;
                }

                if (!classMap.TryGetValue(spec, out var cls))
                {
                    cls = new PmsClass
                    {
                        Spec = spec,
                        Description = NullIfEmpty(Cell("description")),
                        BaseMaterial = NullIfEmpty(Cell("basematerial")),
                        DefaultRating = NullIfEmpty(Cell("defaultrating")),
                        BranchTable = NullIfEmpty(Cell("branchtable")),
                    };
                    classMap[spec] = cls;
                    pmsFile.Classes.Add(cls);
                }

                var minRaw = Cell("mindn", "dnmin", "dnfrom");
                var maxRaw = Cell("maxdn", "dnmax", "dnto");
                var minDn = TryParseDn(minRaw, out var mn, out var mnNote) ? mn : 15;
                var maxDn = TryParseDn(maxRaw, out var mx, out var mxNote) ? mx : 600;
                if (!string.IsNullOrEmpty(mnNote) || !string.IsNullOrEmpty(mxNote))
                {
                    res.Warnings.Add($"Dòng {rIdx + 2} ({spec}/{comp}): quy đổi NPS → DN{minDn}..DN{maxDn}.");
                }

                bool? isDefault = null;
                var defStr = Cell("isdefault", "default");
                if (bool.TryParse(defStr, out var defBool)) isDefault = defBool;

                cls.Items.Add(new PmsItemRule
                {
                    Component = comp,
                    MinDn = minDn,
                    MaxDn = maxDn,
                    Material = NullIfEmpty(Cell("material")),
                    Rating = NullIfEmpty(Cell("rating")),
                    Schedule = NullIfEmpty(Cell("schedule", "sch")),
                    EndConnection = NullIfEmpty(Cell("endconnection", "end", "conn")),
                    ShapeHint = NullIfEmpty(Cell("shapehint", "subtype")),
                    CatalogStandard = NullIfEmpty(Cell("catalogstandard", "standard")),
                    Operator = NullIfEmpty(Cell("operator")),
                    PartNumber = NullIfEmpty(Cell("partnumber")),
                    IsDefault = isDefault,
                    Notes = NullIfEmpty(Cell("notes", "note")),
                });
            }

            var totalRules = pmsFile.Classes.Sum(c => c.Items.Count);
            if (totalRules == 0)
            {
                res.Errors.Add("Không đọc được quy tắc PMS nào từ bảng.");
                return res;
            }

            res.Ok = true;
            res.Verified = false;
            res.ItemCount = totalRules;
            res.GeneratedJson = JsonSerializer.Serialize(pmsFile, JsonOptions);
            res.Summary = $"PMS: {pmsFile.Classes.Count} Spec ({string.Join(", ", pmsFile.Classes.Select(c => c.Spec))}), {totalRules} quy tắc (chờ xác nhận lưu).";
            return res;
        }

        private static LibraryKind DetectJsonKind(JsonElement root)
        {
            if (root.TryGetProperty("classes", out _) || root.TryGetProperty("materialStandards", out _) || root.TryGetProperty("branchTables", out _))
                return LibraryKind.Pms;
            if (root.TryGetProperty("primitives", out _) || root.TryGetProperty("id", out _))
                return LibraryKind.Shape;
            return LibraryKind.Catalog;
        }

        private static LibraryKind DetectTableKind(List<string> headers)
        {
            var normalized = new HashSet<string>(headers.Select(NormalizeHeader), StringComparer.OrdinalIgnoreCase);
            if (normalized.Contains("spec") || normalized.Contains("component") || normalized.Contains("mindn") || normalized.Contains("branchtable"))
                return LibraryKind.Pms;
            return LibraryKind.Catalog;
        }

        private static bool LooksLikeStructuredLibraryHeader(List<string> headers)
        {
            var normalized = new HashSet<string>(headers.Select(NormalizeHeader), StringComparer.OrdinalIgnoreCase);
            return (normalized.Contains("spec") && normalized.Contains("component"))
                || (normalized.Contains("dn") && (normalized.Contains("od") || normalized.Contains("type")));
        }

        private static LibraryKind InferKindFromText(string text)
        {
            var u = text.ToUpperInvariant();
            if (u.Contains("BRANCH TABLE") || u.Contains("PIPING MATERIAL SPECIFICATION") || u.Contains("SERVICE:") || u.Contains("CORROSION ALLOWANCE"))
                return LibraryKind.Pms;
            return LibraryKind.Catalog;
        }

        private static bool ContainsPipingKeywords(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            var u = text.ToUpperInvariant();
            var hits = 0;
            foreach (var kw in PipingPageKeywords)
            {
                if (u.Contains(kw)) hits++;
                if (hits >= 3) return true;
            }
            return false;
        }

        public static List<int> ParsePageRange(string range, int maxPages)
        {
            var set = new SortedSet<int>();
            foreach (var part in range.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var dash = part.IndexOf('-');
                if (dash > 0)
                {
                    if (int.TryParse(part.Substring(0, dash), out var a) && int.TryParse(part.Substring(dash + 1), out var b))
                    {
                        var lo = Math.Max(1, Math.Min(a, b));
                        var hi = Math.Min(maxPages, Math.Max(a, b));
                        for (var p = lo; p <= hi; p++) set.Add(p);
                    }
                }
                else if (int.TryParse(part, out var single) && single >= 1 && single <= maxPages)
                {
                    set.Add(single);
                }
            }
            return set.ToList();
        }

        public static List<List<string>> ParseDelimited(string text, char delimiter)
        {
            var rows = new List<List<string>>();
            if (string.IsNullOrEmpty(text)) return rows;

            var row = new List<string>();
            var cell = new StringBuilder();
            var inQuotes = false;

            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            cell.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        cell.Append(ch);
                    }
                }
                else if (ch == '"' && cell.Length == 0)
                {
                    inQuotes = true;
                }
                else if (ch == delimiter)
                {
                    row.Add(cell.ToString());
                    cell.Clear();
                }
                else if (ch == '\r' || ch == '\n')
                {
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(cell.ToString());
                    cell.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else
                {
                    cell.Append(ch);
                }
            }

            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row);
            }

            return rows;
        }

        public static List<List<string>> ReadXlsxFirstMatchingSheet(string xlsxPath, LibraryKind? kindHint = null)
        {
            using var archive = ZipFile.OpenRead(xlsxPath);
            var sharedStrings = ReadSharedStrings(archive);
            var sheetEntries = archive.Entries
                .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) &&
                            e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (sheetEntries.Count == 0) throw new InvalidDataException("Tệp .xlsx không chứa worksheet nào.");

            List<List<string>>? firstNonEmpty = null;
            foreach (var entry in sheetEntries)
            {
                var rows = ReadWorksheetRows(entry, sharedStrings);
                if (rows.Count == 0) continue;
                firstNonEmpty ??= rows;
                if (rows.Count >= 2 && LooksLikeStructuredLibraryHeader(rows[0]))
                {
                    if (kindHint == null || DetectTableKind(rows[0]) == kindHint.Value)
                        return rows;
                }
            }

            return firstNonEmpty ?? new List<List<string>>();
        }

        private static List<string> ReadSharedStrings(ZipArchive archive)
        {
            var result = new List<string>();
            var entry = archive.GetEntry("xl/sharedStrings.xml");
            if (entry == null) return result;
            using var stream = entry.Open();
            var doc = XDocument.Load(stream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            foreach (var si in doc.Descendants(ns + "si"))
            {
                result.Add(string.Concat(si.Descendants(ns + "t").Select(t => t.Value)));
            }
            return result;
        }

        private static List<List<string>> ReadWorksheetRows(ZipArchiveEntry sheetEntry, List<string> sharedStrings)
        {
            using var stream = sheetEntry.Open();
            var doc = XDocument.Load(stream);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

            var rows = new List<List<string>>();
            foreach (var rowEl in doc.Descendants(ns + "row"))
            {
                var cells = new List<string>();
                foreach (var cEl in rowEl.Elements(ns + "c"))
                {
                    var rAttr = cEl.Attribute("r")?.Value;
                    var colIdx = string.IsNullOrEmpty(rAttr) ? cells.Count : ColumnRefToZeroBasedIndex(rAttr!);
                    while (cells.Count < colIdx) cells.Add(string.Empty);

                    var tAttr = cEl.Attribute("t")?.Value;
                    var val = string.Empty;
                    if (tAttr == "s")
                    {
                        var v = cEl.Element(ns + "v")?.Value;
                        if (int.TryParse(v, out var sIdx) && sIdx >= 0 && sIdx < sharedStrings.Count) val = sharedStrings[sIdx];
                    }
                    else if (tAttr == "inlineStr")
                    {
                        val = string.Concat(cEl.Descendants(ns + "t").Select(x => x.Value));
                    }
                    else
                    {
                        val = cEl.Element(ns + "v")?.Value ?? string.Empty;
                    }

                    cells.Add(val);
                }

                if (cells.Any(s => !string.IsNullOrWhiteSpace(s))) rows.Add(cells);
            }
            return rows;
        }

        private static void WriteMinimalXlsx(string path, string sheetName, List<IReadOnlyList<string>> rows)
        {
            var safeSheet = Regex.Replace(sheetName, "[\\\\/?*\\[\\]:]", "_");
            if (string.IsNullOrWhiteSpace(safeSheet)) safeSheet = "Sheet1";

            var ws = new StringBuilder();
            ws.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            ws.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
            for (var r = 0; r < rows.Count; r++)
            {
                ws.Append($"<row r=\"{r + 1}\">");
                var row = rows[r];
                for (var c = 0; c < row.Count; c++)
                {
                    var cellRef = ZeroBasedIndexToColumnName(c) + (r + 1);
                    var raw = row[c] ?? string.Empty;
                    if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                    {
                        ws.Append($"<c r=\"{cellRef}\"><v>{EscapeXml(raw)}</v></c>");
                    }
                    else
                    {
                        ws.Append($"<c r=\"{cellRef}\" t=\"inlineStr\"><is><t>{EscapeXml(raw)}</t></is></c>");
                    }
                }
                ws.Append("</row>");
            }
            ws.Append("</sheetData></worksheet>");

            if (File.Exists(path)) File.Delete(path);
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            WriteZipEntry(zip, "[Content_Types].xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                "</Types>");
            WriteZipEntry(zip, "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>");
            WriteZipEntry(zip, "xl/workbook.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                $"<sheets><sheet name=\"{EscapeXml(safeSheet)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            WriteZipEntry(zip, "xl/_rels/workbook.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                "</Relationships>");
            WriteZipEntry(zip, "xl/worksheets/sheet1.xml", ws.ToString());
        }

        private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
        {
            var entry = zip.CreateEntry(entryName);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        private static string EscapeXml(string s) => s
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");

        private static int ColumnRefToZeroBasedIndex(string cellRef)
        {
            var sum = 0;
            foreach (var ch in cellRef)
            {
                if (!char.IsLetter(ch)) break;
                sum = sum * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
            }
            return Math.Max(0, sum - 1);
        }

        private static string ZeroBasedIndexToColumnName(int idx)
        {
            var sb = new StringBuilder();
            var n = idx + 1;
            while (n > 0)
            {
                n--;
                sb.Insert(0, (char)('A' + (n % 26)));
                n /= 26;
            }
            return sb.ToString();
        }

        private static List<List<string>>? TryExtractFirstMarkdownTable(string md)
        {
            var lines = md.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            var table = new List<List<string>>();
            var inTable = false;

            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.StartsWith("|", StringComparison.Ordinal) && line.EndsWith("|", StringComparison.Ordinal))
                {
                    if (Regex.IsMatch(line, "^\\|[\\s\\-:|]+\\|$")) continue;
                    var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToList();
                    table.Add(cells);
                    inTable = true;
                }
                else if (inTable)
                {
                    break;
                }
            }

            return table.Count >= 2 ? table : null;
        }

        private static bool TryParseDn(string raw, out int dn, out string? conversionNote)
        {
            dn = 0;
            conversionNote = null;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            var clean = raw.Trim().ToUpperInvariant().Replace("DN", "").Replace("NPS", "").Replace("NB", "").Trim();
            if (clean.EndsWith("A", StringComparison.Ordinal)) clean = clean.Substring(0, clean.Length - 1);

            var hasInchMark = clean.EndsWith("\"", StringComparison.Ordinal) || clean.EndsWith("IN", StringComparison.Ordinal);
            if (clean.EndsWith("\"", StringComparison.Ordinal)) clean = clean.TrimEnd('"').Trim();
            else if (clean.EndsWith("IN", StringComparison.Ordinal)) clean = clean.Substring(0, clean.Length - 2).Trim();

            if ((hasInchMark || clean.Contains("/") || clean.Contains("-") || clean.Contains(".")) && NpsToDnMap.TryGetValue(clean, out dn))
            {
                conversionNote = "nps";
                return true;
            }

            if (int.TryParse(clean, NumberStyles.Integer, CultureInfo.InvariantCulture, out dn) && dn > 0)
            {
                return true;
            }

            return false;
        }

        private static bool TryParseDouble(string? raw, out double val)
        {
            val = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            var s = raw!.Trim().Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
        }

        private static Dictionary<string, int> BuildColumnIndex(List<string> headers)
        {
            var dict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count; i++)
            {
                var k = NormalizeHeader(StripUnitSuffix(headers[i]));
                if (!string.IsNullOrEmpty(k) && !dict.ContainsKey(k)) dict[k] = i;
            }
            return dict;
        }

        private static bool HeaderHasInch(List<string> headers, Dictionary<string, int> colMap, params string[] names)
        {
            foreach (var n in names)
            {
                if (colMap.TryGetValue(NormalizeHeader(n), out var idx) && idx < headers.Count)
                {
                    if (HeaderTokenIndicatesInch(headers[idx])) return true;
                }
            }
            return false;
        }

        private static bool HeaderTokenIndicatesInch(string header)
        {
            var h = header.ToLowerInvariant();
            return h.Contains("(in)") || h.Contains("(inch)") || h.Contains("[in]") || h.EndsWith("_in", StringComparison.Ordinal);
        }

        private static string StripUnitSuffix(string header)
        {
            return Regex.Replace(header ?? string.Empty, "(\\s*[\\(\\[]\\s*(mm|in|inch)\\s*[\\)\\]]|_(mm|in|inch))$", "", RegexOptions.IgnoreCase).Trim();
        }

        private static string NormalizeHeader(string? h)
        {
            if (string.IsNullOrWhiteSpace(h)) return string.Empty;
            return new string(h!.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }

        private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static string StripJsonCodeFences(string raw)
        {
            var t = (raw ?? string.Empty).Trim();
            if (t.StartsWith("```", StringComparison.Ordinal))
            {
                var nl = t.IndexOf('\n');
                if (nl >= 0) t = t.Substring(nl + 1);
                var last = t.LastIndexOf("```", StringComparison.Ordinal);
                if (last >= 0) t = t.Substring(0, last);
            }
            return t.Trim();
        }

        private static string AppendSourceNote(string? existing, string sourceName)
        {
            var tag = $"[Nguồn nạp: {sourceName}, {DateTime.UtcNow:yyyy-MM-dd}]";
            return string.IsNullOrWhiteSpace(existing) ? tag : $"{existing!.Trim()} | {tag}";
        }

        private static string TruncateForAi(string text)
        {
            const int MaxChars = 48000;
            if (text.Length <= MaxChars) return text;
            return text.Substring(0, MaxChars) + "\n\n[... ĐÃ CẮT BỚT PHẦN CUỐI DO VƯỢT 48000 KÝ TỰ ...]";
        }
    }
}
