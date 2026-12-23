// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Fonts.Cid;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// Finds the Unicode text of character codes (ISO 32000-2 section 9.10.2, T31.12.04, FR-IMP-197, FR-IMP-198), in this order: the ToUnicode CMap, the glyph name or
/// the character collection, and the font program.
/// </summary>
/// <param name="toUnicode">The <c>/ToUnicode</c> CMap, or <see langword="null"/>.</param>
/// <param name="collection">The CMap from CIDs to Unicode of the character collection, for composite fonts.</param>
/// <param name="program">The embedded program, or <see langword="null"/>.</param>
/// <param name="isZapfDingbats">Whether glyph names are those of ZapfDingbats.</param>
internal sealed class UnicodeMapper(CMap? toUnicode, CMap? collection, EmbeddedProgram? program, bool isZapfDingbats = false)
{
    private readonly CMap? _toUnicode = toUnicode is { HasText: true } ? toUnicode : null;

    /// <summary>Tells whether a text can stand for a glyph: not empty, and without U+0000, U+FFFD and unpaired surrogates (FR-IMP-197).</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it can.</returns>
    public static bool IsUsable(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (character is '\0' or '\uFFFD')
            {
                return false;
            }

            if (char.IsSurrogate(character))
            {
                if (i + 1 == text.Length || !char.IsSurrogatePair(character, text[i + 1]))
                {
                    return false;
                }

                i++;
            }
        }

        return true;
    }

    /// <summary>Finds the text of a code of a simple font.</summary>
    /// <param name="code">The code.</param>
    /// <param name="glyphName">The glyph name that the encoding gives.</param>
    /// <param name="glyphId">The glyph in the embedded program.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public string? MapSimple(int code, string? glyphName, uint glyphId)
    {
        return FromToUnicode((uint)code, 1) ?? Usable(GlyphNames.ToUnicode(glyphName, isZapfDingbats)) ?? Usable(program?.FindText(glyphId));
    }

    /// <summary>Finds the text of a code of a composite font.</summary>
    /// <param name="code">The code.</param>
    /// <param name="cid">Its CID.</param>
    /// <param name="glyphId">The glyph in the embedded program.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public string? MapComposite(in PdfCode code, int cid, uint glyphId)
    {
        return FromToUnicode(code.Value, code.Length) ?? Usable(collection?.GetText((uint)cid, 2)) ?? Usable(program?.FindText(glyphId));
    }

    private static string? Usable(string? text)
    {
        return IsUsable(text) ? text : null;
    }

    // Some producers write the codes with more or fewer bytes than the encoding has.
    private string? FromToUnicode(uint code, int length)
    {
        if (_toUnicode is null)
        {
            return null;
        }

        string? text = _toUnicode.GetText(code, length);
        for (int other = 1; other <= 4 && text is null; other++)
        {
            text = other == length ? null : _toUnicode.GetText(code, other);
        }

        return Usable(text);
    }
}
