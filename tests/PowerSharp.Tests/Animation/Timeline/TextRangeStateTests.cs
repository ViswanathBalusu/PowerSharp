// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>The states of parts of a text (T20.17.05, FR-ANI-462).</summary>
[TestClass]
public sealed class TextRangeStateTests
{
    private const string Second = "<p:spTgt spid=\"4\"><p:txEl><p:pRg st=\"1\" end=\"1\"/></p:txEl></p:spTgt>";

    [TestMethod]
    public void ParagraphTarget_GivesTheRangeInTheText()
    {
        // "one two", a break and "three".
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible", target: Second) + TimelineDeck.Filter("fade", 500, target: Second)))));

        TextRangeState before = timeline.At(0, 0, TimelineDeck.Text).TextRanges.Single();
        Assert.AreEqual((8, 5, false), (before.Start, before.Length, before.IsVisible));
        Assert.IsTrue(timeline.At(0, 0, TimelineDeck.Text).IsVisible);
        Assert.IsFalse(timeline.At(0, 0, TimelineDeck.Text).IsStatic);
        TextRangeState after = timeline.At(1, 500, TimelineDeck.Text).TextRanges.Single();
        Assert.IsTrue(after.IsVisible);
        Assert.IsTrue(after.IsStatic);
    }

    [TestMethod]
    public void ColorAndOpacity_AreThoseOfTheRange()
    {
        string color = $"<p:animClr clrSpc=\"rgb\"><p:cBhvr><p:cTn id=\"#\" dur=\"1000\" fill=\"hold\"/><p:tgtEl>{Second}</p:tgtEl><p:attrNameLst><p:attrName>style.color</p:attrName></p:attrNameLst></p:cBhvr><p:to><a:srgbClr val=\"0000FF\"/></p:to></p:animClr>";
        string opacity = $"<p:set><p:cBhvr><p:cTn id=\"#\" dur=\"1000\"/><p:tgtEl>{Second}</p:tgtEl><p:attrNameLst><p:attrName>style.opacity</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"0.5\"/></p:to></p:set>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, color + opacity, "emph", 0))));

        TargetAnimationState running = timeline.At(1, 999, TimelineDeck.Text);
        Assert.AreEqual(0.5, running.TextRanges.Single().Opacity);
        Assert.AreEqual(1, running.Opacity);
        TextRangeState after = timeline.At(1, 1000, TimelineDeck.Text).TextRanges.Single();
        Assert.AreEqual(new Rgba32(0, 0, 255, 255), after.Colors!.Text);
        Assert.AreEqual(1, after.Opacity);
        Assert.IsNull(timeline.At(1, 1000, TimelineDeck.Text).Colors);
    }

    [TestMethod]
    public void OverlappingRanges_AreCutWhereTheyMeet()
    {
        const string Letters = "<p:spTgt spid=\"4\"><p:txEl><p:charRg st=\"4\" end=\"10\"/></p:txEl></p:spTgt>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("hidden", target: Second), "exit"), TimelineDeck.Effect(11, TimelineDeck.Visibility("hidden", 100, Letters), "exit"))));

        IReadOnlyList<TextRangeState> ranges = timeline.At(1, 50, TimelineDeck.Text).TextRanges;

        // Characters 4 to 10 end inside "three".
        for (int i = 1; i < ranges.Count; i++)
        {
            Assert.IsGreaterThanOrEqualTo(ranges[i - 1].Start + ranges[i - 1].Length, ranges[i].Start);
        }

        Assert.IsTrue(ranges.First(static range => range.Start == 4).IsVisible);
        Assert.IsTrue(ranges.Where(static range => range.Start >= 8).All(static range => !range.IsVisible));
        Assert.IsTrue(timeline.At(1, 200, TimelineDeck.Text).TextRanges.All(static range => !range.IsVisible));
    }

    [TestMethod]
    public void Background_IsTheShapeWithoutItsText()
    {
        const string Back = "<p:spTgt spid=\"4\"><p:bg/></p:spTgt>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible", target: Back)))));

        Assert.IsFalse(timeline.At(0, 0, TimelineDeck.Text).Background!.IsVisible);
        Assert.IsTrue(timeline.At(0, 0, TimelineDeck.Text).IsVisible);
        Assert.IsTrue(timeline.At(1, 0, TimelineDeck.Text).Background!.IsVisible);
    }
}
