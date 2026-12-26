// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Media;

/// <summary>
/// What the headers of an audio or video file say (spec 15 section 6.2, FR-MED-080). Nothing is decoded, and a value that the headers do not give is <see langword="null"/>.
/// </summary>
/// <remarks>The headers are those of ISO/IEC 14496-12, RIFF (WAVE, AVI), ASF and MPEG audio.</remarks>
public sealed record MediaProbeInfo
{
    /// <summary>Gets the duration.</summary>
    /// <remarks>Read from <c>moov/mvhd</c> (ISO/IEC 14496-12), the chunks of RIFF, the file properties of ASF or the frames of MPEG audio.</remarks>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets the width of the video in pixels.</summary>
    /// <remarks>Read from <c>trak/tkhd</c> (ISO/IEC 14496-12), the stream headers of AVI or the stream properties of ASF.</remarks>
    public int? VideoWidth { get; init; }

    /// <summary>Gets the height of the video in pixels.</summary>
    /// <remarks>Read from <c>trak/tkhd</c> (ISO/IEC 14496-12), the stream headers of AVI or the stream properties of ASF.</remarks>
    public int? VideoHeight { get; init; }

    /// <summary>Gets the average number of frames per second.</summary>
    public double? FrameRate { get; init; }

    /// <summary>Gets the number of audio channels.</summary>
    public int? AudioChannels { get; init; }

    /// <summary>Gets the audio sampling rate in hertz.</summary>
    public int? AudioSampleRate { get; init; }

    /// <summary>Gets the identifier of the video codec: the four-character code of the container.</summary>
    /// <remarks>Read from <c>stsd</c> (ISO/IEC 14496-12), the stream headers of AVI or the stream properties of ASF.</remarks>
    public string? VideoCodec { get; init; }

    /// <summary>Gets the identifier of the audio codec: a four-character code, a wave format tag such as <c>0x0001</c>, or <c>mp1</c>, <c>mp2</c> or <c>mp3</c>.</summary>
    /// <remarks>Read from <c>stsd</c> (ISO/IEC 14496-12), <c>fmt </c> of WAVE, the stream properties of ASF or the frame header of MPEG audio.</remarks>
    public string? AudioCodec { get; init; }

    /// <summary>Gets a value indicating whether the file was unknown, truncated or damaged, or the read budget ran out, so that values may be missing.</summary>
    public bool IsPartial { get; init; }
}
