// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.Tests.Media;

/// <summary>The values of the playback (T15.03.01, FR-MED-042 to FR-MED-044).</summary>
[TestClass]
public sealed class MediaPlaybackValueTests
{
    [TestMethod]
    public void Presets_AreTheOnesOfPowerPoint()
    {
        Assert.AreEqual(new MediaVolume(Ratio.FromPercent(25), false), MediaVolume.Low);
        Assert.AreEqual(new MediaVolume(Ratio.FromPercent(50), false), MediaVolume.Medium);
        Assert.AreEqual(new MediaVolume(Ratio.FromPercent(100), false), MediaVolume.Loud);
        Assert.IsTrue(MediaVolume.Mute.Muted);
    }

    [TestMethod]
    [DataRow(0, false, MediaVolumePreset.Mute)]
    [DataRow(12, false, MediaVolumePreset.Mute)]
    [DataRow(13, false, MediaVolumePreset.Low)]
    [DataRow(37, false, MediaVolumePreset.Low)]
    [DataRow(38, false, MediaVolumePreset.Medium)]
    [DataRow(74, false, MediaVolumePreset.Medium)]
    [DataRow(75, false, MediaVolumePreset.Loud)]
    [DataRow(80, false, MediaVolumePreset.Loud)]
    [DataRow(80, true, MediaVolumePreset.Mute)]
    public void TheNearestPreset_DoesNotRoundTheLevel(int percent, bool muted, MediaVolumePreset expected)
    {
        var volume = new MediaVolume(Ratio.FromPercent(percent), muted);

        Assert.AreEqual(expected, volume.NearestPreset);
        Assert.AreEqual(Ratio.FromPercent(percent), volume.Level);
    }

    [TestMethod]
    public void OnlyAVideo_FillsTheScreen()
    {
        MediaPlayback playback = MediaPlayback.Default with { FullScreen = true };

        playback.Check(MediaKind.Video, "value");
        _ = Assert.ThrowsExactly<ArgumentException>(() => playback.Check(MediaKind.Audio, "value"));
    }

    [TestMethod]
    public void ValuesOutOfRange_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (MediaPlayback.Default with { PlayAcrossSlides = 0 }).Check(MediaKind.Audio, "value"));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (MediaPlayback.Default with { Start = (MediaStart)9 }).Check(MediaKind.Audio, "value"));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (MediaPlayback.Default with { Volume = new MediaVolume(Ratio.FromPercent(101), false) }).Check(MediaKind.Audio, "value"));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => (MediaPlayback.Default with { Volume = new MediaVolume(Ratio.FromPercent(-1), true) }).Check(MediaKind.Audio, "value"));
    }
}
