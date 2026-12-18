// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// The one place that turns numbers into XPS markup text (spec 28 section 6.8, FR-XPS-020, FR-XPS-023, FR-XPS-031): culture-invariant, no
/// exponent, no trailing zeros, no leading <c>+</c> and no negative zero, so that the same number gives the same bytes on every machine.
/// </summary>
/// <remarks>
/// <para>
/// <b>Precision.</b> Lengths and coordinates are rounded to <see cref="CoordinateDecimals"/> (1/10,000) and matrix members to
/// <see cref="MatrixDecimals"/> (1/1,000,000) fractional digits. The tie goes away from zero. The arithmetic is done with <see cref="decimal"/>
/// on the 15 significant digits of the <see cref="double"/>, so that the result does not depend on binary rounding of an intermediate value
/// (540 points × 4/3 is exactly <c>720</c>).
/// </para>
/// <para>
/// <b>Bounds.</b> A value is finite and at most <see cref="MaxMagnitude"/> in magnitude; the bound keeps the decimal arithmetic far from its
/// range. A value outside is a defect of the caller, so the methods throw <see cref="ArgumentException"/> instead of writing a number that a
/// consumer could not read back.
/// </para>
/// </remarks>
internal static class XpsNumberFormat
{
    /// <summary>The fractional digits of a coordinate, length or XPS-unit size: one ten-thousandth (FR-XPS-023).</summary>
    public const int CoordinateDecimals = 4;

    /// <summary>The fractional digits of a matrix member: one millionth (spec 28 section 6.8).</summary>
    public const int MatrixDecimals = 6;

    /// <summary>The largest magnitude that a formatted value has, in the unit of the value.</summary>
    public const double MaxMagnitude = 1e9;

    /// <summary>The <c>RenderTransform</c> of the root canvas of every page: points to XPS units, written exactly as FR-XPS-020 gives it.</summary>
    public const string PointsToUnitsTransform = "1.33333,0,0,1.33333,0,0";

    /// <summary>The length of one point in XPS units (1/96 inch): 4/3.</summary>
    private const decimal UnitsPerPointNumerator = 4m;

    private const decimal UnitsPerPointDenominator = 3m;

    /// <summary>
    /// Converts a length in points to XPS units (1/96 inch, points × 4/3) and formats it with <see cref="CoordinateDecimals"/> fractional
    /// digits. <c>FixedPage</c> and <c>PageContent</c> sizes both come from here, so they cannot differ in the last digit.
    /// </summary>
    /// <param name="points">The length in points, finite and above zero; 540 gives <c>720</c>, 595.28 gives <c>793.7067</c>.</param>
    /// <returns>The text of the length in XPS units.</returns>
    /// <exception cref="ArgumentException"><paramref name="points"/> is not finite, not above zero or above <see cref="MaxMagnitude"/>.</exception>
    public static string Units(double points)
    {
        if (!double.IsFinite(points) || points <= 0 || points > MaxMagnitude)
        {
            throw new ArgumentException("A page size is above zero and at most 1e9 points; the value was " + points.ToString("R", CultureInfo.InvariantCulture) + ".", nameof(points));
        }

        // Multiplying before dividing keeps 540 × 4 / 3 exactly 720.
        decimal units = Math.Round((decimal)points * UnitsPerPointNumerator / UnitsPerPointDenominator, CoordinateDecimals, MidpointRounding.AwayFromZero);
        return Format(units, CoordinateDecimals);
    }

    /// <summary>Formats a coordinate or length in points, rounded to <see cref="CoordinateDecimals"/> fractional digits (FR-XPS-023).</summary>
    /// <param name="value">The value; finite and at most <see cref="MaxMagnitude"/> in magnitude.</param>
    /// <returns>For example <c>12.3457</c> for 12.34567, <c>-3</c> for -3.00004 and <c>0</c> for -0.00001.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is not finite or too large.</exception>
    public static string Coordinate(double value)
    {
        return Round(value, CoordinateDecimals);
    }

    /// <summary>Formats a matrix member, rounded to <see cref="MatrixDecimals"/> fractional digits (spec 28 section 6.8).</summary>
    /// <param name="value">The value; finite and at most <see cref="MaxMagnitude"/> in magnitude.</param>
    /// <returns>For example <c>1.333333</c> for 4/3 and <c>0</c> for 1e-9.</returns>
    /// <exception cref="ArgumentException"><paramref name="value"/> is not finite or too large.</exception>
    public static string Matrix(double value)
    {
        return Round(value, MatrixDecimals);
    }

    /// <summary>Formats a <c>RenderTransform</c> value (FR-XPS-021): the six members <c>m11,m12,m21,m22,m31,m32</c> separated by commas.</summary>
    /// <param name="m11">The horizontal scale.</param>
    /// <param name="m12">The vertical shear.</param>
    /// <param name="m21">The horizontal shear.</param>
    /// <param name="m22">The vertical scale.</param>
    /// <param name="m31">The horizontal translation, in the unit of the content.</param>
    /// <param name="m32">The vertical translation, in the unit of the content.</param>
    /// <returns>For example <c>1,0,0,1,10,20.5</c>.</returns>
    /// <exception cref="ArgumentException">A member is not finite or too large.</exception>
    public static string Matrix(double m11, double m12, double m21, double m22, double m31, double m32)
    {
        return string.Join(',', Matrix(m11), Matrix(m12), Matrix(m21), Matrix(m22), Matrix(m31), Matrix(m32));
    }

    /// <summary>
    /// Tells whether a matrix is the identity once its members are rounded as they are written: a canvas with such a transform leaves the
    /// attribute out (FR-XPS-031).
    /// </summary>
    /// <param name="m11">The horizontal scale.</param>
    /// <param name="m12">The vertical shear.</param>
    /// <param name="m21">The horizontal shear.</param>
    /// <param name="m22">The vertical scale.</param>
    /// <param name="m31">The horizontal translation.</param>
    /// <param name="m32">The vertical translation.</param>
    /// <returns><see langword="true"/> when the text of the matrix is <c>1,0,0,1,0,0</c>.</returns>
    /// <exception cref="ArgumentException">A member is not finite or too large.</exception>
    public static bool IsIdentity(double m11, double m12, double m21, double m22, double m31, double m32)
    {
        return string.Equals(Matrix(m11, m12, m21, m22, m31, m32), "1,0,0,1,0,0", StringComparison.Ordinal);
    }

    private static string Round(double value, int decimals)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > MaxMagnitude)
        {
            throw new ArgumentException("A number in the markup is finite and at most 1e9 in magnitude; the value was " + value.ToString("R", CultureInfo.InvariantCulture) + ".", nameof(value));
        }

        return Format(Math.Round((decimal)value, decimals, MidpointRounding.AwayFromZero), decimals);
    }

    // "0.####" / "0.######": no trailing zeros. A decimal keeps the sign of a rounded zero, which would print as "-0".
    private static string Format(decimal value, int decimals)
    {
        if (value == 0m)
        {
            return "0";
        }

        return value.ToString(decimals == CoordinateDecimals ? "0.####" : "0.######", CultureInfo.InvariantCulture);
    }
}
