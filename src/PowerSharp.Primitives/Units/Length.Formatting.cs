// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Primitives;

// Text forms of Length (FR-CORE-007, FR-CORE-008). The forms are culture-invariant, ASCII and allocation-free for
// TryFormat; ToString allocates only the result string.
//
// Format strings (case-sensitive; the provider is ignored):
//   ""  or "G"   the general form, "914400 EMU"
//   "E"          the EMU as an integer, "914400"
//   "pt" "in" "cm" "mm" "pc" "px"
//                the value in that unit followed by the lowercase unit, at most 6 decimals, ties away from zero,
//                trailing zeros removed: "72pt", "12.5pt", "1in"; px is 1/96 inch
//   unit + digit the same with at most that many decimals (0 to 9): "pt2" writes 12.34567pt as "12.35pt"
//
// The forms other than "G" are the length literals of spec 04 section 6.13, so parsing them (T04.01.08) returns the
// original value when the decimals are not truncated.
public readonly partial record struct Length : ISpanFormattable, IUtf8SpanFormattable
{
    /// <summary>The decimals written for a unit format without a decimal-count suffix; six round-trip every EMU in every unit.</summary>
    private const int DefaultUnitDecimals = 6;

    /// <summary>Returns the general form of the length, its EMU and the unit, for example <c>"914400 EMU"</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        return UnitText.ToAsciiString(text.Slice(0, Render(text, default)));
    }

    /// <summary>Formats the length with a format string.</summary>
    /// <param name="format">The format string: <see langword="null"/>, empty or "G" (<c>"914400 EMU"</c>), "E" (the EMU integer), or one of "pt", "in", "cm", "mm", "pc" and "px" with an optional decimal count from 0 to 9 ("pt2").</param>
    /// <param name="formatProvider">Ignored: the text never depends on a culture.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        Span<byte> text = stackalloc byte[UnitText.MaxLength];
        return UnitText.ToAsciiString(text.Slice(0, Render(text, format)));
    }

    /// <summary>Tries to format the length as UTF-16 text.</summary>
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

    /// <summary>Tries to format the length as UTF-8 text.</summary>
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
        if (format.IsEmpty || format is "G")
        {
            int length = InvariantFormat.FormatInt64(Emu, buffer);
            " EMU"u8.CopyTo(buffer.Slice(length));
            return length + 4;
        }

        if (format is "E")
        {
            return InvariantFormat.FormatInt64(Emu, buffer);
        }

        if (format.Length >= 2 && TryGetUnit(format.Slice(0, 2), out long divisor, out ReadOnlySpan<byte> suffix)
            && UnitText.TryParseDecimals(format.Slice(2), DefaultUnitDecimals, out int decimals))
        {
            return UnitText.WriteQuotient(buffer, Emu, divisor, decimals, suffix);
        }

        throw UnitText.InvalidFormat(format, nameof(Length));
    }

    private static bool TryGetUnit(ReadOnlySpan<char> token, out long divisor, out ReadOnlySpan<byte> suffix)
    {
        switch (token)
        {
            case "pt":
                divisor = EmuPerPoint;
                suffix = "pt"u8;
                return true;
            case "in":
                divisor = EmuPerInch;
                suffix = "in"u8;
                return true;
            case "cm":
                divisor = EmuPerCentimeter;
                suffix = "cm"u8;
                return true;
            case "mm":
                divisor = EmuPerMillimeter;
                suffix = "mm"u8;
                return true;
            case "pc":
                divisor = EmuPerPica;
                suffix = "pc"u8;
                return true;
            case "px":
                divisor = EmuPerPixelAt96Dpi;
                suffix = "px"u8;
                return true;
            default:
                divisor = 0;
                suffix = default;
                return false;
        }
    }
}
