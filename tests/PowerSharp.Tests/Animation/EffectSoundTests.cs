// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class EffectSoundTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-212")]
    [Requirement("FR-ANI-285")]
    public void SoundsOfPowerPoint_AreReadAndWrittenAgain()
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-builds");
        Slide[] slides = [.. presentation.Slides.Where(static slide => slide.Name!.StartsWith("sound", StringComparison.Ordinal))];
        Assert.HasCount(6, slides);
        foreach (Slide slide in slides)
        {
            XElement expected = EditDeck.Write(slide.Timing)!;
            string found = string.Empty;
            foreach (AnimationEffect effect in slide.Timing!.MainSequence.Effects)
            {
                EffectSound? sound = effect.Sound;
                found += sound switch { StartEffectSound start => start.Name + (start.BuiltIn ? " built in" : ""), StopPreviousEffectSound => "stop", _ => "" };
                effect.Sound = null;
                Assert.IsNull(effect.Sound);
                Assert.IsFalse(sound is not null && EditDeck.Difference(expected, slide.Timing).Length == 0);
                effect.Sound = sound;
            }

            Assert.AreEqual(slide.Name!.Contains("start", StringComparison.Ordinal) ? "tone-a.wav" : slide.Name.Contains("stop", StringComparison.Ordinal) ? "stop" : "", found, slide.Name);
            Assert.AreEqual(string.Empty, EditDeck.Difference(expected, slide.Timing), slide.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-ANI-212")]
    [Requirement("FR-ANI-213")]
    public void ANewSound_IsStoredOnce_AndReadBack()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        MediaAsset audio = presentation.Media.Add("RIFF1234WAVEfmt "u8.ToArray(), "audio/wav");
        var sound = new StartEffectSound(audio.Data, "Applause", builtIn: true);
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        AnimationEffect first = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick, new EffectOptions { Sound = sound, AfterAnimation = AfterAnimation.HideAfterAnimation });
        AnimationEffect second = sequence.AddEffect(slide.Shapes.FindById(7)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        second.Sound = new StopPreviousEffectSound();
        sequence.AddEffect(slide.Shapes.FindById(7)!, EffectPresets.Resolve(EffectType.Spin), EffectTrigger.OnClick).Sound = sound;
        Assert.IsInstanceOfType<MediaTimeNode>(first.Node.Timing.SubNodes[0]);

        byte[] saved = AnimationDeck.Save(presentation);
        using Presentation loaded = AnimationDeck.Load(saved);
        IReadOnlyList<AnimationEffect> effects = loaded.Slides[0].Timing!.MainSequence.Effects;

        Assert.AreEqual(sound, effects[0].Sound);
        Assert.AreEqual(AfterAnimation.HideAfterAnimation, effects[0].AfterAnimation);
        Assert.IsInstanceOfType<StopPreviousEffectSound>(effects[1].Sound);
        Assert.AreEqual(sound, effects[2].Sound);
        // The deck has one of its own already.
        Assert.AreEqual(2, AnimationDeck.Text(saved, "/ppt/slides/_rels/slide1.xml.rels").Split("/audio\"").Length - 1);
    }

    [TestMethod]
    [Requirement("FR-ANI-213")]
    public void ABuiltInName_WithoutAudio_IsRefused()
    {
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(static () => new StartEffectSound(default, "Applause", builtIn: true));
        StringAssert.Contains(error.Message, "Applause", StringComparison.Ordinal);
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new StartEffectSound(default, null!));
    }
}
