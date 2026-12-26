// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Media;

/// <summary>What starts media in a slide show (FR-MED-042). Playing across slides is <see cref="MediaPlayback.PlayAcrossSlides"/>.</summary>
/// <remarks>Maps to the start conditions of the media node (ECMA-376 Part 1, PresentationML, <c>p:audio</c> and <c>p:video</c>).</remarks>
public enum MediaStart
{
    /// <summary>The next click of the slide starts it.</summary>
    InClickSequence = 0,

    /// <summary>It starts by itself.</summary>
    Automatically = 1,

    /// <summary>A click on its frame starts it.</summary>
    WhenClicked = 2,

    /// <summary>The timing of the slide matches none of the others. Setting it keeps the timing that there is.</summary>
    Custom = 3,
}

/// <summary>How media plays in a slide show (spec 15 section 3.2, FR-MED-040 to FR-MED-044).</summary>
/// <param name="Start">What starts it.</param>
/// <param name="Volume">The volume.</param>
/// <param name="Loop">Whether it starts again at its end until it is stopped.</param>
/// <param name="Rewind">Whether it goes back to its start after it was played.</param>
/// <param name="HideWhenNotPlaying">Whether the frame is hidden while it does not play.</param>
/// <param name="PlayAcrossSlides">The number of slides that it plays on: 1 for its own slide, and <see cref="int.MaxValue"/> for all slides until the end.</param>
/// <param name="FullScreen">Whether a video fills the screen while it plays.</param>
/// <remarks>Maps to <c>p:cMediaNode</c> (ECMA-376 Part 1, PresentationML).</remarks>
public sealed record MediaPlayback(MediaStart Start, MediaVolume Volume, bool Loop, bool Rewind, bool HideWhenNotPlaying, int PlayAcrossSlides, bool FullScreen)
{
    /// <summary>Gets the playback of media without timing of its own: in the click sequence, medium volume, once, shown, on its slide, in its frame (FR-MED-041).</summary>
    public static MediaPlayback Default { get; } = new(MediaStart.InClickSequence, MediaVolume.Medium, Loop: false, Rewind: false, HideWhenNotPlaying: false, PlayAcrossSlides: 1, FullScreen: false);

    /// <summary>Checks the values for a frame.</summary>
    /// <param name="kind">The kind of the frame.</param>
    /// <param name="paramName">The argument that has the playback.</param>
    /// <exception cref="ArgumentOutOfRangeException">The start is no defined value, the level is not from 0 to 1, or the number of slides is less than 1.</exception>
    /// <exception cref="ArgumentException">A sound is to fill the screen (FR-MED-044).</exception>
    internal void Check(MediaKind kind, string paramName)
    {
        if (!Enum.IsDefined(Start))
        {
            throw new ArgumentOutOfRangeException(paramName, Start, "The value is not a start mode.");
        }

        if (Volume.Level < Ratio.Zero || Volume.Level > Ratio.One)
        {
            throw new ArgumentOutOfRangeException(paramName, Volume.Level, "A volume is from 0 to 1.");
        }

        if (PlayAcrossSlides < 1)
        {
            throw new ArgumentOutOfRangeException(paramName, PlayAcrossSlides, "Media plays on at least one slide.");
        }

        if (FullScreen && kind != MediaKind.Video)
        {
            throw new ArgumentException("Only a video can fill the screen.", paramName);
        }
    }
}
