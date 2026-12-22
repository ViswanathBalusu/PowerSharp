// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Transitions;

/// <summary>The effective transition and the transition of all slides (T20.02.07, FR-ANI-305, FR-ANI-308, FR-ANI-309).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-305")]
[Requirement("FR-ANI-308")]
[Requirement("FR-ANI-309")]
public sealed class EffectiveTransitionTests
{
    [TestMethod]
    public void TheFirstPageThatDeclaresOne_Counts()
    {
        using Presentation presentation = AnimationDeck.Create();
        Slide slide = presentation.Slides[0];
        EffectiveTransition none = slide.GetEffectiveTransition();
        Assert.AreEqual(SourceLevel.BuiltInDefault, none.Source);
        Assert.AreEqual(TransitionKind.None, none.Kind);
        Assert.IsTrue(none.AdvanceOnClick);

        slide.Layout!.Master!.GetOrCreateTransition().Set(TransitionKind.Wipe);
        Assert.AreEqual((SourceLevel.Master, TransitionKind.Wipe), (slide.GetEffectiveTransition().Source, slide.GetEffectiveTransition().Kind));
        slide.Layout.GetOrCreateTransition().Set(TransitionKind.Push);
        Assert.AreEqual((SourceLevel.Layout, TransitionKind.Push), (slide.GetEffectiveTransition().Source, slide.GetEffectiveTransition().Kind));
        slide.GetOrCreateTransition().AdvanceAfter = TimeSpan.FromSeconds(3);
        EffectiveTransition own = slide.GetEffectiveTransition();
        Assert.AreEqual((SourceLevel.Declared, TransitionKind.None), (own.Source, own.Kind));
        Assert.AreEqual(TimeSpan.FromSeconds(3), own.AdvanceAfter);
    }

    [TestMethod]
    public void Duration_ComesFromTheSpeed_UnlessItIsDeclared()
    {
        using Presentation presentation = AnimationDeck.Create();
        SlideTransition transition = presentation.Slides[0].GetOrCreateTransition();
        Assert.AreEqual(TimeSpan.Zero, transition.GetEffective().Duration);
        transition.Set(TransitionKind.Fade);
        Assert.AreEqual((TransitionSpeed.Fast, TimeSpan.FromSeconds(0.5)), (transition.GetEffective().Speed, transition.GetEffective().Duration));
        transition.Speed = TransitionSpeed.Medium;
        Assert.AreEqual(TimeSpan.FromSeconds(0.75), transition.GetEffective().Duration);
        transition.Speed = TransitionSpeed.Slow;
        Assert.AreEqual(TimeSpan.FromSeconds(1), transition.GetEffective().Duration);
        transition.Duration = TimeSpan.FromSeconds(4);
        Assert.AreEqual(TimeSpan.FromSeconds(4), transition.GetEffective().Duration);
    }

    [TestMethod]
    public void ApplyToAll_CopiesEverySetting_AlsoFromAnotherPresentation()
    {
        using Presentation source = AnimationDeck.Load(AnimationDeck.Build(
            AnimationDeck.Alternate(
                "p14",
                " spd=\"slow\" p14:dur=\"1500\" advClick=\"0\" advTm=\"9000\"",
                "<p14:gallery dir=\"r\"/><p:sndAc><p:stSnd><p:snd r:embed=\"rId20\" name=\"a.wav\"/></p:stSnd></p:sndAc>",
                " spd=\"slow\"",
                "<p:fade/>"),
            "<p:transition><p:cut/></p:transition>"));
        source.ApplyTransitionToAll(source.Slides[0].Transition!);
        using Presentation target = AnimationDeck.Create(3);
        target.ApplyTransitionToAll(source.Slides[0].Transition!);
        using Presentation savedSource = AnimationDeck.Load(AnimationDeck.Save(source));
        using Presentation savedTarget = AnimationDeck.Load(AnimationDeck.Save(target));
        foreach (Slide slide in savedSource.Slides.Concat(savedTarget.Slides))
        {
            SlideTransition transition = slide.Transition!;
            Assert.AreEqual(TransitionKind.Gallery, transition.Kind);
            Assert.AreEqual(new LeftRightOptions(LeftRightDirection.Right), transition.Options);
            Assert.AreEqual(TransitionSpeed.Slow, transition.Speed);
            Assert.AreEqual(TimeSpan.FromSeconds(1.5), transition.Duration);
            Assert.IsFalse(transition.AdvanceOnClick);
            Assert.AreEqual(TimeSpan.FromSeconds(9), transition.AdvanceAfter);
            Assert.AreEqual("a.wav", ((StartTransitionSound)transition.Sound!).Name);
        }
    }
}
