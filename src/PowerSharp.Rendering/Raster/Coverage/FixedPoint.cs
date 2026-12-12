// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>
/// The 24.8 fixed-point format of the coverage walk: a device coordinate x is stored as the <see cref="int"/> round(x × 256), the
/// halves rounded to even (spec 25 section 6.3 step 1, FR-RAS-041, T25.01.02).
/// </summary>
/// <remarks>
/// <para>
/// A signed 32-bit value with 8 fractional bits holds the coordinates [−2^23, 2^23 − 1/256] exactly. <see cref="MaxCoordinate"/> = 2^23 is
/// the bound that FR-RAS-044 sets for device coordinates, and a coordinate beyond it is clipped before it is converted (see
/// <c>EdgeClipper</c>), so the conversion never has to wrap. The value 2^23 itself is one step above the largest fixed-point value and
/// converts to <see cref="int.MaxValue"/> (2^23 − 1/256); the conversion saturates, it never overflows. No surface comes near this
/// range: the longest side of an output is <c>MaxRenderDimension</c> = 32,768 pixels.
/// </para>
/// <para>
/// Everything here is exact integer or IEEE-754 double arithmetic (a multiplication by a power of two, a rounding to even), so the
/// results are identical on every platform (RR-RAS-011).
/// </para>
/// </remarks>
internal static class FixedPoint
{
    /// <summary>The number of fractional bits.</summary>
    internal const int FractionBits = 8;

    /// <summary>The number of fixed-point units in one pixel: 256.</summary>
    internal const int One = 1 << FractionBits;

    /// <summary>The mask of the fractional bits of a fixed-point value: 255.</summary>
    internal const int FractionMask = One - 1;

    /// <summary>The largest device coordinate magnitude in pixels that the rasterizer accepts: 2^23 (FR-RAS-044).</summary>
    internal const double MaxCoordinate = 8_388_608.0;

    /// <summary>
    /// Converts a device coordinate to 24.8 fixed point: x × 256 rounded half to even, saturated to the range of <see cref="int"/>.
    /// A NaN gives 0; the guards of the rasterizer remove non-finite geometry before any conversion.
    /// </summary>
    /// <param name="value">The coordinate in device pixels.</param>
    /// <returns>The fixed-point value.</returns>
    internal static int ToFixed(double value)
    {
        // A multiplication by 256 is exact in a double, and Math.Round(double) rounds the halves to even.
        double scaled = Math.Round(value * One, MidpointRounding.ToEven);
        if (scaled >= int.MaxValue)
        {
            return int.MaxValue;
        }

        if (scaled <= int.MinValue)
        {
            return int.MinValue;
        }

        return double.IsNaN(scaled) ? 0 : (int)scaled;
    }

    /// <summary>Converts a device coordinate to 24.8 fixed point; see <see cref="ToFixed(double)"/>.</summary>
    /// <param name="value">The coordinate in device pixels.</param>
    /// <returns>The fixed-point value.</returns>
    internal static int ToFixed(float value)
    {
        return ToFixed((double)value);
    }

    /// <summary>Converts a fixed-point value back to pixels; the result is exact.</summary>
    /// <param name="fixedValue">The fixed-point value.</param>
    /// <returns>The coordinate in device pixels.</returns>
    internal static double ToPixels(int fixedValue)
    {
        return fixedValue / (double)One;
    }

    /// <summary>Gets the column or row (cell) that a fixed-point coordinate lies in: its floor in pixels, also for negative values.</summary>
    /// <param name="fixedValue">The fixed-point value.</param>
    /// <returns>The pixel index.</returns>
    internal static int CellOf(int fixedValue)
    {
        return fixedValue >> FractionBits;
    }

    /// <summary>Gets the position of a fixed-point coordinate within its cell, 0 to 255 in 1/256 pixel units, also for negative values.</summary>
    /// <param name="fixedValue">The fixed-point value.</param>
    /// <returns>The fraction in 1/256 units.</returns>
    internal static int FractionOf(int fixedValue)
    {
        return fixedValue & FractionMask;
    }
}
