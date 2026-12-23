// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Tests.Agent.Vision;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

[TestClass]
[Requirement("RR-ANI-014")]
[Requirement("FR-ANI-953")]
public sealed class AnimationVisionRenderTests
{
    [TestMethod]
    public void Position_ShowsTheStepAndTheMarksNameTheRunningEffects()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape first = VisionScene.AddBox(slide, "First", 100, 100, 200, 100);
        AutoShape second = VisionScene.AddBox(slide, "Second", 500, 100, 200, 100);
        AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(first, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick, new EffectOptions { Duration = TimeSpan.FromSeconds(2) });
        ElementRef effectRef = AnimationRefSteps.Of(effect, slide.Timing!);
        VisionRenderOptions options = new() { MarkScope = MarkScope.AllShapes };

        MarkMap before = scene.Render(options with { AnimationPosition = new TimelinePosition(0, TimeSpan.Zero) }).Marks;
        VisionImage running = scene.Render(options with { AnimationPosition = new TimelinePosition(1, TimeSpan.FromSeconds(1)) });
        MarkMap declared = scene.Render(options).Marks;

        // Before the click the first shape is not there, and has no mark.
        Assert.AreSequenceEqual(new[] { ElementRef.Of(second) }, before.Entries.Select(static entry => entry.Ref).ToArray());
        MarkMapEntry marked = running.Marks.Entries.Single(entry => entry.Ref == ElementRef.Of(first));
        Assert.AreSequenceEqual(new[] { effectRef }, marked.Effects.ToArray());
        Assert.IsEmpty(running.Marks.Entries.Single(entry => entry.Ref == ElementRef.Of(second)).Effects);
        Assert.Contains("\"effects\":[\"" + effectRef + "\"]", running.Marks.ToJson());
        Assert.HasCount(2, declared.Entries);
        Assert.DoesNotContain("\"effects\"", declared.ToJson());
    }

    [TestMethod]
    public void Position_ReplacesTheStateOfTheRenderOptions()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Slide slide = scene.Presentation.Slides[0];
        AutoShape shape = VisionScene.AddBox(slide, "First", 100, 100, 200, 100);
        _ = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        VisionRenderOptions options = new() { Marks = false, Render = AnimatedSceneProbe.Options((shape, new TargetAnimationState { IsVisible = false })) };

        VisionImage hidden = scene.Render(options);
        VisionImage shown = scene.Render(options with { AnimationPosition = new TimelinePosition(1, TimeSpan.FromMinutes(1)) });

        Assert.IsFalse(HasRed(hidden));
        Assert.IsTrue(HasRed(shown));
    }

    private static bool HasRed(VisionImage image)
    {
        using RasterImage pixels = VisionScene.Decode(image);
        return VisionScene.Pixel(pixels, (int)(pixels.Width * 200.0 / 960), (int)(pixels.Height * 150.0 / 540)) == (255, 0, 0);
    }
}
