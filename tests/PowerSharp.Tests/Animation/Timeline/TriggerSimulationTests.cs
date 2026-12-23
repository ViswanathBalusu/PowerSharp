// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Clicks on shapes and bookmarks (T20.19.02, FR-ANI-424).</summary>
[TestClass]
public sealed class TriggerSimulationTests
{
    // A click on the button moves the box to the right, the next one down.
    private static readonly SlideTimeline s_timeline = TimelineDeck.Compile(TimelineDeck.Root(
        TimelineDeck.MainSequence(TimelineDeck.Click(TimelineDeck.FadeIn(10, 500, shape: TimelineDeck.Text))),
        TimelineDeck.Interactive(
            TimelineDeck.Button,
            TimelineDeck.First(TimelineDeck.Effect(20, TimelineDeck.Move(1000), "emph", 0)),
            TimelineDeck.Click(TimelineDeck.Effect(21, TimelineDeck.Anim("ppt_y", 1000, frames: [(0, "#ppt_y"), (100000, "#ppt_y+0.2")]), "emph", 0)))));

    private static TimelineInput Clicks(params (int Step, double Offset)[] clicks)
    {
        return new TimelineInput { Triggers = [.. clicks.Select(static click => new SimulatedTrigger(click.Step, TimeSpan.FromMilliseconds(click.Offset), TimelineDeck.Button))] };
    }

    [TestMethod]
    public void WithoutAClick_NothingHappens()
    {
        Assert.AreEqual(1, s_timeline.ClickCount);
        Assert.AreEqual(default, s_timeline.At(1, 60_000).Offset);
    }

    [TestMethod]
    public void AClick_StartsTheSequenceAtItsTime()
    {
        TimelineInput input = Clicks((0, 300));

        Assert.AreEqual(0, s_timeline.At(0, 300, input: input).Offset.X);
        Assert.AreEqual(0.2, s_timeline.At(0, 800, input: input).Offset.X, 1e-12);
        Assert.AreEqual(0.4, s_timeline.At(1, 0, input: input).Offset.X, 1e-12);

        // It does not go on in the main sequence.
        Assert.IsFalse(s_timeline.At(0, 60_000, TimelineDeck.Text, input).IsVisible);
        Assert.IsTrue(s_timeline.At(1, 0, TimelineDeck.Text, input).IsVisible);
    }

    [TestMethod]
    public void TheNextClick_StartsTheNextGroupAndEndsTheFirst()
    {
        TimelineInput input = Clicks((0, 0), (0, 400));

        Assert.AreEqual(0.16, s_timeline.At(0, 399.999, input: input).Offset.X, 1e-5);
        TargetAnimationState state = s_timeline.At(0, 900, input: input);
        Assert.AreEqual((0.4, 0.1), (Math.Round(state.Offset.X, 12), Math.Round(state.Offset.Y, 12)));
    }

    [TestMethod]
    public void AfterTheLastGroup_AClickStartsTheSequenceAgain()
    {
        TimelineInput input = Clicks((0, 0), (0, 2000), (0, 4000));

        TargetAnimationState state = s_timeline.At(0, 4500, input: input);
        Assert.AreEqual((0.2, 0.0), (Math.Round(state.Offset.X, 12), Math.Round(state.Offset.Y, 12)));
    }

    [TestMethod]
    public void AClickInALaterStep_ComesThen()
    {
        TimelineInput input = Clicks((1, 200));

        Assert.AreEqual(0, s_timeline.At(0, 60_000, input: input).Offset.X);
        Assert.AreEqual(0.04, s_timeline.At(1, 300, input: input).Offset.X, 1e-12);
    }

    [TestMethod]
    public void AClickOnAnotherShape_DoesNothing()
    {
        var input = new TimelineInput { Triggers = [new SimulatedTrigger(0, TimeSpan.Zero, TimelineDeck.Text)] };

        Assert.AreEqual(default, s_timeline.At(0, 5000, input: input).Offset);
    }

    [TestMethod]
    public void ABookmark_StartsWhatWaitsForIt()
    {
        const string OnShape = "<p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cond>";
        const string OnBookmark = "<p:cond evt=\"onMediaBookmark\" delay=\"0\"><p:tgtEl><p14:bmkTgt xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" spid=\"3\" bmkName=\"half\"/></p:tgtEl></p:cond>";
        string timing = TimelineDeck.Root(TimelineDeck.Interactive(TimelineDeck.Button, TimelineDeck.First(TimelineDeck.Effect(20, TimelineDeck.Move(1000), "emph", 0)))).Replace(OnShape, OnBookmark, StringComparison.Ordinal);
        SlideTimeline timeline = TimelineDeck.Compile(timing);

        Assert.AreEqual(0.2, At("half"), 1e-12);
        Assert.AreEqual(0, At("other"));
        Assert.AreEqual(0, At(null));

        double At(string? bookmark)
        {
            return timeline.At(0, 700, input: new TimelineInput { Triggers = [new SimulatedTrigger(0, TimeSpan.FromMilliseconds(200), TimelineDeck.Button, bookmark)] }).Offset.X;
        }
    }
}
