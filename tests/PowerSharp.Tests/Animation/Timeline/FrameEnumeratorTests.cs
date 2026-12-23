// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>The frames of a slide (T20.19.04, FR-ANI-580, FR-ANI-582, FR-ANI-583).</summary>
[TestClass]
public sealed class FrameEnumeratorTests
{
    private static readonly FrameEnumerationOptions s_ten = new() { FramesPerSecond = 10 };

    private static readonly string s_oneClick = TimelineDeck.Timing(TimelineDeck.Click(TimelineDeck.FadeIn(10, 500)));

    private static readonly string s_endless = TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.Effect(10, TimelineDeck.Move(1000), "emph", 0, attributes: "repeatCount=\"indefinite\"")));

    [TestMethod]
    public void Times_ComeFromTheNumberOfTheFrame_ForTenMinutes()
    {
        // 29.97 frames per second have no exact time in ticks; adding them up would drift.
        const double Rate = 29.97;
        var options = new FrameEnumerationOptions { FramesPerSecond = Rate, IndefiniteRepeatCap = TimeSpan.FromMinutes(20) };
        AnimationFrame? last = null;
        long count = 0;
        foreach (AnimationFrame frame in TimelineDeck.Compile(s_endless).EnumerateFrames(options))
        {
            Assert.AreEqual(count, frame.Index);
            count++;
            if (frame.Index % 1000 == 0)
            {
                Assert.AreEqual(frame.Index / Rate, frame.Time.TotalSeconds, 1e-7);
                Assert.AreEqual(0.4 * (frame.Index / Rate % 1), frame.State.Shapes[2].Offset.X, 1e-5);
            }

            last = frame;
        }

        // 600 s * 29.97 = 17982 is a whole number, so that the last frame is exactly at ten minutes.
        Assert.AreEqual(17982, last!.Index);
        Assert.AreEqual(TimeSpan.FromMinutes(10), last.Time);
        Assert.AreEqual(new FrameEnd(FrameEndReason.MaxDuration, 0, HasCutIndefinite: true), last.End);
    }

    [TestMethod]
    public void ClickAfterDelay_ClicksWhenAStepHasSettled()
    {
        AnimationFrame[] frames = [.. TimelineDeck.Compile(s_oneClick).EnumerateFrames(s_ten with { Advance = AdvancePolicy.ClickAfterDelay })];

        // Step 0 takes the second of the delay, step 1 takes 500 ms and a second: 2500 ms.
        Assert.HasCount(26, frames);
        Assert.AreEqual(new TimelinePosition(0, TimeSpan.FromMilliseconds(900)), frames[9].Position);
        Assert.AreEqual(new TimelinePosition(1, TimeSpan.Zero), frames[10].Position);
        Assert.AreEqual(0.4, frames[12].State.Shapes[2].Filter!.Progress, 1e-9);
        Assert.IsTrue(frames[15].State.IsStatic);
        Assert.AreEqual(new FrameEnd(FrameEndReason.Completed, 0, HasCutIndefinite: false), frames[25].End);
        Assert.IsTrue(frames[..25].All(static frame => frame.End is null));
    }

    [TestMethod]
    public void StopAtClicks_EndsWhereTheSlideWaits()
    {
        AnimationFrame frame = TimelineDeck.Compile(s_oneClick).EnumerateFrames(s_ten with { Advance = AdvancePolicy.StopAtClicks }).Single();
        Assert.AreEqual(new FrameEnd(FrameEndReason.WaitingForClick, 1, HasCutIndefinite: false), frame.End);

        string timing = TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 500)), TimelineDeck.Click(TimelineDeck.FadeOut(11)), TimelineDeck.Click(TimelineDeck.FadeIn(12)));
        AnimationFrame[] frames = [.. TimelineDeck.Compile(timing).EnumerateFrames(s_ten with { Advance = AdvancePolicy.StopAtClicks })];
        Assert.HasCount(6, frames);
        Assert.AreEqual(2, frames[^1].End!.RemainingSteps);
        Assert.IsTrue(frames[^1].State.IsStatic);
    }

    [TestMethod]
    [DataRow("<p:transition advTm=\"2000\"/>", 21, DisplayName = "the time of the slide is longer")]
    [DataRow("<p:transition advTm=\"200\"/>", 6, DisplayName = "the effects are longer")]
    [DataRow("", 6, DisplayName = "no time of the slide")]
    public void UseSlideTimings_EndsWithTheSlide(string transition, int expected)
    {
        Slide slide = TimelineDeck.Load(TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 500)), TimelineDeck.Click(TimelineDeck.FadeOut(11))), transition: transition);

        AnimationFrame[] frames = [.. SlideTimeline.Compile(slide).EnumerateFrames(s_ten)];

        Assert.HasCount(expected, frames);
        Assert.AreEqual(new FrameEnd(FrameEndReason.Completed, 1, HasCutIndefinite: false), frames[^1].End);
    }

    [TestMethod]
    public void EffectWithoutAnEnd_IsCutOffAtTheCap()
    {
        AnimationFrame[] frames = [.. TimelineDeck.Compile(s_endless).EnumerateFrames(s_ten with { IndefiniteRepeatCap = TimeSpan.FromSeconds(2) })];

        Assert.HasCount(21, frames);
        Assert.AreEqual(new FrameEnd(FrameEndReason.Completed, 0, HasCutIndefinite: true), frames[^1].End);
    }

    [TestMethod]
    public void EndBetweenTwoFrames_GetsAFrameOfItsOwn()
    {
        // 500 ms at 3 frames per second: 0, 333 and 667 ms, where the last one shows the end.
        AnimationFrame[] frames = [.. TimelineDeck.Compile(TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 500)))).EnumerateFrames(new FrameEnumerationOptions { FramesPerSecond = 3 })];

        Assert.HasCount(3, frames);
        Assert.IsTrue(frames[2].State.IsStatic);
        Assert.IsNotNull(frames[2].End);
    }

    [TestMethod]
    public void FrameLimit_StopsOrFails()
    {
        SlideTimeline clamped = TimelineDeck.Compile(s_endless, new TimelineOptions { Limits = ResourceLimits.Server with { MaxAnimationFrames = 5 } });
        AnimationFrame[] frames = [.. clamped.EnumerateFrames(s_ten)];
        Assert.HasCount(5, frames);
        Assert.AreEqual(FrameEndReason.FrameLimit, frames[^1].End!.Reason);

        var failing = new TimelineOptions
        {
            Limits = ResourceLimits.Server with { MaxAnimationFrames = 5, ActionOverrides = new Dictionary<LimitId, LimitAction> { [LimitIds.MaxAnimationFrames] = LimitAction.Fail } },
        };
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => TimelineDeck.Compile(s_endless, failing).EnumerateFrames(s_ten));
        Assert.AreEqual(LimitIds.MaxAnimationFrames, exception.LimitId);
        Assert.HasCount(1, TimelineDeck.Compile(s_oneClick, failing).EnumerateFrames(s_ten).ToArray());
    }

    [TestMethod]
    public void Options_ThatAreNotValid_Throw()
    {
        SlideTimeline timeline = TimelineDeck.Compile(s_oneClick);
        FrameEnumerationOptions[] wrong =
        [
            s_ten with { FramesPerSecond = 0 }, s_ten with { FramesPerSecond = 120.5 }, s_ten with { FramesPerSecond = double.NaN }, s_ten with { ClickDelay = TimeSpan.Zero }, s_ten with { MaxDuration = TimeSpan.FromSeconds(-1) },
            s_ten with { IndefiniteRepeatCap = TimeSpan.Zero }, s_ten with { Advance = (AdvancePolicy)9 },
        ];
        foreach (FrameEnumerationOptions options in wrong)
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => timeline.EnumerateFrames(options), options.ToString());
        }

        Assert.HasCount(1, timeline.EnumerateFrames(new FrameEnumerationOptions { FramesPerSecond = 120 }).ToArray());
    }

    [TestMethod]
    public void Cancellation_StopsBeforeTheNextFrame()
    {
        using var source = new CancellationTokenSource();
        using IEnumerator<AnimationFrame> frames = TimelineDeck.Compile(s_endless).EnumerateFrames(s_ten, source.Token).GetEnumerator();
        Assert.IsTrue(frames.MoveNext());
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => frames.MoveNext());
    }
}
