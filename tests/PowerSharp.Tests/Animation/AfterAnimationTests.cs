// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using static PowerSharp.Tests.Animation.BuildDeck;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class AfterAnimationTests
{
    // The names give the kind (1 dim, 2 hide, 3 hide on the next click), the number of the effect, and the triggers of the effects.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-210")]
    [Requirement("FR-ANI-211")]
    [Requirement("FR-ANI-285")]
    public void EachKind_IsWrittenAsInPowerPoint()
    {
        Compare(24, static words => words switch
        {
            ["after", { } kind, "of", "text", "2"] => (slide, _) => Add(slide, 2, 2).AfterAnimation = Kind(kind),
            ["after", { } kind, "switched", "to", "2"] => (slide, _) =>
            {
                AnimationEffect effect = Add(slide, 2, 0);
                effect.AfterAnimation = Kind(kind);
                Show(effect, 2);
            }
            ,
            ["after", { } kind, "then", "0", "of", { } number, "in", .. var triggers] => (slide, preset) =>
            {
                AnimationEffect effect = Sequence(slide, triggers, preset)[Number(number) - 1];
                effect.AfterAnimation = Kind(kind);
                effect.AfterAnimation = AfterAnimation.None;
            }
            ,
            ["after", "1", "scheme", "of", "1", "in", "c"] => static (slide, preset) => Sequence(slide, ["c"], preset)[0].AfterAnimation = AfterAnimation.Dim(ColorSpec.FromScheme(SchemeColor.Hyperlink)),
            ["after", { } kind, "of", "1", "in", "c,", .. var edit] => (slide, preset) =>
            {
                IReadOnlyList<AnimationEffect> effects = Sequence(slide, edit[0] is "duration" or "add" ? ["c"] : ["c", "c"], preset);
                effects[0].AfterAnimation = Kind(kind);
                switch (edit[0])
                {
                    case "trigger":
                        effects[1].Trigger = EffectTrigger.WithPrevious;
                        break;
                    case "remove":
                        slide.Timing!.MainSequence.RemoveEffect(effects[1]);
                        break;
                    case "add":
                        _ = slide.Timing!.MainSequence.AddEffect(slide.Shapes.Shapes[1], preset, EffectTrigger.OnClick);
                        break;
                    default:
                        effects[0].Timing.Duration = TimeSpan.FromSeconds(2);
                        effects[0].Timing.Delay = TimeSpan.FromSeconds(1);
                        break;
                }
            }
            ,
            ["after", { } kind, "of", { } number, "in", .. var triggers] => (slide, preset) => Sequence(slide, triggers, preset)[Number(number) - 1].AfterAnimation = Kind(kind),
            _ => null,
        });
    }

    [TestMethod]
    [Requirement("FR-ANI-210")]
    public void AnAfterAnimation_IsReadBackAndTakenAway()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        var dim = AfterAnimation.Dim(ColorSpec.FromSrgb(1, 2, 3));
        AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick, new EffectOptions { AfterAnimation = dim });
        Assert.AreEqual(dim, effect.AfterAnimation);

        foreach (AfterAnimation after in new[] { AfterAnimation.HideOnNextClick, dim, AfterAnimation.HideAfterAnimation, AfterAnimation.None })
        {
            effect.AfterAnimation = after;
            Assert.AreEqual(after, effect.AfterAnimation);
            using Presentation loaded = Formats.Pptx.Animation.AnimationDeck.Load(Formats.Pptx.Animation.AnimationDeck.Save(presentation));
            Assert.AreEqual(after, loaded.Slides[0].Timing!.MainSequence.Effects[0].AfterAnimation);
        }

        long version = presentation.Version;
        effect.AfterAnimation = AfterAnimation.None;
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => effect.AfterAnimation = null!);
        Assert.AreEqual(version, presentation.Version);
        slide.Timing!.MainSequence.RemoveEffect(effect);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => effect.AfterAnimation = dim);
    }

    private static IReadOnlyList<AnimationEffect> Sequence(Slide slide, IReadOnlyList<string> triggers, EffectPresetKey preset)
    {
        return [.. triggers.Select((trigger, i) => slide.Timing!.MainSequence.AddEffect(slide.Shapes.Shapes[i], preset, trigger switch { "c" => EffectTrigger.OnClick, "w" => EffectTrigger.WithPrevious, _ => EffectTrigger.AfterPrevious }))];
    }

    private static AfterAnimation Kind(string number)
    {
        return number switch { "1" => AfterAnimation.Dim(ColorSpec.FromSrgb(255, 0, 0)), "2" => AfterAnimation.HideAfterAnimation, _ => AfterAnimation.HideOnNextClick };
    }
}
