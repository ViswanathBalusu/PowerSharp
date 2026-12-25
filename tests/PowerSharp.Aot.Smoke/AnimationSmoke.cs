// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Animation;
using PowerSharp.Shapes;
using PowerSharp.Smoke.Scenarios;
using PowerSharp.Transitions;

namespace PowerSharp.Aot.Smoke;

/// <summary>The animation step of the NativeAOT smoke app (T20.29.05, NFR-ANI-009): an animated deck is loaded, changed, evaluated, composed and saved.</summary>
internal static class AnimationSmoke
{
    public static bool Run(ISmokeHost host)
    {
        using var file = new MemoryStream();
        using (var created = Presentation.Create())
        {
            Slide first = created.Slides.Add(created.Layouts[^1]);
            _ = first.GetOrCreateTiming().MainSequence.AddEffect(AddBox(first, 40), EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
            created.Save(file, DocumentFormat.Pptx);
        }

        using var presentation = Presentation.Load(file.ToArray());
        Slide slide = presentation.Slides[0];
        AnimationEffect added = slide.GetOrCreateTiming().MainSequence.AddEffect(AddBox(slide, 240), EffectPresets.FindByName("flyIn", EffectClass.Entrance)!.Key, EffectTrigger.AfterPrevious);
        slide.GetOrCreateTransition().Set(TransitionKind.Push);

        var timeline = SlideTimeline.Compile(slide);
        int frames = timeline.EnumerateFrames(new FrameEnumerationOptions { FramesPerSecond = 10 }).Count();
        SlideAnimationState state = timeline.Evaluate(new TimelinePosition(1, (added.Timing.Duration ?? TimeSpan.Zero) / 2));
        using var session = RenderSession.Create(presentation, new RenderOptions { AnimationState = state });
        Graphics.DisplayList page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList;
        Graphics.DisplayList frame = TransitionComposer.Compose(slide.GetEffectiveTransition(), 0.5, page, page);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        using var saved = Presentation.Load(output.ToArray());
        int effects = saved.Slides[0].Timing?.MainSequence.Effects.Count ?? 0;
        host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"animation: {effects} effects, {saved.Slides[0].Transition?.Kind}, {frames} frames, {state.Shapes.Count} animated shapes, {frame.CommandCount} commands"));
        return effects == 2 && saved.Slides[0].Transition?.Kind == TransitionKind.Push && frames > 1 && state.Shapes.Count == 2 && frame.CommandCount > 0;
    }

    private static AutoShape AddBox(Slide slide, double left)
    {
        return slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(left), Length.FromPoints(100), Length.FromPoints(150), Length.FromPoints(60)), "Animated");
    }
}
