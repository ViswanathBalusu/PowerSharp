// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

[TestClass]
[Requirement("RR-ANI-005")]
[Requirement("RR-ANI-011")]
public sealed class AnimatedColorTests
{
    private static readonly Rgba32 s_green = new(0, 128, 0, 255);

    [TestMethod]
    [DataRow("fill", 0, 128, 0, 0, 0, 255)]
    [DataRow("line", 255, 0, 0, 0, 128, 0)]
    [DataRow("dim", 0, 128, 0, 0, 128, 0)]
    public void Colors_ReplaceThoseOfTheShape(string part, int fillRed, int fillGreen, int fillBlue, int lineRed, int lineGreen, int lineBlue)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 100);
        shape.Format.Line = new LineProperties(Length.FromPoints(10), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 255)));

        using RasterImage image = Draw(scene, shape, Of(part));

        Assert.AreEqual(((byte)fillRed, (byte)fillGreen, (byte)fillBlue), image.At(150, 150));
        Assert.AreEqual(((byte)lineRed, (byte)lineGreen, (byte)lineBlue), image.At(100, 150));
    }

    [TestMethod]
    public void AnimatedFill_FillsAShapeWithoutFillAndADimColorDoesNot()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 100);
        shape.Format.Fill = Fill.None;

        using RasterImage filled = Draw(scene, shape, Of("fill"));
        using RasterImage dimmed = Draw(scene, shape, Of("dim"));

        Assert.AreEqual(((byte)0, (byte)128, (byte)0), filled.At(150, 150));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), dimmed.At(150, 150));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), dimmed.At(100, 150));
    }

    [TestMethod]
    public void AnimatedLine_OfAShapeWithoutOneIsThin()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 100);
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(Length.FromPoints(30), fill: Fill.None);

        ScenePage page = scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { Colors = Of("line") })));
        using RasterImage image = AnimatedSceneProbe.Draw(page);

        // Of the declared width the line would reach 15 points to each side.
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), image.At(105, 150));
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.StrokePath));
    }

    [TestMethod]
    public void Transparency_OfTheDeclaredFillStays()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 100);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).WithAlpha(Ratio.FromFraction(0.5)));

        using RasterImage image = Draw(scene, shape, Of("fill"));

        (byte red, byte green, byte blue) = image.At(150, 150);
        Assert.AreEqual(127.5, red, 1.5);
        Assert.AreEqual(191.5, green, 1.5);
        Assert.AreEqual(127.5, blue, 1.5);
    }

    [TestMethod]
    [DataRow("text")]
    [DataRow("dim")]
    public void TextColor_ReplacesThatOfTheGlyphs(string part)
    {
        using var deck = new Text.FitTestDeck();
        _ = deck.AddTextBox("abc");
        Shape shape = deck.Slide.Shapes.Shapes[0];
        using var session = RenderSession.Create(deck.Presentation, AnimatedSceneProbe.Options((shape, new TargetAnimationState { Colors = Of(part) })), deck.Fonts);

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);

        Assert.AreEqual(ColorFExtensions.FromRgba8(s_green), AnimatedSceneProbe.TextColors(page).Single());
    }
    private static AnimatedColors Of(string part)
    {
        return new AnimatedColors(part == "fill" ? s_green : null, part == "line" ? s_green : null, part == "text" ? s_green : null, part == "dim" ? s_green : null);
    }

    private static RasterImage Draw(TestSceneEnvironment scene, Shape shape, AnimatedColors colors)
    {
        return AnimatedSceneProbe.Draw(scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { Colors = colors }))));
    }
}
