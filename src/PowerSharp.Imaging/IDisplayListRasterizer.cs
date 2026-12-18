// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Graphics;

namespace PowerSharp.Imaging;

/// <summary>
/// Turns a display list into pixels (spec 14 section 3.5): the seam through which this library asks for a rendering without depending on
/// the rendering library, which implements it and is injected by the caller (<c>PowerSharp.Rendering</c> implements it with its managed
/// rasterizer).
/// </summary>
/// <remarks>
/// <para>
/// The SVG interpreter calls it to evaluate filters: it records the filtered element into a display list of its own whose page is
/// exactly <c>size</c> device pixels, and asks for those pixels (spec 14 section 6.9.10). Vector resources are materialized through it
/// too, on explicit request only (FR-IMG-636).
/// </para>
/// <para>
/// An implementation draws the whole page of the list onto a transparent surface of <c>size</c> pixels, one page unit
/// per pixel when the page is that size, and returns a premultiplied sRGB image (<see cref="PixelFormat.Rgba32Premultiplied"/> or
/// <see cref="PixelFormat.Bgra32Premultiplied"/>); other formats are converted by the caller. The caller disposes the image. An
/// implementation must be deterministic and must honour the token.
/// </para>
/// </remarks>
public interface IDisplayListRasterizer
{
    /// <summary>Draws a display list into a new image.</summary>
    /// <param name="list">The display list; its page is drawn.</param>
    /// <param name="size">The size of the image to produce, both components at least 1.</param>
    /// <param name="ct">The token that cancels the drawing.</param>
    /// <returns>The image, <paramref name="size"/> pixels large, with transparent pixels where nothing was drawn; the caller disposes it.</returns>
    /// <exception cref="System.OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct);
}
