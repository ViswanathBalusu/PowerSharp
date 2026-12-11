// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Primitives.Colors.Spaces;

/// <summary>
/// A color in the CIE 1976 L*a*b* space (ISO/CIE 11664-4) relative to the D65 reference white (FR-CORE-212). L* is the
/// lightness, 0 for black and 100 for the reference white; a* and b* are the opponent axes.
/// </summary>
/// <remarks>
/// <para>
/// sRGB colors are converted as IEC 61966-2-1 and ISO/CIE 11664-4 define it: the gamma-encoded components are decoded to
/// linear light with <see cref="SrgbTransfer.Decode(double)"/>, multiplied by the sRGB-to-XYZ matrix derived from the sRGB
/// primaries and the D65 white point (chromaticity x = 0.3127, y = 0.3290), and the XYZ values are divided by the
/// reference white and mapped through the CIELAB function. No chromatic adaptation takes place: sRGB and the reference
/// white are both D65, and the white of the matrix is the reference white, so every gray has a* = b* = 0 up to rounding.
/// </para>
/// <para>
/// The matrix and the white are exact rational numbers (the entries are fractions of integers, the white is
/// <c>3127/3290, 1, 3583/3290</c>), rounded to double once, so they carry no 4-digit or 6-digit rounding of their own.
/// The cube root uses <see cref="DeterministicMath.Pow(double, double)"/> and one Newton step and the rest is plain IEEE 754
/// double arithmetic in a fixed order, so the results are bit-identical on every platform (FR-CORE-111).
/// </para>
/// </remarks>
/// <param name="L">The lightness L*, 0 to 100 for colors inside the sRGB gamut.</param>
/// <param name="A">The green-red opponent coordinate a*.</param>
/// <param name="B">The blue-yellow opponent coordinate b*.</param>
public readonly record struct Cielab(double L, double A, double B)
{
    // CIE constants as exact fractions (CIE 15:2018): epsilon = (6/29)^3 and kappa = (29/3)^3.
    private const double Epsilon = 216.0 / 24389.0;
    private const double Kappa = 24389.0 / 27.0;
    private const double OneThird = 1.0 / 3.0;

    // The D65 reference white for Y = 1, from the chromaticity (0.3127, 0.3290).
    private const double WhiteX = 3127.0 / 3290.0;
    private const double WhiteY = 1.0;
    private const double WhiteZ = 3583.0 / 3290.0;

    // The linear sRGB to XYZ matrix of IEC 61966-2-1 for the D65 white above, as exact fractions. Every row sums to the
    // matching white component.
    private const double M00 = 506752.0 / 1228815.0;
    private const double M01 = 87881.0 / 245763.0;
    private const double M02 = 12673.0 / 70218.0;
    private const double M10 = 87098.0 / 409605.0;
    private const double M11 = 175762.0 / 245763.0;
    private const double M12 = 12673.0 / 175545.0;
    private const double M20 = 7918.0 / 409605.0;
    private const double M21 = 87881.0 / 737289.0;
    private const double M22 = 1001167.0 / 1053270.0;

    /// <summary>Converts a gamma-encoded sRGB color to CIELAB (D65).</summary>
    /// <param name="r">The encoded red component. It is clamped to [0, 1] and NaN counts as 0, as in <see cref="SrgbTransfer.Decode(double)"/>.</param>
    /// <param name="g">The encoded green component, treated like <paramref name="r"/>.</param>
    /// <param name="b">The encoded blue component, treated like <paramref name="r"/>.</param>
    /// <returns>The CIELAB color.</returns>
    public static Cielab FromSrgb(double r, double g, double b)
    {
        double lr = SrgbTransfer.Decode(r);
        double lg = SrgbTransfer.Decode(g);
        double lb = SrgbTransfer.Decode(b);
        double x = (M00 * lr) + (M01 * lg) + (M02 * lb);
        double y = (M10 * lr) + (M11 * lg) + (M12 * lb);
        double z = (M20 * lr) + (M21 * lg) + (M22 * lb);
        return FromXyz(x, y, z);
    }

    /// <summary>Converts a resolved color to CIELAB (D65). The alpha is ignored: composite a translucent color first.</summary>
    /// <param name="color">The color, with gamma-encoded components.</param>
    /// <returns>The CIELAB color.</returns>
    public static Cielab FromSrgb(ColorF color)
    {
        return FromSrgb(color.R, color.G, color.B);
    }

    /// <summary>Converts an opaque 8-bit sRGB color to CIELAB (D65).</summary>
    /// <param name="color">The 8-bit color.</param>
    /// <returns>The CIELAB color.</returns>
    public static Cielab FromSrgb(Rgb24 color)
    {
        return FromSrgb(Quantization.ToUnit(color.R), Quantization.ToUnit(color.G), Quantization.ToUnit(color.B));
    }

    /// <summary>Converts CIE XYZ tristimulus values to CIELAB with the D65 reference white.</summary>
    /// <param name="x">X, scaled so that the reference white has Y = 1 (the white has X = 0.95046 and Z = 1.08906).</param>
    /// <param name="y">Y, the relative luminance.</param>
    /// <param name="z">Z.</param>
    /// <returns>The CIELAB color. A NaN input gives NaN components.</returns>
    public static Cielab FromXyz(double x, double y, double z)
    {
        double fx = F(x / WhiteX);
        double fy = F(y / WhiteY);
        double fz = F(z / WhiteZ);
        return new Cielab((116.0 * fy) - 16.0, 500.0 * (fx - fy), 200.0 * (fy - fz));
    }

    // The CIELAB function: the cube root above epsilon and a linear segment below, continuous at epsilon.
    private static double F(double t)
    {
        if (t > Epsilon)
        {
            return CubeRoot(t);
        }

        return ((Kappa * t) + 16.0) / 116.0;
    }

    // Cube root of a positive finite value: the deterministic power followed by one Newton step, which also makes the
    // cube root of a perfect cube exact where the exponent 1/3 is not representable.
    private static double CubeRoot(double t)
    {
        if (!(t < double.PositiveInfinity))
        {
            return t;
        }

        double r = DeterministicMath.Pow(t, OneThird);
        return r - (((r * r * r) - t) / (3.0 * r * r));
    }
}
