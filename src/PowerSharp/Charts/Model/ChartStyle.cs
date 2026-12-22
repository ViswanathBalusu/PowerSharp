// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Charts;

/// <summary>A numbered chart style (<c>c:style</c>, ECMA-376 Part 1 §21.2.2.203; <c>c14:style</c> is the number plus 100). It decides the automatic formatting of the chart (spec 16 section 6.2).</summary>
public readonly record struct ChartStyle
{
    // The distance from the default, so that default(ChartStyle) is Default.
    private readonly int _offset;

    /// <summary>Initializes a style.</summary>
    /// <param name="number">The number, from 1 to 48.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is not from 1 to 48.</exception>
    public ChartStyle(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 48);
        _offset = number - 2;
    }

    /// <summary>Gets the style of a chart that names none: 2.</summary>
    public static ChartStyle Default => default;

    /// <summary>Gets the number, from 1 to 48.</summary>
    public int Number => _offset + 2;

    /// <summary>Returns the number.</summary>
    /// <returns>The number as text.</returns>
    public override string ToString()
    {
        return Number.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Makes a style of a number of a file.</summary>
    /// <param name="value">The value of <c>c:style</c> or <c>c14:style</c>.</param>
    /// <param name="isOffice2010">Whether it is <c>c14:style</c>, which is 100 higher.</param>
    /// <param name="style">The style, or <see cref="Default"/>.</param>
    /// <returns><see langword="false"/> when the value is out of range.</returns>
    internal static bool TryFromFile(int value, bool isOffice2010, out ChartStyle style)
    {
        long number = isOffice2010 ? value - 100L : value;
        bool isValid = number is >= 1 and <= 48;
        style = isValid ? new ChartStyle((int)number) : Default;
        return isValid;
    }
}
