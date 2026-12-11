// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Images;

/// <summary>
/// The resampling filter of a <see cref="Commands.Opcode.DrawImage"/> command (spec 03 section 6.4, FR-DLS-055).
/// </summary>
/// <remarks>
/// The numeric values are stable; they are stored in the display list and in the binary encoding. <see cref="Bilinear"/>
/// is zero so that the default value is the default filter of the specification.
/// </remarks>
public enum ImageInterpolation
{
    /// <summary>Bilinear interpolation of the four nearest pixels. The default.</summary>
    Bilinear = 0,

    /// <summary>The nearest pixel, without interpolation.</summary>
    Nearest = 1,

    /// <summary>Bicubic interpolation with the Catmull-Rom kernel.</summary>
    Bicubic = 2,

    /// <summary>Bicubic interpolation with mip-mapped pre-filtering when the image is downscaled more than 2×.</summary>
    HighQuality = 3,
}
