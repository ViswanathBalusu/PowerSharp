// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formats;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Shows without motion (T20.16.06, FR-ANI-587).</summary>
[TestClass]
public sealed class ReducedMotionTests
{
    private static readonly TimelineOptions s_reduced = new() { ReducedMotion = true };

    private static ReducedMotionSubstitution Single(SlideTimeline timeline)
    {
        return timeline.ReducedMotion!.Substitutions.Single();
    }

    [TestMethod]
    public void MovingEntrance_BecomesAFadeOfTheSameTime()
    {
        string timing = TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("visible") + TimelineDeck.Anim("ppt_y", 800, frames: [(0, "1+#ppt_h/2"), (100000, "#ppt_y")]), preset: 2)));
        SlideTimeline full = TimelineDeck.Compile(timing);
        SlideTimeline reduced = TimelineDeck.Compile(timing, s_reduced);

        Assert.AreEqual(full.GetStepDuration(1), reduced.GetStepDuration(1));
        Assert.IsFalse(reduced.At(0, 0).IsVisible);
        TargetAnimationState middle = reduced.At(1, 200);
        Assert.IsTrue(middle.IsVisible);
        Assert.AreEqual(default, middle.Offset);
        Assert.AreEqual(new FilterState(FilterKind.Fade, null, null, 0.25, IsOut: false, 0), middle.Filter! with { Seed = 0 });
        Assert.IsTrue(reduced.At(1, 800).IsStatic);
        Assert.AreEqual((ReducedMotionKind.ReplacedByFade, 10u, (uint?)2), (Single(reduced).Kind, Single(reduced).TimeNodeId, Single(reduced).ShapeId));
        StringAssert.Contains(Single(reduced).Effect!.ToString(), "10");
        Assert.IsNull(full.ReducedMotion);
    }

    [TestMethod]
    public void WipingExit_BecomesAFadeAndEndsHidden()
    {
        SlideTimeline reduced = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Filter("wipe(left)", 500, "out") + TimelineDeck.Visibility("hidden", 499), "exit", 22))), s_reduced);

        Assert.IsTrue(reduced.At(0, 0).IsVisible);
        Assert.AreEqual((FilterKind.Fade, true, 0.5), (reduced.At(1, 250).Filter!.Kind, reduced.At(1, 250).Filter!.IsOut, reduced.At(1, 250).Filter!.Progress));
        Assert.IsFalse(reduced.At(1, 499).IsVisible);
    }

    [TestMethod]
    public void Fade_StaysAsItIs()
    {
        string timing = TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10)));
        SlideTimeline reduced = TimelineDeck.Compile(timing, s_reduced);

        Assert.IsEmpty(reduced.ReducedMotion!.Substitutions);
        Assert.AreEqual(TimelineDeck.Compile(timing).At(1, 100), reduced.At(1, 100));
    }

    [TestMethod]
    public void MotionPath_JumpsToItsEnd()
    {
        string path = "<p:animMotion origin=\"layout\" path=\"M 0 0 L 0.25 0.1 E\" pathEditMode=\"relative\"><p:cBhvr><p:cTn id=\"#\" dur=\"2000\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName><p:attrName>ppt_y</p:attrName></p:attrNameLst></p:cBhvr></p:animMotion>";
        SlideTimeline reduced = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, path, "path", 0))), s_reduced);

        Assert.AreEqual(default, reduced.At(0, 0).Offset);
        Assert.AreEqual(0.25, reduced.At(1, 0).Offset.X, 1e-12);
        Assert.AreEqual(0.1, reduced.At(1, 1000).Offset.Y, 1e-12);
        Assert.AreEqual(ReducedMotionKind.JumpsToEnd, Single(reduced).Kind);
    }

    [TestMethod]
    public void Emphasis_KeepsColorsWithoutTheMotion()
    {
        string scale = "<p:animScale><p:cBhvr><p:cTn id=\"#\" dur=\"500\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr><p:by x=\"150000\" y=\"150000\"/></p:animScale>";
        string color = "<p:animClr clrSpc=\"rgb\"><p:cBhvr><p:cTn id=\"#\" dur=\"500\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>fillcolor</p:attrName></p:attrNameLst></p:cBhvr><p:to><a:srgbClr val=\"0000FF\"/></p:to></p:animClr>";
        SlideTimeline reduced = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, scale + color, "emph", 6))), s_reduced);

        TargetAnimationState state = reduced.At(1, 500);
        Assert.AreEqual((1.0, 1.0), (state.ScaleX, state.ScaleY));
        Assert.AreEqual(new Primitives.Colors.Rgba32(0, 0, 255, 255), state.Colors!.Fill);
        Assert.AreEqual(ReducedMotionKind.MotionRemoved, Single(reduced).Kind);
    }

    [TestMethod]
    public void Flashing_IsSlowedToThreeTimesPerSecond()
    {
        // On for 50 ms and off for 50 ms, twenty times: ten flashes per second become three, in the same two seconds.
        string blink = TimelineDeck.Visibility("hidden").Replace("dur=\"1\" fill=\"hold\"", "dur=\"50\"", StringComparison.Ordinal);
        string effect = TimelineDeck.Effect(10, $"<p:par><p:cTn id=\"#\" dur=\"100\"><p:childTnLst>{blink}</p:childTnLst></p:cTn></p:par>", "emph", 35, attributes: "repeatCount=\"20000\"");
        SlideTimeline full = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(effect)));
        SlideTimeline reduced = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(effect)), s_reduced);

        Assert.AreEqual(TimeValue.FromMilliseconds(2000), full.GetStepDuration(1));
        Assert.AreEqual(TimeValue.FromMilliseconds(2000), reduced.GetStepDuration(1));
        Assert.AreEqual(20, Flashes(full));
        Assert.AreEqual(6, Flashes(reduced));
        Assert.AreEqual(ReducedMotionKind.FlashingSlowed, Single(reduced).Kind);

        static int Flashes(SlideTimeline timeline)
        {
            bool[] visible = [.. Enumerable.Range(0, 2000).Select(time => timeline.At(1, time).IsVisible)];
            return Enumerable.Range(0, 2000).Count(time => !visible[time] && (time == 0 || visible[time - 1]));
        }
    }

    [TestMethod]
    public void Transition_ThatMoves_IsToBeDrawnAsAFade()
    {
        Assert.IsTrue(Compile("<p:transition><p:push/></p:transition>").ReducedMotion!.FadesTransition);
        Assert.IsFalse(Compile("<p:transition><p:fade/></p:transition>").ReducedMotion!.FadesTransition);
        Assert.IsFalse(Compile("").ReducedMotion!.FadesTransition);

        static SlideTimeline Compile(string transition)
        {
            return SlideTimeline.Compile(TimelineDeck.Load(string.Empty, transition: transition), s_reduced);
        }
    }
}
