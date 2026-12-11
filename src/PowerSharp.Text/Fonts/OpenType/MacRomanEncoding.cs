// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// The Mac OS Roman character set (OpenType <c>name</c> and <c>cmap</c> platform 1, encoding 0; chapter 12 section 6.1.2 and
/// FR-LYT-008): a built-in table, so that no code page provider is needed. Bytes 0x00 to 0x7F are ASCII; 0x80 to 0xFF are
/// the Apple mapping, with 0xDB as the euro sign (U+20AC, as in Mac OS 8.5 and later) and 0xF0 as the Apple logo (U+F8FF).
/// </summary>
internal static class MacRomanEncoding
{
    private static readonly char[] s_highHalf =
    [
        'Ä', 'Å', 'Ç', 'É', 'Ñ', 'Ö', 'Ü', 'á', 'à', 'â', 'ä', 'ã', 'å', 'ç', 'é', 'è',
        'ê', 'ë', 'í', 'ì', 'î', 'ï', 'ñ', 'ó', 'ò', 'ô', 'ö', 'õ', 'ú', 'ù', 'û', 'ü',
        '†', '°', '¢', '£', '§', '•', '¶', 'ß', '®', '©', '™', '´', '¨', '≠', 'Æ', 'Ø',
        '∞', '±', '≤', '≥', '¥', 'µ', '∂', '∑', '∏', 'π', '∫', 'ª', 'º', 'Ω', 'æ', 'ø',
        '¿', '¡', '¬', '√', 'ƒ', '≈', '∆', '«', '»', '…', ' ', 'À', 'Ã', 'Õ', 'Œ', 'œ',
        '–', '—', '“', '”', '‘', '’', '÷', '◊', 'ÿ', 'Ÿ', '⁄', '€', '‹', '›', 'ﬁ', 'ﬂ',
        '‡', '·', '‚', '„', '‰', 'Â', 'Ê', 'Á', 'Ë', 'È', 'Í', 'Î', 'Ï', 'Ì', 'Ó', 'Ô',
        '', 'Ò', 'Ú', 'Û', 'Ù', 'ı', 'ˆ', '˜', '¯', '˘', '˙', '˚', '¸', '˝', '˛', 'ˇ',
    ];

    private static readonly uint[] s_reverseKeys = BuildReverseKeys();

    /// <summary>Gets the character of a byte.</summary>
    /// <param name="value">The byte.</param>
    /// <returns>The Unicode character, a BMP character that is never a surrogate.</returns>
    public static char ToChar(byte value)
    {
        return value < 0x80 ? (char)value : s_highHalf[value - 0x80];
    }

    /// <summary>Decodes bytes.</summary>
    /// <param name="bytes">The Mac OS Roman bytes.</param>
    /// <returns>The text; one character per byte.</returns>
    public static string GetString(ReadOnlySpan<byte> bytes)
    {
        return string.Create(bytes.Length, bytes, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = ToChar(source[i]);
            }
        });
    }

    /// <summary>Finds the byte of a code point.</summary>
    /// <param name="codePoint">The Unicode code point.</param>
    /// <param name="value">The byte, or 0 when Mac OS Roman has no such character.</param>
    /// <returns><see langword="true"/> when the character exists in the set.</returns>
    public static bool TryGetByte(int codePoint, out byte value)
    {
        if ((uint)codePoint < 0x80)
        {
            value = (byte)codePoint;
            return true;
        }

        value = 0;
        if (codePoint is < 0x80 or > 0xFFFF)
        {
            return false;
        }

        // The keys are code point << 8 | byte, sorted; the first key that is not below code point << 8 is the candidate.
        uint low = (uint)codePoint << 8;
        int index = Array.BinarySearch(s_reverseKeys, low);
        if (index < 0)
        {
            index = ~index;
        }

        if (index < s_reverseKeys.Length && (s_reverseKeys[index] >> 8) == (uint)codePoint)
        {
            value = (byte)(s_reverseKeys[index] & 0xFF);
            return true;
        }

        return false;
    }

    private static uint[] BuildReverseKeys()
    {
        var list = new List<uint>(s_highHalf.Length);
        for (int i = 0; i < s_highHalf.Length; i++)
        {
            list.Add(((uint)s_highHalf[i] << 8) | (uint)(0x80 + i));
        }

        list.Sort();
        return [.. list];
    }
}
