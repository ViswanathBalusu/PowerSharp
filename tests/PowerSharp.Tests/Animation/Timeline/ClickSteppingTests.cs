// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>States after clicks (T20.19.01, FR-ANI-423).</summary>
[TestClass]
public sealed class ClickSteppingTests
{
    [TestMethod]
    public void Evaluate_EarlierStepsAreOverAndTheStepRuns()
    {
        // Three clicks: the box comes, it moves and then the button comes, the box goes.
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.FadeIn(10, 500)),
            TimelineDeck.ClickGroups(TimelineDeck.After(0, TimelineDeck.Effect(11, TimelineDeck.Move(1000), "emph", 0)), TimelineDeck.After(1000, TimelineDeck.FadeIn(12, 500, shape: TimelineDeck.Button))),
            TimelineDeck.Click(TimelineDeck.FadeOut(13, 500))));

        Assert.AreEqual(3, timeline.ClickCount);
        Assert.AreEqual("0 500 1500 500", string.Join(" ", Enumerable.Range(0, 4).Select(step => timeline.GetStepDuration(step).Milliseconds)));

        Assert.IsFalse(timeline.At(0, 0).IsVisible);
        Assert.AreEqual(0.5, timeline.At(1, 250).Filter!.Progress);

        // The second step starts with the box there and without a filter, even when the first one was asked for a moment before its end.
        TargetAnimationState box = timeline.At(2, 250);
        Assert.IsTrue(box.IsVisible);
        Assert.IsNull(box.Filter);
        Assert.AreEqual(0.1, box.Offset.X, 1e-12);
        Assert.IsFalse(timeline.At(2, 999, TimelineDeck.Button).IsVisible);
        Assert.AreEqual(0.5, timeline.At(2, 1250, TimelineDeck.Button).Filter!.Progress);

        // The last one starts where the second one ended.
        Assert.AreEqual(0.4, timeline.At(3, 0).Offset.X, 1e-12);
        Assert.IsTrue(timeline.At(3, 0, TimelineDeck.Button).IsVisible);
        Assert.IsFalse(timeline.At(3, 1_000_000).IsVisible);
        Assert.IsTrue(timeline.At(3, 1_000_000, TimelineDeck.Button).IsStatic);
    }

    [TestMethod]
    public void Evaluate_InAnyOrder_GivesTheSame()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10)), TimelineDeck.Click(TimelineDeck.Effect(11, TimelineDeck.Move(1000), "emph", 0))));
        TargetAnimationState late = timeline.At(2, 700);
        TargetAnimationState early = timeline.At(1, 100);

        Assert.AreEqual(early, timeline.At(1, 100));
        Assert.AreEqual(late, timeline.At(2, 700));
    }

    [TestMethod]
    [DataRow("team-authored/animations-chart-builds")]
    [DataRow("team-authored/animations-effects")]
    [DataRow("team-authored/animations-emphasis")]
    [DataRow("team-authored/animations-entrance")]
    [DataRow("team-authored/animations-exit")]
    [DataRow("team-authored/animations-paragraphs")]
    [DataRow("team-authored/animations-paths")]
    [DataRow("team-authored/animations-playback")]
    [DataRow("team-authored/animations-repeats")]
    [DataRow("team-authored/animations-sequences")]
    [DataRow("team-authored/animations-shape-edits")]
    [DataRow("team-authored/animations-structures")]
    public void ClickCount_IsTheNumberOfClickEffectsInFilesOfPowerPoint(string id)
    {
        using Presentation presentation = BuildDeck.Load(id);
        Slide[] slides = [.. presentation.Slides.Where(static slide => slide.Timing is { IsCanonical: true })];

        string[] problems = [.. slides.Select(static slide => (slide.Name, Expected: slide.Timing!.MainSequence.Effects.Count(static effect => effect.Trigger == EffectTrigger.OnClick), Actual: SlideTimeline.Compile(slide).ClickCount))
            .Where(static found => found.Expected != found.Actual).Select(static found => FormattableString.Invariant($"{found.Name}: {found.Actual} clicks and not {found.Expected}"))];

        Assert.AreEqual(string.Empty, string.Join("\n", problems));
        Assert.IsNotEmpty(slides);
    }
}
