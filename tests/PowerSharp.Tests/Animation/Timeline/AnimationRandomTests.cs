// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Random values that are the same on every run (T20.19.06, FR-ANI-421, FR-ANI-286).</summary>
[TestClass]
public sealed class AnimationRandomTests
{
    private static string Values(int id, params double[] times)
    {
        string jitter = TimelineDeck.Anim("ppt_x", 100, frames: [(0, "#ppt_x+rand(1)"), (100000, "#ppt_x+rand(1)")]);
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(id, jitter.Replace("id=\"#\"", $"id=\"{id + 1}\"", StringComparison.Ordinal), "emph", 0, attributes: "repeatCount=\"4000\""))));
        return string.Join(" ", times.Select(time => timeline.At(1, time).Offset.X.ToString("0.000000", CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    public void Rand_GivesAFixedSequence()
    {
        // One number for each pass; within a pass the number stays.
        Assert.AreEqual("0.780911 0.275750 0.605388 0.748054", Values(10, 50, 150, 250, 350));
        Assert.AreEqual("0.337858 0.810252 0.891247 0.436970", Values(20, 50, 150, 250, 350));
        Assert.AreEqual(Values(10, 10), Values(10, 90));
    }

    [TestMethod]
    public void RandomEffects_AlwaysPicksTheSameEntrance()
    {
        // As PowerPoint writes it: the behaviors name no attribute.
        string effect = TimelineDeck.Effect(10, TimelineDeck.Visibility("visible") + "<p:anim calcmode=\"lin\" valueType=\"num\"><p:cBhvr><p:cTn id=\"#\" dur=\"500\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName></p:attrName></p:attrNameLst></p:cBhvr></p:anim>", preset: 24);
        Slide slide = TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.Click(effect)));
        var first = SlideTimeline.Compile(slide);
        var second = SlideTimeline.Compile(slide);

        Assert.IsFalse(first.At(0, 0).IsVisible);
        Assert.IsTrue(first.At(1, 100).IsVisible);
        Assert.IsFalse(first.At(1, 100).IsStatic, "The picked entrance shows something.");
        Assert.AreEqual(first.At(1, 100), second.At(1, 100));
        Assert.IsTrue(first.At(1, 60_000).IsStatic);
    }
}
