// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>The kind of cluster a glyph of the Universal Shaping Engine belongs to (the cluster models of the specification).</summary>
internal enum UseClusterType : byte
{
    /// <summary>
    /// A character that forms a cluster on its own without a base: an independent cluster (<c>IND</c>, <c>O</c>, <c>Rsv</c>, <c>WJ</c>
    /// with an optional variation selector), and a joiner, variation selector, segment mark or other character outside a cluster.
    /// </summary>
    Standalone = 0,

    /// <summary>A standard cluster: a base with its modifiers, conjuncts, medials, vowels, vowel modifiers and finals.</summary>
    Standard = 1,

    /// <summary>A virama-terminated cluster: a standard cluster whose conjunct part ends in a halant or reordering killer.</summary>
    ViramaTerminated = 2,

    /// <summary>A number joiner cluster: Brahmi joining numbers joined by number joiners.</summary>
    Number = 3,

    /// <summary>A symbol cluster: a symbol with an optional variation selector and consonant modifiers.</summary>
    Symbol = 4,

    /// <summary>A hieroglyph cluster: hieroglyphs with their modifiers and segment marks, joined by hieroglyph joiners.</summary>
    Hieroglyph = 5,

    /// <summary>A defective cluster: a mark (General_Category Mn or Mc) without a base, which gets a dotted circle.</summary>
    Broken = 6,
}

/// <summary>
/// Finds the clusters of the Universal Shaping Engine (chapter 12 FR-LYT-175): the cluster models of the specification "Creating and
/// supporting OpenType fonts for the Universal Shaping Engine", section "Cluster validation".
/// </summary>
/// <remarks>
/// <para>
/// The models, in the specification's sigla: independent <c>&lt;IND|O|Rsv|WJ&gt; [VS]</c>; standard
/// <c>[&lt;R|CS&gt;] &lt;B|GB&gt; [VS] (CMAbv)* (CMBlw)* (&lt;H B [VS] | SUB&gt; (CMAbv)* (CMBlw)*)* [MPre] [MAbv] [MBlw] [MPst] (VPre)*
/// (VAbv)* (VBlw)* (VPst)* (VMPre)* (VMAbv)* (VMBlw)* (VMPst)* (FAbv)* (FBlw)* (FPst)* [FM]</c>; virama-terminated, the same up to the
/// conjuncts then <c>&lt;H|RK&gt;</c>; number <c>N [VS] (HN N [VS])* [HN]</c>; symbol <c>&lt;S|GB&gt; [VS] (CMAbv)* (CMBlw)*</c>;
/// hieroglyph <c>SB* G [VS] [HR] [HM] SE* (J SB* G [VS] [HR] [HM] SE*)*</c>, which may end with <c>J</c>. A generic base followed by
/// nothing a standard cluster takes is the same cluster as the symbol model's, so it counts as standard.
/// </para>
/// <para>
/// The combining grapheme joiner may stand anywhere in a cluster. ZWNJ continues the cluster and ends it unless the next character is
/// a mark (Mn or Mc); ZWJ continues the cluster, and a second ZWJ after it starts a new one; a halant followed by joiners and a base is
/// a conjunct. A sequence of IndicShapingInvalidCluster.txt ends the cluster before its last character. A cluster ends after 31
/// characters. A character that starts none of the models is a cluster of its own: a defective cluster when it is a mark, which gets
/// a dotted circle, otherwise a standalone character; the specification's dotted circle for every cluster that starts with a mark is
/// limited to these, since a mark of class <c>IND</c> (such as Tibetan U+0F7F) starts a valid independent cluster.
/// </para>
/// </remarks>
internal static class UseClusterMachine
{
    /// <summary>The most characters of a cluster (the specification's practical maximum cluster length).</summary>
    public const int MaxClusterLength = 31;

    // The order of the slots of the post-base part of a standard cluster; the consonant modifiers are slots 1 and 2.
    private const int SlotBase = 0;
    private const int SlotCmBelow = 2;
    private const int SlotVowelModAbove = 31;

    /// <summary>U+0DCA SINHALA SIGN AL-LAKUNA: a virama after a consonant, a part of a vowel after a vowel sign.</summary>
    private const int SinhalaAlLakuna = 0x0DCA;

    /// <summary>Finds the end of the cluster that starts at a character.</summary>
    /// <param name="categories">The classes of the characters.</param>
    /// <param name="codePoints">The characters.</param>
    /// <param name="start">The first character of the cluster.</param>
    /// <param name="type">Receives the kind of cluster.</param>
    /// <returns>The index after the last character of the cluster, greater than <paramref name="start"/>.</returns>
    public static int FindClusterEnd(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, out UseClusterType type)
    {
        int limit = Math.Min(categories.Length, start + MaxClusterLength);
        UseCategory first = categories[start];
        switch (first)
        {
            case UseCategory.Base or UseCategory.BaseOther:
                type = UseClusterType.Standard;
                return MatchStandard(categories, codePoints, start, start + 1, limit, ref type);
            case UseCategory.Repha or UseCategory.ConsWithStacker:
                {
                    int q = SkipCgj(categories, start + 1, limit);
                    if (q < limit && categories[q] is UseCategory.Base or UseCategory.BaseOther && !EndsInvalid(codePoints, start, q))
                    {
                        type = UseClusterType.Standard;
                        return MatchStandard(categories, codePoints, start, q + 1, limit, ref type);
                    }

                    return Single(categories, codePoints, start, out type);
                }

            case UseCategory.BaseNum:
                type = UseClusterType.Number;
                return MatchNumber(categories, codePoints, start, limit);
            case UseCategory.Sym:
                type = UseClusterType.Symbol;
                return MatchSymbol(categories, codePoints, start, limit);
            case UseCategory.Hieroglyph or UseCategory.HieroglyphSegmentBegin:
                {
                    int end = MatchHieroglyph(categories, codePoints, start, limit);
                    if (end > start)
                    {
                        type = UseClusterType.Hieroglyph;
                        return end;
                    }

                    type = UseClusterType.Standalone;
                    return start + 1;
                }

            case UseCategory.BaseInd or UseCategory.Other or UseCategory.Reserved or UseCategory.WordJoiner:
                {
                    type = UseClusterType.Standalone;
                    int p = SkipCgj(categories, start + 1, limit);
                    if (p < limit && categories[p] == UseCategory.VariationSelector && !EndsInvalid(codePoints, start, p))
                    {
                        p++;
                    }

                    return AbsorbJoiners(categories, codePoints, start, p, limit);
                }

            default:
                return Single(categories, codePoints, start, out type);
        }
    }

    /// <summary>Gets a value indicating whether a character is a mark: General_Category Mn or Mc.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns><see langword="true"/> for a mark the specification gives a dotted circle when it starts a cluster.</returns>
    public static bool IsMark(int codePoint)
    {
        return UnicodeData.GetGeneralCategory(codePoint) is UcdGeneralCategory.NonspacingMark or UcdGeneralCategory.SpacingMark;
    }

    /// <summary>Gets the slot of a class in the post-base part of a standard cluster, or -1 for a class the part does not take.</summary>
    /// <param name="category">The class.</param>
    /// <returns>The slot: consonant modifiers, medials, vowels, vowel modifiers, finals and the final modifier in the model's order.</returns>
    internal static int Slot(UseCategory category)
    {
        return category switch
        {
            UseCategory.ConsModAbove or UseCategory.ConsMod => 1,
            UseCategory.ConsModBelow => 2,
            UseCategory.ConsMedPre => 10,
            UseCategory.ConsMedAbove or UseCategory.ConsMed => 11,
            UseCategory.ConsMedBelow => 12,
            UseCategory.ConsMedPost => 13,
            UseCategory.VowelPre or UseCategory.VowelPreAbove or UseCategory.VowelPreAbovePost or UseCategory.VowelPrePost => 20,
            UseCategory.VowelAbove or UseCategory.VowelAboveBelow or UseCategory.VowelAboveBelowPost or UseCategory.VowelAbovePost or UseCategory.Vowel => 21,
            UseCategory.VowelBelow or UseCategory.VowelBelowPost => 22,
            UseCategory.VowelPost => 23,
            UseCategory.VowelModPre => 30,
            UseCategory.VowelModAbove or UseCategory.VowelMod => 31,
            UseCategory.VowelModBelow => 32,
            UseCategory.VowelModPost => 33,
            UseCategory.ConsFinalAbove or UseCategory.ConsFinal => 40,
            UseCategory.ConsFinalBelow => 41,
            UseCategory.ConsFinalPost => 42,
            UseCategory.ConsFinalMod => 50,
            _ => -1,
        };
    }

    /// <summary>Gets a value indicating whether a slot may repeat: the medials and the final modifier occur at most once.</summary>
    private static bool Repeats(int slot)
    {
        return slot is not (>= 10 and < 20) and not 50;
    }

    private static int MatchStandard(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int p, int limit, ref UseClusterType type)
    {
        int slot = SlotBase;
        bool selectorAllowed = true;
        while (p < limit)
        {
            UseCategory c = categories[p];
            if (EndsInvalid(codePoints, start, p))
            {
                break;
            }

            switch (c)
            {
                case UseCategory.Cgj:
                    p++;
                    continue;
                case UseCategory.Zwnj:
                    p++;
                    if (p < limit && !IsMark(codePoints[p]))
                    {
                        return p;
                    }

                    continue;
                case UseCategory.Zwj:
                    p++;
                    if (p < limit && categories[p] == UseCategory.Zwj)
                    {
                        return p;
                    }

                    continue;
                case UseCategory.VariationSelector:
                    if (!selectorAllowed)
                    {
                        return p;
                    }

                    selectorAllowed = false;
                    p++;
                    continue;
                default:
                    break;
            }

            selectorAllowed = false;
            if (codePoints[p] == SinhalaAlLakuna && slot > SlotCmBelow)
            {
                // After a vowel sign it is the upper part of a vowel, as in the canonical decompositions of U+0DDA and U+0DDD.
                if (slot > SlotVowelModAbove)
                {
                    return p;
                }

                slot = SlotVowelModAbove;
                p++;
                continue;
            }

            if (c is UseCategory.Halant or UseCategory.ReorderingKiller)
            {
                if (slot > SlotCmBelow)
                {
                    return p;
                }

                if (c == UseCategory.Halant)
                {
                    int q = SkipJoiners(categories, p + 1, limit);
                    if (q < limit && categories[q] == UseCategory.Base && !EndsInvalid(codePoints, start, q))
                    {
                        p = q + 1;
                        slot = SlotBase;
                        selectorAllowed = true;
                        continue;
                    }
                }

                type = UseClusterType.ViramaTerminated;
                return AbsorbJoiners(categories, codePoints, start, p + 1, limit);
            }

            if (c == UseCategory.ConsSub)
            {
                if (slot > SlotCmBelow)
                {
                    return p;
                }

                slot = SlotBase;
                p++;
                continue;
            }

            int s = Slot(c);
            if (s < 0 || s < slot || (s == slot && !Repeats(s)))
            {
                return p;
            }

            slot = s;
            p++;
        }

        return p;
    }

    private static int MatchNumber(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int limit)
    {
        int p = SkipSelector(categories, codePoints, start, start + 1, limit);
        while (p < limit && categories[p] == UseCategory.HalantNum && !EndsInvalid(codePoints, start, p))
        {
            int q = SkipCgj(categories, p + 1, limit);
            if (q < limit && categories[q] == UseCategory.BaseNum && !EndsInvalid(codePoints, start, q))
            {
                p = SkipSelector(categories, codePoints, start, q + 1, limit);
            }
            else
            {
                // A trailing number joiner ends the cluster.
                p++;
                break;
            }
        }

        return AbsorbJoiners(categories, codePoints, start, p, limit);
    }

    private static int MatchSymbol(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int limit)
    {
        int p = SkipSelector(categories, codePoints, start, start + 1, limit);
        int slot = SlotBase;
        while (p < limit && !EndsInvalid(codePoints, start, p))
        {
            UseCategory c = categories[p];
            int s = c switch
            {
                UseCategory.ConsModAbove or UseCategory.ConsMod => 1,
                UseCategory.ConsModBelow => 2,
                UseCategory.Cgj => slot,
                _ => -1,
            };
            if (s < slot)
            {
                break;
            }

            slot = s;
            p++;
        }

        return AbsorbJoiners(categories, codePoints, start, p, limit);
    }

    /// <summary>Matches a hieroglyph cluster; returns <paramref name="start"/> when no hieroglyph follows the segment marks.</summary>
    private static int MatchHieroglyph(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int limit)
    {
        int end = start;
        int p = start;
        while (true)
        {
            while (p < limit && categories[p] is UseCategory.HieroglyphSegmentBegin or UseCategory.Cgj)
            {
                p++;
            }

            if (p >= limit || categories[p] != UseCategory.Hieroglyph || EndsInvalid(codePoints, start, p))
            {
                // A unit without a hieroglyph: the cluster ends after the last joiner (the specification's cluster terminated by a
                // joiner, for input one character at a time).
                return end;
            }

            p++;
            p = SkipOptional(categories, codePoints, start, p, limit, UseCategory.VariationSelector);
            p = SkipOptional(categories, codePoints, start, p, limit, UseCategory.HieroglyphMirror);
            p = SkipOptional(categories, codePoints, start, p, limit, UseCategory.HieroglyphModifier);
            while (p < limit && categories[p] is UseCategory.HieroglyphSegmentEnd or UseCategory.Cgj && !EndsInvalid(codePoints, start, p))
            {
                p++;
            }

            end = p;
            if (p < limit && categories[p] == UseCategory.HieroglyphJoiner && !EndsInvalid(codePoints, start, p))
            {
                p++;
                end = p;
                continue;
            }

            return AbsorbJoiners(categories, codePoints, start, end, limit);
        }
    }

    /// <summary>
    /// A character that starts no cluster model: a defective cluster when it is a mark, otherwise a standalone character. The combining
    /// grapheme joiner and a variation selector are marks (Mn) that the specification lets stand outside a cluster without a dotted circle.
    /// </summary>
    private static int Single(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, out UseClusterType type)
    {
        type = categories[start] is not (UseCategory.Cgj or UseCategory.VariationSelector) && IsMark(codePoints[start]) ? UseClusterType.Broken : UseClusterType.Standalone;
        return start + 1;
    }

    /// <summary>Takes the combining grapheme joiners and the zero width joiners that continue a cluster after its last element.</summary>
    private static int AbsorbJoiners(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int p, int limit)
    {
        while (p < limit && !EndsInvalid(codePoints, start, p))
        {
            UseCategory c = categories[p];
            if (c == UseCategory.Cgj)
            {
                p++;
            }
            else if (c is UseCategory.Zwnj or UseCategory.Zwj)
            {
                // A joiner continues the cluster; nothing after the end of the model can join it, so the cluster ends after it.
                return p + 1;
            }
            else
            {
                break;
            }
        }

        return p;
    }

    private static int SkipSelector(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int p, int limit)
    {
        int q = SkipCgj(categories, p, limit);
        return q < limit && categories[q] == UseCategory.VariationSelector && !EndsInvalid(codePoints, start, q) ? q + 1 : p;
    }

    private static int SkipOptional(ReadOnlySpan<UseCategory> categories, ReadOnlySpan<int> codePoints, int start, int p, int limit, UseCategory category)
    {
        int q = SkipCgj(categories, p, limit);
        return q < limit && categories[q] == category && !EndsInvalid(codePoints, start, q) ? q + 1 : p;
    }

    private static int SkipCgj(ReadOnlySpan<UseCategory> categories, int p, int limit)
    {
        while (p < limit && categories[p] == UseCategory.Cgj)
        {
            p++;
        }

        return p;
    }

    /// <summary>Skips the joiners between a halant and the base of a conjunct: CGJ and ZWJ (a ZWNJ ends the cluster before a base).</summary>
    private static int SkipJoiners(ReadOnlySpan<UseCategory> categories, int p, int limit)
    {
        while (p < limit && categories[p] is UseCategory.Cgj or UseCategory.Zwj)
        {
            p++;
        }

        return p;
    }

    private static bool EndsInvalid(ReadOnlySpan<int> codePoints, int start, int index)
    {
        return index > start && UseCategories.EndsInvalidCluster(codePoints, start, index);
    }
}
