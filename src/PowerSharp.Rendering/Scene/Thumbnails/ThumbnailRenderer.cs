// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>Renders slides as small pictures (FR-SCN-384).</summary>
internal static class ThumbnailRenderer
{
    /// <summary>Renders a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="maxLongEdge">The pixels of the longer side.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of the system.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal static RenderedImage Render(Slide slide, int maxLongEdge, IFontProvider? fonts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLongEdge, 1);
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        (int width, int height) = GetSize(PageGeometry.GetSlideSize(presentation), maxLongEdge);
        using var dispatch = new RasterDispatch(presentation, new RasterOptions { Width = width, Height = height, PreserveAspectRatio = false }, new RenderOptions(), fonts);
        return dispatch.Render(page, ct);
    }

    /// <summary>Gets the size in pixels: the shorter side is rounded half to even and at least 1.</summary>
    internal static (int Width, int Height) GetSize(SizeF page, int maxLongEdge)
    {
        bool isWide = page.Width >= page.Height;
        double share = isWide ? (double)page.Height / page.Width : (double)page.Width / page.Height;
        int other = Math.Max((int)Math.Round(maxLongEdge * share, MidpointRounding.ToEven), 1);
        return isWide ? (maxLongEdge, other) : (other, maxLongEdge);
    }
}
