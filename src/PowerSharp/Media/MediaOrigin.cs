// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

/// <summary>Where the media of a frame comes from (spec 15, FR-MED-030).</summary>
/// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
public enum MediaOrigin
{
    /// <summary>Put into the presentation from a file, or nothing says otherwise.</summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    Inserted = 0,

    /// <summary>Recorded with the slide show: the frame is marked as narration.</summary>
    /// <remarks>Maps to <c>p15:isNarration</c> ([MS-PPTX]).</remarks>
    SlideRecording,

    /// <summary>A recording of the screen. No published markup marks one, so a file never gives this value.</summary>
    ScreenRecording,
}
