// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;
using DeclaredStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>Gradients through the registration that shapes and backgrounds share, and the colors of the page (FR-SCN-050, FR-SCN-071, FR-SCN-094).</summary>
[TestClass]
public sealed class GradientFillEmitterTests
{
    [TestMethod]
    [DataRow(PathShadeKind.Circle, "RadialGradient")]
    [DataRow(PathShadeKind.Shape, "ShapeGradient")]
    [DataRow(null, "LinearGradient")]
    public void Background_IsDrawnByTheDefaultComponents(PathShadeKind? kind, string paint)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        slide.Background.Properties = new BackgroundProperties(Gradient(kind is { } path ? new PathShading(path, GradientFocus.Center.Focus) : null));

        string text = TestSceneEnvironment.Text(scene.Build(slide));

        Assert.Contains("BeginArtifact Background", text);
        Assert.Contains(paint, text);
        Assert.Contains("L 960 0 L 960 540 L 0 540 Z", text);
        scene.Sink.AssertCodes();
    }

    [TestMethod]
    public void NoStops_DrawsNothingAndReportsIt()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        slide.Background.Properties = new BackgroundProperties(new GradientFill([], null, null, TileFlip.None, null));

        Assert.DoesNotContain("FillPath", TestSceneEnvironment.Text(scene.Build(slide)));
        scene.Sink.AssertCodes("PS1001");
    }

    [TestMethod]
    public void MasterShape_TakesSolidAndGradientColorsOfTheColorMapOfTheSlide()
    {
        var solids = new List<ColorF>();
        var fill = new TestPart(element =>
        {
            EffectiveTheme colors = element.Page.Colors.Theme;
            solids.Add(SolidPaintMapper.Map(ColorSpec.FromScheme(SchemeColor.Background2), colors).Color);
            using BuilderScope transform = element.Builder.Transform(element.Transform);
            ShapePath path = element.Outline.Paths[0];
            Assert.IsTrue(element.Page.Components.TryFill(
                element.Page,
                new FillArea(Gradient(null), path.Path, element.Size, colors, element.Ref) { FillRule = ShapeOutline.FillRule, ToPage = element.Transform, Mode = path.Fill }));
        });
        using var scene = new TestSceneEnvironment(slides: 2)
        {
            Builder = new SceneBuilder(SceneComponents.Default with { Fill = fill, Text = TestPart.Nothing, Line = TestPart.Nothing }),
        };
        SlideMaster master = scene.Presentation.Slides[0].Layout!.Master!;
        master.Theme.Colors.Dark2 = ColorSpec.FromSrgb(255, 0, 0);
        master.Theme.Colors.Light2 = ColorSpec.FromSrgb(0, 0, 255);
        _ = TestSceneEnvironment.AddBox(master.Shapes.Shapes, "themed");
        ColorMap map = master.ColorMap.Clone();
        map.Background2 = ThemeColorSlot.Dark2;
        scene.Presentation.Slides[1].ColorMapOverride = map;

        string plain = TestSceneEnvironment.Text(scene.BuildSlide(0));
        string overridden = TestSceneEnvironment.Text(scene.BuildSlide(1));

        CollectionAssert.AreEqual(new List<ColorF> { new(0, 0, 1, 1), new(1, 0, 0, 1) }, solids);
        Assert.Contains("rgba(0 0 1 1)", plain);
        Assert.DoesNotContain("rgba(1 0 0 1)", plain);
        Assert.Contains("rgba(1 0 0 1)", overridden);
        Assert.DoesNotContain("rgba(0 0 1 1)", overridden);
    }

    private static GradientFill Gradient(GradientShading? shading)
    {
        return new GradientFill(
            [new DeclaredStop(new Ratio(0), ColorSpec.FromScheme(SchemeColor.Background2)), new DeclaredStop(new Ratio(100_000), ColorSpec.FromSrgb(0, 255, 0))],
            shading,
            null,
            TileFlip.None,
            null);
    }
}