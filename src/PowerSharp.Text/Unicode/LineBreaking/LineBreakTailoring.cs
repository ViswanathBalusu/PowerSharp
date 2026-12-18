// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Unicode;

/// <summary>How UAX #14 resolves the Line_Break class CJ (conditional Japanese starter: small kana and the prolonged sound mark).</summary>
public enum ConditionalJapaneseStarter
{
    /// <summary>"Normal" line breaking: CJ is ID, so a line may start with a small kana.</summary>
    Normal = 0,

    /// <summary>"Strict" line breaking, the default of UAX #14 and of <c>LineBreakTest.txt</c>: CJ is NS, so no line starts with one.</summary>
    Strict = 1,
}

/// <summary>
/// The PowerPoint tailorings of the line breaking algorithm (chapter 12 section 6.9, FR-LYT-107): <c>eaLnBrk</c>,
/// <c>latinLnBrk</c>, the kinsoku set and the resolution of CJ.
/// </summary>
/// <param name="EastAsianLineBreak">
/// <c>eaLnBrk</c>. When <see langword="false"/>, a break opportunity between two ideographs (ID), and between an ideograph and an
/// adjacent letter (AL, HL) or number (NU), is removed, so that East Asian text breaks only at spaces and at the other
/// opportunities. PowerPoint's default is <see langword="true"/>.
/// </param>
/// <param name="LatinLineBreak">
/// <c>latinLnBrk</c>. When <see langword="true"/>, a break opportunity is added between any two grapheme clusters of a sequence
/// of AL, HL and NU characters, except before a combining mark or joiner and inside an emoji sequence. PowerPoint's default is
/// <see langword="false"/>.
/// </param>
/// <param name="Kinsoku">
/// The kinsoku set of the text's language (<c>p:kinsoku</c>), or <see langword="null"/> for the behaviour of UAX #14. The set
/// applies to all of the text that is enumerated with this tailoring.
/// </param>
/// <param name="CjMode">The resolution of CJ.</param>
/// <remarks>
/// <para>
/// Mandatory breaks, the opportunity at the end of text, and the special characters of section 6.9.5 never change: U+00AD
/// SOFT HYPHEN permits a break after it (UAX #14 class BA), U+00A0, U+2011, U+202F and U+2060 permit none on either side, U+200B
/// permits one after it, and a tab permits one after it. The tailorings change the opportunities only between the characters that
/// they name, and a kinsoku set leaves those characters alone.
/// </para>
/// <para>
/// A <see cref="LineBreakEnumerator"/> without a tailoring is the default of UAX #14 with CJ as NS. Section 6.9.1 and open question
/// 6 of chapter 12 propose CJ as ID for PowerPoint, which <see cref="PowerPoint"/> has.
/// </para>
/// </remarks>
public sealed record LineBreakTailoring(bool EastAsianLineBreak, bool LatinLineBreak, KinsokuSet? Kinsoku, ConditionalJapaneseStarter CjMode)
{
    /// <summary>
    /// Gets what PowerPoint does without a <c>p:kinsoku</c> entry and with <c>eaLnBrk</c> and <c>latinLnBrk</c> at their defaults:
    /// East Asian line breaking on, Latin line breaking off, CJ as ID.
    /// </summary>
    public static LineBreakTailoring PowerPoint { get; } = new(true, false, null, ConditionalJapaneseStarter.Normal);

    /// <summary>
    /// Gets <see cref="PowerPoint"/> with <see cref="DictionarySegmenter.Default"/>, which is what layout uses: text in Thai, Lao,
    /// Khmer and Myanmar breaks between words (chapter 12 section 6.9.1, FR-LYT-116).
    /// </summary>
    public static LineBreakTailoring PowerPointWithWordSegmentation { get; } = PowerPoint with { WordSegmenter = DictionarySegmenter.Default };

    /// <summary>
    /// Gets the segmenter that finds the words of Thai, Lao, Khmer and Myanmar text, or <see langword="null"/> for the behaviour of
    /// UAX #14, which treats those characters as letters and permits no break between them. With a segmenter, every boundary between
    /// two words of a run of one of these scripts is a break opportunity, in addition to those that UAX #14 permits.
    /// </summary>
    public DictionarySegmenter? WordSegmenter { get; init; }

    /// <summary>
    /// Gets whether a character may hang beyond the end of a line when the paragraph has <c>hangingPunct</c>: U+3001, U+3002,
    /// U+FF0C, U+FF0E, U+002C and U+002E (section 6.9.4).
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>
    /// <see langword="true"/> for a candidate. The break opportunity before it does not change: it is forbidden by UAX #14 (CL and
    /// IS), and layout lets the character hang up to one em past the available width instead of moving it and its predecessor.
    /// </returns>
    public static bool IsHangingPunctuation(int codePoint)
    {
        return codePoint is 0x3001 or 0x3002 or 0xFF0C or 0xFF0E or 0x002C or 0x002E;
    }
}
