// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

/// <summary>
/// Reads and writes the playback of media in the timing of its slide (IR-MED-007, SR-MED-014): the start effect, the media node with its volume, and the settings on it. Register it with
/// <see cref="PowerSharp.Presentation.MediaTimingService"/>. <see cref="MediaFrame.Playback"/> and the operations for agents both go through it (FR-MED-045).
/// </summary>
/// <remarks>Maps to <c>p:audio</c>, <c>p:video</c> and <c>p:cMediaNode</c> (ECMA-376 Part 1, PresentationML).</remarks>
public interface IMediaTimingService
{
    /// <summary>Reads the playback of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The playback; <see cref="MediaPlayback.Default"/> for a frame that the timing does not name.</returns>
    /// <remarks>Maps to <c>p:cMediaNode</c> (ECMA-376 Part 1, PresentationML).</remarks>
    MediaPlayback GetPlayback(MediaFrame frame);

    /// <summary>Writes the playback of a frame. The values were checked.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="playback">The playback. <see cref="MediaStart.Custom"/> keeps the start that there is.</param>
    /// <remarks>Maps to <c>p:cMediaNode</c> (ECMA-376 Part 1, PresentationML).</remarks>
    void SetPlayback(MediaFrame frame, MediaPlayback playback);

    /// <summary>Gets whether the timing marks a frame as recorded narration.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns><see langword="true"/> for narration.</returns>
    /// <remarks>Maps to <c>p:audio@isNarration</c> (ECMA-376 Part 1, PresentationML).</remarks>
    bool IsNarration(MediaFrame frame);
}
