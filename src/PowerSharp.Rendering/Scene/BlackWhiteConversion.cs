// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>How the pixels of an image become black or white in an output with one bit per pixel (spec 24 section 3.3, spec 25).</summary>
public enum BlackWhiteConversion
{
    /// <summary>The method is chosen from the output format and the content.</summary>
    Auto = 0,

    /// <summary>Pixels with a luminance below 25 % become black.</summary>
    Threshold25 = 1,

    /// <summary>Pixels with a luminance below 50 % become black.</summary>
    Threshold50 = 2,

    /// <summary>Pixels with a luminance below 75 % become black.</summary>
    Threshold75 = 3,

    /// <summary>The threshold is computed from the histogram of the image with the method of Otsu.</summary>
    Otsu = 4,

    /// <summary>Ordered dithering with a fixed matrix.</summary>
    OrderedDither = 5,

    /// <summary>Error diffusion with the weights of Floyd and Steinberg.</summary>
    FloydSteinberg = 6,
}
