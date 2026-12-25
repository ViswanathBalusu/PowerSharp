// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Animation.BuildDeck;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class TextBuildSwitchTests
{
    // Every pair of the seven builds, on a text with five levels.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-191")]
    public void EachSwitch_MakesWhatPowerPointMakes()
    {
        Compare(42, static words => words is ["switch", { Length: 1 } from, "to", { Length: 1 } to]
            ? (slide, preset) =>
            {
                AnimationEffect effect = Add(slide, 2, Number(from));
                Show(effect, Number(to));
            }
        : null);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-190")]
    [Requirement("FR-ANI-191")]
    public void ABuild_KeepsPresetTimingAndTriggerOfItsFirstEffect()
    {
        Compare(38, static words => words switch
        {
            ["text", var kind, "trigger", var trigger] => (slide, _) => Add(slide, 2, Number(kind), Trigger(trigger)),
            ["textbox", { } kind] => (slide, _) => Add(slide, 3, Number(kind)),
            ["textbox", { } kind, "trigger", { } trigger] => (slide, _) => Add(slide, 3, Number(kind), Trigger(trigger)),
            ["deep", "textbox", { } kind] => (slide, _) => Add(slide, 3, Number(kind)),
            ["deep" or "blank" or "spin" or "path", { Length: 1 } kind] => (slide, preset) => Add(slide, 2, Number(kind), preset: preset),
            ["exit", { } kind] => (slide, preset) => Add(slide, 2, Number(kind), preset: preset),
            ["exit", { } kind, "trigger", { } trigger] => (slide, preset) =>
            {
                _ = Add(slide, 4, 0);
                _ = Add(slide, 2, Number(kind), Trigger(trigger), EffectPresets.Resolve(EffectType.Fade, effectClass: EffectClass.Exit));
            }
            ,
            ["switch", "0", "to", "2", "with"] => static (slide, preset) =>
            {
                _ = Add(slide, 4, 0);
                _ = Add(slide, 2, 2, EffectTrigger.WithPrevious);
            }
            ,
            ["switch", "2", "to", "0", "after"] => static (slide, _) => Show(Add(slide, 2, 2, EffectTrigger.AfterPrevious), 0),
            ["switch", "0", "to", "2", "between"] => static (slide, preset) =>
            {
                _ = Add(slide, 4, 0);
                AnimationEffect wipe = Add(slide, 2, 0, EffectTrigger.AfterPrevious, EffectPresets.Resolve(EffectType.Wipe, EffectSubtype.Left), new EffectOptions { Duration = TimeSpan.FromMilliseconds(800), Delay = TimeSpan.FromMilliseconds(200) });
                _ = Add(slide, 5, 0, EffectTrigger.WithPrevious);
                Show(wipe, 2);
            }
            ,
            ["second", "group", "2"] => static (slide, preset) =>
            {
                _ = Add(slide, 2, 0);
                _ = Add(slide, 2, 2, preset: EffectPresets.Resolve(EffectType.Spin));
            }
            ,
            _ => null,
        });
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-193")]
    [Requirement("FR-ANI-194")]
    [Requirement("FR-ANI-195")]
    public void BackgroundOrderAndTime_ChangeAsInPowerPoint()
    {
        Compare(14, static words => words switch
        {
            ["background", { } on, "of", { } kind] => (slide, _) => SetBackground(Add(slide, 2, Number(kind)), on != "0"),
            ["background", "0", "again", "of", { } kind] => (slide, preset) =>
            {
                AnimationEffect effect = Add(slide, 2, Number(kind));
                SetBackground(effect, true);
                effect.TextBuild!.AnimateBackground = false;
            }
            ,
            ["reverse", "of", { } kind] => (slide, _) => Add(slide, 2, Number(kind)).TextBuild!.Reverse = true,
            ["exit", { } kind, "reverse"] => (slide, _) => Add(slide, 2, Number(kind), preset: EffectPresets.Resolve(EffectType.Fade, effectClass: EffectClass.Exit)).TextBuild!.Reverse = true,
            ["advance", { } kind] => (slide, preset) => Add(slide, 2, Number(kind), preset: preset, options: new EffectOptions { Duration = TimeSpan.FromMilliseconds(500) }).TextBuild!.AutoAdvance = TimeSpan.FromSeconds(1.5),
            _ => null,
        });

        // PowerPoint writes that the background was chosen also when it stays as it was.
        static void SetBackground(AnimationEffect effect, bool isAnimated)
        {
            ShapeTextBuild build = effect.TextBuild!;
            build.AnimateBackground = !isAnimated;
            build.AnimateBackground = isAnimated;
        }
    }

    [TestMethod]
    public void AReversedBuild_KeepsTheEffectsOfItsParagraphs()
    {
        using Presentation presentation = TargetDeck.Create();
        AnimationEffect effect = First(presentation);
        ShapeTextBuild build = effect.TextBuild!;
        build.ShowByLevel();
        build.Effects[1].Timing.Duration = TimeSpan.FromSeconds(2);
        build.Effects[2].Trigger = EffectTrigger.AfterPrevious;

        build.Reverse = true;

        Assert.AreEqual("3-3 2-2 1-1 0-0", TargetDeck.Ranges(presentation));
        CollectionAssert.AreEqual(new double?[] { 0.5, 0.5, 2, 0.5 }, build.Effects.Select(static one => one.Timing.Duration?.TotalSeconds).ToArray());
        Assert.IsTrue(build.Effects.All(static one => one.Trigger == EffectTrigger.OnClick));

        build.AutoAdvance = TimeSpan.FromSeconds(1);
        Assert.IsTrue(build.Effects.All(static one => one.Trigger == EffectTrigger.AfterPrevious && one.Timing.Delay == TimeSpan.FromSeconds(1)));
        build.AutoAdvance = null;
        Assert.IsTrue(build.Effects.All(static one => one.Trigger == EffectTrigger.OnClick && one.Timing.Delay == TimeSpan.Zero));
    }

    [TestMethod]
    public void WhatCannotBeBuilt_ChangesNothing()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        ShapeTextBuild text = First(presentation).TextBuild!;
        ShapeTextBuild empty = slide.Timing!.MainSequence.AddEffect(slide.Shapes.FindById(4)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick).TextBuild!;
        ShapeTextBuild custom = slide.Timing.MainSequence.AddEffect(TargetDeck.Text(presentation).Paragraphs[1], EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick).TextBuild!;
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.ShowByLevel(0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.ShowByLevel(6));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.AutoAdvance = TimeSpan.FromSeconds(-1));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => text.AnimateBackground = true, "The shape has no fill and no line.");
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => empty.ShowByLevel());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => custom.Reverse = true);
        Assert.AreEqual(TextBuildKind.Custom, custom.Kind);
        Assert.AreEqual(version, presentation.Version);

        custom.ShowByLevel(2);
        Assert.AreEqual((TextBuildKind.ByLevel, 2, 4), (custom.Kind, custom.Level, custom.Effects.Count));
        slide.Timing.MainSequence.Clear();
        _ = Assert.ThrowsExactly<InvalidOperationException>(text.ShowAsOneObject);
    }

    private static AnimationEffect First(Presentation presentation)
    {
        return presentation.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(presentation.Slides[0].Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
    }
}
