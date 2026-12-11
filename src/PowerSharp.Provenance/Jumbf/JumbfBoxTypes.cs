// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// Four-character box type codes (TBox) used by JUMBF (ISO/IEC 19566-5) and the C2PA specification, as big-endian
/// 32-bit values.
/// </summary>
public static class JumbfBoxTypes
{
    /// <summary>JUMBF superbox, <c>jumb</c>.</summary>
    public const uint Superbox = 0x6A756D62;

    /// <summary>JUMBF description box, <c>jumd</c>.</summary>
    public const uint Description = 0x6A756D64;

    /// <summary>CBOR content box, <c>cbor</c>.</summary>
    public const uint Cbor = 0x63626F72;

    /// <summary>JSON content box, <c>json</c>.</summary>
    public const uint Json = 0x6A736F6E;

    /// <summary>Embedded file description box, <c>bfdb</c>.</summary>
    public const uint EmbeddedFileDescription = 0x62666462;

    /// <summary>Binary data box, <c>bidb</c>.</summary>
    public const uint BinaryData = 0x62696462;

    /// <summary>Private data box, <c>priv</c>.</summary>
    public const uint Private = 0x70726976;

    /// <summary>Padding box, <c>free</c>.</summary>
    public const uint Padding = 0x66726565;

    /// <summary>Creates a box type from a four-character ASCII code such as <c>"cbor"</c>.</summary>
    /// <param name="code">Exactly four ASCII characters in the range U+0020 to U+007E.</param>
    /// <returns>The big-endian 32-bit box type.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not four printable ASCII characters.</exception>
    public static uint FromString(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code.Length != 4)
        {
            throw new ArgumentException("A box type is exactly four characters.", nameof(code));
        }

        uint value = 0;
        foreach (char c in code)
        {
            if (c < 0x20 || c > 0x7E)
            {
                throw new ArgumentException("A box type contains printable ASCII characters only.", nameof(code));
            }

            value = (value << 8) | c;
        }

        return value;
    }

    /// <summary>Formats a box type as four characters; bytes outside printable ASCII appear as <c>?</c>.</summary>
    /// <param name="type">The box type.</param>
    /// <returns>The four-character code.</returns>
    public static string ToText(uint type)
    {
        Span<char> chars = stackalloc char[4];
        for (int i = 0; i < 4; i++)
        {
            int b = (int)((type >> (24 - (8 * i))) & 0xFF);
            chars[i] = b is >= 0x20 and <= 0x7E ? (char)b : '?';
        }

        return new string(chars);
    }
}
