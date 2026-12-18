// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Shaping;

/// <summary>The kinds of syllable of the Indic shaper (chapter 12 FR-LYT-173).</summary>
internal enum IndicSyllableType : byte
{
    /// <summary>Not yet analysed.</summary>
    None = 0,

    /// <summary>A consonant syllable: consonants joined by halants, then matras and signs.</summary>
    Consonant,

    /// <summary>A vowel-based syllable: an independent vowel, optionally after Ra and halant, then marks.</summary>
    Vowel,

    /// <summary>A stand-alone cluster: a placeholder (no-break space, dotted circle and the like) that carries the marks.</summary>
    Standalone,

    /// <summary>A symbol (avagraha, script symbols) with the marks that follow it.</summary>
    Symbol,

    /// <summary>Marks without a base: shaping puts a dotted circle (U+25CC) before them.</summary>
    Broken,

    /// <summary>A character outside any Indic syllable.</summary>
    NonIndic,
}

/// <summary>
/// Finds the syllables of an Indic item (chapter 12 FR-LYT-173): the character sequences matching the patterns "Find next syllable in
/// the input" of the Microsoft Indic script development specifications, with the classes of <see cref="IndicCategories"/>.
/// </summary>
/// <remarks>
/// <para>The patterns, with <c>{ }</c> zero or more, <c>[ ]</c> optional, <c>&lt; | &gt;</c> one of and <c>( )</c> one or two occurrences:</para>
/// <list type="bullet">
/// <item><description>Consonant syllable: <c>[Repha] {C+[N]+&lt;H+[&lt;ZWNJ|ZWJ&gt;]|&lt;ZWNJ|ZWJ&gt;+H&gt;} + C+[N]+[A] + [&lt;H+[&lt;ZWNJ|ZWJ&gt;] | {M}+[N]+[H]&gt;] + [SM] + [(VD)]</c>.</description></item>
/// <item><description>Vowel-based syllable: <c>[Ra+H] + V+[N] + [&lt;[&lt;ZWJ|ZWNJ&gt;]+H+C | ZWJ+C&gt;] + [{M}+[N]+[H]] + [SM] + [(VD)]</c>.</description></item>
/// <item><description>Stand-alone cluster: the vowel-based pattern with a placeholder or the dotted circle in place of V. The specifications allow it at the start of a word only; it is accepted anywhere, so that a placeholder always carries its marks.</description></item>
/// <item><description>Symbol: a symbol followed by any nuktas, syllable modifiers, Vedic signs and anudattas.</description></item>
/// <item><description>Broken: the tail of the vowel-based pattern (after V) without a base, starting with a mark; a dotted circle is inserted before it (<see cref="IndicReordering.Prepare"/>).</description></item>
/// </list>
/// <para>
/// The dot reph (Consonant_Preceding_Repha, U+0D4E) is written before the consonant it belongs to, so it may start a consonant syllable.
/// A consonant after an independent vowel or placeholder may carry a nukta. Matching is greedy and linear in the length of the item:
/// every character belongs to exactly one syllable, and a character that starts none of the patterns is a non-Indic syllable of its own.
/// </para>
/// </remarks>
internal static class IndicSyllableMachine
{
    /// <summary>
    /// Finds the syllables of the glyphs, whose <see cref="IndicGlyphData.Category"/> is set, and stores in each glyph the serial number
    /// of its syllable (1 to 255, then 1 again; neighbouring syllables always differ) and the syllable's type.
    /// </summary>
    /// <param name="infos">The glyphs in logical order.</param>
    /// <returns><see langword="true"/> when a broken syllable was found.</returns>
    public static bool FindSyllables(Span<GlyphInfo> infos)
    {
        bool broken = false;
        int serial = 0;
        int start = 0;
        while (start < infos.Length)
        {
            int end = Match(infos, start, out IndicSyllableType type);
            serial = (serial % 255) + 1;
            for (int i = start; i < end; i++)
            {
                GlyphInfo info = infos[i];
                info.Indic.Syllable = (byte)serial;
                info.Indic.SyllableType = type;
                infos[i] = info;
            }

            broken |= type == IndicSyllableType.Broken;
            start = end;
        }

        return broken;
    }

    /// <summary>Gets the end (exclusive) of the syllable that starts at a glyph.</summary>
    /// <param name="infos">The glyphs.</param>
    /// <param name="start">The first glyph of the syllable.</param>
    /// <param name="type">The type of the syllable.</param>
    /// <returns>The index after the last glyph of the syllable; always greater than <paramref name="start"/>.</returns>
    public static int Match(ReadOnlySpan<GlyphInfo> infos, int start, out IndicSyllableType type)
    {
        IndicCategory first = Category(infos, start);

        // [Ra+H] before a vowel or placeholder makes a vowel-based or stand-alone syllable with reph; otherwise Ra is a consonant.
        if (first == IndicCategory.Ra && Category(infos, start + 1) == IndicCategory.Halant && IsVowelBase(Category(infos, start + 2)))
        {
            type = Category(infos, start + 2) == IndicCategory.Vowel ? IndicSyllableType.Vowel : IndicSyllableType.Standalone;
            return MatchVowelTail(infos, start + 3);
        }

        if (IsConsonant(first) || (first == IndicCategory.Repha && IsConsonant(Category(infos, start + 1))))
        {
            type = IndicSyllableType.Consonant;
            return MatchConsonantSyllable(infos, first == IndicCategory.Repha ? start + 1 : start);
        }

        if (IsVowelBase(first))
        {
            type = first == IndicCategory.Vowel ? IndicSyllableType.Vowel : IndicSyllableType.Standalone;
            return MatchVowelTail(infos, start + 1);
        }

        if (first == IndicCategory.Symbol)
        {
            type = IndicSyllableType.Symbol;
            int end = start + 1;
            while (Category(infos, end) is IndicCategory.Nukta or IndicCategory.SyllableModifier or IndicCategory.Vedic or IndicCategory.Anudatta)
            {
                end++;
            }

            return end;
        }

        if (first is IndicCategory.Nukta or IndicCategory.Halant or IndicCategory.Matra or IndicCategory.SyllableModifier or IndicCategory.Vedic
            or IndicCategory.Anudatta or IndicCategory.Repha)
        {
            int end = start;
            if (Category(infos, end) == IndicCategory.Repha)
            {
                end++;
            }

            if (Category(infos, end) == IndicCategory.Anudatta)
            {
                end++;
            }

            end = MatchVowelTail(infos, end);
            if (end > start)
            {
                type = IndicSyllableType.Broken;
                return end;
            }
        }

        type = IndicSyllableType.NonIndic;
        return start + 1;
    }

    /// <summary>Tells whether a class is a consonant of the syllable patterns (C).</summary>
    /// <param name="category">The class.</param>
    /// <returns><see langword="true"/> for a consonant or Ra.</returns>
    public static bool IsConsonant(IndicCategory category)
    {
        return category is IndicCategory.Consonant or IndicCategory.Ra;
    }

    /// <summary>Tells whether a class is a joiner (ZWJ or ZWNJ).</summary>
    /// <param name="category">The class.</param>
    /// <returns><see langword="true"/> for ZWJ and ZWNJ.</returns>
    public static bool IsJoiner(IndicCategory category)
    {
        return category is IndicCategory.Zwj or IndicCategory.Zwnj;
    }

    private static bool IsVowelBase(IndicCategory category)
    {
        return category is IndicCategory.Vowel or IndicCategory.Placeholder or IndicCategory.DottedCircle;
    }

    private static IndicCategory Category(ReadOnlySpan<GlyphInfo> infos, int index)
    {
        return (uint)index < (uint)infos.Length ? infos[index].Indic.Category : IndicCategory.Other;
    }

    /// <summary>Matches a consonant syllable from its first consonant.</summary>
    private static int MatchConsonantSyllable(ReadOnlySpan<GlyphInfo> infos, int consonant)
    {
        int i = consonant;
        int afterConsonant;
        while (true)
        {
            afterConsonant = i + 1;
            if (Category(infos, afterConsonant) == IndicCategory.Nukta)
            {
                afterConsonant++;
            }

            int next = HalantGroupEnd(infos, afterConsonant);
            if (next >= 0 && IsConsonant(Category(infos, next)))
            {
                i = next;
                continue;
            }

            break;
        }

        int end = afterConsonant;
        if (Category(infos, end) == IndicCategory.Anudatta)
        {
            end++;
        }

        if (Category(infos, end) == IndicCategory.Halant)
        {
            end++;
            if (IsJoiner(Category(infos, end)))
            {
                end++;
            }
        }
        else
        {
            end = MatchMatras(infos, end);
        }

        return MatchSigns(infos, end);
    }

    /// <summary>Matches what may follow the base of a vowel-based or stand-alone syllable, from just after the base.</summary>
    private static int MatchVowelTail(ReadOnlySpan<GlyphInfo> infos, int end)
    {
        if (Category(infos, end) == IndicCategory.Nukta)
        {
            end++;
        }

        // <[<ZWJ|ZWNJ>]+H+C | ZWJ+C>
        int halant = IsJoiner(Category(infos, end)) ? end + 1 : end;
        if (Category(infos, halant) == IndicCategory.Halant && IsConsonant(Category(infos, halant + 1)))
        {
            end = halant + 2;
            if (Category(infos, end) == IndicCategory.Nukta)
            {
                end++;
            }
        }
        else if (Category(infos, end) == IndicCategory.Zwj && IsConsonant(Category(infos, end + 1)))
        {
            end += 2;
        }

        return MatchSigns(infos, MatchMatras(infos, end));
    }

    /// <summary>Matches <c>{M}+[N]+[H]</c>.</summary>
    private static int MatchMatras(ReadOnlySpan<GlyphInfo> infos, int end)
    {
        while (Category(infos, end) == IndicCategory.Matra)
        {
            end++;
        }

        if (Category(infos, end) == IndicCategory.Nukta)
        {
            end++;
        }

        if (Category(infos, end) == IndicCategory.Halant)
        {
            end++;
        }

        return end;
    }

    /// <summary>Matches <c>[SM]+[(VD)]</c>.</summary>
    private static int MatchSigns(ReadOnlySpan<GlyphInfo> infos, int end)
    {
        if (Category(infos, end) == IndicCategory.SyllableModifier)
        {
            end++;
        }

        for (int i = 0; i < 2 && Category(infos, end) == IndicCategory.Vedic; i++)
        {
            end++;
        }

        return end;
    }

    /// <summary>Gets the index after a halant group <c>H+[&lt;ZWNJ|ZWJ&gt;]</c> or <c>&lt;ZWNJ|ZWJ&gt;+H</c> at an index, or -1 when there is none.</summary>
    private static int HalantGroupEnd(ReadOnlySpan<GlyphInfo> infos, int index)
    {
        if (Category(infos, index) == IndicCategory.Halant)
        {
            return IsJoiner(Category(infos, index + 1)) ? index + 2 : index + 1;
        }

        return IsJoiner(Category(infos, index)) && Category(infos, index + 1) == IndicCategory.Halant ? index + 2 : -1;
    }
}
