// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>The masks of the Indic features that apply to some glyphs only, from a <see cref="FeaturePlan"/>; 0 for a feature the face lacks.</summary>
/// <param name="Rphf">The mask of <c>rphf</c>: the Ra and halant that form the reph.</param>
/// <param name="Half">The mask of <c>half</c>: the consonants before the base and their halants.</param>
/// <param name="Pref">The mask of <c>pref</c>: the halant and Ra of a pre-base-reordering Ra.</param>
/// <param name="Blwf">The mask of <c>blwf</c>: the consonants after the base and their halants.</param>
/// <param name="Pstf">The mask of <c>pstf</c>: the consonants after the base and their halants.</param>
internal readonly record struct IndicMasks(uint Rphf, uint Half, uint Pref, uint Blwf, uint Pstf)
{
    /// <summary>Gets the masks of a plan.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The masks.</returns>
    public static IndicMasks From(FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return new IndicMasks(
            plan.GetMask(IndicFeatureTags.Rphf),
            plan.GetMask(IndicFeatureTags.Half),
            plan.GetMask(IndicFeatureTags.Pref),
            plan.GetMask(IndicFeatureTags.Blwf),
            plan.GetMask(IndicFeatureTags.Pstf));
    }

    /// <summary>Gets all the masks together.</summary>
    public uint All => Rphf | Half | Pref | Blwf | Pstf;
}

/// <summary>
/// The syllable analysis and reordering of the Indic shaper (chapter 12 section 6.10.1 step 4, FR-LYT-173) for Devanagari, Bengali,
/// Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada and Malayalam, after the Microsoft Indic script development specifications:
/// preparation (split matras, dotted circles), initial reordering before the basic shaping features, and final reordering after them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Preparation</b>, on characters before mapping: a matra whose canonical decomposition is made of matras (a split matra, such as
/// Bengali O U+09CB = U+09C7 U+09BE) is replaced by its parts when the face maps them all. The syllables are found
/// (<see cref="IndicSyllableMachine"/>) and a dotted circle U+25CC is put before the marks of every broken syllable, which so becomes a
/// stand-alone cluster: its marks render on the dotted circle, or on the missing glyph when the face lacks it.
/// </para>
/// <para>
/// <b>Initial reordering</b>, on glyphs after mapping: the reph is found (the syllable starts with Ra and halant, not followed by a
/// joiner, there is a consonant after them, and the face forms <c>rphf</c> of Ra and halant), then the base consonant: from the end of
/// the syllable backwards, the first consonant that is not preceded by a halant, or whose halant and consonant form neither a
/// below-base form nor a post-base form (post-base only after no below-base form was found, since post-base forms follow below-base
/// ones) nor the pre-base form of the last Ra; else the first consonant after the reph. Every glyph gets a position: the reph
/// <see cref="IndicPosition.Start"/>, consonants before the base <see cref="IndicPosition.PreBaseConsonant"/>, the base
/// <see cref="IndicPosition.BaseConsonant"/>, consonants after it below-base or post-base by their form; matras and syllable modifiers
/// their class (<see cref="IndicCategories"/>); nukta, joiners and the anudatta the position of the glyph before them; a halant the
/// position of the consonant after it when that consonant follows the base, else the position of the glyph before it. The glyphs are
/// sorted by position, stably, so pre-base matras go to the start, after the reph. A face of the old specifications (<c>deva</c> rather
/// than <c>dev2</c>) wants the halant after a below-base or post-base consonant, and its forms are tested on consonant and halant.
/// Finally the masks of <c>rphf</c>, <c>half</c>, <c>pref</c>, <c>blwf</c> and <c>pstf</c> are set by position; a ZWNJ after a
/// consonant and halant keeps them from forming a half form.
/// </para>
/// <para>
/// <b>Final reordering</b>, after the basic shaping features: pre-base matras move after the last halant before the main (base)
/// consonant that no form consumed, and after a joiner following it; without one they stay before the half forms. A formed reph (the
/// halant after Ra is gone, or the character is a reph itself) moves, unless its class is after the post-base consonants, after the
/// first such halant between it and the main consonant; otherwise before the first glyph after the main consonant whose position is
/// after the reph's class, skipping a pre-base-reordering Ra and, for a reph of Devanagari and Gujarati, which stands on the vowel sign to
/// the right of the consonant (Unicode Standard section 12.1), every matra; else to the end of the syllable. A formed pre-base form moves after the last
/// such halant before the main consonant, else immediately before it. The clusters whose glyphs cross merge.
/// </para>
/// </remarks>
internal static class IndicReordering
{
    private const int DottedCircle = 0x25CC;
    private const int TeluguRa = 0x0C30;

    /// <summary>The longest split matra: its parts after full canonical decomposition.</summary>
    private const int MaxSplitParts = 4;

    /// <summary>Prepares the characters of an Indic item before mapping: splits split matras and puts dotted circles before broken syllables.</summary>
    /// <param name="buffer">The buffer of characters, outside a substitution pass.</param>
    /// <param name="hasGlyph">Tells whether the face maps a character.</param>
    public static void Prepare(ShapingBuffer buffer, Func<int, bool> hasGlyph)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(hasGlyph);
        SplitMatras(buffer, hasGlyph);
        IndicCategories.Assign(buffer.Info);
        if (!IndicSyllableMachine.FindSyllables(buffer.Info))
        {
            return;
        }

        buffer.ClearOutput();
        int previousSyllable = -1;
        while (buffer.Index < buffer.Count)
        {
            ref GlyphInfo current = ref buffer.Current;
            bool startsBroken = current.Indic.SyllableType == IndicSyllableType.Broken && current.Indic.Syllable != previousSyllable;
            previousSyllable = current.Indic.Syllable;
            if (startsBroken && current.Indic.Category == IndicCategory.Repha)
            {
                // The dot reph is written before its base: the dotted circle comes after it.
                buffer.NextGlyph();
                if (buffer.Index >= buffer.Count || buffer.Current.Indic.Syllable != previousSyllable)
                {
                    continue;
                }
            }

            if (startsBroken && buffer.CanGrow(1))
            {
                ref GlyphInfo circle = ref buffer.OutputGlyph(0);
                circle.CodePoint = DottedCircle;
                circle.CombiningClass = 0;
                circle.Indic.Category = IndicCategory.DottedCircle;
                circle.Indic.Position = IndicPosition.BaseConsonant;
            }

            buffer.NextGlyph();
        }

        buffer.SwapBuffers();
    }

    /// <summary>
    /// Finds the syllables of the mapped glyphs and reorders each (initial reordering), then sets the masks of the features that apply to
    /// some glyphs only.
    /// </summary>
    /// <param name="buffer">The mapped buffer, outside a substitution pass.</param>
    /// <param name="forms">The forms of the face.</param>
    /// <param name="masks">The masks of the plan.</param>
    public static void InitialReorder(ShapingBuffer buffer, IIndicFontForms forms, IndicMasks masks)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(forms);
        Span<GlyphInfo> infos = buffer.Info;
        IndicCategories.Assign(infos);
        IndicSyllableMachine.FindSyllables(infos);
        long[]? keys = null;
        int start = 0;
        while (start < infos.Length)
        {
            int end = SyllableEnd(infos, start);
            if (infos[start].Indic.SyllableType is IndicSyllableType.Consonant or IndicSyllableType.Vowel or IndicSyllableType.Standalone)
            {
                // What a glyph of the syllable looks like and where it stands depends on all of it. Its clusters stay apart where the
                // glyphs do not cross them; ShapingBuffer.MakeClustersMonotonic merges the others in the end.
                SafeToBreak.Mark(buffer, start, end, true);
                keys ??= new long[infos.Length];
                ReorderInitially(infos[start..end], forms, masks, keys);
            }

            start = end;
        }
    }

    /// <summary>The final reordering, as the pause after the basic shaping features (<see cref="GsubPauseHandler"/>).</summary>
    /// <param name="buffer">The buffer after the basic shaping features.</param>
    /// <param name="face">The face.</param>
    /// <param name="plan">The plan.</param>
    public static void FinalReorder(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        // The positions and marks set by initial reordering tell all that final reordering needs; face and plan are not used.
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(plan);
        FinalReorder(buffer);
    }

    /// <summary>Reorders every syllable after the basic shaping features: pre-base matras, reph and pre-base forms.</summary>
    /// <param name="buffer">The buffer, outside a substitution pass.</param>
    public static void FinalReorder(ShapingBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Span<GlyphInfo> infos = buffer.Info;
        int start = 0;
        while (start < infos.Length)
        {
            int end = SyllableEnd(infos, start);
            if (infos[start].Indic.SyllableType is IndicSyllableType.Consonant or IndicSyllableType.Vowel or IndicSyllableType.Standalone)
            {
                ReorderFinally(infos[start..end]);
            }

            start = end;
        }
    }

    /// <summary>Gets the end of the syllable that starts at a glyph: the first glyph after it with another syllable number.</summary>
    private static int SyllableEnd(ReadOnlySpan<GlyphInfo> infos, int start)
    {
        byte syllable = infos[start].Indic.Syllable;
        int end = start + 1;
        while (end < infos.Length && infos[end].Indic.Syllable == syllable)
        {
            end++;
        }

        return end;
    }

    private static void SplitMatras(ShapingBuffer buffer, Func<int, bool> hasGlyph)
    {
        Span<int> parts = stackalloc int[MaxSplitParts];
        bool any = false;
        foreach (ref readonly GlyphInfo info in buffer.Info)
        {
            if (TrySplit(info.CodePoint, parts, hasGlyph, out _))
            {
                any = true;
                break;
            }
        }

        if (!any)
        {
            return;
        }

        buffer.ClearOutput();
        while (buffer.Index < buffer.Count)
        {
            if (TrySplit(buffer.Current.CodePoint, parts, hasGlyph, out int count) && buffer.CanGrow(count - 1))
            {
                for (int i = 0; i < count; i++)
                {
                    ref GlyphInfo part = ref buffer.OutputGlyph(0);
                    part.CodePoint = parts[i];
                    part.CombiningClass = 0;
                }

                buffer.SkipGlyph();
            }
            else
            {
                buffer.NextGlyph();
            }
        }

        buffer.SwapBuffers();
    }

    /// <summary>Gets the parts of a split matra: its full canonical decomposition, when it has at least two parts, all matras the face maps.</summary>
    private static bool TrySplit(int codePoint, Span<int> parts, Func<int, bool> hasGlyph, out int count)
    {
        count = 0;
        if (IndicCategories.GetCategory(codePoint) != IndicCategory.Matra || !Decompose(codePoint, parts, ref count) || count < 2)
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            if (IndicCategories.GetCategory(parts[i]) != IndicCategory.Matra || !hasGlyph(parts[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Decompose(int codePoint, Span<int> parts, ref int count)
    {
        if (!UnicodeData.TryGetCanonicalDecomposition(codePoint, out ReadOnlySpan<int> mapping))
        {
            if (count >= parts.Length)
            {
                return false;
            }

            parts[count++] = codePoint;
            return true;
        }

        foreach (int part in mapping)
        {
            if (!Decompose(part, parts, ref count))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reorders one syllable before the basic shaping features and sets its masks.</summary>
    /// <param name="s">The glyphs of the syllable.</param>
    /// <param name="forms">The forms of the face.</param>
    /// <param name="masks">The masks.</param>
    /// <param name="keys">Scratch space, at least as long as the syllable.</param>
    /// <returns><see langword="true"/> when glyphs moved.</returns>
    internal static bool ReorderInitially(Span<GlyphInfo> s, IIndicFontForms forms, IndicMasks masks, long[] keys)
    {
        int n = s.Length;
        IndicSyllableType type = s[0].Indic.SyllableType;

        // The reph: a character that is the reph, or Ra and halant before a base whose rphf form the face has.
        int limit = 0;
        if (s[0].Indic.Category == IndicCategory.Repha)
        {
            s[0].Indic.Flags |= IndicFlags.Reph;
            s[0].Indic.Position = IndicPosition.Start;
            limit = 1;
        }
        else if (n >= 3 && s[0].Indic.Category == IndicCategory.Ra && s[0].CodePoint != TeluguRa && s[1].Indic.Category == IndicCategory.Halant
            && !IndicSyllableMachine.IsJoiner(s[2].Indic.Category) && HasBaseAfter(s, 2, type)
            && forms.HasForm(IndicFeatureTags.Rphf, s[0].GlyphId, s[1].GlyphId))
        {
            for (int i = 0; i < 2; i++)
            {
                s[i].Indic.Flags |= IndicFlags.Reph;
                s[i].Indic.Position = IndicPosition.Start;
            }

            limit = 2;
        }
        else if (n >= 3 && IsExplicitReph(s, type, forms))
        {
            for (int i = 0; i < 3; i++)
            {
                s[i].Indic.Flags |= IndicFlags.Reph;
                s[i].Indic.Position = IndicPosition.Start;
            }

            limit = 3;
        }

        int baseIndex = type == IndicSyllableType.Consonant ? FindBase(s, limit, forms) : limit;
        int lastRa = LastPrefRa(s, baseIndex, forms);

        // Positions of consonants, the base, matras and signs.
        for (int i = limit; i < n; i++)
        {
            ref IndicGlyphData data = ref s[i].Indic;
            if (i == baseIndex)
            {
                data.Position = IndicPosition.BaseConsonant;
            }
            else if (IndicSyllableMachine.IsConsonant(data.Category))
            {
                data.Position = i < baseIndex ? IndicPosition.PreBaseConsonant : PostBasePosition(s, i, i == lastRa, forms);
            }
        }

        // Nukta, halant, joiners and the anudatta go with a neighbour.
        for (int i = limit; i < n; i++)
        {
            ref IndicGlyphData data = ref s[i].Indic;
            if (i == baseIndex)
            {
                continue;
            }

            IndicPosition previous = i > limit ? s[i - 1].Indic.Position : IndicPosition.BaseConsonant;
            switch (data.Category)
            {
                case IndicCategory.Halant:
                    int consonant = i + 1 < n && IndicSyllableMachine.IsJoiner(s[i + 1].Indic.Category) ? i + 2 : i + 1;
                    data.Position = consonant < n && consonant > baseIndex && IndicSyllableMachine.IsConsonant(s[consonant].Indic.Category)
                        ? s[consonant].Indic.Position
                        : previous;
                    break;
                case IndicCategory.Nukta or IndicCategory.Zwj or IndicCategory.Zwnj or IndicCategory.Anudatta:
                    data.Position = previous;
                    break;
                case IndicCategory.Vowel or IndicCategory.Placeholder or IndicCategory.DottedCircle or IndicCategory.Symbol:
                    data.Position = i < baseIndex ? IndicPosition.PreBaseConsonant : IndicPosition.BaseConsonant;
                    break;
                default:
                    break;
            }
        }

        if (lastRa >= 0)
        {
            s[lastRa].Indic.Flags |= IndicFlags.Pref;
            s[lastRa - 1].Indic.Flags |= IndicFlags.Pref;
        }

        bool moved = Sort(s, keys);
        if (forms.IsOldSpec)
        {
            moved |= MoveHalantsAfterPostBaseConsonants(s);
        }

        SetMasks(s, masks);
        return moved;
    }

    /// <summary>
    /// Tells whether the syllable starts with the reph of Telugu, which only Ra, halant and ZWJ ask for (Unicode Standard section 12.7):
    /// without the joiner, Ra stays a full letter with the following consonant below it.
    /// </summary>
    private static bool IsExplicitReph(ReadOnlySpan<GlyphInfo> s, IndicSyllableType type, IIndicFontForms forms)
    {
        return s[0].CodePoint == TeluguRa && s[1].Indic.Category == IndicCategory.Halant && s[2].Indic.Category == IndicCategory.Zwj && HasBaseAfter(s, 3, type)
            && (forms.HasForm(IndicFeatureTags.Rphf, s[0].GlyphId, s[1].GlyphId, s[2].GlyphId) || forms.HasForm(IndicFeatureTags.Rphf, s[0].GlyphId, s[1].GlyphId));
    }

    /// <summary>Tells whether a base follows the reph candidate: a consonant in a consonant syllable, the vowel or placeholder in the others.</summary>
    private static bool HasBaseAfter(ReadOnlySpan<GlyphInfo> s, int from, IndicSyllableType type)
    {
        if (type != IndicSyllableType.Consonant)
        {
            return true;
        }

        for (int i = from; i < s.Length; i++)
        {
            if (IndicSyllableMachine.IsConsonant(s[i].Indic.Category))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds the base consonant of a consonant syllable (see the class remarks); the length of the syllable when it ends in a half form.</summary>
    private static int FindBase(ReadOnlySpan<GlyphInfo> s, int limit, IIndicFontForms forms)
    {
        int baseIndex = -1;
        bool seenBelow = false;
        bool last = true;
        for (int i = s.Length - 1; i >= limit; i--)
        {
            if (baseIndex < 0 && s[i].Indic.Category == IndicCategory.Zwj && i > limit && s[i - 1].Indic.Category == IndicCategory.Halant)
            {
                // No consonant follows the halant and ZWJ, which ask for the half form: every consonant is one before the base.
                return s.Length;
            }

            if (!IndicSyllableMachine.IsConsonant(s[i].Indic.Category))
            {
                continue;
            }

            baseIndex = i;
            bool isLast = last;
            last = false;
            if (i == limit || s[i - 1].Indic.Category != IndicCategory.Halant)
            {
                // Not after a halant (or after a joiner and halant, which ask for the half form): the base.
                break;
            }

            (ushort first, ushort second) = Pair(s[i - 1].GlyphId, s[i].GlyphId, forms);
            if (isLast && s[i].Indic.Category == IndicCategory.Ra && forms.HasForm(IndicFeatureTags.Pref, first, second))
            {
                continue;
            }

            if (forms.HasForm(IndicFeatureTags.Blwf, first, second))
            {
                seenBelow = true;
                continue;
            }

            if (!seenBelow && forms.HasForm(IndicFeatureTags.Pstf, first, second))
            {
                continue;
            }

            break;
        }

        return baseIndex < 0 ? limit : baseIndex;
    }

    /// <summary>Gets the index of the last consonant of the syllable when it is a Ra after the base, after a halant, with a pre-base form; else -1.</summary>
    private static int LastPrefRa(ReadOnlySpan<GlyphInfo> s, int baseIndex, IIndicFontForms forms)
    {
        for (int i = s.Length - 1; i > baseIndex; i--)
        {
            if (!IndicSyllableMachine.IsConsonant(s[i].Indic.Category))
            {
                continue;
            }

            if (s[i].Indic.Category == IndicCategory.Ra && s[i - 1].Indic.Category == IndicCategory.Halant)
            {
                (ushort first, ushort second) = Pair(s[i - 1].GlyphId, s[i].GlyphId, forms);
                if (forms.HasForm(IndicFeatureTags.Pref, first, second))
                {
                    return i;
                }
            }

            return -1;
        }

        return -1;
    }

    /// <summary>Gets the position of a consonant after the base: below-base or post-base by its form; below-base when it has neither.</summary>
    private static IndicPosition PostBasePosition(ReadOnlySpan<GlyphInfo> s, int i, bool pref, IIndicFontForms forms)
    {
        if (pref)
        {
            return IndicPosition.PostBaseConsonant;
        }

        if (s[i - 1].Indic.Category == IndicCategory.Halant)
        {
            (ushort first, ushort second) = Pair(s[i - 1].GlyphId, s[i].GlyphId, forms);
            if (!forms.HasForm(IndicFeatureTags.Blwf, first, second) && forms.HasForm(IndicFeatureTags.Pstf, first, second))
            {
                return IndicPosition.PostBaseConsonant;
            }
        }

        return IndicPosition.BelowBaseConsonant;
    }

    /// <summary>The glyph pair a below-base, post-base or pre-base form is tested on: halant and consonant, or consonant and halant for old faces.</summary>
    private static (ushort First, ushort Second) Pair(ushort halant, ushort consonant, IIndicFontForms forms)
    {
        return forms.IsOldSpec ? (consonant, halant) : (halant, consonant);
    }

    /// <summary>Sorts the glyphs of a syllable by position, stably; a pre-base matra of class BeforeMain sorts with those of class BeforeHalf.</summary>
    private static bool Sort(Span<GlyphInfo> s, long[] keys)
    {
        bool sorted = true;
        for (int i = 1; i < s.Length && sorted; i++)
        {
            sorted = SortPosition(s[i - 1]) <= SortPosition(s[i]);
        }

        if (sorted)
        {
            return false;
        }

        Span<long> span = keys.AsSpan(0, s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            span[i] = ((long)SortPosition(s[i]) << 32) | (uint)i;
        }

        span.Sort(s);
        return true;
    }

    private static int SortPosition(in GlyphInfo info)
    {
        return info.Indic.Position == IndicPosition.BeforeMain ? (int)IndicPosition.BeforeHalf : (int)info.Indic.Position;
    }

    /// <summary>For an old face: moves a halant before a below-base or post-base consonant after the consonant and its nukta.</summary>
    private static bool MoveHalantsAfterPostBaseConsonants(Span<GlyphInfo> s)
    {
        bool moved = false;
        for (int i = 0; i + 1 < s.Length; i++)
        {
            if (s[i].Indic.Category != IndicCategory.Halant || !IndicSyllableMachine.IsConsonant(s[i + 1].Indic.Category)
                || s[i + 1].Indic.Position is not (IndicPosition.BelowBaseConsonant or IndicPosition.PostBaseConsonant))
            {
                continue;
            }

            int to = i + 1;
            while (to + 1 < s.Length && s[to + 1].Indic.Category == IndicCategory.Nukta)
            {
                to++;
            }

            Rotate(s[i..(to + 1)], 1);
            moved = true;
            i = to;
        }

        return moved;
    }

    /// <summary>Sets the masks of the features that apply to some glyphs only, by position.</summary>
    private static void SetMasks(Span<GlyphInfo> s, IndicMasks masks)
    {
        uint all = masks.All;
        for (int i = 0; i < s.Length; i++)
        {
            ref GlyphInfo info = ref s[i];
            uint mask = info.Indic.Position switch
            {
                IndicPosition.Start when (info.Indic.Flags & IndicFlags.Reph) != 0 => masks.Rphf,
                IndicPosition.PreBaseConsonant => masks.Half,
                IndicPosition.BelowBaseConsonant or IndicPosition.PostBaseConsonant => masks.Blwf | masks.Pstf,
                _ => 0,
            };

            if ((info.Indic.Flags & IndicFlags.Pref) != 0)
            {
                mask = masks.Pref;
            }

            info.Mask = (info.Mask & ~all) | mask;
        }

        // A ZWNJ after a consonant and halant keeps them from forming a half form.
        for (int i = 1; i + 1 < s.Length; i++)
        {
            if (s[i].Indic.Category == IndicCategory.Halant && s[i + 1].Indic.Category == IndicCategory.Zwnj)
            {
                for (int j = i; j >= 0 && (j == i || s[j].Indic.Category == IndicCategory.Nukta || IndicSyllableMachine.IsConsonant(s[j].Indic.Category)); j--)
                {
                    s[j].Mask &= ~masks.Half;
                    if (IndicSyllableMachine.IsConsonant(s[j].Indic.Category))
                    {
                        break;
                    }
                }
            }
        }
    }

    /// <summary>Reorders one syllable after the basic shaping features.</summary>
    /// <param name="s">The glyphs of the syllable.</param>
    /// <returns><see langword="true"/> when glyphs moved.</returns>
    internal static bool ReorderFinally(Span<GlyphInfo> s)
    {
        int n = s.Length;
        int baseIndex = FindFinalBase(s);
        bool moved = false;

        // Pre-base matras: after the last halant before the base that no form consumed.
        int matraStart = -1;
        for (int i = 0; i < baseIndex; i++)
        {
            if (IsPreBaseMatra(s[i]))
            {
                matraStart = i;
                break;
            }
        }

        if (matraStart >= 0)
        {
            int matraEnd = matraStart;
            while (matraEnd < baseIndex && IsPreBaseMatra(s[matraEnd]))
            {
                matraEnd++;
            }

            int target = AfterLastStandaloneHalant(s, matraEnd, baseIndex);
            if (target > matraEnd)
            {
                Rotate(s[matraStart..target], matraEnd - matraStart);
                moved = true;
            }
        }

        // The reph.
        if ((s[0].Indic.Flags & IndicFlags.Reph) != 0 && IsRephFormed(s))
        {
            IndicPosition rephClass = IndicCategories.GetPosition(s[0].CodePoint);
            int target = -1;
            if (rephClass != IndicPosition.AfterPostscript)
            {
                for (int i = 1; i < baseIndex; i++)
                {
                    if (IsStandaloneHalant(s[i]))
                    {
                        target = SkipJoiners(s, i + 1, baseIndex);
                        break;
                    }
                }
            }

            if (target < 0)
            {
                target = baseIndex + 1;
                while (target < n
                    && (s[target].Indic.Position <= rephClass
                        || (s[target].Indic.Flags & IndicFlags.Pref) != 0
                        || (rephClass == IndicPosition.BeforePostscript && s[target].Indic.Category == IndicCategory.Matra)))
                {
                    target++;
                }
            }

            if (target > 1)
            {
                Rotate(s[..target], 1);
                moved = true;
                if (target > baseIndex)
                {
                    baseIndex--;
                }
            }
        }

        // A formed pre-base form: one glyph left of the halant and Ra marked for it.
        int prefIndex = -1;
        int prefCount = 0;
        for (int i = baseIndex + 1; i < n; i++)
        {
            if ((s[i].Indic.Flags & IndicFlags.Pref) != 0)
            {
                prefIndex = prefCount == 0 ? i : prefIndex;
                prefCount++;
            }
        }

        if (prefCount == 1)
        {
            int target = AfterLastStandaloneHalant(s, 0, baseIndex);
            if (target == 0)
            {
                target = baseIndex;
            }

            Rotate(s[target..(prefIndex + 1)], prefIndex - target);
            moved |= prefIndex != target;
        }

        return moved;
    }

    /// <summary>Gets the main consonant after the basic features: the glyph with the base position, else the last pre-base consonant left (a ligature with the base).</summary>
    private static int FindFinalBase(ReadOnlySpan<GlyphInfo> s)
    {
        int fallback = -1;
        for (int i = 0; i < s.Length; i++)
        {
            IndicPosition position = s[i].Indic.Position;
            if (position == IndicPosition.BaseConsonant && IsBaseLike(s[i].Indic.Category))
            {
                return i;
            }

            if (position == IndicPosition.PreBaseConsonant && IsBaseLike(s[i].Indic.Category))
            {
                fallback = i;
            }
        }

        return fallback >= 0 ? fallback : s.Length - 1;
    }

    private static bool IsBaseLike(IndicCategory category)
    {
        return category is IndicCategory.Consonant or IndicCategory.Ra or IndicCategory.Vowel or IndicCategory.Placeholder or IndicCategory.DottedCircle
            or IndicCategory.Symbol;
    }

    private static bool IsPreBaseMatra(in GlyphInfo info)
    {
        return info.Indic.Category == IndicCategory.Matra && info.Indic.Position is IndicPosition.BeforeHalf or IndicPosition.BeforeMain;
    }

    /// <summary>A halant glyph no form consumed: it is still a glyph of its own (a ligature that starts with a halant is not one).</summary>
    private static bool IsStandaloneHalant(in GlyphInfo info)
    {
        return info.Indic.Category == IndicCategory.Halant && (info.Properties & GlyphProperties.Ligature) == 0 && (info.Indic.Flags & IndicFlags.Pref) == 0;
    }

    /// <summary>Gets the index after the last stand-alone halant in a range, and after the joiners that follow it; <paramref name="from"/> when there is none.</summary>
    private static int AfterLastStandaloneHalant(ReadOnlySpan<GlyphInfo> s, int from, int to)
    {
        for (int i = to - 1; i >= from; i--)
        {
            if (IsStandaloneHalant(s[i]))
            {
                return SkipJoiners(s, i + 1, to);
            }
        }

        return from;
    }

    private static int SkipJoiners(ReadOnlySpan<GlyphInfo> s, int index, int limit)
    {
        while (index < limit && IndicSyllableMachine.IsJoiner(s[index].Indic.Category))
        {
            index++;
        }

        return index;
    }

    /// <summary>Tells whether the reph formed: the character is the reph itself, or the halant after Ra is gone.</summary>
    private static bool IsRephFormed(ReadOnlySpan<GlyphInfo> s)
    {
        if (s[0].Indic.Category == IndicCategory.Repha)
        {
            return true;
        }

        return s.Length < 2 || !(s[1].Indic.Category == IndicCategory.Halant && (s[1].Indic.Flags & IndicFlags.Reph) != 0);
    }

    /// <summary>Rotates a span left by a number of elements: they move to its end.</summary>
    private static void Rotate(Span<GlyphInfo> span, int count)
    {
        if (count <= 0 || count >= span.Length)
        {
            return;
        }

        span[..count].Reverse();
        span[count..].Reverse();
        span.Reverse();
    }
}
