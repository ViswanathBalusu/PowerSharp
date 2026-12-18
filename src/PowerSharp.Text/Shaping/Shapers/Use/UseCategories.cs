// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The character classes, scripts and invalid clusters of the Universal Shaping Engine (chapter 12 sections 6.3 and 6.10.2,
/// FR-LYT-175), after the Microsoft specification "Creating and supporting OpenType fonts for the Universal Shaping Engine".
/// </summary>
/// <remarks>
/// <para>
/// The class of a character is derived from its Unicode properties (Indic_Syllabic_Category, Indic_Positional_Category,
/// General_Category, Joining_Type, Script) by the specification's class tables, after the specification's overrides of the first two
/// (its files IndicSyllabicCategory-Additional.txt and IndicPositionalCategory-Additional.txt). The plain derivation is the trie of the
/// Unicode tables (<see cref="UnicodeData.GetUseCategory"/>); tools/UnicodeGen/UseCategoriesGen.cs writes the characters whose class
/// the overrides change, and those whose class lacks a position, to the generated part of this class.
/// </para>
/// <para>
/// The scripts are those of the specification's table of registered tags; the invalid clusters those of its file
/// IndicShapingInvalidCluster.txt.
/// </para>
/// </remarks>
internal static partial class UseCategories
{
    /// <summary>Gets the class of a character.</summary>
    /// <param name="codePoint">A Unicode scalar value.</param>
    /// <returns>The class.</returns>
    public static UseCategory Get(int codePoint)
    {
        ReadOnlySpan<int> ranges = OverrideRanges;
        int low = 0;
        int high = (ranges.Length / 2) - 1;
        while (low <= high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            if (codePoint < ranges[2 * middle])
            {
                high = middle - 1;
            }
            else if (codePoint > ranges[(2 * middle) + 1])
            {
                low = middle + 1;
            }
            else
            {
                return (UseCategory)OverrideCategories[middle];
            }
        }

        return FromUnicodeTables(UnicodeData.GetUseCategory(codePoint));
    }

    /// <summary>Tells whether the specification lists a script: whether one of its OpenType tags is in the table of registered tags.</summary>
    /// <param name="script">The script.</param>
    /// <returns><see langword="true"/> for a script of the Universal Shaping Engine.</returns>
    public static bool IsUseScript(ScriptTag script)
    {
        Span<uint> tags = stackalloc uint[ScriptTag.MaxOpenTypeTags];
        int count = script.CopyOpenTypeTags(tags);
        foreach (uint tag in tags[..count])
        {
            if (ScriptTagValues.BinarySearch(tag) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether a sequence of the invalid cluster list ends at a character: whether the characters before
    /// <paramref name="index"/> and the character at it end with a listed sequence that starts at or after <paramref name="start"/>.
    /// </summary>
    /// <param name="codePoints">The characters, in logical order.</param>
    /// <param name="start">The first character the sequence may start at (the start of the cluster).</param>
    /// <param name="index">The character the sequence ends at.</param>
    /// <returns><see langword="true"/> when an invalid sequence ends there.</returns>
    public static bool EndsInvalidCluster(ReadOnlySpan<int> codePoints, int start, int index)
    {
        ReadOnlySpan<int> lasts = InvalidClusterLast;
        int found = lasts.BinarySearch(codePoints[index]);
        if (found < 0)
        {
            return false;
        }

        // The sequences with this last character are next to each other.
        int first = found;
        while (first > 0 && lasts[first - 1] == codePoints[index])
        {
            first--;
        }

        for (int i = first; i < lasts.Length && lasts[i] == codePoints[index]; i++)
        {
            ReadOnlySpan<int> sequence = InvalidClusterCodePoints[InvalidClusterOffsets[i]..InvalidClusterOffsets[i + 1]];
            int from = index - sequence.Length + 1;
            if (from >= start && codePoints[from..(index + 1)].SequenceEqual(sequence))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Maps the plain class of the Unicode tables to the class of the same name.</summary>
    /// <param name="category">The class of the trie.</param>
    /// <returns>The class.</returns>
    internal static UseCategory FromUnicodeTables(UcdUseCategory category)
    {
        return category switch
        {
            UcdUseCategory.Base => UseCategory.Base,
            UcdUseCategory.Cgj => UseCategory.Cgj,
            UcdUseCategory.ConsModAbove => UseCategory.ConsModAbove,
            UcdUseCategory.ConsModBelow => UseCategory.ConsModBelow,
            UcdUseCategory.ConsWithStacker => UseCategory.ConsWithStacker,
            UcdUseCategory.ConsFinalAbove => UseCategory.ConsFinalAbove,
            UcdUseCategory.ConsFinalBelow => UseCategory.ConsFinalBelow,
            UcdUseCategory.ConsFinalPost => UseCategory.ConsFinalPost,
            UcdUseCategory.ConsFinalMod => UseCategory.ConsFinalMod,
            UcdUseCategory.BaseOther => UseCategory.BaseOther,
            UcdUseCategory.Halant => UseCategory.Halant,
            UcdUseCategory.HalantNum => UseCategory.HalantNum,
            UcdUseCategory.BaseInd => UseCategory.BaseInd,
            UcdUseCategory.ConsMed => UseCategory.ConsMed,
            UcdUseCategory.ConsMedAbove => UseCategory.ConsMedAbove,
            UcdUseCategory.ConsMedBelow => UseCategory.ConsMedBelow,
            UcdUseCategory.ConsMedPre => UseCategory.ConsMedPre,
            UcdUseCategory.ConsMedPost => UseCategory.ConsMedPost,
            UcdUseCategory.BaseNum => UseCategory.BaseNum,
            UcdUseCategory.Other => UseCategory.Other,
            UcdUseCategory.Repha => UseCategory.Repha,
            UcdUseCategory.ReorderingKiller => UseCategory.ReorderingKiller,
            UcdUseCategory.Reserved => UseCategory.Reserved,
            UcdUseCategory.Sym => UseCategory.Sym,
            UcdUseCategory.ConsSub => UseCategory.ConsSub,
            UcdUseCategory.VowelAbove => UseCategory.VowelAbove,
            UcdUseCategory.VowelAboveBelow => UseCategory.VowelAboveBelow,
            UcdUseCategory.VowelAboveBelowPost => UseCategory.VowelAboveBelowPost,
            UcdUseCategory.VowelAbovePost => UseCategory.VowelAbovePost,
            UcdUseCategory.VowelBelow => UseCategory.VowelBelow,
            UcdUseCategory.VowelBelowPost => UseCategory.VowelBelowPost,
            UcdUseCategory.VowelPre => UseCategory.VowelPre,
            UcdUseCategory.VowelPreAbove => UseCategory.VowelPreAbove,
            UcdUseCategory.VowelPreAbovePost => UseCategory.VowelPreAbovePost,
            UcdUseCategory.VowelPrePost => UseCategory.VowelPrePost,
            UcdUseCategory.VowelPost => UseCategory.VowelPost,
            UcdUseCategory.VowelMod => UseCategory.VowelMod,
            UcdUseCategory.VowelModAbove => UseCategory.VowelModAbove,
            UcdUseCategory.VowelModBelow => UseCategory.VowelModBelow,
            UcdUseCategory.VowelModPre => UseCategory.VowelModPre,
            UcdUseCategory.VowelModPost => UseCategory.VowelModPost,
            UcdUseCategory.VariationSelector => UseCategory.VariationSelector,
            UcdUseCategory.WordJoiner => UseCategory.WordJoiner,
            UcdUseCategory.Zwj => UseCategory.Zwj,
            UcdUseCategory.Zwnj => UseCategory.Zwnj,
            _ => UseCategory.Other,
        };
    }
}
