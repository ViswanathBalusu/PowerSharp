// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster;

/// <summary>The backend class, its options and its capabilities (T25.08.01, FR-RAS-001).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-001")]
public sealed class ManagedRasterBackendTests
{
    // The flags as numbers of spec 03 section 5, written out so that the test does not use the implementation's own list.
    private const int AllFlagsExceptM3 = 1 + 2 + 4 + 8 + 16 + 32 + 64 + 128 + 256 + 512 + 1024;

    private static DisplayList Page()
    {
        return new DisplayListBuilder(new SizeF(960f, 540f)).Build();
    }

    [TestMethod]
    public void Capabilities_AreEveryFlagExceptTheTwoM3Flags()
    {
        BackendCapabilities all = BackendCapabilities.None;
        foreach (BackendCapabilities flag in Enum.GetValues<BackendCapabilities>())
        {
            all |= flag;
        }

        BackendCapabilities expected = all & ~(BackendCapabilities.SweepGradients | BackendCapabilities.CompositeOperators);

        var backend = new ManagedRasterBackend();

        Assert.AreEqual(expected, backend.Capabilities);
        Assert.AreEqual(AllFlagsExceptM3, (int)backend.Capabilities);
        Assert.IsFalse(backend.Capabilities.HasFlag(BackendCapabilities.SweepGradients));
        Assert.IsFalse(backend.Capabilities.HasFlag(BackendCapabilities.CompositeOperators));
    }

    [TestMethod]
    public void Backend_ImplementsBothContracts()
    {
        var backend = new ManagedRasterBackend();

        Assert.IsInstanceOfType<IDisplayListBackend>(backend);
        Assert.IsInstanceOfType<IRasterIslandRenderer>(backend);
        Assert.IsTrue(typeof(ManagedRasterBackend).IsSealed);
    }

    [TestMethod]
    public void Constructor_WithNullOptions_UsesTheDefaults()
    {
        var backend = new ManagedRasterBackend(null);

        Assert.AreSame(RasterBackendOptions.Default, backend.Options);
    }

    [TestMethod]
    public void Constructor_WithInvalidOptions_Throws()
    {
        RasterBackendOptions options = new() { GlyphCacheBytes = -1 };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new ManagedRasterBackend(options));

        Assert.AreEqual("GlyphCacheBytes", exception.ParamName);
    }

    [TestMethod]
    public void Document_RenderPageOrEndWithoutBegin_ThrowsInvalidOperation()
    {
        var backend = new ManagedRasterBackend();

        Assert.ThrowsExactly<InvalidOperationException>(() => backend.RenderPage(Page(), CancellationToken.None));
        Assert.ThrowsExactly<InvalidOperationException>(backend.EndDocument);
    }

    [TestMethod]
    public void Document_BeginThenEnd_Succeeds_AndEndingTwiceThrows()
    {
        var backend = new ManagedRasterBackend();

        backend.BeginDocument(DocumentInfo.Default);
        backend.EndDocument();

        Assert.ThrowsExactly<InvalidOperationException>(backend.EndDocument);
    }

    [TestMethod]
    public void Document_BeginAgainAfterAnAbandonedDocument_Succeeds()
    {
        var backend = new ManagedRasterBackend();
        backend.BeginDocument(DocumentInfo.Default);

        backend.BeginDocument(DocumentInfo.Default);
        backend.EndDocument();
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        var backend = new ManagedRasterBackend();
        backend.BeginDocument(DocumentInfo.Default);

        Assert.ThrowsExactly<ArgumentNullException>(() => backend.BeginDocument(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => backend.RenderPage(null!, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => backend.Render(null!, CancellationToken.None));
    }

    [TestMethod]
    public void RenderPage_WithACancelledToken_ThrowsOperationCancelled()
    {
        var backend = new ManagedRasterBackend();
        backend.BeginDocument(DocumentInfo.Default);
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => backend.RenderPage(Page(), source.Token));
    }

    [TestMethod]
    public void RenderPage_BeforeDrawingExists_ThrowsNotSupported()
    {
        var backend = new ManagedRasterBackend();
        backend.BeginDocument(DocumentInfo.Default);

        Assert.ThrowsExactly<NotSupportedException>(() => backend.RenderPage(Page(), CancellationToken.None));
    }

    [TestMethod]
    public void Options_Default_HasTheSpecDefaults()
    {
        RasterBackendOptions options = RasterBackendOptions.Default;

        Assert.AreSame(RasterLimits.Default, options.Limits);
        Assert.IsNull(options.Budget);
        Assert.IsNull(options.ImageMaterializer);
        Assert.IsNull(options.Diagnostics);
        Assert.AreEqual(16L * 1024 * 1024, options.GlyphCacheBytes);
        options.Validate();
    }

    [TestMethod]
    public void Limits_Default_HasTheValuesOfSpec25Section3_3()
    {
        RasterLimits limits = RasterLimits.Default;

        Assert.AreEqual(268_435_456L, limits.MaxRenderPixels);
        Assert.AreEqual(32_768, limits.MaxRenderDimension);
        Assert.AreEqual(67_108_864L, limits.MaxRasterIslandPixels);
        Assert.AreEqual(64, limits.MaxRasterLayerDepth);
        Assert.AreEqual(1_073_741_824L, limits.MaxRasterLayerPixels);
        Assert.AreEqual(500f, limits.MaxEffectRadiusPoints);
    }

    [TestMethod]
    public void Validate_RejectsEveryNegativeLimit()
    {
        RasterLimits defaults = RasterLimits.Default;
        RasterLimits[] invalid =
        [
            defaults with { MaxRenderPixels = -1 },
            defaults with { MaxRenderDimension = -1 },
            defaults with { MaxRasterIslandPixels = -1 },
            defaults with { MaxRasterLayerDepth = -1 },
            defaults with { MaxRasterLayerPixels = -1 },
            defaults with { MaxEffectRadiusPoints = -0.5f },
            defaults with { MaxEffectRadiusPoints = float.NaN },
        ];

        foreach (RasterLimits limits in invalid)
        {
            RasterBackendOptions options = new() { Limits = limits };

            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate, limits.ToString());

            Assert.AreEqual("Limits", exception.ParamName, limits.ToString());
        }
    }

    [TestMethod]
    public void Validate_NamesTheLimitThatIsNegative()
    {
        RasterBackendOptions options = new() { Limits = RasterLimits.Default with { MaxRasterLayerDepth = -3 } };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.Contains("MaxRasterLayerDepth", exception.Message);
        Assert.Contains("-3", exception.Message);
    }

    [TestMethod]
    public void Validate_RejectsNullLimits()
    {
        RasterBackendOptions options = new() { Limits = null! };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("Limits", exception.ParamName);
    }

    [TestMethod]
    public void Validate_RejectsANegativeGlyphCacheBudget()
    {
        RasterBackendOptions options = new() { GlyphCacheBytes = -1 };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("GlyphCacheBytes", exception.ParamName);
    }

    [TestMethod]
    public void Validate_AcceptsZeroLimitsAndAZeroCacheBudget()
    {
        RasterBackendOptions options = new()
        {
            Limits = new RasterLimits(0, 0, 0, 0, 0, 0f),
            GlyphCacheBytes = 0,
        };

        options.Validate();
    }
}
