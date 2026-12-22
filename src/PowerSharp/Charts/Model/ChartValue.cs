// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Charts;

/// <summary>What a value of a chart is.</summary>
public enum ChartValueKind
{
    /// <summary>There is no value.</summary>
    Blank = 0,

    /// <summary>A number.</summary>
    Number = 1,

    /// <summary>A text.</summary>
    Text = 2,

    /// <summary>An error of the workbook, such as <c>#N/A</c>.</summary>
    Error = 3,
}

/// <summary>One value of a dimension of a series (spec 16 section 3.5).</summary>
/// <param name="Kind">What the value is.</param>
/// <param name="Number">The number, or 0 for another kind.</param>
/// <param name="Text">The text, or the token of the error, or <see langword="null"/>.</param>
/// <param name="FormatCode">The number format of the value itself, or <see langword="null"/> when that of the dimension applies.</param>
public readonly record struct ChartValue(ChartValueKind Kind, double Number, string? Text, string? FormatCode)
{
    /// <summary>Gets the value of a point without one.</summary>
    public static ChartValue Blank => default;

    /// <summary>Makes a number.</summary>
    /// <param name="value">The number.</param>
    /// <param name="formatCode">Its number format, or <see langword="null"/>.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite.</exception>
    public static ChartValue FromNumber(double value, string? formatCode = null)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value of a chart must be a finite number.");
        }

        return new ChartValue(ChartValueKind.Number, value, null, formatCode);
    }

    /// <summary>Makes a text.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static ChartValue FromText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ChartValue(ChartValueKind.Text, 0, value, null);
    }

    /// <summary>Returns the text, or the number in the invariant culture without its format, or an empty string for a blank.</summary>
    /// <returns>The value as text.</returns>
    public override string ToString()
    {
        return Kind == ChartValueKind.Number ? Number.ToString(CultureInfo.InvariantCulture) : Text ?? string.Empty;
    }
}
