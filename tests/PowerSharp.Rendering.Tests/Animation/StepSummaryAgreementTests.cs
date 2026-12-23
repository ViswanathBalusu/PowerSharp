// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>The steps of the deck view and the settled states of the timeline engine say the same about what is visible (FR-ANI-905).</summary>
[TestClass]
public sealed class StepSummaryAgreementTests
{
    [TestMethod]
    [DataRow(EffectTrigger.OnClick)]
    [DataRow(EffectTrigger.WithPrevious)]
    [DataRow(EffectTrigger.AfterPrevious)]
    public void AppearsAndHides_AsTheEngineEvaluatesThem(EffectTrigger follow)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        var shapes = new AutoShape[4];
        for (int i = 0; i < shapes.Length; i++)
        {
            shapes[i] = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(914400 * i), new Length(0), new Length(914400), new Length(914400)), "x");
        }

        MainSequence main = slide.GetOrCreateTiming().MainSequence;
        _ = main.AddEffect(shapes[0], Key("appear", EffectClass.Entrance), EffectTrigger.OnClick);
        _ = main.AddEffect(shapes[1], Key("fade", EffectClass.Entrance), follow);
        _ = main.AddEffect(shapes[0], Key("fade", EffectClass.Exit), EffectTrigger.OnClick);
        _ = main.AddEffect(shapes[2], Key("appear", EffectClass.Exit), follow);
        AnimationEffect hides = main.AddEffect(shapes[3], Key("growShrink", EffectClass.Emphasis), EffectTrigger.OnClick);
        hides.AfterAnimation = AfterAnimation.HideOnNextClick;
        _ = main.AddEffect(shapes[1], Key("fade", EffectClass.Exit), EffectTrigger.OnClick);

        System.Collections.Generic.Dictionary<uint, AnimationSteps> summary = AnimationStepSummary.Of(slide.Timing);
        System.Collections.Generic.IReadOnlyList<SlideAnimationState> states = SlideTimeline.Compile(slide).GetStepStates();

        for (int step = 0; step < states.Count; step++)
        {
            foreach (AutoShape shape in shapes)
            {
                bool told = summary.TryGetValue(shape.Id, out AnimationSteps at) ? step >= at.AppearsAt && !(step >= at.HiddenAt) : true;
                bool evaluated = !states[step].Shapes.TryGetValue(shape.Id, out TargetAnimationState? state) || state.IsVisible;
                Assert.AreEqual(evaluated, told, "Shape " + shape.Id + " at step " + step);
            }
        }
    }

    private static EffectPresetKey Key(string name, EffectClass effectClass)
    {
        return EffectPresets.FindByName(name, effectClass)!.Key;
    }
}
