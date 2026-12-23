// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Caching;

/// <summary>That the cache never gives a stale picture, and that it keeps to its budget (T40.34.05, TR-ENH-014).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RenderCacheSuiteTests
{
    [TestMethod]
    [Requirement("TR-ENH-014")]
    [DataRow("fill of a shape")]
    [DataRow("position of a shape")]
    [DataRow("text")]
    [DataRow("font of a run")]
    [DataRow("theme color")]
    [DataRow("shape of the layout")]
    [DataRow("shape of the master")]
    [DataRow("slide size")]
    [DataRow("order of the slides")]
    [DataRow("number of the first slide")]
    public void AChangeThatShows_IsDrawn(string change)
    {
        using TestSceneEnvironment scene = CacheScene.Deck(2);
        Presentation deck = scene.Presentation;
        AutoShape text = CacheScene.AddText(scene, 0, "Before ");
        text.TextBody!.Paragraphs[0].AppendField(FieldType.SlideNumber, CacheScene.Format()).CachedText = "0";
        var store = new MemoryRenderCacheStore();
        byte[] before = CacheScene.Png(scene, store);
        CollectionAssert.AreEqual(before, CacheScene.Png(scene, store));
        Slide slide = deck.Slides[0];

        switch (change)
        {
            case "fill of a shape":
                ((AutoShape)slide.Shapes.Shapes[0]).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 0, 0));
                break;
            case "position of a shape":
                slide.Shapes.Shapes[0].Transform = slide.Shapes.Shapes[0].Transform! with { Offset = new Point2D(Length.FromPoints(500), Length.FromPoints(20)) };
                break;
            case "text":
                _ = text.TextBody.Paragraphs[0].AppendRun("after", CacheScene.Format());
                break;
            case "font of a run":
                _ = text.TextBody.Paragraphs[0].AppendRun("after", Bold());
                break;
            case "theme color":
                deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(10, 200, 30);
                break;
            case "shape of the layout":
                Box(slide.Layout!.Shapes.Shapes);
                break;
            case "shape of the master":
                Box(slide.Layout!.Master!.Shapes.Shapes);
                break;
            case "slide size":
                deck.SlideSize = SlideSize.FromPreset(SlideSizePreset.A4);
                break;
            case "order of the slides":
                deck.Slides.Move(slide, 1);
                slide = deck.Slides[0];
                break;
            default:
                deck.FirstSlideNumber = 7;
                break;
        }

        int index = 0;
        byte[] fresh = CacheScene.Png(scene, store: null, slide: index);
        CollectionAssert.AreNotEqual(before, fresh, "The change does not show, so the test proves nothing.");
        CollectionAssert.AreEqual(fresh, CacheScene.Png(scene, store, slide: index));
    }

    [TestMethod]
    [Requirement("TR-ENH-014")]
    public void ADateField_FollowsTheClockWithoutAChangeOfTheDeck()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        AutoShape text = CacheScene.AddText(scene, 0, "Today ");
        text.TextBody!.Paragraphs[0].AppendField(FieldType.DateTimeFormat(1), CacheScene.Format()).CachedText = "x";
        var store = new MemoryRenderCacheStore();
        var clock = new MovingClock();

        byte[] january = Render(clock);
        clock.Now = new DateTimeOffset(2025, 12, 24, 12, 0, 0, TimeSpan.Zero);
        byte[] december = Render(clock);

        CollectionAssert.AreNotEqual(january, december);
        Assert.AreEqual((0L, 2L, 0L), (store.Hits, store.Misses, CacheScene.Reuses(scene)));

        byte[] Render(TimeProvider time)
        {
            using RenderedImage image = CachingRenderer.RenderImage(
                scene.Presentation, scene.Presentation.Slides[0], SlidePages.Find(scene.Presentation.Slides[0]).Page, CacheScene.Small,
                new RenderOptions { Cache = store, Time = time }, scene.Fonts, CancellationToken.None);
            return image.Encode().ToArray();
        }
    }

    [TestMethod]
    [Requirement("TR-ENH-014")]
    public void AChangeOfTheOptionsOrOfTheFonts_IsDrawn()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        _ = CacheScene.AddText(scene, 0, "Options");
        scene.Presentation.Slides[0].Shapes.Shapes[0].IsHidden = true;
        var store = new MemoryRenderCacheStore();
        byte[] before = CacheScene.Png(scene, store);

        foreach ((RasterOptions? raster, RenderOptions? render) in new (RasterOptions?, RenderOptions?)[]
        {
            (null, new RenderOptions { RenderHiddenShapes = true }),
            (null, new RenderOptions { ColorMode = OutputColorMode.Grayscale }),
            (new RasterOptions { Width = 320 }, null),
            (new RasterOptions { Width = 240, Background = RasterBackground.Color, BackgroundColor = new ColorF(1, 0, 0, 1) }, null),
            (new RasterOptions { Width = 240, Simulation = VisionSimulation.Luminance }, null),
        })
        {
            byte[] fresh = CacheScene.Png(scene, store: null, raster: raster, render: render);
            CollectionAssert.AreEqual(fresh, CacheScene.Png(scene, store, raster: raster, render: render));
            CollectionAssert.AreNotEqual(before, fresh);
        }

        // Without fonts the text is not drawn.
        using var none = new TestSceneEnvironment();
        byte[] otherFonts = Png(none.Fonts);
        CollectionAssert.AreNotEqual(before, otherFonts);
        CollectionAssert.AreEqual(before, CacheScene.Png(scene, store));

        byte[] Png(PowerSharp.Text.Fonts.IFontProvider fonts)
        {
            using RenderedImage image = CachingRenderer.RenderImage(
                scene.Presentation, scene.Presentation.Slides[0], SlidePages.Find(scene.Presentation.Slides[0]).Page, CacheScene.Small,
                new RenderOptions { Cache = store, Time = scene.Clock }, fonts, CancellationToken.None);
            return image.Encode().ToArray();
        }
    }

    [TestMethod]
    [Requirement("TR-ENH-014")]
    public void ATransactionThatIsRolledBack_LeavesNoPictureOfItsChanges()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1);
        var store = new MemoryRenderCacheStore();
        byte[] before = CacheScene.Png(scene, store);

        using (var transaction = PowerSharp.AgentInterface.DeckTransaction.Begin(scene.Presentation))
        {
            ((AutoShape)scene.Presentation.Slides[0].Shapes.Shapes[0]).Format.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 0, 0));
            CollectionAssert.AreNotEqual(before, CacheScene.Png(scene, store));
            transaction.Rollback();
        }

        CollectionAssert.AreEqual(before, CacheScene.Png(scene, store));
    }

    [TestMethod]
    [Requirement("TR-ENH-014")]
    public void ANewVersion_HasOtherKeys()
    {
        var raster = new RasterOptions();

        Assert.AreNotEqual(
            RenderCacheKey.ForImage(1, raster, RasterLimits.Default, RasterBackendKind.Managed, false, "1.0.0"),
            RenderCacheKey.ForImage(1, raster, RasterLimits.Default, RasterBackendKind.Managed, false, "1.0.1"));
        Assert.IsFalse(string.IsNullOrEmpty(RenderCacheKey.LibraryVersion));
    }

    [TestMethod]
    [Requirement("FR-ENH-409")]
    public void AThousandSlides_StayWithinTheBudget()
    {
        using TestSceneEnvironment scene = CacheScene.Deck(1000);
        var store = new MemoryRenderCacheStore(16 * 1024);
        var raster = new RasterOptions { Width = 32 };
        long largest = 0;

        for (int i = 0; i < 1000; i++)
        {
            _ = CacheScene.Png(scene, store, slide: i, raster: raster);
            largest = Math.Max(largest, store.SizeInBytes);
        }
        Assert.IsLessThanOrEqualTo(16L * 1024, largest);
        Assert.IsGreaterThan(8L * 1024, largest);
    }

    [TestMethod]
    [Requirement("FR-ENH-342")]
    public void SlidesOfTheCorpus_AreByteIdenticalFromTheCache()
    {
        CorpusFile[] files = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.IsCached).Take(2)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus store has no deck.");
        }

        var store = new MemoryRenderCacheStore();
        var raster = new RasterOptions { Width = 320 };
        foreach (CorpusFile file in files)
        {
            using var stream = new MemoryStream(file.ReadAllBytes());
            using var presentation = Presentation.Load(stream);
            foreach (Slide slide in presentation.Slides.Take(2))
            {
                var render = new RenderOptions { Time = new MovingClock() };
                byte[] fresh = Png(slide, raster, render);

                CollectionAssert.AreEqual(fresh, Png(slide, raster, render with { Cache = store }), file.Id);
                CollectionAssert.AreEqual(fresh, Png(slide, raster, render with { Cache = store }), file.Id);
            }
        }

        Assert.IsGreaterThan(0, store.Hits);
    }

    private static RunProperties Bold()
    {
        RunProperties format = CacheScene.Format();
        format.Bold = true;
        return format;
    }

    // The test fonts, so that no system font has to be read.
    private static byte[] Png(Slide slide, RasterOptions raster, RenderOptions render)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        if (render.Cache is null)
        {
            using var dispatch = new RasterDispatch(presentation, raster, render, TestFonts.Provider);
            using RenderedImage fresh = dispatch.Render(page, CancellationToken.None);
            return fresh.Encode().ToArray();
        }

        using RenderedImage image = CachingRenderer.RenderImage(presentation, slide, page, raster, render, TestFonts.Provider, CancellationToken.None);
        return image.Encode().ToArray();
    }

    private static void Box(ShapeCollection shapes)
    {
        AutoShape box = TestSceneEnvironment.AddBox(shapes, "inherited", 600, 40, 200, 100);
        box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0));
    }

    private sealed class MovingClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2024, 1, 15, 10, 30, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return Now;
        }
    }
}
