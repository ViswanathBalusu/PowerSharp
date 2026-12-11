// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Colors;

// Writing a ColorF as text (FR-CORE-213). Every form is ASCII and culture-invariant: the digits are produced by hand,
// never through the current culture, and 8-bit components are quantized with the single rule of FR-CORE-198.

/// <summary>Text forms of colors (spec 04 section 3.4).</summary>
public static partial class ColorText
{
    /// <summary>The length of the longest text <see cref="TryFormat"/> writes, <c>rgb(255 255 255 / 0.999)</c>.</summary>
    public const int MaxFormattedLength = 24;

    private const string UpperHex = "0123456789ABCDEF";
    private const string LowerHex = "0123456789abcdef";
    private const int AlphaScale = 1000;

    /// <summary>Writes a color in one of the forms of <see cref="ColorTextFormat"/> (FR-CORE-213).</summary>
    /// <param name="color">The color. Components are clamped to [0, 1], NaN counts as 0, and 8-bit components use <see cref="Quantization.ToByte(float)"/>.</param>
    /// <param name="format">The text form.</param>
    /// <returns>The text, for example <c>4472C4</c>, <c>4472C480</c>, <c>#4472c4</c>, <c>#4472c480</c>, <c>rgb(68 114 196 / 0.502)</c> or <c>#4472c4</c> for VML.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined member.</exception>
    public static string Format(ColorF color, ColorTextFormat format)
    {
        Span<char> buffer = stackalloc char[MaxFormattedLength];
        int length = Write(color, format, buffer);
        return new string(buffer[..length]);
    }

    /// <summary>Writes a color into a caller-supplied buffer without allocating (FR-CORE-213).</summary>
    /// <param name="color">The color, interpreted as in <see cref="Format(ColorF, ColorTextFormat)"/>.</param>
    /// <param name="format">The text form.</param>
    /// <param name="destination">The buffer. <see cref="MaxFormattedLength"/> characters always suffice.</param>
    /// <param name="charsWritten">The number of characters written, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined member.</exception>
    public static bool TryFormat(ColorF color, ColorTextFormat format, Span<char> destination, out int charsWritten)
    {
        Span<char> buffer = stackalloc char[MaxFormattedLength];
        int length = Write(color, format, buffer);
        if (length > destination.Length)
        {
            charsWritten = 0;
            return false;
        }

        buffer[..length].CopyTo(destination);
        charsWritten = length;
        return true;
    }

    // Writes into a buffer of MaxFormattedLength characters and returns the length.
    private static int Write(ColorF color, ColorTextFormat format, Span<char> buffer)
    {
        var value = Quantization.ToRgba32(color);
        switch (format)
        {
            case ColorTextFormat.Hex6:
                return WriteHex(buffer, 0, value, false, UpperHex);
            case ColorTextFormat.Hex8:
                return WriteHex(buffer, 0, value, true, UpperHex);
            case ColorTextFormat.CssHex:
                buffer[0] = '#';
                return WriteHex(buffer, 1, value, value.A < byte.MaxValue, LowerHex);
            case ColorTextFormat.Vml:
                buffer[0] = '#';
                return WriteHex(buffer, 1, value, false, LowerHex);
            case ColorTextFormat.CssRgb:
                return WriteCssRgb(buffer, value, color.A);
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, "The format must be a defined ColorTextFormat.");
        }
    }

    private static int WriteHex(Span<char> buffer, int start, Rgba32 value, bool withAlpha, string digits)
    {
        int length = start;
        length = WriteByte(buffer, length, value.R, digits);
        length = WriteByte(buffer, length, value.G, digits);
        length = WriteByte(buffer, length, value.B, digits);
        if (withAlpha)
        {
            length = WriteByte(buffer, length, value.A, digits);
        }

        return length;
    }

    private static int WriteByte(Span<char> buffer, int index, byte value, string digits)
    {
        buffer[index] = digits[value >> 4];
        buffer[index + 1] = digits[value & 0xF];
        return index + 2;
    }

    private static int WriteCssRgb(Span<char> buffer, Rgba32 value, float alpha)
    {
        int length = 0;
        buffer[length++] = 'r';
        buffer[length++] = 'g';
        buffer[length++] = 'b';
        buffer[length++] = '(';
        length = WriteDecimal(buffer, length, value.R);
        buffer[length++] = ' ';
        length = WriteDecimal(buffer, length, value.G);
        buffer[length++] = ' ';
        length = WriteDecimal(buffer, length, value.B);
        buffer[length++] = ' ';
        buffer[length++] = '/';
        buffer[length++] = ' ';
        length = WriteAlpha(buffer, length, alpha);
        buffer[length++] = ')';
        return length;
    }

    // The alpha as a number in [0, 1] with at most three decimals and no trailing zeros: 0, 0.5, 0.502, 1. A thousandth
    // is finer than half an 8-bit step (1 / 510), so every 8-bit alpha reads back to the same byte.
    private static int WriteAlpha(Span<char> buffer, int index, float alpha)
    {
        int thousandths = 0;
        if (alpha > 0f)
        {
            thousandths = alpha >= 1f ? AlphaScale : (int)Math.Round(alpha * (double)AlphaScale, MidpointRounding.AwayFromZero);
        }

        if (thousandths >= AlphaScale)
        {
            buffer[index] = '1';
            return index + 1;
        }

        buffer[index] = '0';
        if (thousandths == 0)
        {
            return index + 1;
        }

        buffer[index + 1] = '.';
        int length = index + 2;
        buffer[length++] = (char)('0' + (thousandths / 100));
        int rest = thousandths % 100;
        if (rest == 0)
        {
            return length;
        }

        buffer[length++] = (char)('0' + (rest / 10));
        if (rest % 10 != 0)
        {
            buffer[length++] = (char)('0' + (rest % 10));
        }

        return length;
    }

    private static int WriteDecimal(Span<char> buffer, int index, byte value)
    {
        int length = index;
        if (value >= 100)
        {
            buffer[length++] = (char)('0' + (value / 100));
            buffer[length++] = (char)('0' + (value / 10 % 10));
        }
        else if (value >= 10)
        {
            buffer[length++] = (char)('0' + (value / 10));
        }

        buffer[length++] = (char)('0' + (value % 10));
        return length;
    }
}
