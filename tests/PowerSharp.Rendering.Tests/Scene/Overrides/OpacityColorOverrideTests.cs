// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.OverriddenElements;

/// <summary>The opacity and the colors of overrides (T24.18.02, FR-SCN-430, RR-SCN-014).</summary>
[TestClass]
[Requirement("FR-SCN-430")]
[Requirement("RR-SCN-014")]
public sealed class OpacityColorOverrideTests
{
    [TestMethod]
    public void Opacity_OfOneSolidPaint_GoesIntoTheColor()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 10, 10, 50, 50);

        ScenePage page = scene.BuildSlide(0, VisibilityTransformOverrideTests.Options((shape, new ElementOverride(Opacity: 0.5f))));

        Assert.AreEqual(0, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.AreEqual(0.5, FillOf(page).A, 0.005);
        Assert.AreEqual(0.5, AnimatedSceneProbe.Draw(page).AlphaOfRed(35, 35), 0.01);
    }

    [TestMethod]
    public void Opacity_OfOneLine_GoesIntoTheColor()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "Box", 10, 10);
        shape.Format.Fill = Fill.None;
        shape.Format.Line = Line();

        ScenePage page = scene.BuildSlide(0, VisibilityTransformOverrideTests.Options((shape, new ElementOverride(Opacity: 0.5f))));

        Assert.AreEqual(0, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.AreEqual(0.5, Assert.ContainsSingle(page.Paints<SolidPaint>()).Color.A, 0.005);
    }

    [TestMethod]
    public void Opacity_OfFillAndOutline_NeedsALayer()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 10, 10, 50, 50);
        shape.Format.Line = Line();

        ScenePage page = scene.BuildSlide(0, VisibilityTransformOverrideTests.Options((shape, new ElementOverride(Opacity: 0.5f))));

        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.IsTrue(page.Paints<SolidPaint>().All(static paint => paint.Color.A == 1), "The paints keep their alpha.");
    }

    [TestMethod]
    public void Opacity_OfAGroup_IsThatOfItsPictureAsAWhole()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([AnimatedSceneProbe.AddFilled(shapes, 10, 10, 50, 50), AnimatedSceneProbe.AddFilled(shapes, 30, 10, 50, 50)]);

        ScenePage page = scene.BuildSlide(0, VisibilityTransformOverrideTests.Options((group, new ElementOverride(Opacity: 0.5f))));

        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.AreEqual(0.5, AnimatedSceneProbe.Draw(page).AlphaOfRed(45, 35), 0.01, "Where both shapes lie, nothing is darker.");
    }

    [TestMethod]
    public void OpacityZero_DrawsNothing()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 10, 10, 50, 50);

        Assert.AreEqual(0, AnimatedSceneProbe.Count(scene.BuildSlide(0, VisibilityTransformOverrideTests.Options((shape, new ElementOverride(Opacity: 0)))), Opcode.FillPath));
    }

    [TestMethod]
    public void FillColor_TakesThePlaceOfAnyFill()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 10, 10, 50, 50);
        RenderOptions options = VisibilityTransformOverrideTests.Options((shape, new ElementOverride(FillColor: new ColorF(0, 1, 0, 0.4f))));

        foreach (Fill fill in new Fill[] { Fill.LinearGradient(Angle.FromDegrees(0), new Formatting.GradientStop(Ratio.Zero, ColorSpec.FromSrgb(255, 0, 0)), new Formatting.GradientStop(Ratio.FromFraction(1), ColorSpec.FromSrgb(0, 0, 255))), Fill.None })
        {
            shape.Format.Fill = fill;
            ScenePage page = scene.BuildSlide(0, options);

            Assert.IsEmpty(page.Paints<LinearGradientPaint>());
            ColorF color = FillOf(page);
            Assert.AreEqual((0f, 1f, 0f), (color.R, color.G, color.B));
            Assert.AreEqual(0.4, color.A, 0.005);
        }
    }

    [TestMethod]
    public void LineColor_ChangesTheLine_AndGivesNoneToAShapeWithoutOne()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 10, 10, 50, 50);
        RenderOptions options = VisibilityTransformOverrideTests.Options((shape, new ElementOverride(LineColor: new ColorF(0, 0, 1, 1))));

        Assert.AreEqual(0, AnimatedSceneProbe.Count(scene.BuildSlide(0, options), Opcode.StrokePath));

        shape.Format.Line = Line();
        ScenePage page = scene.BuildSlide(0, options);
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.StrokePath));
        Assert.Contains(new ColorF(0, 0, 1, 1), page.Paints<SolidPaint>().Select(static paint => paint.Color));
        Assert.Contains(new ColorF(1, 0, 0, 1), page.Paints<SolidPaint>().Select(static paint => paint.Color));
    }

    private static ColorF FillOf(ScenePage page)
    {
        return Assert.ContainsSingle(page.Paints<SolidPaint>()).Color;
    }

    private static LineProperties Line()
    {
        return new LineProperties(width: Length.FromPoints(4), fill: Fill.Solid(ColorSpec.FromSrgb(0, 255, 0)));
    }
}
