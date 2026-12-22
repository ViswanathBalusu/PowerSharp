// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Xps;

/// <summary>Writes the thumbnail part: the first page rendered by the raster backend (spec 28 FR-XPS-094).</summary>
internal static class XpsThumbnailWriter
{
    public static MemoryStream Render(ManagedRasterBackend backend, DisplayList page, XpsThumbnailOptions options, CancellationToken ct)
    {
        double longest = Math.Max(page.PageSize.Width, page.PageSize.Height);

        // Slightly less than the long edge, so that rounding up to whole pixels gives exactly it.
        float dpi = (float)((options.MaxLongEdge - 0.01) * 72d / longest);
        var bounds = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        using RasterIsland island = backend.Render(IslandRequest.ForPage(page, bounds, dpi), ct);
        using var raster = RasterImage.Create(island.PixelSize.Width, island.PixelSize.Height, PixelFormat.Rgb24);
        ReadOnlySpan<byte> pixels = island.Image.Pixels;
        for (int y = 0; y < raster.Height; y++)
        {
            Span<byte> row = raster.GetRowSpan(y);
            for (int x = 0; x < raster.Width; x++)
            {
                // Premultiplied over white.
                int at = (y * island.Image.Stride) + (x * 4);
                int rest = 255 - pixels[at + 3];
                row[x * 3] = (byte)Math.Min(255, pixels[at] + rest);
                row[(x * 3) + 1] = (byte)Math.Min(255, pixels[at + 1] + rest);
                row[(x * 3) + 2] = (byte)Math.Min(255, pixels[at + 2] + rest);
            }
        }

        var output = new MemoryStream();
        raster.Encode(output, options.Format == ThumbnailFormat.Jpeg ? new JpegEncoderOptions() : new PngEncoderOptions(), ct);
        output.Position = 0;
        return output;
    }
}
