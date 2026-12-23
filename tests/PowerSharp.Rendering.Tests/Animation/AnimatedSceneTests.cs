// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

[TestClass]
[Requirement("RR-ANI-001")]
[Requirement("RR-ANI-002")]
[Requirement("RR-ANI-015")]
public sealed class AnimatedSceneTests
{
    [TestMethod]
    public void EmptyState_DrawsTheSlideAsDeclared()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "Box", 10, 20);
        string expected = TestSceneEnvironment.Text(scene.BuildSlide(0));

        Assert.AreEqual(expected, TestSceneEnvironment.Text(scene.BuildSlide(0, AnimatedSceneProbe.Options())));
        Assert.AreEqual(expected, TestSceneEnvironment.Text(scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState())))));
    }

    [TestMethod]
    [DataRow("invisible")]
    [DataRow("transparent")]
    [DataRow("filtered")]
    [DataRow("flat")]
    public void HiddenShape_IsLeftOutAndTheOthersStay(string reason)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape hidden = AnimatedSceneProbe.AddFilled(shapes, 100, 100, 100, 100);
        _ = AnimatedSceneProbe.AddFilled(shapes, 300, 100, 100, 100, red: 0, blue: 255);
        TargetAnimationState state = reason switch
        {
            "invisible" => new TargetAnimationState { IsVisible = false },
            "transparent" => new TargetAnimationState { Opacity = 0 },
            "filtered" => new TargetAnimationState { Filter = new FilterState(FilterKind.Wipe, FilterParameter.Left, null, 0, IsOut: false, 1) },
            _ => new TargetAnimationState { ScaleX = 0 },
        };

        ScenePage page = scene.BuildSlide(0, AnimatedSceneProbe.Options((hidden, state)));

        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.FillPath));
        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), image.At(150, 150));
        Assert.AreEqual(((byte)0, (byte)0, (byte)255), image.At(350, 150));
    }

    [TestMethod]
    public void ShapeOfTheLayoutWithTheSameId_StaysAsDeclared()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape own = AnimatedSceneProbe.AddFilled(slide.Shapes.Shapes, 100, 100, 100, 100);
        AutoShape inherited = AnimatedSceneProbe.AddFilled(slide.Layout!.Shapes.Shapes, 300, 100, 100, 100, red: 0, blue: 255);

        // All shapes of the layout are named, so that one of them has the ID of the box.
        var states = slide.Layout.Shapes.Shapes.Select(static shape => shape.Id).Append(own.Id).Distinct().ToDictionary(static id => id, static _ => new TargetAnimationState { IsVisible = false });
        ScenePage page = scene.BuildSlide(0, new RenderOptions { AnimationState = new SlideAnimationState(new TimelinePosition(0, TimeSpan.Zero), states, []) });

        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.IsTrue(states.ContainsKey(inherited.Id));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), image.At(150, 150));
        Assert.AreEqual(((byte)0, (byte)0, (byte)255), image.At(350, 150));
    }

    [TestMethod]
    public void Rendering_LeavesThePresentationAsItIs()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 100);
        string before = TestSceneEnvironment.Text(scene.BuildSlide(0));

        _ = scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { ScaleX = 2, Opacity = 0.5, Colors = new AnimatedColors(new(0, 255, 0, 255), null, null, null) })));

        Assert.AreEqual(before, TestSceneEnvironment.Text(scene.BuildSlide(0)));
    }

    [TestMethod]
    public void MasterAndLayoutPages_HaveNoAnimations()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        SlideLayout layout = scene.Presentation.Slides[0].Layout!;
        AutoShape shape = AnimatedSceneProbe.AddFilled(layout.Shapes.Shapes, 100, 100, 100, 100);

        Assert.AreEqual(TestSceneEnvironment.Text(scene.Build(layout)), TestSceneEnvironment.Text(scene.Build(layout, AnimatedSceneProbe.Options((shape, new TargetAnimationState { IsVisible = false })))));
    }
}
