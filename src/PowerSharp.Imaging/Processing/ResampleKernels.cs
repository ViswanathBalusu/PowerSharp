// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Processing;

/// <summary>
/// The reconstruction kernels of the resampling filters and their radii (spec 14 section 6.11.2, FR-IMG-581).
/// </summary>
/// <remarks>
/// The kernels use only IEEE 754 basic operations and <see cref="DeterministicMath.Sin"/>, in a fixed order, so that the weights, and
/// therefore the pixels, are the same on every machine (TR-IMG-018). The cubics are the Mitchell–Netravali family
/// <c>k(x) = ((12 - 9B - 6C)|x|³ + (-18 + 12B + 6C)|x|² + (6 - 2B)) ÷ 6</c> for <c>|x| &lt; 1</c> and
/// <c>((-B - 6C)|x|³ + (6B + 30C)|x|² + (-12B - 48C)|x| + (8B + 24C)) ÷ 6</c> for <c>1 ≤ |x| &lt; 2</c>, with the coefficients worked out
/// for each <c>(B, C)</c>.
/// </remarks>
internal static class ResampleKernels
{
    /// <summary>
    /// Gets twice the radius r of the kernel (Box 0.5, Triangle 1, the cubics 2, Lanczos3 3), so that it is an integer; 0 for
    /// <see cref="ResampleFilter.Nearest"/>, which has no kernel.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="filter"/> is not a defined value.</exception>
    internal static int GetDoubledRadius(ResampleFilter filter)
    {
        return filter switch
        {
            ResampleFilter.Nearest => 0,
            ResampleFilter.Box => 1,
            ResampleFilter.Triangle => 2,
            ResampleFilter.CatmullRom or ResampleFilter.MitchellNetravali => 4,
            ResampleFilter.Lanczos3 => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, "The resampling filter is not defined."),
        };
    }

    /// <summary>Evaluates the kernel of a filter at a distance in source pixels, already scaled by <c>min(1, s)</c>.</summary>
    /// <param name="filter">The filter; <see cref="ResampleFilter.Nearest"/> evaluates as <see cref="ResampleFilter.Box"/>.</param>
    /// <param name="x">The scaled distance from the centre.</param>
    /// <returns>The unnormalized weight.</returns>
    internal static double Evaluate(ResampleFilter filter, double x)
    {
        double distance = Math.Abs(x);
        return filter switch
        {
            ResampleFilter.Nearest or ResampleFilter.Box => distance < 0.5 ? 1.0 : 0.0,
            ResampleFilter.Triangle => distance < 1.0 ? 1.0 - distance : 0.0,
            ResampleFilter.CatmullRom => CatmullRom(distance),
            ResampleFilter.MitchellNetravali => Mitchell(distance),
            ResampleFilter.Lanczos3 => Lanczos3(distance),
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter, "The resampling filter is not defined."),
        };
    }

    /// <summary>(B, C) = (0, 1/2): 1.5|x|³ - 2.5|x|² + 1 below 1, -0.5|x|³ + 2.5|x|² - 4|x| + 2 below 2.</summary>
    private static double CatmullRom(double x)
    {
        if (x < 1.0)
        {
            return (((1.5 * x) - 2.5) * x * x) + 1.0;
        }

        if (x < 2.0)
        {
            return (((((-0.5 * x) + 2.5) * x) - 4.0) * x) + 2.0;
        }

        return 0.0;
    }

    /// <summary>(B, C) = (1/3, 1/3): (7|x|³ - 12|x|² + 16/3) ÷ 6 below 1, (-7/3 |x|³ + 12|x|² - 20|x| + 32/3) ÷ 6 below 2.</summary>
    private static double Mitchell(double x)
    {
        if (x < 1.0)
        {
            return ((((7.0 * x) - 12.0) * x * x) + (16.0 / 3.0)) / 6.0;
        }

        if (x < 2.0)
        {
            return (((((((-7.0 / 3.0) * x) + 12.0) * x) - 20.0) * x) + (32.0 / 3.0)) / 6.0;
        }

        return 0.0;
    }

    /// <summary>sinc(x) sinc(x ÷ 3) = 3 sin(πx) sin(πx ÷ 3) ÷ (π² x²) below 3, and 1 at 0.</summary>
    private static double Lanczos3(double x)
    {
        if (x == 0.0)
        {
            return 1.0;
        }

        if (x >= 3.0)
        {
            return 0.0;
        }

        double angle = Math.PI * x;
        return 3.0 * DeterministicMath.Sin(angle) * DeterministicMath.Sin(angle / 3.0) / (angle * angle);
    }
}
