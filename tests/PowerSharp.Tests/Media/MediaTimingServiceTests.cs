// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;

namespace PowerSharp.Tests.Media;

/// <summary>The contract of the timing service (T15.03.02, IR-MED-007, FR-MED-040, SR-MED-014).</summary>
[TestClass]
public sealed class MediaTimingServiceTests
{
    [TestMethod]
    public void ThePlayback_IsReadAndWrittenThroughTheService()
    {
        using var presentation = Presentation.Create();
        AudioFrame frame = RecordingTimingService.NewSound(presentation);
        var service = new RecordingTimingService();
        presentation.MediaTimingService = service;
        MediaPlayback playback = MediaPlayback.Default with { Start = MediaStart.Automatically, Loop = true, PlayAcrossSlides = int.MaxValue };

        frame.Playback = playback;

        Assert.AreEqual(playback, frame.Playback);
        CollectionAssert.AreEqual(new[] { "set " + frame.Name + " " + playback, "get " + frame.Name }, service.Calls);
    }

    [TestMethod]
    public void ValuesThatAreNotValid_DoNotReachTheService()
    {
        using var presentation = Presentation.Create();
        AudioFrame frame = RecordingTimingService.NewSound(presentation);
        var service = new RecordingTimingService();
        presentation.MediaTimingService = service;

        _ = Assert.ThrowsExactly<ArgumentException>(() => frame.Playback = MediaPlayback.Default with { FullScreen = true });
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => frame.Playback = null!);
        Assert.IsEmpty(service.Calls);
    }
}
