// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>T30.22.03: the frames between two slides.</summary>
[TestClass]
[Requirement("FR-WEB-326")]
public sealed class TransitionFrameRendererTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Generate_Transition_IsComposedOfTheLastAndTheFirstLook(bool reducedMotion)
    {
        using TestSceneEnvironment scene = CreatePush();
        FrameGenerationOptions options = FrameShow.Lists with { ReducedMotion = reducedMotion };
        IReadOnlyList<SlideAnimationPlayer> players = FrameGenerator.CreatePlayers(scene.Presentation, options);
        using SlideAnimationPlayer outgoing = players[0];
        using SlideAnimationPlayer incoming = players[1];
        DisplayList before = outgoing.GetDisplayList(outgoing.Duration);
        DisplayList after = incoming.GetDisplayList(TimeSpan.Zero);
        var compose = new TransitionComposeOptions { ReducedMotion = reducedMotion };

        RenderedFrame[] frames = [.. FrameGenerator.Generate(scene.Presentation, options).Where(static frame => frame.Phase == FramePhase.Transition)];

        Assert.HasCount(10, frames);
        for (int i = 0; i < frames.Length; i++)
        {
            Assert.AreEqual(i / 10.0, frames[i].State.TransitionProgress!.Value, 1e-9);
            DisplayList expected = TransitionComposer.Compose(incoming.Timeline.Transition, frames[i].State.TransitionProgress!.Value, before, after, compose);
            Assert.AreEqual(DisplayListTextWriter.ToText(expected), DisplayListTextWriter.ToText(frames[i].DisplayList!));
        }
    }

    [TestMethod]
    public void Generate_OutgoingSlideWithAnExit_LeavesWithoutTheShape()
    {
        using TestSceneEnvironment scene = CreatePush();

        // The red box of the first slide goes out on a click. Without animations it is still there.
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), FirstOfTheTransition(FrameShow.Options));
        Assert.AreEqual(((byte)255, (byte)0, (byte)0), FirstOfTheTransition(FrameShow.Options with { AnimateShapes = false }));

        (byte Red, byte Green, byte Blue) FirstOfTheTransition(FrameGenerationOptions options)
        {
            (byte Red, byte Green, byte Blue)? color = null;
            foreach (RenderedFrame frame in FrameGenerator.Generate(scene.Presentation, options))
            {
                using (frame)
                {
                    color ??= frame.Phase == FramePhase.Transition ? frame.Image!.At(20, 27) : null;
                }
            }

            return color!.Value;
        }
    }

    [TestMethod]
    public void Generate_TransitionOfTheFirstSlide_ComesOutOfBlack()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        FrameShow.Come(scene.Presentation.Slides[0], TransitionKind.Fade, 1000);
        var grays = new List<int>();

        foreach (RenderedFrame frame in FrameGenerator.Generate(scene.Presentation, FrameShow.Options))
        {
            using (frame)
            {
                grays.Add(frame.Image!.At(48, 27).Red);
            }
        }

        Assert.HasCount(11, grays);
        Assert.AreEqual(0, grays[0]);
        Assert.AreEqual(255, grays[10]);
        Assert.AreSequenceEqual(grays.Order().ToArray(), grays.ToArray());
    }

    [TestMethod]
    public void Generate_Morph_MovesTheShape()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        SlideCollection slides = scene.Presentation.Slides;
        AnimatedSceneProbe.AddFilled(slides[0].Shapes.Shapes, 0, 0, 200, 540).Name = "!!box";
        AnimatedSceneProbe.AddFilled(slides[1].Shapes.Shapes, 760, 0, 200, 540).Name = "!!box";
        FrameShow.Come(slides[1], TransitionKind.Morph, 1000);

        using RenderedFrame middle = GetAt(scene.Presentation, 25);

        // After half the time a morph has done two thirds of the way: the center of the box is at 100 + 760 * 2 / 3 = 607 of 960 points.
        Assert.AreEqual(FramePhase.Transition, middle.Phase);
        Assert.AreEqual(((byte)255, (byte)0, (byte)0), middle.Image!.At(60, 27));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), middle.Image!.At(40, 27));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), middle.Image!.At(80, 27));
    }

    [TestMethod]
    public void Generate_WithoutTransitions_HasNoneOfTheirFrames()
    {
        using TestSceneEnvironment scene = CreatePush();

        Assert.IsFalse(FrameGenerator.Generate(scene.Presentation, FrameShow.Lists with { IncludeTransitions = false }).Any(static frame => frame.Phase == FramePhase.Transition));
    }

    // Two slides: a red box goes out on a click, then a green one is pushed in for a second.
    private static TestSceneEnvironment CreatePush()
    {
        var scene = new TestSceneEnvironment(slides: 2);
        SlideCollection slides = scene.Presentation.Slides;
        AutoShape red = AnimatedSceneProbe.AddFilled(slides[0].Shapes.Shapes, 0, 0, 480, 540);
        FrameShow.Animate(slides[0], red, EffectType.Fade, EffectClass.Exit);
        _ = AnimatedSceneProbe.AddFilled(slides[1].Shapes.Shapes, 480, 0, 480, 540, 0, 255);
        FrameShow.Come(slides[1], TransitionKind.Push, 1000);
        return scene;
    }

    private static RenderedFrame GetAt(Presentation presentation, long index)
    {
        foreach (RenderedFrame frame in FrameGenerator.Generate(presentation, FrameShow.Options))
        {
            if (frame.Index == index)
            {
                return frame;
            }

            frame.Dispose();
        }

        throw new AssertFailedException("The show has no such frame.");
    }
}
