// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class TimingCloneTests
{
    [TestMethod]
    [Requirement("FR-ANI-251")]
    [DataRow(false)]
    [DataRow(true)]
    public void AClonedSlide_HasItsOwnTimingAndTransition(bool isOther)
    {
        using Presentation presentation = TargetDeck.Create();
        using Presentation other = AnimationDeck.Load(AnimationDeck.Build(string.Empty));
        Slide slide = presentation.Slides[0];
        MediaAsset audio = presentation.Media.Add("RIFF1234WAVEfmt "u8.ToArray(), "audio/wav");
        slide.GetOrCreateTransition().Sound = new StartTransitionSound(audio.Data, "ding.wav");
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        sequence.AddEffect(slide.Shapes.FindById(2)!, fade, EffectTrigger.OnClick, new EffectOptions { Sound = new StartEffectSound(audio.Data, "ding.wav") }).TextBuild!.ShowByLevel();
        _ = slide.Timing!.AddInteractiveSequence(slide.Shapes.FindById(7)!).AddEffect(slide.Shapes.FindById(6)!, fade, EffectTrigger.OnClick);
        string before = EditDeck.Write(slide.Timing)!.ToString();

        Presentation target = isOther ? other : presentation;
        Slide clone = target.Slides.AddClone(slide);

        Assert.AreEqual(string.Empty, EditDeck.Difference(slide.Timing, clone.Timing));
        Assert.IsTrue(clone.Timing!.MainSequence.Effects.All(effect => ((ShapeTarget)effect.Target!).Resolve(clone).Shape == clone.Shapes.FindById(2)));
        Assert.AreSame(clone.Shapes.FindById(7), clone.Timing.InteractiveSequences[0].TriggerShape);

        // The clone changes alone.
        clone.Timing.MainSequence.Clear();
        ((PowerSharp.Shapes.AutoShape)clone.Shapes.FindById(2)!).TextBody!.RemoveParagraphAt(0);
        Assert.AreEqual(before, EditDeck.Write(slide.Timing)!.ToString());

        Slide again = target.Slides.AddClone(slide);
        int index = again.Index;
        using Presentation loaded = AnimationDeck.Load(AnimationDeck.Save(target));
        Assert.AreEqual(string.Empty, EditDeck.Difference(slide.Timing, loaded.Slides[index].Timing));
        Assert.AreEqual("ding.wav", ((StartTransitionSound)loaded.Slides[index].Transition!.Sound!).Name);
        Assert.IsTrue(loaded.Slides[index].Timing!.MainSequence.Effects.Any(effect => effect.Sound is StartEffectSound sound && sound.Audio == audio.Data));
        Assert.HasCount(1, loaded.Media.Where(asset => asset.Data == audio.Data));
    }
}
