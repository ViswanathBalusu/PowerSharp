// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>The settled state of each step (T20.19.08, FR-ANI-589).</summary>
[TestClass]
public sealed class StepStatesTests
{
    [TestMethod]
    public void StepStates_AreTheStatesAtTheEndOfEachStep()
    {
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Auto(TimelineDeck.FadeIn(10, 300)),
            TimelineDeck.ClickGroups(TimelineDeck.After(0, TimelineDeck.Effect(11, TimelineDeck.Move(1000), "emph", 0)), TimelineDeck.After(1000, TimelineDeck.FadeIn(12, 500, shape: TimelineDeck.Button))),
            TimelineDeck.Click(TimelineDeck.FadeOut(13, 500))));

        IReadOnlyList<SlideAnimationState> states = timeline.GetStepStates();

        Assert.HasCount(timeline.ClickCount + 1, states);
        for (int step = 0; step < states.Count; step++)
        {
            SlideAnimationState expected = timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(timeline.GetStepDuration(step).Milliseconds!.Value)));
            Assert.IsTrue(expected.LooksLike(states[step]));
            Assert.AreEqual(expected.Position, states[step].Position);
            Assert.IsEmpty(states[step].RunningEffects);
        }

        Assert.AreEqual("True False True 0.4", FormattableString.Invariant($"{states[0].Shapes[2].IsVisible} {states[0].Shapes[3].IsVisible} {states[1].Shapes[3].IsVisible} {states[1].Shapes[2].Offset.X:0.######}"));
        Assert.IsFalse(states[2].Shapes[2].IsVisible);
        Assert.HasCount(3, states.ToArray());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => states[3]);
    }

    [TestMethod]
    public void StepStates_OfAnEffectWithoutAnEnd_IsThatAtTheCap()
    {
        // Ten seconds after it started, 200 ms into the step: a pass of 1600 ms is a quarter over.
        SlideTimeline timeline = TimelineDeck.Compile(TimelineDeck.Timing(
            TimelineDeck.Click(TimelineDeck.Effect(10, TimelineDeck.Move(1600), "emph", 0, delay: 200, attributes: "repeatCount=\"indefinite\"")), TimelineDeck.Click(TimelineDeck.FadeIn(11, shape: TimelineDeck.Button))));

        SlideAnimationState state = timeline.GetStepStates()[1];

        Assert.AreEqual(TimeSpan.FromMilliseconds(10_200), state.Position.Offset);
        Assert.AreEqual(0.1, state.Shapes[2].Offset.X, 1e-9);
        Assert.AreEqual(0.1, timeline.At(2, 0).Offset.X, 1e-9);
    }
}
