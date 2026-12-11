// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Imaging;

/// <summary>The colour model of the stored samples of an image, as its header states it (spec 14 section 3.4).</summary>
public enum ImageColorType
{
    /// <summary>The header does not state the colour model, or the format has none (vector formats).</summary>
    Unknown,

    /// <summary>One luminance sample per pixel.</summary>
    Gray,

    /// <summary>Luminance and alpha.</summary>
    GrayAlpha,

    /// <summary>Red, green and blue.</summary>
    Rgb,

    /// <summary>Red, green, blue and alpha.</summary>
    Rgba,

    /// <summary>Indices into a colour palette.</summary>
    Palette,

    /// <summary>Cyan, magenta, yellow and black.</summary>
    Cmyk,

    /// <summary>Luma and two chroma channels plus black (Adobe YCCK JPEG).</summary>
    Ycck,

    /// <summary>Luma and two chroma channels.</summary>
    YCbCr,

    /// <summary>CIE L*a*b*.</summary>
    Lab,

    /// <summary>One bit per pixel, two tones.</summary>
    Bilevel,
}
