// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Images;

/// <summary>
/// The container format of the encoded source of an <see cref="ImageResource"/> (spec 03 section 4.6, FR-DLS-051).
/// </summary>
/// <remarks>
/// <para>
/// The numeric values are stable; they are stored in the binary encoding of a display list. <see cref="Emf"/>, <see cref="Wmf"/>
/// and <see cref="Svg"/> are the vector formats: their resources carry a sub-list instead of pixels. Every other value is a raster
/// format or, for <see cref="Other"/>, a format that the display list does not name, which a materializer treats as raster.
/// </para>
/// <para>
/// This is the set that backends and the display list distinguish. The sniffing enumeration <c>PowerSharp.Primitives.Imaging.ImageFormat</c>
/// is wider; the importers map the formats that have no member here (icon, cursor, AVIF, ...) to <see cref="Other"/>.
/// </para>
/// </remarks>
public enum ImageFormat
{
    /// <summary>Portable Network Graphics, including APNG.</summary>
    Png = 0,

    /// <summary>JPEG.</summary>
    Jpeg = 1,

    /// <summary>Graphics Interchange Format.</summary>
    Gif = 2,

    /// <summary>Windows bitmap.</summary>
    Bmp = 3,

    /// <summary>TIFF.</summary>
    Tiff = 4,

    /// <summary>WebP.</summary>
    WebP = 5,

    /// <summary>Enhanced Metafile; a vector format.</summary>
    Emf = 6,

    /// <summary>Windows Metafile; a vector format.</summary>
    Wmf = 7,

    /// <summary>Scalable Vector Graphics; a vector format.</summary>
    Svg = 8,

    /// <summary>A raster format that has no member of its own.</summary>
    Other = 9,
}
