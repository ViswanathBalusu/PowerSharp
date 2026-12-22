// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>What happens to the area of a GIF frame before the next one is drawn (GIF89a section 23).</summary>
public enum GifDisposal
{
    /// <summary>Nothing is specified.</summary>
    None = 0,

    /// <summary>The frame stays in place.</summary>
    Keep = 1,

    /// <summary>The area is cleared (to transparent, as browsers do).</summary>
    RestoreBackground = 2,

    /// <summary>The area gets back what it held before the frame.</summary>
    RestorePrevious = 3,
}

/// <summary>The options of the GIF encoder and of <see cref="GifWriter"/> (spec 14 section 3.5, FR-IMG-300, FR-IMG-301).</summary>
/// <remarks>
/// An image with at most <see cref="MaxColors"/> colours keeps them exactly. Otherwise the quantizer reduces it;
/// <see cref="QuantizerKind.Fixed"/> has its own 256-colour palette and ignores <see cref="MaxColors"/>.
/// </remarks>
/// <param name="MaxColors">The most palette entries, from 2 to 256, the transparent one included.</param>
/// <param name="Quantizer">The quantizer of an image with more colours.</param>
/// <param name="Dither">The dither of an image with more colours.</param>
/// <param name="AlphaThreshold">Pixels with a lower alpha become transparent, the others opaque.</param>
/// <param name="LoopCount">How many times the animation of <see cref="GifWriter"/> plays, from 0 (for ever) to 65,536; 1 writes no loop extension.</param>
public sealed record GifEncoderOptions(
    int MaxColors = 256,
    QuantizerKind Quantizer = QuantizerKind.Wu,
    DitherKind Dither = DitherKind.FloydSteinberg,
    byte AlphaThreshold = 128,
    int LoopCount = 0) : EncoderOptions
{
    private readonly int _maxColors = CheckColors(MaxColors);
    private readonly QuantizerKind _quantizer = RequireDefined(Quantizer, nameof(Quantizer));
    private readonly DitherKind _dither = RequireDefined(Dither, nameof(Dither));
    private readonly int _loopCount = CheckLoop(LoopCount);

    /// <summary>Gets the most palette entries. The default is 256.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 2 to 256.</exception>
    public int MaxColors
    {
        get => _maxColors;
        init => _maxColors = CheckColors(value);
    }

    /// <summary>Gets the quantizer. The default is <see cref="QuantizerKind.Wu"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
    public QuantizerKind Quantizer
    {
        get => _quantizer;
        init => _quantizer = RequireDefined(value, nameof(Quantizer));
    }

    /// <summary>Gets the dither. The default is <see cref="DitherKind.FloydSteinberg"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not defined.</exception>
    public DitherKind Dither
    {
        get => _dither;
        init => _dither = RequireDefined(value, nameof(Dither));
    }

    /// <summary>Gets the loop count. The default is 0.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 to 65,536.</exception>
    public int LoopCount
    {
        get => _loopCount;
        init => _loopCount = CheckLoop(value);
    }

    /// <inheritdoc />
    internal override ImageFormat Format => ImageFormat.Gif;

    private static int CheckColors(int value, string name = nameof(MaxColors))
    {
        return value is >= 2 and <= 256 ? value : throw new ArgumentOutOfRangeException(name, value, "From 2 to 256.");
    }

    private static int CheckLoop(int value, string name = nameof(LoopCount))
    {
        return value is >= 0 and <= ushort.MaxValue + 1 ? value : throw new ArgumentOutOfRangeException(name, value, "From 0 to 65,536.");
    }

    private static T RequireDefined<T>(T value, string name)
        where T : struct, Enum
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value is not a defined member of its enumeration.");
    }
}
