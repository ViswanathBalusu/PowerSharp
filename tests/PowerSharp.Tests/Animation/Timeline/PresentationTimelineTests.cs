// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Limits;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>Transitions, equal frames and several slides (T20.19.05, FR-ANI-581, FR-ANI-584, FR-ANI-586).</summary>
[TestClass]
public sealed class PresentationTimelineTests
{
    private static readonly FrameEnumerationOptions s_ten = new() { FramesPerSecond = 10 };

    // A transition of 400 ms.
    private static readonly string s_fade = AnimationDeck.Alternate("p14", " p14:dur=\"400\"", "<p:fade/>", "", "<p:fade/>");

    private static Presentation Load(string slide1, string slide2 = "")
    {
        return AnimationDeck.Load(AnimationDeck.Build(slide1, slide2, shapes: TimelineDeck.Shapes));
    }

    [TestMethod]
    public void Transition_ComesFirstWithItsProgress()
    {
        using Presentation presentation = Load(s_fade + TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 500))));
        var timeline = SlideTimeline.Compile(presentation.Slides[0]);

        AnimationFrame[] frames = [.. timeline.EnumerateFrames(s_ten)];
        Assert.HasCount(10, frames);
        Assert.AreEqual("0 0.25 0.5 0.75", string.Join(" ", frames[..4].Select(static frame => FormattableString.Invariant($"{frame.TransitionProgress:0.##}"))));
        Assert.IsTrue(frames[..4].All(static frame => frame.Position == default));
        Assert.IsNull(frames[4].TransitionProgress);
        Assert.AreEqual(new TimelinePosition(0, TimeSpan.FromMilliseconds(100)), frames[5].Position);

        Assert.HasCount(6, timeline.EnumerateFrames(s_ten with { IncludeTransition = false }).ToArray());
    }

    [TestMethod]
    public void EqualFrames_AreMarked()
    {
        using Presentation presentation = Load(s_fade + TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 300)), TimelineDeck.Click(TimelineDeck.FadeOut(11, 100))));
        AnimationFrame[] frames = [.. SlideTimeline.Compile(presentation.Slides[0]).EnumerateFrames(s_ten with { Advance = AdvancePolicy.ClickAfterDelay, ClickDelay = TimeSpan.FromMilliseconds(500) })];

        // The transition has the first four frames. The fade is over at 700 ms, the fade out starts at 1200 ms and is over at 1300 ms, and the last delay ends at 1800 ms.
        Assert.AreEqual("--------====--=====", string.Concat(frames.Select(static frame => frame.SameAsPrevious ? '=' : '-')));
    }

    [TestMethod]
    public void Slides_FollowEachOther()
    {
        using Presentation presentation = Load(TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 250))), s_fade + TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 200))));

        PresentationFrame[] frames = [.. PresentationTimeline.EnumerateFrames(presentation.Slides, s_ten)];

        // The first slide takes 250 ms, so that the second one starts between two frames: its transition takes until 650 ms and its effect until 850 ms.
        Assert.AreEqual("0 0 0 1 1 1 1 1 1 1", string.Join(" ", frames.Select(static frame => frame.Slide)));
        Assert.AreEqual("0 1 2 3 4 5 6 7 8 9", string.Join(" ", frames.Select(static frame => frame.Frame.Index)));
        Assert.AreEqual(0.125, frames[3].Frame.TransitionProgress!.Value, 1e-9);
        Assert.AreEqual(new TimelinePosition(0, TimeSpan.FromMilliseconds(50)), frames[7].Frame.Position);
        Assert.AreEqual(presentation.Slides[1].Id, frames[3].SlideId);
        Assert.AreEqual(FrameEndReason.Completed, frames[2].Frame.End!.Reason);
        Assert.AreEqual(FrameEndReason.Completed, frames[^1].Frame.End!.Reason);
        Assert.IsTrue(frames[^1].Frame.State.IsStatic);
        Assert.AreEqual(TimeSpan.FromMilliseconds(900), frames[^1].Frame.Time);
    }

    [TestMethod]
    public void FrameLimit_IsForTheWholeShow()
    {
        using Presentation presentation = Load(TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 1000))), TimelineDeck.Timing(TimelineDeck.Auto(TimelineDeck.FadeIn(10, 1000))));
        var limited = new TimelineOptions { Limits = ResourceLimits.Server with { MaxAnimationFrames = 13 } };

        PresentationFrame[] frames = [.. PresentationTimeline.EnumerateFrames(presentation.Slides, s_ten, limited)];

        Assert.HasCount(13, frames);
        Assert.AreEqual((1, FrameEndReason.FrameLimit), (frames[^1].Slide, frames[^1].Frame.End!.Reason));
    }

    [TestMethod]
    public void WrongArguments_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => PresentationTimeline.EnumerateFrames(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => PresentationTimeline.EnumerateFrames([null!]));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => PresentationTimeline.EnumerateFrames([], new FrameEnumerationOptions { FramesPerSecond = -1 }));
        Assert.IsEmpty(PresentationTimeline.EnumerateFrames([]).ToArray());
    }
}
