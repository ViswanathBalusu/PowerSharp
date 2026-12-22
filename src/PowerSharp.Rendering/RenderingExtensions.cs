// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering;

/// <summary>Pictures of parts of a presentation (spec 24 section 4.6).</summary>
public static class RenderingExtensions
{
    /// <summary>Renders a small picture of a slide (FR-SCN-384).</summary>
    /// <param name="slide">The slide, in a presentation. A hidden slide is rendered too.</param>
    /// <param name="maxLongEdge">The width of a landscape and the height of a portrait picture in pixels. The other side follows from the shape of the slide and is at least 1.</param>
    /// <param name="cancellationToken">A token that cancels the rendering.</param>
    /// <returns>The picture. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> is not in a presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLongEdge"/> is below 1.</exception>
    /// <exception cref="ObjectDisposedException">The presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <example>
    /// <code>using RenderedImage image = presentation.Slides[0].RenderThumbnail(320);
    /// image.Save("slide1.png");</code>
    /// </example>
    public static RenderedImage RenderThumbnail(this Slide slide, int maxLongEdge = 256, CancellationToken cancellationToken = default)
    {
        return ThumbnailRenderer.Render(slide, maxLongEdge, fonts: null, cancellationToken);
    }
}
