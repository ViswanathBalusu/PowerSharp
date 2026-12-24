// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;

namespace PowerSharp.Conversion;

/// <summary>What a compression did with one image (spec 34 section 4.4).</summary>
/// <param name="Image">The image as it was. The presentation does not have it any more.</param>
/// <param name="BytesBefore">Its bytes.</param>
/// <param name="BytesAfter">The bytes of the image that took its place.</param>
/// <param name="PixelWidthBefore">Its width in pixels.</param>
/// <param name="PixelHeightBefore">Its height in pixels.</param>
/// <param name="PixelWidthAfter">The width of the image that took its place.</param>
/// <param name="PixelHeightAfter">The height of the image that took its place.</param>
/// <param name="IsDownsampled">Whether the image has fewer pixels for the same area.</param>
/// <param name="IsCropped">Whether parts were removed that no use shows.</param>
/// <param name="IsConverted">Whether a PNG image became a JPEG image.</param>
public sealed record ImageCompressionItem(
    PresentationImage Image,
    long BytesBefore,
    long BytesAfter,
    int PixelWidthBefore,
    int PixelHeightBefore,
    int PixelWidthAfter,
    int PixelHeightAfter,
    bool IsDownsampled,
    bool IsCropped,
    bool IsConverted);

/// <summary>What a compression did with the images (FR-LOW-068).</summary>
/// <param name="Images">The images that changed, in the order in which they are first used.</param>
/// <param name="BytesBefore">The bytes of all images before.</param>
/// <param name="BytesAfter">The bytes of all images after.</param>
public sealed record ImageCompressionReport(IReadOnlyList<ImageCompressionItem> Images, long BytesBefore, long BytesAfter)
{
    /// <summary>Gets the number of images that have fewer pixels for the same area.</summary>
    public int DownsampledImages => Images.Count(static image => image.IsDownsampled);
}

/// <summary>What a compression did with the embedded fonts (FR-LOW-068).</summary>
/// <param name="SubsetFonts">The number of fonts that have fewer characters.</param>
/// <param name="KeptFonts">The number of fonts that stayed as they are.</param>
/// <param name="BytesBefore">The bytes of all embedded fonts before.</param>
/// <param name="BytesAfter">The bytes of all embedded fonts after.</param>
public sealed record FontCompressionReport(int SubsetFonts, int KeptFonts, long BytesBefore, long BytesAfter);

/// <summary>What <see cref="PresentationCompressor.Compress"/> did (spec 34 section 4.4, FR-LOW-068). A step that did not run has zeros.</summary>
/// <param name="RemovedMasters">The number of masters removed.</param>
/// <param name="RemovedLayouts">The number of layouts removed.</param>
/// <param name="RemovedMedia">The number of images and media removed that nothing used.</param>
/// <param name="MediaBytesBefore">The bytes of all images and media before the step that removes the unused ones.</param>
/// <param name="MediaBytesAfter">Their bytes after it.</param>
/// <param name="Images">What was done with the images that are used.</param>
/// <param name="Fonts">What was done with the embedded fonts.</param>
public sealed record CompressionReport(
    int RemovedMasters, int RemovedLayouts, int RemovedMedia, long MediaBytesBefore, long MediaBytesAfter, ImageCompressionReport Images, FontCompressionReport Fonts)
{
    /// <summary>Gets the bytes that were saved: of the images, media and fonts as they are stored in the presentation, before the file is written.</summary>
    public long BytesSaved => MediaBytesBefore - MediaBytesAfter + Images.BytesBefore - Images.BytesAfter + Fonts.BytesBefore - Fonts.BytesAfter;
}
