// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Processing.Quantization;

/// <summary>The rows of an image as they are quantized.</summary>
internal static class PixelRows
{
    /// <summary>
    /// Returns one row as straight RGBA8. With a threshold the alpha becomes 255 or the pixel (0, 0, 0, 0); without one, fully
    /// transparent pixels become (0, 0, 0, 0); with <paramref name="ignoreAlpha"/> every pixel is opaque and keeps its colour.
    /// </summary>
    internal static Span<byte> Load(RasterImage source, int y, byte[] row, byte? alphaThreshold, bool ignoreAlpha = false)
    {
        Span<byte> rgba = row.AsSpan(0, source.Width * 4);
        PixelConverter.ConvertRow(source.GetRowSpan(y), source.PixelFormat, rgba, PixelFormat.Rgba32, source.Width);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            byte alpha = rgba[i + 3];
            if (ignoreAlpha)
            {
                rgba[i + 3] = 255;
            }
            else if (alphaThreshold is byte threshold ? alpha < threshold : alpha == 0)
            {
                rgba.Slice(i, 4).Clear();
            }
            else if (alphaThreshold is not null)
            {
                rgba[i + 3] = 255;
            }
        }

        return rgba;
    }
}
