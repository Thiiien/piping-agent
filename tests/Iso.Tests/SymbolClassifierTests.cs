using System.Collections.Generic;
using System.Threading.Tasks;
using PipingAgent.Core.Geometry;
using PipingAgent.Core.Source;
using PipingAgent.Iso;
using Xunit;

namespace Iso.Tests;

public class SymbolClassifierTests
{
    [Fact]
    public void Classify_Trapezoid_RecognizesAsConcentricReducer()
    {
        // Giả lập 4 nét hình thang giống bản vẽ 0.5_T-AIR-001-S3H3-N_SH1-Model.pdf
        // Trục ống North (150 độ), đáy song song hướng East (30 độ)
        var lines = new List<SourceEntity>
        {
            // Đáy lớn: length ~ 17.34 mm
            new SourceEntity { Kind = SourceKind.Line, Points = new List<Point3> { new Point3(340.68, 421.92, 0), new Point3(355.68, 430.62, 0) }, LineWidth = 2.0 },
            // Đáy nhỏ: length ~ 4.30 mm
            new SourceEntity { Kind = SourceKind.Line, Points = new List<Point3> { new Point3(323.76, 438.18, 0), new Point3(327.48, 440.34, 0) }, LineWidth = 2.0 },
            // 2 cạnh bên hội tụ
            new SourceEntity { Kind = SourceKind.Line, Points = new List<Point3> { new Point3(340.68, 421.92, 0), new Point3(323.76, 438.18, 0) }, LineWidth = 2.0 },
            new SourceEntity { Kind = SourceKind.Line, Points = new List<Point3> { new Point3(327.48, 440.34, 0), new Point3(355.68, 430.62, 0) }, LineWidth = 2.0 },
        };

        var classifier = new GeometricSymbolClassifier();
        var ctx = new SymbolContext
        {
            A = new Point2(348.18, 426.24), // Đáy lớn ở gần A
            B = new Point2(325.62, 439.26), // Đáy nhỏ ở gần B
            Axis = IsoAxis.North,
            Dn = 15,
            Lines = lines
        };

        var result = classifier.Classify(ctx);

        Assert.Equal("reducer", result.ComponentType);
        Assert.Equal("concentric", result.Subtype);
        Assert.Equal("A_to_B", result.TaperDirection);
        Assert.Equal(15, result.DnLarge);
        Assert.Equal(10, result.DnSmall);
    }

    [Fact]
    public void Classify_BowtieLines_DefaultsToValve()
    {
        // 2 nét ngang bằng nhau
        var lines = new List<SourceEntity>
        {
            new SourceEntity { Kind = SourceKind.Line, Points = new List<Point3> { new Point3(10, 0, 0), new Point3(10, 20, 0) }, LineWidth = 2.0 },
            new SourceEntity { Kind = SourceKind.Line, Points = new List<Point3> { new Point3(30, 0, 0), new Point3(30, 20, 0) }, LineWidth = 2.0 },
        };

        var classifier = new GeometricSymbolClassifier();
        var ctx = new SymbolContext
        {
            A = new Point2(0, 10),
            B = new Point2(40, 10),
            Axis = IsoAxis.East,
            Dn = 50,
            Lines = lines
        };

        var result = classifier.Classify(ctx);
        Assert.Equal("valve", result.ComponentType);
        Assert.Equal("flanged", result.Subtype);
    }

    [Fact]
    public async Task HybridClassifier_UsesAgentWhenProvided_FallsBackWhenFails()
    {
        var geometric = new GeometricSymbolClassifier();

        // 1. Khi Agent thành công
        var hybridAgent = new HybridSymbolClassifier(geometric, (ctx, ct) => Task.FromResult<SymbolClassificationResult?>(new SymbolClassificationResult
        {
            ComponentType = "filter",
            Subtype = "y_strainer",
            Description = "Y-STRAINER",
            Confidence = 0.99
        }));

        var resAgent = await hybridAgent.ClassifyAsync(new SymbolContext());
        Assert.Equal("filter", resAgent.ComponentType);
        Assert.Equal("agent", resAgent.Source);

        // 2. Khi Agent ném exception / timeout -> fallback geometric
        var hybridFallback = new HybridSymbolClassifier(geometric, (ctx, ct) => throw new System.TimeoutException("Agent timeout"));
        var resFallback = await hybridFallback.ClassifyAsync(new SymbolContext { Dn = 25 });
        Assert.Equal("valve", resFallback.ComponentType);
        Assert.Equal("geometric", resFallback.Source);
    }
}
