using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PipingAgent.Core.Ir.Json;

namespace PipingAgent.Core.Catalog
{
    /// <summary>Tệp danh mục ống hoặc phụ kiện. Một tệp một tiêu chuẩn. Định dạng ở <c>data/catalog/README.md</c>.</summary>
    public sealed class CatalogFile
    {
        [JsonRequired]
        public string SchemaVersion { get; set; } = CoreInfo.CatalogSchemaVersion;

        /// <summary>Mã tiêu chuẩn, ví dụ <c>ASME-B36.10</c>, <c>ASME-B16.9</c>.</summary>
        [JsonRequired]
        public string Standard { get; set; } = string.Empty;

        public string? Title { get; set; }

        public string Units { get; set; } = "mm";

        /// <summary>Đã được chuyên gia đối chiếu với tiêu chuẩn gốc chưa, S2-16. Chưa thì mọi kết quả tra kèm cảnh báo.</summary>
        public bool Verified { get; set; }

        public string? Note { get; set; }

        /// <summary>Kích thước ống theo DN: đường kính ngoài và chiều dày theo schedule.</summary>
        public List<PipeSize> Pipes { get; set; } = new List<PipeSize>();

        /// <summary>Kích thước phụ kiện theo loại và DN.</summary>
        public List<FittingSize> Fittings { get; set; } = new List<FittingSize>();
    }

    public sealed class PipeSize
    {
        public int Dn { get; set; }

        public string? Nps { get; set; }

        /// <summary>Độ dày danh nghĩa tùy chọn nếu tách riêng từng dòng theo schedule (ví dụ <c>40</c>, <c>10S</c>).</summary>
        public string? Schedule { get; set; }

        /// <summary>Đường kính ngoài, mm.</summary>
        public double Od { get; set; }

        /// <summary>Chiều dày theo schedule, mm. Khoá ví dụ <c>STD</c>, <c>XS</c>, <c>40</c>, <c>80</c>.</summary>
        public Dictionary<string, double>? Wall { get; set; }

        public double? GetWall(string? schedule)
        {
            if (Wall == null || Wall.Count == 0 || string.IsNullOrWhiteSpace(schedule)) return null;
            if (Wall.TryGetValue(schedule!.Trim(), out var exact)) return exact;
            var norm = PipeCatalog.NormalizeSchedule(schedule);
            foreach (var kv in Wall)
            {
                if (string.Equals(PipeCatalog.NormalizeSchedule(kv.Key), norm, StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value;
                }
            }
            return null;
        }
    }

    public sealed class FittingSize
    {
        /// <summary>Loại: <c>ELL90LR</c>, <c>ELL90SR</c>, <c>ELL45LR</c>, <c>TEE</c>, <c>RED</c>, <c>CAP</c>.</summary>
        public string Type { get; set; } = string.Empty;

        public int Dn { get; set; }

        /// <summary>DN nhánh với tê thu, DN nhỏ với côn thu. Null với phụ kiện cùng cỡ.</summary>
        public int? Dn2 { get; set; }

        /// <summary>Cấp áp lực tùy chọn (ví dụ <c>150#</c>, <c>300#</c>, <c>JIS10K</c>). Null áp dụng chung.</summary>
        public string? Rating { get; set; }

        /// <summary>Kiểu kết nối đầu tùy chọn (ví dụ <c>RF</c>, <c>BW</c>, <c>SW</c>, <c>PT</c>).</summary>
        public string? EndConnection { get; set; }

        /// <summary>Mã khuôn hình học tham số gợi ý (ví dụ <c>builtin:flange_wn</c> hoặc id của JSON Shape Recipe).</summary>
        public string? ShapeId { get; set; }

        /// <summary>Mã phụ tùng nhà sản xuất (ví dụ: HB1H-4T, CTA-8).</summary>
        public string? PartNumber { get; set; }

        /// <summary>Kích thước đặt tên theo bảng của tiêu chuẩn, ví dụ với co là <c>A</c> tâm tới đầu, với tê <c>C</c> và <c>M</c>, với côn <c>H</c>.</summary>
        public Dictionary<string, double> Dims { get; set; } = new Dictionary<string, double>();
    }

    /// <summary>Kết quả tra. Không tìm thấy thì <see cref="Found"/> sai và <see cref="Reason"/> nói vì sao, không ném lỗi.</summary>
    public readonly struct CatalogLookup<T>
    {
        public CatalogLookup(T value, bool verified)
        {
            Found = true;
            Value = value;
            Verified = verified;
            Reason = null;
        }

        public CatalogLookup(string reason)
        {
            Found = false;
            Value = default!;
            Verified = false;
            Reason = reason;
        }

        public bool Found { get; }

        public T Value { get; }

        /// <summary>Danh mục chứa giá trị này đã được ký xác nhận.</summary>
        public bool Verified { get; }

        public string? Reason { get; }
    }

    /// <summary>
    /// Danh mục ống và phụ kiện đã nạp, S2-10. Tra theo tiêu chuẩn, loại và DN.
    /// Nhiều tệp nạp chung; tiêu chuẩn mặc định lấy từ hồ sơ quy ước.
    /// </summary>
    public sealed class PipeCatalog
    {
        private static readonly JsonSerializerOptions Options = IrJson.CreateOptions(indented: true);

        private readonly Dictionary<string, CatalogFile> _files = new Dictionary<string, CatalogFile>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyCollection<string> Standards => _files.Keys.ToList();

        public static CatalogFile ParseFile(string json)
        {
            var file = JsonSerializer.Deserialize<CatalogFile>(json, Options) ?? throw new IrFormatException("Danh mục rỗng.");
            if (file.SchemaVersion != CoreInfo.CatalogSchemaVersion) throw new IrFormatException($"Phiên bản danh mục '{file.SchemaVersion}' không đọc được.");
            if (file.Units != "mm") throw new IrFormatException($"Danh mục '{file.Standard}' dùng đơn vị '{file.Units}', hiện chỉ hỗ trợ mm.");
            return file;
        }

        public void Add(CatalogFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            if (string.IsNullOrWhiteSpace(file.Standard)) throw new IrFormatException("Danh mục thiếu mã tiêu chuẩn.");
            
            if (_files.TryGetValue(file.Standard, out var existing))
            {
                // Hợp nhất dữ liệu ống và phụ kiện khi nạp nhiều tầng (Built-in -> Company -> Project, ADR-16)
                var pipes = existing.Pipes.ToList();
                foreach (var p in file.Pipes)
                {
                    var pSched = NormalizeSchedule(p.Schedule);
                    var idx = pipes.FindIndex(x => x.Dn == p.Dn && string.Equals(NormalizeSchedule(x.Schedule), pSched, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) pipes[idx] = p;
                    else pipes.Add(p);
                }

                var fittings = existing.Fittings.ToList();
                foreach (var f in file.Fittings)
                {
                    var fRating = NormalizeRating(f.Rating);
                    var fEnd = NormalizeEndConnection(f.EndConnection);
                    var idx = fittings.FindIndex(x =>
                        string.Equals(x.Type, f.Type, StringComparison.OrdinalIgnoreCase) &&
                        x.Dn == f.Dn &&
                        x.Dn2 == f.Dn2 &&
                        string.Equals(NormalizeRating(x.Rating), fRating, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(NormalizeEndConnection(x.EndConnection), fEnd, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) fittings[idx] = f;
                    else fittings.Add(f);
                }

                existing.Pipes = pipes;
                existing.Fittings = fittings;
                existing.Verified = existing.Verified && file.Verified;
            }
            else
            {
                _files[file.Standard] = file;
            }
        }

        public void AddJson(string json) => Add(ParseFile(json));

        public bool HasStandard(string standard) => _files.ContainsKey(standard);

        /// <summary>Đúng khi mọi danh mục đã nạp đều được ký xác nhận.</summary>
        public bool AllVerified => _files.Count > 0 && _files.Values.All(f => f.Verified);

        /// <summary>Đường kính ngoài theo DN.</summary>
        public CatalogLookup<double> PipeOd(string? standard, int dn)
        {
            var p = Pipe(standard, dn);
            if (p.Found) return new CatalogLookup<double>(p.Value.Od, p.Verified);
            return new CatalogLookup<double>(p.Reason!);
        }

        public CatalogLookup<PipeSize> Pipe(string? standard, int dn) => Pipe(standard, dn, null);

        public CatalogLookup<PipeSize> Pipe(string? standard, int dn, string? schedule)
        {
            var file = FindCatalogFile(standard, hasPipes: true, out var errorReason);
            if (file == null) return new CatalogLookup<PipeSize>(errorReason!);

            var candidates = file.Pipes.Where(p => p.Dn == dn).ToList();
            if (candidates.Count == 0) return new CatalogLookup<PipeSize>($"DN{dn} không có trong {file.Standard}.");

            PipeSize? size = null;
            if (!string.IsNullOrWhiteSpace(schedule))
            {
                var normSched = NormalizeSchedule(schedule);
                size = candidates.FirstOrDefault(p => string.Equals(NormalizeSchedule(p.Schedule), normSched, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Schedule) && p.GetWall(schedule).HasValue)
                    ?? candidates.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Schedule));
            }
            else
            {
                size = candidates.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Schedule)) ?? candidates[0];
            }

            if (size == null) return new CatalogLookup<PipeSize>($"DN{dn} ({schedule}) không có trong {file.Standard}.");
            return new CatalogLookup<PipeSize>(size, file.Verified);
        }

        public CatalogLookup<FittingSize> Fitting(string? standard, string type, int dn, int? dn2 = null)
            => Fitting(standard, type, dn, dn2, null, null);

        public CatalogLookup<FittingSize> Fitting(string? standard, string type, int dn, int? dn2, string? rating, string? endConnection = null)
        {
            var normType = NormalizeFittingType(type);
            var file = FindFittingCatalogFile(standard, type, normType, out var errorReason);
            if (file == null) return new CatalogLookup<FittingSize>(errorReason!);

            var candidates = file.Fittings
                .Where(x => (string.Equals(x.Type, type, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Type, normType, StringComparison.OrdinalIgnoreCase)) && x.Dn == dn)
                .ToList();

            var f = SelectBestFittingCandidate(candidates, dn2, rating, endConnection);
            if (f == null)
            {
                var size = dn2.HasValue ? $"DN{dn}x{dn2}" : $"DN{dn}";
                var extra = string.Join(" ", new[] { rating, endConnection }.Where(s => !string.IsNullOrWhiteSpace(s)));
                var suffix = string.IsNullOrEmpty(extra) ? string.Empty : $" ({extra})";
                return new CatalogLookup<FittingSize>($"{type} {size}{suffix} không có trong {file.Standard}.");
            }

            return new CatalogLookup<FittingSize>(f, file.Verified);
        }

        private CatalogFile? FindCatalogFile(string? standard, bool hasPipes, out string? errorReason)
        {
            errorReason = null;
            if (!string.IsNullOrWhiteSpace(standard))
            {
                if (_files.TryGetValue(standard!, out var exact)) return exact;
                var clean = standard!.Replace("-", "").Replace(" ", "").ToLowerInvariant();
                var fuzzy = _files.Values.FirstOrDefault(f => f.Standard.Replace("-", "").Replace(" ", "").ToLowerInvariant().Contains(clean));
                if (fuzzy != null) return fuzzy;
                errorReason = $"Chưa nạp danh mục ống '{standard}'.";
                return null;
            }

            var any = hasPipes
                ? _files.Values.FirstOrDefault(f => f.Pipes.Count > 0)
                : _files.Values.FirstOrDefault();
            if (any == null) errorReason = "Chưa nạp danh mục ống nào.";
            return any;
        }

        private CatalogFile? FindFittingCatalogFile(string? standard, string type, string normType, out string? errorReason)
        {
            errorReason = null;
            if (!string.IsNullOrWhiteSpace(standard))
            {
                if (_files.TryGetValue(standard!, out var exact)) return exact;
                var clean = standard!.Replace("-", "").Replace(" ", "").ToLowerInvariant();
                var fuzzy = _files.Values.FirstOrDefault(f => f.Standard.Replace("-", "").Replace(" ", "").ToLowerInvariant().Contains(clean));
                if (fuzzy != null) return fuzzy;
                errorReason = $"Chưa nạp danh mục phụ kiện '{standard}'.";
                return null;
            }

            var any = _files.Values.FirstOrDefault(f => f.Fittings.Any(x =>
                string.Equals(x.Type, type, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(x.Type, normType, StringComparison.OrdinalIgnoreCase)));
            if (any == null) errorReason = "Chưa nạp danh mục phụ kiện nào.";
            return any;
        }

        private static FittingSize? SelectBestFittingCandidate(List<FittingSize> candidates, int? dn2, string? rating, string? endConnection)
        {
            if (candidates.Count == 0) return null;
            var reqRating = NormalizeRating(rating);
            var reqEnd = NormalizeEndConnection(endConnection);

            // Lọc theo DN2 trước: ưu tiên khớp chính xác dn2, sau đó đến mục dùng chung (dn2 == null).
            var dnMatches = candidates
                .Where(x => x.Dn2 == dn2 || (dn2.HasValue && x.Dn2 == null))
                .OrderByDescending(x => x.Dn2 == dn2 ? 1 : 0)
                .ToList();
            if (dnMatches.Count == 0) return null;

            int Score(FittingSize x)
            {
                var xRating = NormalizeRating(x.Rating);
                var xEnd = NormalizeEndConnection(x.EndConnection);
                var score = x.Dn2 == dn2 ? 1000 : 100;

                if (!string.IsNullOrEmpty(reqRating))
                {
                    if (string.Equals(xRating, reqRating, StringComparison.OrdinalIgnoreCase)) score += 200;
                    else if (string.IsNullOrEmpty(xRating)) score += 50; // Mục không ghi rating làm dự phòng tương thích ngược
                    else return -1; // Đã ghi rõ rating khác với yêu cầu -> loại
                }
                else
                {
                    if (string.IsNullOrEmpty(xRating)) score += 40;
                    else if (string.Equals(xRating, "150#", StringComparison.OrdinalIgnoreCase)) score += 20;
                }

                if (!string.IsNullOrEmpty(reqEnd))
                {
                    if (string.Equals(xEnd, reqEnd, StringComparison.OrdinalIgnoreCase)) score += 40;
                    else if (string.IsNullOrEmpty(xEnd)) score += 10;
                    else return -1;
                }
                else if (string.IsNullOrEmpty(xEnd))
                {
                    score += 5;
                }

                return score;
            }

            return dnMatches
                .Select(x => (Item: x, Score: Score(x)))
                .Where(x => x.Score >= 0)
                .OrderByDescending(x => x.Score)
                .Select(x => x.Item)
                .FirstOrDefault();
        }

        public static string NormalizeRating(string? rating)
        {
            if (string.IsNullOrWhiteSpace(rating)) return string.Empty;
            var r = rating!.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
            if (r.StartsWith("CLASS", StringComparison.Ordinal)) r = r.Substring(5);
            else if (r.StartsWith("CL", StringComparison.Ordinal) && r.Length > 2 && char.IsDigit(r[2])) r = r.Substring(2);
            if (r.EndsWith("LB", StringComparison.Ordinal)) r = r.Substring(0, r.Length - 2) + "#";
            if (r == "150" || r == "300" || r == "600" || r == "800" || r == "900" || r == "1500" || r == "2500") r += "#";
            if (r == "10K" || r == "20K" || r == "30K" || r == "63K") r = "JIS" + r;
            return r;
        }

        public static string NormalizeSchedule(string? schedule)
        {
            if (string.IsNullOrWhiteSpace(schedule)) return string.Empty;
            var s = schedule!.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
            if (s.StartsWith("SCH", StringComparison.Ordinal)) s = s.Substring(3);
            return s;
        }

        public static string NormalizeEndConnection(string? endConnection)
        {
            if (string.IsNullOrWhiteSpace(endConnection)) return string.Empty;
            var e = endConnection!.Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "_");
            switch (e)
            {
                case "FLANGED":
                case "RF":
                case "FF":
                case "RTJ":
                    return e == "FLANGED" ? "RF" : e;
                case "SOCKET_WELD":
                case "SW":
                    return "SW";
                case "BUTT_WELD":
                case "BW":
                    return "BW";
                case "THREADED":
                case "NPT":
                case "PT":
                case "SCREWED":
                case "THD":
                    return e == "NPT" || e == "PT" ? e : "THREADED";
                case "COMPRESSION":
                case "COMP":
                    return "COMPRESSION";
                default:
                    return e;
            }
        }

        /// <summary>
        /// Tra cứu linh kiện theo mã Part Number của nhà sản xuất (ví dụ: HB1H-4T, CTA-8) trên toàn bộ danh mục đã nạp.
        /// </summary>
        public CatalogLookup<FittingSize> FindByPartNumber(string? partNumber)
        {
            if (string.IsNullOrWhiteSpace(partNumber)) return new CatalogLookup<FittingSize>("Mã part number rỗng.");
            var pClean = partNumber!.Trim();
            foreach (var file in _files.Values)
            {
                var f = file.Fittings.FirstOrDefault(x =>
                    !string.IsNullOrEmpty(x.PartNumber) &&
                    (string.Equals(x.PartNumber, pClean, StringComparison.OrdinalIgnoreCase) ||
                     pClean.IndexOf(x.PartNumber!, StringComparison.OrdinalIgnoreCase) >= 0 ||
                     x.PartNumber!.IndexOf(pClean, StringComparison.OrdinalIgnoreCase) >= 0));
                if (f != null)
                {
                    return new CatalogLookup<FittingSize>(f, file.Verified);
                }
            }
            return new CatalogLookup<FittingSize>($"Không tìm thấy linh kiện với mã '{partNumber}' trong danh mục.");
        }

        /// <summary>Chuẩn hóa tên loại phụ kiện thành mã tra cứu tiêu chuẩn (ví dụ: REDUCER -> RED).</summary>
        public static string NormalizeFittingType(string? type)
        {
            if (string.IsNullOrWhiteSpace(type)) return string.Empty;
            var t = type!.Trim().ToUpperInvariant();
            switch (t)
            {
                case "REDUCER":
                case "REDUCER_CONCENTRIC":
                case "CON_RED":
                case "REDUCER-CON":
                case "CONCENTRIC_REDUCER":
                    return FittingTypes.ReducerConcentric;
                case "REDUCER_ECCENTRIC":
                case "ECC_RED":
                case "REDUCER-ECC":
                case "ECCENTRIC_REDUCER":
                    return FittingTypes.ReducerEccentric;
                default:
                    return t;
            }
        }

        /// <summary>Một kích thước đặt tên của phụ kiện, ví dụ <c>A</c> của co.</summary>
        public CatalogLookup<double> FittingDim(string? standard, string type, int dn, string dim, int? dn2 = null)
            => FittingDim(standard, type, dn, dim, dn2, null, null);

        public CatalogLookup<double> FittingDim(string? standard, string type, int dn, string dim, int? dn2, string? rating, string? endConnection = null)
        {
            var f = Fitting(standard, type, dn, dn2, rating, endConnection);
            if (!f.Found) return new CatalogLookup<double>(f.Reason!);
            if (!f.Value.Dims.TryGetValue(dim, out var v)) return new CatalogLookup<double>($"{type} DN{dn} không có kích thước '{dim}'.");
            return new CatalogLookup<double>(v, f.Verified);
        }

        /// <summary>Bán kính uốn co 90 độ, bằng kích thước tâm tới đầu <c>A</c>.</summary>
        public CatalogLookup<double> ElbowRadius(string standard, int dn, bool longRadius = true) =>
            FittingDim(standard, longRadius ? FittingTypes.Elbow90LR : FittingTypes.Elbow90SR, dn, "A");

        /// <summary>Tâm tới đầu chạy <c>C</c> và tâm tới đầu nhánh <c>M</c> của tê cùng cỡ.</summary>
        public CatalogLookup<(double C, double M)> TeeDims(string standard, int dn)
        {
            var f = Fitting(standard, FittingTypes.Tee, dn);
            if (!f.Found) return new CatalogLookup<(double, double)>(f.Reason!);
            if (!f.Value.Dims.TryGetValue("C", out var c) || !f.Value.Dims.TryGetValue("M", out var m))
            {
                return new CatalogLookup<(double, double)>($"Tê DN{dn} thiếu kích thước C hoặc M.");
            }

            return new CatalogLookup<(double, double)>((c, m), f.Verified);
        }

        /// <summary>Mã tham chiếu danh mục để ghi vào IR, ví dụ <c>ASME-B16.9/ELL90LR/DN150</c>.</summary>
        public static string Ref(string standard, string type, int dn, int? dn2 = null) =>
            dn2.HasValue ? $"{standard}/{type}/DN{dn}x{dn2}" : $"{standard}/{type}/DN{dn}";
    }

    public static class FittingTypes
    {
        public const string Elbow90LR = "ELL90LR";
        public const string Elbow90SR = "ELL90SR";
        public const string Elbow45LR = "ELL45LR";
        public const string Tee = "TEE";
        public const string ReducerConcentric = "RED";
        public const string ReducerEccentric = "RED_ECC";
        public const string FlangeWeldNeck = "FLG_WN";
        public const string FlangeSlipOn = "FLG_SO";
        public const string FlangeBlind = "FLG_BL";
    }
}
