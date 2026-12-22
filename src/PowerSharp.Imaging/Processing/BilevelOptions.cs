// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging;

/// <summary>How <see cref="ImageProcessor.Threshold"/> decides between black and white (spec 14 FR-IMG-594).</summary>
public enum BilevelMethod
{
    /// <summary>White when the luminance reaches <see cref="BilevelOptions.Threshold"/>.</summary>
    FixedThreshold,

    /// <summary>Otsu's threshold of the luminance histogram of the image.</summary>
    Otsu,

    /// <summary>Floyd–Steinberg error diffusion to black and white.</summary>
    FloydSteinberg,

    /// <summary>The 8 × 8 Bayer matrix with black and white.</summary>
    Bayer8x8,
}

/// <summary>The options of <see cref="ImageProcessor.Threshold"/>.</summary>
public sealed record BilevelOptions
{
    private readonly BilevelMethod _method;

    /// <summary>Gets the method; the default is <see cref="BilevelMethod.FixedThreshold"/>.</summary>
    public BilevelMethod Method
    {
        get => _method;
        init => _method = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "Not a method.");
    }

    /// <summary>Gets the luminance from which a pixel is white, for <see cref="BilevelMethod.FixedThreshold"/>; 128 by default.</summary>
    public byte Threshold { get; init; } = 128;
}
