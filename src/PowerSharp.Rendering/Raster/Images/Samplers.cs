// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// The sampling kernels (spec 25 sections 4.8 and 6, FR-RAS-172, RR-RAS-007, T25.04.02). Coordinates are in texel space, where texel
/// (i, j) covers [i, i + 1) × [j, j + 1); all accumulation is on integers, so the bytes are the same on every machine.
/// </summary>
internal static class Samplers
{
    // Coordinates are cut to this magnitude before they are converted to integers; NaN becomes 0.
    private const double Limit = 1 << 22;

    /// <summary>Gets the mode that a command is sampled with: the override when set, otherwise the command's own.</summary>
    internal static ImageInterpolation Resolve(ImageInterpolation command, ImageInterpolation? interpolationOverride)
    {
        return interpolationOverride ?? command;
    }

    /// <summary>Samples one pixel. <see cref="ImageInterpolation.HighQuality"/> samples bicubically of the grid it is given: <see cref="ImageDrawer"/> gives it a mip level (FR-RAS-173).</summary>
    internal static void Sample(ImageInterpolation mode, in TexelGrid grid, double x, double y, Span<byte> pixel)
    {
        switch (mode)
        {
            case ImageInterpolation.Nearest:
                Nearest(in grid, x, y, pixel);
                break;
            case ImageInterpolation.Bicubic:
            case ImageInterpolation.HighQuality:
                BicubicSampler.Sample(in grid, x, y, pixel);
                break;
            default:
                Bilinear(in grid, x, y, pixel);
                break;
        }
    }

    /// <summary>Takes the texel that contains the sample point.</summary>
    internal static void Nearest(in TexelGrid grid, double x, double y, Span<byte> pixel)
    {
        grid.Texel((int)Math.Floor(Bound(x)), (int)Math.Floor(Bound(y))).CopyTo(pixel);
    }

    /// <summary>Interpolates the four texels whose centres surround the sample point, with 8-bit fractions.</summary>
    internal static void Bilinear(in TexelGrid grid, double x, double y, Span<byte> pixel)
    {
        Split(x, out int column, out int fx);
        Split(y, out int row, out int fy);
        ReadOnlySpan<byte> c00 = grid.Texel(column, row);
        ReadOnlySpan<byte> c10 = grid.Texel(column + 1, row);
        ReadOnlySpan<byte> c01 = grid.Texel(column, row + 1);
        ReadOnlySpan<byte> c11 = grid.Texel(column + 1, row + 1);
        for (int channel = 0; channel < 4; channel++)
        {
            int top = (c00[channel] * (256 - fx)) + (c10[channel] * fx);
            int bottom = (c01[channel] * (256 - fx)) + (c11[channel] * fx);
            pixel[channel] = (byte)(((top * (256 - fy)) + (bottom * fy) + 32768) >> 16);
        }
    }

    /// <summary>
    /// Splits a coordinate into the texel whose centre is at or before it and the 8-bit fraction toward the next one: the low 8 bits of
    /// ⌊(x − 0.5) × 256⌋.
    /// </summary>
    internal static void Split(double coordinate, out int texel, out int fraction)
    {
        int fixedPoint = (int)Math.Floor((Bound(coordinate) - 0.5) * 256.0);
        texel = fixedPoint >> 8;
        fraction = fixedPoint & 255;
    }

    private static double Bound(double value)
    {
        return double.IsNaN(value) ? 0.0 : Math.Clamp(value, -Limit, Limit);
    }
}
