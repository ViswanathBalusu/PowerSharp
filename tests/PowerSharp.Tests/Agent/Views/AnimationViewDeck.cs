// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>A slide with three shapes: entrance, emphasis, exit and motion path effects, a trigger sequence and a push transition.</summary>
internal sealed class AnimationViewDeck : IDisposable
{
    public AnimationViewDeck()
    {
        Presentation = Presentation.Create();
        Slide = Presentation.Slides.Add(Presentation.Masters[0].Layouts[6]);
        First = Add("Secret document text", 0);
        Second = Add("second", 1);
        Button = Add("button", 2);
        SlideTiming timing = Slide.GetOrCreateTiming();
        _ = timing.MainSequence.AddEffect(First, Named("fly"), EffectTrigger.OnClick);
        _ = timing.MainSequence.AddEffect(First, Named("growShrink", EffectClass.Emphasis), EffectTrigger.AfterPrevious);
        _ = timing.MainSequence.AddEffect(Second, Named("pathDown", EffectClass.MotionPath), EffectTrigger.OnClick);
        _ = timing.MainSequence.AddEffect(First, Named("fade", EffectClass.Exit), EffectTrigger.OnClick);
        _ = timing.AddInteractiveSequence(Button).AddEffect(Second, Named("appear"), EffectTrigger.OnClick);
        SlideTransition transition = Slide.GetOrCreateTransition();
        transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Left));
        transition.AdvanceAfter = TimeSpan.FromSeconds(5);
    }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public AutoShape First { get; }

    public AutoShape Second { get; }

    public AutoShape Button { get; }

    public static EffectPresetKey Named(string name, EffectClass effectClass = EffectClass.Entrance)
    {
        return EffectPresets.FindByName(name, effectClass)!.Key;
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }

    private AutoShape Add(string text, int place)
    {
        return Slide.Shapes.Shapes.AddAutoShape(
            PresetShape.Rectangle, new Rect2D(new Length(914400 * place), new Length(0), new Length(914400), new Length(914400)), text);
    }
}
