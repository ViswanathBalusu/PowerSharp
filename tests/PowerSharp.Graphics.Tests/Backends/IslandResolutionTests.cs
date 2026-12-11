// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

// FR-DLS-075: island resolution defaults to 300 DPI, honours the backend's choice and is lowered until the grid-aligned island fits
// the pixel-buffer limit, with warning PS0301 naming the requested and the chosen resolution.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-075")]
public sealed class IslandResolutionTests
{
    private const long DefaultLimit = 67_108_864;

    // 56 inches, the largest page that PowerPoint allows.
    private const float FiftySixInches = 56f * 72f;

    private static (DiagnosticsReporter Reporter, CollectingDiagnosticsSink Sink) NewReporter(DiagnosticsOptions? options = null)
    {
        var sink = new CollectingDiagnosticsSink();
        return (((options ?? DiagnosticsOptions.Default) with { Sink = sink }).CreateReporter(), sink);
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            if (argument.Key == name)
            {
                return argument.Value;
            }
        }

        throw new AssertFailedException("The diagnostic has no argument '" + name + "'.");
    }

    // An independent count of the grid-aligned pixels at a resolution, in double arithmetic.
    private static double GridPixels(RectangleF bounds, double dpi)
    {
        double width = Math.Ceiling(bounds.Right * dpi / 72.0) - Math.Floor(bounds.Left * dpi / 72.0);
        double height = Math.Ceiling(bounds.Bottom * dpi / 72.0) - Math.Floor(bounds.Top * dpi / 72.0);
        return width * height;
    }

    // ------------------------------------------------------------------ default and override

    [TestMethod]
    public void Choose_DefaultsTo300Dpi()
    {
        var resolution = IslandResolution.Choose(new RectangleF(0f, 0f, 72f, 36f), null, DefaultLimit);

        Assert.AreEqual(300f, resolution.Dpi);
        Assert.AreEqual(300f, resolution.RequestedDpi);
        Assert.AreEqual(new Size2I(300, 150), resolution.PixelSize);
        Assert.AreEqual(45_000L, resolution.PixelCount);
        Assert.IsFalse(resolution.IsReduced);
    }

    [TestMethod]
    public void Choose_TheDefaultIsTheDpiOfThePlannerOptions()
    {
        Assert.AreEqual(PlannerOptions.DefaultIslandDpi, IslandResolution.Choose(new RectangleF(0f, 0f, 10f, 10f), PlannerOptions.Default.IslandDpi, DefaultLimit).Dpi);
        Assert.AreEqual(150f, IslandResolution.Choose(new RectangleF(0f, 0f, 10f, 10f), new PlannerOptions { IslandDpi = 150f }.IslandDpi, DefaultLimit).Dpi);
    }

    [TestMethod]
    public void Choose_HonoursTheBackendOverrideWhenTheIslandFits()
    {
        var lower = IslandResolution.Choose(new RectangleF(0f, 0f, 72f, 36f), 150f, DefaultLimit);
        var higher = IslandResolution.Choose(new RectangleF(0f, 0f, 72f, 36f), 600f, DefaultLimit);

        Assert.AreEqual(150f, lower.Dpi);
        Assert.AreEqual(new Size2I(150, 75), lower.PixelSize);
        Assert.IsFalse(lower.IsReduced);
        Assert.AreEqual(600f, higher.Dpi);
        Assert.AreEqual(new Size2I(600, 300), higher.PixelSize);
    }

    [TestMethod]
    public void Choose_CountsTheGridAlignedPixelsNotTheArea()
    {
        // Left 10.1 pt is device pixel 42.08 at 300 DPI and snaps down to 42; the right edge 60.1 pt is 250.42 and snaps up to 251.
        var bounds = new RectangleF(10.1f, 20.3f, 50f, 50f);

        var resolution = IslandResolution.Choose(bounds, 300f, DefaultLimit);

        Assert.AreEqual(209, resolution.PixelSize.Width);
        Assert.AreEqual(209, resolution.PixelSize.Height);
        Assert.AreEqual(GridPixels(bounds, 300.0), resolution.PixelCount);
    }

    [TestMethod]
    public void Choose_AnIslandThatHasExactlyTheLimitIsNotReduced()
    {
        // 8192 x 8192 pixels at 72 DPI on a 8192 pt square from the origin.
        var bounds = new RectangleF(0f, 0f, 8192f, 8192f);
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        var resolution = IslandResolution.Choose(bounds, 72f, DefaultLimit, reporter, 0);

        Assert.AreEqual(DefaultLimit, resolution.PixelCount);
        Assert.IsFalse(resolution.IsReduced);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Choose_EmptyBoundsGiveAnEmptySizeAndNoReduction()
    {
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        var resolution = IslandResolution.Choose(new RectangleF(5f, 5f, 0f, 10f), 200f, 16, reporter, 3);

        Assert.AreEqual(200f, resolution.Dpi);
        Assert.AreEqual(default, resolution.PixelSize);
        Assert.AreEqual(0L, resolution.PixelCount);
        Assert.IsFalse(resolution.IsReduced);
        Assert.AreEqual(0, sink.Count);
    }

    // ------------------------------------------------------------------ reduction

    [TestMethod]
    public void Choose_A56InchIslandIsReducedToTheLimitAndReportsPS0301()
    {
        var bounds = new RectangleF(0f, 0f, FiftySixInches, FiftySixInches);
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        var resolution = IslandResolution.Choose(bounds, null, DefaultLimit, reporter, 7);

        // 300 DPI would be 16,800 x 16,800 = 282 Mi pixels; the limit allows 8,192 x 8,192, which is 146.28 DPI.
        Assert.IsTrue(resolution.IsReduced);
        Assert.AreEqual(300f, resolution.RequestedDpi);
        Assert.AreEqual(146.28f, resolution.Dpi, 0.1f);
        Assert.IsLessThanOrEqualTo(DefaultLimit, resolution.PixelCount);
        Assert.IsGreaterThan(DefaultLimit * 99 / 100, resolution.PixelCount, "The resolution is the highest that fits, not a coarser one.");

        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS0301", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(7, diagnostic.Location?.PageIndex);
        Assert.AreEqual("300", Argument(diagnostic, "requestedDpi"));
        Assert.AreEqual(MessageText.Invariant(resolution.Dpi), Argument(diagnostic, "dpi"));
        Assert.AreEqual("67108864", Argument(diagnostic, "pixelLimit"));
        Assert.AreEqual(MessageText.Invariant(resolution.PixelSize.Width), Argument(diagnostic, "pixelWidth"));
        Assert.AreEqual(MessageText.Invariant(resolution.PixelSize.Height), Argument(diagnostic, "pixelHeight"));
        Assert.AreEqual("0, 0, 4032, 4032", Argument(diagnostic, "bounds"));
    }

    [TestMethod]
    public void Choose_TheReducedResolutionIsTheHighestOneWithinAHundredthOfADpi()
    {
        var bounds = new RectangleF(0f, 0f, FiftySixInches, FiftySixInches);

        var resolution = IslandResolution.Choose(bounds, 300f, DefaultLimit);

        Assert.IsLessThanOrEqualTo((double)DefaultLimit, GridPixels(bounds, resolution.Dpi));
        Assert.IsGreaterThan((double)DefaultLimit, GridPixels(bounds, resolution.Dpi + 0.03));
    }

    [TestMethod]
    public void Choose_TheReductionIsUniformSoTheAspectRatioStays()
    {
        var bounds = new RectangleF(0f, 0f, 4000f, 1000f);

        var resolution = IslandResolution.Choose(bounds, 300f, DefaultLimit);

        Assert.IsTrue(resolution.IsReduced);
        double ratio = (double)resolution.PixelSize.Width / resolution.PixelSize.Height;
        Assert.AreEqual(4.0, ratio, 0.01);
    }

    [TestMethod]
    public void Choose_AnOffsetIslandIsReducedByItsGridAlignedSize()
    {
        // The bounds straddle the grid, so the snapped island has more pixels than the area: it must still fit.
        var bounds = new RectangleF(1234.567f, 987.654f, 3000.333f, 2999.777f);

        var resolution = IslandResolution.Choose(bounds, 300f, DefaultLimit);

        Assert.IsTrue(resolution.IsReduced);
        Assert.IsLessThanOrEqualTo((double)DefaultLimit, GridPixels(bounds, resolution.Dpi));
        Assert.AreEqual(GridPixels(bounds, resolution.Dpi), (double)resolution.PixelCount);
    }

    [TestMethod]
    public void Choose_ALowerRequestedDpiThatFitsIsNotRaised()
    {
        var bounds = new RectangleF(0f, 0f, FiftySixInches, FiftySixInches);

        var resolution = IslandResolution.Choose(bounds, 100f, DefaultLimit);

        Assert.AreEqual(100f, resolution.Dpi);
        Assert.IsFalse(resolution.IsReduced);
    }

    [TestMethod]
    public void Choose_ASmallerLimitLowersTheResolutionFurther()
    {
        var bounds = new RectangleF(0f, 0f, 720f, 720f);

        var full = IslandResolution.Choose(bounds, 300f, DefaultLimit);
        var small = IslandResolution.Choose(bounds, 300f, 1_000_000);
        var tiny = IslandResolution.Choose(bounds, 300f, 1000);

        Assert.IsFalse(full.IsReduced);
        Assert.IsTrue(small.IsReduced);
        Assert.AreEqual(100f, small.Dpi, 0.5f);
        Assert.IsLessThanOrEqualTo(1_000_000L, small.PixelCount);
        Assert.IsTrue(tiny.IsReduced);
        Assert.IsLessThan(small.Dpi, tiny.Dpi);
        Assert.IsLessThanOrEqualTo(1000L, tiny.PixelCount);
    }

    [TestMethod]
    public void Choose_TheSmallestLimitStillFindsAResolution()
    {
        var bounds = new RectangleF(0.5f, 0.5f, 4032f, 4032f);

        var resolution = IslandResolution.Choose(bounds, 300f, IslandResolution.MinimumPixelLimit);

        Assert.IsTrue(resolution.IsReduced);
        Assert.IsGreaterThan(0f, resolution.Dpi);
        Assert.IsLessThanOrEqualTo(IslandResolution.MinimumPixelLimit, resolution.PixelCount);
    }

    [TestMethod]
    public void Choose_ExtremeBoundsStayWithinTheLimitAndTheIntegerRange()
    {
        RectangleF[] boundsCases =
        [
            new RectangleF(0f, 0f, 1e7f, 1e7f),
            new RectangleF(-5e6f, -5e6f, 1e7f, 3f),
            new RectangleF(0f, 0f, 3e9f, 0.25f),
            new RectangleF(1e6f, 1e6f, 0.001f, 0.001f),
        ];

        foreach (RectangleF bounds in boundsCases)
        {
            var resolution = IslandResolution.Choose(bounds, 300f, DefaultLimit);

            Assert.IsGreaterThan(0f, resolution.Dpi, bounds.ToString());
            Assert.IsLessThanOrEqualTo(300f, resolution.Dpi, bounds.ToString());
            Assert.IsLessThanOrEqualTo(DefaultLimit, resolution.PixelCount, bounds.ToString());
            Assert.IsGreaterThan(0, resolution.PixelSize.Width, bounds.ToString());
            Assert.IsGreaterThan(0, resolution.PixelSize.Height, bounds.ToString());
        }
    }

    [TestMethod]
    public void Choose_EveryCombinationOfSizeLimitAndDpiFitsAndNeverRaises()
    {
        float[] sizes = [1f, 37.3f, 288f, 960f, 2000.5f, 4032f];
        float[] offsets = [0f, 0.3f, 100.77f, -250.4f];
        long[] limits = [16L, 1000L, 100_000L, 4_194_304L, DefaultLimit];
        float[] dpis = [72f, 96f, 300f, 600f];

        foreach (float width in sizes)
        {
            foreach (float height in sizes)
            {
                foreach (float offset in offsets)
                {
                    var bounds = new RectangleF(offset, offset * 0.7f, width, height);
                    foreach (long limit in limits)
                    {
                        foreach (float dpi in dpis)
                        {
                            var resolution = IslandResolution.Choose(bounds, dpi, limit);

                            string context = $"{bounds} limit {limit} dpi {dpi}";
                            Assert.IsLessThanOrEqualTo(dpi, resolution.Dpi, context);
                            Assert.IsGreaterThan(0f, resolution.Dpi, context);
                            Assert.IsLessThanOrEqualTo(limit, resolution.PixelCount, context);
                            Assert.AreEqual(GridPixels(bounds, resolution.Dpi), (double)resolution.PixelCount, context);
                            Assert.AreEqual(resolution.Dpi < dpi, resolution.IsReduced, context);
                        }
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ diagnostics

    [TestMethod]
    public void Choose_AnIslandThatFitsReportsNothing()
    {
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        _ = IslandResolution.Choose(new RectangleF(0f, 0f, 720f, 540f), 300f, DefaultLimit, reporter, 0);

        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Choose_WithoutAReporterStillReduces()
    {
        var resolution = IslandResolution.Choose(new RectangleF(0f, 0f, FiftySixInches, FiftySixInches), 300f, DefaultLimit);

        Assert.IsTrue(resolution.IsReduced);
    }

    [TestMethod]
    public void Choose_TwoReducedIslandsAreTwoDiagnostics()
    {
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();
        var left = new RectangleF(0f, 0f, FiftySixInches, FiftySixInches);
        var right = new RectangleF(100f, 0f, FiftySixInches, FiftySixInches);

        _ = IslandResolution.Choose(left, 300f, DefaultLimit, reporter, 0);
        _ = IslandResolution.Choose(right, 300f, DefaultLimit, reporter, 0);
        _ = IslandResolution.Choose(left, 300f, DefaultLimit, reporter, 0);

        // The same island on the same page is one problem; a different island is another.
        Assert.AreEqual(2, sink.Count);
    }

    [TestMethod]
    public void Choose_TheLocationIsEmptyWhenThePageIsUnknown()
    {
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        _ = IslandResolution.Choose(new RectangleF(0f, 0f, FiftySixInches, FiftySixInches), 300f, DefaultLimit, reporter);

        Assert.AreEqual(1, sink.Count);
        Assert.IsNull(sink.Diagnostics[0].Location?.PageIndex);
    }

    [TestMethod]
    public void Choose_ASuppressedCodeIsNotDeliveredButTheResolutionIsReduced()
    {
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter(DiagnosticsOptions.Default with { Suppressed = new HashSet<DiagnosticCode> { DiagnosticCode.Parse("PS0301") } });

        var resolution = IslandResolution.Choose(new RectangleF(0f, 0f, FiftySixInches, FiftySixInches), 300f, DefaultLimit, reporter, 0);

        Assert.IsTrue(resolution.IsReduced);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Choose_AStrictReporterAbortsAtTheReduction()
    {
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter(DiagnosticsOptions.Strict);

        DiagnosticAbortedException exception = Assert.ThrowsExactly<DiagnosticAbortedException>(
            () => IslandResolution.Choose(new RectangleF(0f, 0f, FiftySixInches, FiftySixInches), 300f, DefaultLimit, reporter, 0));

        Assert.AreEqual("PS0301", exception.Diagnostic.Code.Value);
        Assert.AreEqual("PS0301", sink.Diagnostics[0].Code.Value);
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void Choose_RejectsBoundsThatAreNotFinite()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolution.Choose(new RectangleF(float.NaN, 0f, 1f, 1f), 300f, DefaultLimit));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolution.Choose(new RectangleF(0f, 0f, float.PositiveInfinity, 1f), 300f, DefaultLimit));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-300f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void Choose_RejectsAResolutionThatIsNotFiniteAndPositive(float dpi)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolution.Choose(new RectangleF(0f, 0f, 1f, 1f), dpi, DefaultLimit));
    }

    [TestMethod]
    [DataRow(15L)]
    [DataRow(0L)]
    [DataRow(-1L)]
    public void Choose_RejectsAPixelLimitBelowTheMinimum(long limit)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandResolution.Choose(new RectangleF(0f, 0f, 1f, 1f), 300f, limit));
    }

    [TestMethod]
    public void Value_ComparesByComponents()
    {
        var a = new IslandResolution(150f, 300f, new Size2I(10, 20));
        var b = new IslandResolution(150f, 300f, new Size2I(10, 20));

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, b with { Dpi = 151f });
        Assert.IsTrue(a.IsReduced);
        Assert.IsFalse(default(IslandResolution).IsReduced);
    }
}
