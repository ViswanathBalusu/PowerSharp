// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Imaging.Svg.Filters;

/// <summary>
/// The pixel operations of <c>feMorphology</c>, <c>feTile</c> and <c>feImage</c> (spec 14 section 6.9.10, FR-IMG-521, after Filter Effects
/// Module Level 1) on the premultiplied <see cref="float"/> images of the filter graph.
/// </summary>
/// <remarks>
/// <para>
/// <b>Morphology.</b> <c>erode</c> gives each component of a pixel the smallest value of that component over the rectangle of
/// <c>2 × rx + 1</c> by <c>2 × ry + 1</c> pixels centred on it, <c>dilate</c> the largest; the components are premultiplied, so the result stays
/// premultiplied. The rectangle is separable: a pass along rows and a pass along columns, each a sliding window kept in a monotonic queue,
/// so the work is linear in the pixels whatever the radius. Pixels outside the primitive subregion are transparent black, as beyond the
/// edges of the image.
/// </para>
/// <para>
/// <b>Tile.</b> The tile is the part of the input inside the subregion of the primitive that produced it; copies of it are laid edge to edge
/// from the tile's own position in both directions, and fill the subregion of <c>feTile</c>.
/// </para>
/// <para>
/// <b>Image.</b> A decoded picture is resampled onto the pixel grid through the inverse of its placement, bilinearly (or the nearest
/// pixel for <c>image-rendering: pixelated</c>) on premultiplied samples with pixel centres at half-integer positions; beyond the
/// picture the result is transparent black.
/// </para>
/// <para>
/// <b>Determinism and safety.</b> Plain IEEE 754 arithmetic in a fixed order, no transcendental function. The images are as large as the
/// pixel grid, which the caller sized against <c>MaxPixels</c>; the work buffers are one line each; the token is checked once per line.
/// </para>
/// </remarks>
internal static class MorphologyImageTile
{
    /// <summary>Erodes or dilates the pixels of a rectangle (<c>feMorphology</c>); the pixels outside the rectangle are transparent in the result.</summary>
    /// <param name="source">The input.</param>
    /// <param name="area">The rectangle that is read and written (the primitive subregion).</param>
    /// <param name="radiusX">The radius along x in whole pixels; 0 takes one column.</param>
    /// <param name="radiusY">The radius along y in whole pixels; 0 takes one row.</param>
    /// <param name="dilate"><see langword="true"/> for <c>dilate</c> (the largest value), <see langword="false"/> for <c>erode</c> (the smallest).</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>A new image.</returns>
    /// <remarks>A radius larger than the side of the rectangle counts as that side: the window covers the whole line either way.</remarks>
    internal static FilterImage Morphology(FilterImage source, PixelRect area, int radiusX, int radiusY, bool dilate, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new FilterImage(source.Width, source.Height);
        PixelRect inside = Intersect(area, source.Width, source.Height);
        if (inside.Width <= 0 || inside.Height <= 0)
        {
            return result;
        }

        int width = inside.Width;
        int height = inside.Height;
        float[] work = new float[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            Array.Copy(source.Pixels, (((inside.Y + y) * source.Width) + inside.X) * 4, work, y * width * 4, width * 4);
        }

        int rx = Math.Clamp(radiusX, 0, width);
        int ry = Math.Clamp(radiusY, 0, height);
        if (rx > 0)
        {
            SlideAxis(work, width, height, horizontal: true, rx, dilate, ct);
        }

        if (ry > 0)
        {
            SlideAxis(work, width, height, horizontal: false, ry, dilate, ct);
        }

        for (int y = 0; y < height; y++)
        {
            Array.Copy(work, y * width * 4, result.Pixels, (((inside.Y + y) * source.Width) + inside.X) * 4, width * 4);
        }

        return result;
    }

    /// <summary>Fills a rectangle with copies of a tile of the input (<c>feTile</c>).</summary>
    /// <param name="source">The input.</param>
    /// <param name="tile">The tile: the subregion of the input in pixels; the copies start at its top-left corner.</param>
    /// <param name="area">The rectangle to fill (the subregion of <c>feTile</c>); outside it the result is transparent.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>A new image; transparent when the tile has no pixels inside the image.</returns>
    internal static FilterImage Tile(FilterImage source, PixelRect tile, PixelRect area, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new FilterImage(source.Width, source.Height);
        PixelRect from = Intersect(tile, source.Width, source.Height);
        PixelRect to = Intersect(area, source.Width, source.Height);
        if (from.Width <= 0 || from.Height <= 0 || to.Width <= 0 || to.Height <= 0)
        {
            return result;
        }

        for (int y = to.Y; y < to.Y + to.Height; y++)
        {
            ct.ThrowIfCancellationRequested();
            int sy = from.Y + Modulo(y - from.Y, from.Height);
            int sourceRow = sy * source.Width;
            int targetRow = y * source.Width;
            for (int x = to.X; x < to.X + to.Width; x++)
            {
                int sx = from.X + Modulo(x - from.X, from.Width);
                Array.Copy(source.Pixels, (sourceRow + sx) * 4, result.Pixels, (targetRow + x) * 4, 4);
            }
        }

        return result;
    }

    /// <summary>Resamples a decoded picture onto the pixel grid of a filter (<c>feImage</c> of a raster image).</summary>
    /// <param name="picture">The picture; any format that converts to premultiplied RGBA.</param>
    /// <param name="width">The width of the grid.</param>
    /// <param name="height">The height of the grid.</param>
    /// <param name="gridToPicture">The map from grid pixel coordinates to picture pixel coordinates: <c>u = a × x + c × y + e</c>, <c>v = b × x + d × y + f</c> for the entries a to f.</param>
    /// <param name="area">The rectangle of the grid that is written (the primitive subregion, or the part of it the picture's viewport clips to).</param>
    /// <param name="nearest">Whether the nearest pixel is taken rather than the bilinear mix of four.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>The image in sRGB, premultiplied, or <see langword="null"/> when the picture's format cannot be converted.</returns>
    internal static FilterImage? Resample(RasterImage picture, int width, int height, ReadOnlySpan<double> gridToPicture, PixelRect area, bool nearest, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (gridToPicture.Length != 6)
        {
            throw new ArgumentException("The map has six entries.", nameof(gridToPicture));
        }

        RasterImage? converted = null;
        try
        {
            RasterImage use = picture;
            if (picture.PixelFormat != PixelFormat.Rgba32Premultiplied)
            {
                if (!PixelConverter.CanConvert(picture.PixelFormat, PixelFormat.Rgba32Premultiplied))
                {
                    return null;
                }

                converted = PixelConverter.Convert(picture, PixelFormat.Rgba32Premultiplied);
                use = converted;
            }

            var result = new FilterImage(width, height);
            PixelRect inside = Intersect(area, width, height);
            double a = gridToPicture[0];
            double b = gridToPicture[1];
            double c = gridToPicture[2];
            double d = gridToPicture[3];
            double e = gridToPicture[4];
            double f = gridToPicture[5];
            float[] pixels = result.Pixels;
            for (int y = inside.Y; y < inside.Y + inside.Height; y++)
            {
                ct.ThrowIfCancellationRequested();
                double cy = y + 0.5;
                for (int x = inside.X; x < inside.X + inside.Width; x++)
                {
                    double cx = x + 0.5;
                    double u = (a * cx) + (c * cy) + e;
                    double v = (b * cx) + (d * cy) + f;
                    int target = ((y * width) + x) * 4;
                    if (nearest)
                    {
                        SampleNearest(use, u, v, pixels, target);
                    }
                    else
                    {
                        SampleBilinear(use, u, v, pixels, target);
                    }
                }
            }

            return result;
        }
        finally
        {
            converted?.Dispose();
        }
    }

    private static void SampleNearest(RasterImage picture, double u, double v, float[] pixels, int target)
    {
        if (!(u >= 0.0 && v >= 0.0 && u < picture.Width && v < picture.Height))
        {
            return;
        }

        ReadOnlySpan<byte> row = picture.GetRowSpan((int)v);
        int s = (int)u * 4;
        float alpha = row[s + 3] / 255f;
        pixels[target] = Math.Min(row[s] / 255f, alpha);
        pixels[target + 1] = Math.Min(row[s + 1] / 255f, alpha);
        pixels[target + 2] = Math.Min(row[s + 2] / 255f, alpha);
        pixels[target + 3] = alpha;
    }

    // Bilinear on premultiplied samples; samples beyond the picture are transparent black, so its edges fade over half a pixel.
    private static void SampleBilinear(RasterImage picture, double u, double v, float[] pixels, int target)
    {
        double px = u - 0.5;
        double py = v - 0.5;
        if (!double.IsFinite(px) || !double.IsFinite(py) || px <= -1.0 || py <= -1.0 || px >= picture.Width || py >= picture.Height)
        {
            return;
        }

        int x0 = (int)Math.Floor(px);
        int y0 = (int)Math.Floor(py);
        double fx = px - x0;
        double fy = py - y0;
        double r = 0.0;
        double g = 0.0;
        double bl = 0.0;
        double al = 0.0;
        for (int j = 0; j < 2; j++)
        {
            int sy = y0 + j;
            double wy = j == 0 ? 1.0 - fy : fy;
            if (sy < 0 || sy >= picture.Height || wy == 0.0)
            {
                continue;
            }

            ReadOnlySpan<byte> row = picture.GetRowSpan(sy);
            for (int i = 0; i < 2; i++)
            {
                int sx = x0 + i;
                double wx = i == 0 ? 1.0 - fx : fx;
                if (sx < 0 || sx >= picture.Width || wx == 0.0)
                {
                    continue;
                }

                double w = wx * wy / 255.0;
                int s = sx * 4;
                r += row[s] * w;
                g += row[s + 1] * w;
                bl += row[s + 2] * w;
                al += row[s + 3] * w;
            }
        }

        float alpha = (float)Math.Min(1.0, al);
        pixels[target] = Math.Min((float)r, alpha);
        pixels[target + 1] = Math.Min((float)g, alpha);
        pixels[target + 2] = Math.Min((float)bl, alpha);
        pixels[target + 3] = alpha;
    }

    private static int Modulo(int value, int divisor)
    {
        int m = value % divisor;
        return m < 0 ? m + divisor : m;
    }

    private static PixelRect Intersect(PixelRect area, int width, int height)
    {
        long x0 = Math.Max(0L, area.X);
        long y0 = Math.Max(0L, area.Y);
        long x1 = Math.Min(width, (long)area.X + area.Width);
        long y1 = Math.Min(height, (long)area.Y + area.Height);
        return x1 <= x0 || y1 <= y0 ? new PixelRect(0, 0, 0, 0) : new PixelRect((int)x0, (int)y0, (int)(x1 - x0), (int)(y1 - y0));
    }

    // The sliding minimum or maximum of every component along one axis, over the window [i - radius, i + radius], with transparent black
    // beyond the ends of the line.
    private static void SlideAxis(float[] data, int width, int height, bool horizontal, int radius, bool dilate, CancellationToken ct)
    {
        int length = horizontal ? width : height;
        int lines = horizontal ? height : width;
        int sampleStep = horizontal ? 4 : width * 4;
        int lineStep = horizontal ? width * 4 : 4;
        int padded = length + (2 * radius);
        float[] line = new float[padded];
        float[] output = new float[length];
        int[] queue = new int[padded];
        for (int index = 0; index < lines; index++)
        {
            ct.ThrowIfCancellationRequested();
            int origin = index * lineStep;
            for (int channel = 0; channel < 4; channel++)
            {
                Array.Clear(line);
                for (int i = 0; i < length; i++)
                {
                    line[radius + i] = data[origin + (i * sampleStep) + channel];
                }

                SlideWindow(line, padded, (2 * radius) + 1, dilate, queue, output);
                for (int i = 0; i < length; i++)
                {
                    data[origin + (i * sampleStep) + channel] = output[i];
                }
            }
        }
    }

    // output[i] = extreme of line[i .. i + window - 1], for i from 0 to count - window; a monotonic queue of indices keeps the candidates.
    private static void SlideWindow(float[] line, int count, int window, bool maximum, int[] queue, float[] output)
    {
        int head = 0;
        int tail = 0;
        for (int i = 0; i < count; i++)
        {
            float value = line[i];
            while (tail > head && (maximum ? line[queue[tail - 1]] <= value : line[queue[tail - 1]] >= value))
            {
                tail--;
            }

            queue[tail++] = i;
            int start = i - window + 1;
            if (queue[head] < start)
            {
                head++;
            }

            if (start >= 0)
            {
                output[start] = line[queue[head]];
            }
        }
    }
}
