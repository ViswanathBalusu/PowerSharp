// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>What stays after the end of a node (T20.17.02, FR-ANI-409).</summary>
[TestClass]
public sealed class FillResolverTests
{
    // An effect of 1000 ms in which the box moves for 400 ms.
    private static SlideTimeline Compile(string behaviorFill, string effectFill)
    {
        string move = TimelineDeck.Move(400).Replace("fill=\"hold\"", behaviorFill, StringComparison.Ordinal);
        return TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.Effect(10, move, "emph", 0, attributes: "dur=\"1000\"", fill: effectFill)),
            TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));
    }

    [TestMethod]
    [DataRow("fill=\"remove\"", "hold", 0.0, 0.0, 0.0, DisplayName = "remove drops the value")]
    [DataRow("", "hold", 0.0, 0.0, 0.0, DisplayName = "without a fill the value goes")]
    [DataRow("fill=\"hold\"", "hold", 0.4, 0.4, 0.4, DisplayName = "hold keeps it as long as the effect is kept")]
    [DataRow("fill=\"freeze\"", "hold", 0.4, 0.4, 0.4, DisplayName = "freeze keeps it as long as the effect is kept")]
    [DataRow("fill=\"hold\"", "remove", 0.4, 0.0, 0.0, DisplayName = "hold goes with the effect")]
    [DataRow("fill=\"freeze\"", "remove", 0.4, 0.0, 0.0, DisplayName = "freeze goes with the effect")]
    [DataRow("fill=\"transition\"", "remove", 0.4, 0.4, 0.4, DisplayName = "transition stays until the slide ends")]
    public void Fill_KeepsOrDropsTheValue(string behavior, string effect, double afterTheBehavior, double afterTheEffect, double afterTheNextClick)
    {
        SlideTimeline timeline = Compile(behavior, effect);

        Assert.AreEqual(0.2, timeline.At(1, 200).Offset.X, 1e-12);
        Assert.AreEqual(afterTheBehavior, timeline.At(1, 700).Offset.X, 1e-12);
        Assert.AreEqual(afterTheEffect, timeline.At(1, 1000).Offset.X, 1e-12);
        Assert.AreEqual(afterTheNextClick, timeline.At(2, 5000).Offset.X, 1e-12);
    }

    [TestMethod]
    public void Fill_OfARepeatedEffect_IsTheEndOfItsLastPass()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, attributes: "repeatCount=\"1500\""))));

        Assert.AreEqual(0.2, timeline.At(1, 20_000).Offset.X, 1e-12);
    }
}
