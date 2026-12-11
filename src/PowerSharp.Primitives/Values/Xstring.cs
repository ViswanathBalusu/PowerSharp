// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    /// <summary>The length of an <c>_xHHHH_</c> escape sequence.</summary>
    private const int XstringEscapeLength = 7;

    /// <summary>The number of characters an escape adds to the character it replaces.</summary>
    private const int XstringEscapeExtraLength = XstringEscapeLength - 1;

    private const int XstringStackLimit = 256;

    /// <summary>
    /// Decodes an <c>ST_Xstring</c>: every <c>_xHHHH_</c> sequence (an underscore, a lower-case 'x', four hexadecimal
    /// digits of either case and an underscore) becomes the UTF-16 code unit it names (FR-CORE-285, SR-CORE-046).
    /// </summary>
    /// <param name="s">The text exactly as it is in the XML, after the XML parser has resolved entities. Nothing is trimmed (ST_Xstring is <c>xsd:string</c>).</param>
    /// <returns>
    /// Always <see cref="ValueParseStatus.Ok"/> without a diagnostic code: text that is not an escape, including
    /// malformed ones such as "_x00G1_" or "_x41_", stays literal. The decoder is a single left-to-right pass and never
    /// decodes its own output, so "_x005F_x0041_" decodes to "_x0041_". An escape that names a surrogate code unit
    /// yields that code unit, so "_xD83D__xDE00_" decodes to one emoji and "_xD800_" to a lone high surrogate; the
    /// string is kept as decoded and <see cref="EncodeXstring"/> writes the lone surrogate back as an escape. An empty
    /// text is a value of <c>xsd:string</c>: the result is <see cref="string.Empty"/> with status <see cref="ValueParseStatus.Ok"/>,
    /// not <see cref="ValueParseStatus.Empty"/>.
    /// </returns>
    public static ValueParseResult<string> DecodeXstring(ReadOnlySpan<char> s)
    {
        int escapes = 0;
        for (int i = 0; i < s.Length;)
        {
            if (s[i] == '_' && TryReadXstringEscape(s, i, out _))
            {
                escapes++;
                i += XstringEscapeLength;
            }
            else
            {
                i++;
            }
        }

        if (escapes == 0)
        {
            return ValueParseResult<string>.Ok(s.ToString());
        }

        int length = s.Length - (escapes * XstringEscapeExtraLength);
        char[]? rented = null;
        Span<char> buffer = length <= XstringStackLimit
            ? stackalloc char[XstringStackLimit]
            : (rented = ArrayPool<char>.Shared.Rent(length));
        try
        {
            int written = 0;
            for (int i = 0; i < s.Length;)
            {
                if (s[i] == '_' && TryReadXstringEscape(s, i, out char unit))
                {
                    buffer[written++] = unit;
                    i += XstringEscapeLength;
                }
                else
                {
                    buffer[written++] = s[i++];
                }
            }

            return ValueParseResult<string>.Ok(new string(buffer.Slice(0, written)));
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Encodes plain text as an <c>ST_Xstring</c> (FR-CORE-285, SR-CORE-046): characters that XML 1.0 does not allow
    /// are written as <c>_xHHHH_</c> with upper-case hexadecimal digits, and an underscore that would otherwise start an
    /// escape sequence is written as <c>_x005F_</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The characters XML 1.0 does not allow are the C0 controls other than tab, line feed and carriage return, U+FFFE,
    /// U+FFFF and every UTF-16 surrogate code unit that is not part of a valid pair; each such code unit is escaped on
    /// its own. Valid surrogate pairs, tab, line feed and carriage return are written as they are.
    /// </para>
    /// <para>
    /// An underscore is escape-like when it is followed by 'x', four hexadecimal digits of either case and then either
    /// another underscore or a character that this method escapes (whose escape starts with an underscore). Escaping
    /// exactly those underscores guarantees <c>DecodeXstring(EncodeXstring(s)) == s</c> for every string, including
    /// text that looks like an escape ("_x0041_") and a control character that follows such a prefix.
    /// </para>
    /// </remarks>
    /// <param name="s">The plain text.</param>
    /// <returns>The encoded text; a copy of <paramref name="s"/> when nothing needs escaping.</returns>
    public static string EncodeXstring(ReadOnlySpan<char> s)
    {
        int escapes = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (IsValidSurrogatePairAt(s, i))
            {
                i++;
            }
            else if (NeedsXstringEscape(s, i))
            {
                escapes++;
            }
        }

        if (escapes == 0)
        {
            return s.ToString();
        }

        int length = s.Length + (escapes * XstringEscapeExtraLength);
        char[]? rented = null;
        Span<char> buffer = length <= XstringStackLimit
            ? stackalloc char[XstringStackLimit]
            : (rented = ArrayPool<char>.Shared.Rent(length));
        try
        {
            int written = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (IsValidSurrogatePairAt(s, i))
                {
                    buffer[written++] = s[i++];
                    buffer[written++] = s[i];
                }
                else if (NeedsXstringEscape(s, i))
                {
                    WriteXstringEscape(buffer.Slice(written), s[i]);
                    written += XstringEscapeLength;
                }
                else
                {
                    buffer[written++] = s[i];
                }
            }

            return new string(buffer.Slice(0, written));
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    private static bool TryReadXstringEscape(ReadOnlySpan<char> s, int index, out char unit)
    {
        unit = default;
        if (index + XstringEscapeLength > s.Length || s[index + 1] != 'x' || s[index + 6] != '_' || !IsHexDigits(s.Slice(index + 2, 4)))
        {
            return false;
        }

        int value = 0;
        for (int i = index + 2; i < index + 6; i++)
        {
            value = (value << 4) | HexValue(s[i]);
        }

        unit = (char)value;
        return true;
    }

    private static bool IsHexDigits(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (HexValue(c) < 0)
            {
                return false;
            }
        }

        return true;
    }

    private static int HexValue(char c)
    {
        if (c >= '0' && c <= '9')
        {
            return c - '0';
        }

        if (c >= 'A' && c <= 'F')
        {
            return c - 'A' + 10;
        }

        if (c >= 'a' && c <= 'f')
        {
            return c - 'a' + 10;
        }

        return -1;
    }

    private static bool IsValidSurrogatePairAt(ReadOnlySpan<char> s, int index)
    {
        return char.IsHighSurrogate(s[index]) && index + 1 < s.Length && char.IsLowSurrogate(s[index + 1]);
    }

    // The code unit at index is not part of a valid pair (the caller handles pairs first), so a surrogate here is lone.
    private static bool IsUnrepresentableUnit(ReadOnlySpan<char> s, int index)
    {
        char c = s[index];
        if (c < 0x20)
        {
            return c != '\t' && c != '\n' && c != '\r';
        }

        return char.IsSurrogate(c) || c == '￾' || c == '￿';
    }

    private static bool NeedsXstringEscape(ReadOnlySpan<char> s, int index)
    {
        char c = s[index];
        if (c != '_')
        {
            return IsUnrepresentableUnit(s, index);
        }

        // An escape-like underscore: "_x", four hex digits, then an underscore that is in the text or comes from the escape of the next unit.
        if (index + XstringEscapeLength > s.Length || s[index + 1] != 'x' || !IsHexDigits(s.Slice(index + 2, 4)))
        {
            return false;
        }

        int next = index + 6;
        return s[next] == '_' || (!IsValidSurrogatePairAt(s, next) && IsUnrepresentableUnit(s, next));
    }

    private static void WriteXstringEscape(Span<char> destination, char unit)
    {
        const string HexDigits = "0123456789ABCDEF";
        destination[0] = '_';
        destination[1] = 'x';
        destination[2] = HexDigits[(unit >> 12) & 0xF];
        destination[3] = HexDigits[(unit >> 8) & 0xF];
        destination[4] = HexDigits[(unit >> 4) & 0xF];
        destination[5] = HexDigits[unit & 0xF];
        destination[6] = '_';
    }
}
