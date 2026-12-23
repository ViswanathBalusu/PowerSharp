// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>A click before the effects of the click before are over (T20.16.04, FR-ANI-404).</summary>
[TestClass]
public sealed class SeekOnClickTests
{
    private static readonly SlideTimeline s_timeline = TimelineDeck.Compile(TimelineDeck.Timing(
        TimelineDeck.ClickGroups(TimelineDeck.After(0, TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0)), TimelineDeck.After(1000, TimelineDeck.FadeIn(11, 500, shape: TimelineDeck.Button))),
        TimelineDeck.Click(TimelineDeck.Effect(12, TimelineDeck.Anim("ppt_y", 400, frames: [(0, "#ppt_y"), (100000, "#ppt_y+0.1")]), "emph", 0))));

    private static TimelineInput After(params int[] milliseconds)
    {
        return new TimelineInput { StepDurations = [.. milliseconds.Select(static time => TimeSpan.FromMilliseconds(time))] };
    }

    [TestMethod]
    public void EarlyClick_TakesWhatRunsToItsEnd()
    {
        TimelineInput input = After(0, 250);

        // Before the click the move is a quarter of its way, and the button is not there yet.
        Assert.AreEqual(0.1, s_timeline.At(1, 250, input: input).Offset.X, 1e-12);
        Assert.IsFalse(s_timeline.At(1, 250, TimelineDeck.Button, input).IsVisible);

        // The click gives the move its end value, and the group that was still to come happened too.
        TargetAnimationState box = s_timeline.At(2, 0, input: input);
        Assert.AreEqual(0.4, box.Offset.X, 1e-12);
        Assert.AreEqual(0, box.Offset.Y);
        TargetAnimationState button = s_timeline.At(2, 0, TimelineDeck.Button, input);
        Assert.IsTrue(button.IsVisible);
        Assert.AreEqual(1, button.Opacity);
        Assert.IsNull(button.Filter);
        Assert.AreEqual(0.05, s_timeline.At(2, 200, input: input).Offset.Y, 1e-12);
    }

    [TestMethod]
    public void EarlyClick_ShowsTheStepAsItWasBeforeTheClick()
    {
        // The click at 250 ms does not change what the first step looks like when nobody clicks.
        Assert.AreEqual(0.3, s_timeline.At(1, 750, input: After(0, 250)).Offset.X, 1e-12);
        Assert.AreEqual(0.3, s_timeline.At(1, 750).Offset.X, 1e-12);
    }

    [TestMethod]
    public void LateClick_ChangesNothing()
    {
        Assert.AreEqual(s_timeline.At(2, 100), s_timeline.At(2, 100, input: After(0, 5000)));
    }

    [TestMethod]
    public void SequenceThatDoesNotSeek_EndsWhatRuns()
    {
        // Without nextAc="seek" and concurrent="1" the next click ends the group before, whose fill keeps the place that was reached.
        string timing = TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0)), TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button)))
            .Replace("<p:seq concurrent=\"1\" nextAc=\"seek\">", "<p:seq>", StringComparison.Ordinal);

        Assert.AreEqual(0.1, TimelineDeck.Compile(timing).At(2, 400, input: After(0, 250)).Offset.X, 1e-12);
    }

    [TestMethod]
    public void EffectWithoutAnEnd_GoesOnAfterTheClick()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, attributes: "repeatCount=\"indefinite\"")),
            TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));

        Assert.AreEqual(0.1, timeline.At(2, 0, input: After(0, 2250)).Offset.X, 1e-12);
        Assert.AreEqual(0.2, timeline.At(2, 250, input: After(0, 2250)).Offset.X, 1e-12);
    }
}
