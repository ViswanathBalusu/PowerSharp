// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives;

// Parsing of the absolute length literals of spec 04 section 6.13 (FR-CORE-010) for API callers. The accepted text is
// everything Length.ToString produces: "914400 EMU", "914400", "72pt", "12.5in" and so on.
//
//   length-literal = integer                (EMU, no '+', no decimal point)
//                  / number *SP unit        unit: emu pt in cm mm pc px, ASCII case-insensitive
//   number         = [ "-" / "+" ] ( 1*DIGIT [ "." *DIGIT ] / "." 1*DIGIT )
//
// The value is the exact decimal product rounded to the nearest EMU, ties away from zero. A percent length ("50%")
// needs a reference dimension and is rejected here. Leading and trailing XML whitespace is ignored. Exponents,
// group separators and non-ASCII digits are rejected. The provider is ignored: the grammar never depends on a culture.
public readonly partial record struct Length : ISpanParsable<Length>
{
    /// <summary>Parses a length literal.</summary>
    /// <param name="s">The text, for example <c>"914400"</c>, <c>"72pt"</c>, <c>"2.54 cm"</c> or <c>"914400 EMU"</c>.</param>
    /// <returns>The length, rounded to the nearest EMU with ties away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not an absolute length literal or does not fit in 64 bits of EMU; the message names the position of the offending character.</exception>
    public static Length Parse(string s)
    {
        return Parse(s, null);
    }

    /// <summary>Parses a length literal.</summary>
    /// <param name="s">The text, for example <c>"914400"</c>, <c>"72pt"</c>, <c>"2.54 cm"</c> or <c>"914400 EMU"</c>.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The length, rounded to the nearest EMU with ties away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not an absolute length literal or does not fit in 64 bits of EMU; the message names the position of the offending character.</exception>
    public static Length Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses a length literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The length, rounded to the nearest EMU with ties away from zero.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not an absolute length literal or does not fit in 64 bits of EMU; the message names the position of the offending character.</exception>
    public static Length Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        if (UnitParsing.TryParseLength(s, out Length result, out UnitParseError error))
        {
            return result;
        }

        throw UnitParsing.CreateException(s, nameof(Length), error);
    }

    /// <summary>Tries to parse a length literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The length, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is an absolute length literal that fits in 64 bits of EMU.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out Length result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return UnitParsing.TryParseLength(s.AsSpan(), out result, out _);
    }

    /// <summary>Tries to parse a length literal.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The length, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is an absolute length literal that fits in 64 bits of EMU.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Length result)
    {
        return UnitParsing.TryParseLength(s, out result, out _);
    }
}
