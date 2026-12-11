// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Surfaces;

/// <summary>
/// The output-size policy (T25.08.05, FR-RAS-022, FR-RAS-380, FR-RAS-382): requests above <c>MaxRenderPixels</c> or
/// <c>MaxRenderDimension</c> are refused or scaled down before allocation, and the size arithmetic does not overflow.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-022")]
[Requirement("FR-RAS-380")]
[Requirement("FR-RAS-382")]
public sealed class SurfaceSizePolicyTests
{
    private const long ServerPixels = 268_435_456;

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(params (LimitId Limit, LimitAction Action)[] overrides)
    {
        var sink = new CollectingDiagnosticsSink();
        var actions = new Dictionary<LimitId, LimitAction>();
        foreach ((LimitId limit, LimitAction action) in overrides)
        {
            actions[limit] = action;
        }

        ResourceLimits limits = ResourceLimits.Server with { ActionOverrides = actions };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None), sink);
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(pair => pair.Key == name).Value;
    }

    // ---- Within the limits ----

    // Strides are the width x 4 bytes rounded up to a multiple of 64, written out by hand: 7,680 = 120 x 64 and 131,072 = 2,048 x 64.
    [TestMethod]
    [DataRow(1920, 1080, 7_680L, 8_294_400L)]
    [DataRow(1, 1, 64L, 64L)]
    [DataRow(32_768, 8_192, 131_072L, 1_073_741_824L)]
    public void Resolve_WithinBothLimits_ReturnsTheRequestedSizeAndLayout(int width, int height, long stride, long length)
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();

        SurfaceSize size = SurfaceSizePolicy.Resolve(width, height, RasterLimits.Default, budget);

        Assert.AreEqual(width, size.Width);
        Assert.AreEqual(height, size.Height);
        Assert.AreEqual(stride, size.StrideBytes);
        Assert.AreEqual(length, size.LengthBytes);
        Assert.IsFalse(size.IsReduced);
        Assert.AreEqual(0, sink.Count);
    }

    // ---- MaxRenderPixels ----

    [TestMethod]
    public void Resolve_PixelsAboveTheLimitWithFail_ThrowsPs0511NamingMaxRenderPixels()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();

        // 40,000 x 30,000 also exceeds the dimension limit, but the pixel count is judged first.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SurfaceSizePolicy.Resolve(40_000, 30_000, RasterLimits.Default, budget));

        Assert.AreEqual(LimitIds.MaxRenderPixels, exception.LimitId);
        Assert.AreEqual(ServerPixels, exception.ConfiguredValue);
        Assert.AreEqual(1_200_000_000L, exception.ObservedValue);
        Assert.AreEqual("PS0511", exception.Code.Value);
        StringAssert.Contains(exception.Message, "MaxRenderPixels");
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void Resolve_PixelsAboveTheLimitWithClamp_ScalesBothSidesAlikeAndReportsPs2501()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create((LimitIds.MaxRenderPixels, LimitAction.Clamp));

        SurfaceSize size = SurfaceSizePolicy.Resolve(40_000, 30_000, RasterLimits.Default, budget);

        // Factor sqrt(268,435,456 / 1,200,000,000) = 0.472965...; 40,000 x f = 18,918.6 and 30,000 x f = 14,188.96, rounded down.
        Assert.AreEqual(18_918, size.Width);
        Assert.AreEqual(14_188, size.Height);
        Assert.IsTrue(size.IsReduced);
        Assert.IsTrue((long)size.Width * size.Height <= ServerPixels);
        Assert.IsTrue(Math.Abs(((double)size.Width / size.Height) - (4d / 3d)) < 0.0005, "The aspect ratio is kept.");
        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS2501", diagnostic.Code.Value);
        Assert.AreEqual("40000 x 30000", Argument(diagnostic, "requested"));
        Assert.AreEqual("18918 x 14188", Argument(diagnostic, "used"));
        Assert.AreEqual("MaxRenderPixels", Argument(diagnostic, "limit"));
        Assert.AreEqual("268435456", Argument(diagnostic, "configured"));
        StringAssert.Contains(diagnostic.Message, "40000 x 30000");
        StringAssert.Contains(diagnostic.Message, "18918 x 14188");
    }

    [TestMethod]
    public void Resolve_ExactlyTheLimit_IsNotReduced()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create((LimitIds.MaxRenderDimension, LimitAction.Fail));
        var limits = new RasterLimits(MaxRenderPixels: 6_000, MaxRenderDimension: 100);

        SurfaceSize size = SurfaceSizePolicy.Resolve(100, 60, limits, budget);

        Assert.AreEqual(100, size.Width);
        Assert.AreEqual(60, size.Height);
        Assert.AreEqual(0, sink.Count);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => SurfaceSizePolicy.Resolve(100, 61, limits, budget));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => SurfaceSizePolicy.Resolve(101, 1, limits, budget));
    }

    [TestMethod]
    public void Resolve_ASideThatStaysAtOne_LeavesTheOtherAtMostTheLimit()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create((LimitIds.MaxRenderPixels, LimitAction.Clamp));
        var limits = new RasterLimits(MaxRenderPixels: 100, MaxRenderDimension: int.MaxValue);

        // Factor 0.1: the width 1 x 0.1 rounds down to 0 and is raised to 1, so the height is held to the 100 pixels.
        SurfaceSize size = SurfaceSizePolicy.Resolve(1, 10_000, limits, budget);

        Assert.AreEqual(1, size.Width);
        Assert.AreEqual(100, size.Height);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("1 x 100", Argument(sink.Diagnostics[0], "used"));
    }

    // ---- MaxRenderDimension ----

    [TestMethod]
    public void Resolve_OneSideAboveTheDimensionLimit_IsScaledToTheLimitWithPs2501()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();

        // 1 x 40,000 is 40,000 pixels, far below MaxRenderPixels; MaxRenderDimension has the Clamp action by default.
        SurfaceSize size = SurfaceSizePolicy.Resolve(1, 40_000, RasterLimits.Default, budget);

        Assert.AreEqual(1, size.Width, "A side is never below 1.");
        Assert.AreEqual(32_768, size.Height);
        Assert.IsTrue(size.IsReduced);
        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS2501", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("1 x 40000", Argument(diagnostic, "requested"));
        Assert.AreEqual("1 x 32768", Argument(diagnostic, "used"));
        Assert.AreEqual("MaxRenderDimension", Argument(diagnostic, "limit"));
        Assert.AreEqual("32768", Argument(diagnostic, "configured"));
    }

    [TestMethod]
    public void Resolve_TheLongSideIsScaledExactlyAndTheOtherRoundedDown()
    {
        (ResourceBudget budget, _) = Create();

        // 30,000 x 32,768 / 40,000 = 24,576 exactly; 100 x 32,768 / 100,000 = 32.768 rounds down to 32.
        SurfaceSize wide = SurfaceSizePolicy.Resolve(40_000, 30_000, RasterLimits.Default with { MaxRenderPixels = long.MaxValue }, budget);
        SurfaceSize thin = SurfaceSizePolicy.Resolve(100_000, 100, RasterLimits.Default, budget);

        Assert.AreEqual(32_768, wide.Width);
        Assert.AreEqual(24_576, wide.Height);
        Assert.AreEqual(32_768, thin.Width);
        Assert.AreEqual(32, thin.Height);
    }

    [TestMethod]
    public void Resolve_DimensionAboveTheLimitWithFail_ThrowsPs0511NamingMaxRenderDimension()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create((LimitIds.MaxRenderDimension, LimitAction.Fail));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SurfaceSizePolicy.Resolve(40_000, 1, RasterLimits.Default, budget));

        Assert.AreEqual(LimitIds.MaxRenderDimension, exception.LimitId);
        Assert.AreEqual(32_768L, exception.ConfiguredValue);
        Assert.AreEqual(40_000L, exception.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void Resolve_BothLimitsClamp_UsesTheSmallerResultAndNamesItsLimit()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create((LimitIds.MaxRenderPixels, LimitAction.Clamp));

        // The pixel limit of 1,000,000,000 alone gives 36,514 x 27,386; the dimension limit gives 32,768 x 24,576, which is smaller.
        SurfaceSize dimensionWins = SurfaceSizePolicy.Resolve(40_000, 30_000, RasterLimits.Default with { MaxRenderPixels = 1_000_000_000 }, budget);

        Assert.AreEqual(32_768, dimensionWins.Width);
        Assert.AreEqual(24_576, dimensionWins.Height);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("MaxRenderDimension", Argument(sink.Diagnostics[0], "limit"));

        // With the default pixel limit the pixel result (18,918 x 14,188) is the smaller one.
        SurfaceSize pixelsWin = SurfaceSizePolicy.Resolve(40_000, 30_000, RasterLimits.Default, budget);

        Assert.AreEqual(18_918, pixelsWin.Width);
        Assert.AreEqual(14_188, pixelsWin.Height);
        Assert.AreEqual("MaxRenderPixels", Argument(sink.Diagnostics[1], "limit"));
    }

    // ---- Overflow and degenerate limits ----

    [TestMethod]
    public void Resolve_IntMaxValueSides_DoNotOverflow()
    {
        (ResourceBudget failing, CollectingDiagnosticsSink sink) = Create();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SurfaceSizePolicy.Resolve(int.MaxValue, int.MaxValue, RasterLimits.Default, failing));

        // 2,147,483,647 squared is 4,611,686,014,132,420,609, which still fits a long.
        Assert.AreEqual(4_611_686_014_132_420_609L, exception.ObservedValue);
        Assert.AreEqual(1, sink.Count);

        (ResourceBudget clamping, CollectingDiagnosticsSink clampSink) = Create((LimitIds.MaxRenderPixels, LimitAction.Clamp));
        SurfaceSize size = SurfaceSizePolicy.Resolve(int.MaxValue, int.MaxValue, RasterLimits.Default, clamping);

        // The factor is 16,384 / 2,147,483,647, so each side becomes 16,384 and the product is exactly 2^28 pixels.
        Assert.AreEqual(16_384, size.Width);
        Assert.AreEqual(16_384, size.Height);
        Assert.AreEqual(65_536L, size.StrideBytes);
        Assert.AreEqual(1_073_741_824L, size.LengthBytes);
        Assert.AreEqual(1, clampSink.Count);
    }

    [TestMethod]
    public void Resolve_LongMaxValueSides_SaturateInTheReport()
    {
        (ResourceBudget failing, _) = Create();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SurfaceSizePolicy.Resolve(long.MaxValue, long.MaxValue, RasterLimits.Default, failing));

        Assert.AreEqual(long.MaxValue, exception.ObservedValue);

        (ResourceBudget clamping, _) = Create((LimitIds.MaxRenderPixels, LimitAction.Clamp));
        SurfaceSize size = SurfaceSizePolicy.Resolve(long.MaxValue, long.MaxValue, RasterLimits.Default, clamping);

        Assert.AreEqual(16_384, size.Width);
        Assert.AreEqual(16_384, size.Height);
    }

    [TestMethod]
    public void Resolve_ALimitBelowOne_FailsEvenWithClamp()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(
            (LimitIds.MaxRenderPixels, LimitAction.Clamp),
            (LimitIds.MaxRenderDimension, LimitAction.Clamp));

        ResourceLimitExceededException pixels = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SurfaceSizePolicy.Resolve(10, 10, new RasterLimits(MaxRenderPixels: 0), budget));
        ResourceLimitExceededException dimension = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SurfaceSizePolicy.Resolve(10, 10, new RasterLimits(MaxRenderDimension: 0), budget));

        Assert.AreEqual(LimitIds.MaxRenderPixels, pixels.LimitId);
        Assert.AreEqual(LimitIds.MaxRenderDimension, dimension.LimitId);
        Assert.AreEqual(2, sink.Count);
    }

    [TestMethod]
    public void Resolve_InvalidArguments_Throw()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SurfaceSizePolicy.Resolve(0, 1, RasterLimits.Default, budget));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SurfaceSizePolicy.Resolve(1, -5, RasterLimits.Default, budget));
        Assert.ThrowsExactly<ArgumentNullException>(() => SurfaceSizePolicy.Resolve(1, 1, null!, budget));
        Assert.ThrowsExactly<ArgumentNullException>(() => SurfaceSizePolicy.Resolve(1, 1, RasterLimits.Default, null!));
    }
}
