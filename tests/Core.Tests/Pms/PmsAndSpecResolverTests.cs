using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PipingAgent.Core.Build;
using PipingAgent.Core.Catalog;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Ir;
using PipingAgent.Core.Pms;
using PipingAgent.Core.Profile;
using PipingAgent.Core.Shapes;
using PipingAgent.Hosting;

namespace Core.Tests.Pms;

public class PmsAndSpecResolverTests
{
    private static string Dir(string sub) => Path.Combine(AppContext.BaseDirectory, sub);

    private static (PipeCatalog Catalog, PmsLibrary Pms, ShapeLibrary Shapes, ConventionProfile? Profile) LoadFixtureData()
    {
        var catalog = CatalogFiles.LoadDirectory(Dir("catalog"));
        var pms = PmsFiles.LoadDirectory(Dir("pms"));
        var shapes = ShapeFiles.LoadDirectory(Dir("shapes"));
        var profileRes = ProfileFiles.Load(Path.Combine(Dir("profiles"), "plant-default.json"));
        return (catalog, pms, shapes, profileRes.Profile);
    }

    [Fact]
    public void Catalog_Separates_Flange_Ratings_And_Reports_Missing_Explicit_Rating()
    {
        var (catalog, _, _, _) = LoadFixtureData();

        var f150 = catalog.Fitting("ASME-B16.5", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "150#");
        var f300 = catalog.Fitting("ASME-B16.5", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "300#");
        var fJis = catalog.Fitting("JIS-B2220", FittingTypes.FlangeSlipOn, 100, dn2: null, rating: "JIS10K");

        Assert.True(f150.Found);
        Assert.True(f300.Found);
        Assert.True(fJis.Found);

        Assert.Equal(229.0, f150.Value.Dims["OD"]);
        Assert.Equal(254.0, f300.Value.Dims["OD"]);
        Assert.Equal(210.0, fJis.Value.Dims["OD"]);

        // Catalog with explicit rating entries rejects an unmatched explicit rating rather than mixing ratings
        var ratedOnly = new PipeCatalog();
        ratedOnly.AddJson(@"{
            ""schemaVersion"": ""1.0"",
            ""standard"": ""TEST-FLG"",
            ""units"": ""mm"",
            ""fittings"": [
                { ""type"": ""FLG_WN"", ""dn"": 100, ""rating"": ""150#"", ""dims"": { ""OD"": 229 } },
                { ""type"": ""FLG_WN"", ""dn"": 100, ""rating"": ""300#"", ""dims"": { ""OD"": 254 } }
            ]
        }");
        Assert.True(ratedOnly.Fitting("TEST-FLG", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "300#").Found);
        Assert.False(ratedOnly.Fitting("TEST-FLG", FittingTypes.FlangeWeldNeck, 100, dn2: null, rating: "600#").Found);
    }

    [Fact]
    public void PmsLibrary_Resolves_Size_Ranges_Disambiguation_MaterialStandards_And_BranchTables()
    {
        var (_, pms, _, _) = LoadFixtureData();

        // J041 Elbow splits by DN: <=40 is SW / SF490A / ASME-B16.9, >=50 is BW / PT370 / ASME-B16.9
        var elbow25 = pms.Resolve("J041", "elbow", 25);
        Assert.True(elbow25.Found);
        Assert.Equal("SW", elbow25.EndConnection);
        Assert.Equal("socket_weld", elbow25.ShapeHint);
        Assert.Equal("ASME-B16.9", elbow25.CatalogStandard);

        var elbow100 = pms.Resolve("J041", "elbow", 100);
        Assert.True(elbow100.Found);
        Assert.Equal("BW", elbow100.EndConnection);
        Assert.Equal("butt_weld", elbow100.ShapeHint);
        Assert.Equal("ASME-B16.9", elbow100.CatalogStandard);

        // J041 Gate valve DN25: default RF, explicit PT/SW disambiguates to 800#
        var gvDefault = pms.Resolve("J041", "valve_gate", 25);
        Assert.True(gvDefault.Found);
        Assert.Equal("RF", gvDefault.EndConnection);
        Assert.Equal("JIS10K", gvDefault.Rating);

        var gvThreaded = pms.Resolve("J041", "valve_gate", 25, new PmsQueryHints { ExplicitEndConnection = "PT" });
        Assert.True(gvThreaded.Found);
        Assert.Equal("PT", gvThreaded.EndConnection);
        Assert.Equal("800#", gvThreaded.Rating);

        // Butterfly operator splits at DN125 (lever) vs DN150 (gear)
        Assert.Equal("lever", pms.Resolve("J041", "valve_butterfly", 100).Operator);
        Assert.Equal("gear", pms.Resolve("J041", "valve_butterfly", 200).Operator);

        // Spectacle blind splits at DN300 (8-fig) vs DN350 (blk_spc)
        Assert.Equal("8-fig", pms.Resolve("J041", "spectacle_blind", 250).ShapeHint);
        Assert.Equal("blk_spc", pms.Resolve("J041", "spectacle_blind", 400).ShapeHint);

        // J041B pipe SGP resolves via MaterialStandards -> JIS-G3452
        var pipeJ041B = pms.Resolve("J041B", "pipe", 100);
        Assert.True(pipeJ041B.Found);
        Assert.Equal("JIS-G3452", pipeJ041B.CatalogStandard);

        // BranchTable T1: DN100x25 -> olet, DN100x80 -> tee
        var brSmall = pms.ResolveBranch("J041", 100, 25);
        Assert.NotNull(brSmall);
        Assert.Equal("olet", brSmall!.Component);

        var brLarge = pms.ResolveBranch("J041", 100, 80);
        Assert.NotNull(brLarge);
        Assert.Equal("tee", brLarge!.Component);
    }

    [Fact]
    public void ComponentSpecResolver_Follows_Precedence_And_Never_Blocks_Unknown_Spec()
    {
        var (catalog, pms, shapes, profile) = LoadFixtureData();

        // 1. PMS drives ASME 300# Flange dimensions for A071
        var a071 = ComponentSpecResolver.Resolve(new ComponentResolveRequest
        {
            ComponentType = "flange",
            PipingSpec = "A071",
            Dn = 100,
        }, pms, catalog, profile, shapes);

        Assert.Equal("pms", a071.ResolutionSource);
        Assert.Equal("ASME-B16.5", a071.CatalogStandard);
        Assert.Equal("300#", a071.Rating);
        Assert.Equal(254.0, a071.Dims["D"]);
        Assert.Empty(a071.Warnings);

        // 2. Explicit/Override beats PMS (e.g. user overrides Rating = 150# on A071)
        var overridden = ComponentSpecResolver.Resolve(new ComponentResolveRequest
        {
            ComponentType = "flange",
            PipingSpec = "A071",
            Dn = 100,
            OverrideRating = "150#",
        }, pms, catalog, profile, shapes);

        Assert.Equal("override", overridden.ResolutionSource);
        Assert.Equal("150#", overridden.Rating);
        Assert.Equal(229.0, overridden.Dims["D"]);

        // 3. Unknown Spec warns but still resolves valid fallback geometry dims (never blocks)
        var unknown = ComponentSpecResolver.Resolve(new ComponentResolveRequest
        {
            ComponentType = "flange",
            PipingSpec = "UNKNOWN-SPEC-999",
            Dn = 100,
        }, pms, catalog, profile, shapes);

        Assert.Equal("profile_fallback", unknown.ResolutionSource);
        Assert.NotEmpty(unknown.Warnings);
        Assert.True(unknown.Od > 0);
        Assert.True(unknown.Dims.TryGetValue("D", out var dVal) && dVal > 0);
    }

    [Fact]
    public void ComponentBlueprint_Builds_LocalOrigin_Geometry_With_Deterministic_BlockKey_Reuse()
    {
        var (catalog, pms, shapes, profile) = LoadFixtureData();

        Assert.True(shapes.Has("sight_glass"));
        Assert.True(shapes.Has("steam_trap"));

        // Two identically-specced 300# WN flanges at totally different world coords/axes share 1 BlockKey
        var s300 = ComponentSpecResolver.Resolve(new ComponentResolveRequest
        {
            ComponentType = "flange",
            PipingSpec = "S3B1", // WN 150#
            OverrideRating = "300#",
            Dn = 100,
        }, pms, catalog, profile, shapes);

        var flg1 = new ComponentItem
        {
            IrId = "f1",
            Type = "flange",
            Subtype = s300.Subtype,
            CatalogStandard = s300.CatalogStandard,
            Rating = s300.Rating,
            Dn = 100,
            Od = s300.Od,
            Length = s300.Length,
            Position = new Point3(1000, 2000, 3000),
            Axis = Vector3.UnitX,
            ShapeId = s300.ShapeId,
        };
        foreach (var kv in s300.Dims) flg1.Dims[kv.Key] = kv.Value;

        var flg2 = new ComponentItem
        {
            IrId = "f2",
            Type = "flange",
            Subtype = s300.Subtype,
            CatalogStandard = s300.CatalogStandard,
            Rating = s300.Rating,
            Dn = 100,
            Od = s300.Od,
            Length = s300.Length,
            Position = new Point3(-5000, 4200, 1500),
            Axis = Vector3.UnitZ,
            ShapeId = s300.ShapeId,
        };
        foreach (var kv in s300.Dims) flg2.Dims[kv.Key] = kv.Value;

        var bp1 = ComponentBlueprintBuilder.Build(flg1, shapes);
        var bp2 = ComponentBlueprintBuilder.Build(flg2, shapes);
        Assert.Equal(bp1.BlockKey, bp2.BlockKey);
        Assert.Equal(new Point3(1000, 2000, 3000), bp1.WorldOrigin);
        Assert.Equal(new Point3(-5000, 4200, 1500), bp2.WorldOrigin);

        // Class 150# vs Class 300# produces distinct BlockKey & flange OD
        var s150 = ComponentSpecResolver.Resolve(new ComponentResolveRequest
        {
            ComponentType = "flange",
            PipingSpec = "S3B1",
            Dn = 100,
        }, pms, catalog, profile, shapes);
        var flg150 = new ComponentItem
        {
            IrId = "f150",
            Type = "flange",
            Subtype = s150.Subtype,
            CatalogStandard = s150.CatalogStandard,
            Rating = s150.Rating,
            Dn = 100,
            Od = s150.Od,
            Length = s150.Length,
            Position = Point3.Origin,
            Axis = Vector3.UnitX,
        };
        foreach (var kv in s150.Dims) flg150.Dims[kv.Key] = kv.Value;
        var bp150 = ComponentBlueprintBuilder.Build(flg150, shapes);
        Assert.NotEqual(bp1.BlockKey, bp150.BlockKey);

        // Operator lever vs gear produces distinct BlockKeys & different primitive counts
        var bfLever = new ComponentItem { Type = "valve_butterfly", Subtype = "wafer", CatalogStandard = "ASME-B16.10", Rating = "JIS10K", Operator = "lever", Dn = 100, Od = 114.3, Length = 52, Axis = Vector3.UnitX };
        var bfGear = new ComponentItem { Type = "valve_butterfly", Subtype = "wafer", CatalogStandard = "ASME-B16.10", Rating = "JIS10K", Operator = "gear", Dn = 100, Od = 114.3, Length = 52, Axis = Vector3.UnitX };
        var bpLever = ComponentBlueprintBuilder.Build(bfLever, shapes);
        var bpGear = ComponentBlueprintBuilder.Build(bfGear, shapes);
        Assert.NotEqual(bpLever.BlockKey, bpGear.BlockKey);
        Assert.NotEqual(bpLever.Primitives.Count, bpGear.Primitives.Count);

        // JSON ShapeRecipe sight_glass builds 4 local primitives around (0,0,0)
        var sgRes = ComponentSpecResolver.Resolve(new ComponentResolveRequest
        {
            ComponentType = "component",
            OverrideShapeId = "sight_glass",
            PipingSpec = "A041",
            Dn = 100,
            OverrideLength = 240,
        }, pms, catalog, profile, shapes);
        var sgItem = new ComponentItem { Type = "component", ShapeId = sgRes.ShapeId, Subtype = sgRes.Subtype, Dn = 100, Od = sgRes.Od, Length = sgRes.Length, Axis = Vector3.UnitX };
        foreach (var kv in sgRes.Dims) sgItem.Dims[kv.Key] = kv.Value;
        var bpSg = ComponentBlueprintBuilder.Build(sgItem, shapes);
        Assert.Equal("sight_glass", sgRes.ShapeId);
        Assert.Equal(4, bpSg.Primitives.Count);

        // Two 90-deg elbows with identical DN/R rotated differently in 3D space share 1 local BlockKey
        var e1 = new ElbowItem { Dn = 100, Od = 114.3, Radius = 152, AngleDeg = 90, CatalogStandard = "ASME-B16.9", Corner = new Point3(1000, 0, 0), TangentA = new Point3(848, 0, 0), TangentB = new Point3(1000, 152, 0), Normal = Vector3.UnitZ };
        var e2 = new ElbowItem { Dn = 100, Od = 114.3, Radius = 152, AngleDeg = 90, CatalogStandard = "ASME-B16.9", Corner = new Point3(3000, 2000, 500), TangentA = new Point3(3000, 2000, 348), TangentB = new Point3(3152, 2000, 500), Normal = -Vector3.UnitY };
        Assert.Equal(ComponentBlueprintBuilder.Build(e1).BlockKey, ComponentBlueprintBuilder.Build(e2).BlockKey);
    }

    [Fact]
    public void BuildPlan_With_Pms_Applies_Specs_And_Emits_NonBlocking_Warnings_For_Unknown_Spec()
    {
        var (catalog, pms, shapes, profile) = LoadFixtureData();

        var model = new PipingModel
        {
            Lines =
            {
                new Line { Id = "L1", Tag = "P-100-A071", Spec = "A071" },
                new Line { Id = "L2", Tag = "P-100-MISSING", Spec = "NO_SUCH_SPEC" },
            },
            Nodes =
            {
                new Node { Id = "n1", Position = new Point3(0, 0, 0), Kind = NodeKind.OpenEnd, Segments = { "s1" } },
                new Node { Id = "n2", Position = new Point3(2000, 0, 0), Kind = NodeKind.OpenEnd, Segments = { "s1" } },
                new Node { Id = "n3", Position = new Point3(0, 1000, 0), Kind = NodeKind.OpenEnd, Segments = { "s2" } },
                new Node { Id = "n4", Position = new Point3(2000, 1000, 0), Kind = NodeKind.OpenEnd, Segments = { "s2" } },
            },
            Segments =
            {
                new Segment { Id = "s1", LineId = "L1", NodeA = "n1", NodeB = "n2", Dn = 100, Od = 114.3, Length = 2000 },
                new Segment { Id = "s2", LineId = "L2", NodeA = "n3", NodeB = "n4", Dn = 100, Od = 114.3, Length = 2000 },
            },
            Components =
            {
                new Component
                {
                    Id = "f-a071",
                    SegmentId = "s1",
                    Type = "flange",
                    Dn = 100,
                    Position = new Point3(500, 0, 0),
                    Axis = Vector3.UnitX,
                },
                new Component
                {
                    Id = "f-missing",
                    SegmentId = "s2",
                    Type = "flange",
                    Dn = 100,
                    Position = new Point3(500, 1000, 0),
                    Axis = Vector3.UnitX,
                }
            }
        };

        var options = new BuildOptions();
        var plan = BuildPlan.FromModel(model, options);
        plan.AddExtras(model, options, library: null, defaultSectionSize: 300, catalog: catalog, standard: null, pms: pms, profile: profile, shapes: shapes);

        var fA071 = Assert.Single(plan.Components, c => c.IrId == "f-a071");
        Assert.Equal("300#", fA071.Rating);
        Assert.Equal(254.0, fA071.Dims["D"]);

        // Unknown spec still builds the flange & emits warning without blocking
        var fMissing = Assert.Single(plan.Components, c => c.IrId == "f-missing");
        Assert.True(fMissing.Dims["D"] > 0);
        Assert.Contains(plan.Warnings, w => w.Contains("NO_SUCH_SPEC"));
    }
}
