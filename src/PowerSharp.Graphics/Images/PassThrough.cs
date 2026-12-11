// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// The raster codecs that a backend can copy into its output without decoding them, such as JPEG for the DCT filter of a PDF or the
/// data URI of an SVG or HTML page (spec 03 section 4.6, FR-DLS-054).
/// </summary>
/// <remarks>
/// <para>
/// A backend states its set once and passes it to <see cref="ImageResource.IsPassThroughEligibleFor"/>. The members are flags that
/// correspond to the raster members of <see cref="ImageFormat"/>; use <see cref="PassThroughFormatsExtensions.Contains"/> to ask whether a
/// set holds the format of an image. The numeric values are stable.
/// </para>
/// <para>
/// There is no flag for <see cref="ImageFormat.Other"/> and none for the vector formats <see cref="ImageFormat.Emf"/>,
/// <see cref="ImageFormat.Wmf"/> and <see cref="ImageFormat.Svg"/>: a backend cannot promise to embed a codec that the display list does not
/// name, and a vector image is drawn from its sub-list instead of being embedded, so no set contains such a format.
/// </para>
/// </remarks>
[Flags]
public enum PassThroughFormats
{
    /// <summary>No format: the backend embeds nothing unchanged. The default.</summary>
    None = 0,

    /// <summary>Portable Network Graphics.</summary>
    Png = 1,

    /// <summary>JPEG.</summary>
    Jpeg = 2,

    /// <summary>Graphics Interchange Format.</summary>
    Gif = 4,

    /// <summary>Windows bitmap.</summary>
    Bmp = 8,

    /// <summary>TIFF.</summary>
    Tiff = 16,

    /// <summary>WebP.</summary>
    WebP = 32,

    /// <summary>Every raster format that the display list names: <see cref="Png"/> to <see cref="WebP"/>.</summary>
    AllNamedRaster = Png | Jpeg | Gif | Bmp | Tiff | WebP,
}

/// <summary>Operations on <see cref="PassThroughFormats"/> sets (spec 03 section 4.6, FR-DLS-054).</summary>
public static class PassThroughFormatsExtensions
{
    /// <summary>Tells whether a set holds the codec of an image format.</summary>
    /// <param name="formats">The set of codecs that a backend embeds unchanged.</param>
    /// <param name="format">The container format of an image.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="format"/> is a raster format that has a flag and <paramref name="formats"/> holds it;
    /// <see langword="false"/> for <see cref="ImageFormat.Other"/>, for the vector formats and for a value that is not defined.
    /// </returns>
    public static bool Contains(this PassThroughFormats formats, ImageFormat format)
    {
        PassThroughFormats flag = format switch
        {
            ImageFormat.Png => PassThroughFormats.Png,
            ImageFormat.Jpeg => PassThroughFormats.Jpeg,
            ImageFormat.Gif => PassThroughFormats.Gif,
            ImageFormat.Bmp => PassThroughFormats.Bmp,
            ImageFormat.Tiff => PassThroughFormats.Tiff,
            ImageFormat.WebP => PassThroughFormats.WebP,
            _ => PassThroughFormats.None,
        };

        return flag != PassThroughFormats.None && (formats & flag) == flag;
    }
}
