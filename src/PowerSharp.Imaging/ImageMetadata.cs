// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>A keyword and text pair of an image: a PNG <c>tEXt</c>, <c>zTXt</c> or <c>iTXt</c> chunk, or a GIF comment.</summary>
/// <param name="Keyword">The keyword, for example <c>Title</c>; empty when the format has none.</param>
/// <param name="Text">The text.</param>
/// <param name="Language">The language tag of the text, or <see langword="null"/> when the entry states none.</param>
public sealed record ImageTextEntry(string Keyword, string Text, string? Language = null);

/// <summary>
/// What an image file states about itself besides its pixels (spec 14 FR-IMG-194): the orientation, the embedded ICC profile bytes,
/// text entries, the delays of animation frames and the loop count. Decoders fill it without applying any of it; only the options of
/// the decoder ask for orientation or colour conversion. The resolution is on <see cref="RasterImage.DpiX"/> and
/// <see cref="RasterImage.DpiY"/>.
/// </summary>
public sealed class ImageMetadata
{
    /// <summary>Gets an instance that states nothing: unspecified orientation, no profile, no text, no frames, loop count zero.</summary>
    public static ImageMetadata Empty { get; } = new();

    /// <summary>Gets the orientation that the file asks for; <see cref="ExifOrientation.Unspecified"/> when it states none.</summary>
    public ExifOrientation Orientation { get; init; } = ExifOrientation.Unspecified;

    /// <summary>Gets the bytes of the embedded ICC profile, or an empty value when the file has none.</summary>
    public ReadOnlyMemory<byte> IccProfile { get; init; }

    /// <summary>Gets the text entries in file order.</summary>
    public IReadOnlyList<ImageTextEntry> TextEntries { get; init; } = [];

    /// <summary>Gets the display time of each frame of an animation, in frame order; empty for a still image.</summary>
    public IReadOnlyList<TimeSpan> FrameDelays { get; init; } = [];

    /// <summary>Gets the number of times an animation plays; zero means forever.</summary>
    public int LoopCount { get; init; }
}
