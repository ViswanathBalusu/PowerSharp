// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging;

/// <summary>How colours are dithered when an image is reduced to a palette (spec 14).</summary>
public enum DitherKind
{
    /// <summary>No dithering.</summary>
    None,

    /// <summary>Floyd–Steinberg error diffusion.</summary>
    FloydSteinberg,

    /// <summary>The 8 × 8 Bayer matrix.</summary>
    Bayer8x8,
}
