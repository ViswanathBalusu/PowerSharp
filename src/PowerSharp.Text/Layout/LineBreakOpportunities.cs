// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Layout;

/// <summary>What a line may do before a character.</summary>
internal enum LineBreakOpportunity : byte
{
    /// <summary>The line may break there only when a word is wider than the line.</summary>
    None = 0,

    /// <summary>The line may break there.</summary>
    Allowed = 1,

    /// <summary>The line has to break there.</summary>
    Mandatory = 2,
}

/// <summary>
/// The places where the lines of a paragraph may end (chapter 12 section 6.9, FR-LYT-107, FR-LYT-194). They do not depend on the width or
/// the font scale, so a paragraph has them once.
/// </summary>
/// <remarks>
/// <see cref="LineBreakBehavior.PowerPoint"/> is a table of pairs measured in PowerPoint 16.0 build 20625 by setting the width of a text
/// box to the text before each candidate and reading the lines. UAX #14 still gives the mandatory breaks, the opportunities after spaces
/// and those of the scripts that need a dictionary. Characters that were not measured follow the measured ones of their line breaking
/// class.
/// </remarks>
internal sealed class LineBreakOpportunities
{
    private const int SoftHyphen = 0xAD;
    private const int ObjectReplacement = 0xFFFC;

    private readonly LineBreakOpportunity[] _before;

    private LineBreakOpportunities(LineBreakOpportunity[] before)
    {
        _before = before;
    }

    /// <summary>Gets what a line may do before a code unit; the length of the text stands for its end, which is mandatory after a line break.</summary>
    /// <param name="index">The index in <see cref="ItemizedParagraph.Text"/>.</param>
    internal LineBreakOpportunity this[int index] => _before[index];

    /// <summary>Finds the opportunities of a paragraph.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="kinsoku">The kinsoku characters of the presentation, or <see langword="null"/>.</param>
    /// <param name="behavior">Whether the result is that of PowerPoint or that of Unicode.</param>
    /// <returns>The opportunities.</returns>
    internal static LineBreakOpportunities Create(ItemizedParagraph paragraph, KinsokuSet? kinsoku, LineBreakBehavior behavior)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        LayoutParagraphStyle style = paragraph.Source.Style;
        ReadOnlySpan<char> text = paragraph.Text;
        if (behavior == LineBreakBehavior.Unicode)
        {
            var unicode = new LineBreakOpportunity[text.Length + 1];
            LineBreakTailoring tailoring = LineBreakTailoring.PowerPointWithWordSegmentation with { EastAsianLineBreak = style.EastAsianLineBreak, LatinLineBreak = style.LatinLineBreak };
            Enumerate(text, tailoring, unicode);
            if (kinsoku is not null)
            {
                ApplyKinsoku(paragraph, kinsoku, tailoring, unicode);
            }

            return new LineBreakOpportunities(unicode);
        }

        LineBreakOpportunity[] rented = ArrayPool<LineBreakOpportunity>.Shared.Rent(text.Length + 1);
        try
        {
            Span<LineBreakOpportunity> standard = rented.AsSpan(0, text.Length + 1);
            standard.Clear();
            Enumerate(text, LineBreakTailoring.PowerPointWithWordSegmentation, standard);
            return new LineBreakOpportunities(Decide(paragraph, kinsoku, standard));
        }
        finally
        {
            ArrayPool<LineBreakOpportunity>.Shared.Return(rented);
        }
    }

    /// <summary>Applies the pairs of PowerPoint to the opportunities of UAX #14.</summary>
    private static LineBreakOpportunity[] Decide(ItemizedParagraph paragraph, KinsokuSet? kinsoku, ReadOnlySpan<LineBreakOpportunity> unicode)
    {
        LayoutParagraphStyle style = paragraph.Source.Style;
        ReadOnlySpan<char> text = paragraph.Text;
        var rules = new PairRules(style.EastAsianLineBreak, style.LatinLineBreak, kinsoku);
        var result = new LineBreakOpportunity[text.Length + 1];
        result[text.Length] = unicode[text.Length] == LineBreakOpportunity.Mandatory ? LineBreakOpportunity.Mandatory : LineBreakOpportunity.None;
        var clusters = new GraphemeEnumerator(text);
        int previous = -1;
        int span = 0;
        string? previousLanguage = null;
        while (clusters.MoveNext())
        {
            int codePoint = GraphemeEnumerator.Decode(text, clusters.Start, out _);
            while (paragraph.Spans[span].End <= clusters.Start)
            {
                span++;
            }

            string language = paragraph.Spans[span].Inline.Style.Language;
            if (previous >= 0)
            {
                LineBreakOpportunity standard = unicode[clusters.Start];
                result[clusters.Start] = standard == LineBreakOpportunity.Mandatory ? standard : rules.Decide(previous, previousLanguage, codePoint, language, standard);
            }

            previous = codePoint;
            previousLanguage = language;
        }

        return result;
    }

    /// <summary>Tells whether white space at the end of a line hangs: all spaces but the no-break ones.</summary>
    internal static bool IsHangingSpace(int codePoint)
    {
        return codePoint is ' ' or 0x1680 or (>= 0x2000 and <= 0x200A and not 0x2007) or 0x205F or 0x3000;
    }

    /// <summary>Tells whether a character counts as East Asian for line breaking. Hangul does not: Korean text breaks between words.</summary>
    internal static bool IsEastAsian(int codePoint)
    {
        if (codePoint < 0x2460)
        {
            return false;
        }

        // Circled numbers break like ideographs, full-width currency signs and emoji like letters.
        return codePoint <= 0x24FF
            || (!IsHangul(codePoint)
                && codePoint is not (>= 0xFFE0 and <= 0xFFE6)
                && !UnicodeData.IsEmojiPresentation(codePoint)
                && UnicodeData.GetEastAsianWidth(codePoint) is UcdEastAsianWidth.Wide or UcdEastAsianWidth.Fullwidth or UcdEastAsianWidth.Halfwidth);
    }

    private static bool IsHangul(int codePoint)
    {
        return CoreUnicode.GetScript(codePoint) == UnicodeScript.Hangul;
    }

    private static void Enumerate(ReadOnlySpan<char> text, LineBreakTailoring tailoring, Span<LineBreakOpportunity> result)
    {
        var breaks = new LineBreakEnumerator(text, tailoring);
        while (breaks.MoveNext())
        {
            result[breaks.Current] = breaks.IsMandatory ? LineBreakOpportunity.Mandatory : LineBreakOpportunity.Allowed;
        }
    }

    /// <summary>Takes the opportunities with a kinsoku set where the set applies to the language of the character after them.</summary>
    private static void ApplyKinsoku(ItemizedParagraph paragraph, KinsokuSet kinsoku, LineBreakTailoring tailoring, LineBreakOpportunity[] result)
    {
        LineBreakOpportunity[]? tailored = null;
        foreach (InlineSpan span in paragraph.Spans)
        {
            if (span.Length == 0 || !kinsoku.AppliesTo(span.Inline.Style.Language))
            {
                continue;
            }

            if (tailored is null)
            {
                tailored = new LineBreakOpportunity[result.Length];
                Enumerate(paragraph.Text, tailoring with { Kinsoku = kinsoku }, tailored);
            }

            Array.Copy(tailored, span.Start, result, span.Start, span.Length);
        }
    }

    /// <summary>The pairs of characters between which PowerPoint breaks.</summary>
    private readonly struct PairRules(bool eastAsianRules, bool breakWords, KinsokuSet? kinsoku)
    {
        internal LineBreakOpportunity Decide(int before, string? beforeLanguage, int after, string? afterLanguage, LineBreakOpportunity standard)
        {
            if (after == '\t')
            {
                // A tab goes to the next line with the text after it.
                return LineBreakOpportunity.Allowed;
            }

            if (before == '\t' || IsGlue(before) || IsGlue(after) || IsHangingSpace(after))
            {
                return LineBreakOpportunity.None;
            }

            if (before is ' ' or 0x2002 or 0x2003 or 0x3000 or SoftHyphen or ObjectReplacement || after == ObjectReplacement || IsComplexContext(before) || IsComplexContext(after))
            {
                return standard;
            }

            bool eastAsian = IsEastAsian(before) || IsEastAsian(after);

            // eaLnBrk="0" switches the characters that must not start or end a line off; it does not keep ideographs together.
            bool forbidden = (eastAsian || breakWords) && eastAsianRules
                && (IsNotAtStart(after, afterLanguage) || IsNotAtEnd(before, beforeLanguage));
            if (forbidden)
            {
                return LineBreakOpportunity.None;
            }

            bool allowed = breakWords
                || before is '-' or 0x2013 or 0x2014
                || (eastAsian && !IsHangul(before) && !IsHangul(after));
            return allowed ? LineBreakOpportunity.Allowed : LineBreakOpportunity.None;
        }

        private static bool IsGlue(int codePoint)
        {
            return codePoint is 0xA0 or 0x2007 or 0x2011 or 0x202F or 0x2060 or 0xFEFF;
        }

        private static bool IsComplexContext(int codePoint)
        {
            return codePoint >= 0xE00 && UnicodeData.GetLineBreak(codePoint) == UcdLineBreak.ComplexContext;
        }

        private bool IsNotAtStart(int codePoint, string? language)
        {
            if (kinsoku is not null && kinsoku.IsNotAtLineStart(codePoint) && kinsoku.AppliesTo(language))
            {
                return true;
            }

            return codePoint switch
            {
                0x2044 or 0x301C => false,
                0x2019 or 0x201D or 0x200B => true,
                _ => UnicodeData.GetLineBreak(codePoint) is UcdLineBreak.ClosePunctuation
                    or UcdLineBreak.CloseParenthesis
                    or UcdLineBreak.Exclamation
                    or UcdLineBreak.InfixNumeric
                    or UcdLineBreak.PostfixNumeric
                    or UcdLineBreak.Nonstarter
                    or UcdLineBreak.ConditionalJapaneseStarter,
            };
        }

        private bool IsNotAtEnd(int codePoint, string? language)
        {
            if (kinsoku is not null && kinsoku.IsNotAtLineEnd(codePoint) && kinsoku.AppliesTo(language))
            {
                return true;
            }

            return codePoint switch
            {
                0xA1 or 0xBF or 0x3016 => false,
                '$' or '\\' or 0x2018 or 0x201C or 0xFFE5 => true,
                _ => UnicodeData.GetLineBreak(codePoint) == UcdLineBreak.OpenPunctuation,
            };
        }
    }
}
