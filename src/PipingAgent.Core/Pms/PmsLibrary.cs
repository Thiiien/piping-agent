using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Ir.Json;

namespace PipingAgent.Core.Pms
{
    /// <summary>
    /// Bộ nạp và tra cứu Piping Material Specification (PMS) đa tầng (Built-in → Company → Project).
    /// Tách biệt quy cách vật liệu/cấp áp lực/kiểu nối khỏi kích thước hình học trong <see cref="PipeCatalog"/> (ADR-0055).
    /// </summary>
    public sealed class PmsLibrary
    {
        private static readonly JsonSerializerOptions Options = IrJson.CreateOptions(indented: true);

        private readonly List<MaterialStandardRule> _materialStandards = new List<MaterialStandardRule>();
        private readonly Dictionary<string, BranchTable> _branchTables = new Dictionary<string, BranchTable>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PmsClass> _classes = new Dictionary<string, PmsClass>(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyCollection<string> Specs => _classes.Keys.ToList();

        public IReadOnlyList<MaterialStandardRule> MaterialStandards => _materialStandards;

        public static PmsFile ParseFile(string json)
        {
            var file = JsonSerializer.Deserialize<PmsFile>(json, Options) ?? throw new IrFormatException("Tệp PMS rỗng.");
            if (file.SchemaVersion != CoreInfo.PmsSchemaVersion)
            {
                throw new IrFormatException($"Phiên bản PMS '{file.SchemaVersion}' không hỗ trợ.");
            }
            return file;
        }

        public void AddJson(string json) => Add(ParseFile(json));

        public void Add(PmsFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));

            // Tầng nạp sau được ưu tiên hơn khi đối chiếu MaterialStandards
            if (file.MaterialStandards != null && file.MaterialStandards.Count > 0)
            {
                _materialStandards.InsertRange(0, file.MaterialStandards);
            }

            if (file.BranchTables != null)
            {
                foreach (var kv in file.BranchTables)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value != null)
                    {
                        _branchTables[kv.Key.Trim()] = kv.Value;
                    }
                }
            }

            if (file.Classes != null)
            {
                foreach (var cls in file.Classes)
                {
                    if (cls == null || string.IsNullOrWhiteSpace(cls.Spec)) continue;
                    var key = cls.Spec.Trim();
                    if (_classes.TryGetValue(key, out var existing))
                    {
                        if (!string.IsNullOrWhiteSpace(cls.Description)) existing.Description = cls.Description;
                        if (!string.IsNullOrWhiteSpace(cls.BaseMaterial)) existing.BaseMaterial = cls.BaseMaterial;
                        if (!string.IsNullOrWhiteSpace(cls.DefaultRating)) existing.DefaultRating = cls.DefaultRating;
                        if (!string.IsNullOrWhiteSpace(cls.BranchTable)) existing.BranchTable = cls.BranchTable;
                        if (cls.Items != null && cls.Items.Count > 0)
                        {
                            // Quy tắc tầng sau đứng trước để được ưu tiên khớp đầu tiên
                            existing.Items.InsertRange(0, cls.Items);
                        }
                    }
                    else
                    {
                        _classes[key] = new PmsClass
                        {
                            Spec = key,
                            Description = cls.Description,
                            BaseMaterial = cls.BaseMaterial,
                            DefaultRating = cls.DefaultRating,
                            BranchTable = cls.BranchTable,
                            Items = cls.Items?.ToList() ?? new List<PmsItemRule>(),
                        };
                    }
                }
            }
        }

        public bool HasSpec(string? spec) => !string.IsNullOrWhiteSpace(spec) && _classes.ContainsKey(spec!.Trim());

        public PmsClass? FindClass(string? spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return null;
            return _classes.TryGetValue(spec!.Trim(), out var cls) ? cls : null;
        }

        /// <summary>
        /// Tra cứu quy cách cho cặp khóa <c>[Spec + Component + DN]</c>. Không tìm thấy trả về <see cref="PmsResolution.Found"/> = false kèm lý do, không ném ngoại lệ.
        /// </summary>
        public PmsResolution Resolve(string? spec, string componentType, int dn, PmsQueryHints? hints = null)
        {
            if (string.IsNullOrWhiteSpace(spec))
            {
                return new PmsResolution { Found = false, Reason = "Tuyến chưa khai báo mã Piping Spec." };
            }

            var specKey = spec!.Trim();
            if (!_classes.TryGetValue(specKey, out var cls))
            {
                return new PmsResolution { Found = false, Spec = specKey, Reason = $"Piping Spec '{specKey}' chưa có trong dữ liệu PMS." };
            }

            var normComp = NormalizeComponentKey(componentType);
            var family = ComponentCategoryOf(normComp);

            var candidates = new List<(PmsItemRule Rule, int Score)>();
            for (var i = 0; i < cls.Items.Count; i++)
            {
                var rule = cls.Items[i];
                if (dn > 0 && (dn < rule.MinDn || dn > rule.MaxDn)) continue;

                var compScore = MatchComponentScore(rule.Component, normComp, family);
                if (compScore <= 0) continue;

                var score = compScore * 1000 + rule.Priority * 10;
                if (rule.IsDefault == true) score += 25;

                // Khớp gợi ý tường minh từ BOM/người dùng để chọn đúng biến thể trong cùng dải cỡ (vd SW vs PT vs RF)
                if (hints != null)
                {
                    if (!string.IsNullOrWhiteSpace(hints.ExplicitEndConnection) && !string.IsNullOrWhiteSpace(rule.EndConnection))
                    {
                        var hEnd = PipeCatalog.NormalizeEndConnection(hints.ExplicitEndConnection);
                        var rEnd = PipeCatalog.NormalizeEndConnection(rule.EndConnection);
                        if (string.Equals(hEnd, rEnd, StringComparison.OrdinalIgnoreCase)) score += 300;
                        else score -= 50;
                    }

                    if (!string.IsNullOrWhiteSpace(hints.ExplicitRating) && !string.IsNullOrWhiteSpace(rule.Rating))
                    {
                        var hRat = PipeCatalog.NormalizeRating(hints.ExplicitRating);
                        var rRat = PipeCatalog.NormalizeRating(rule.Rating);
                        if (string.Equals(hRat, rRat, StringComparison.OrdinalIgnoreCase)) score += 250;
                        else score -= 40;
                    }

                    if (!string.IsNullOrWhiteSpace(hints.ExplicitSchedule) && !string.IsNullOrWhiteSpace(rule.Schedule))
                    {
                        var hSch = PipeCatalog.NormalizeSchedule(hints.ExplicitSchedule);
                        var rSch = PipeCatalog.NormalizeSchedule(rule.Schedule);
                        if (string.Equals(hSch, rSch, StringComparison.OrdinalIgnoreCase)) score += 200;
                    }

                    if (!string.IsNullOrWhiteSpace(hints.ExplicitShapeHint) && !string.IsNullOrWhiteSpace(rule.ShapeHint))
                    {
                        if (string.Equals(hints.ExplicitShapeHint!.Trim(), rule.ShapeHint!.Trim(), StringComparison.OrdinalIgnoreCase)) score += 220;
                    }

                    if (!string.IsNullOrWhiteSpace(hints.ExplicitPartNumber) && !string.IsNullOrWhiteSpace(rule.PartNumber))
                    {
                        if (string.Equals(hints.ExplicitPartNumber!.Trim(), rule.PartNumber!.Trim(), StringComparison.OrdinalIgnoreCase)) score += 400;
                    }

                    if (!string.IsNullOrWhiteSpace(hints.Description))
                    {
                        var desc = hints.Description!.ToUpperInvariant();
                        if (!string.IsNullOrWhiteSpace(rule.EndConnection) && desc.Contains(rule.EndConnection!.ToUpperInvariant())) score += 120;
                        if (!string.IsNullOrWhiteSpace(rule.ShapeHint) && desc.Contains(rule.ShapeHint!.ToUpperInvariant())) score += 100;
                        if (!string.IsNullOrWhiteSpace(rule.Rating) && desc.Contains(rule.Rating!.ToUpperInvariant())) score += 100;
                    }
                }

                // Ưu tiên dòng hẹp hơn (dải DN nhỏ hơn) và khai báo sớm hơn nếu bằng điểm
                var rangePenalty = Math.Min(100, Math.Max(0, rule.MaxDn - rule.MinDn) / 10);
                score -= rangePenalty;
                candidates.Add((rule, score));
            }

            if (candidates.Count == 0)
            {
                return new PmsResolution
                {
                    Found = false,
                    Spec = cls.Spec,
                    Reason = $"PMS Spec '{cls.Spec}' chưa định nghĩa '{componentType}' cho DN{dn}.",
                };
            }

            var best = candidates.OrderByDescending(c => c.Score).First().Rule;
            var rating = !string.IsNullOrWhiteSpace(best.Rating) ? best.Rating : cls.DefaultRating;
            var material = !string.IsNullOrWhiteSpace(best.Material) ? best.Material : cls.BaseMaterial;
            var std = !string.IsNullOrWhiteSpace(best.CatalogStandard)
                ? best.CatalogStandard
                : ResolveCatalogStandard(material, rating, best.EndConnection, family);

            return new PmsResolution
            {
                Found = true,
                Spec = cls.Spec,
                CatalogStandard = std,
                Rating = rating,
                Schedule = best.Schedule,
                EndConnection = best.EndConnection,
                ShapeHint = best.ShapeHint,
                Material = material,
                PartNumber = best.PartNumber,
                Operator = best.Operator,
                MatchedRule = best,
            };
        }

        public BranchRule? ResolveBranch(string? spec, int runDn, int branchDn)
        {
            var cls = FindClass(spec);
            if (cls == null || string.IsNullOrWhiteSpace(cls.BranchTable)) return null;
            if (!_branchTables.TryGetValue(cls.BranchTable!.Trim(), out var table)) return null;

            return table.Entries.FirstOrDefault(e =>
                runDn >= e.RunMinDn && runDn <= e.RunMaxDn &&
                branchDn >= e.BranchMinDn && branchDn <= e.BranchMaxDn);
        }

        public string? ResolveCatalogStandard(string? material, string? rating, string? endConnection, string? componentCategory)
        {
            var normRat = PipeCatalog.NormalizeRating(rating);
            var normEnd = PipeCatalog.NormalizeEndConnection(endConnection);
            var matUpper = material?.Trim().ToUpperInvariant() ?? string.Empty;

            MaterialStandardRule? best = null;
            var bestScore = 0;

            foreach (var r in _materialStandards)
            {
                var score = 0;
                if (!string.IsNullOrWhiteSpace(r.ComponentCategory))
                {
                    if (!string.Equals(r.ComponentCategory!.Trim(), componentCategory, StringComparison.OrdinalIgnoreCase)) continue;
                    score += 100;
                }

                if (!string.IsNullOrWhiteSpace(r.Material))
                {
                    var ruleMat = r.Material!.Trim().ToUpperInvariant();
                    if (string.IsNullOrEmpty(matUpper) || (!matUpper.Contains(ruleMat) && !ruleMat.Contains(matUpper))) continue;
                    score += matUpper == ruleMat ? 300 : 180;
                }

                if (!string.IsNullOrWhiteSpace(r.Rating))
                {
                    var ruleRat = PipeCatalog.NormalizeRating(r.Rating);
                    if (!string.Equals(ruleRat, normRat, StringComparison.OrdinalIgnoreCase)) continue;
                    score += 200;
                }

                if (!string.IsNullOrWhiteSpace(r.EndConnection))
                {
                    var ruleEnd = PipeCatalog.NormalizeEndConnection(r.EndConnection);
                    if (!string.Equals(ruleEnd, normEnd, StringComparison.OrdinalIgnoreCase)) continue;
                    score += 150;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = r;
                }
            }

            return best?.CatalogStandard;
        }

        public static string NormalizeComponentKey(string? componentType)
        {
            if (string.IsNullOrWhiteSpace(componentType)) return string.Empty;
            var c = componentType!.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
            switch (c)
            {
                case "line_blank":
                case "lineblank":
                    return "spectacle_blind";
                case "blind_flange":
                    return "flange_blind";
                case "gate":
                    return "valve_gate";
                case "globe":
                    return "valve_globe";
                case "check":
                    return "valve_check";
                case "butterfly":
                    return "valve_butterfly";
                case "ball":
                    return "valve_ball";
                case "needle":
                    return "valve_needle";
                case "boss":
                case "weld_connector":
                    return "olet";
                case "red":
                case "reducer_con":
                case "reducer_concentric":
                case "reducer_eccentric":
                    return "reducer";
                case "ell90lr":
                case "ell90sr":
                case "ell45lr":
                case "bend":
                    return "elbow";
                default:
                    return c;
            }
        }

        public static string ComponentCategoryOf(string normalizedComponent)
        {
            if (normalizedComponent == "pipe") return "pipe";
            if (normalizedComponent == "flange" || normalizedComponent == "flange_blind" || normalizedComponent == "spectacle_blind") return "flange";
            if (normalizedComponent.StartsWith("valve", StringComparison.Ordinal) || normalizedComponent == "tube_ball_valve") return "valve";
            return "fitting";
        }

        private static int MatchComponentScore(string ruleComponent, string targetComponent, string targetCategory)
        {
            if (string.IsNullOrWhiteSpace(ruleComponent)) return 0;
            foreach (var rawToken in ruleComponent.Split(new[] { ',', '/', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var token = NormalizeComponentKey(rawToken);
                if (string.Equals(token, targetComponent, StringComparison.OrdinalIgnoreCase)) return 4;
                if (targetComponent.StartsWith("valve", StringComparison.Ordinal) && token == "valve") return 2;
                if (targetComponent == "flange_blind" && token == "flange") return 2;
                if (string.Equals(token, targetCategory, StringComparison.OrdinalIgnoreCase)) return 1;
            }
            return 0;
        }
    }
}
