// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Graphics.Commands;
using PowerSharp.Rendering.Tests.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.OverriddenElements;

/// <summary>Elements that overrides show, hide and move (T24.18.01, FR-SCN-430).</summary>
[TestClass]
[Requirement("FR-SCN-430")]
public sealed class VisibilityTransformOverrideTests
{
    [TestMethod]
    public void VisibleFalse_LeavesOutTheElement()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape first = AnimatedSceneProbe.AddFilled(shapes, 10, 10, 50, 50);
        _ = AnimatedSceneProbe.AddFilled(shapes, 100, 10, 50, 50);

        ScenePage page = scene.BuildSlide(0, Options((first, new ElementOverride(Visible: false))));

        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.FillPath));
        Assert.AreEqual(1.0, AnimatedSceneProbe.Draw(page).AlphaOfRed(125, 35), 0.01);
    }

    [TestMethod]
    public void VisibleTrue_DrawsAHiddenElement_AndNoOther()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape first = AnimatedSceneProbe.AddFilled(shapes, 10, 10, 50, 50);
        AutoShape second = AnimatedSceneProbe.AddFilled(shapes, 100, 10, 50, 50);
        first.IsHidden = second.IsHidden = true;

        ScenePage page = scene.BuildSlide(0, Options((first, new ElementOverride(Visible: true))));

        Assert.AreEqual(0, AnimatedSceneProbe.Count(scene.BuildSlide(0), Opcode.FillPath));
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.FillPath));
        Assert.IsTrue(first.IsHidden, "The presentation stays as it is.");
    }

    [TestMethod]
    public void Transform_AppliesAboutTheCenter()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 60, 40);

        ScenePage page = scene.BuildSlide(0, Options((shape, new ElementOverride(Transform: Matrix3x2.CreateScale(2)))));

        // The center is (130, 120), so that 60 x 40 becomes 120 x 80 from (70, 80).
        AssertBounds(page, shape, 70, 80, 120, 80);
        Assert.AreEqual(1.0, AnimatedSceneProbe.Draw(page).AlphaOfRed(75, 85), 0.01);
    }

    [TestMethod]
    public void Transform_FollowsTheEdgesOfTheSlide_NotThoseOfARotatedElement()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 60, 40);
        shape.DeclaredTransform = shape.DeclaredTransform! with { Rotation = PowerSharp.Primitives.Angle.FromDegrees(90) };

        ScenePage page = scene.BuildSlide(0, Options((shape, new ElementOverride(Transform: Matrix3x2.CreateTranslation(30, 0)))));

        // Upright it is 40 x 60 from (110, 90).
        AssertBounds(page, shape, 140, 90, 40, 60);
    }

    [TestMethod]
    public void Transform_OfAGroup_TakesItsShapesAlong()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape first = AnimatedSceneProbe.AddFilled(shapes, 100, 100, 20, 20);
        AutoShape second = AnimatedSceneProbe.AddFilled(shapes, 140, 100, 20, 20);
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([first, second]);

        ScenePage page = scene.BuildSlide(0, Options((group, new ElementOverride(Transform: Matrix3x2.CreateTranslation(0, 50)))));

        AssertBounds(page, first, 100, 150, 20, 20);
        AssertBounds(page, second, 140, 150, 20, 20);
    }

    [TestMethod]
    public void LayoutShape_IsChangedOnEachPageThatShowsIt()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Layouts[0].Shapes.Shapes, 10, 10, 50, 50);

        using RenderSession plain = scene.NewSession();
        using RenderSession changed = scene.NewSession(Options((shape, new ElementOverride(Transform: Matrix3x2.CreateTranslation(100, 0)))));

        for (int i = 0; i < 2; i++)
        {
            ScenePage shared = plain.BuildPage(plain.GetPages(PageSelection.AllSlides)[i]);
            ScenePage own = changed.BuildPage(changed.GetPages(PageSelection.AllSlides)[i]);
            Assert.AreEqual(1, AnimatedSceneProbe.Count(shared, Opcode.DrawList));
            Assert.AreEqual(0, AnimatedSceneProbe.Count(own, Opcode.DrawList), "The changed shape is drawn on the page itself.");
            Assert.AreEqual(1.0, AnimatedSceneProbe.Draw(own).AlphaOfRed(135, 35), 0.01);
            Assert.AreEqual(0.0, AnimatedSceneProbe.Draw(own).AlphaOfRed(35, 35), 0.01);
        }
    }

    [TestMethod]
    public void EmptyOverrides_AndOverridesOfNothing_DrawThePageAsItIs()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 10, 10, 50, 50);
        string expected = TestSceneEnvironment.Text(scene.BuildSlide(0));

        Assert.AreEqual(expected, TestSceneEnvironment.Text(scene.BuildSlide(0, new RenderOptions { Overrides = SceneOverrides.Empty })));
        Assert.AreEqual(expected, TestSceneEnvironment.Text(scene.BuildSlide(0, Options((shape, new ElementOverride())))));
        ElementRef unknown = ElementRef.Of(scene.Presentation.Slides[0]).Append(RefStep.Shape(4711));
        Assert.AreEqual(expected, TestSceneEnvironment.Text(scene.BuildSlide(0, new RenderOptions { Overrides = new SceneOverrides(new Dictionary<ElementRef, ElementOverride> { [unknown] = new(Visible: false) }) })));
    }

    [TestMethod]
    public void AnimationState_AndItsOverrides_DrawTheSame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape shape = AnimatedSceneProbe.AddFilled(slide.Shapes.Shapes, 100, 100, 60, 40);
        SlideAnimationState state = AnimatedSceneProbe.State((shape, new TargetAnimationState { Opacity = 0.5, ScaleX = 2 }));

        string expected = TestSceneEnvironment.Text(scene.BuildSlide(0, new RenderOptions { AnimationState = state }));

        string rest = TestSceneEnvironment.Text(scene.BuildSlide(0));
        Assert.IsFalse(rest == expected, "The state changes the page.");
        Assert.AreEqual(expected, TestSceneEnvironment.Text(scene.BuildSlide(0, new RenderOptions { Overrides = SceneOverrides.FromAnimationState(slide, state) })));
    }

    [TestMethod]
    public void Override_AppliesOnTopOfTheAnimation()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 60, 40);
        SlideAnimationState state = AnimatedSceneProbe.State((shape, new TargetAnimationState { ScaleX = 2, ScaleY = 2 }));

        ScenePage page = scene.BuildSlide(0, Options((shape, new ElementOverride(Transform: Matrix3x2.CreateTranslation(10, 0)))) with { AnimationState = state });

        AssertBounds(page, shape, 80, 80, 120, 80);
    }

    [TestMethod]
    public void InvalidValues_AreRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new SceneOverrides(null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => SceneOverrides.Empty with { MediaTime = TimeSpan.FromTicks(-1) });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ElementOverride(Opacity: 1.5f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ElementOverride(Opacity: float.NaN));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new ElementOverride(Transform: Matrix3x2.CreateTranslation(float.NaN, 0)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new TextReveal(TextRevealUnit.Word, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new TextReveal((TextRevealUnit)9, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new TextReveal(TextRevealUnit.Word, 1, -0.1f));
    }

    internal static RenderOptions Options(params (Shape Shape, ElementOverride Change)[] shapes)
    {
        return new RenderOptions { Overrides = new SceneOverrides(shapes.ToDictionary(static entry => ElementRef.Of(entry.Shape), static entry => entry.Change)) };
    }

    private static void AssertBounds(ScenePage page, Shape shape, double x, double y, double width, double height)
    {
        PowerSharp.Primitives.Geometry.RectangleF bounds = page.Metrics.Find(ElementRef.Of(shape))!.GeometryBounds;
        Assert.AreEqual(x, bounds.X, 0.01);
        Assert.AreEqual(y, bounds.Y, 0.01);
        Assert.AreEqual(width, bounds.Width, 0.01);
        Assert.AreEqual(height, bounds.Height, 0.01);
    }
}
