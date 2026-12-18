// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Unicode;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>The encodings of a PDF text string (ISO 32000-2 section 7.9.2.2).</summary>
internal enum PdfTextEncoding : byte
{
    /// <summary>PDFDocEncoding (Annex D), the encoding of a string without a byte order mark.</summary>
    PdfDocEncoding = 0,

    /// <summary>UTF-16BE, marked by the bytes <c>FE FF</c>.</summary>
    Utf16BigEndian,

    /// <summary>UTF-8, marked by the bytes <c>EF BB BF</c> (PDF 2.0).</summary>
    Utf8,

    /// <summary>UTF-16LE, marked by the bytes <c>FF FE</c>: not allowed by the standard, but written by some producers; read with PS3104.</summary>
    Utf16LittleEndian,
}

/// <summary>A language escape of a text string: where in the text a language starts, and the language as a BCP 47 tag.</summary>
/// <param name="Index">The index in <see cref="PdfTextString.Text"/> of the first character in the language.</param>
/// <param name="Tag">The tag: the two-letter ISO 639 language code, and a hyphen and the two-letter ISO 3166 country code when the escape has one (<c>en-US</c>).</param>
internal readonly record struct PdfLanguageMark(int Index, string Tag);

/// <summary>
/// A decoded PDF text string (ISO 32000-2 section 7.9.2.2, spec 31 FR-IMP-026): the text of the bytes of a <see cref="PdfString"/> that the standard types as
/// "text string" (document information, outline titles, annotation contents, field values), and the languages that its escapes name.
/// </summary>
/// <remarks>
/// <para>
/// The encoding follows the first bytes: <c>FE FF</c> is UTF-16BE, <c>EF BB BF</c> is UTF-8, and anything else is PDFDocEncoding. The byte order mark is not
/// part of the text. In UTF-16 text a language escape, <c>U+001B</c>, a two-letter language code, an optional two-letter country code (both one ASCII byte per
/// letter) and <c>U+001B</c> again, is removed from the text and listed in <see cref="Languages"/> with the position where it applied. In PDFDocEncoding the
/// bytes 0x09, 0x0A, 0x0D, 0x18 to 0x1F, 0x20 to 0x7E, 0x80 to 0x9E and 0xA0 to 0xFF except 0xAD map as Annex D table D.2 says; the codes that the table
/// leaves undefined become the character of the same number, as in ISO 8859-1, so no byte is lost.
/// </para>
/// <para>
/// Damaged strings decode without an exception, and <see cref="IsRecovered"/> tells that PS3104 is due: an odd final byte of UTF-16 (dropped), an unpaired
/// surrogate or a malformed UTF-8 sequence (each becomes U+FFFD), a <c>U+001B</c> that does not start a well-formed escape (removed), and a UTF-16LE byte order
/// mark, which is read as UTF-16LE. The text is never longer, in characters, than the string is in bytes, so <see cref="PdfImportLimits.MaxStringBytes"/>
/// bounds it.
/// </para>
/// </remarks>
internal sealed class PdfTextString
{
    // The characters of the codes 0x18 to 0x1F (table D.2): breve, caron, circumflex, dot accent, double acute accent, ogonek, ring above, small tilde.
    private static ReadOnlySpan<char> AccentCharacters => ['\u02D8', '\u02C7', '\u02C6', '\u02D9', '\u02DD', '\u02DB', '\u02DA', '\u02DC'];

    // The characters of the codes 0x80 to 0xA0 (table D.2); 0x9F is undefined and is the character of the same number.
    private static ReadOnlySpan<char> HighCharacters =>
    [
        '\u2022', '\u2020', '\u2021', '\u2026', '\u2014', '\u2013', '\u0192', '\u2044',
        '\u2039', '\u203A', '\u2212', '\u2030', '\u201E', '\u201C', '\u201D', '\u2018',
        '\u2019', '\u201A', '\u2122', '\uFB01', '\uFB02', '\u0141', '\u0152', '\u0160',
        '\u0178', '\u017D', '\u0131', '\u0142', '\u0153', '\u0161', '\u017E', '\u009F',
        '\u20AC',
    ];

    private PdfTextString(string text, PdfTextEncoding encoding, IReadOnlyList<PdfLanguageMark> languages, bool isRecovered)
    {
        Text = text;
        Encoding = encoding;
        Languages = languages;
        IsRecovered = isRecovered;
    }

    /// <summary>Gets the empty text string.</summary>
    public static PdfTextString Empty { get; } = new(string.Empty, PdfTextEncoding.PdfDocEncoding, [], isRecovered: false);

    /// <summary>Gets the text, without the byte order mark and the language escapes.</summary>
    public string Text { get; }

    /// <summary>Gets the encoding that the bytes were read in.</summary>
    public PdfTextEncoding Encoding { get; }

    /// <summary>Gets the language escapes, in the order of the text; empty when the string has none.</summary>
    public IReadOnlyList<PdfLanguageMark> Languages { get; }

    /// <summary>Gets the language of the first escape, or <see langword="null"/> when the string has none.</summary>
    public string? Language => Languages.Count == 0 ? null : Languages[0].Tag;

    /// <summary>Gets a value that tells whether the string was not well formed (see the remarks), so that PS3104 is due.</summary>
    public bool IsRecovered { get; }

    /// <summary>Decodes the bytes of a text string.</summary>
    /// <param name="bytes">The decoded bytes of the string object (<see cref="PdfString.Bytes"/>).</param>
    /// <returns>The text string.</returns>
    public static PdfTextString Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return Empty;
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return DecodeUtf16(bytes.Slice(2), bigEndian: true, recovered: false);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            ReadOnlySpan<byte> body = bytes.Slice(3);
            return new PdfTextString(System.Text.Encoding.UTF8.GetString(body), PdfTextEncoding.Utf8, [], !Utf8.IsValid(body));
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]))
        {
            return DecodeUtf16(bytes.Slice(2), bigEndian: false, recovered: true);
        }

        return new PdfTextString(DecodePdfDocEncoding(bytes), PdfTextEncoding.PdfDocEncoding, [], isRecovered: false);
    }

    /// <summary>Decodes the bytes of a text string and reports PS3104 to an aggregator when the string was not well formed.</summary>
    /// <param name="bytes">The decoded bytes of the string object.</param>
    /// <param name="diagnostics">The aggregator of the unit, or <see langword="null"/>.</param>
    /// <returns>The text string.</returns>
    public static PdfTextString Decode(ReadOnlySpan<byte> bytes, ImportDiagnosticAggregator? diagnostics)
    {
        PdfTextString text = Decode(bytes);
        if (text.IsRecovered)
        {
            diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return text;
    }

    /// <summary>Decodes a string object as a text string, reporting PS3104 when it was not well formed.</summary>
    /// <param name="value">The string.</param>
    /// <param name="diagnostics">The aggregator of the unit, or <see langword="null"/>.</param>
    /// <returns>The text string.</returns>
    public static PdfTextString Decode(PdfString value, ImportDiagnosticAggregator? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Decode(value.Bytes, diagnostics);
    }

    /// <summary>Decodes bytes in PDFDocEncoding (Annex D table D.2), the codes that the table leaves undefined as the character of the same number.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The text, one character per byte.</returns>
    public static string DecodePdfDocEncoding(ReadOnlySpan<byte> bytes)
    {
        return string.Create(bytes.Length, bytes, static (destination, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                destination[i] = PdfDocCharacter(source[i]);
            }
        });
    }

    /// <summary>Gets the character of one PDFDocEncoding code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The character; for an undefined code the character of the same number.</returns>
    public static char PdfDocCharacter(byte code)
    {
        return code switch
        {
            >= 0x18 and <= 0x1F => AccentCharacters[code - 0x18],
            >= 0x80 and <= 0xA0 => HighCharacters[code - 0x80],
            _ => (char)code,
        };
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Text;
    }

    private static PdfTextString DecodeUtf16(ReadOnlySpan<byte> bytes, bool bigEndian, bool recovered)
    {
        PdfTextEncoding encoding = bigEndian ? PdfTextEncoding.Utf16BigEndian : PdfTextEncoding.Utf16LittleEndian;
        if ((bytes.Length & 1) != 0)
        {
            // An odd final byte is half a code unit.
            recovered = true;
            bytes = bytes.Slice(0, bytes.Length - 1);
        }

        int units = bytes.Length / 2;
        if (units == 0)
        {
            return new PdfTextString(string.Empty, encoding, [], recovered);
        }

        // The text is never longer than the code units; escapes and pairs make it shorter.
        char[] buffer = new char[units];
        int length = 0;
        List<PdfLanguageMark>? languages = null;
        int i = 0;
        while (i < units)
        {
            char unit = Unit(bytes, i, bigEndian);
            if (unit == '\u001B')
            {
                if (TryReadEscape(bytes, i, bigEndian, out string? tag, out int escapeUnits))
                {
                    (languages ??= []).Add(new PdfLanguageMark(length, tag));
                    i += escapeUnits;
                }
                else
                {
                    // An escape character that does not start a language escape is removed.
                    recovered = true;
                    i++;
                }

                continue;
            }

            if (char.IsHighSurrogate(unit) && i + 1 < units && char.IsLowSurrogate(Unit(bytes, i + 1, bigEndian)))
            {
                buffer[length++] = unit;
                buffer[length++] = Unit(bytes, i + 1, bigEndian);
                i += 2;
                continue;
            }

            if (char.IsSurrogate(unit))
            {
                recovered = true;
                unit = '\uFFFD';
            }

            buffer[length++] = unit;
            i++;
        }

        return new PdfTextString(new string(buffer, 0, length), encoding, languages is null ? [] : languages.ToArray(), recovered);
    }

    private static char Unit(ReadOnlySpan<byte> bytes, int index, bool bigEndian)
    {
        byte first = bytes[2 * index];
        byte second = bytes[(2 * index) + 1];
        return bigEndian ? (char)((first << 8) | second) : (char)((second << 8) | first);
    }

    // Section 7.9.2.2.1: the code unit U+001B, two or four ASCII letters (one byte each), and U+001B again. The ESC units follow the byte order of the string.
    private static bool TryReadEscape(ReadOnlySpan<byte> bytes, int unitIndex, bool bigEndian, [NotNullWhen(true)] out string? tag, out int escapeUnits)
    {
        tag = null;
        escapeUnits = 0;
        int start = (2 * unitIndex) + 2;
        foreach (int letters in (ReadOnlySpan<int>)[2, 4])
        {
            int close = start + letters;
            if (close + 2 > bytes.Length)
            {
                break;
            }

            ReadOnlySpan<byte> code = bytes.Slice(start, letters);
            char closing = bigEndian ? (char)((bytes[close] << 8) | bytes[close + 1]) : (char)((bytes[close + 1] << 8) | bytes[close]);
            if (closing == '\u001B' && IsLetters(code))
            {
                char[] characters = letters == 2 ? [Lower(code[0]), Lower(code[1])] : [Lower(code[0]), Lower(code[1]), '-', Upper(code[2]), Upper(code[3])];
                tag = new string(characters);
                escapeUnits = 2 + (letters / 2);
                return true;
            }
        }

        return false;
    }


    private static bool IsLetters(ReadOnlySpan<byte> code)
    {
        foreach (byte value in code)
        {
            if (!char.IsAsciiLetter((char)value))
            {
                return false;
            }
        }

        return true;
    }

    private static char Lower(byte value)
    {
        return char.ToLowerInvariant((char)value);
    }

    private static char Upper(byte value)
    {
        return char.ToUpperInvariant((char)value);
    }
}
