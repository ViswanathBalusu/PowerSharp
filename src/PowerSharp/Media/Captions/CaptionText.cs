// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

/// <summary>The plain text of caption tracks, for the text search and <c>DeckView</c> (FR-MED-066). It is text of the document, and so untrusted.</summary>
internal static class CaptionText
{
    /// <summary>Gets the cue text of a track without markup; empty for a track with no readable cue.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The lines of the cues.</returns>
    internal static string Get(CaptionTrack track)
    {
        return track.Parse().GetPlainText();
    }
}
