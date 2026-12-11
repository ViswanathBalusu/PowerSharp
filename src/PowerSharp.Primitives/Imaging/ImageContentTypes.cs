// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// The media type and file-name extension of each <see cref="ImageFormat"/> (FR-IMG-175).
/// </summary>
/// <remarks>
/// <see cref="ImageFormat.Cursor"/> shares the icon media type and <see cref="ImageFormat.Dib"/> the bitmap media
/// type, which FR-IMG-175 does not list. Values outside the enum behave like <see cref="ImageFormat.Unknown"/>.
/// </remarks>
internal static class ImageContentTypes
{
    /// <summary>The media type reported for formats without a specific one.</summary>
    internal const string UnknownContentType = "application/octet-stream";

    /// <summary>The extension reported for formats without a specific one.</summary>
    internal const string UnknownExtension = "bin";

    /// <summary>Gets the media type of <paramref name="format"/>.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The media type, never empty.</returns>
    internal static string GetContentType(ImageFormat format)
    {
        return format switch
        {
            ImageFormat.Png => "image/png",
            ImageFormat.Jpeg => "image/jpeg",
            ImageFormat.Gif => "image/gif",
            ImageFormat.Bmp or ImageFormat.Dib => "image/bmp",
            ImageFormat.Tiff => "image/tiff",
            ImageFormat.Icon or ImageFormat.Cursor => "image/x-icon",
            ImageFormat.Emf => "image/x-emf",
            ImageFormat.Wmf => "image/x-wmf",
            ImageFormat.Svg => "image/svg+xml",
            ImageFormat.WebP => "image/webp",
            ImageFormat.Avif => "image/avif",
            ImageFormat.Heic => "image/heic",
            ImageFormat.JpegXl => "image/jxl",
            ImageFormat.JpegXr => "image/vnd.ms-photo",
            ImageFormat.Pict => "image/pict",
            _ => UnknownContentType,
        };
    }

    /// <summary>Gets the lower-case file-name extension of <paramref name="format"/>, without the dot.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The extension, never empty.</returns>
    internal static string GetFileExtension(ImageFormat format)
    {
        return format switch
        {
            ImageFormat.Png => "png",
            ImageFormat.Jpeg => "jpeg",
            ImageFormat.Gif => "gif",
            ImageFormat.Bmp => "bmp",
            ImageFormat.Dib => "dib",
            ImageFormat.Tiff => "tiff",
            ImageFormat.Icon => "ico",
            ImageFormat.Cursor => "cur",
            ImageFormat.Emf => "emf",
            ImageFormat.Wmf => "wmf",
            ImageFormat.Svg => "svg",
            ImageFormat.WebP => "webp",
            ImageFormat.Avif => "avif",
            ImageFormat.Heic => "heic",
            ImageFormat.JpegXl => "jxl",
            ImageFormat.JpegXr => "wdp",
            ImageFormat.Pict => "pict",
            _ => UnknownExtension,
        };
    }
}
