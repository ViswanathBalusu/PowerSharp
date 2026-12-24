// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>The options of the WebP encoder.</summary>
/// <remarks>
/// Lossless WebP is the VP8L bitstream of RFC 9649 section 3 in the RIFF container of section 2. Lossy WebP is a VP8 key frame (RFC 6386)
/// with 4:2:0 chroma, and an image with alpha keeps its alpha exactly in an ALPH chunk. The same pixels and options give the same bytes on
/// every platform.
/// </remarks>
public sealed record WebPEncoderOptions : EncoderOptions
{
    private readonly int _quality = 85;

    /// <summary>Gets whether the pixels are kept exactly (VP8L). The default is <see langword="true"/>; <see langword="false"/> writes lossy WebP (VP8).</summary>
    public bool Lossless { get; init; } = true;

    /// <summary>Gets the quality of lossy WebP from 1 (smallest file) to 100 (best picture). The default is 85. Lossless WebP ignores it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is outside 1 to 100.</exception>
    public int Quality
    {
        get => _quality;
        init => _quality = value is >= 1 and <= 100 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The quality is from 1 to 100.");
    }

    internal override ImageFormat Format => ImageFormat.WebP;
}
