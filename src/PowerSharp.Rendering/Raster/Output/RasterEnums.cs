// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Raster;

/// <summary>The file format of a rendered image (spec 25 section 3.3).</summary>
public enum RasterFormat
{
    /// <summary>PNG.</summary>
    Png,

    /// <summary>JPEG.</summary>
    Jpeg,

    /// <summary>Windows bitmap.</summary>
    Bmp,

    /// <summary>GIF.</summary>
    Gif,

    /// <summary>TIFF.</summary>
    Tiff,

    /// <summary>WebP.</summary>
    WebP,
}

/// <summary>The pixel format of a rendered image (spec 25 section 3.3).</summary>
public enum RasterPixelFormat
{
    /// <summary>1 bit per pixel, black and white.</summary>
    Indexed1,

    /// <summary>4 bits per pixel with a palette.</summary>
    Indexed4,

    /// <summary>8 bits per pixel with a palette.</summary>
    Indexed8,

    /// <summary>8-bit grey.</summary>
    Gray8,

    /// <summary>8 bits each of red, green and blue.</summary>
    Rgb24,

    /// <summary>8 bits each of red, green, blue and alpha.</summary>
    Rgba32,
}

/// <summary>The compression of a TIFF output (spec 25 section 3.3, FR-RAS-323).</summary>
public enum TiffOutputCompression
{
    /// <summary>CCITT Group 4 for 1-bit pixels, otherwise LZW with horizontal predictor.</summary>
    Default,

    /// <summary>No compression.</summary>
    None,

    /// <summary>PackBits.</summary>
    PackBits,

    /// <summary>LZW.</summary>
    Lzw,

    /// <summary>Deflate.</summary>
    Deflate,

    /// <summary>CCITT modified Huffman.</summary>
    CcittRle,

    /// <summary>CCITT Group 3.</summary>
    CcittGroup3,

    /// <summary>CCITT Group 4.</summary>
    CcittGroup4,
}

/// <summary>What a rendered page is drawn over (spec 25 section 3.3, FR-RAS-282).</summary>
public enum RasterBackground
{
    /// <summary>The background of the page.</summary>
    Page,

    /// <summary>Nothing: the page content only.</summary>
    Transparent,

    /// <summary>A colour of the options.</summary>
    Color,
}

/// <summary>A simulation of how a rendered image is seen (spec 25 section 3.3).</summary>
public enum VisionSimulation
{
    /// <summary>No simulation.</summary>
    None,

    /// <summary>The grayscale rendering of PowerPoint.</summary>
    PowerPointGrayscale,

    /// <summary>Luminance only.</summary>
    Luminance,

    /// <summary>Protanopia.</summary>
    Protanopia,

    /// <summary>Deuteranopia.</summary>
    Deuteranopia,

    /// <summary>Tritanopia.</summary>
    Tritanopia,

    /// <summary>Achromatopsia.</summary>
    Achromatopsia,
}

/// <summary>Which raster backend renders (spec 25 section 3.3).</summary>
public enum RasterBackendKind
{
    /// <summary>The native backend where it is available and enabled, otherwise the managed one.</summary>
    Auto,

    /// <summary>The managed backend.</summary>
    Managed,

    /// <summary>The native backend.</summary>
    Native,
}
