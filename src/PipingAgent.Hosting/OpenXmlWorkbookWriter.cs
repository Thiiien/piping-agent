using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PipingAgent.Hosting
{
    public sealed class OpenXmlSheetData
    {
        public string Name { get; set; } = "Sheet1";

        public List<IReadOnlyList<string>> Rows { get; } = new List<IReadOnlyList<string>>();
    }

    /// <summary>
    /// Bộ ghi tệp Excel (.xlsx) OpenXML thuần không phụ thuộc thư viện ngoài, dùng chung cho mẫu Library và báo cáo MTO P&amp;ID.
    /// </summary>
    internal static class OpenXmlWorkbookWriter
    {
        public static void WriteSingleSheet(string path, string sheetName, IReadOnlyList<IReadOnlyList<string>> rows)
        {
            var sheet = new OpenXmlSheetData { Name = sheetName };
            sheet.Rows.AddRange(rows);
            WriteWorkbook(path, new[] { sheet });
        }

        public static void WriteWorkbook(string path, IReadOnlyList<OpenXmlSheetData> sheets)
        {
            if (sheets == null || sheets.Count == 0) throw new ArgumentException("Cần ít nhất một sheet.", nameof(sheets));

            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(path)) File.Delete(path);

            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);

            var contentTypes = new StringBuilder();
            contentTypes.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            contentTypes.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            contentTypes.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-officedocument.relationships+xml\"/>");
            contentTypes.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            contentTypes.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");

            var wbSheets = new StringBuilder();
            var wbRels = new StringBuilder();

            for (var i = 0; i < sheets.Count; i++)
            {
                var idx = i + 1;
                var safeName = SanitizeSheetName(sheets[i].Name, idx);
                contentTypes.Append($"<Override PartName=\"/xl/worksheets/sheet{idx}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
                wbSheets.Append($"<sheet name=\"{EscapeXml(safeName)}\" sheetId=\"{idx}\" r:id=\"rId{idx}\"/>");
                wbRels.Append($"<Relationship Id=\"rId{idx}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{idx}.xml\"/>");

                WriteZipEntry(zip, $"xl/worksheets/sheet{idx}.xml", BuildWorksheetXml(sheets[i].Rows));
            }

            contentTypes.Append("</Types>");
            WriteZipEntry(zip, "[Content_Types].xml", contentTypes.ToString());
            WriteZipEntry(zip, "_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>");
            WriteZipEntry(zip, "xl/workbook.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                "<sheets>" + wbSheets + "</sheets></workbook>");
            WriteZipEntry(zip, "xl/_rels/workbook.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                wbRels + "</Relationships>");
        }

        private static string BuildWorksheetXml(IReadOnlyList<IReadOnlyList<string>> rows)
        {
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
            return ws.ToString();
        }

        private static string SanitizeSheetName(string name, int fallbackIdx)
        {
            var safe = Regex.Replace(name ?? string.Empty, "[\\\\/?*\\[\\]:]", "_").Trim();
            if (safe.Length > 31) safe = safe.Substring(0, 31);
            return string.IsNullOrWhiteSpace(safe) ? $"Sheet{fallbackIdx}" : safe;
        }

        private static string ZeroBasedIndexToColumnName(int idx)
        {
            var sb = new StringBuilder();
            var n = idx;
            while (n >= 0)
            {
                sb.Insert(0, (char)('A' + (n % 26)));
                n = (n / 26) - 1;
            }
            return sb.ToString();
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
    }
}
