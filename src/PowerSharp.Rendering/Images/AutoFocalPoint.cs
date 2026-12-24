// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Pictures;

namespace PowerSharp.Rendering.Images;

/// <summary>The focal point of <see cref="FocalPointMode.Auto"/> (FR-IMG-120): the saliency estimate of the stored pixels, which are what a picture shows.</summary>
internal static class AutoFocalPoint
{
    // Twice the thumbnail of the estimate, so that the reduction smooths the edges of a drawing.
    private const int VectorSide = 256;

    /// <summary>Estimates the focal point of an image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The image cannot be decoded.</exception>
    internal static FocalPoint Estimate(PresentationImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        using RasterImage pixels = ImagePixels.Read(image, static aspect => ImagePixels.WithLongSide(aspect, VectorSide), cancellationToken);
        (double x, double y) = ImageProcessor.EstimateSaliency(pixels, cancellationToken);
        return new FocalPoint(Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1));
    }
}
