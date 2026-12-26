// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Media;

/// <summary>What an <see cref="ICaptionGenerator"/> is asked for.</summary>
/// <remarks>The result is a W3C WebVTT file.</remarks>
public sealed record CaptionGenerationRequest
{
    /// <summary>Gets the label of the track.</summary>
    /// <remarks>Maps to <c>p173:trackLst</c> ([MS-PPTX]).</remarks>
    public required string Label { get; init; }

    /// <summary>Gets the language hint, a BCP 47 tag; the track gets it too. <see langword="null"/> leaves the language to the generator.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the largest number of characters of one cue, or <see langword="null"/> for what the generator does by itself.</summary>
    /// <remarks>A cue is that of W3C WebVTT.</remarks>
    public int? MaxCueLength { get; init; }
}
