// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>A change of a trigger puts the effects into other groups (T20.11.03).</summary>
[TestClass]
[Requirement("FR-ANI-150")]
[Requirement("FR-ANI-262")]
public sealed class TriggerChangeTests
{
    // Every trigger to every other, at every place of "c w a c w a", and of the first effect of a slide.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void AChange_GivesWhatPowerPointWrote()
    {
        EditDeck.Compare("trigger", 20);
    }

    [TestMethod]
    [DataRow(EffectTrigger.OnClick, EffectTrigger.OnClick, "0 | 0,500")]
    [DataRow(EffectTrigger.OnClick, EffectTrigger.WithPrevious, "0,500")]
    [DataRow(EffectTrigger.OnClick, EffectTrigger.AfterPrevious, "0,500,1000")]
    [DataRow(EffectTrigger.WithPrevious, EffectTrigger.OnClick, "0 | 0,500")]
    [DataRow(EffectTrigger.WithPrevious, EffectTrigger.WithPrevious, "0,500")]
    [DataRow(EffectTrigger.WithPrevious, EffectTrigger.AfterPrevious, "0,500,1000")]
    [DataRow(EffectTrigger.AfterPrevious, EffectTrigger.OnClick, "0 | 0,500")]
    [DataRow(EffectTrigger.AfterPrevious, EffectTrigger.WithPrevious, "0,500")]
    [DataRow(EffectTrigger.AfterPrevious, EffectTrigger.AfterPrevious, "0,500,1000")]
    public void EachFromAndTo_MovesTheGroupsAfterIt(EffectTrigger from, EffectTrigger to, string expected)
    {
        using Presentation presentation = TargetDeck.Create();
        Shape shape = presentation.Slides[0].Shapes.FindById(2)!;
        MainSequence sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        _ = sequence.AddEffect(shape, fade, EffectTrigger.OnClick);
        AnimationEffect effect = sequence.AddEffect(shape, fade, from);
        AnimationEffect last = sequence.AddEffect(shape, fade, EffectTrigger.AfterPrevious);
        long version = presentation.Version;

        effect.Trigger = to;

        Assert.AreEqual(to, effect.Trigger);
        Assert.AreEqual(EffectTrigger.AfterPrevious, last.Trigger);
        Assert.AreEqual(from == to ? version : version + 1, presentation.Version);
        Assert.AreEqual(expected, Groups(sequence));
        Assert.IsTrue(presentation.Slides[0].Timing!.IsCanonical);
    }

    private static string Groups(MainSequence sequence)
    {
        return string.Join(" | ", sequence.Node!.Children.Select(static click => string.Join(',', click.Children.Select(static group => group.Timing.StartConditions[0].Delay))));
    }
}
