// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// PDFDocEncoding (ISO 32000-2 Annex D.3, table D.2), the one-byte encoding of PDF text strings that the revision 2 to 4 password
/// algorithms apply to a password (spec 27 FR-PDF-365). Only the direction from text to bytes is needed here.
/// </summary>
/// <remarks>
/// <para>
/// Code points 0x20 to 0x7E and 0xA1 to 0xFF (except 0xAD) are the Unicode characters of the same number; 0x09, 0x0A and 0x0D are the
/// tab, line feed and carriage return; 0x18 to 0x1F and 0x80 to 0xA0 hold the spacing accents, typographic punctuation, the ligatures
/// and a few Latin Extended letters of the table. Codes that the table leaves undefined (0x00 to 0x08, 0x0B, 0x0C, 0x0E to 0x17, 0x7F,
/// 0x9F, 0xAD) and every character it does not contain, among them the no-break space U+00A0 (code 0xA0 is the euro sign) and every
/// character outside the Basic Multilingual Plane, have no byte.
/// </para>
/// <para>
/// UTF-16 surrogates never map, so a supplementary character, which arrives as two of them, is rejected as a whole.
/// </para>
/// </remarks>
internal static class PdfDocEncoding
{
    // The characters of the codes 0x18 to 0x1F: breve, caron, circumflex, dot accent, double acute accent, ogonek, ring above, small tilde.
    private static ReadOnlySpan<char> AccentCharacters => ['\u02D8', '\u02C7', '\u02C6', '\u02D9', '\u02DD', '\u02DB', '\u02DA', '\u02DC'];

    // The characters of the codes 0x80 to 0xA0; '\0' marks the undefined code 0x9F.
    private static ReadOnlySpan<char> HighCharacters =>
    [
        '\u2022', '\u2020', '\u2021', '\u2026', '\u2014', '\u2013', '\u0192', '\u2044',
        '\u2039', '\u203A', '\u2212', '\u2030', '\u201E', '\u201C', '\u201D', '\u2018',
        '\u2019', '\u201A', '\u2122', '\uFB01', '\uFB02', '\u0141', '\u0152', '\u0160',
        '\u0178', '\u017D', '\u0131', '\u0142', '\u0153', '\u0161', '\u017E', '\0',
        '\u20AC',
    ];

    /// <summary>Gets the PDFDocEncoding byte of a character.</summary>
    /// <param name="character">The UTF-16 code unit.</param>
    /// <param name="code">Receives the byte when the character is in the encoding.</param>
    /// <returns><see langword="true"/> when the character has a code.</returns>
    public static bool TryGetCode(char character, out byte code)
    {
        if (character is '\t' or '\n' or '\r' or (>= ' ' and <= '~') or (>= '\u00A1' and <= '\u00FF' and not '\u00AD'))
        {
            code = (byte)character;
            return true;
        }

        int index = AccentCharacters.IndexOf(character);
        if (index >= 0)
        {
            code = (byte)(0x18 + index);
            return true;
        }

        index = character == '\0' ? -1 : HighCharacters.IndexOf(character);
        if (index >= 0)
        {
            code = (byte)(0x80 + index);
            return true;
        }

        code = 0;
        return false;
    }

    /// <summary>Encodes a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="destination">Receives one byte per character; it must hold at least <c>text.Length</c> bytes.</param>
    /// <returns>The number of bytes written, or -1 when a character has no code (the destination then holds a partial result).</returns>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="text"/>.</exception>
    public static int TryEncode(ReadOnlySpan<char> text, Span<byte> destination)
    {
        if (destination.Length < text.Length)
        {
            throw new ArgumentException("The destination needs one byte per character.", nameof(destination));
        }

        for (int index = 0; index < text.Length; index++)
        {
            if (!TryGetCode(text[index], out byte code))
            {
                return -1;
            }

            destination[index] = code;
        }

        return text.Length;
    }
}
