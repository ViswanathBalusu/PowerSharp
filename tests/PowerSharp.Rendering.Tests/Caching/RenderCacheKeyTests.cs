// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Caching;

/// <summary>The keys of rendered pictures and the memory of unchanged slides (T40.34.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RenderCacheKeyTests
{
    private static readonly RasterOptions s_base = new();

    [TestMethod]
    [Requirement("FR-ENH-409")]
    public void TheKey_ChangesWithEachInput()
    {
        RasterOptions[] options =
        [
            s_base,
            s_base with { Width = 100 },
            s_base with { Height = 100 },
            s_base with { Scale = 2 },
            s_base with { Dpi = 97 },
            s_base with { MaxLongEdge = 100 },
            s_base with { PreserveAspectRatio = false },
            s_base with { Format = RasterFormat.Jpeg },
            s_base with { PixelFormat = RasterPixelFormat.Rgb24 },
            s_base with { Background = RasterBackground.Transparent },
            s_base with { BackgroundColor = new ColorF(1, 0, 0, 1) },
            s_base with { Antialias = false },
            s_base with { InterpolationOverride = ImageInterpolation.Bilinear },
            s_base with { BlackWhite = BlackWhiteConversion.FloydSteinberg },
            s_base with { IndexedDither = DitherKind.None },
            s_base with { Simulation = VisionSimulation.Luminance },
            s_base with { JpegQuality = 91 },
            s_base with { JpegQuality = s_base.JpegQuality },
            s_base with { PngCompression = CompressionLevel.Fastest },
            s_base with { TiffCompression = TiffOutputCompression.None },
            s_base with { Backend = RasterBackendKind.Managed },
            s_base with { Region = new RectangleF(1, 2, 3, 4) },
        ];
        List<RenderCacheKey> keys = [.. options.Select(static raster => Key(raster))];
        keys.Add(Key(s_base, hash: 2));
        keys.Add(Key(s_base, orientation: true));
        keys.Add(Key(s_base, version: "another"));
        keys.Add(Key(s_base, limits: new RasterLimits(MaxRenderDimension: 100)));
        keys.Add(Key(s_base, backend: RasterBackendKind.Native));

        Assert.HasCount(keys.Count, keys.Distinct().ToList());
        Assert.AreEqual(Key(s_base), Key(new RasterOptions()));
    }

    [TestMethod]
    public void EveryRasterOption_IsKnownToTheKey()
    {
        // A new property must be added to RenderCacheKey.Write, or a picture drawn with another value of it would be taken from the cache.
        string[] known =
        [
            "Antialias", "Background", "BackgroundColor", "Backend", "BackendOptions", "BlackWhite", "Dpi", "Format", "Height", "IndexedDither",
            "InterpolationOverride", "IsFormatSet", "IsJpegQualitySet", "JpegQuality", "MaxLongEdge", "PixelFormat", "PngCompression", "PreserveAspectRatio", "Region",
            "Scale", "Simulation", "TiffCompression", "Width",
        ];

        IEnumerable<string> found = typeof(RasterOptions)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(static property => property.Name)
            .Where(static name => name != "EqualityContract");

        CollectionAssert.AreEquivalent(known, found.ToArray());
    }

    [TestMethod]
    public void TheKey_DoesNotDependOnTheCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            RenderCacheKey invariant = Key(s_base with { Dpi = 96.5f });
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = comma;

            Assert.AreEqual(invariant, Key(s_base with { Dpi = 96.5f }));
            Assert.AreEqual("000000000000000000000000000000ff", new RenderCacheKey(255).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-340")]
    public void AnUnchangedSlide_IsNotBuiltAgainAfterAnEditElsewhere()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(3);
        var store = new MemoryRenderCacheStore();
        byte[] first = CacheScene.Png(scene, store);
        Assert.AreEqual(0, CacheScene.Reuses(scene));

        scene.Presentation.Slides[1].Shapes.Shapes[0].Name = "renamed";
        scene.Presentation.Slides[2].Shapes.Shapes.Clear();
        byte[] second = CacheScene.Png(scene, store);

        Assert.AreEqual(1, CacheScene.Reuses(scene));
        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual((1L, 1L), (store.Hits, store.Misses));
    }

    [TestMethod]
    [Requirement("FR-ENH-340")]
    public void AChangeOfTheSlideOrOfWhatAllSlidesShare_ForgetsTheSlide()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(2);
        var memo = SlideSceneMemo.For(scene.Presentation);
        Slide one = scene.Presentation.Slides[0];
        Slide two = scene.Presentation.Slides[1];
        SlideStamp first = memo.StampOf(one);
        SlideStamp second = memo.StampOf(two);

        two.Shapes.Shapes[0].Name = "renamed";

        Assert.AreEqual(first, memo.StampOf(one));
        Assert.AreNotEqual(second, memo.StampOf(two));

        scene.Presentation.Masters[0].Theme.Colors.Accent1 = PowerSharp.Primitives.Colors.ColorSpec.FromSrgb(1, 2, 3);

        Assert.AreNotEqual(first, memo.StampOf(one));
    }

    private static RenderCacheKey Key(
        RasterOptions raster, ulong hash = 1, bool orientation = false, string? version = null, RasterLimits? limits = null,
        RasterBackendKind backend = RasterBackendKind.Managed)
    {
        return RenderCacheKey.ForImage(hash, raster, limits ?? RasterLimits.Default, backend, orientation, version);
    }
}
