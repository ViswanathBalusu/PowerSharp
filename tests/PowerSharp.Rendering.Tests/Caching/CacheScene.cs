// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Caching;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Caching;

/// <summary>What the tests of the render cache share: decks of boxes and text, and pictures with and without the cache.</summary>
internal static class CacheScene
{
    internal static readonly RasterOptions Small = new() { Width = 240 };

    internal static TestSceneEnvironment Deck(int slides)
    {
        var scene = new TestSceneEnvironment(slides) { Fonts = TestFonts.Provider };
        for (int i = 0; i < slides; i++)
        {
            AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[i].Shapes.Shapes, "box", 100 + (i % 7 * 40), 100, 300, 200);
            box.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));
        }

        return scene;
    }

    internal static AutoShape AddText(TestSceneEnvironment scene, int slide, string text)
    {
        AutoShape shape = scene.Presentation.Slides[slide].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 320, 600, 150), "text");
        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.RemoveItemAt(0);
        _ = paragraph.AppendRun(text, Format());
        return shape;
    }

    internal static RunProperties Format()
    {
        return new RunProperties { Language = "en-US", Size = Length.FromPoints(40), Latin = new TextFont(TestFonts.DefaultRegularFamily) };
    }

    /// <summary>Renders a slide to the bytes of a PNG file, through the cache when there is a store.</summary>
    internal static byte[] Png(
        TestSceneEnvironment scene, IRenderCacheStore? store, int slide = 0, RasterOptions? raster = null, RenderOptions? render = null)
    {
        (Presentation presentation, PageRef page) = SlidePages.Find(scene.Presentation.Slides[slide]);
        RasterOptions pixels = raster ?? Small;
        RenderOptions options = (render ?? new RenderOptions()) with { Time = scene.Clock };
        if (store is null)
        {
            using var dispatch = new RasterDispatch(presentation, pixels, options, scene.Fonts);
            using RenderedImage fresh = dispatch.Render(page, CancellationToken.None);
            return fresh.Encode().ToArray();
        }

        using RenderedImage image = CachingRenderer.RenderImage(
            presentation, scene.Presentation.Slides[slide], page, pixels, options with { Cache = store }, scene.Fonts, CancellationToken.None);
        return image.Encode().ToArray();
    }

    internal static long Reuses(TestSceneEnvironment scene)
    {
        return SlideSceneMemo.For(scene.Presentation).Reuses;
    }
}
