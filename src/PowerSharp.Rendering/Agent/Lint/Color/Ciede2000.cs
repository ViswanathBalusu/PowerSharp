// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Lint.Color;

/// <summary>A color of CIE L*a*b* with the white of D65.</summary>
internal readonly record struct LabColor(double L, double A, double B)
{
    /// <summary>Gets the color of linear sRGB components.</summary>
    internal static LabColor FromLinear(double red, double green, double blue)
    {
        // IEC 61966-2-1, and the 1976 formulas of CIE 15 with the white point of the matrix.
        double x = ((0.4124 * red) + (0.3576 * green) + (0.1805 * blue)) / 0.9505;
        double y = (0.2126 * red) + (0.7152 * green) + (0.0722 * blue);
        double z = ((0.0193 * red) + (0.1192 * green) + (0.9505 * blue)) / 1.089;
        (double fx, double fy, double fz) = (Scale(x), Scale(y), Scale(z));
        return new LabColor((116 * fy) - 16, 500 * (fx - fy), 200 * (fy - fz));

        static double Scale(double value)
        {
            const double Edge = 6.0 / 29.0;
            return value > Edge * Edge * Edge ? DeterministicMath.Cbrt(value) : (value / (3 * Edge * Edge)) + (4.0 / 29.0);
        }
    }

    internal static LabColor From(ColorF color)
    {
        return FromLinear(ToLinear(color.R), ToLinear(color.G), ToLinear(color.B));
    }

    /// <summary>Gets the linear value of a component of sRGB.</summary>
    internal static double ToLinear(float component)
    {
        double value = Math.Clamp(component, 0f, 1f);
        return value <= 0.04045 ? value / 12.92 : DeterministicMath.Pow((value + 0.055) / 1.055, 2.4);
    }
}

/// <summary>
/// The color difference of CIE 142-2001, with the notes on its implementation by G. Sharma, W. Wu and E. N. Dalal, "The CIEDE2000 color-difference formula:
/// implementation notes, supplementary test data, and mathematical observations", Color Research and Application 30 (2005) (T17.25.03).
/// </summary>
internal static class Ciede2000
{
    /// <summary>Gets the difference of two colors, with all parametric factors 1.</summary>
    internal static double GetDifference(LabColor first, LabColor second)
    {
        double mean = Pow7((Chroma(first.A, first.B) + Chroma(second.A, second.B)) / 2);
        double g = 0.5 * (1 - Math.Sqrt(mean / (mean + Pow7(25))));
        (double a1, double a2) = ((1 + g) * first.A, (1 + g) * second.A);
        (double c1, double c2) = (Chroma(a1, first.B), Chroma(a2, second.B));
        (double h1, double h2) = (Hue(a1, first.B), Hue(a2, second.B));
        bool isGray = c1 * c2 == 0;

        double turn = isGray ? 0 : h2 - h1;
        turn = turn > 180 ? turn - 360 : turn < -180 ? turn + 360 : turn;
        double lightness = second.L - first.L;
        double chroma = c2 - c1;
        double hue = 2 * Math.Sqrt(c1 * c2) * Sin(turn / 2);

        double meanL = (first.L + second.L) / 2;
        double meanC = (c1 + c2) / 2;
        double meanH = isGray ? h1 + h2
            : Math.Abs(h1 - h2) <= 180 ? (h1 + h2) / 2
            : h1 + h2 < 360 ? (h1 + h2 + 360) / 2
            : (h1 + h2 - 360) / 2;
        double t = 1 - (0.17 * Cos(meanH - 30)) + (0.24 * Cos(2 * meanH)) + (0.32 * Cos((3 * meanH) + 6)) - (0.20 * Cos((4 * meanH) - 63));
        double fromMiddle = (meanL - 50) * (meanL - 50);
        double weightL = 1 + (0.015 * fromMiddle / Math.Sqrt(20 + fromMiddle));
        double weightC = 1 + (0.045 * meanC);
        double weightH = 1 + (0.015 * meanC * t);
        double blue = 30 * DeterministicMath.Exp(-((meanH - 275) / 25) * ((meanH - 275) / 25));
        double rotation = -Sin(2 * blue) * 2 * Math.Sqrt(Pow7(meanC) / (Pow7(meanC) + Pow7(25)));
        (double l, double c, double h) = (lightness / weightL, chroma / weightC, hue / weightH);
        return Math.Sqrt((l * l) + (c * c) + (h * h) + (rotation * c * h));
    }

    private static double Chroma(double a, double b)
    {
        return Math.Sqrt((a * a) + (b * b));
    }

    private static double Hue(double a, double b)
    {
        double degrees = a == 0 && b == 0 ? 0 : DeterministicMath.Atan2(b, a) * 180 / Math.PI;
        return degrees < 0 ? degrees + 360 : degrees;
    }

    private static double Pow7(double value)
    {
        double cube = value * value * value;
        return cube * cube * value;
    }

    private static double Sin(double degrees)
    {
        return DeterministicMath.Sin(degrees * Math.PI / 180);
    }

    private static double Cos(double degrees)
    {
        return DeterministicMath.Cos(degrees * Math.PI / 180);
    }
}
