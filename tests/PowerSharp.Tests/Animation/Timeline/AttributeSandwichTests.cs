// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Several behaviors on one attribute (T20.18.04, FR-ANI-416).</summary>
[TestClass]
public sealed class AttributeSandwichTests
{
    // A value that does not change for a second.
    private static string Hold(string attribute, string value, string more = "", string attributes = "")
    {
        return TimelineDeck.Anim(attribute, 1000, attributes, more: more, frames: [(0, value), (100000, value)]);
    }

    private static SlideTimeline Compile(string first, string second, int firstDelay = 0, int secondDelay = 0)
    {
        return TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, first, "emph", 0, firstDelay), TimelineDeck.Effect(11, second, "emph", 0, secondDelay))));
    }

    [TestMethod]
    [DataRow("additive=\"repl\"", 0.7, DisplayName = "repl takes the place of the value below")]
    [DataRow("additive=\"none\"", 0.7, DisplayName = "none does so too")]
    [DataRow("additive=\"base\"", 0.7, DisplayName = "base does so too, because PowerPoint writes final values with it")]
    [DataRow("", 0.7, DisplayName = "without the attribute the value replaces")]
    [DataRow("additive=\"sum\"", 1.0, DisplayName = "sum adds")]
    [DataRow("additive=\"mult\"", 0.21, DisplayName = "mult multiplies")]
    public void Additive_JoinsTheValueBelow(string additive, double expected)
    {
        Assert.AreEqual(expected - 0.2, Compile(Hold("ppt_x", "0.3"), Hold("ppt_x", "0.7", additive)).At(1, 500).Offset.X, 1e-12);
    }

    [TestMethod]
    public void Order_WhatStartedLaterLiesAbove()
    {
        SlideTimeline timeline = Compile(Hold("ppt_x", "0.3"), Hold("ppt_x", "0.7"), firstDelay: 100);

        Assert.AreEqual(0.5, timeline.At(1, 50).Offset.X, 1e-12);
        Assert.AreEqual(0.1, timeline.At(1, 100).Offset.X, 1e-12);
    }

    [TestMethod]
    public void Order_OfTheSameStart_IsThatOfTheFile()
    {
        Assert.AreEqual(0.5, Compile(Hold("ppt_x", "0.3"), Hold("ppt_x", "0.7")).At(1, 0).Offset.X, 1e-12);
        Assert.AreEqual(0.1, Compile(Hold("ppt_x", "0.7"), Hold("ppt_x", "0.3")).At(1, 0).Offset.X, 1e-12);
    }

    [TestMethod]
    public void Order_WhenTheUpperOneEnds_TheLowerOneShowsAgain()
    {
        string brief = Hold("ppt_x", "0.7").Replace("dur=\"1000\" fill=\"hold\"", "dur=\"200\"", StringComparison.Ordinal);

        Assert.AreEqual(0.1, Compile(Hold("ppt_x", "0.3"), brief).At(1, 200).Offset.X, 1e-12);
    }

    [TestMethod]
    [DataRow(500, 0.05)]
    [DataRow(1500, 0.15)]
    [DataRow(2500, 0.25)]
    [DataRow(3000, 0.3)]
    public void Accumulate_GoesOnFromTheEndOfThePassBefore(double time, double expected)
    {
        string move = TimelineDeck.Anim("ppt_x", 1000, "repeatCount=\"3000\"", more: "additive=\"sum\" accumulate=\"always\"", frames: [(0, "0"), (100000, "0.1")]);

        Assert.AreEqual(expected, TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, move, "emph", 0)))).At(1, time).Offset.X, 1e-12);
    }

    [TestMethod]
    public void Opacity_OfTwoEffects_CanMultiply()
    {
        Assert.AreEqual(0.2, Compile(Hold("style.opacity", "0.5"), Hold("style.opacity", "0.4", "additive=\"mult\"")).At(1, 500).Opacity, 1e-12);
    }
}
