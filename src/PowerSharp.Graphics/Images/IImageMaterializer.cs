// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Geometry;

namespace PowerSharp.Graphics.Images;

/// <summary>
/// The seam through which backends get pixels for an <see cref="ImageResource"/>: it decodes the source, crops it, applies the effect
/// chain and returns premultiplied sRGB RGBA8 pixels (spec 03 section 4.6, FR-DLS-053).
/// </summary>
/// <remarks>
/// <para>
/// The display list library does not decode images, so it defines the contract and the imaging library implements it
/// (<c>ImageMaterializer</c>, spec 14 section 4.25). <see cref="MaterializationCache"/> wraps any implementation with a bounded cache.
/// A backend asks for pixels only when it cannot pass the encoded source through (<see cref="ImageResource.IsPassThroughEligibleFor"/>).
/// </para>
/// <para>
/// An implementation is thread-safe: several threads may call <see cref="Materialize"/> at the same time, also for the same resource.
/// The caller owns the returned image and disposes it, which returns its pixel buffer to the pool. The pixels are the cropped image with
/// the effects applied, so an image that is cropped to a quarter of the source has the size of that quarter, not of the source.
/// </para>
/// <para>
/// The size of the result is not the target size. The target size is the size, in device pixels, that the destination of the image has;
/// the implementation may return a result of another size, usually a larger power of two that it can serve to many destinations from one
/// decode. The backend draws the result scaled into its destination. An image that cannot
/// be decoded materializes as the missing-image placeholder (spec 14 section 4.25) instead of failing. A vector resource is rasterized
/// only on request through this method, and the result is the raster fallback of the image.
/// </para>
/// </remarks>
public interface IImageMaterializer
{
    /// <summary>Decodes, crops and processes an image and returns its pixels.</summary>
    /// <param name="image">The image to materialize.</param>
    /// <param name="targetPixelSize">The size of the destination in device pixels; both components greater than zero.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The pixels as premultiplied RGBA8 in a pooled buffer. The caller disposes the image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="targetPixelSize"/> has a component that is zero or negative.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default);
}
