// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Paths, rotations, scales and fixed values (T20.18.05, FR-ANI-417, FR-ANI-418).</summary>
[TestClass]
public sealed class TransformBehaviorTests
{
    private static string Behavior(string element, string attributes, string content, string names = "", string timing = "fill=\"hold\"")
    {
        return $"<p:{element} {attributes}><p:cBhvr><p:cTn id=\"#\" dur=\"1000\" {timing}/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl>{names}</p:cBhvr>{content}</p:{element}>";
    }

    private static TargetAnimationState At(string behaviors, double time)
    {
        return TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, behaviors, "emph", 0)))).At(1, time);
    }

    [TestMethod]
    [DataRow("relative", "layout")]
    [DataRow("fixed", "layout")]
    [DataRow("relative", "parent")]
    public void Motion_FollowsThePathByItsLength(string editMode, string origin)
    {
        // The way is 0.1 to the right and 0.3 down; half of it is 0.2, which ends 0.1 down.
        string path = Behavior("animMotion", $"origin=\"{origin}\" path=\"M 0 0 L 0.1 0 L 0.1 0.3 E\" pathEditMode=\"{editMode}\"", string.Empty);

        Assert.AreEqual(0.05, At(path, 125).Offset.X, 1e-9);
        Assert.AreEqual(0.1, At(path, 500).Offset.X, 1e-9);
        Assert.AreEqual(0.1, At(path, 500).Offset.Y, 1e-9);
        Assert.AreEqual(0.3, At(path, 1000).Offset.Y, 1e-9);
    }

    [TestMethod]
    public void Motion_StartsAtTheFirstPointOfThePath()
    {
        Assert.AreEqual(-0.25, At(Behavior("animMotion", "origin=\"layout\" path=\"M -0.25 0 L 0 0 E\"", string.Empty), 0).Offset.X, 1e-12);
    }

    [TestMethod]
    public void Motion_WithPointsAndWithout()
    {
        Assert.AreEqual(0.15, At(Behavior("animMotion", string.Empty, "<p:by x=\"30000\" y=\"0\"/>"), 500).Offset.X, 1e-12);
        TargetAnimationState state = At(Behavior("animMotion", string.Empty, "<p:from x=\"10000\" y=\"20000\"/><p:to x=\"30000\" y=\"40000\"/>"), 500);
        Assert.AreEqual((0.2, 0.3), (Math.Round(state.Offset.X, 12), Math.Round(state.Offset.Y, 12)));
    }

    [TestMethod]
    public void Motion_AfterAnotherMotion_StartsAtTheDeclaredPlace()
    {
        string first = Behavior("animMotion", "origin=\"layout\" path=\"M 0 0 L 0.5 0 E\"", string.Empty);
        string second = Behavior("animMotion", "origin=\"layout\" path=\"M 0 0 L 0 0.5 E\"", string.Empty);
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, first, "path", 0)), TimelineDeck.Click(TimelineDeck.Effect(11, second, "path", 0))));

        Assert.AreEqual(default, timeline.At(2, 0).Offset);
        Assert.AreEqual(0.25, timeline.At(2, 500).Offset.Y, 1e-9);
    }

    [TestMethod]
    [DataRow("by=\"21600000\"", 250, 90.0)]
    [DataRow("by=\"-10800000\"", 500, -90.0)]
    [DataRow("by=\"21600000\"", 1000, 360.0)]
    [DataRow("from=\"5400000\" to=\"10800000\"", 500, 135.0)]
    [DataRow("to=\"5400000\"", 500, 45.0)]
    public void Rotation_TurnsAboutTheCenter(string attributes, double time, double expected)
    {
        TargetAnimationState state = At(Behavior("animRot", attributes, string.Empty), time);

        Assert.AreEqual(expected, state.Rotation.Degrees, 1e-4);
        Assert.AreEqual(default, state.Offset);
    }

    [TestMethod]
    public void Rotation_AfterARotation_GoesOn()
    {
        string quarter = Behavior("animRot", "by=\"5400000\"", string.Empty);

        Assert.AreEqual(180, At(quarter + quarter, 1000).Rotation.Degrees, 1e-4);
    }

    [TestMethod]
    [DataRow("<p:by x=\"150000\" y=\"200000\"/>", 500, 1.25, 1.5)]
    [DataRow("<p:from x=\"50000\" y=\"0\"/><p:to x=\"200000\" y=\"100000\"/>", 500, 1.25, 0.5)]
    [DataRow("<p:to x=\"300000\" y=\"100000\"/>", 500, 2.0, 1.0)]
    [DataRow("<p:by x=\"150000\" y=\"150000\"/>", 1000, 1.5, 1.5)]
    public void Scale_IsAboutTheCenter(string content, double time, double x, double y)
    {
        TargetAnimationState state = At(Behavior("animScale", "zoomContents=\"1\"", content), time);

        Assert.AreEqual(x, state.ScaleX, 1e-12);
        Assert.AreEqual(y, state.ScaleY, 1e-12);
        Assert.IsTrue(state.ZoomContents);
        Assert.AreEqual(default, state.Offset);
    }

    [TestMethod]
    public void Scale_AndSize_Multiply()
    {
        string wider = TimelineDeck.Anim("ppt_w", 1000, frames: [(0, "#ppt_w*2"), (100000, "#ppt_w*2")]);

        Assert.AreEqual(3, At(wider + Behavior("animScale", string.Empty, "<p:by x=\"150000\" y=\"100000\"/>"), 1000).ScaleX, 1e-12);
    }

    [TestMethod]
    [DataRow("fill=\"hold\"", 0.6)]
    [DataRow("", 0.0)]
    public void Set_HoldsForItsTimeAndItsFill(string timing, double after)
    {
        string set = Behavior("set", string.Empty, "<p:to><p:strVal val=\"0.8\"/></p:to>", "<p:attrNameLst><p:attrName>ppt_x</p:attrName></p:attrNameLst>", timing);

        Assert.AreEqual(0.6, At(set, 0).Offset.X, 1e-12);
        Assert.AreEqual(0.6, At(set, 999).Offset.X, 1e-12);
        Assert.AreEqual(after, At(set, 1000).Offset.X, 1e-12);
    }
}
