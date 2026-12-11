// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Images;

/// <summary>
/// The color space in which the source pixels of an <see cref="ImageResource"/> are encoded (spec 03 section 4.6, FR-DLS-051).
/// </summary>
/// <remarks>
/// The numeric values are stable; they are stored in the binary encoding of a display list. <see cref="Srgb"/> is zero, so the
/// default value is the space that untagged RGB images are assumed to have. Materialization always produces sRGB; every value
/// other than <see cref="Srgb"/> and <see cref="Gray"/> needs a conversion to get there, which is why such an image is not eligible
/// for pass-through (FR-DLS-054).
/// </remarks>
public enum ImageColorSpace
{
    /// <summary>sRGB, which is also assumed for RGB images that carry no profile. The default.</summary>
    Srgb = 0,

    /// <summary>One gray channel with the transfer function of sRGB.</summary>
    Gray = 1,

    /// <summary>Device CMYK, including Adobe YCCK.</summary>
    Cmyk = 2,

    /// <summary>CIE L*a*b*.</summary>
    Lab = 3,

    /// <summary>RGB that the ICC profile of the resource describes; the resource must carry the profile.</summary>
    ProfiledRgb = 4,
}
