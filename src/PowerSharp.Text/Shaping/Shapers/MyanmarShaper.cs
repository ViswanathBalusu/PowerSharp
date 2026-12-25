// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>The classes of the characters of the Myanmar shaper (chapter 12 FR-LYT-174), after the table of symbols of the Microsoft Myanmar script development specification.</summary>
internal enum MyanmarCategory : byte
{
    /// <summary>Any other character (the specification's O, white space and the rest): one character per cluster.</summary>
    Other,

    /// <summary>Anusvara (A): U+1032, U+1036.</summary>
    Anusvara,

    /// <summary>Asat (As): U+103A.</summary>
    Asat,

    /// <summary>A consonant (C).</summary>
    Consonant,

    /// <summary>A digit except zero (D).</summary>
    Digit,

    /// <summary>The digit zero (D0): U+1040.</summary>
    DigitZero,

    /// <summary>Dot below (DB): U+1037.</summary>
    DotBelow,

    /// <summary>A generic base character (GB), which includes the dotted circle.</summary>
    GenericBase,

    /// <summary>Halant or virama (H): U+1039.</summary>
    Halant,

    /// <summary>An independent vowel (IV).</summary>
    IndependentVowel,

    /// <summary>A joiner (J): ZWNJ or ZWJ.</summary>
    Joiner,

    /// <summary>A medial Ha or Mon La (MH).</summary>
    MedialHa,

    /// <summary>The medial Ra (MR): U+103C.</summary>
    MedialRa,

    /// <summary>A medial Wa or Shan Wa (MW).</summary>
    MedialWa,

    /// <summary>A medial Ya, Mon Na or Mon Ma (MY).</summary>
    MedialYa,

    /// <summary>Punctuation (P): U+104A, U+104B.</summary>
    Punctuation,

    /// <summary>A Pwo or other tone mark (PT).</summary>
    PwoTone,

    /// <summary>A reserved character of the Myanmar Extended-A block (R).</summary>
    Reserved,

    /// <summary>A symbol (S).</summary>
    Symbol,

    /// <summary>Visarga or a Shan tone (V).</summary>
    Visarga,

    /// <summary>An above-base dependent vowel (VAbv).</summary>
    VowelAbove,

    /// <summary>A below-base dependent vowel (VBlw).</summary>
    VowelBelow,

    /// <summary>A pre-base dependent vowel (VPre): U+1031, U+1084.</summary>
    VowelPre,

    /// <summary>A post-base dependent vowel (VPst).</summary>
    VowelPost,

    /// <summary>A variation selector (VS).</summary>
    VariationSelector,

    /// <summary>The word joiner (WJ): U+2060.</summary>
    WordJoiner,
}

/// <summary>
/// The Myanmar shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-174), after the Microsoft specification "Creating and Supporting
/// OpenType Fonts for Myanmar Script": cluster analysis, the reordering of kinzi, medial Ra, pre-base vowels and anusvara, the dotted
/// circle of a cluster without a base, and the features in the order of the specification.
/// </summary>
/// <remarks>
/// <para>
/// <b>Clusters.</b> The three forms of the specification: a character of its own (punctuation, symbols, reserved characters, the word
/// joiner, the digit zero and every character outside the table); a cluster that ends in a halant; and the complex cluster, with an
/// optional kinzi (NGA, RA or Shan Rha, asat, halant before the base), a base (consonant, independent vowel, digit or generic base) and
/// optional variation selector, stacked consonants, asat, medials in the order Ya, Ra, Wa, Ha, pre-base, above-base and below-base
/// vowels, anusvara, dot below, post-base vowels with the signs that may follow them, tones, visargas and a final joiner. A
/// combining character that cannot continue a cluster begins a new one, and a cluster that starts with a combining mark has a dotted circle
/// (U+25CC) as its base, which is not part of the text. The limit of 31 repetitions of the specification is not needed: the syllable
/// machine is linear and the number of glyphs is limited by the buffer (<see cref="ShapingBuffer.MaxLength"/>).
/// </para>
/// <para>
/// <b>Reordering</b>, on characters before mapping, as the specification gives it: the kinzi goes directly after the base, the medial
/// Ra before the base, the pre-base vowels, as a block, to the start of the cluster (before the medial Ra), and an anusvara that follows
/// below-base vowels goes in front of them. The result for the pathological example of the specification, <c>1004 103A 1039 1000 1039
/// 1000 103B 103C 103D 1031 1031 102D 102F 1036 102C 1036</c>, is <c>1031 1031 103C 1000 1004 103A 1039 1039 1000 103B 103D 102D 1036
/// 102F 102C 1036</c>. The features of a font match the sequence after reordering. A cluster that changed order has its clusters merged.
/// </para>
/// <para>
/// <b>Features.</b> After <c>ccmp</c> and <c>locl</c>: <c>rphf</c>, <c>pref</c>, <c>blwf</c> and <c>pstf</c>, each a stage of its own over
/// the whole item (the specification calls them one by one), then <c>pres</c>, <c>abvs</c>, <c>blws</c> and <c>psts</c> together (the
/// specification calls them operationally one feature), then the default features; <c>abvm</c> and <c>blwm</c> join the positioning
/// features, and <c>dist</c>, <c>kern</c>, <c>mark</c> and <c>mkmk</c> are positioning features of every script. All of them apply to
/// every glyph: the specification applies the shaping features to the entire run and leaves the context to the lookups. It applies the
/// basic features to each cluster first; the stages here run over the whole item, which differs only where a lookup context reaches
/// across clusters.
/// </para>
/// </remarks>
internal sealed class MyanmarShaper : ScriptShaper
{
    private const int DottedCircle = 0x25CC;

    private static readonly ScriptTag s_myanmar = ScriptTag.FromScript(UnicodeScript.Myanmar);

    private MyanmarShaper()
    {
    }

    /// <summary>Gets the shared Myanmar shaper.</summary>
    public static MyanmarShaper Instance { get; } = new();

    /// <inheritdoc />
    public override MarkAdvances MarkAdvances => MarkAdvances.ZeroBeforePositioning;

    /// <summary>Tells whether a script is Myanmar.</summary>
    /// <param name="script">The script.</param>
    /// <returns><see langword="true"/> for Myanmar.</returns>
    public static bool Handles(ScriptTag script)
    {
        return script == s_myanmar;
    }

    /// <summary>Gets the class of a character (the table of symbols of the specification).</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The class; <see cref="MyanmarCategory.Other"/> for a character outside the table.</returns>
    public static MyanmarCategory GetCategory(int codePoint)
    {
        return codePoint switch
        {
            0x1032 or 0x1036 => MyanmarCategory.Anusvara,
            0x103A => MyanmarCategory.Asat,
            (>= 0x1000 and <= 0x1020) or 0x103F or 0x104E or 0x1050 or 0x1051 or (>= 0x105A and <= 0x105D) or 0x1061 or 0x1065 or 0x1066
                or (>= 0x106E and <= 0x1070) or (>= 0x1075 and <= 0x1081) or 0x108E or (>= 0xAA60 and <= 0xAA6F) or (>= 0xAA71 and <= 0xAA76)
                or 0xAA7A => MyanmarCategory.Consonant,
            (>= 0x1041 and <= 0x1049) or (>= 0x1090 and <= 0x1099) => MyanmarCategory.Digit,
            0x1040 => MyanmarCategory.DigitZero,
            0x1037 => MyanmarCategory.DotBelow,
            0x00A0 or 0x00D7 or (>= 0x2012 and <= 0x2015) or 0x2022 or DottedCircle or (>= 0x25FB and <= 0x25FE) => MyanmarCategory.GenericBase,
            0x1039 => MyanmarCategory.Halant,
            (>= 0x1021 and <= 0x102A) or (>= 0x1052 and <= 0x1055) => MyanmarCategory.IndependentVowel,
            0x200C or 0x200D => MyanmarCategory.Joiner,
            0x103E or 0x1060 => MyanmarCategory.MedialHa,
            0x103C => MyanmarCategory.MedialRa,
            0x103D or 0x1082 => MyanmarCategory.MedialWa,
            0x103B or 0x105E or 0x105F => MyanmarCategory.MedialYa,
            0x104A or 0x104B => MyanmarCategory.Punctuation,
            0x1063 or 0x1064 or (>= 0x1069 and <= 0x106D) or 0xAA7B => MyanmarCategory.PwoTone,
            >= 0xAA7C and <= 0xAA7F => MyanmarCategory.Reserved,
            0x104C or 0x104D or 0x104F or 0x109E or 0x109F or 0xAA70 or (>= 0xAA77 and <= 0xAA79) => MyanmarCategory.Symbol,
            0x1038 or (>= 0x1087 and <= 0x108D) or 0x108F or (>= 0x109A and <= 0x109C) => MyanmarCategory.Visarga,
            0x102D or 0x102E or (>= 0x1033 and <= 0x1035) or (>= 0x1071 and <= 0x1074) or 0x1085 or 0x1086 or 0x109D => MyanmarCategory.VowelAbove,
            0x102F or 0x1030 or 0x1058 or 0x1059 => MyanmarCategory.VowelBelow,
            0x1031 or 0x1084 => MyanmarCategory.VowelPre,
            0x102B or 0x102C or 0x1056 or 0x1057 or 0x1062 or 0x1067 or 0x1068 or 0x1083 => MyanmarCategory.VowelPost,
            >= 0xFE00 and <= 0xFE0F => MyanmarCategory.VariationSelector,
            0x2060 => MyanmarCategory.WordJoiner,
            _ => MyanmarCategory.Other,
        };
    }

    /// <summary>Finds the end of the cluster that starts at a character (see the class remarks).</summary>
    /// <param name="codePoints">The characters of the item.</param>
    /// <param name="categories">The classes of the characters.</param>
    /// <param name="start">The index of the first character of the cluster.</param>
    /// <param name="broken">Receives <see langword="true"/> when the cluster has no base, so that a dotted circle stands in for it.</param>
    /// <param name="kinzi">Receives <see langword="true"/> when the cluster starts with a kinzi, the three characters before its base.</param>
    /// <returns>The index after the last character of the cluster, greater than <paramref name="start"/>.</returns>
    public static int FindClusterEnd(ReadOnlySpan<int> codePoints, ReadOnlySpan<MyanmarCategory> categories, int start, out bool broken, out bool kinzi)
    {
        broken = false;
        kinzi = false;
        int p = start;
        MyanmarCategory first = categories[start];
        if (IsBase(first))
        {
            // The kinzi: NGA, RA or Shan RHA, asat and halant, in front of a base.
            if (first == MyanmarCategory.Consonant && codePoints[p] is 0x1004 or 0x101B or 0x105A && At(categories, p + 1) == MyanmarCategory.Asat
                && At(categories, p + 2) == MyanmarCategory.Halant && IsBase(At(categories, p + 3)))
            {
                kinzi = true;
                p += 3;
            }

            p++;
            if (At(categories, p) == MyanmarCategory.VariationSelector)
            {
                p++;
            }
        }
        else if (IsCombining(first))
        {
            broken = true;
        }
        else
        {
            return start + 1;
        }

        // Stacked consonants and full vowels; a halant that has none ends the cluster.
        while (At(categories, p) == MyanmarCategory.Halant && At(categories, p + 1) is MyanmarCategory.Consonant or MyanmarCategory.IndependentVowel)
        {
            p += 2;
            if (At(categories, p) == MyanmarCategory.VariationSelector)
            {
                p++;
            }
        }

        if (At(categories, p) == MyanmarCategory.Halant)
        {
            return p + 1;
        }

        p = SkipAll(categories, p, MyanmarCategory.Asat);
        if (At(categories, p) == MyanmarCategory.MedialYa)
        {
            p = SkipOne(categories, p + 1, MyanmarCategory.Asat);
        }

        p = SkipOne(categories, p, MyanmarCategory.MedialRa);
        if (At(categories, p) == MyanmarCategory.MedialWa)
        {
            p++;
            if (At(categories, p) == MyanmarCategory.MedialHa)
            {
                p = SkipOne(categories, p + 1, MyanmarCategory.Asat);
            }
            else
            {
                p = SkipOne(categories, p, MyanmarCategory.Asat);
            }
        }
        else if (At(categories, p) == MyanmarCategory.MedialHa)
        {
            p = SkipOne(categories, p + 1, MyanmarCategory.Asat);
        }

        p = SkipAll(categories, p, MyanmarCategory.VowelPre);
        p = SkipAll(categories, p, MyanmarCategory.VowelAbove);
        p = SkipAll(categories, p, MyanmarCategory.VowelBelow);
        p = SkipAll(categories, p, MyanmarCategory.Anusvara);
        p = SkipDotBelow(categories, p);
        while (At(categories, p) == MyanmarCategory.VowelPost)
        {
            p = SkipOne(categories, p + 1, MyanmarCategory.MedialHa);
            p = SkipAll(categories, p, MyanmarCategory.Asat);
            p = SkipAll(categories, p, MyanmarCategory.VowelAbove);
            p = SkipAll(categories, p, MyanmarCategory.Anusvara);
            p = SkipDotBelow(categories, p);
        }

        while (At(categories, p) == MyanmarCategory.PwoTone)
        {
            p++;
            while (At(categories, p) is MyanmarCategory.Anusvara or MyanmarCategory.DotBelow or MyanmarCategory.Asat)
            {
                p++;
            }
        }

        p = SkipAll(categories, p, MyanmarCategory.Visarga);
        p = SkipOne(categories, p, MyanmarCategory.Joiner);
        return p == start ? start + 1 : p;
    }

    /// <inheritdoc />
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddFeature(IndicFeatureTags.Rphf);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pref);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Blwf);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pstf);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pres);
        builder.AddFeature(IndicFeatureTags.Abvs);
        builder.AddFeature(IndicFeatureTags.Blws);
        builder.AddFeature(IndicFeatureTags.Psts);
        builder.AddFeature(IndicFeatureTags.Abvm);
        builder.AddFeature(IndicFeatureTags.Blwm);
    }

    /// <inheritdoc />
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        int count = buffer.Count;
        if (count == 0)
        {
            return;
        }

        MyanmarCategory[] categories = ArrayPool<MyanmarCategory>.Shared.Rent(count);
        int[] codePoints = ArrayPool<int>.Shared.Rent(count);
        try
        {
            Span<GlyphInfo> infos = buffer.Info;
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                codePoints[i] = infos[i].CodePoint;
                categories[i] = GetCategory(codePoints[i]);
                any |= categories[i] != MyanmarCategory.Other;
            }

            if (any)
            {
                Reorder(buffer, infos, codePoints.AsSpan(0, count), categories.AsSpan(0, count));
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(codePoints);
            ArrayPool<MyanmarCategory>.Shared.Return(categories);
        }
    }

    private static MyanmarCategory At(ReadOnlySpan<MyanmarCategory> categories, int index)
    {
        return index < categories.Length ? categories[index] : MyanmarCategory.Other;
    }

    private static int SkipOne(ReadOnlySpan<MyanmarCategory> categories, int index, MyanmarCategory category)
    {
        return At(categories, index) == category ? index + 1 : index;
    }

    private static int SkipAll(ReadOnlySpan<MyanmarCategory> categories, int index, MyanmarCategory category)
    {
        while (At(categories, index) == category)
        {
            index++;
        }

        return index;
    }

    /// <summary>Skips a dot below and the asat that may follow it.</summary>
    private static int SkipDotBelow(ReadOnlySpan<MyanmarCategory> categories, int index)
    {
        return At(categories, index) == MyanmarCategory.DotBelow ? SkipOne(categories, index + 1, MyanmarCategory.Asat) : index;
    }

    private static bool IsBase(MyanmarCategory category)
    {
        return category is MyanmarCategory.Consonant or MyanmarCategory.IndependentVowel or MyanmarCategory.Digit or MyanmarCategory.GenericBase;
    }

    /// <summary>Tells whether a character combines with a base: the classes that continue a cluster.</summary>
    private static bool IsCombining(MyanmarCategory category)
    {
        return category is MyanmarCategory.Anusvara or MyanmarCategory.Asat or MyanmarCategory.DotBelow or MyanmarCategory.Halant or MyanmarCategory.MedialHa
            or MyanmarCategory.MedialRa or MyanmarCategory.MedialWa or MyanmarCategory.MedialYa or MyanmarCategory.PwoTone or MyanmarCategory.Visarga
            or MyanmarCategory.VowelAbove or MyanmarCategory.VowelBelow or MyanmarCategory.VowelPre or MyanmarCategory.VowelPost;
    }

    /// <summary>Reorders every cluster of the buffer.</summary>
    private static void Reorder(ShapingBuffer buffer, ReadOnlySpan<GlyphInfo> infos, ReadOnlySpan<int> codePoints, ReadOnlySpan<MyanmarCategory> categories)
    {
        List<(int Start, int End)>? merges = null;
        buffer.ClearOutput();
        int start = 0;
        while (start < infos.Length)
        {
            int end = FindClusterEnd(codePoints, categories, start, out bool broken, out bool kinzi);
            buffer.Index = start;
            if (end - start == 1 && !broken)
            {
                buffer.NextGlyph();
            }
            else if (WriteCluster(buffer, infos, categories, start, end, broken, kinzi, out int outputStart))
            {
                (merges ??= []).Add((outputStart, buffer.Output.Length));
            }

            start = end;
        }

        buffer.SwapBuffers();
        if (merges is not null)
        {
            foreach ((int mergeStart, int mergeEnd) in merges)
            {
                buffer.MergeClusters(mergeStart, mergeEnd);
            }
        }
    }

    /// <summary>Writes a cluster to the output in its reordered form, with the dotted circle it needs.</summary>
    /// <returns><see langword="true"/> when the characters of the cluster left their order.</returns>
    private static bool WriteCluster(
        ShapingBuffer buffer,
        ReadOnlySpan<GlyphInfo> infos,
        ReadOnlySpan<MyanmarCategory> categories,
        int start,
        int end,
        bool broken,
        bool kinzi,
        out int outputStart)
    {
        int length = end - start;
        bool circle = broken && buffer.CanGrow(1);
        int[] rented = ArrayPool<int>.Shared.Rent(length + 1);
        try
        {
            // The order of the output: indexes in the cluster, -1 for the dotted circle.
            Span<int> order = rented.AsSpan(0, length + 1);
            int written = 0;
            int baseIndex = kinzi ? 3 : 0;
            int rest = broken ? 0 : baseIndex + 1;
            for (int j = rest; j < length; j++)
            {
                if (categories[start + j] == MyanmarCategory.VowelPre)
                {
                    order[written++] = j;
                }
            }

            for (int j = rest; j < length; j++)
            {
                if (categories[start + j] == MyanmarCategory.MedialRa)
                {
                    order[written++] = j;
                }
            }

            if (broken)
            {
                if (circle)
                {
                    order[written++] = -1;
                }
            }
            else
            {
                order[written++] = baseIndex;
                for (int j = 0; j < baseIndex; j++)
                {
                    order[written++] = j;
                }
            }

            // The rest in order, an anusvara after below-base vowels in front of them.
            int j2 = rest;
            while (j2 < length)
            {
                MyanmarCategory c = categories[start + j2];
                if (c is MyanmarCategory.VowelPre or MyanmarCategory.MedialRa)
                {
                    j2++;
                    continue;
                }

                if (c != MyanmarCategory.VowelBelow)
                {
                    order[written++] = j2++;
                    continue;
                }

                int belowEnd = j2;
                while (belowEnd < length && categories[start + belowEnd] == MyanmarCategory.VowelBelow)
                {
                    belowEnd++;
                }

                int anusvaraEnd = belowEnd;
                while (anusvaraEnd < length && categories[start + anusvaraEnd] == MyanmarCategory.Anusvara)
                {
                    anusvaraEnd++;
                }

                for (int k = belowEnd; k < anusvaraEnd; k++)
                {
                    order[written++] = k;
                }

                for (int k = j2; k < belowEnd; k++)
                {
                    order[written++] = k;
                }

                j2 = anusvaraEnd;
            }

            outputStart = buffer.Output.Length;
            bool moved = false;
            int expected = 0;
            for (int k = 0; k < written; k++)
            {
                ref GlyphInfo glyph = ref buffer.OutputGlyph(0);
                if (order[k] < 0)
                {
                    glyph = infos[start];
                    glyph.CodePoint = DottedCircle;
                    glyph.CombiningClass = 0;
                    glyph.Indic = default;
                    continue;
                }

                glyph = infos[start + order[k]];
                moved |= order[k] != expected;
                expected++;
            }

            buffer.Index = end;
            return moved;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }
}
