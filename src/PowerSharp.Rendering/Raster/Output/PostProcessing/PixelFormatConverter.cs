// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>Copies a rendered surface into an image of straight colours, row by row (FR-RAS-300, FR-RAS-301, T25.09.04).</summary>
internal static class PixelFormatConverter
{
    /// <summary>Converts a surface.</summary>
    /// <param name="surface">The premultiplied pixels.</param>
    /// <param name="format"><see cref="PixelFormat.Rgba32"/>, <see cref="PixelFormat.Rgb24"/>, <see cref="PixelFormat.Gray8"/> or <see cref="PixelFormat.Rgba32Premultiplied"/>.</param>
    /// <param name="opaque">Whether the surface was flattened, so that nothing has to be unpremultiplied; required for a format without alpha.</param>
    /// <param name="dpiX">The horizontal resolution of the image.</param>
    /// <param name="dpiY">The vertical resolution of the image.</param>
    /// <param name="budget">The budget of the caller that the image is charged to, or <see langword="null"/> for one of its own.</param>
    /// <param name="ct">The token that stops the conversion.</param>
    /// <returns>The image; the caller disposes it.</returns>
    internal static RasterImage Convert(IRasterSurface surface, PixelFormat format, bool opaque, double dpiX, double dpiY, ResourceBudget? budget, CancellationToken ct)
    {
        PixelFormat source = opaque ? PixelFormat.Rgba32 : PixelFormat.Rgba32Premultiplied;
        var image = RasterImage.Create(surface.Width, surface.Height, format, dpiX, dpiY, budget);
        try
        {
            for (int y = 0; y < surface.Height; y++)
            {
                ct.ThrowIfCancellationRequested();
                ReadOnlySpan<byte> row = surface.GetRow(y);
                if (source == format)
                {
                    row.CopyTo(image.GetRowSpan(y));
                }
                else
                {
                    PixelConverter.ConvertRow(row, source, image.GetRowSpan(y), format, surface.Width);
                }
            }

            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }
}
