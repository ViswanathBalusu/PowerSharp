// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Lb = PowerSharp.Text.Unicode.UcdLineBreak;

namespace PowerSharp.Text.Unicode;

/// <summary>The properties besides Line_Break that the rules of UAX #14 test on a character.</summary>
[Flags]
internal enum LineBreakTraits : byte
{
    /// <summary>No trait.</summary>
    None = 0,

    /// <summary>East_Asian_Width is F, W or H: the class <c>$EastAsian</c> of LB19a and LB30.</summary>
    EastAsian = 1,

    /// <summary>General_Category Pi (LB15a, LB19).</summary>
    InitialQuote = 2,

    /// <summary>General_Category Pf (LB15b, LB19).</summary>
    FinalQuote = 4,

    /// <summary>Extended_Pictographic and General_Category Cn (LB30b).</summary>
    PictographicUnassigned = 8,

    /// <summary>U+25CC DOTTED CIRCLE, which LB28a treats like an aksara.</summary>
    DottedCircle = 16,
}

/// <summary>What the rules decide at a position between two code points.</summary>
internal enum LineBreakDecision : byte
{
    /// <summary>No break (×).</summary>
    NoBreak = 0,

    /// <summary>A break opportunity (÷).</summary>
    Break = 1,

    /// <summary>A mandatory break (!): after BK, CR, LF and NL (LB4, LB5).</summary>
    Mandatory = 2,
}

/// <summary>Where a number of LB25 stands: after <c>NU (SY | IS)*</c>, or after <c>NU (SY | IS)* (CL | CP)</c>.</summary>
internal enum LineBreakNumberState : byte
{
    /// <summary>Not in a number.</summary>
    None = 0,

    /// <summary>After <c>NU (SY | IS)*</c>.</summary>
    InNumber = 1,

    /// <summary>After <c>NU (SY | IS)* (CL | CP)</c>.</summary>
    AfterClose = 2,
}

/// <summary>
/// The rules LB1 to LB31 of UAX #14 (Unicode 17.0) with the optional PowerPoint tailorings of chapter 12 section 6.9 (FR-LYT-106,
/// FR-LYT-107), as a forward state machine: the state holds the lookbehind the rules need (the class and traits of the last unit
/// and of the unit before it, the last unit before a run of spaces, the number context of LB25 and the parity of regional
/// indicators of LB30a), and the few rules that look ahead (LB15b, LB15c, LB19a, LB25 and LB28a) read at most two units beyond the
/// current one.
/// </summary>
/// <remarks>
/// <para>
/// A unit is a character with the combining marks and joiners that LB9 attaches to it; LB10 makes a mark that nothing takes an
/// AL. The state is a value type of a few bytes and a reference to the immutable tailoring: it never allocates, does not recurse
/// and gives the same result for the same text.
/// </para>
/// <para>
/// Without a tailoring the rules are the default of UAX #14, with CJ resolved to NS as LB1 and <c>LineBreakTest.txt</c> have it.
/// A tailoring changes three things. The class of a code point: CJ becomes ID or NS by the CJ mode, and a kinsoku set makes the
/// characters it lists CL (not at the start of a line) or OP (not at the end of a line) before any rule reads them. The decision
/// between two units after rules LB4 to LB31: <c>eaLnBrk = false</c> removes a permitted break between ID and ID, AL, HL or NU
/// (either way round), and <c>latinLnBrk = true</c> permits a break between two units of AL, HL or NU that no rule permitted,
/// except where the two code points are one grapheme cluster (after a Prepend character, before an Extend, ZWJ or SpacingMark
/// character, or after a joiner). Mandatory breaks, and the opportunity at the end of text, never change.
/// </para>
/// </remarks>
internal struct LineBreakRules
{
    /// <summary>The class of the start of text (sot) in the lookbehind; not a Line_Break value.</summary>
    internal const Lb StartOfText = (Lb)0xFE;

    /// <summary>The class of the end of text (eot) in the lookahead; not a Line_Break value.</summary>
    internal const Lb EndOfText = (Lb)0xFF;

    private const int DottedCircle = 0x25CC;
    private const int SoftHyphen = 0x00AD;
    private const int Tab = 0x0009;

    private readonly LineBreakTailoring? _tailoring;
    private Lb _left;
    private LineBreakTraits _leftTraits;
    private bool _leftEndsWithJoiner;
    private Lb _beforeLeft;
    private LineBreakTraits _beforeLeftTraits;
    private Lb _beforeSpaces;
    private bool _beforeSpacesOpensQuote;
    private LineBreakNumberState _number;
    private int _regionalIndicators;
    private bool _lastIsPrepend;

    /// <summary>Initializes the rules at the start of text, without tailoring.</summary>
    public LineBreakRules()
        : this(null)
    {
    }

    /// <summary>Initializes the rules at the start of text.</summary>
    /// <param name="tailoring">The tailoring, or <see langword="null"/> for the default of UAX #14.</param>
    public LineBreakRules(LineBreakTailoring? tailoring)
    {
        _tailoring = tailoring;
        _left = StartOfText;
        _beforeLeft = StartOfText;
        _beforeSpaces = StartOfText;
    }

    /// <summary>Gets whether the last code point that <see cref="Next"/> read is a mandatory break (BK, CR, LF or NL).</summary>
    internal readonly bool EndsWithMandatoryBreak => _left is Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed or Lb.NextLine;

    /// <summary>Resolves the Line_Break class of a code point by LB1 and gets its other traits.</summary>
    /// <param name="codePoint">A code point 0 to 0x10FFFF; a lone surrogate counts as SG.</param>
    /// <param name="tailoring">The tailoring, or <see langword="null"/> for the default of UAX #14.</param>
    /// <param name="traits">Receives the traits.</param>
    /// <returns>
    /// The class: AI, SG and XX become AL, SA becomes CM for Mn and Mc and AL otherwise, and CJ becomes NS, or ID with the CJ mode
    /// <see cref="ConditionalJapaneseStarter.Normal"/>. A kinsoku set then makes the characters it lists CL or OP.
    /// </returns>
    internal static Lb Resolve(int codePoint, LineBreakTailoring? tailoring, out LineBreakTraits traits)
    {
        Lb value = UnicodeTables.GetLineBreak(codePoint);
        UcdGeneralCategory category = UnicodeTables.GetGeneralCategory(codePoint);
        traits = LineBreakTraits.None;
        if (UnicodeTables.GetEastAsianWidth(codePoint) is UcdEastAsianWidth.Fullwidth or UcdEastAsianWidth.Wide or UcdEastAsianWidth.Halfwidth)
        {
            traits |= LineBreakTraits.EastAsian;
        }

        if (category == UcdGeneralCategory.InitialPunctuation)
        {
            traits |= LineBreakTraits.InitialQuote;
        }
        else if (category == UcdGeneralCategory.FinalPunctuation)
        {
            traits |= LineBreakTraits.FinalQuote;
        }
        else if (category == UcdGeneralCategory.Unassigned && UnicodeTables.IsExtendedPictographic(codePoint))
        {
            traits |= LineBreakTraits.PictographicUnassigned;
        }

        if (codePoint == DottedCircle)
        {
            traits |= LineBreakTraits.DottedCircle;
        }

        Lb resolved = value switch
        {
            Lb.Ambiguous or Lb.Surrogate or Lb.Unknown => Lb.Alphabetic,
            Lb.ComplexContext => category is UcdGeneralCategory.NonspacingMark or UcdGeneralCategory.SpacingMark ? Lb.CombiningMark : Lb.Alphabetic,
            Lb.ConditionalJapaneseStarter => tailoring?.CjMode == ConditionalJapaneseStarter.Normal ? Lb.Ideographic : Lb.Nonstarter,
            _ => value,
        };

        return tailoring?.Kinsoku is { } kinsoku ? ApplyKinsoku(kinsoku, codePoint, resolved) : resolved;
    }

    /// <summary>Makes a character that a kinsoku set lists CL (not at the start of a line), OP (not at the end) or GL (neither).</summary>
    /// <remarks>
    /// The characters that carry a break rule of their own stay as they are: hard breaks, spaces, zero width space and joiner,
    /// combining marks, word joiner and glue, and the soft hyphen and the tab, which permit a break after them (chapter 12 section
    /// 6.9.5: U+00A0, U+2011, U+202F and U+2060 never break, U+200B and U+00AD and a tab permit one after them).
    /// </remarks>
    private static Lb ApplyKinsoku(KinsokuSet kinsoku, int codePoint, Lb value)
    {
        if (value is Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed or Lb.NextLine or Lb.Space or Lb.ZWSpace or Lb.ZWJ
            or Lb.CombiningMark or Lb.WordJoiner or Lb.Glue
            || codePoint is SoftHyphen or Tab)
        {
            return value;
        }

        bool notAtStart = kinsoku.IsNotAtLineStart(codePoint);
        bool notAtEnd = kinsoku.IsNotAtLineEnd(codePoint);
        if (notAtStart && notAtEnd)
        {
            return Lb.Glue;
        }

        return notAtStart ? Lb.ClosePunctuation : notAtEnd ? Lb.OpenPunctuation : value;
    }

    /// <summary>Reads the code point at an index; a surrogate that is not part of a pair is read alone.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The UTF-16 index, less than the length of the text.</param>
    /// <param name="length">Receives the number of code units read, 1 or 2.</param>
    /// <returns>The code point.</returns>
    internal static int ReadCodePoint(ReadOnlySpan<char> text, int index, out int length)
    {
        char high = text[index];
        if (char.IsHighSurrogate(high) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            length = 2;
            return char.ConvertToUtf32(high, text[index + 1]);
        }

        length = 1;
        return high;
    }

    /// <summary>Reads the class of the next unit: skips the combining marks and joiners that belong to the current unit (LB9) and resolves the code point after them.</summary>
    /// <param name="text">The text.</param>
    /// <param name="index">The UTF-16 index after the current code point; receives the index after the unit's first code point.</param>
    /// <param name="tailoring">The tailoring, or <see langword="null"/>.</param>
    /// <param name="traits">Receives the traits of the unit; none at the end of text.</param>
    /// <returns>The class of the next unit, or <see cref="EndOfText"/>.</returns>
    internal static Lb PeekUnit(ReadOnlySpan<char> text, ref int index, LineBreakTailoring? tailoring, out LineBreakTraits traits)
    {
        while (index < text.Length)
        {
            int codePoint = ReadCodePoint(text, index, out int length);
            index += length;
            Lb value = Resolve(codePoint, tailoring, out traits);
            if (value is not (Lb.CombiningMark or Lb.ZWJ))
            {
                return value;
            }
        }

        traits = LineBreakTraits.None;
        return EndOfText;
    }

    /// <summary>Reads the next code point: decides whether the text may break before it and moves the state past it.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="text">The whole text, for the rules that look ahead.</param>
    /// <param name="next">The UTF-16 index after the code point.</param>
    /// <returns>The decision for the position before the code point; <see cref="LineBreakDecision.NoBreak"/> at the start of text (LB2).</returns>
    internal LineBreakDecision Next(int codePoint, ReadOnlySpan<char> text, int next)
    {
        Lb right = Resolve(codePoint, _tailoring, out LineBreakTraits traits);
        bool joiner = right == Lb.ZWJ;
        UcdGraphemeClusterBreak cluster = _tailoring is { LatinLineBreak: true }
            ? UnicodeTables.GetGraphemeClusterBreak(codePoint)
            : UcdGraphemeClusterBreak.Other;
        if (_left == StartOfText)
        {
            Push(right is Lb.CombiningMark or Lb.ZWJ ? Lb.Alphabetic : right, traits, joiner);
            _lastIsPrepend = cluster == UcdGraphemeClusterBreak.Prepend;
            return LineBreakDecision.NoBreak;
        }

        LineBreakDecision decision = Decide(ref right, traits, text, next, out bool attached);
        if (_tailoring is not null && !attached)
        {
            decision = Tailor(_tailoring, decision, right, cluster);
        }

        _lastIsPrepend = cluster == UcdGraphemeClusterBreak.Prepend;
        if (attached)
        {
            _leftEndsWithJoiner = joiner;
        }
        else
        {
            Push(right, traits, joiner);
        }

        return decision;
    }

    /// <summary>
    /// Applies <c>eaLnBrk</c> and <c>latinLnBrk</c> (chapter 12 section 6.9.3) to the decision of rules LB4 to LB31 between the last
    /// unit and a code point of class <paramref name="right"/>.
    /// </summary>
    private readonly LineBreakDecision Tailor(LineBreakTailoring tailoring, LineBreakDecision decision, Lb right, UcdGraphemeClusterBreak cluster)
    {
        Lb left = _left;
        if (decision == LineBreakDecision.Break)
        {
            // eaLnBrk = false: East Asian text breaks only at spaces and the explicit opportunities, so a permitted break between an
            // ideograph and an ideograph, letter or number is removed.
            bool ideographAndWord = (left == Lb.Ideographic && right is Lb.Ideographic or Lb.Alphabetic or Lb.HebrewLetter or Lb.Numeric)
                || (right == Lb.Ideographic && left is Lb.Alphabetic or Lb.HebrewLetter or Lb.Numeric);
            return !tailoring.EastAsianLineBreak && ideographAndWord ? LineBreakDecision.NoBreak : decision;
        }

        // latinLnBrk = true: a break between any two grapheme clusters inside a sequence of letters and numbers, but not inside a
        // cluster (a Prepend character before, an Extend, ZWJ or SpacingMark character after) or an emoji sequence (after a ZWJ).
        if (decision == LineBreakDecision.NoBreak && tailoring.LatinLineBreak
            && left is Lb.Alphabetic or Lb.HebrewLetter or Lb.Numeric && right is Lb.Alphabetic or Lb.HebrewLetter or Lb.Numeric
            && !_leftEndsWithJoiner && !_lastIsPrepend
            && cluster is not (UcdGraphemeClusterBreak.Extend or UcdGraphemeClusterBreak.ZWJ or UcdGraphemeClusterBreak.SpacingMark))
        {
            return LineBreakDecision.Break;
        }

        return decision;
    }

    private static bool IsAksara(Lb value, LineBreakTraits traits)
    {
        return value is Lb.Aksara or Lb.AksaraStart || (traits & LineBreakTraits.DottedCircle) != 0;
    }

    private static bool IsFinalQuoteFollower(Lb value)
    {
        return value is Lb.Space or Lb.Glue or Lb.WordJoiner or Lb.ClosePunctuation or Lb.Quotation or Lb.CloseParenthesis
            or Lb.Exclamation or Lb.InfixNumeric or Lb.BreakSymbols or Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed
            or Lb.NextLine or Lb.ZWSpace or EndOfText;
    }

    /// <summary>Applies LB4 to LB31 to the position between the last unit and a code point of class <paramref name="right"/>.</summary>
    private readonly LineBreakDecision Decide(ref Lb right, LineBreakTraits traits, ReadOnlySpan<char> text, int next, out bool attached)
    {
        attached = false;
        Lb left = _left;

        // LB4, LB5: always break after hard line breaks, but not between CR and LF.
        if (left == Lb.CarriageReturn && right == Lb.LineFeed)
        {
            return LineBreakDecision.NoBreak;
        }

        if (left is Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed or Lb.NextLine)
        {
            right = AsAlphabetic(right);
            return LineBreakDecision.Mandatory;
        }

        // LB6: do not break before hard line breaks. LB7: do not break before spaces or zero width space.
        if (right is Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed or Lb.NextLine or Lb.Space or Lb.ZWSpace)
        {
            return LineBreakDecision.NoBreak;
        }

        // LB8: break after zero width space and the spaces that follow it.
        if (_beforeSpaces == Lb.ZWSpace)
        {
            right = AsAlphabetic(right);
            return LineBreakDecision.Break;
        }

        // LB9: a combining mark or joiner continues the unit before it unless that is a space (the others are handled above).
        // LB10: otherwise it is AL.
        if (right is Lb.CombiningMark or Lb.ZWJ)
        {
            if (left != Lb.Space)
            {
                attached = true;
                return LineBreakDecision.NoBreak;
            }

            right = Lb.Alphabetic;
        }

        // LB8a: do not break after a zero width joiner.
        if (_leftEndsWithJoiner)
        {
            return LineBreakDecision.NoBreak;
        }

        return DecideFromLb11(left, right, traits, text, next);
    }

    private readonly LineBreakDecision DecideFromLb11(Lb left, Lb right, LineBreakTraits traits, ReadOnlySpan<char> text, int next)
    {
        // LB11: do not break before or after a word joiner. LB12: do not break after glue.
        if (right == Lb.WordJoiner || left is Lb.WordJoiner or Lb.Glue)
        {
            return LineBreakDecision.NoBreak;
        }

        // LB12a: do not break before glue except after spaces and hyphens.
        if (right == Lb.Glue && left is not (Lb.Space or Lb.BreakAfter or Lb.Hyphen or Lb.UnambiguousHyphen))
        {
            return LineBreakDecision.NoBreak;
        }

        // LB13: do not break before closing punctuation, exclamations and solidus, even after spaces.
        if (right is Lb.ClosePunctuation or Lb.CloseParenthesis or Lb.Exclamation or Lb.BreakSymbols)
        {
            return LineBreakDecision.NoBreak;
        }

        // LB14: do not break after an opening punctuation, even after spaces.
        // LB15a: do not break after an initial quotation mark that starts a quotation, even after spaces.
        if (_beforeSpaces == Lb.OpenPunctuation || (_beforeSpaces == Lb.Quotation && _beforeSpacesOpensQuote))
        {
            return LineBreakDecision.NoBreak;
        }

        // LB15b: do not break before a final quotation mark that ends a quotation.
        if (right == Lb.Quotation && (traits & LineBreakTraits.FinalQuote) != 0)
        {
            int index = next;
            if (IsFinalQuoteFollower(PeekUnit(text, ref index, _tailoring, out _)))
            {
                return LineBreakDecision.NoBreak;
            }
        }

        if (right == Lb.InfixNumeric)
        {
            // LB15c: break between a space and an infix separator that starts a number.
            if (left == Lb.Space)
            {
                int index = next;
                if (PeekUnit(text, ref index, _tailoring, out _) == Lb.Numeric)
                {
                    return LineBreakDecision.Break;
                }
            }

            // LB15d: otherwise do not break before an infix separator.
            return LineBreakDecision.NoBreak;
        }

        // LB16: do not break between closing punctuation and a nonstarter, even with spaces between.
        // LB17: do not break between two B2, even with spaces between.
        if ((right == Lb.Nonstarter && _beforeSpaces is Lb.ClosePunctuation or Lb.CloseParenthesis)
            || (right == Lb.BreakBoth && _beforeSpaces == Lb.BreakBoth))
        {
            return LineBreakDecision.NoBreak;
        }

        // LB18: break after spaces.
        if (left == Lb.Space)
        {
            return LineBreakDecision.Break;
        }

        return TryDecideQuotesAndHyphens(left, right, traits, text, next, out LineBreakDecision decision)
            ? decision
            : DecideFromLb22(left, right, traits, text, next);
    }

    /// <summary>LB19 to LB21b.</summary>
    /// <returns><see langword="true"/> when one of the rules applies.</returns>
    private readonly bool TryDecideQuotesAndHyphens(Lb left, Lb right, LineBreakTraits traits, ReadOnlySpan<char> text, int next, out LineBreakDecision decision)
    {
        decision = LineBreakDecision.NoBreak;

        // LB19: do not break before a quotation mark that is not initial, or after one that is not final.
        if ((right == Lb.Quotation && (traits & LineBreakTraits.InitialQuote) == 0)
            || (left == Lb.Quotation && (_leftTraits & LineBreakTraits.FinalQuote) == 0))
        {
            return true;
        }

        // LB19a: unless the context is East Asian, do not break around quotation marks.
        if (right == Lb.Quotation)
        {
            if ((_leftTraits & LineBreakTraits.EastAsian) == 0)
            {
                return true;
            }

            int index = next;
            Lb after = PeekUnit(text, ref index, _tailoring, out LineBreakTraits afterTraits);
            if (after == EndOfText || (afterTraits & LineBreakTraits.EastAsian) == 0)
            {
                return true;
            }
        }

        if (left == Lb.Quotation && ((traits & LineBreakTraits.EastAsian) == 0 || (_beforeLeftTraits & LineBreakTraits.EastAsian) == 0))
        {
            return true;
        }

        // LB20: break before and after contingent breaks.
        if (right == Lb.ContingentBreak || left == Lb.ContingentBreak)
        {
            decision = LineBreakDecision.Break;
            return true;
        }

        bool hyphen = left is Lb.Hyphen or Lb.UnambiguousHyphen;

        // LB20a: do not break after a word-initial hyphen.
        // LB21: do not break before hyphens and small characters, or after break-before characters.
        // LB21a: do not break after a Hebrew letter and a hyphen. LB21b: do not break between a solidus and a Hebrew letter.
        return (hyphen && right is Lb.Alphabetic or Lb.HebrewLetter
                && _beforeLeft is StartOfText or Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed or Lb.NextLine or Lb.Space
                    or Lb.ZWSpace or Lb.ContingentBreak or Lb.Glue)
            || right is Lb.BreakAfter or Lb.UnambiguousHyphen or Lb.Hyphen or Lb.Nonstarter
            || left == Lb.BreakBefore
            || (hyphen && _beforeLeft == Lb.HebrewLetter && right != Lb.HebrewLetter)
            || (left == Lb.BreakSymbols && right == Lb.HebrewLetter);
    }

    /// <summary>LB22 to LB31.</summary>
    private readonly LineBreakDecision DecideFromLb22(Lb left, Lb right, LineBreakTraits traits, ReadOnlySpan<char> text, int next)
    {
        bool leftLetter = left is Lb.Alphabetic or Lb.HebrewLetter;
        bool rightLetter = right is Lb.Alphabetic or Lb.HebrewLetter;

        // LB22: do not break before ellipses.
        // LB23: do not break between digits and letters.
        // LB23a: do not break between numeric prefixes and ideographs, or between ideographs and numeric postfixes.
        // LB24: do not break between numeric prefix or postfix and letters.
        if (right == Lb.Inseparable
            || (leftLetter && right == Lb.Numeric) || (left == Lb.Numeric && rightLetter)
            || (left == Lb.PrefixNumeric && right is Lb.Ideographic or Lb.EBase or Lb.EModifier)
            || (left is Lb.Ideographic or Lb.EBase or Lb.EModifier && right == Lb.PostfixNumeric)
            || (left is Lb.PrefixNumeric or Lb.PostfixNumeric && rightLetter)
            || (leftLetter && right is Lb.PrefixNumeric or Lb.PostfixNumeric))
        {
            return LineBreakDecision.NoBreak;
        }

        if (DecideNumber(left, right, text, next))
        {
            return LineBreakDecision.NoBreak;
        }

        // LB26: do not break a Korean syllable. LB27: treat a Korean syllable block like an ideograph.
        bool rightKorean = right is Lb.JL or Lb.JV or Lb.JT or Lb.H2 or Lb.H3;
        if ((left == Lb.JL && right is Lb.JL or Lb.JV or Lb.H2 or Lb.H3)
            || (left is Lb.JV or Lb.H2 && right is Lb.JV or Lb.JT)
            || (left is Lb.JT or Lb.H3 && right == Lb.JT)
            || (left is Lb.JL or Lb.JV or Lb.JT or Lb.H2 or Lb.H3 && right == Lb.PostfixNumeric)
            || (left == Lb.PrefixNumeric && rightKorean))
        {
            return LineBreakDecision.NoBreak;
        }

        // LB28: do not break between alphabetics.
        if (leftLetter && rightLetter)
        {
            return LineBreakDecision.NoBreak;
        }

        // LB28a: do not break inside the orthographic syllables of Brahmic scripts.
        bool leftAksara = IsAksara(left, _leftTraits);
        bool rightAksara = IsAksara(right, traits);
        if ((left == Lb.AksaraPrebase && rightAksara)
            || (leftAksara && right is Lb.ViramaFinal or Lb.Virama)
            || (left == Lb.Virama && IsAksara(_beforeLeft, _beforeLeftTraits) && (right == Lb.Aksara || (traits & LineBreakTraits.DottedCircle) != 0)))
        {
            return LineBreakDecision.NoBreak;
        }

        if (leftAksara && rightAksara)
        {
            int index = next;
            if (PeekUnit(text, ref index, _tailoring, out _) == Lb.ViramaFinal)
            {
                return LineBreakDecision.NoBreak;
            }
        }

        // LB29: do not break between numeric punctuation and alphabetics.
        // LB30: do not break between letters, numbers or ordinary symbols and non-East-Asian opening or closing punctuation.
        // LB30a: break between pairs of regional indicators only. LB30b: do not break between an emoji base (or a potential
        // emoji) and an emoji modifier.
        if ((left == Lb.InfixNumeric && rightLetter)
            || (left is Lb.Alphabetic or Lb.HebrewLetter or Lb.Numeric && right == Lb.OpenPunctuation && (traits & LineBreakTraits.EastAsian) == 0)
            || (left == Lb.CloseParenthesis && (_leftTraits & LineBreakTraits.EastAsian) == 0 && right is Lb.Alphabetic or Lb.HebrewLetter or Lb.Numeric)
            || (left == Lb.RegionalIndicator && right == Lb.RegionalIndicator && (_regionalIndicators & 1) != 0)
            || (right == Lb.EModifier && (left == Lb.EBase || (_leftTraits & LineBreakTraits.PictographicUnassigned) != 0)))
        {
            return LineBreakDecision.NoBreak;
        }

        // LB31: break everywhere else.
        return LineBreakDecision.Break;
    }

    /// <summary>LB25: do not break inside numbers.</summary>
    /// <returns><see langword="true"/> when a rule of LB25 forbids the break.</returns>
    private readonly bool DecideNumber(Lb left, Lb right, ReadOnlySpan<char> text, int next)
    {
        // NU (SY | IS)* (CL | CP)? × (PO | PR), NU (SY | IS)* × NU.
        if ((right is Lb.PostfixNumeric or Lb.PrefixNumeric && _number != LineBreakNumberState.None)
            || (right == Lb.Numeric && _number == LineBreakNumberState.InNumber))
        {
            return true;
        }

        // (PO | PR) × NU, HY × NU, IS × NU.
        if (right == Lb.Numeric && left is Lb.PostfixNumeric or Lb.PrefixNumeric or Lb.Hyphen or Lb.InfixNumeric)
        {
            return true;
        }

        // (PO | PR) × OP NU, (PO | PR) × OP IS NU.
        if (right == Lb.OpenPunctuation && left is Lb.PostfixNumeric or Lb.PrefixNumeric)
        {
            int index = next;
            Lb first = PeekUnit(text, ref index, _tailoring, out _);
            return first == Lb.Numeric || (first == Lb.InfixNumeric && PeekUnit(text, ref index, _tailoring, out _) == Lb.Numeric);
        }

        return false;
    }

    private static Lb AsAlphabetic(Lb value)
    {
        return value is Lb.CombiningMark or Lb.ZWJ ? Lb.Alphabetic : value;
    }

    /// <summary>Makes a code point of class <paramref name="value"/> the last unit.</summary>
    private void Push(Lb value, LineBreakTraits traits, bool joiner)
    {
        _number = value switch
        {
            Lb.Numeric => LineBreakNumberState.InNumber,
            Lb.BreakSymbols or Lb.InfixNumeric when _number == LineBreakNumberState.InNumber => LineBreakNumberState.InNumber,
            Lb.ClosePunctuation or Lb.CloseParenthesis when _number == LineBreakNumberState.InNumber => LineBreakNumberState.AfterClose,
            _ => LineBreakNumberState.None,
        };
        _regionalIndicators = value != Lb.RegionalIndicator ? 0 : _left == Lb.RegionalIndicator ? _regionalIndicators + 1 : 1;
        if (value != Lb.Space)
        {
            // LB15a: an initial quotation mark starts a quotation after the start of text, a hard break, an opening punctuation,
            // a quotation mark, glue, a space or a zero width space.
            _beforeSpacesOpensQuote = value == Lb.Quotation && (traits & LineBreakTraits.InitialQuote) != 0
                && _left is StartOfText or Lb.MandatoryBreak or Lb.CarriageReturn or Lb.LineFeed or Lb.NextLine or Lb.OpenPunctuation
                    or Lb.Quotation or Lb.Glue or Lb.Space or Lb.ZWSpace;
            _beforeSpaces = value;
        }

        _beforeLeft = _left;
        _beforeLeftTraits = _leftTraits;
        _left = value;
        _leftTraits = traits;
        _leftEndsWithJoiner = joiner;
    }
}
