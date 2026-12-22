// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>Removing and moving effects (T20.11.04).</summary>
[TestClass]
[Requirement("FR-ANI-147")]
[Requirement("FR-ANI-148")]
[Requirement("FR-ANI-149")]
public sealed class SequenceEditTests
{
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow("remove", 11)]
    [DataRow("move", 20)]
    public void AnEdit_GivesWhatPowerPointWrote(string command, int atLeast)
    {
        EditDeck.Compare(command, atLeast);
    }

    [TestMethod]
    public void RemovingTheEffectsOfAShape_LeavesTheOthersWithTheirBuilds()
    {
        using Presentation presentation = Create(out MainSequence sequence, out Shape first, out Shape second);
        _ = sequence.AddEffect(first, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        AnimationEffect other = sequence.AddEffect(second, EffectPresets.Resolve(EffectType.Wipe), EffectTrigger.AfterPrevious);
        _ = sequence.AddEffect(first, EffectPresets.Resolve(EffectType.Spin), EffectTrigger.WithPrevious);
        SlideTiming timing = presentation.Slides[0].Timing!;
        Assert.HasCount(3, timing.Builds);
        long version = presentation.Version;

        sequence.RemoveEffects(first);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(other, sequence.Effects.Single());
        Assert.AreEqual(EffectTrigger.AfterPrevious, other.Trigger);
        Assert.AreEqual(second.Id, timing.Builds.Single().ShapeId);

        sequence.Clear();
        Assert.IsEmpty(timing.Builds);
        Assert.IsNull(sequence.Node);
        version = presentation.Version;
        sequence.Clear();
        sequence.RemoveEffects(first);
        Assert.AreEqual(version, presentation.Version, "There is nothing left to remove.");
    }

    [TestMethod]
    public void AnEffect_MovesToAnotherSequenceAndBack()
    {
        using Presentation presentation = Create(out MainSequence sequence, out Shape first, out Shape second);
        AnimationEffect effect = sequence.AddEffect(first, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        SlideTiming timing = presentation.Slides[0].Timing!;
        InteractiveSequence interactive = timing.AddInteractiveSequence(second);
        uint id = effect.Node.Timing.Id;

        effect.MoveTo(interactive, 0);

        Assert.AreEqual(interactive, effect.Sequence);
        Assert.IsEmpty(sequence.Effects);
        Assert.IsNull(sequence.Node);
        Assert.AreEqual(id, effect.Node.Timing.Id);
        Assert.HasCount(1, timing.Builds);

        effect.MoveTo(sequence, 0);
        Assert.AreEqual(effect, sequence.Effects.Single());
        Assert.IsEmpty(timing.InteractiveSequences);
    }

    [TestMethod]
    public void APlaceThatDoesNotExist_IsRefused()
    {
        using Presentation presentation = Create(out MainSequence sequence, out Shape first, out _);
        AnimationEffect effect = sequence.AddEffect(first, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        _ = sequence.AddEffect(first, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.MoveEffect(effect, 2));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.MoveEffect(effect, -1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => effect.MoveTo(presentation.Slides[1].GetOrCreateTiming().MainSequence, 0));
        sequence.MoveEffect(effect, 0);
        Assert.AreEqual(effect, sequence.Effects[0]);
        Assert.IsLessThanOrEqualTo(version + 1, presentation.Version);
    }

    // The time that a file has between two groups stays when something else changes.
    [TestMethod]
    [Requirement("FR-ANI-262")]
    public void AGapOfTheFile_Stays()
    {
        using Presentation presentation = Create(out MainSequence sequence, out Shape first, out _);
        EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
        AnimationEffect effect = sequence.AddEffect(first, fade, EffectTrigger.OnClick);
        AnimationEffect after = sequence.AddEffect(first, fade, EffectTrigger.AfterPrevious);
        var group = (TimeNode)after.Node.Parent!;
        EffectNodes.SetDelay(group, 800);

        effect.Timing.Duration = TimeSpan.FromSeconds(1);
        Assert.AreEqual(1300, EffectNodes.DelayOf(group), "It was 300 ms after the end, and still is.");
        _ = sequence.AddEffect(first, fade, EffectTrigger.OnClick);
        Assert.AreEqual(1300, EffectNodes.DelayOf(group));
    }

    private static Presentation Create(out MainSequence sequence, out Shape first, out Shape second)
    {
        Presentation presentation = TargetDeck.Create();
        sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        first = presentation.Slides[0].Shapes.FindById(2)!;
        second = presentation.Slides[0].Shapes.FindById(4)!;
        return presentation;
    }
}
