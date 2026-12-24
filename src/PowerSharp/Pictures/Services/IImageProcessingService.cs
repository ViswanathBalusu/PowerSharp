// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Pictures;

/// <summary>
/// The save-time and insert-time image processing service: decoding checks, cropping, downsampling and SVG fallback
/// rendering (spec 01 section 3.2, spec 14 section 3.3, IR-ARC-008).
/// </summary>
/// <remarks>
/// <para>
/// The document core only defines the contract; <c>PowerSharp.Rendering</c> implements it and supplies it through <c>SaveOptions.Layout.Images</c>. The service is optional
/// (IR-IMG-007): without it the core keeps the declared pictures and reports the diagnostics that chapter 14 names, PS1413 for an SVG image without a fallback and PS1420 for
/// compression that was asked for.
/// </para>
/// <para>
/// The methods take images as they are stored and give encoded bytes; they never change an image or the presentation. They throw <see cref="OperationCanceledException"/> when the token is cancelled.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IImageProcessingService
{
    /// <summary>Renders an SVG image on a transparent background as the raster fallback that applications without SVG support show (FR-IMG-092, spec 14 section 6.2.5).</summary>
    /// <param name="svg">The SVG image.</param>
    /// <param name="pixelWidth">The width of the fallback in pixels, 1 to 4096.</param>
    /// <param name="pixelHeight">The height of the fallback in pixels, 1 to 4096.</param>
    /// <param name="cancellationToken">The token that cancels the rendering.</param>
    /// <returns>The fallback as a PNG image.</returns>
    ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken);

    /// <summary>Decodes an image completely, under the limits of the decoder, and gives its header data.</summary>
    /// <param name="data">The encoded image.</param>
    /// <param name="cancellationToken">The token that cancels the decoding.</param>
    /// <returns>The header data of the image, which can be decoded.</returns>
    ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken);

    /// <summary>Cuts the visible region out of an image and encodes it (spec 14 section 6.5.2).</summary>
    /// <param name="image">The image.</param>
    /// <param name="visible">The visible region in pixels; it lies inside the image.</param>
    /// <param name="options">How the result is encoded.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The encoded region.</returns>
    ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken);

    /// <summary>Scales an image down and encodes it (spec 14 sections 6.5.1 and 6.5.3).</summary>
    /// <param name="image">The image.</param>
    /// <param name="pixelWidth">The width of the result in pixels, not more than that of the image.</param>
    /// <param name="pixelHeight">The height of the result in pixels, not more than that of the image.</param>
    /// <param name="options">How the result is encoded.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The encoded result.</returns>
    ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken);

    /// <summary>Gives the dominant colors of an image with the fraction of the visible pixels that each covers, the largest first (spec 14 section 12.2).</summary>
    /// <param name="image">The image.</param>
    /// <param name="count">The number of colors, 1 to 256.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The colors; empty when the service does not measure them.</returns>
    IReadOnlyList<(Rgba32 Color, double Fraction)> GetDominantColors(PresentationImage image, int count, CancellationToken cancellationToken)
    {
        return [];
    }

    /// <summary>
    /// Cuts the visible region out of a JPEG image without encoding its pixels again (spec 14 FR-IMG-138). The result can be larger than the region, because it starts and ends at
    /// blocks of the file, or at the edge of the image. When that is the whole image, there is nothing to cut off and the image itself comes back.
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="visible">The visible region in pixels; it lies inside the image.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The new image and the region that it shows, or <see langword="null"/> when the service or the file does not allow it; <see cref="CropAndRecode"/> then does the work.</returns>
    (ReadOnlyMemory<byte> Data, ImagePixelRect Kept)? CropLossless(PresentationImage image, ImagePixelRect visible, CancellationToken cancellationToken)
    {
        return null;
    }

    /// <summary>Gives the 64-bit difference hash of an image (spec 14 section 6.11.4): images that look alike have hashes that differ in few bits.</summary>
    /// <param name="image">The image.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The hash, or <see langword="null"/> when the service does not compute one.</returns>
    ulong? ComputeDifferenceHash(PresentationImage image, CancellationToken cancellationToken)
    {
        return null;
    }

    /// <summary>Estimates the point of an image that draws the eye (spec 14 section 6.4.4).</summary>
    /// <param name="image">The image.</param>
    /// <param name="cancellationToken">The token that cancels the work.</param>
    /// <returns>The point, or <see langword="null"/> when the service does not estimate it.</returns>
    FocalPoint? EstimateSaliency(PresentationImage image, CancellationToken cancellationToken)
    {
        return null;
    }
}
