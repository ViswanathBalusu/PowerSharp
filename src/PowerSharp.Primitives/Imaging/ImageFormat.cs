// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// The container format of an encoded image, as identified from its bytes (spec 14 section 3.4, FR-IMG-170).
/// </summary>
/// <remarks>
/// The file-name extension never decides the format (FR-IMG-042). <see cref="Dib"/> has no signature of its own,
/// so <see cref="ImageSniffer.DetectFormat"/> never returns it; it names a headerless device-independent bitmap
/// that a caller already knows to be one.
/// </remarks>
public enum ImageFormat
{
    /// <summary>The bytes match no supported signature.</summary>
    Unknown,

    /// <summary>Portable Network Graphics, including APNG.</summary>
    Png,

    /// <summary>JPEG (JFIF, Exif and Adobe variants).</summary>
    Jpeg,

    /// <summary>Graphics Interchange Format (GIF87a and GIF89a).</summary>
    Gif,

    /// <summary>Windows bitmap file (<c>BM</c> file header).</summary>
    Bmp,

    /// <summary>A device-independent bitmap without the 14-byte file header, as stored in EMF records.</summary>
    Dib,

    /// <summary>TIFF, classic or BigTIFF.</summary>
    Tiff,

    /// <summary>Windows icon file (<c>.ico</c>).</summary>
    Icon,

    /// <summary>Windows cursor file (<c>.cur</c>).</summary>
    Cursor,

    /// <summary>Enhanced Metafile.</summary>
    Emf,

    /// <summary>Windows Metafile, placeable or standard.</summary>
    Wmf,

    /// <summary>Scalable Vector Graphics, plain or gzip-compressed (SVGZ).</summary>
    Svg,

    /// <summary>WebP (RIFF container).</summary>
    WebP,

    /// <summary>AV1 Image File Format.</summary>
    Avif,

    /// <summary>JPEG XL, as a bare codestream or in the ISO BMFF-style container.</summary>
    JpegXl,

    /// <summary>High Efficiency Image File Format.</summary>
    Heic,

    /// <summary>JPEG XR (HD Photo, Windows Media Photo).</summary>
    JpegXr,

    /// <summary>Apple QuickDraw picture.</summary>
    Pict,
}
