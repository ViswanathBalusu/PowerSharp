// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Pictures;

namespace PowerSharp.Rendering.Images.Compression;

/// <summary>What a compression did with one image (spec 14 FR-IMG-130).</summary>
/// <param name="Image">The image before the compression. It stays in the collection, unused, until it is removed.</param>
/// <param name="BytesBefore">Its bytes.</param>
/// <param name="BytesAfter">The bytes of the images that took its place.</param>
/// <param name="PixelWidthBefore">Its width in pixels.</param>
/// <param name="PixelHeightBefore">Its height in pixels.</param>
/// <param name="PixelWidthAfter">The width of the image that took its place; the first one when pictures got cropped images of their own and none shows the whole image.</param>
/// <param name="PixelHeightAfter">The height of that image.</param>
/// <param name="CroppedPictures">The number of pictures whose cropped areas were deleted.</param>
public sealed record CompressedImageReport(
    PresentationImage Image,
    long BytesBefore,
    long BytesAfter,
    int PixelWidthBefore,
    int PixelHeightBefore,
    int PixelWidthAfter,
    int PixelHeightAfter,
    int CroppedPictures);

/// <summary>What a compression did (spec 14 FR-IMG-130).</summary>
/// <param name="Images">The images that changed, in the order in which they were first used; an image that stays is not listed.</param>
/// <param name="BytesBefore">The bytes of those images before.</param>
/// <param name="BytesAfter">The bytes of the images that took their place.</param>
public sealed record CompressionReport(IReadOnlyList<CompressedImageReport> Images, long BytesBefore, long BytesAfter)
{
    /// <summary>
    /// Gets the pictures whose cropped areas stay although <c>DeleteCroppedAreas</c> was asked for, because cropped copies would not make the file
    /// smaller: typically they share their image with another use. Their hidden pixels remain in the file (FR-IMG-133).
    /// </summary>
    public IReadOnlyList<PictureFrame> PicturesWithKeptCrop { get; init; } = [];
}
