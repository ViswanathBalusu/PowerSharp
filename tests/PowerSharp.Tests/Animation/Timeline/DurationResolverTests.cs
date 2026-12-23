// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>How long effects run (T20.16.05, FR-ANI-405, FR-ANI-406).</summary>
[TestClass]
public sealed class DurationResolverTests
{
    [TestMethod]
    [DataRow("", 1000, DisplayName = "once")]
    [DataRow("repeatCount=\"3000\"", 3000, DisplayName = "three times")]
    [DataRow("repeatCount=\"2500\"", 2500, DisplayName = "two and a half times")]
    [DataRow("repeatDur=\"4200\"", 4200, DisplayName = "for a time")]
    [DataRow("repeatCount=\"3000\" repeatDur=\"2200\"", 2200, DisplayName = "the shorter of count and time")]
    [DataRow("repeatCount=\"2000\" repeatDur=\"9000\"", 2000, DisplayName = "the shorter of time and count")]
    [DataRow("autoRev=\"1\"", 2000, DisplayName = "there and back")]
    [DataRow("autoRev=\"1\" repeatCount=\"2000\"", 4000, DisplayName = "there and back twice")]
    [DataRow("spd=\"200000\"", 500, DisplayName = "twice as fast")]
    [DataRow("spd=\"50000\" repeatCount=\"2000\"", 4000, DisplayName = "twice at half the speed")]
    [DataRow("spd=\"-100000\"", 1000, DisplayName = "backwards")]
    [DataRow("repeatCount=\"0\"", 1000, DisplayName = "a count of 0 has no meaning")]
    public void Active_OfABehaviorAndOfAnEffect(string attributes, int expected)
    {
        SlideTimeline behavior = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000, attributes: attributes), "emph", 0))));
        SlideTimeline effect = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, attributes: attributes))));

        Assert.AreEqual(TimeValue.FromMilliseconds((uint)expected), behavior.GetStepDuration(1));
        Assert.AreEqual(TimeValue.FromMilliseconds((uint)expected), effect.GetStepDuration(1));
    }

    [TestMethod]
    public void Indefinite_UntilTheEndOfTheSlide_HasNoDuration()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, attributes: "repeatCount=\"indefinite\"")), TimelineDeck.Click(TimelineDeck.FadeIn(11))));

        Assert.AreEqual(TimeValue.Indefinite, timeline.GetStepDuration(1));
        Assert.AreEqual(TimeValue.FromMilliseconds(500), timeline.GetStepDuration(2));

        // An hour is no problem.
        Assert.AreEqual(0.2, timeline.At(1, 3_600_500).Offset.X, 1e-9);
    }

    [TestMethod]
    public void Container_TakesUntilItsLastChildEnds()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10, 500, delay: 300), TimelineDeck.FadeIn(11, 700, shape: TimelineDeck.Button))));

        Assert.AreEqual(TimeValue.FromMilliseconds(800), timeline.GetStepDuration(1));
    }

    [TestMethod]
    public void Behavior_WithoutTime_IsAtItsEndAtOnce()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(0), "emph", 0))));

        Assert.AreEqual(0.4, timeline.At(1, 0).Offset.X, 1e-12);
    }

    [TestMethod]
    public void AfterAnimation_StartsWithItsMasterAndCountsForTheStep()
    {
        // PowerPoint keeps an after-animation in p:subTnLst; one of the same click waits for the end of its effect.
        string dim = "<p:set><p:cBhvr><p:cTn dur=\"1\" fill=\"hold\" display=\"0\" masterRel=\"sameClick\" afterEffect=\"1\"><p:stCondLst><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"10\"/></p:cond></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl>"
            + "<p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"hidden\"/></p:to></p:set>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible") + TimelineDeck.Filter("fade", 500), subNodes: dim))));

        Assert.IsTrue(timeline.At(1, 499).IsVisible);
        Assert.IsFalse(timeline.At(1, 500).IsVisible);
        Assert.AreEqual(TimeValue.FromMilliseconds(501), timeline.GetStepDuration(1));
    }
}
