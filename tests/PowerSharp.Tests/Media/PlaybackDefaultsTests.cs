// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.Tests.Media;

/// <summary>The playback without a timing service (T15.03.03, FR-MED-041).</summary>
[TestClass]
public sealed class PlaybackDefaultsTests
{
    [TestMethod]
    public void WithoutAService_ThePlaybackIsTheDefault()
    {
        using var presentation = Presentation.Create();
        presentation.MediaTimingService = null;

        MediaPlayback playback = RecordingTimingService.NewSound(presentation).Playback;

        Assert.AreEqual(new MediaPlayback(MediaStart.InClickSequence, new MediaVolume(Ratio.FromPercent(50), false), false, false, false, 1, false), playback);
    }

    [TestMethod]
    public void WithoutAService_ThePlaybackCannotBeSet()
    {
        using var presentation = Presentation.Create();
        presentation.MediaTimingService = null;
        AudioFrame frame = RecordingTimingService.NewSound(presentation);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => frame.Playback = MediaPlayback.Default);

        Assert.Contains(nameof(IMediaTimingService), error.Message);
    }
}
