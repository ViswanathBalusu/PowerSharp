// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Import.Html;

/// <summary>
/// The rules for parsing a legacy colour value of the HTML Living Standard (section 2.3.5, "Colors"), which the <c>color</c> attribute of <c>font</c> and the
/// <c>bgcolor</c> and <c>text</c> attributes use. They accept almost any string: a named color, <c>#rgb</c>, or a hexadecimal number that is made to fit by
/// replacing the characters that are not hexadecimal digits with zeros and by cutting the components down.
/// </summary>
internal static class LegacyColors
{
    private const int MaxLength = 128;

    /// <summary>Parses a legacy colour value.</summary>
    /// <param name="input">The value of the attribute.</param>
    /// <param name="color">The color, black unless the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> for the empty string and for <c>transparent</c>, else <see langword="true"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> input, out Rgb24 color)
    {
        color = default;
        if (input.IsEmpty)
        {
            return false;
        }

        ReadOnlySpan<char> trimmed = TrimWhitespace(input);
        if (trimmed.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (CssColors.TryGetNamed(trimmed.ToString(), out color))
        {
            return true;
        }

        if (trimmed.Length == 4 && trimmed[0] == '#' && IsHex(trimmed[1]) && IsHex(trimmed[2]) && IsHex(trimmed[3]))
        {
            color = new Rgb24((byte)(HexValue(trimmed[1]) * 17), (byte)(HexValue(trimmed[2]) * 17), (byte)(HexValue(trimmed[3]) * 17));
            return true;
        }

        // Code points above U+FFFF become "00"; every other character is one UTF-16 unit already. The text is cut to 128 characters, a leading # is removed, and any
        // character that is not a hexadecimal digit becomes 0.
        Span<char> buffer = stackalloc char[MaxLength + 3];
        int length = 0;
        for (int i = 0; i < trimmed.Length && length < MaxLength; i++)
        {
            char c = trimmed[i];
            if (char.IsHighSurrogate(c) && i + 1 < trimmed.Length && char.IsLowSurrogate(trimmed[i + 1]))
            {
                i++;
                buffer[length++] = '0';
                if (length < MaxLength)
                {
                    buffer[length++] = '0';
                }

                continue;
            }

            buffer[length++] = c;
        }

        ReadOnlySpan<char> text = buffer[..length];
        if (!text.IsEmpty && text[0] == '#')
        {
            text = text[1..];
        }

        Span<char> digits = stackalloc char[MaxLength + 3];
        int count = text.Length;
        for (int i = 0; i < count; i++)
        {
            digits[i] = IsHex(text[i]) ? text[i] : '0';
        }

        while (count == 0 || count % 3 != 0)
        {
            digits[count++] = '0';
        }

        int width = count / 3;
        int offset = 0;
        if (width > 8)
        {
            offset = width - 8;
            width = 8;
        }

        // Components are the thirds of the string, each cut to its last 8 digits; leading zeros are dropped together while more than two digits remain.
        int third = count / 3;
        while (width > 2 && digits[offset] == '0' && digits[third + offset] == '0' && digits[(2 * third) + offset] == '0')
        {
            offset++;
            width--;
        }

        if (width > 2)
        {
            width = 2;
        }

        color = new Rgb24(Component(digits, offset, width), Component(digits, third + offset, width), Component(digits, (2 * third) + offset, width));
        return true;
    }

    private static byte Component(ReadOnlySpan<char> digits, int start, int width)
    {
        int value = 0;
        for (int i = 0; i < width; i++)
        {
            value = (value * 16) + HexValue(digits[start + i]);
        }

        return (byte)value;
    }

    private static ReadOnlySpan<char> TrimWhitespace(ReadOnlySpan<char> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && IsAsciiWhitespace(text[start]))
        {
            start++;
        }

        while (end > start && IsAsciiWhitespace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    private static bool IsAsciiWhitespace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\f' or '\r';
    }

    private static bool IsHex(char c)
    {
        return c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
    }

    private static int HexValue(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }
}
