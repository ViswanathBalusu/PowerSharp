// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Numerics;

namespace PowerSharp.Primitives;

// Conversions between Length and the units of LengthUnit (FR-CORE-020..029, FR-CORE-004, FR-CORE-022, FR-CORE-026).
//
// Rules:
//   * From*(double): multiply by the exact EMU constant in double precision, then round to the nearest EMU with ties
//     away from zero, once. A NaN, an infinity or a result outside the Int64 range throws ArgumentOutOfRangeException.
//   * From*(long) of twips, centipoints and hundredths of a millimeter: exact checked integer multiplication.
//   * To*() to a floating-point unit: emu / constant in double precision. Whole numbers of the unit are exact.
//   * To*() to an integral unit: exact integer division rounded with the caller's RoundingMode.
public readonly partial record struct Length :
    IMultiplyOperators<Length, double, Length>,
    IDivisionOperators<Length, double, Length>
{
    private const double EmuPerInchDouble = 914_400.0;
    private const double EmuPerPointDouble = 12_700.0;

    /// <summary>The EMU per PPT master unit times two (3,175), the integer form of 1,587.5.</summary>
    private const long TwiceEmuPerMasterUnit = 3_175;

    /// <summary>The DPI that <see cref="FromPixels(double, double)"/> and <see cref="ToPixels(double)"/> use when none is given.</summary>
    private const double DefaultDpi = 96.0;

    /// <summary>Creates a length from points (1/72 inch), rounded to the nearest EMU with ties away from zero.</summary>
    /// <param name="points">The number of points.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is NaN or infinite, or the length does not fit in 64 bits of EMU.</exception>
    public static Length FromPoints(double points)
    {
        return new Length(Rounding.ToInt64(points * EmuPerPoint, nameof(points)));
    }

    /// <summary>Creates a length from inches, rounded to the nearest EMU with ties away from zero.</summary>
    /// <param name="inches">The number of inches.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="inches"/> is NaN or infinite, or the length does not fit in 64 bits of EMU.</exception>
    public static Length FromInches(double inches)
    {
        return new Length(Rounding.ToInt64(inches * EmuPerInch, nameof(inches)));
    }

    /// <summary>Creates a length from centimeters, rounded to the nearest EMU with ties away from zero.</summary>
    /// <param name="centimeters">The number of centimeters.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="centimeters"/> is NaN or infinite, or the length does not fit in 64 bits of EMU.</exception>
    public static Length FromCentimeters(double centimeters)
    {
        return new Length(Rounding.ToInt64(centimeters * EmuPerCentimeter, nameof(centimeters)));
    }

    /// <summary>Creates a length from millimeters, rounded to the nearest EMU with ties away from zero.</summary>
    /// <param name="millimeters">The number of millimeters.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="millimeters"/> is NaN or infinite, or the length does not fit in 64 bits of EMU.</exception>
    public static Length FromMillimeters(double millimeters)
    {
        return new Length(Rounding.ToInt64(millimeters * EmuPerMillimeter, nameof(millimeters)));
    }

    /// <summary>Creates a length from picas (12 points), rounded to the nearest EMU with ties away from zero.</summary>
    /// <param name="picas">The number of picas.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="picas"/> is NaN or infinite, or the length does not fit in 64 bits of EMU.</exception>
    public static Length FromPicas(double picas)
    {
        return new Length(Rounding.ToInt64(picas * EmuPerPica, nameof(picas)));
    }

    /// <summary>Creates a length from pixels at a resolution, rounded to the nearest EMU with ties away from zero.</summary>
    /// <remarks>The product <c>pixels × 914,400</c> is formed before the division by the DPI, so a whole number of pixels at a DPI that divides 914,400 (72, 96, 120, 144, 150, 200, 300, 600, 1200) is exact.</remarks>
    /// <param name="pixels">The number of pixels.</param>
    /// <param name="dpi">The resolution in pixels per inch; 96 by default.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not finite and positive, <paramref name="pixels"/> is NaN or infinite, or the length does not fit in 64 bits of EMU.</exception>
    public static Length FromPixels(double pixels, double dpi = DefaultDpi)
    {
        ValidateDpi(dpi);
        return new Length(Rounding.ToInt64(pixels * EmuPerInchDouble / dpi, nameof(pixels)));
    }

    /// <summary>Creates a length from a whole number of twips (1/20 point) exactly.</summary>
    /// <param name="twips">The number of twips.</param>
    /// <returns>The length, <paramref name="twips"/> × 635 EMU.</returns>
    /// <exception cref="OverflowException">The length does not fit in 64 bits of EMU.</exception>
    public static Length FromTwips(long twips)
    {
        return new Length(checked(twips * EmuPerTwip));
    }

    /// <summary>Creates a length from a whole number of centipoints (1/100 point) exactly.</summary>
    /// <param name="centipoints">The number of centipoints.</param>
    /// <returns>The length, <paramref name="centipoints"/> × 127 EMU.</returns>
    /// <exception cref="OverflowException">The length does not fit in 64 bits of EMU.</exception>
    public static Length FromCentipoints(long centipoints)
    {
        return new Length(checked(centipoints * EmuPerCentipoint));
    }

    /// <summary>Creates a length from a whole number of hundredths of a millimeter exactly.</summary>
    /// <param name="value">The number of hundredths of a millimeter.</param>
    /// <returns>The length, <paramref name="value"/> × 360 EMU.</returns>
    /// <exception cref="OverflowException">The length does not fit in 64 bits of EMU.</exception>
    public static Length FromHundredthsOfMillimeter(long value)
    {
        return new Length(checked(value * EmuPerHundredthMillimeter));
    }

    /// <summary>Creates a length from PPT master units (1/576 inch, 1,587.5 EMU), rounded to the nearest EMU with ties away from zero.</summary>
    /// <remarks>An odd number of master units is a half EMU; it rounds away from zero. The arithmetic is exact (128-bit), so no intermediate overflow occurs.</remarks>
    /// <param name="masterUnits">The number of master units.</param>
    /// <returns>The length.</returns>
    /// <exception cref="OverflowException">The length does not fit in 64 bits of EMU.</exception>
    public static Length FromMasterUnits(long masterUnits)
    {
        Int128 emu = Rounding.Divide((Int128)masterUnits * TwiceEmuPerMasterUnit, 2, RoundingMode.NearestAwayFromZero);
        return new Length(checked((long)emu));
    }

    /// <summary>Creates a length from a value in any <see cref="LengthUnit"/>.</summary>
    /// <remarks>The result equals that of the unit-specific method. For the integral units (twip, centipoint, hundredth of a millimeter, master unit) a fractional value is multiplied in double precision and rounded to the nearest EMU with ties away from zero. <paramref name="dpi"/> is used, and validated, only for <see cref="LengthUnit.Pixel"/>.</remarks>
    /// <param name="value">The number of units.</param>
    /// <param name="unit">The unit of <paramref name="value"/>.</param>
    /// <param name="dpi">The resolution in pixels per inch for <see cref="LengthUnit.Pixel"/>; 96 by default.</param>
    /// <returns>The length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not defined, <paramref name="value"/> is NaN or infinite, the length does not fit in 64 bits of EMU, or <paramref name="dpi"/> is not finite and positive for pixels.</exception>
    public static Length From(double value, LengthUnit unit, double dpi = DefaultDpi)
    {
        double emu;
        switch (unit)
        {
            case LengthUnit.Emu:
                emu = value;
                break;
            case LengthUnit.Point:
                emu = value * EmuPerPoint;
                break;
            case LengthUnit.Inch:
                emu = value * EmuPerInch;
                break;
            case LengthUnit.Centimeter:
                emu = value * EmuPerCentimeter;
                break;
            case LengthUnit.Millimeter:
                emu = value * EmuPerMillimeter;
                break;
            case LengthUnit.Pica:
                emu = value * EmuPerPica;
                break;
            case LengthUnit.Twip:
                emu = value * EmuPerTwip;
                break;
            case LengthUnit.Centipoint:
                emu = value * EmuPerCentipoint;
                break;
            case LengthUnit.HundredthMillimeter:
                emu = value * EmuPerHundredthMillimeter;
                break;
            case LengthUnit.MasterUnit:
                emu = value * EmuPerMasterUnit;
                break;
            case LengthUnit.Pixel:
                ValidateDpi(dpi);
                emu = value * EmuPerInchDouble / dpi;
                break;
            default:
                throw UndefinedUnit(unit);
        }

        return new Length(Rounding.ToInt64(emu, nameof(value)));
    }

    /// <summary>Gets the length in points as <c>emu / 12,700</c> in double precision.</summary>
    /// <returns>The number of points.</returns>
    public double ToPoints()
    {
        return Emu / EmuPerPointDouble;
    }

    /// <summary>Gets the length in inches as <c>emu / 914,400</c> in double precision.</summary>
    /// <returns>The number of inches.</returns>
    public double ToInches()
    {
        return Emu / EmuPerInchDouble;
    }

    /// <summary>Gets the length in centimeters as <c>emu / 360,000</c> in double precision.</summary>
    /// <returns>The number of centimeters.</returns>
    public double ToCentimeters()
    {
        return Emu / (double)EmuPerCentimeter;
    }

    /// <summary>Gets the length in millimeters as <c>emu / 36,000</c> in double precision.</summary>
    /// <returns>The number of millimeters.</returns>
    public double ToMillimeters()
    {
        return Emu / (double)EmuPerMillimeter;
    }

    /// <summary>Gets the length in picas as <c>emu / 152,400</c> in double precision.</summary>
    /// <returns>The number of picas.</returns>
    public double ToPicas()
    {
        return Emu / (double)EmuPerPica;
    }

    /// <summary>Gets the length in pixels at a resolution, computed as <c>emu × dpi / 914,400</c> in double precision.</summary>
    /// <remarks>The product is formed before the division, so whole pixels at a DPI that divides 914,400 are exact.</remarks>
    /// <param name="dpi">The resolution in pixels per inch; 96 by default.</param>
    /// <returns>The number of pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not finite and positive.</exception>
    public double ToPixels(double dpi = DefaultDpi)
    {
        ValidateDpi(dpi);
        return Emu * dpi / EmuPerInchDouble;
    }

    /// <summary>Gets the length in any <see cref="LengthUnit"/> as a double, <c>emu / constant</c> (<c>emu × dpi / 914,400</c> for pixels).</summary>
    /// <remarks>For the integral units (twip, centipoint, hundredth of a millimeter, master unit) the result is the exact fractional count; use the dedicated methods to round to a whole number. <paramref name="dpi"/> is used, and validated, only for <see cref="LengthUnit.Pixel"/>.</remarks>
    /// <param name="unit">The unit to convert to.</param>
    /// <param name="dpi">The resolution in pixels per inch for <see cref="LengthUnit.Pixel"/>; 96 by default.</param>
    /// <returns>The length in <paramref name="unit"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not defined, or <paramref name="dpi"/> is not finite and positive for pixels.</exception>
    public double To(LengthUnit unit, double dpi = DefaultDpi)
    {
        switch (unit)
        {
            case LengthUnit.Emu:
                return Emu;
            case LengthUnit.Point:
                return ToPoints();
            case LengthUnit.Inch:
                return ToInches();
            case LengthUnit.Centimeter:
                return ToCentimeters();
            case LengthUnit.Millimeter:
                return ToMillimeters();
            case LengthUnit.Pica:
                return ToPicas();
            case LengthUnit.Twip:
                return Emu / (double)EmuPerTwip;
            case LengthUnit.Centipoint:
                return Emu / (double)EmuPerCentipoint;
            case LengthUnit.HundredthMillimeter:
                return Emu / (double)EmuPerHundredthMillimeter;
            case LengthUnit.MasterUnit:
                return Emu / EmuPerMasterUnit;
            case LengthUnit.Pixel:
                return ToPixels(dpi);
            default:
                throw UndefinedUnit(unit);
        }
    }

    /// <summary>Converts the length to page points, the single EMU-to-<see cref="float"/> conversion of scene construction.</summary>
    /// <remarks>Computes <c>emu / 12,700.0</c> in double precision and converts to <see cref="float"/> once, with IEEE 754 round-to-nearest-even (FR-CORE-025).</remarks>
    /// <returns>The length in points as a single-precision number.</returns>
    public float ToPagePoints()
    {
        return (float)(Emu / EmuPerPointDouble);
    }

    /// <summary>Gets the length in whole twips (1/20 point).</summary>
    /// <param name="mode">How a length that is not a whole number of twips is rounded; nearest with ties away from zero by default.</param>
    /// <returns>The number of twips.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public long ToTwips(RoundingMode mode = RoundingMode.NearestAwayFromZero)
    {
        return (long)Rounding.Divide(Emu, EmuPerTwip, mode);
    }

    /// <summary>Gets the length in whole centipoints (1/100 point).</summary>
    /// <param name="mode">How a length that is not a whole number of centipoints is rounded; nearest with ties away from zero by default.</param>
    /// <returns>The number of centipoints.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public long ToCentipoints(RoundingMode mode = RoundingMode.NearestAwayFromZero)
    {
        return (long)Rounding.Divide(Emu, EmuPerCentipoint, mode);
    }

    /// <summary>Gets the length in whole hundredths of a millimeter.</summary>
    /// <param name="mode">How a length that is not a whole number of hundredths of a millimeter is rounded; nearest with ties away from zero by default.</param>
    /// <returns>The number of hundredths of a millimeter.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public long ToHundredthsOfMillimeter(RoundingMode mode = RoundingMode.NearestAwayFromZero)
    {
        return (long)Rounding.Divide(Emu, EmuPerHundredthMillimeter, mode);
    }

    /// <summary>Gets the length in whole PPT master units (1/576 inch, 1,587.5 EMU).</summary>
    /// <remarks>The quotient <c>emu × 2 / 3,175</c> is computed exactly in 128 bits and rounded once with <paramref name="mode"/>.</remarks>
    /// <param name="mode">How a length that is not a whole number of master units is rounded; nearest with ties away from zero by default.</param>
    /// <returns>The number of master units.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not defined.</exception>
    public long ToMasterUnits(RoundingMode mode = RoundingMode.NearestAwayFromZero)
    {
        return (long)Rounding.Divide((Int128)Emu * 2, TwiceEmuPerMasterUnit, mode);
    }

    /// <summary>Multiplies a length by a factor in double precision and rounds to the nearest EMU with ties away from zero.</summary>
    /// <param name="left">The length.</param>
    /// <param name="right">The factor.</param>
    /// <returns>The product.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="right"/> is NaN or infinite, or the product does not fit in 64 bits of EMU.</exception>
    public static Length operator *(Length left, double right)
    {
        RequireFinite(right, nameof(right));
        return new Length(Rounding.ToInt64(left.Emu * right, nameof(right)));
    }

    /// <summary>Divides a length by a divisor in double precision and rounds to the nearest EMU with ties away from zero.</summary>
    /// <param name="left">The length.</param>
    /// <param name="right">The divisor.</param>
    /// <returns>The quotient.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="right"/> is NaN, infinite or zero, or the quotient does not fit in 64 bits of EMU.</exception>
    public static Length operator /(Length left, double right)
    {
        RequireFinite(right, nameof(right));
        if (right == 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(right), right, "The divisor must not be zero.");
        }

        return new Length(Rounding.ToInt64(left.Emu / right, nameof(right)));
    }

    private static void ValidateDpi(double dpi)
    {
        if (!double.IsFinite(dpi) || dpi <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "The DPI must be a finite number greater than zero.");
        }
    }

    private static void RequireFinite(double factor, string paramName)
    {
        if (!double.IsFinite(factor))
        {
            throw new ArgumentOutOfRangeException(paramName, factor, "The factor must be a finite number.");
        }
    }

    private static ArgumentOutOfRangeException UndefinedUnit(LengthUnit unit)
    {
        return new ArgumentOutOfRangeException(
            nameof(unit),
            unit,
            string.Create(CultureInfo.InvariantCulture, $"The length unit {(int)unit} is not defined."));
    }
}
