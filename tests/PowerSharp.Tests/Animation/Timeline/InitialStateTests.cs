// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>What is there before anything ran, and what makes a state static (T20.18.07, FR-ANI-422, FR-ANI-426).</summary>
[TestClass]
public sealed class InitialStateTests
{
    [TestMethod]
    public void FirstChange_DecidesWhetherATargetIsThere()
    {
        string emphasis = TimelineDeck.Effect(20, TimelineDeck.Move(500), "emph", 0);

        Assert.IsFalse(Start(TimelineDeck.FadeIn(10)), "an entrance");
        Assert.IsTrue(Start(TimelineDeck.FadeOut(10)), "an exit");
        Assert.IsTrue(Start(emphasis), "an emphasis");
        Assert.IsTrue(Start(TimelineDeck.FadeOut(10), TimelineDeck.FadeIn(11)), "an exit before an entrance");
        Assert.IsFalse(Start(TimelineDeck.FadeIn(10), TimelineDeck.FadeOut(11)), "an entrance before an exit");
        Assert.IsFalse(Start(emphasis, TimelineDeck.FadeIn(10)), "an entrance after an emphasis");

        static bool Start(params string[] effects)
        {
            return TimelineDeck.Compile(TimelineDeck.Timing([.. effects.Select(static effect => TimelineDeck.Click(effect))])).At(0, 0).IsVisible;
        }
    }

    [TestMethod]
    public void EntranceBehindATrigger_HidesToo()
    {
        Assert.IsFalse(TimelineDeck.Compile(TimelineDeck.Root(TimelineDeck.Interactive(TimelineDeck.Button, TimelineDeck.First(TimelineDeck.FadeIn(10))))).At(0, 0).IsVisible);
    }

    [TestMethod]
    public void Ranges_FollowTheRuleOnTheirOwn()
    {
        const string First = "<p:spTgt spid=\"4\"><p:txEl><p:pRg st=\"0\" end=\"0\"/></p:txEl></p:spTgt>";
        const string Second = "<p:spTgt spid=\"4\"><p:txEl><p:pRg st=\"1\" end=\"1\"/></p:txEl></p:spTgt>";
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Visibility("hidden", target: First), "exit")),
            TimelineDeck.Click(TimelineDeck.Effect(11, TimelineDeck.Visibility("visible", target: Second)))));

        TargetAnimationState state = timeline.At(0, 0, TimelineDeck.Text);
        Assert.IsTrue(state.IsVisible);
        Assert.AreEqual("True False", string.Join(" ", state.TextRanges.Select(static range => range.IsVisible)));
        Assert.AreEqual("False True", string.Join(" ", timeline.At(2, 0, TimelineDeck.Text).TextRanges.Select(static range => range.IsVisible)));
    }

    [TestMethod]
    public void PlaceholderEffectThatEndsAtOnce_DoesNothing()
    {
        // PowerPoint marks the effect of a placeholder without content like this and shows the placeholder nowhere; the effect does not count.
        string effect = TimelineDeck.Effect(10, TimelineDeck.Visibility("visible"), attributes: "nodePh=\"1\"", end: "<p:cond evt=\"begin\" delay=\"0\"><p:tn val=\"10\"/></p:cond>");

        Assert.IsEmpty(TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(effect))).Evaluate(default).Shapes);
    }

    [TestMethod]
    public void IsStatic_WhenEverythingLooksAsDeclared()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000).Replace("fill=\"hold\"", string.Empty, StringComparison.Ordinal), "emph", 0)), TimelineDeck.Click(TimelineDeck.FadeOut(11))));

        Assert.IsTrue(State(0, 0).IsStatic);
        Assert.IsFalse(State(1, 500).IsStatic);
        Assert.IsTrue(State(1, 1000).IsStatic);
        Assert.IsTrue(State(1, 1000).LooksLike(State(0, 0)));
        Assert.IsFalse(State(2, 500).IsStatic);
        Assert.AreEqual(new TimelinePosition(1, TimeSpan.FromMilliseconds(500)), State(1, 500).Position);

        SlideAnimationState State(int step, double time)
        {
            return timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(time)));
        }
    }

    [TestMethod]
    public void RunningEffects_AreThoseBetweenStartAndEnd()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10, 500), TimelineDeck.FadeIn(11, 500, delay: 200, shape: TimelineDeck.Button))));

        Assert.AreEqual("10", Running(100));
        Assert.AreEqual("10 11", Running(300));
        Assert.AreEqual("11", Running(500));
        Assert.AreEqual(string.Empty, Running(700));
        RunningEffect effect = timeline.Evaluate(new TimelinePosition(1, TimeSpan.Zero)).RunningEffects.Single();
        Assert.AreEqual(((uint?)2, (EffectClass?)EffectClass.Entrance, (int?)10), (effect.ShapeId, effect.Class, effect.PresetId));

        string Running(double time)
        {
            return string.Join(" ", timeline.Evaluate(new TimelinePosition(1, TimeSpan.FromMilliseconds(time))).RunningEffects.Select(static running => running.TimeNodeId));
        }
    }
}
