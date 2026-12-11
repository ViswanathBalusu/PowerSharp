// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Primitives;

// Text forms of Angle (FR-CORE-045). The forms are culture-invariant, ASCII and allocation-free for TryFormat.
//
// Format strings (case-sensitive; the provider is ignored):
//   "" or "G"     the default form: degrees with at most five decimals, ties away from zero, trailing zeros removed,
//                 followed by "deg": "45.5deg", "90deg", "-0.00002deg"
//   "deg"+digit   the same with at most that many decimals (0 to 9): "deg1" writes 45.55deg as "45.6deg"
//
// One unit is 1/60,000 degree, so five decimals identify every angle: the form parses back (T04.01.08) to the same value.
public readonly partial record struct Angle : ISpanFormattable, IUtf8SpanFormattable
{
    private const int DefaultDecimals = 5;

    /// <summary>Returns the default form of the angle, degrees followed by "deg", for example <c>"45.5deg"</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        return UnitText.ToAsciiString(text.Slice(0, Render(text, default)));
    }

    /// <summary>Formats the angle with a format string.</summary>
    /// <param name="format">The format string: <see langword="null"/>, empty or "G" (at most five decimals), or "deg" with a decimal count from 0 to 9 ("deg2").</param>
    /// <param name="formatProvider">Ignored: the text never depends on a culture.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        return UnitText.ToAsciiString(text.Slice(0, Render(text, format)));
    }

    /// <summary>Tries to format the angle as UTF-16 text.</summary>
    /// <param name="destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="charsWritten">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="format">The format string; see <see cref="ToString(string?, IFormatProvider?)"/>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        int length = Render(text, format);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), destination, out charsWritten);
    }

    /// <summary>Tries to format the angle as UTF-8 text.</summary>
    /// <param name="utf8Destination">The span that receives the text. It is not written to when it is too small.</param>
    /// <param name="bytesWritten">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <param name="format">The format string; see <see cref="ToString(string?, IFormatProvider?)"/>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="utf8Destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        int length = Render(text, format);
        return InvariantFormat.TryCopyAscii(text.Slice(0, length), utf8Destination, out bytesWritten);
    }

    private int Render(Span<byte> buffer, ReadOnlySpan<char> format)
    {
        int decimals;
        if (format.IsEmpty || format is "G")
        {
            decimals = DefaultDecimals;
        }
        else if (!format.StartsWith("deg", StringComparison.Ordinal)
            || !UnitText.TryParseDecimals(format.Slice(3), DefaultDecimals, out decimals))
        {
            throw UnitText.InvalidFormat(format, nameof(Angle));
        }

        return UnitText.WriteQuotient(buffer, Units, UnitsPerDegree, decimals, "deg"u8);
    }
}
