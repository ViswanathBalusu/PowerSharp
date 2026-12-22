// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Imaging;

// Vector images become pixels only when a caller asks for it (spec 14 FR-IMG-636).
public sealed partial class ImageMaterializer
{
    /// <summary>
    /// Rasterizes the display list of a vector image through <see cref="ImageMaterializerOptions.Rasterizer"/>. <see cref="Materialize"/>
    /// never does this; backends draw the sub-list of a vector image themselves.
    /// </summary>
    /// <param name="content">The display list that draws the image; its page is drawn.</param>
    /// <param name="targetPixelSize">The size in pixels. A size beyond the limits is reduced, with its shape kept.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>Premultiplied sRGB RGBA pixels; the caller disposes them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The size is empty.</exception>
    /// <exception cref="NotSupportedException">No rasterizer was given.</exception>
    public MaterializedImage MaterializeVector(DisplayList content, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (targetPixelSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(targetPixelSize), targetPixelSize, "The target size must be greater than zero in both directions.");
        }

        IDisplayListRasterizer rasterizer = _options.Rasterizer
            ?? throw new NotSupportedException("Vector images need ImageMaterializerOptions.Rasterizer, which PowerSharp.Rendering supplies.");
        double width = targetPixelSize.Width;
        double height = targetPixelSize.Height;
        double shrink = Math.Min(1.0, Math.Min(_options.Limits.MaxDimension / Math.Max(width, height), Math.Sqrt(_options.Limits.MaxPixels / (width * height))));
        var size = new PixelSize(Math.Max(1, (int)(width * shrink)), Math.Max(1, (int)(height * shrink)));
        cancellationToken.ThrowIfCancellationRequested();
        using RasterImage drawn = rasterizer.Rasterize(content, size, cancellationToken);
        using RasterImage? converted = drawn.PixelFormat == PixelFormat.Rgba32Premultiplied ? null : PixelConverter.Convert(drawn, PixelFormat.Rgba32Premultiplied);
        return Copy(converted ?? drawn);
    }
}
