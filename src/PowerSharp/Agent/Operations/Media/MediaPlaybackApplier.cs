// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Media;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>The values of a <c>setMediaPlayback</c> operation; <see langword="null"/> keeps what the frame has.</summary>
internal sealed record MediaPlaybackChange
{
    public MediaStart? Start { get; init; }

    public Ratio? Volume { get; init; }

    public bool? Muted { get; init; }

    public bool? Loop { get; init; }

    public bool? Rewind { get; init; }

    public bool? HideWhenNotPlaying { get; init; }

    public int? PlayAcrossSlides { get; init; }

    public bool? FullScreen { get; init; }
}

/// <summary>
/// Applies the values of <c>setMediaPlayback</c> through <see cref="MediaFrame.Playback"/>, so that the operation and the typed API make the same calls of the timing service (FR-MED-045, T15.03.04).
/// </summary>
internal static class MediaPlaybackApplier
{
    /// <summary>Changes the playback of a frame; the service is called once, whatever number of values the change has.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="change">The values.</param>
    /// <exception cref="ArgumentException">A value is not valid for the frame.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no timing service.</exception>
    public static void Apply(MediaFrame frame, MediaPlaybackChange change)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(change);
        MediaPlayback current = frame.Playback;
        frame.Playback = current with
        {
            Start = change.Start ?? current.Start,
            Volume = new MediaVolume(change.Volume ?? current.Volume.Level, change.Muted ?? current.Volume.Muted),
            Loop = change.Loop ?? current.Loop,
            Rewind = change.Rewind ?? current.Rewind,
            HideWhenNotPlaying = change.HideWhenNotPlaying ?? current.HideWhenNotPlaying,
            PlayAcrossSlides = change.PlayAcrossSlides ?? current.PlayAcrossSlides,
            FullScreen = change.FullScreen ?? current.FullScreen,
        };
    }
}
