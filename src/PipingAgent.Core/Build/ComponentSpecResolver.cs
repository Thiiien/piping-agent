using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Pms;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Shapes;

namespace PipingAgent.Core.Build
{
    /// <summary>Đầu vào chuẩn hóa cho bộ giải quy cách + danh mục thống nhất (dùng chung cho Batch Build và Interactive Mutation).</summary>
    public sealed class ComponentResolveRequest
    {
        public string ComponentType { get; set; } = string.Empty;

        public string? PipingSpec { get; set; }

        public int Dn { get; set; } = 100;

        public int? Dn2 { get; set; }

        public string? LineTag { get; set; }

        public string? Tag { get; set; }

        public double? PipeOdHint { get; set; }

        public double? OverrideLength { get; set; }

        public string? OverrideSubtype { get; set; }

        public string? OverrideStandard { get; set; }

        public string? OverrideRating { get; set; }

        public string? OverrideSchedule { get; set; }

        public string? OverrideEndConnection { get; set; }

        public string? OverrideShapeId { get; set; }

        public IReadOnlyDictionary<string, double>? OverrideDims { get; set; }

        public string? ExplicitPartNumber { get; set; }

        public string? ExplicitEndConnection { get; set; }

        public string? ExplicitRating { get; set; }

        public string? Description { get; set; }

        public double? AngleDeg { get; set; }

        public bool PreserveExplicitLength { get; set; }
    }

    public sealed class ResolvedComponentSpec
    {
        public string ComponentType { get; set; } = string.Empty;

        public string Subtype { get; set; } = string.Empty;

        public string? PipingSpec { get; set; }

        public string CatalogStandard { get; set; } = string.Empty;

        public string PipeStandard { get; set; } = string.Empty;

        public string Rating { get; set; } = string.Empty;

        public string Schedule { get; set; } = string.Empty;

        public string EndConnection { get; set; } = string.Empty;

        public string Material { get; set; } = string.Empty;

        public string Operator { get; set; } = string.Empty;

        public string ShapeId { get; set; } = string.Empty;

        public string? PartNumber { get; set; }

        public int Dn { get; set; }

        public int? Dn2 { get; set; }

        public double Od { get; set; }

        public double? Od2 { get; set; }

        public double Length { get; set; }

        public bool OverlapsPipe { get; set; }

        public Dictionary<string, double> Dims { get; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        public List<string> Warnings { get; } = new List<string>();

        public string ResolutionSource { get; set; } = "default";
    }

    /// <summary>
    /// Bộ phân giải 3 tầng dữ liệu: Piping Spec (PMS) → Catalog (Kích thước mm) → Shape Recipe (ADR-0055).
    /// Thứ tự ưu tiên: User Override > BOM / Explicit > PMS > ConventionProfile Fallback (luôn cảnh báo, không chặn vẽ).
    /// </summary>
    public static class ComponentSpecResolver
    {
        public static ResolvedComponentSpec Resolve(
            ComponentResolveRequest req,
            PmsLibrary? pms,
            PipeCatalog? catalog,
            ConventionProfile? profile,
            ShapeLibrary? shapes = null)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));

            var res = new ResolvedComponentSpec
            {
                ComponentType = string.IsNullOrWhiteSpace(req.ComponentType) ? "component" : req.ComponentType.Trim().ToLowerInvariant(),
                PipingSpec = req.PipingSpec?.Trim(),
                Dn = req.Dn > 0 ? req.Dn : 100,
                Dn2 = req.Dn2,
            };

            var desc = req.Description?.ToUpperInvariant() ?? string.Empty;

            // 1. Tra cứu PMS nếu có Spec
            PmsResolution? pmsRes = null;
            if (!string.IsNullOrWhiteSpace(res.PipingSpec))
            {
                if (pms != null)
                {
                    var hints = new PmsQueryHints
                    {
                        ExplicitEndConnection = req.OverrideEndConnection ?? req.ExplicitEndConnection,
                        ExplicitRating = req.OverrideRating ?? req.ExplicitRating,
                        ExplicitSchedule = req.OverrideSchedule,
                        ExplicitShapeHint = req.OverrideSubtype,
                        ExplicitPartNumber = req.ExplicitPartNumber,
                        Description = req.Description,
                    };
                    pmsRes = pms.Resolve(res.PipingSpec, res.ComponentType, res.Dn, hints);
                    if (!pmsRes.Found && !string.IsNullOrEmpty(pmsRes.Reason))
                    {
                        res.Warnings.Add(pmsRes.Reason! + " Dùng thông số mặc định từ hồ sơ quy ước.");
                    }
                }
                else
                {
                    res.Warnings.Add($"Chưa nạp dữ liệu PMS cho Piping Spec '{res.PipingSpec}'. Dùng thông số mặc định từ hồ sơ quy ước.");
                }
            }

            // 2. Xác định nguồn quy cách theo 4 mức ưu tiên: Override > Explicit/BOM > PMS > Profile
            var pmsPipeRes = (!string.IsNullOrWhiteSpace(res.PipingSpec) && pms != null)
                ? pms.Resolve(res.PipingSpec, "pipe", res.Dn, null)
                : null;

            var isTubing = (pmsRes?.Found == true && string.Equals(PipeCatalog.NormalizeEndConnection(pmsRes.EndConnection), "COMPRESSION", StringComparison.OrdinalIgnoreCase))
                || (pmsPipeRes?.Found == true && string.Equals(PipeCatalog.NormalizeEndConnection(pmsPipeRes.EndConnection), "COMPRESSION", StringComparison.OrdinalIgnoreCase))
                || ComponentDims.IsTubing(req.LineTag, req.OverrideStandard ?? pmsPipeRes?.CatalogStandard ?? profile?.PipeStandard)
                || res.ComponentType == "tube_ball_valve"
                || res.ComponentType == "tube_plug"
                || desc.Contains("COMPRESSION")
                || desc.Contains("HYLOK")
                || desc.Contains("SWAGELOK")
                || (res.Dn > 0 && res.Dn <= 25 && req.PipeOdHint.HasValue && req.PipeOdHint.Value > 0
                    && Math.Abs(req.PipeOdHint.Value - ComponentDims.TubingOd(res.Dn)) < 1.0
                    && Math.Abs(req.PipeOdHint.Value - ComponentDims.PipeOd(res.Dn)) > 2.0);

            res.PipeStandard = req.OverrideStandard != null && IsPipeStandard(req.OverrideStandard)
                ? req.OverrideStandard
                : (pmsPipeRes?.Found == true && !string.IsNullOrWhiteSpace(pmsPipeRes.CatalogStandard)
                    ? pmsPipeRes.CatalogStandard!
                    : (isTubing ? "ASTM-TUBING" : (profile?.PipeStandard ?? "ASME-B36.10")));

            res.Rating = FirstNonEmpty(
                req.OverrideRating,
                req.ExplicitRating,
                pmsRes?.Found == true ? pmsRes.Rating : null) ?? string.Empty;

            res.Schedule = FirstNonEmpty(
                req.OverrideSchedule,
                pmsRes?.Found == true ? pmsRes.Schedule : null,
                pmsPipeRes?.Found == true ? pmsPipeRes.Schedule : null) ?? string.Empty;

            res.EndConnection = FirstNonEmpty(
                req.OverrideEndConnection,
                req.ExplicitEndConnection,
                pmsRes?.Found == true ? pmsRes.EndConnection : null) ?? string.Empty;

            res.Material = pmsRes?.Found == true ? (pmsRes.Material ?? string.Empty) : string.Empty;
            res.Operator = pmsRes?.Found == true ? (pmsRes.Operator ?? string.Empty) : string.Empty;
            res.PartNumber = FirstNonEmpty(req.ExplicitPartNumber, pmsRes?.Found == true ? pmsRes.PartNumber : null);
            if (pmsRes?.Found == true && !string.IsNullOrWhiteSpace(pmsRes.ShapeHint))
            {
                res.Subtype = pmsRes.ShapeHint!;
            }

            res.CatalogStandard = FirstNonEmpty(
                req.OverrideStandard,
                pmsRes?.Found == true ? pmsRes.CatalogStandard : null,
                DefaultStandardFor(res.ComponentType, isTubing, profile)) ?? "ASME-B16.5";

            res.ResolutionSource = !string.IsNullOrWhiteSpace(req.OverrideStandard) || !string.IsNullOrWhiteSpace(req.OverrideRating)
                ? "override"
                : (pmsRes?.Found == true ? "pms" : "profile_fallback");

            // 3. Giải OD ống theo PipeStandard + Schedule
            res.Od = ResolvePipeOd(catalog, res.PipeStandard, res.Dn, res.Schedule, req.PipeOdHint, isTubing);
            if (res.Dn2.HasValue && res.Dn2.Value > 0)
            {
                res.Od2 = ResolvePipeOd(catalog, res.PipeStandard, res.Dn2.Value, res.Schedule, null, isTubing);
            }

            // 4. Giải Subtype & kích thước từ Catalog theo (CatalogStandard, Type, Dn, Dn2, Rating, EndConnection)
            ResolveComponentDimensions(res, req, catalog, profile, shapes, isTubing, desc);

            // Ghi đè kích thước thủ công nếu có
            if (req.OverrideDims != null)
            {
                foreach (var kv in req.OverrideDims) res.Dims[kv.Key] = kv.Value;
            }
            if (req.OverrideLength.HasValue && req.OverrideLength.Value > 0)
            {
                res.Length = req.OverrideLength.Value;
            }

            return res;
        }

        private static void ResolveComponentDimensions(
            ResolvedComponentSpec res,
            ComponentResolveRequest req,
            PipeCatalog? catalog,
            ConventionProfile? profile,
            ShapeLibrary? shapes,
            bool isTubing,
            string desc)
        {
            var pmsHint = req.OverrideSubtype ?? (res.ResolutionSource == "pms" ? res.Subtype : null);
            var type = res.ComponentType;

            switch (type)
            {
                case "flange":
                case "flange_blind":
                {
                    var subtype = FirstNonEmpty(
                        req.OverrideSubtype,
                        type == "flange_blind" || desc.Contains("BLIND") || desc.Contains("BL ") ? "blind" : null,
                        desc.Contains("WN") ? "wn" : null,
                        desc.Contains("SO") ? "so" : null,
                        null);

                    if (string.IsNullOrEmpty(subtype))
                    {
                        subtype = pmsHint;
                    }
                    if (string.IsNullOrEmpty(subtype))
                    {
                        subtype = "so";
                    }
                    subtype = NormalizeFlangeSubtype(subtype!);
                    res.Subtype = subtype;
                    var flgKey = subtype == "blind" ? FittingTypes.FlangeBlind : (subtype == "wn" ? FittingTypes.FlangeWeldNeck : FittingTypes.FlangeSlipOn);
                    var flgStd = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.FittingStandard, "ASME-B16.5")!;

                    var catFlg = catalog?.Fitting(flgStd, flgKey, res.Dn, null, res.Rating, res.EndConnection);
                    if (catFlg.HasValue && catFlg.Value.Found)
                    {
                        ApplyFlangeCatalogDims(res, catFlg.Value.Value, req);
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(res.Rating))
                        {
                            res.Warnings.Add($"Catalog '{flgStd}' thiếu dữ liệu {flgKey} DN{res.Dn} ({res.Rating}); dùng kích thước dự phòng.");
                        }
                        var f = ComponentDims.Flange10K(res.Dn);
                        if (f != null)
                        {
                            res.Dims["D"] = f.D;
                            res.Dims["C"] = f.C;
                            res.Dims["N"] = f.Bolts;
                            res.Dims["HOLE"] = f.Hole;
                            res.Dims["T"] = f.T;
                            res.Dims["HUBOD"] = f.HubOd;
                            res.Dims["RF"] = f.RaisedFace;
                            if (!req.PreserveExplicitLength) res.Length = subtype == "blind" ? f.T : f.HubLength;
                        }
                        else
                        {
                            res.Dims["D"] = Math.Round(Math.Max(res.Od * 1.8, 45.0), 1);
                            res.Dims["C"] = Math.Round(res.Dims["D"] * 0.78, 1);
                            res.Dims["N"] = res.Dn >= 400 ? 16 : (res.Dn >= 250 ? 12 : (res.Dn >= 100 ? 8 : 4));
                            res.Dims["HOLE"] = Math.Max(15.0, Math.Round(res.Dims["D"] * 0.07, 1));
                            res.Dims["T"] = Math.Round(Math.Max(10.0, res.Od * 0.14), 1);
                            res.Dims["HUBOD"] = Math.Round(res.Od * 1.2, 1);
                            res.Dims["RF"] = Math.Round(res.Dims["C"] - res.Dims["HOLE"] - 6, 1);
                            if (!req.PreserveExplicitLength) res.Length = subtype == "blind" ? res.Dims["T"] : Math.Round(res.Dims["T"] * 2.2, 1);
                        }
                    }

                    res.OverlapsPipe = subtype == "so";
                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, catFlg?.Found == true ? catFlg.Value.Value.ShapeId : null, $"builtin:flange_{subtype}")!;
                    break;
                }

                case "valve_butterfly":
                {
                    res.Subtype = FirstNonEmpty(req.OverrideSubtype, "wafer")!;
                    var flgStd = FirstNonEmpty(profile?.FittingStandard, "ASME-B16.5")!;
                    var catFlg = catalog?.Fitting(flgStd, FittingTypes.FlangeSlipOn, res.Dn, null, res.Rating, null);
                    if (catFlg.HasValue && catFlg.Value.Found)
                    {
                        if (catFlg.Value.Value.Dims.TryGetValue("OD", out var odVal)) res.Dims["D"] = odVal;
                        if (catFlg.Value.Value.Dims.TryGetValue("BC", out var bcVal)) res.Dims["C"] = bcVal;
                        if (catFlg.Value.Value.Dims.TryGetValue("hole", out var hVal)) res.Dims["HOLE"] = hVal;
                    }
                    else
                    {
                        var f = ComponentDims.Flange10K(res.Dn);
                        if (f != null)
                        {
                            res.Dims["D"] = f.D;
                            res.Dims["C"] = f.C;
                            res.Dims["HOLE"] = f.Hole;
                        }
                    }

                    var vStd = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.ValveStandard, "ASME-B16.10")!;
                    var vLookup = catalog?.Fitting(vStd, "VALVE_BUTTERFLY", res.Dn, null, res.Rating, res.EndConnection);
                    if (!req.PreserveExplicitLength)
                    {
                        if (vLookup.HasValue && vLookup.Value.Found && vLookup.Value.Value.Dims.TryGetValue("L", out var lVal))
                        {
                            res.Length = lVal + 2 * ComponentDims.Gasket;
                        }
                        else
                        {
                            var ff = ComponentDims.ValveFaceToFace(type, res.Dn);
                            res.Length = ff.HasValue ? ff.Value + 2 * ComponentDims.Gasket : Math.Round(Math.Max(res.Od * 0.7, 45.0), 1);
                        }
                    }

                    if (string.IsNullOrEmpty(res.Operator))
                    {
                        res.Operator = res.Dn >= 150 ? "gear" : "lever";
                    }
                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, "builtin:valve_butterfly")!;
                    break;
                }

                case "valve_globe":
                case "valve_gate":
                case "valve_ball":
                case "valve_check":
                case "valve_needle":
                case "valve":
                case "tube_ball_valve":
                {
                    if (isTubing)
                    {
                        res.ComponentType = "tube_ball_valve";
                        res.Subtype = "compression";
                        if (res.Dn > 0) res.Od = ComponentDims.TubingOd(res.Dn);

                        var partNo = res.PartNumber;
                        if (string.IsNullOrEmpty(partNo) && !string.IsNullOrEmpty(req.Description))
                        {
                            var m = Regex.Match(req.Description!, @"(HB1H-\w+|CTA-\w+|CTR-\w+|CR-\w+|CPA-\w+)", RegexOptions.IgnoreCase);
                            if (m.Success) partNo = m.Groups[1].Value;
                        }

                        var catLookup = !string.IsNullOrEmpty(partNo) ? catalog?.FindByPartNumber(partNo) : null;
                        if (catLookup.HasValue && catLookup.Value.Found && catLookup.Value.Value.Dn > 0 && res.Dn > 0 && catLookup.Value.Value.Dn != res.Dn)
                        {
                            catLookup = null;
                        }
                        if (!catLookup.HasValue || !catLookup.Value.Found)
                        {
                            var tubeStd = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, "HYLOK-SPEC")!;
                            catLookup = catalog?.Fitting(tubeStd, "TUBE_BALL_VALVE", res.Dn);
                        }

                        if (catLookup.HasValue && catLookup.Value.Found)
                        {
                            var dims = catLookup.Value.Value.Dims;
                            foreach (var kv in dims) res.Dims[kv.Key] = kv.Value;
                            if (!req.PreserveExplicitLength)
                            {
                                res.Length = dims.TryGetValue("L", out var lVal)
                                    ? lVal
                                    : (dims.TryGetValue("BODY_LEN", out var bl) ? bl : Math.Round(Math.Max(res.Od * 5.0, 35.0), 1));
                            }
                            res.Dims["BODY_OD"] = dims.TryGetValue("BODY_OD", out var bo) ? bo : (dims.TryGetValue("G", out var g) ? g : Math.Round(res.Od * 1.45, 2));
                            res.Dims["STEM_H"] = dims.TryGetValue("STEM_H", out var sh) ? sh : (dims.TryGetValue("H", out var h) ? h : Math.Round(Math.Max(res.Od * 1.5, 10.0), 2));
                            res.Dims["HANDLE_LEN"] = dims.TryGetValue("HANDLE_LEN", out var hl) ? hl : (dims.TryGetValue("F", out var f) ? f : Math.Round(Math.Max(res.Od * 2.8, 22.0), 2));
                            res.Dims["NUT_OD"] = dims.TryGetValue("NUT_OD", out var no) ? no : (dims.TryGetValue("P", out var p) ? p : Math.Round(res.Od * 1.25, 2));
                        }
                        else
                        {
                            res.Dims["BODY_OD"] = Math.Round(res.Od * 1.45, 2);
                            res.Dims["STEM_H"] = Math.Round(Math.Max(res.Od * 1.5, 10.0), 2);
                            res.Dims["HANDLE_LEN"] = Math.Round(Math.Max(res.Od * 2.8, 22.0), 2);
                            res.Dims["NUT_OD"] = Math.Round(res.Od * 1.25, 2);
                            if (!req.PreserveExplicitLength) res.Length = Math.Round(Math.Max(res.Od * 5.0, 35.0), 1);
                        }

                        res.ShapeId = FirstNonEmpty(req.OverrideShapeId, "builtin:tube_ball_valve")!;
                        break;
                    }

                    var endNorm = PipeCatalog.NormalizeEndConnection(res.EndConnection);
                    var hasCompactHint = endNorm == "SW" || endNorm == "PT" || endNorm == "NPT" || endNorm == "THREADED"
                        || desc.Contains("NPT") || desc.Contains("THD") || desc.Contains("THREAD")
                        || desc.Contains("SCREW") || desc.Contains("SCRD") || desc.Contains("SOCKET")
                        || Regex.IsMatch(desc, @"\bSW\b");
                    var hasFlangeHint = endNorm == "RF" || endNorm == "FF" || endNorm == "RTJ" || endNorm == "WAFER"
                        || desc.Contains("FLG") || desc.Contains("FLANGE")
                        || Regex.IsMatch(desc, @"\b(RF|FF|RJ|WN|SO|150#|300#|600#|10K|20K)\b");

                    var vStd = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.ValveStandard, "ASME-B16.10")!;
                    var vKey = type == "valve" ? "VALVE_GATE" : type.ToUpperInvariant();

                    if (hasCompactHint || (!hasFlangeHint && res.Dn > 0 && res.Dn <= 50 && string.IsNullOrEmpty(res.Rating)))
                    {
                        res.Subtype = (endNorm == "SW" || desc.Contains("SOCKET") || Regex.IsMatch(desc, @"\bSW\b")) ? "socket_weld" : "threaded";
                        res.Dims["BODY_OD"] = Math.Round(res.Od * 1.45, 1);
                        res.Dims["NUT_OD"] = Math.Round(res.Od * 1.25, 1);
                        if (!req.PreserveExplicitLength)
                        {
                            var catSmall = catalog?.FittingDim(vStd, vKey, res.Dn, "L", null, res.Rating, res.EndConnection);
                            res.Length = (catSmall.HasValue && catSmall.Value.Found) ? catSmall.Value.Value : Math.Round(Math.Max(res.Od * 3.0, 50.0), 1);
                        }
                        res.ShapeId = FirstNonEmpty(req.OverrideShapeId, $"builtin:valve_{res.Subtype}")!;
                        break;
                    }

                    res.Subtype = FirstNonEmpty(req.OverrideSubtype, endNorm == "WAFER" ? "wafer" : "flanged")!;
                    var flgStdV = FirstNonEmpty(profile?.FittingStandard, "ASME-B16.5")!;
                    var catFlgV = catalog?.Fitting(flgStdV, FittingTypes.FlangeSlipOn, res.Dn, null, res.Rating, null);
                    if (catFlgV.HasValue && catFlgV.Value.Found)
                    {
                        if (catFlgV.Value.Value.Dims.TryGetValue("OD", out var odVal)) res.Dims["D"] = odVal;
                        if (catFlgV.Value.Value.Dims.TryGetValue("tf", out var tfVal)) res.Dims["T"] = tfVal;
                    }
                    else
                    {
                        var f = ComponentDims.Flange10K(res.Dn);
                        if (f != null)
                        {
                            res.Dims["D"] = f.D;
                            res.Dims["T"] = f.T;
                        }
                        else
                        {
                            res.Dims["D"] = Math.Round(Math.Max(res.Od * 1.8, 35.0), 1);
                            res.Dims["T"] = Math.Round(Math.Max(8.0, res.Od * 0.09), 1);
                        }
                    }

                    if (!req.PreserveExplicitLength)
                    {
                        var vLookup = catalog?.FittingDim(vStd, vKey, res.Dn, "L", null, res.Rating, res.EndConnection);
                        if (vLookup.HasValue && vLookup.Value.Found)
                        {
                            res.Length = vLookup.Value.Value;
                        }
                        else
                        {
                            var ff = ComponentDims.ValveFaceToFace(type, res.Dn);
                            res.Length = ff ?? Math.Round(Math.Max(res.Od * 2.2, 110.0), 1);
                        }
                    }

                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, $"builtin:{type}_{res.Subtype}")!;
                    break;
                }

                case "elbow":
                case "elbow_90":
                case "elbow_45":
                case "ell90lr":
                case "ell90sr":
                case "ell45lr":
                {
                    var angle = req.AngleDeg ?? (type.Contains("45") || (req.OverrideSubtype?.Contains("45") == true) ? 45.0 : 90.0);
                    var sub = FirstNonEmpty(req.OverrideSubtype, angle == 45.0 ? FittingTypes.Elbow45LR : FittingTypes.Elbow90LR)!;
                    res.Subtype = sub;
                    var std = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.FittingStandard, "ASME-B16.9")!;
                    var catEll = catalog?.Fitting(std, sub, res.Dn, null, res.Rating, res.EndConnection);
                    if (catEll.HasValue && catEll.Value.Found)
                    {
                        foreach (var kv in catEll.Value.Value.Dims) res.Dims[kv.Key] = kv.Value;
                    }
                    if (!res.Dims.ContainsKey("A"))
                    {
                        res.Dims["A"] = angle == 45.0 ? Math.Round(res.Dn * 0.64, 1) : Math.Round(res.Dn * 1.5, 1);
                    }
                    res.Length = res.Dims["A"];
                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, $"builtin:elbow_{sub}")!;
                    break;
                }

                case "tee":
                {
                    var brDn = res.Dn2 ?? res.Dn;
                    res.Dn2 = brDn;
                    res.Subtype = FirstNonEmpty(req.OverrideSubtype, brDn != res.Dn ? "reducing" : "equal")!;
                    var std = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.FittingStandard, "ASME-B16.9")!;
                    var catTee = catalog?.Fitting(std, FittingTypes.Tee, res.Dn, brDn == res.Dn ? (int?)null : brDn, res.Rating, res.EndConnection);
                    if (catTee.HasValue && catTee.Value.Found)
                    {
                        foreach (var kv in catTee.Value.Value.Dims) res.Dims[kv.Key] = kv.Value;
                    }
                    if (!res.Dims.ContainsKey("C")) res.Dims["C"] = Math.Round(Math.Max(res.Od * 1.0, res.Dn + 20.0), 1);
                    if (!res.Dims.ContainsKey("M")) res.Dims["M"] = res.Dims["C"];
                    res.Length = res.Dims["C"] * 2.0;
                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, "builtin:tee")!;
                    break;
                }

                case "reducer":
                case "reducer_concentric":
                case "reducer_eccentric":
                {
                    var largeDn = Math.Max(res.Dn, res.Dn2 ?? res.Dn);
                    var smallDn = Math.Min(res.Dn, res.Dn2.HasValue && res.Dn2.Value > 0 ? res.Dn2.Value : res.Dn);
                    if (smallDn <= 0 || smallDn == largeDn) smallDn = Math.Max(15, (int)Math.Round(largeDn * 0.7));
                    var largeOd = ResolvePipeOd(catalog, res.PipeStandard, largeDn, res.Schedule, null, isTubing);
                    var smallOd = ResolvePipeOd(catalog, res.PipeStandard, smallDn, res.Schedule, null, isTubing);
                    res.Dims["ODNEAR"] = largeOd;
                    res.Dims["ODFAR"] = smallOd;
                    res.Dims["DN_NEAR"] = largeDn;
                    res.Dims["DN_FAR"] = smallDn;
                    var isEcc = type == "reducer_eccentric" || string.Equals(req.OverrideSubtype, "eccentric", StringComparison.OrdinalIgnoreCase);
                    res.Subtype = isEcc ? "eccentric" : "concentric";
                    if (isEcc)
                    {
                        res.Dims["OFFSET"] = Math.Abs(largeOd - smallOd) / 2.0;
                        res.Dims["FLAT_SIDE"] = 1.0;
                    }
                    if (!req.PreserveExplicitLength)
                    {
                        var std = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.FittingStandard, "ASME-B16.9")!;
                        var hLookup = catalog?.FittingDim(std, FittingTypes.ReducerConcentric, largeDn, "H", smallDn, res.Rating, res.EndConnection);
                        res.Length = (hLookup.HasValue && hLookup.Value.Found)
                            ? hLookup.Value.Value
                            : (ComponentDims.ConcentricReducerLength(largeDn) ?? Math.Round(largeDn * 0.75 + 50.0));
                    }
                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, $"builtin:reducer_{res.Subtype}")!;
                    break;
                }

                case "spectacle_blind":
                {
                    res.Subtype = FirstNonEmpty(req.OverrideSubtype, desc.Contains("BLK") ? "blk_spc" : "8-fig")!;
                    var flgStd = FirstNonEmpty(req.OverrideStandard, res.CatalogStandard, profile?.FittingStandard, "ASME-B16.5")!;
                    var catFlg = catalog?.Fitting(flgStd, FittingTypes.FlangeSlipOn, res.Dn, null, res.Rating, null);
                    res.Dims["D"] = (catFlg.HasValue && catFlg.Value.Found && catFlg.Value.Value.Dims.TryGetValue("OD", out var odVal))
                        ? odVal
                        : (ComponentDims.Flange10K(res.Dn)?.D ?? Math.Round(res.Od * 1.8, 1));
                    if (!req.PreserveExplicitLength) res.Length = Math.Max(12.0, Math.Round(res.Od * 0.12, 1));
                    res.ShapeId = FirstNonEmpty(req.OverrideShapeId, "builtin:spectacle_blind")!;
                    break;
                }

                default:
                {
                    // Kiểm tra ShapeLibrary JSON Primitive Recipe trước khi fallback envelope
                    var candidateRecipeId = FirstNonEmpty(req.OverrideShapeId, req.OverrideSubtype, type);
                    var recipe = shapes?.Find(candidateRecipeId);
                    if (recipe != null)
                    {
                        res.ShapeId = recipe.Id;
                        res.Subtype = FirstNonEmpty(req.OverrideSubtype, recipe.Id)!;
                        var catEntry = catalog?.Fitting(res.CatalogStandard, type.ToUpperInvariant(), res.Dn, res.Dn2, res.Rating, res.EndConnection);
                        if (catEntry.HasValue && catEntry.Value.Found)
                        {
                            foreach (var kv in catEntry.Value.Value.Dims) res.Dims[kv.Key] = kv.Value;
                            if (!req.PreserveExplicitLength && catEntry.Value.Value.Dims.TryGetValue("L", out var lv)) res.Length = lv;
                        }
                        if (res.Length <= 0) res.Length = Math.Round(Math.Max(res.Od * 1.8, 100.0), 1);
                    }
                    else
                    {
                        res.Subtype = FirstNonEmpty(req.OverrideSubtype, type)!;
                        var catEntry = catalog?.Fitting(res.CatalogStandard, type.ToUpperInvariant(), res.Dn, res.Dn2, res.Rating, res.EndConnection);
                        if (catEntry.HasValue && catEntry.Value.Found)
                        {
                            foreach (var kv in catEntry.Value.Value.Dims) res.Dims[kv.Key] = kv.Value;
                            if (!req.PreserveExplicitLength && catEntry.Value.Value.Dims.TryGetValue("L", out var lv)) res.Length = lv;
                        }
                        if (res.Length <= 0) res.Length = Math.Round(Math.Max(res.Od * 1.5, 100.0), 1);
                        res.ShapeId = FirstNonEmpty(req.OverrideShapeId, $"builtin:{type}")!;
                    }
                    break;
                }
            }
        }

        private static void ApplyFlangeCatalogDims(ResolvedComponentSpec res, FittingSize fitting, ComponentResolveRequest req)
        {
            var dims = fitting.Dims;
            if (dims.TryGetValue("OD", out var odVal)) res.Dims["D"] = odVal;
            if (dims.TryGetValue("BC", out var bcVal)) res.Dims["C"] = bcVal;
            if (dims.TryGetValue("tf", out var tfVal)) res.Dims["T"] = tfVal;
            if (!req.PreserveExplicitLength)
            {
                if (dims.TryGetValue("L", out var lVal)) res.Length = lVal;
                else res.Length = res.Subtype == "blind"
                    ? (dims.TryGetValue("tf", out var tVal) ? tVal : 20)
                    : (res.Subtype == "wn" ? 50 : (dims.TryGetValue("tf", out var tso) ? tso + 10 : 30));
            }
            res.Dims["N"] = dims.TryGetValue("N", out var nVal)
                ? nVal
                : (res.Dn >= 400 ? 16 : (res.Dn >= 250 ? 12 : (res.Dn >= 100 ? 8 : 4)));
            res.Dims["HOLE"] = dims.TryGetValue("hole", out var hVal)
                ? hVal
                : Math.Max(15, res.Dims.TryGetValue("D", out var dVal) ? dVal * 0.07 : 18);
            res.Dims["HUBOD"] = Math.Round(res.Od * 1.2, 1);
            res.Dims["RF"] = Math.Round((res.Dims.TryGetValue("C", out var cVal) ? cVal : 100) - res.Dims["HOLE"] - 6, 1);
        }

        private static double ResolvePipeOd(PipeCatalog? catalog, string pipeStd, int dn, string? schedule, double? hint, bool isTubing)
        {
            if (hint.HasValue && hint.Value > 0 && dn <= 0) return hint.Value;
            if (catalog != null)
            {
                var p = catalog.Pipe(pipeStd, dn, schedule);
                if (p.Found && p.Value.Od > 0) return p.Value.Od;
            }
            if (hint.HasValue && hint.Value > 0) return hint.Value;
            return isTubing ? ComponentDims.TubingOd(dn) : ComponentDims.PipeOd(dn);
        }

        private static string NormalizeFlangeSubtype(string s)
        {
            var u = s.Trim().ToLowerInvariant();
            if (u.Contains("blind") || u == "bl" || u == "flg_bl") return "blind";
            if (u.Contains("wn") || u == "flg_wn") return "wn";
            return "so";
        }

        private static bool IsPipeStandard(string std)
        {
            var u = std.ToUpperInvariant();
            return u.Contains("B36") || u.Contains("G345") || u.Contains("TUBING") || u.Contains("A269") || u.Contains("A632") || u.Contains("EN-10220");
        }

        private static string DefaultStandardFor(string componentType, bool isTubing, ConventionProfile? profile)
        {
            if (isTubing) return componentType == "pipe" ? "ASTM-TUBING" : "HYLOK-SPEC";
            if (componentType == "pipe") return profile?.PipeStandard ?? "ASME-B36.10";
            if (componentType.StartsWith("valve", StringComparison.Ordinal)) return profile?.ValveStandard ?? "ASME-B16.10";
            if (componentType == "elbow" || componentType.StartsWith("reducer", StringComparison.Ordinal) || componentType == "tee")
            {
                return profile?.FittingStandard ?? "ASME-B16.9";
            }
            return profile?.FittingStandard ?? "ASME-B16.5";
        }

        private static string? FirstNonEmpty(params string?[] values)
        {
            foreach (var v in values)
            {
                if (!string.IsNullOrWhiteSpace(v)) return v!.Trim();
            }
            return null;
        }
    }
}
