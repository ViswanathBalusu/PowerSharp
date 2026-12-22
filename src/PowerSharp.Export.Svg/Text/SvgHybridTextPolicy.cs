// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Text;

/// <summary>Why a glyph run is written as text or as outlines (spec 29 section 6.4).</summary>
internal enum SvgTextVerdict
{
    /// <summary>A browser shows the glyphs of the run from its characters: text.</summary>
    Text,

    /// <summary>The run has characters of a script that is shaped across clusters.</summary>
    ComplexScript,

    /// <summary>The run is vertical.</summary>
    Vertical,

    /// <summary>A glyph is not the one that the characters of its cluster give on their own.</summary>
    Substitution,

    /// <summary>A character has no glyph in the font (glyph 0, FR-SVG-071).</summary>
    MissingGlyph,
}

/// <summary>
/// The hybrid rule (T29.09.02, FR-SVG-069, FR-SVG-071): decides whether the characters of a glyph run, each cluster shaped on its own, give the
/// glyphs that the layout chose.
/// </summary>
/// <remarks>
/// A cluster passes when it is one character shown by the glyph that the font maps it to; a character that shows nothing (a space, a control
/// character, a default-ignorable character) with a glyph that draws nothing; a base character with combining marks; or a ligature of Latin letters. A
/// ligature of other characters, an alternate glyph, a mirrored bracket of a right-to-left run and a single character shown by several glyphs do not.
/// </remarks>
internal static class SvgHybridTextPolicy
{
    /// <summary>Judges a run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="face">The face of the run as the font engine reads it.</param>
    /// <returns>The verdict; the first reason in the order of the enumeration.</returns>
    public static SvgTextVerdict Judge(GlyphRun run, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(face);
        if (HasComplexScript(run.SourceText))
        {
            return SvgTextVerdict.ComplexScript;
        }

        if (run.Orientation == GlyphOrientation.Vertical)
        {
            return SvgTextVerdict.Vertical;
        }

        bool missing = false;
        int covered = 0;
        foreach (SvgCluster cluster in SvgTextSegmenter.GetClusters(run))
        {
            covered += cluster.GlyphCount;
            ReadOnlySpan<char> text = run.SourceText.AsSpan(cluster.Start, cluster.Length);
            ReadOnlySpan<uint> glyphs = run.GlyphIds.Slice(cluster.FirstGlyph, cluster.GlyphCount);
            if (glyphs.Contains(0u))
            {
                missing = true;
            }
            else if (!IsReproducible(text, glyphs, face))
            {
                return SvgTextVerdict.Substitution;
            }
        }

        if (missing)
        {
            return SvgTextVerdict.MissingGlyph;
        }

        // A glyph that belongs to no character cannot be written as text.
        return covered == run.GlyphCount ? SvgTextVerdict.Text : SvgTextVerdict.Substitution;
    }

    /// <summary>Tells whether a text has a character of a script whose letters are shaped by their neighbors.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> for the scripts of FR-SVG-069; for Hebrew only when the text has a Hebrew mark.</returns>
    public static bool HasComplexScript(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (Rune rune in text.EnumerateRunes())
        {
            // Every script below starts after the Latin, Greek and Cyrillic blocks.
            if (rune.Value >= 0x0590 && IsComplex(rune.Value))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsComplex(int codePoint)
    {
        switch (CoreUnicode.GetScript(codePoint))
        {
            case UnicodeScript.Hebrew:
                return IsMark(codePoint);
            case UnicodeScript.Arabic:
            case UnicodeScript.Syriac:
            case UnicodeScript.Thaana:
            case UnicodeScript.Nko:
            case UnicodeScript.Devanagari:
            case UnicodeScript.Bengali:
            case UnicodeScript.Gurmukhi:
            case UnicodeScript.Gujarati:
            case UnicodeScript.Oriya:
            case UnicodeScript.Tamil:
            case UnicodeScript.Telugu:
            case UnicodeScript.Kannada:
            case UnicodeScript.Malayalam:
            case UnicodeScript.Sinhala:
            case UnicodeScript.Thai:
            case UnicodeScript.Lao:
            case UnicodeScript.Khmer:
            case UnicodeScript.Myanmar:
            case UnicodeScript.Tibetan:
            case UnicodeScript.Mongolian:
                return true;
            default:
                return false;
        }
    }

    private static bool IsReproducible(ReadOnlySpan<char> text, ReadOnlySpan<uint> glyphs, FontFace face)
    {
        if (Rune.DecodeFromUtf16(text, out Rune first, out int used) != System.Buffers.OperationStatus.Done)
        {
            return false;
        }

        if (used == text.Length)
        {
            if (glyphs.Length != 1)
            {
                return false;
            }

            return (face.TryGetGlyph(first.Value, out ushort mapped) && mapped == glyphs[0]) || (ShowsNothing(first.Value) && face.GetOutline((ushort)glyphs[0]).Path.IsEmpty);
        }

        bool marks = true;
        bool latin = IsLatinLetter(first);
        foreach (Rune rune in text[used..].EnumerateRunes())
        {
            marks &= IsMark(rune.Value);
            latin &= IsLatinLetter(rune);
        }

        return marks || latin;
    }

    private static bool ShowsNothing(int codePoint)
    {
        return Rune.IsWhiteSpace(new Rune(codePoint)) || Rune.IsControl(new Rune(codePoint)) || CoreUnicode.IsDefaultIgnorableCodePoint(codePoint);
    }

    private static bool IsLatinLetter(Rune rune)
    {
        return CoreUnicode.GetScript(rune.Value) == UnicodeScript.Latin && Rune.IsLetter(rune);
    }

    private static bool IsMark(int codePoint)
    {
        return CoreUnicode.GetGeneralCategory(codePoint) is UnicodeGeneralCategory.NonspacingMark or UnicodeGeneralCategory.SpacingMark or UnicodeGeneralCategory.EnclosingMark;
    }
}
