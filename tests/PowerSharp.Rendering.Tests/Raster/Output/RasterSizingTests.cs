// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-280")]
[Requirement("FR-RAS-281")]
[Requirement("FR-RAS-284")]
public sealed class RasterSizingTests
{
    private static RasterSize Resolve(float w, float h, RasterOptions options, RasterLimits? limits = null)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        return RasterSizing.Resolve(new SizeF(w, h), options, limits ?? RasterLimits.Default, budget);
    }

    [TestMethod]
    [DataRow(960, 540, 0, 0, 0f, 96f, 0, true, 1280, 720)]
    [DataRow(540, 960, 0, 0, 0f, 96f, 0, true, 720, 1280)]
    [DataRow(960, 540, 0, 0, 0f, 144f, 0, true, 1920, 1080)]
    [DataRow(960, 540, 0, 0, 2f, 300f, 0, true, 1920, 1080)]
    [DataRow(540, 960, 0, 0, 0.5f, 96f, 0, true, 270, 480)]
    [DataRow(960, 540, 800, 0, 2f, 96f, 0, true, 800, 450)]
    [DataRow(540, 960, 800, 0, 0f, 96f, 0, true, 800, 1422)]
    [DataRow(960, 540, 0, 300, 2f, 96f, 0, true, 533, 300)]
    [DataRow(540, 960, 0, 300, 0f, 96f, 0, true, 169, 300)]
    [DataRow(960, 540, 1000, 1000, 2f, 96f, 0, true, 1000, 563)]
    [DataRow(540, 960, 1000, 1000, 0f, 96f, 0, true, 563, 1000)]
    [DataRow(960, 540, 1000, 1000, 0f, 96f, 0, false, 1000, 1000)]
    [DataRow(960, 540, 0, 0, 0f, 96f, 640, true, 640, 360)]
    [DataRow(540, 960, 1080, 0, 0f, 96f, 960, true, 540, 960)]
    [DataRow(960, 540, 2000, 500, 0f, 96f, 1000, false, 1000, 250)]
    [DataRow(960, 540, 0, 0, 0f, 96f, 4000, true, 1280, 720)]
    public void Precedence(int pageW, int pageH, int width, int height, float scale, float dpi, int maxEdge, bool preserve, int expectedW, int expectedH)
    {
        var options = new RasterOptions
        {
            Width = width == 0 ? null : width,
            Height = height == 0 ? null : height,
            Scale = scale == 0f ? null : scale,
            Dpi = dpi,
            MaxLongEdge = maxEdge == 0 ? null : maxEdge,
            PreserveAspectRatio = preserve,
        };

        RasterSize size = Resolve(pageW, pageH, options);

        Assert.AreEqual(expectedW, size.Width);
        Assert.AreEqual(expectedH, size.Height);

        // The page corner maps exactly onto the last pixel edge.
        Assert.AreEqual(expectedW, size.ScaleX * pageW, 1e-9);
        Assert.AreEqual(expectedH, size.ScaleY * pageH, 1e-9);
        var corner = Vector2.Transform(new Vector2(pageW, pageH), size.DeviceTransform);
        Assert.AreEqual(expectedW, corner.X, 1e-3);
        Assert.AreEqual(expectedH, corner.Y, 1e-3);
    }

    [TestMethod]
    public void AHalfRoundsUp_AndTheSmallestSideIsOnePixel()
    {
        Assert.AreEqual(3, Resolve(5f, 5f, new RasterOptions { Scale = 0.5f }).Width);
        Assert.AreEqual(1, Resolve(960f, 1f, new RasterOptions { Scale = 0.1f }).Height);
    }

    [TestMethod]
    public void TheEffectiveDpiFollowsThePixels_AndStretchedOutputsCarryTwo()
    {
        RasterSize plain = Resolve(960f, 540f, new RasterOptions { Width = 1920 });
        RasterSize stretched = Resolve(960f, 540f, new RasterOptions { Width = 960, Height = 1080, PreserveAspectRatio = false });

        Assert.AreEqual(144f, plain.Dpi);
        Assert.AreEqual(144f, plain.DpiY);
        Assert.AreEqual(72f, stretched.Dpi);
        Assert.AreEqual(72f, stretched.DpiX);
        Assert.AreEqual(144f, stretched.DpiY);
    }

    [TestMethod]
    public void TheSurfaceSizePolicyApplies()
    {
        RasterLimits limits = RasterLimits.Default with { MaxRenderDimension = 100 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Resolve(960f, 540f, new RasterOptions { Width = 1_000_000 }, RasterLimits.Default with { MaxRenderPixels = 0 }));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Resolve(960f, 540f, new RasterOptions { Scale = 1e30f }));

        // The action of the dimension limit is to reduce (spec 05): 1280 x 720 becomes 100 x 56.
        RasterSize reduced = Resolve(960f, 540f, new RasterOptions(), limits);
        Assert.AreEqual(100, reduced.Width);
        Assert.AreEqual(56, reduced.Height);
        Assert.AreEqual(100.0 / 960.0, reduced.ScaleX, 1e-12);
    }
}
