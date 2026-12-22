// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Caching;

/// <summary>Keys of shared master and layout content (T24.08.01, FR-SCN-261).</summary>
[TestClass]
public sealed class ContentHasherTests
{
    [TestMethod]
    public void EqualInputsOnTwoSlides_GiveEqualKeys()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out _);
        Slide second = scene.AddSlide();

        Assert.AreEqual(Key(scene, slide), Key(scene, second));
        Assert.AreEqual(Key(scene, slide), Key(scene, slide));
    }

    [TestMethod]
    [DataRow("geometry")]
    [DataRow("fill")]
    [DataRow("line")]
    [DataRow("text")]
    [DataRow("run format")]
    [DataRow("master style")]
    [DataRow("theme fill style")]
    [DataRow("color map")]
    public void AChangedInput_ChangesTheKey(string what)
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out AutoShape shape);
        SceneCacheKey before = Key(scene, slide);
        SlideMaster master = slide.Layout!.Master!;

        switch (what)
        {
            case "geometry":
                shape.Transform = shape.Transform! with { Offset = new Point2D(Length.FromPoints(1), Length.Zero) };
                break;
            case "fill":
                shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
                break;
            case "line":
                shape.Format.Line = new LineProperties { Width = Length.FromPoints(3) };
                break;
            case "text":
                shape.TextBody!.SetText("Changed");
                break;
            case "run format":
                shape.TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
                break;
            case "master style":
                master.OtherStyle.GetOrCreateLevel(0).DefaultRunProperties.Bold = true;
                break;
            case "theme fill style":
                master.Theme.Formats.SetFillStyle(0, Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)));
                break;
            default:
                ColorMap map = master.ColorMap.Clone();
                map.Background2 = ThemeColorSlot.Dark2;
                slide.ColorMapOverride = map;
                break;
        }

        Assert.AreNotEqual(before, Key(scene, slide));
    }

    [TestMethod]
    public void PageSizeColorModeStructureAndOptions_AreParts()
    {
        using TestSceneEnvironment scene = CreateDeck(out Slide slide, out _);
        SceneCacheKey key = Key(scene, slide);

        Assert.AreNotEqual(key, Key(scene, slide, size: new SizeF(720, 540)));
        Assert.AreNotEqual(key, Key(scene, slide, new RenderOptions { ColorMode = OutputColorMode.Grayscale }));
        Assert.AreNotEqual(key, Key(scene, slide, structure: true));
        Assert.AreNotEqual(key, Key(scene, slide, new RenderOptions { RenderHiddenShapes = true }));
        Assert.AreEqual(key, Key(scene, slide, new RenderOptions { Diagnostics = scene.Sink }));
    }

    [TestMethod]
    public void TwoLoadsOfTheSameFile_GiveEqualKeys()
    {
        using var file = new MemoryStream();
        using (TestSceneEnvironment scene = CreateDeck(out _, out _))
        {
            scene.Presentation.Save(file, DocumentFormat.Pptx);
        }

        SceneCacheKey first = LoadKey(file);
        SceneCacheKey second = LoadKey(file);

        Assert.AreEqual(first, second);
    }

    private static SceneCacheKey LoadKey(MemoryStream file)
    {
        file.Position = 0;
        using var presentation = Presentation.Load(file);
        Slide slide = presentation.Slides[0];
        using var scene = new TestSceneEnvironment();
        using RenderSession session = scene.NewSession();
        return SceneCacheKey.Create(
            new SessionSnapshot(presentation, new RenderOptions(), scene.Fonts),
            slide.Layout!.Master!,
            slide,
            new PageColorContext(slide),
            new SizeF(960, 540),
            structure: false);
    }

    private static SceneCacheKey Key(
        TestSceneEnvironment scene, Slide slide, RenderOptions? options = null, SizeF? size = null, bool structure = false)
    {
        return SceneCacheKey.Create(
            new SessionSnapshot(scene.Presentation, options ?? new RenderOptions(), scene.Fonts),
            slide.Layout!.Master!,
            slide,
            new PageColorContext(slide),
            size ?? new SizeF(960, 540),
            structure);
    }

    // One themed box with text on the master.
    private static TestSceneEnvironment CreateDeck(out Slide slide, out AutoShape shape)
    {
        var scene = new TestSceneEnvironment();
        slide = scene.AddSlide();
        shape = TestSceneEnvironment.AddBox(slide.Layout!.Master!.Shapes.Shapes, "master");
        shape.EnsureTextBody().SetText("Company");
        return scene;
    }
}
