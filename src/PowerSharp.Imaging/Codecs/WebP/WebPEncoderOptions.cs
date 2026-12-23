// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>The options of the WebP encoder.</summary>
/// <remarks>Lossless WebP is the VP8L bitstream of RFC 9649 section 3 in the RIFF container of section 2.</remarks>
public sealed record WebPEncoderOptions : EncoderOptions
{
    private readonly bool _lossless = true;

    /// <summary>Gets whether the pixels are kept exactly (VP8L). Lossy WebP cannot be written yet, so the value must be <see langword="true"/>.</summary>
    public bool Lossless
    {
        get => _lossless;
        init => _lossless = value ? true : throw new ArgumentOutOfRangeException(nameof(value), "Lossy WebP cannot be written yet.");
    }

    internal override ImageFormat Format => ImageFormat.WebP;
}
