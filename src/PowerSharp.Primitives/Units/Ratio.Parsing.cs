// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives;

// Parsing of the ratio literals of spec 04 section 6.13 (FR-CORE-063) for API callers. The accepted text is
// everything Ratio.ToString produces: "12.5%", "100%", "-3.333%".
//
//   ratio-literal = number                  (a fraction of a whole: 0.75 is 75%; no '+', digits on both sides of a point)
//                 / number "%"              (no space before the percent sign)
//   number        = [ "-" / "+" ] ( 1*DIGIT [ "." *DIGIT ] / "." 1*DIGIT )
//
// The value is the exact decimal product rounded to the nearest 1/100,000, ties away from zero. The range is not
// limited to 0 to 100%: values are kept as written (the 0 to 1 guard of agent operations is applied by the caller).
// Leading and trailing XML whitespace is ignored. The provider is ignored.
public readonly partial record struct Ratio : ISpanParsable<Ratio>
{
    /// <summary>Parses a ratio literal.</summary>
    /// <param name="s">The text, for example <c>"12.5%"</c> or <c>"0.125"</c>.</param>
    /// <returns>The ratio, rounded to the nearest unit with ties away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a ratio literal or does not fit in 32 bits of 1/100,000; the message names the position of the offending character.</exception>
    public static Ratio Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>Parses a ratio literal.</summary>
    /// <param name="s">The text, for example <c>"12.5%"</c> or <c>"0.125"</c>.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The ratio, rounded to the nearest unit with ties away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a ratio literal or does not fit in 32 bits of 1/100,000; the message names the position of the offending character.</exception>
    public static Ratio Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses a ratio literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The ratio, rounded to the nearest unit with ties away from zero.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a ratio literal or does not fit in 32 bits of 1/100,000; the message names the position of the offending character.</exception>
    public static Ratio Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (UnitParsing.TryParseRatio(s, out Ratio result, out UnitParseError error))
        {
            return result;
        }

        throw UnitParsing.CreateException(s, nameof(Ratio), error);
    }

    /// <summary>Tries to parse a ratio literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The ratio, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a ratio literal that fits in 32 bits of 1/100,000.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Ratio result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return UnitParsing.TryParseRatio(s.AsSpan(), out result, out _);
    }

    /// <summary>Tries to parse a ratio literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The ratio, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a ratio literal that fits in 32 bits of 1/100,000.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Ratio result)
    {
        return UnitParsing.TryParseRatio(s, out result, out _);
    }
}
