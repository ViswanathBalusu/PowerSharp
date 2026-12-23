// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Raster;
using PowerSharp.Primitives;
using System;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering;

/// <summary>
/// Draws the preview images of zooms from their target slides, as PNG (FR-MED-166). Set <see cref="PowerSharp.Presentation.ZoomImageRenderer"/> to
/// <see cref="Instance"/>, then <see cref="ZoomFrame.RefreshImage"/> and the <c>refreshImage</c> parameter of <c>setZoomOptions</c> work.
/// </summary>
public sealed class ZoomImageRenderer : IZoomImageRenderer
{
    private const double PixelsPerPoint = 2.0;
    private const int MaxLongEdge = 1920;
    private const int MinLongEdge = 64;

    private ZoomImageRenderer()
    {
    }

    /// <summary>Gets the renderer.</summary>
    public static ZoomImageRenderer Instance { get; } = new();

    /// <summary>Draws the target of a zoom at the aspect of its frame.</summary>
    /// <param name="request">The slide, the size of the frame and whether the background is shown; without it the image is transparent there.</param>
    /// <returns>A PNG file.</returns>
    public ReadOnlyMemory<byte> RenderImage(ZoomImageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Render(request.Target, request.Size, request.ShowBackground);
    }

    internal static ReadOnlyMemory<byte> Render(Slide slide, Size2D frame, bool showBackground)
    {
        (int width, int height) = GetPixels(frame);
        var raster = new RasterOptions
        {
            Width = width,
            Height = height,
            PreserveAspectRatio = false,
            Background = showBackground ? RasterBackground.Page : RasterBackground.Transparent,
        };
        using RenderedImage image = slide.RenderToImage(raster, new RenderOptions { OmitBackground = !showBackground });
        return image.Encode(RasterFormat.Png);
    }

    private static (int Width, int Height) GetPixels(Size2D frame)
    {
        var size = new SizeF((float)frame.Width.ToPoints(), (float)frame.Height.ToPoints());
        int longEdge = (int)Math.Clamp(Math.Max(size.Width, size.Height) * PixelsPerPoint, MinLongEdge, MaxLongEdge);
        return ThumbnailRenderer.GetSize(size, longEdge);
    }
}
