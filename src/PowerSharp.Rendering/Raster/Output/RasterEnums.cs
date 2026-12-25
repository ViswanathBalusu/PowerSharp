// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Raster;

/// <summary>The file format of a rendered image (spec 25 section 3.3).</summary>
/// <remarks>The resolution of the image is written into each format that has a place for it. A pixel format that a file format cannot hold is converted (<c>PS2505</c>, <c>PS2508</c>).</remarks>
public enum RasterFormat
{
    /// <summary>PNG (W3C PNG Specification, Third Edition): lossless, all pixel formats.</summary>
    Png,

    /// <summary>JPEG (ITU-T T.81): lossy, without alpha; <see cref="RasterPixelFormat.Gray8"/> and <see cref="RasterPixelFormat.Rgb24"/>.</summary>
    Jpeg,

    /// <summary>Windows bitmap: not compressed; every pixel format but <see cref="RasterPixelFormat.Gray8"/>.</summary>
    Bmp,

    /// <summary>GIF 89a: at most 256 colours, and a pixel is opaque or transparent.</summary>
    Gif,

    /// <summary>TIFF 6.0: all pixel formats, with a <see cref="TiffOutputCompression"/>.</summary>
    Tiff,

    /// <summary>WebP (RFC 9649): lossless unless <see cref="RasterOptions.JpegQuality"/> was set below 100; <see cref="RasterPixelFormat.Rgb24"/> and <see cref="RasterPixelFormat.Rgba32"/>.</summary>
    WebP,
}

/// <summary>The pixel format of a rendered image (spec 25 section 3.3).</summary>
/// <remarks>Channels are sRGB with 8 bits. A format without alpha is flattened onto the background colour first, white when there is none (FR-RAS-283).</remarks>
public enum RasterPixelFormat
{
    /// <summary>1 bit per pixel, black and white, by <see cref="RasterOptions.BlackWhite"/>.</summary>
    Indexed1,

    /// <summary>4 bits per pixel with a palette of at most 16 colours, dithered by <see cref="RasterOptions.IndexedDither"/>.</summary>
    Indexed4,

    /// <summary>8 bits per pixel with a palette of at most 256 colours, dithered by <see cref="RasterOptions.IndexedDither"/>.</summary>
    Indexed8,

    /// <summary>8-bit grey: (77 R + 150 G + 29 B + 128) ÷ 256 of the flattened colour.</summary>
    Gray8,

    /// <summary>8 bits each of red, green and blue.</summary>
    Rgb24,

    /// <summary>8 bits each of red, green, blue and straight alpha.</summary>
    Rgba32,
}

/// <summary>The compression of a TIFF output (spec 25 section 3.3, FR-RAS-323).</summary>
/// <remarks>All but <see cref="Deflate"/> are defined by TIFF 6.0, and the bit streams of CCITT Group 3 and 4 by ITU-T T.4 and T.6. The CCITT kinds hold 1-bit pixels only: other pages are converted, which <c>PS2507</c> reports.</remarks>
public enum TiffOutputCompression
{
    /// <summary>CCITT Group 4 for 1-bit pixels, otherwise LZW with horizontal predictor.</summary>
    Default,

    /// <summary>No compression.</summary>
    None,

    /// <summary>PackBits, a run length encoding of bytes (TIFF 6.0 section 9).</summary>
    PackBits,

    /// <summary>LZW (TIFF 6.0 section 13).</summary>
    Lzw,

    /// <summary>Deflate in the zlib format, compression 8 of the TIFF Technical Notes of 2002.</summary>
    Deflate,

    /// <summary>CCITT modified Huffman, compression 2 of TIFF 6.0 (section 10).</summary>
    CcittRle,

    /// <summary>CCITT Group 3 (ITU-T T.4).</summary>
    CcittGroup3,

    /// <summary>CCITT Group 4 (ITU-T T.6), the smallest one for text and lines.</summary>
    CcittGroup4,
}

/// <summary>What a rendered page is drawn over (spec 25 section 3.3, FR-RAS-282).</summary>
public enum RasterBackground
{
    /// <summary>The background of the page; white when the page has none and the output has no alpha.</summary>
    Page,

    /// <summary>Nothing: the page content only. Where nothing is drawn the image is transparent, or white when the output has no alpha.</summary>
    Transparent,

    /// <summary>The colour of <see cref="RasterOptions.BackgroundColor"/>.</summary>
    Color,
}

/// <summary>A simulation of how a rendered image is seen (spec 25 section 3.3).</summary>
/// <remarks>It is applied before the conversion of the pixel format (FR-RAS-304). The colour vision deficiencies are simulated at full severity.</remarks>
public enum VisionSimulation
{
    /// <summary>No simulation.</summary>
    None,

    /// <summary>The grayscale rendering of PowerPoint.</summary>
    PowerPointGrayscale,

    /// <summary>The luminance of ITU-R BT.709 only.</summary>
    Luminance,

    /// <summary>Protanopia: no cones for long waves (red).</summary>
    Protanopia,

    /// <summary>Deuteranopia: no cones for middle waves (green).</summary>
    Deuteranopia,

    /// <summary>Tritanopia: no cones for short waves (blue).</summary>
    Tritanopia,

    /// <summary>Achromatopsia: no colour vision.</summary>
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
