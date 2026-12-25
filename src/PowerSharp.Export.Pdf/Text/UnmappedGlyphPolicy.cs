// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>Finds a text for glyphs that no cluster gives one (spec 27 FR-PDF-191).</summary>
/// <param name="requiresText">Whether the profile needs a text for every glyph: PDF/A level u and a, PDF/UA and WTPDF.</param>
internal sealed class UnmappedGlyphPolicy(bool requiresText)
{
    /// <summary>The text of a glyph without a text.</summary>
    public const string Replacement = "\uFFFD";

    private const int LastCodePoint = 0x1FFFF;

    private readonly ConditionalWeakTable<FontFace, Dictionary<ushort, int>> _codePoints = [];

    /// <summary>Gets a value that tells whether the profile needs a text for every glyph.</summary>
    public bool RequiresText { get; } = requiresText;

    /// <summary>Gets the text of a character range as extraction should give it: spaces for control characters and U+FFFD for unpaired surrogates.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without control characters.</returns>
    public static string Clean(ReadOnlySpan<char> text)
    {
        bool clean = true;
        foreach (char character in text)
        {
            clean &= !char.IsControl(character) && !char.IsSurrogate(character);
        }

        if (clean)
        {
            // Nearly every cluster of every page.
            return text.ToString();
        }

        var result = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            _ = Rune.IsControl(rune) ? result.Append(' ') : result.Append(rune.ToString());
        }

        return result.ToString();
    }

    /// <summary>Gets the text of a glyph from the character map of its font, read backwards.</summary>
    /// <param name="face">The face.</param>
    /// <param name="glyph">The glyph.</param>
    /// <returns>The character with the lowest code point that has the glyph, or <see langword="null"/>.</returns>
    public string? FindCharacter(IFontFaceRef face, ushort glyph)
    {
        if (glyph == 0 || face is not FontFace font)
        {
            return null;
        }

        return _codePoints.GetValue(font, ReadCharacterMap).TryGetValue(glyph, out int codePoint) ? char.ConvertFromUtf32(codePoint) : null;
    }

    private static Dictionary<ushort, int> ReadCharacterMap(FontFace font)
    {
        var result = new Dictionary<ushort, int>();
        for (int codePoint = ' '; codePoint <= LastCodePoint; codePoint++)
        {
            if (Rune.IsValid(codePoint) && !Rune.IsControl(new Rune(codePoint)) && font.TryGetGlyph(codePoint, out ushort glyph) && glyph != 0)
            {
                _ = result.TryAdd(glyph, codePoint);
            }
        }

        return result;
    }
}
