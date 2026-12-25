// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Shaping;

/// <summary>The classes of the characters of the Khmer shaper (chapter 12 FR-LYT-174), after the table of character classes of the Microsoft Khmer script development specification.</summary>
internal enum KhmerCategory : byte
{
    /// <summary>A character the shaper does not treat specially: punctuation, currency signs, reserved code points and every other script.</summary>
    Other,

    /// <summary>A consonant whose subscript form goes below the base (subscript type 1).</summary>
    Consonant,

    /// <summary>The consonant RO (U+179A), whose subscript has an arm to the left of the base (subscript type 2).</summary>
    ConsonantRo,

    /// <summary>A consonant whose subscript has an arm to the right of the base (subscript type 3).</summary>
    ConsonantType3,

    /// <summary>An independent vowel that has a subscript form (U+17A3 to U+17B3).</summary>
    IndependentVowel,

    /// <summary>An independent vowel without a subscript form (U+17B4, U+17B5).</summary>
    IndependentVowelNoSubscript,

    /// <summary>A digit.</summary>
    Number,

    /// <summary>COENG (U+17D2).</summary>
    Coeng,

    /// <summary>A vowel sign written before the base (U+17C1 to U+17C3).</summary>
    PreVowel,

    /// <summary>A vowel sign written below the base (U+17BB to U+17BD).</summary>
    BelowVowel,

    /// <summary>A vowel sign written above the base (U+17B7 to U+17BA).</summary>
    AboveVowel,

    /// <summary>The vowel sign OE (U+17BE): a pre-base part and an above-base part.</summary>
    AboveVowelSplit,

    /// <summary>The vowel sign AA (U+17B6), written after the base.</summary>
    PostVowel,

    /// <summary>A vowel sign with a pre-base part and a post-base part (U+17BF, U+17C0, U+17C4, U+17C5).</summary>
    PostVowelSplit,

    /// <summary>A register shifter, MUUSIKATOAN or TRIISAP (U+17C9, U+17CA).</summary>
    RegisterShifter,

    /// <summary>ROBAT (U+17CC).</summary>
    Robat,

    /// <summary>A sign written above the base.</summary>
    AboveSign,

    /// <summary>A sign written after the base (U+17C7, U+17C8).</summary>
    PostSign,

    /// <summary>ZERO WIDTH JOINER.</summary>
    Joiner,

    /// <summary>ZERO WIDTH NON-JOINER.</summary>
    NonJoiner,

    /// <summary>The dotted circle (U+25CC), which a syllable without a base gets.</summary>
    DottedCircle,
}

/// <summary>
/// The Khmer shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-174), after the Microsoft specification "Developing OpenType Fonts
/// for Khmer Script": syllable analysis, the reordering of pre-base vowels and of COENG RO, the split vowels, the dotted circle of a
/// syllable without a base, and the features in the order of the specification.
/// </summary>
/// <remarks>
/// <para>
/// <b>Syllables.</b> A syllable is a consonant, an independent vowel or a digit, up to two subscripts (COENG and a consonant or
/// independent vowel; the types of the subscripts, one for below the base, two for the arm to the left and three for the arm to the
/// right, may only grow, and only types one and three may repeat), then a vowel sign (at most one), register shifters, ROBAT, signs and
/// joiners in any order. Whatever violates this starts a new syllable: more than one vowel, a third subscript, a subscript out of order,
/// and a character that cannot follow the base. A syllable that does not start with a base (a vowel sign, a sign, a COENG) gets a dotted
/// circle in front of it as its base, which is not part of the text (the glyph array of the specification's ScriptShape). The tail
/// order <c>[PreV|BlwV] [RegShift] [AbvV] {AbvS} [PstV] [PstS]</c> of the specification is the canonical order of input; real text puts
/// an above sign after a post-base vowel (AA and NIKAHIT), so the order is not enforced.
/// </para>
/// <para>
/// <b>Reordering</b>, on characters before mapping: a pre-base vowel (U+17C1 to U+17C3) moves to the start of the syllable; COENG and
/// RO, the subscript of type two, move to immediately before the base, after the pre-base vowel; a vowel with an above or a post-base
/// part (U+17BE, U+17BF, U+17C0, U+17C4, U+17C5) gets a copy of U+17C1 at the start of the syllable when the face maps U+17C1, so that
/// the vowel itself is the other part. Each syllable that changed order has its clusters merged.
/// </para>
/// <para>
/// <b>Features.</b> The glyphs get the masks of the features that apply to some glyphs only, as the specification assigns them:
/// <c>pref</c> to COENG RO; <c>blwf</c> and <c>pstf</c> to COENG and the consonant of another subscript; <c>blwf</c> to a register shifter immediately
/// before an above vowel (a ZWNJ between them keeps it above); <c>abvf</c> to U+17BE; <c>pstf</c> to the vowels with a post-base part. The
/// specification gives <c>blwf</c> to subscripts of type one and <c>pstf</c> to those of type three, but fonts put a letter under the feature of the form they draw:
/// Noto Sans Khmer has the subscripts of U+179E and U+17A1 (type three) in <c>blwf</c>, and they would be lost. Then the stages <c>pref</c>, <c>blwf</c>, <c>abvf</c>, <c>pstf</c>,
/// <c>cfar</c> (section 6.10.3), each over the whole item before the next, then <c>pres</c>, <c>abvs</c>, <c>blws</c> and <c>psts</c>
/// together (the specification lists <c>blws</c> before <c>abvs</c>; the lookups of one stage run in lookup-list order, which the font
/// writes as the specification asks), then the default features (<c>clig</c> among them); <c>abvm</c> and <c>blwm</c> join the
/// positioning features.
/// </para>
/// <para>
/// The glyph data of a syllable lives in <see cref="GlyphInfo.Indic"/> (<see cref="IndicGlyphData.Flags"/>, whose bits this shaper
/// owns for Khmer text) from analysis to the masks; the Indic shaper never sees Khmer glyphs. The specification's remark that the
/// <c>abvf</c> feature turns RO and COENG into ROBAT, and the legacy sequence it refers to, are not implemented: U+17CC is the encoded
/// ROBAT.
/// </para>
/// </remarks>
internal sealed class KhmerShaper : ScriptShaper
{
    private const int PreVowelPart = 0x17C1;
    private const int DottedCircle = 0x25CC;

    private static readonly ScriptTag s_khmer = ScriptTag.FromScript(UnicodeScript.Khmer);
    private static readonly uint s_cfar = SfntTag.Make("cfar");

    private KhmerShaper()
    {
    }

    /// <summary>Gets the shared Khmer shaper.</summary>
    public static KhmerShaper Instance { get; } = new();

    /// <inheritdoc />
    public override MarkAdvances MarkAdvances => MarkAdvances.Keep;

    /// <summary>Tells whether a script is Khmer.</summary>
    /// <param name="script">The script.</param>
    /// <returns><see langword="true"/> for Khmer.</returns>
    public static bool Handles(ScriptTag script)
    {
        return script == s_khmer;
    }

    /// <summary>Gets the class of a character (the table of character classes of the specification; section 6.10.2).</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The class; <see cref="KhmerCategory.Other"/> for a character outside the table.</returns>
    public static KhmerCategory GetCategory(int codePoint)
    {
        if (codePoint < 0x1780 || codePoint > 0x17FF)
        {
            return codePoint switch
            {
                0x200C => KhmerCategory.NonJoiner,
                0x200D => KhmerCategory.Joiner,
                DottedCircle => KhmerCategory.DottedCircle,
                _ => KhmerCategory.Other,
            };
        }

        if (codePoint <= 0x17A2)
        {
            return codePoint switch
            {
                0x179A => KhmerCategory.ConsonantRo,
                0x1783 or 0x1788 or 0x178D or 0x1794 or 0x1799 or 0x179E or 0x179F or 0x17A1 => KhmerCategory.ConsonantType3,
                _ => KhmerCategory.Consonant,
            };
        }

        return codePoint switch
        {
            <= 0x17B3 => KhmerCategory.IndependentVowel,
            0x17B4 or 0x17B5 => KhmerCategory.IndependentVowelNoSubscript,
            0x17B6 => KhmerCategory.PostVowel,
            >= 0x17B7 and <= 0x17BA => KhmerCategory.AboveVowel,
            >= 0x17BB and <= 0x17BD => KhmerCategory.BelowVowel,
            0x17BE => KhmerCategory.AboveVowelSplit,
            0x17BF or 0x17C0 or 0x17C4 or 0x17C5 => KhmerCategory.PostVowelSplit,
            >= 0x17C1 and <= 0x17C3 => KhmerCategory.PreVowel,
            0x17C7 or 0x17C8 => KhmerCategory.PostSign,
            0x17C9 or 0x17CA => KhmerCategory.RegisterShifter,
            0x17CC => KhmerCategory.Robat,
            0x17D2 => KhmerCategory.Coeng,
            0x17C6 or 0x17CB or (>= 0x17CD and <= 0x17D1) or 0x17D3 or 0x17DD => KhmerCategory.AboveSign,
            (>= 0x17E0 and <= 0x17E9) or (>= 0x17F0 and <= 0x17F9) => KhmerCategory.Number,
            _ => KhmerCategory.Other,
        };
    }

    /// <summary>
    /// Finds the end of the syllable that starts at a character (see the class remarks).
    /// </summary>
    /// <param name="categories">The classes of the characters of the item.</param>
    /// <param name="start">The index of the first character of the syllable.</param>
    /// <param name="broken">Receives <see langword="true"/> when the syllable has no base, so that a dotted circle stands in for it.</param>
    /// <returns>The index after the last character of the syllable, greater than <paramref name="start"/>.</returns>
    public static int FindSyllableEnd(ReadOnlySpan<KhmerCategory> categories, int start, out bool broken)
    {
        broken = false;
        KhmerCategory first = categories[start];
        int p = start;
        bool subscripts = true;
        bool vowelsAllowed = true;
        if (IsBase(first))
        {
            p++;
            subscripts = first != KhmerCategory.Number;
            vowelsAllowed = first != KhmerCategory.Number;
        }
        else if (first is KhmerCategory.Other or KhmerCategory.Joiner or KhmerCategory.NonJoiner)
        {
            return start + 1;
        }
        else
        {
            broken = true;
        }

        if (subscripts)
        {
            p = SkipSubscripts(categories, p);
        }

        bool vowel = false;
        while (p < categories.Length)
        {
            KhmerCategory c = categories[p];
            if (c is KhmerCategory.Joiner or KhmerCategory.NonJoiner or KhmerCategory.AboveSign)
            {
                p++;
            }
            else if (vowelsAllowed && c is KhmerCategory.RegisterShifter or KhmerCategory.Robat or KhmerCategory.PostSign)
            {
                p++;
            }
            else if (vowelsAllowed && IsVowel(c) && !vowel)
            {
                vowel = true;
                p++;
            }
            else
            {
                break;
            }
        }

        // A lone COENG without a subscript consonant, or any character the loops left: it is a syllable of its own.
        return p == start ? start + 1 : p;
    }

    /// <inheritdoc />
    public override void AddFeatures(FeaturePlanBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddFeature(IndicFeatureTags.Pref, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Blwf, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Abvf, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(IndicFeatureTags.Pstf, FeatureFlags.None);
        builder.AddGsubPause();
        builder.AddFeature(s_cfar);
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

        KhmerCategory[] categories = ArrayPool<KhmerCategory>.Shared.Rent(count);
        try
        {
            Span<GlyphInfo> infos = buffer.Info;
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                categories[i] = GetCategory(infos[i].CodePoint);
                any |= categories[i] != KhmerCategory.Other;
            }

            if (any)
            {
                Reorder(buffer, face, infos, categories.AsSpan(0, count));
            }
        }
        finally
        {
            ArrayPool<KhmerCategory>.Shared.Return(categories);
        }
    }

    /// <inheritdoc />
    public override void SetupMasks(ShapingBuffer buffer, FontFace face, FeaturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(plan);
        uint pref = plan.GetMask(IndicFeatureTags.Pref);
        uint blwf = plan.GetMask(IndicFeatureTags.Blwf);
        uint abvf = plan.GetMask(IndicFeatureTags.Abvf);
        uint pstf = plan.GetMask(IndicFeatureTags.Pstf);
        foreach (ref GlyphInfo info in buffer.Info)
        {
            var marks = (KhmerMarks)(byte)info.Indic.Flags;
            if (marks == KhmerMarks.None)
            {
                continue;
            }

            uint mask = 0;
            mask |= (marks & KhmerMarks.Pref) != 0 ? pref : 0;
            mask |= (marks & KhmerMarks.Blwf) != 0 ? blwf : 0;
            mask |= (marks & KhmerMarks.Abvf) != 0 ? abvf : 0;
            mask |= (marks & KhmerMarks.Pstf) != 0 ? pstf : 0;
            info.Mask |= mask;
        }
    }

    private static bool IsBase(KhmerCategory category)
    {
        return category is KhmerCategory.Consonant or KhmerCategory.ConsonantRo or KhmerCategory.ConsonantType3 or KhmerCategory.IndependentVowel
            or KhmerCategory.IndependentVowelNoSubscript or KhmerCategory.Number or KhmerCategory.DottedCircle;
    }

    private static bool IsVowel(KhmerCategory category)
    {
        return category is KhmerCategory.PreVowel or KhmerCategory.BelowVowel or KhmerCategory.AboveVowel or KhmerCategory.AboveVowelSplit
            or KhmerCategory.PostVowel or KhmerCategory.PostVowelSplit;
    }

    /// <summary>Gets the subscript type of the letter after a COENG: 1 below the base, 2 the arm to the left (RO), 3 the arm to the right; 0 when it has no subscript.</summary>
    private static int SubscriptType(KhmerCategory category)
    {
        return category switch
        {
            KhmerCategory.Consonant or KhmerCategory.IndependentVowel => 1,
            KhmerCategory.ConsonantRo => 2,
            KhmerCategory.ConsonantType3 => 3,
            _ => 0,
        };
    }

    /// <summary>Skips the subscripts after the base: at most two, whose types grow, only types one and three repeating; joiners may stand before a COENG.</summary>
    private static int SkipSubscripts(ReadOnlySpan<KhmerCategory> categories, int p)
    {
        int count = 0;
        int last = 0;
        while (count < 2)
        {
            int q = p;
            while (q < categories.Length && categories[q] is KhmerCategory.Joiner or KhmerCategory.NonJoiner)
            {
                q++;
            }

            if (q + 1 >= categories.Length || categories[q] != KhmerCategory.Coeng)
            {
                break;
            }

            int type = SubscriptType(categories[q + 1]);
            if (type == 0 || type < last || (type == last && type == 2))
            {
                break;
            }

            last = type;
            count++;
            p = q + 2;
        }

        return p;
    }

    /// <summary>Reorders every syllable and gives the glyphs their feature marks.</summary>
    private static void Reorder(ShapingBuffer buffer, FontFace face, ReadOnlySpan<GlyphInfo> infos, ReadOnlySpan<KhmerCategory> categories)
    {
        bool hasPreVowelPart = face.TryGetGlyph(PreVowelPart, out _);
        List<(int Start, int End)>? merges = null;
        buffer.ClearOutput();
        int start = 0;
        while (start < infos.Length)
        {
            int end = FindSyllableEnd(categories, start, out bool broken);
            buffer.Index = start;
            if (end - start == 1 && !broken)
            {
                buffer.NextGlyph();
            }
            else if (WriteSyllable(buffer, infos, categories, start, end, broken, hasPreVowelPart, out int outputStart))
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

    /// <summary>Writes a syllable to the output in its reordered form, with the dotted circle and the vowel part it needs, and marks its glyphs.</summary>
    /// <returns><see langword="true"/> when the glyphs of the syllable left their order or a glyph was added.</returns>
    private static bool WriteSyllable(
        ShapingBuffer buffer,
        ReadOnlySpan<GlyphInfo> infos,
        ReadOnlySpan<KhmerCategory> categories,
        int start,
        int end,
        bool broken,
        bool hasPreVowelPart,
        out int outputStart)
    {
        int length = end - start;
        int splitIndex = -1;
        for (int j = 0; j < length; j++)
        {
            if (categories[start + j] is KhmerCategory.AboveVowelSplit or KhmerCategory.PostVowelSplit)
            {
                splitIndex = j;
            }
        }

        bool split = splitIndex >= 0 && hasPreVowelPart;
        bool circle = broken;
        int extra = (circle ? 1 : 0) + (split ? 1 : 0);
        if (extra > 0 && !buffer.CanGrow(extra))
        {
            circle = false;
            split = false;
        }

        byte[] rented = ArrayPool<byte>.Shared.Rent(2 * length);
        try
        {
            Span<byte> slots = rented.AsSpan(0, length);
            Span<byte> marks = rented.AsSpan(length, length);
            slots.Clear();
            marks.Clear();
            AssignRoles(categories.Slice(start, length), broken, split, slots, marks);

            outputStart = buffer.Output.Length;
            bool moved = split;
            if (split)
            {
                ref GlyphInfo part = ref buffer.OutputGlyph(0);
                part = infos[start + splitIndex];
                part.CodePoint = PreVowelPart;
                part.CombiningClass = 0;
                part.Indic = default;
            }

            for (byte slot = 0; slot < 3; slot++)
            {
                if (slot == 2 && circle)
                {
                    ref GlyphInfo placeholder = ref buffer.OutputGlyph(0);
                    placeholder = infos[start];
                    placeholder.CodePoint = DottedCircle;
                    placeholder.CombiningClass = 0;
                    placeholder.Indic = default;
                }

                for (int j = 0; j < length; j++)
                {
                    if (slots[j] != slot)
                    {
                        continue;
                    }

                    moved |= slot != 2;
                    ref GlyphInfo written = ref buffer.OutputGlyph(0);
                    written = infos[start + j];
                    written.Indic.Flags = (IndicFlags)marks[j];
                }
            }

            buffer.Index = end;
            return moved;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Gives each character of a syllable its place (0 start, 1 before the base, 2 the rest, in order) and the feature marks (<see cref="KhmerMarks"/>).</summary>
    private static void AssignRoles(ReadOnlySpan<KhmerCategory> s, bool broken, bool split, Span<byte> slots, Span<byte> marks)
    {
        int length = s.Length;
        for (int j = 0; j < length; j++)
        {
            slots[j] = 2;
        }

        int i = broken ? 0 : 1;
        bool subscriptZone = true;
        while (i < length)
        {
            KhmerCategory c = s[i];
            if (subscriptZone && c == KhmerCategory.Coeng && i + 1 < length && SubscriptType(s[i + 1]) != 0)
            {
                int type = SubscriptType(s[i + 1]);
                if (type == 2)
                {
                    slots[i] = 1;
                    slots[i + 1] = 1;
                    marks[i] = marks[i + 1] = (byte)KhmerMarks.Pref;
                }
                else
                {
                    marks[i] = marks[i + 1] = (byte)(KhmerMarks.Blwf | KhmerMarks.Pstf);
                }

                i += 2;
                continue;
            }

            if (c is not (KhmerCategory.Joiner or KhmerCategory.NonJoiner))
            {
                subscriptZone = false;
            }

            switch (c)
            {
                case KhmerCategory.PreVowel:
                    slots[i] = 0;
                    break;
                case KhmerCategory.AboveVowelSplit when split:
                    marks[i] = (byte)KhmerMarks.Abvf;
                    break;
                case KhmerCategory.PostVowelSplit when split:
                    marks[i] = (byte)KhmerMarks.Pstf;
                    break;
                case KhmerCategory.RegisterShifter when i + 1 < length && s[i + 1] is KhmerCategory.AboveVowel or KhmerCategory.AboveVowelSplit:
                    marks[i] = (byte)KhmerMarks.Blwf;
                    break;
                default:
                    break;
            }

            i++;
        }
    }

    /// <summary>The marks of the features that apply to some glyphs only, kept in <see cref="IndicGlyphData.Flags"/> of Khmer glyphs.</summary>
    [Flags]
    private enum KhmerMarks : byte
    {
        None = 0,
        Pref = 1,
        Blwf = 2,
        Abvf = 4,
        Pstf = 8,
    }
}
