// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes the values of the chart schema, whatever the culture of the process is (SR-CHM-133). The counterpart of <see cref="ChartSimpleTypes"/>.</summary>
/// <remarks>The unions of an integer and a percentage have the integer form here; <see cref="ConformanceValues"/> gives them the percentage form in Strict output (SR-CHM-032).</remarks>
internal static class ChartValueFormatter
{
    /// <summary>Writes a boolean.</summary>
    /// <param name="value">The value.</param>
    /// <returns><c>1</c> or <c>0</c>.</returns>
    public static string Format(bool value)
    {
        return value ? "1" : "0";
    }

    /// <summary>Writes an integer without leading zeros or a plus sign.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    public static string Format(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a number in the shortest form that gives the same number again.</summary>
    /// <param name="value">The number, which must be finite.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is not finite; a cache leaves such a point out.</exception>
    public static string Format(double value)
    {
        return double.IsFinite(value)
            ? value.ToString("R", CultureInfo.InvariantCulture)
            : throw new ArgumentOutOfRangeException(nameof(value), value, "A chart part holds finite numbers only.");
    }

    /// <summary>Writes a number as <see cref="Format(double)"/> gives it.</summary>
    /// <param name="value">The number.</param>
    /// <param name="utf8">The place for the text, with room for 32 bytes.</param>
    /// <returns>The number of bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite.</exception>
    public static int Format(double value, Span<byte> utf8)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A chart part holds finite numbers only.");
        }

        _ = value.TryFormat(utf8, out int written, "R", CultureInfo.InvariantCulture);
        return written;
    }

    /// <summary>Finds the token of a value.</summary>
    /// <typeparam name="T">The type of the enumeration.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="tokens">The tokens of the enumeration.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value has no token.</exception>
    public static string Format<T>(T value, ImmutableArray<(string Token, T Value)> tokens)
        where T : struct, Enum
    {
        foreach ((string token, T candidate) in tokens)
        {
            if (candidate.Equals(value))
            {
                return token;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(value), value, "The value has no token in the chart schema.");
    }
}
