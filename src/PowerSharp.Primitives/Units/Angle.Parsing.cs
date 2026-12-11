// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives;

// Parsing of the angle literals of spec 04 section 6.13 (FR-CORE-045) for API callers. The accepted text is
// everything Angle.ToString produces: "45.5deg", "90deg", "-0.00002deg".
//
//   angle-literal = number                  (degrees; no '+', digits on both sides of a point)
//                 / number *SP unit         unit: deg rad turn, ASCII case-insensitive
//   number        = [ "-" / "+" ] ( 1*DIGIT [ "." *DIGIT ] / "." 1*DIGIT )
//
// Degrees and turns are exact decimal products rounded to the nearest 1/60,000 degree, ties away from zero. Radians
// are read as the nearest double and converted like Angle.FromRadians. The angle is not normalized. Leading and
// trailing XML whitespace is ignored. The provider is ignored.
public readonly partial record struct Angle : ISpanParsable<Angle>
{
    /// <summary>Parses an angle literal.</summary>
    /// <param name="s">The text, for example <c>"45.5deg"</c>, <c>"90"</c>, <c>"0.25 turn"</c> or <c>"1.5708rad"</c>.</param>
    /// <returns>The angle, rounded to the nearest unit with ties away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not an angle literal or does not fit in 32 bits of 1/60,000 degree; the message names the position of the offending character.</exception>
    public static Angle Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>Parses an angle literal.</summary>
    /// <param name="s">The text, for example <c>"45.5deg"</c>, <c>"90"</c>, <c>"0.25 turn"</c> or <c>"1.5708rad"</c>.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The angle, rounded to the nearest unit with ties away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not an angle literal or does not fit in 32 bits of 1/60,000 degree; the message names the position of the offending character.</exception>
    public static Angle Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses an angle literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The angle, rounded to the nearest unit with ties away from zero.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not an angle literal or does not fit in 32 bits of 1/60,000 degree; the message names the position of the offending character.</exception>
    public static Angle Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (UnitParsing.TryParseAngle(s, out Angle result, out UnitParseError error))
        {
            return result;
        }

        throw UnitParsing.CreateException(s, nameof(Angle), error);
    }

    /// <summary>Tries to parse an angle literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The angle, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is an angle literal that fits in 32 bits of 1/60,000 degree.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Angle result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return UnitParsing.TryParseAngle(s.AsSpan(), out result, out _);
    }

    /// <summary>Tries to parse an angle literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The angle, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is an angle literal that fits in 32 bits of 1/60,000 degree.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Angle result)
    {
        return UnitParsing.TryParseAngle(s, out result, out _);
    }
}
