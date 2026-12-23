// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Compiling a slide (T20.16.01, FR-ANI-400).</summary>
[TestClass]
public sealed class TimelineCompileTests
{
    [TestMethod]
    public void Compile_SlideWithoutTiming_HasOneStepAndNoShapes()
    {
        var timeline = SlideTimeline.Compile(TimelineDeck.Load(string.Empty));

        Assert.AreEqual(0, timeline.ClickCount);
        Assert.IsFalse(timeline.HasAnimations);
        Assert.AreEqual(TimeValue.Zero, timeline.GetStepDuration(0));
        SlideAnimationState state = timeline.Evaluate(new TimelinePosition(0, TimeSpan.FromSeconds(5)));
        Assert.IsEmpty(state.Shapes);
        Assert.IsTrue(state.IsStatic);
        Assert.IsNull(timeline.ReducedMotion);
        Assert.AreEqual(TransitionKind.None, timeline.Transition.Kind);
    }

    [TestMethod]
    public void Compile_TwoClicks_CountsThemAndGivesTheirDurations()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10, 500)), TimelineDeck.Click(TimelineDeck.FadeOut(11, 700))));

        Assert.AreEqual(2, timeline.ClickCount);
        Assert.IsTrue(timeline.HasAnimations);
        Assert.AreEqual(TimeValue.Zero, timeline.GetStepDuration(0));
        Assert.AreEqual(TimeValue.FromMilliseconds(500), timeline.GetStepDuration(1));
        Assert.AreEqual(TimeValue.FromMilliseconds(700), timeline.GetStepDuration(2));
    }

    [TestMethod]
    public void Compile_TargetOfThePlaceOfAShape_IsResolved()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10), TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));

        CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, timeline.Evaluate(default).Shapes.Keys.ToArray());
    }

    [TestMethod]
    public void Evaluate_AfterAChangeOfThePresentation_Throws()
    {
        Slide slide = TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10))));
        var timeline = SlideTimeline.Compile(slide);
        IReadOnlyList<SlideAnimationState> steps = timeline.GetStepStates();
        IEnumerable<AnimationFrame> frames = timeline.EnumerateFrames();
        _ = steps[0];

        slide.Shapes.Shapes[0].Name = "changed";

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => timeline.Evaluate(default));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => timeline.GetStepDuration(0));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => timeline.GetStepStates());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => timeline.GetEvents(0));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => timeline.Explain(2, default));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => steps[0]);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => frames.First());
        Assert.AreEqual(1, SlideTimeline.Compile(slide).ClickCount);
    }

    [TestMethod]
    public void Compile_DoesNotChangeThePresentation()
    {
        Slide slide = TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10))));
        long version = slide.Presentation!.Version;

        _ = SlideTimeline.Compile(slide, new TimelineOptions { ReducedMotion = true }).Evaluate(new TimelinePosition(1, TimeSpan.Zero));

        Assert.AreEqual(version, slide.Presentation.Version);
    }

    [TestMethod]
    public void Compile_WrongArguments_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => SlideTimeline.Compile(null!));
        Slide slide = TimelineDeck.Load(string.Empty);
        _ = Assert.ThrowsExactly<ArgumentException>(() => SlideTimeline.Compile(slide, new TimelineOptions { Limits = null! }));
        var timeline = SlideTimeline.Compile(slide);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timeline.Evaluate(new TimelinePosition(1, TimeSpan.Zero)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timeline.Evaluate(new TimelinePosition(-1, TimeSpan.Zero)));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => timeline.Evaluate(new TimelinePosition(0, TimeSpan.FromMilliseconds(-1))));
        slide.Presentation!.Slides.Remove(slide);
        _ = Assert.ThrowsExactly<ArgumentException>(() => SlideTimeline.Compile(slide));
    }

    [TestMethod]
    public void Compile_NodesThatStartEachOther_AreCutOffAndReported()
    {
        // Each of the two starts when the other one ends, for ever and without time.
        string first = "<p:par><p:cTn id=\"20\" dur=\"0\"><p:stCondLst><p:cond delay=\"0\"/><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"21\"/></p:cond></p:stCondLst></p:cTn></p:par>";
        string second = "<p:par><p:cTn id=\"21\" dur=\"0\"><p:stCondLst><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"20\"/></p:cond></p:stCondLst></p:cTn></p:par>";

        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Root(first + second), out string[] codes);

        Assert.AreEqual("PS2016", string.Join(" ", codes));
        Assert.AreEqual(0, timeline.ClickCount);
    }

    [TestMethod]
    public void Compile_HugeRepeatCounts_TakesNoTime()
    {
        string inner = TimelineDeck.Move(1, attributes: "repeatCount=\"1000000000\" autoRev=\"1\"");
        string nested = inner;
        for (int i = 0; i < 20; i++)
        {
            nested = $"<p:par><p:cTn id=\"#\" repeatCount=\"1000000000\" fill=\"hold\"><p:childTnLst>{nested}</p:childTnLst></p:cTn></p:par>";
        }

        var timeline = SlideTimeline.Compile(TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, nested, "emph", 0)))));

        TargetAnimationState state = timeline.At(1, 86_400_000);
        Assert.IsTrue(double.IsFinite(state.Offset.X));
        Assert.IsTrue(timeline.GetStepDuration(1).Milliseconds > 0);
    }

    [TestMethod]
    [Timeout(20_000, CooperativeCancellation = true)]
    public void Compile_ThousandsOfNodes_IsFast()
    {
        string effects = string.Concat(Enumerable.Range(0, 3000).Select(static i => TimelineDeck.Effect(10_000 + i, TimelineDeck.Move(100, "0.0001"), "emph", 0, delay: i)));
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(effects)), new TimelineOptions { Limits = ResourceLimits.Untrusted });

        // Each effect starts from the declared place: the last one that has started decides.
        Assert.AreEqual(0.0001, timeline.At(1, 60_000).Offset.X, 1e-9);
        Assert.AreEqual(TimeValue.FromMilliseconds(3099), timeline.GetStepDuration(1));
    }

    [TestMethod]
    public void Evaluate_FromSeveralThreads_GivesTheSame()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0))));

        _ = Parallel.For(0, 1000, i => Assert.AreEqual(0.4 * (i % 1000) / 1000, timeline.At(1, i % 1000).Offset.X, 1e-12));
    }
}
