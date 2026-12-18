// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The solid paint source and the shader factory (T25.03.01, FR-RAS-130, spec 25 section 4.7): the straight-alpha colour is quantized
/// and premultiplied once with div255, an opaque colour takes the fill fast path of the compositor and a transparent one changes
/// nothing. The expected bytes are worked out by hand from round(c × 255) with ties away from zero and round(a × b ÷ 255).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-130")]
public sealed class SolidShaderTests
{
    private static SpanSource Source(ColorF color)
    {
        Assert.IsTrue(ShaderFactory.TryCreate(new SolidPaint(color), Matrix3x2.Identity, out SpanSource source));
        return source;
    }

    [TestMethod]
    public void AHalfTransparentRed_IsPremultipliedWithTheTieAwayFromZeroAlpha()
    {
        // 0.5 × 255 = 127.5 rounds away from zero to 128; red 255 × 128 ÷ 255 = 128 exactly.
        SpanSource source = Source(new ColorF(1f, 0f, 0f, 0.5f));

        Assert.IsTrue(source.IsConstant);
        Assert.AreEqual(128, source.Red);
        Assert.AreEqual(0, source.Green);
        Assert.AreEqual(0, source.Blue);
        Assert.AreEqual(128, source.Alpha);
    }

    [TestMethod]
    public void AnInBetweenColorWithHalfAlpha_RoundsEachChannelOnceAfterQuantizing()
    {
        // Channels 51, 102, 153 and alpha 128: 51 × 128 ÷ 255 = 25.6 -> 26, 102 × 128 ÷ 255 = 51.2 -> 51, 153 × 128 ÷ 255 = 76.8 -> 77.
        SpanSource source = Source(new ColorF(0.2f, 0.4f, 0.6f, 0.5f));

        Assert.AreEqual(26, source.Red);
        Assert.AreEqual(51, source.Green);
        Assert.AreEqual(77, source.Blue);
        Assert.AreEqual(128, source.Alpha);
    }

    [TestMethod]
    public void AnOpaqueColor_IsUnchangedByThePremultiplication()
    {
        SpanSource source = Source(new ColorF(0.2f, 0.4f, 0.6f, 1f));

        Assert.AreEqual(51, source.Red);
        Assert.AreEqual(102, source.Green);
        Assert.AreEqual(153, source.Blue);
        Assert.AreEqual(255, source.Alpha);
    }

    [TestMethod]
    public void NoChannelOfAnyColorExceedsItsAlpha()
    {
        for (int a = 0; a <= 255; a += 5)
        {
            SpanSource source = Source(new ColorF(1f, 1f, 1f, a / 255f));

            Assert.AreEqual(a, source.Alpha);
            Assert.AreEqual(a, source.Red);
            Assert.IsTrue(source.Green <= source.Alpha && source.Blue <= source.Alpha);
        }
    }

    [TestMethod]
    public void AFullyTransparentColor_IsASourceThatTheCompositorSkips()
    {
        SpanSource source = Source(new ColorF(1f, 0.5f, 0.25f, 0f));

        Assert.IsTrue(source.IsTransparent);
        Assert.AreEqual(0, source.Red);
        Assert.AreEqual(0, source.Alpha);
    }

    [TestMethod]
    public void AnOpaqueColor_TakesTheFillFastPathAndAHalfTransparentOneBlends()
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface surface = pool.Rent(8, 1);
        var compositor = new SpanCompositor(RasterSimd.Select(0));

        compositor.CompositeRun(surface, 0, 0, 8, 255, Source(new ColorF(0f, 1f, 0f, 1f)));

        Assert.AreEqual(1, compositor.FillRuns);
        Assert.AreEqual(0, compositor.BlendRuns);
        Span<byte> row = surface.GetRow(0);
        for (int x = 0; x < 8; x++)
        {
            Assert.AreEqual(0, row[4 * x]);
            Assert.AreEqual(255, row[(4 * x) + 1]);
            Assert.AreEqual(0, row[(4 * x) + 2]);
            Assert.AreEqual(255, row[(4 * x) + 3]);
        }

        // Half-transparent red over opaque green: d = s + div255(d × (255 − 128)); red 128, green round(255 × 127 ÷ 255) = 127.
        compositor.ResetCounters();
        compositor.CompositeRun(surface, 0, 0, 8, 255, Source(new ColorF(1f, 0f, 0f, 0.5f)));

        Assert.AreEqual(0, compositor.FillRuns);
        Assert.AreEqual(1, compositor.BlendRuns);
        row = surface.GetRow(0);
        Assert.AreEqual(128, row[0]);
        Assert.AreEqual(127, row[1]);
        Assert.AreEqual(0, row[2]);
        Assert.AreEqual(255, row[3]);
    }

    [TestMethod]
    public void ASolidPaint_IsNeverDroppedByASingularTransform()
    {
        // A solid paint has no geometry; the command that uses it is dropped by the display list, not by the shader factory.
        Assert.IsTrue(ShaderFactory.TryCreate(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)), new Matrix3x2(0f, 0f, 0f, 1f, 0f, 0f), out SpanSource source));
        Assert.AreEqual(255, source.Alpha);
    }
}
