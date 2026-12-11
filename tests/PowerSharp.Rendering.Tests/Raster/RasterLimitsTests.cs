// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster;

/// <summary>
/// The raster limits and their registration in the limit catalog (T25.08.05, FR-RAS-380): one name and one set of preset values per
/// limit, and <see cref="RasterLimits.From"/> reading them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-380")]
public sealed class RasterLimitsTests
{
    [TestMethod]
    public void From_Server_EqualsTheDefaultsOfSpec25()
    {
        // The values of spec 25 section 3.3 and section 8, written out.
        var expected = new RasterLimits(
            MaxRenderPixels: 268_435_456,
            MaxRenderDimension: 32_768,
            MaxRasterIslandPixels: 67_108_864,
            MaxRasterLayerDepth: 64,
            MaxRasterLayerPixels: 1_073_741_824,
            MaxEffectRadiusPoints: 500f);

        Assert.AreEqual(expected, RasterLimits.From(ResourceLimits.Server));
        Assert.AreEqual(expected, RasterLimits.From(new ResourceLimits()));
        Assert.AreEqual(expected, RasterLimits.Default);
    }

    [TestMethod]
    public void From_ReadsEveryLimitFromTheResourceLimits()
    {
        ResourceLimits limits = ResourceLimits.Server with
        {
            MaxRenderPixels = 1_000,
            MaxRenderDimension = 2_000,
            MaxRasterIslandPixels = 3_000,
            MaxRasterLayerDepth = 4,
            MaxRasterLayerPixels = 5_000,
            MaxEffectRadiusPoints = 6.5d,
        };

        var raster = RasterLimits.From(limits);

        Assert.AreEqual(1_000L, raster.MaxRenderPixels);
        Assert.AreEqual(2_000, raster.MaxRenderDimension);
        Assert.AreEqual(3_000L, raster.MaxRasterIslandPixels);
        Assert.AreEqual(4, raster.MaxRasterLayerDepth);
        Assert.AreEqual(5_000L, raster.MaxRasterLayerPixels);
        Assert.AreEqual(6.5f, raster.MaxEffectRadiusPoints);
    }

    [TestMethod]
    public void From_AnEffectRadiusAboveTheFloatRange_Saturates()
    {
        var raster = RasterLimits.From(ResourceLimits.Server with { MaxEffectRadiusPoints = 1e300d });

        Assert.AreEqual(float.MaxValue, raster.MaxEffectRadiusPoints);
    }

    [TestMethod]
    public void From_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => RasterLimits.From(null!));
    }

    // The presets are the ones that the catalog gives: Untrusted, Server (the defaults of spec 25) and TrustedDesktop.
    [TestMethod]
    public void Presets_OfTheRegisteredLimits_AreOrderedAndServerIsTheDefault()
    {
        Assert.AreEqual(16_384, ResourceLimits.Untrusted.MaxRenderDimension);
        Assert.AreEqual(32_768, ResourceLimits.Server.MaxRenderDimension);
        Assert.AreEqual(65_535, ResourceLimits.TrustedDesktop.MaxRenderDimension);
        Assert.AreEqual(32, ResourceLimits.Untrusted.MaxRasterLayerDepth);
        Assert.AreEqual(128, ResourceLimits.TrustedDesktop.MaxRasterLayerDepth);
        Assert.AreEqual(268_435_456L, ResourceLimits.Untrusted.MaxRasterLayerPixels);
        Assert.AreEqual(4_294_967_296L, ResourceLimits.TrustedDesktop.MaxRasterLayerPixels);
        Assert.AreEqual(250d, ResourceLimits.Untrusted.MaxEffectRadiusPoints);
        Assert.AreEqual(1000d, ResourceLimits.TrustedDesktop.MaxEffectRadiusPoints);
    }

    [TestMethod]
    public void Actions_OfTheRegisteredLimits_AreTheOnesOfSpec25()
    {
        ResourceLimits limits = ResourceLimits.Server;

        // MaxRenderPixels (chapter 05) fails by default and may clamp; MaxRenderDimension clamps by default and may fail.
        Assert.AreEqual(LimitAction.Fail, limits.GetAction(LimitIds.MaxRenderPixels));
        Assert.AreEqual(LimitAction.Clamp, limits.GetAction(LimitIds.MaxRenderDimension));
        Assert.IsTrue(ResourceLimits.IsActionAllowed(LimitIds.MaxRenderPixels, LimitAction.Clamp));
        Assert.IsTrue(ResourceLimits.IsActionAllowed(LimitIds.MaxRenderDimension, LimitAction.Fail));

        // The layer and effect limits only flatten or clamp; there is nothing to fail.
        foreach (LimitId id in new[] { LimitIds.MaxRasterLayerDepth, LimitIds.MaxRasterLayerPixels, LimitIds.MaxEffectRadiusPoints })
        {
            Assert.AreEqual(LimitAction.Clamp, limits.GetAction(id));
            Assert.IsFalse(ResourceLimits.IsActionAllowed(id, LimitAction.Fail));
        }
    }

    [TestMethod]
    public void Get_ReturnsTheRegisteredLimitsByIdentifier()
    {
        ResourceLimits limits = ResourceLimits.Server;

        Assert.AreEqual(32_768L, limits.Get(LimitIds.MaxRenderDimension));
        Assert.AreEqual(64L, limits.Get(LimitIds.MaxRasterLayerDepth));
        Assert.AreEqual(1_073_741_824L, limits.Get(LimitIds.MaxRasterLayerPixels));
        Assert.AreEqual(500L, limits.Get(LimitIds.MaxEffectRadiusPoints));
    }
}
