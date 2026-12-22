// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

/// <summary>How <see cref="ImageProcessor.Quantize"/> reduces an image to a palette (spec 14 sections 3.5 and 6.11.3).</summary>
public sealed record QuantizeOptions
{
    private readonly QuantizerKind _quantizer;
    private readonly int _maxColors = 256;
    private readonly DitherKind _dither;
    private readonly IReadOnlyList<Rgba32>? _palette;

    /// <summary>Gets where the palette comes from; the default is <see cref="QuantizerKind.Wu"/>.</summary>
    public QuantizerKind Quantizer
    {
        get => _quantizer;
        init => _quantizer = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "Not a quantizer.");
    }

    /// <summary>Gets the most palette entries of the Wu quantizer, from 2 to 256; a fixed palette ignores it.</summary>
    public int MaxColors
    {
        get => _maxColors;
        init => _maxColors = value is >= 2 and <= 256 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "From 2 to 256.");
    }

    /// <summary>Gets the dithering; none by default.</summary>
    public DitherKind Dither
    {
        get => _dither;
        init => _dither = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "Not a dithering.");
    }

    /// <summary>Gets the palette of <see cref="QuantizerKind.Fixed"/>, from 1 to 256 colours, or <see langword="null"/> for the web colours and grays.</summary>
    public IReadOnlyList<Rgba32>? Palette
    {
        get => _palette;
        init => _palette = value is null or { Count: >= 1 and <= 256 } ? value : throw new ArgumentOutOfRangeException(nameof(value), value.Count, "From 1 to 256 colours.");
    }

    /// <summary>
    /// Gets the alpha from which a pixel is opaque, for outputs with one transparent entry (GIF), or <see langword="null"/>, the
    /// default, for outputs that keep alpha per entry (PNG).
    /// </summary>
    public byte? AlphaThreshold { get; init; }
}
