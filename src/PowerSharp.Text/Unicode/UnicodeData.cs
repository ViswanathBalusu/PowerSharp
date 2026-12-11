// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// The Unicode properties that the text algorithms of PowerSharp need, by code point (chapter 12 section 6.3, FR-LYT-101): the
/// full set of tools/UnicodeGen, compiled into the assembly as multi-stage tries so that every platform sees the same data.
/// </summary>
/// <remarks>
/// The lookups are internal: their value types are the generated <c>Ucd*</c> enums, which follow the Unicode data and change
/// with it, so they are not public API. The algorithm types of this namespace expose the results that callers need. Every
/// lookup takes a code point 0 to 0x10FFFF and throws <see cref="ArgumentOutOfRangeException"/> for another value; hot paths
/// that already hold valid code points use <c>UnicodeTables</c> directly, which skips the check. The core subset that the
/// document core needs is <c>PowerSharp.Primitives.Unicode.CoreUnicode</c>.
/// </remarks>
public static class UnicodeData
{
    private const int MaxCodePoint = 0x10FFFF;

    /// <summary>Gets the version of the Unicode Character Database the tables were generated from.</summary>
    public static Version UnicodeVersion { get; } = Version.Parse(UnicodeTables.UnicodeVersion);

    /// <summary>Gets the General_Category (UAX #44).</summary>
    internal static UcdGeneralCategory GetGeneralCategory(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetGeneralCategory(codePoint);
    }

    /// <summary>Gets the East_Asian_Width (UAX #11).</summary>
    internal static UcdEastAsianWidth GetEastAsianWidth(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetEastAsianWidth(codePoint);
    }

    /// <summary>Gets whether the code point has Default_Ignorable_Code_Point.</summary>
    internal static bool IsDefaultIgnorableCodePoint(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsDefaultIgnorableCodePoint(codePoint);
    }

    /// <summary>Gets the Bidi_Class (UAX #9).</summary>
    internal static UcdBidiClass GetBidiClass(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetBidiClass(codePoint);
    }

    /// <summary>Gets the Bidi_Paired_Bracket_Type (UAX #9).</summary>
    internal static UcdBidiPairedBracketType GetBidiPairedBracketType(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetBidiPairedBracketType(codePoint);
    }

    /// <summary>Gets the Bidi_Paired_Bracket of a code point.</summary>
    /// <returns><see langword="true"/> when the code point is a paired bracket.</returns>
    internal static bool TryGetBidiPairedBracket(int codePoint, out int pair)
    {
        Check(codePoint);
        return UnicodeTables.TryGetBidiPairedBracket(codePoint, out pair);
    }

    /// <summary>Gets whether the code point has Bidi_Mirrored.</summary>
    internal static bool IsBidiMirrored(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsBidiMirrored(codePoint);
    }

    /// <summary>Gets the Bidi_Mirroring_Glyph of a code point.</summary>
    /// <returns><see langword="true"/> when the code point has a mirroring glyph.</returns>
    internal static bool TryGetBidiMirroringGlyph(int codePoint, out int mirrored)
    {
        Check(codePoint);
        return UnicodeTables.TryGetBidiMirroringGlyph(codePoint, out mirrored);
    }

    /// <summary>Gets the Line_Break class (UAX #14).</summary>
    internal static UcdLineBreak GetLineBreak(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetLineBreak(codePoint);
    }

    /// <summary>Gets the Script (UAX #24).</summary>
    internal static UcdScript GetScript(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetScript(codePoint);
    }

    /// <summary>Gets the Script_Extensions (UAX #24): the scripts that use the code point; the Script value when the code point has no explicit set.</summary>
    internal static ReadOnlySpan<UcdScript> GetScriptExtensions(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetScriptExtensions(codePoint);
    }

    /// <summary>Gets the Grapheme_Cluster_Break (UAX #29).</summary>
    internal static UcdGraphemeClusterBreak GetGraphemeClusterBreak(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetGraphemeClusterBreak(codePoint);
    }

    /// <summary>Gets the Word_Break (UAX #29).</summary>
    internal static UcdWordBreak GetWordBreak(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetWordBreak(codePoint);
    }

    /// <summary>Gets the Indic_Conjunct_Break (UAX #44).</summary>
    internal static UcdIndicConjunctBreak GetIndicConjunctBreak(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetIndicConjunctBreak(codePoint);
    }

    /// <summary>Gets whether the code point has Extended_Pictographic (UTS #51).</summary>
    internal static bool IsExtendedPictographic(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsExtendedPictographic(codePoint);
    }

    /// <summary>Gets whether the code point has Emoji (UTS #51).</summary>
    internal static bool IsEmoji(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsEmoji(codePoint);
    }

    /// <summary>Gets whether the code point has Emoji_Presentation (UTS #51).</summary>
    internal static bool IsEmojiPresentation(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsEmojiPresentation(codePoint);
    }

    /// <summary>Gets whether the code point has Emoji_Modifier (UTS #51).</summary>
    internal static bool IsEmojiModifier(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsEmojiModifier(codePoint);
    }

    /// <summary>Gets whether the code point has Emoji_Modifier_Base (UTS #51).</summary>
    internal static bool IsEmojiModifierBase(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsEmojiModifierBase(codePoint);
    }

    /// <summary>Gets whether the code point has Emoji_Component (UTS #51).</summary>
    internal static bool IsEmojiComponent(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsEmojiComponent(codePoint);
    }

    /// <summary>Gets whether the code point has Regional_Indicator.</summary>
    internal static bool IsRegionalIndicator(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsRegionalIndicator(codePoint);
    }

    /// <summary>Gets the Vertical_Orientation (UAX #50).</summary>
    internal static UcdVerticalOrientation GetVerticalOrientation(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetVerticalOrientation(codePoint);
    }

    /// <summary>Gets the Joining_Type (ArabicShaping.txt).</summary>
    internal static UcdJoiningType GetJoiningType(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetJoiningType(codePoint);
    }

    /// <summary>Gets the Joining_Group (ArabicShaping.txt).</summary>
    internal static UcdJoiningGroup GetJoiningGroup(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetJoiningGroup(codePoint);
    }

    /// <summary>Gets the Canonical_Combining_Class (UAX #15), 0 to 254.</summary>
    internal static byte GetCanonicalCombiningClass(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetCanonicalCombiningClass(codePoint);
    }

    /// <summary>Gets whether the code point has Full_Composition_Exclusion (UAX #15).</summary>
    internal static bool IsFullCompositionExclusion(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsFullCompositionExclusion(codePoint);
    }

    /// <summary>Gets the Hangul_Syllable_Type.</summary>
    internal static UcdHangulSyllableType GetHangulSyllableType(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetHangulSyllableType(codePoint);
    }

    /// <summary>Gets the Decomposition_Type: Canonical, or the tag of a compatibility mapping, or None.</summary>
    internal static UcdDecompositionType GetDecompositionType(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetDecompositionType(codePoint);
    }

    /// <summary>Gets the one-step decomposition mapping of a code point, canonical or compatibility as <see cref="GetDecompositionType"/> tells. Hangul syllables have none: their decomposition is algorithmic (UAX #15 section 3.12).</summary>
    /// <returns><see langword="true"/> when the code point has a decomposition mapping.</returns>
    internal static bool TryGetDecomposition(int codePoint, out ReadOnlySpan<int> mapping)
    {
        Check(codePoint);
        return UnicodeTables.TryGetDecomposition(codePoint, out mapping);
    }

    /// <summary>Gets the one-step canonical decomposition mapping of a code point (for NFD and NFC).</summary>
    /// <returns><see langword="true"/> when the code point has a canonical decomposition mapping.</returns>
    internal static bool TryGetCanonicalDecomposition(int codePoint, out ReadOnlySpan<int> mapping)
    {
        Check(codePoint);
        if (UnicodeTables.GetDecompositionType(codePoint) == UcdDecompositionType.Canonical && UnicodeTables.TryGetDecomposition(codePoint, out mapping))
        {
            return true;
        }

        mapping = default;
        return false;
    }

    /// <summary>Gets the Indic_Syllabic_Category.</summary>
    internal static UcdIndicSyllabicCategory GetIndicSyllabicCategory(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetIndicSyllabicCategory(codePoint);
    }

    /// <summary>Gets the Indic_Positional_Category.</summary>
    internal static UcdIndicPositionalCategory GetIndicPositionalCategory(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetIndicPositionalCategory(codePoint);
    }

    /// <summary>Gets the category of the Universal Shaping Engine, derived from the Unicode properties as the Microsoft script development specification tabulates (see eng/unicode/README.md).</summary>
    internal static UcdUseCategory GetUseCategory(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.GetUseCategory(codePoint);
    }

    /// <summary>Gets whether the code point has Cased (Unicode chapter 3, D135).</summary>
    internal static bool IsCased(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsCased(codePoint);
    }

    /// <summary>Gets whether the code point has Case_Ignorable (Unicode chapter 3, D136).</summary>
    internal static bool IsCaseIgnorable(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsCaseIgnorable(codePoint);
    }

    /// <summary>Gets whether the code point has Soft_Dotted (condition More_Above and After_Soft_Dotted of SpecialCasing.txt).</summary>
    internal static bool IsSoftDotted(int codePoint)
    {
        Check(codePoint);
        return UnicodeTables.IsSoftDotted(codePoint);
    }

    /// <summary>Gets the full case mapping of a code point that holds in every context: the unconditional lines of SpecialCasing.txt, else the simple mapping of UnicodeData.txt.</summary>
    /// <returns><see langword="true"/> when the code point maps to something other than itself.</returns>
    internal static bool TryGetFullCaseMapping(int codePoint, UcdCaseKind kind, out ReadOnlySpan<int> mapping)
    {
        Check(codePoint);
        return UnicodeTables.TryGetFullCaseMapping(codePoint, kind, out mapping);
    }

    /// <summary>Gets the full case folding of a code point: the lines of CaseFolding.txt with status C and F (the Turkic lines are not included).</summary>
    /// <returns><see langword="true"/> when the code point folds to something other than itself.</returns>
    internal static bool TryGetFullCaseFolding(int codePoint, out ReadOnlySpan<int> mapping)
    {
        Check(codePoint);
        return UnicodeTables.TryGetFullCaseFolding(codePoint, out mapping);
    }

    /// <summary>Gets the first entry and the number of entries of the conditional case mappings (lines of SpecialCasing.txt with a language or context) of a code point.</summary>
    /// <returns><see langword="true"/> when the code point has conditional mappings.</returns>
    internal static bool TryGetConditionalCasing(int codePoint, out int first, out int count)
    {
        Check(codePoint);
        return UnicodeTables.TryGetConditionalCasing(codePoint, out first, out count);
    }

    /// <summary>Gets the number of conditional case mapping entries.</summary>
    internal static int ConditionalCasingCount => UnicodeTables.ConditionalCasingCount;

    /// <summary>Gets the language condition of a conditional case mapping entry.</summary>
    internal static UcdCasingLanguage GetConditionalCasingLanguage(int index)
    {
        return UnicodeTables.GetConditionalCasingLanguage(index);
    }

    /// <summary>Gets the context condition of a conditional case mapping entry.</summary>
    internal static UcdCasingContext GetConditionalCasingContext(int index)
    {
        return UnicodeTables.GetConditionalCasingContext(index);
    }

    /// <summary>Gets a mapping of a conditional case mapping entry; empty removes the character.</summary>
    internal static ReadOnlySpan<int> GetConditionalCasingMapping(int index, UcdCaseKind kind)
    {
        return UnicodeTables.GetConditionalCasingMapping(index, kind);
    }

    /// <summary>Gets the number of RGI emoji ZWJ sequences (emoji-zwj-sequences.txt).</summary>
    internal static int EmojiZwjSequenceCount => UnicodeTables.EmojiZwjSequenceCount;

    /// <summary>Gets an RGI emoji ZWJ sequence by its index; the sequences are in lexicographic order of their code points.</summary>
    internal static ReadOnlySpan<int> GetEmojiZwjSequence(int index)
    {
        return UnicodeTables.GetEmojiZwjSequence(index);
    }

    /// <summary>Gets whether the code points are an RGI emoji ZWJ sequence.</summary>
    internal static bool IsEmojiZwjSequence(ReadOnlySpan<int> codePoints)
    {
        int index = LowerBound(codePoints);
        return index < UnicodeTables.EmojiZwjSequenceCount && UnicodeTables.GetEmojiZwjSequence(index).SequenceEqual(codePoints);
    }

    /// <summary>Gets whether the code points are the start of an RGI emoji ZWJ sequence, or a whole one: a segmenter can stop reading as soon as this is false.</summary>
    internal static bool IsEmojiZwjSequencePrefix(ReadOnlySpan<int> codePoints)
    {
        int index = LowerBound(codePoints);
        return index < UnicodeTables.EmojiZwjSequenceCount && UnicodeTables.GetEmojiZwjSequence(index).StartsWith(codePoints);
    }

    /// <summary>Gets the index of the first sequence that is not less than the code points in lexicographic order.</summary>
    private static int LowerBound(ReadOnlySpan<int> codePoints)
    {
        int low = 0;
        int high = UnicodeTables.EmojiZwjSequenceCount;
        while (low < high)
        {
            int middle = low + ((high - low) >> 1);
            if (UnicodeTables.GetEmojiZwjSequence(middle).SequenceCompareTo(codePoints) < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static void Check(int codePoint)
    {
        if ((uint)codePoint > MaxCodePoint)
        {
            throw new ArgumentOutOfRangeException(nameof(codePoint), codePoint, "A code point is 0 to 0x10FFFF.");
        }
    }
}
