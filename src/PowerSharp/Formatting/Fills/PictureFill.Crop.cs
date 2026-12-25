// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

public sealed partial record PictureFill
{
    /// <summary>Returns a fill whose source rectangle is set from four ratios (FR-FMT-055); the other members are unchanged.</summary>
    /// <param name="left">The part of the image width cut from the left.</param>
    /// <param name="top">The part of the image height cut from the top.</param>
    /// <param name="right">The part of the image width cut from the right.</param>
    /// <param name="bottom">The part of the image height cut from the bottom.</param>
    /// <returns>A fill with <see cref="SourceRect"/> set to the four ratios. Negative ratios extend the image with transparency.</returns>
    /// <remarks>Part of the mapping of <c>a:blipFill</c> (ECMA-376 Part 1).</remarks>
    public PictureFill WithCrop(Ratio left, Ratio top, Ratio right, Ratio bottom)
    {
        return this with { SourceRect = new RelativeRect(left, top, right, bottom) };
    }

    /// <summary>
    /// Deletes the cropped areas (FR-FMT-056): adds the visible pixels as a new image and returns a fill that shows it with an empty source rectangle. Padding (negative insets) stays. The
    /// fill is returned unchanged when nothing is cropped away, or the image is one whose pixels cannot be cut (an SVG image, an image with an image layer, or a vector image).
    /// </summary>
    /// <param name="presentation">The presentation that holds the image.</param>
    /// <param name="service">The imaging service that cuts and re-encodes the pixels.</param>
    /// <param name="options">How to re-encode.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The fill of the smaller image.</returns>
    /// <remarks>Part of the mapping of <c>a:blipFill</c> (ECMA-376 Part 1).</remarks>
    public PictureFill ApplyCrop(Presentation presentation, IImageProcessingService service, RecodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(service);
        return CroppedAreas.Crop(presentation, this, service, options ?? new RecodeOptions(), cancellationToken);
    }
}
