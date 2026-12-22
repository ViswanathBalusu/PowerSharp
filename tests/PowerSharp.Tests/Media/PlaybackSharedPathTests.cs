// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.Tests.Media;

/// <summary>The operation and the typed API take one way to the timing (T15.03.04, FR-MED-045, TR-MED-010).</summary>
[TestClass]
public sealed class PlaybackSharedPathTests
{
    [TestMethod]
    public void TheOperationAndTheProperty_MakeTheSameCalls()
    {
        List<string> typed = Record(static frame => frame.Playback = frame.Playback with { Start = MediaStart.WhenClicked, Volume = new MediaVolume(Ratio.FromPercent(30), false), Loop = true, PlayAcrossSlides = 3 });
        List<string> operation = Record(static frame => MediaPlaybackApplier.Apply(frame, new MediaPlaybackChange { Start = MediaStart.WhenClicked, Volume = Ratio.FromPercent(30), Loop = true, PlayAcrossSlides = 3 }));

        CollectionAssert.AreEqual(typed, operation);
        Assert.HasCount(2, operation);
    }

    [TestMethod]
    public void ValuesThatTheOperationLeavesOut_Stay()
    {
        using var presentation = Presentation.Create();
        AudioFrame frame = RecordingTimingService.NewSound(presentation);
        presentation.MediaTimingService = new RecordingTimingService();
        MediaPlayback before = MediaPlayback.Default with { Rewind = true, HideWhenNotPlaying = true, Volume = MediaVolume.Loud };
        frame.Playback = before;

        MediaPlaybackApplier.Apply(frame, new MediaPlaybackChange { Muted = true });

        Assert.AreEqual(before with { Volume = new MediaVolume(Ratio.One, true) }, frame.Playback);
    }

    [TestMethod]
    public void TheOperation_IsRefusedForTheSameReasons()
    {
        using var presentation = Presentation.Create();
        presentation.MediaTimingService = null;
        AudioFrame frame = RecordingTimingService.NewSound(presentation);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => MediaPlaybackApplier.Apply(frame, new MediaPlaybackChange { Loop = true }));
        presentation.MediaTimingService = new RecordingTimingService();
        _ = Assert.ThrowsExactly<ArgumentException>(() => MediaPlaybackApplier.Apply(frame, new MediaPlaybackChange { FullScreen = true }));
    }

    private static List<string> Record(Action<MediaFrame> change)
    {
        using var presentation = Presentation.Create();
        AudioFrame frame = RecordingTimingService.NewSound(presentation);
        var service = new RecordingTimingService();
        presentation.MediaTimingService = service;
        change(frame);
        return service.Calls;
    }
}
