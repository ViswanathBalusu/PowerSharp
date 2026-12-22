// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Color;
using PowerSharp.Graphics.Images;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>Tells whether a JPEG file can be embedded unchanged (spec 27 FR-PDF-142, FR-PDF-143).</summary>
internal static class JpegPassThrough
{
    // Files often carry bytes behind the end marker; a file whose marker is not near the end is taken to be cut off.
    private const int TailBytes = 4096;

    /// <summary>Tells whether the picture asks for nothing but what the file holds.</summary>
    /// <param name="image">The picture.</param>
    /// <returns>Whether the file of the picture may be embedded, as far as the picture is concerned.</returns>
    public static bool IsCandidate(ImageResource image)
    {
        if (image.Format != ImageFormat.Jpeg || image.IsVector || !image.Effects.IsEmpty)
        {
            return false;
        }

        // CmykJpegPolicy decides about CMYK files (FR-PDF-084); the flag of the resource leaves them out as a color conversion.
        return image.IsPassThroughEligible
            || (image.ColorSpace == ImageColorSpace.Cmyk && image.Crop == new Primitives.Geometry.RectangleF(0f, 0f, 1f, 1f));
    }

    /// <summary>Reads the frame of a file.</summary>
    /// <param name="image">The picture.</param>
    /// <param name="jpeg">The file.</param>
    /// <param name="info">What the file states.</param>
    /// <returns>
    /// Whether <c>DCTDecode</c> reads it: an 8-bit baseline, extended or progressive Huffman frame with 1, 3 or 4 components, of the size
    /// that the picture states, and not cut off.
    /// </returns>
    public static bool TryRead(ImageResource image, ReadOnlySpan<byte> jpeg, out CmykJpegInfo info)
    {
        info = CmykJpegPolicy.Inspect(jpeg, out int width, out int height);
        return info.IsDctDecodeFrame
            && info.ComponentCount is 1 or 3 or 4
            && width == image.PixelSize.Width
            && height == image.PixelSize.Height
            && jpeg[Math.Max(0, jpeg.Length - TailBytes)..].LastIndexOf((ReadOnlySpan<byte>)[0xFF, 0xD9]) >= 0;
    }
}
