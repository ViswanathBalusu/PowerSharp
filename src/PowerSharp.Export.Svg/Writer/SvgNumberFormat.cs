// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Formats the numbers of an SVG document (spec 29 FR-SVG-018): culture-invariant, with a fixed maximum number of fractional digits, without
/// an exponent and without trailing zeros.
/// </summary>
/// <remarks>
/// <para>
/// A value below 1e15 in magnitude is read as the decimal number of its 15 significant digits (so <c>0.1 + 0.2</c> is <c>0.3</c>, as the
/// reader of the file expects) and rounded to <c>decimals</c> fractional digits with a tie away from zero (<c>0.125</c> at two digits is
/// <c>0.13</c>, <c>-2.5</c> at none is <c>-3</c>); this does not depend on how the runtime formats a double. A larger value has no fractional
/// digits worth keeping and is written as the integer of its exact value. The digits are then cut after the last one that is not <c>0</c>, and so is the decimal point
/// when nothing follows it. <c>1.5000</c> is written <c>1.5</c>, <c>2.0</c> is <c>2</c>, <c>0.0004</c> at three digits is <c>0</c>. A negative
/// value that rounds to zero is written <c>0</c>, never <c>-0</c>, so that a tiny negative coordinate does not change the bytes of the file
/// (FR-SVG-004). There is no leading <c>+</c> and no thousands separator, and the decimal separator is always <c>.</c>.
/// </para>
/// <para>NaN and the infinities have no SVG form and are refused; the display list holds finite numbers only.</para>
/// </remarks>
internal static class SvgNumberFormat
{
    /// <summary>The number of fractional digits of the entries of a matrix (FR-SVG-018).</summary>
    public const int MatrixDecimals = 6;

    /// <summary>The largest number of fractional digits that <see cref="Format"/> accepts.</summary>
    public const int MaxDecimals = 15;

    // Below this magnitude a double is converted to decimal, which keeps 15 significant digits.
    private const double DecimalLimit = 1e15;

    // "F0" to "F15", built once so that a number is formatted without building its format string.
    private static readonly string[] s_formats = BuildFormats();

    /// <summary>Formats a number.</summary>
    /// <param name="value">The number; finite.</param>
    /// <param name="decimals">The largest number of fractional digits, 0 to <see cref="MaxDecimals"/>.</param>
    /// <returns>The shortest text of the rounded value that has no exponent: digits, an optional <c>-</c> and an optional <c>.</c> with digits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite, or <paramref name="decimals"/> is outside the range.</exception>
    public static string Format(double value, int decimals)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "An SVG number is finite.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(decimals, MaxDecimals);

        string text;
        if (Math.Abs(value) < DecimalLimit)
        {
            // decimal arithmetic: the value as its 15 significant digits, rounded to the digits asked for with a tie away from zero.
            decimal rounded = Math.Round((decimal)value, decimals, MidpointRounding.AwayFromZero);
            text = rounded.ToString(s_formats[decimals], CultureInfo.InvariantCulture);
        }
        else
        {
            // Beyond 1e15 a double holds few or no fractional digits; the integer digits of the exact value are written.
            text = value.ToString(s_formats[0], CultureInfo.InvariantCulture);
        }

        return Trim(text);
    }

    /// <summary>Formats an entry of a matrix: <see cref="MatrixDecimals"/> fractional digits.</summary>
    /// <param name="value">The entry; finite.</param>
    /// <returns>The text of the entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite.</exception>
    public static string FormatMatrixEntry(double value)
    {
        return Format(value, MatrixDecimals);
    }

    /// <summary>Formats a matrix as the value of a transform attribute: <c>matrix(a b c d e f)</c> with <see cref="MatrixDecimals"/> fractional digits per entry.</summary>
    /// <param name="a">The entry a (x scale).</param>
    /// <param name="b">The entry b.</param>
    /// <param name="c">The entry c.</param>
    /// <param name="d">The entry d (y scale).</param>
    /// <param name="e">The entry e (x translation).</param>
    /// <param name="f">The entry f (y translation).</param>
    /// <returns>The text of the value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An entry is not finite.</exception>
    public static string FormatMatrix(double a, double b, double c, double d, double e, double f)
    {
        return string.Concat(
            "matrix(",
            FormatMatrixEntry(a),
            " ",
            FormatMatrixEntry(b),
            " ",
            FormatMatrixEntry(c),
            " ",
            FormatMatrixEntry(d),
            " ",
            FormatMatrixEntry(e),
            " ",
            FormatMatrixEntry(f),
            ")");
    }

    // Cuts the trailing zeros of the fraction and the point, and turns "-0" into "0".
    private static string Trim(string text)
    {
        int point = text.IndexOf('.', StringComparison.Ordinal);
        int end = text.Length;
        if (point >= 0)
        {
            while (text[end - 1] == '0')
            {
                end--;
            }

            if (end - 1 == point)
            {
                end = point;
            }
        }

        if (end == 2 && text[0] == '-' && text[1] == '0')
        {
            return "0";
        }

        return end == text.Length ? text : text[..end];
    }

    private static string[] BuildFormats()
    {
        string[] formats = new string[MaxDecimals + 1];
        for (int i = 0; i < formats.Length; i++)
        {
            formats[i] = "F" + i.ToString(CultureInfo.InvariantCulture);
        }

        return formats;
    }
}
