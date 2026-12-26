// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>Renders slides as small pictures (FR-SCN-384).</summary>
internal static class ThumbnailRenderer
{
    // A line is drawn at least a pixel wide, so on a picture of 256 pixels the hairlines of tables and charts are several times too heavy. A small picture is drawn this large and averaged,
    // which is what a viewer that scales a slide shows.
    private const int LeastDrawnEdge = 1024;

    /// <summary>Renders a slide. A picture that is small enough is drawn at a whole multiple of its size, and each pixel is the mean of those that it covers.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="maxLongEdge">The pixels of the longer side.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal static RenderedImage Render(Slide slide, int maxLongEdge, IFontProvider? fonts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLongEdge, 1);
        (Presentation presentation, PageRef page) = SlidePages.Find(slide);
        (int width, int height) = GetSize(PageGeometry.GetSlideSize(presentation), maxLongEdge);
        int multiple = Math.Max(LeastDrawnEdge / maxLongEdge, 1);
        RasterOptions options = new() { Width = width, Height = height, PreserveAspectRatio = false };
        using var dispatch = new RasterDispatch(presentation, options with { Width = width * multiple, Height = height * multiple }, new RenderOptions(), fonts);
        RenderedImage drawn = dispatch.Render(page, ct);
        if (multiple == 1)
        {
            return drawn;
        }

        using (drawn)
        {
            RasterImage small = Resampler.Resample(drawn.Pixels, width, height, ResampleFilter.Box);
            return new RenderedImage(new ConvertedPixels(small), drawn.Format, drawn.Dpi / multiple, options, drawn.PresentationVersion, drawn.Backend, dispatch.BackendOptions.Diagnostics);
        }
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
