// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>
/// Where automatic numbering follows PowerPoint instead of the CSS counter styles or the first text of spec 11 sections 6.2 and
/// 6.3. Everything here was measured with PowerPoint 2019 (16.0 build 20625); the sequencer and the counters ask this class and
/// hold no such rule themselves. Each member says what to put in its place to switch back.
/// </summary>
internal static class NumberingDeviations
{
    /// <summary>The number after which a label of a scheme that is not alphabetic starts again at 1 (32768 shows as 1).</summary>
    internal const int NumberPeriod = 32767;

    /// <summary>The same for the Latin, Thai and Devanagari letters: at most 30 Latin letters. Without it: <see cref="NumberPeriod"/>.</summary>
    internal const int AlphabeticPeriod = 780;

    /// <summary>The same for the Arabic and Hebrew letters. Without it: <see cref="NumberPeriod"/>.</summary>
    internal const int RightToLeftPeriod = 392;

    /// <summary>The last circled digit of <c>circleNumDbPlain</c>; decimal above it. Unicode has circled digits up to 50.</summary>
    internal const int CircledDigitLast = 20;

    /// <summary>The Wingdings circled digits repeat after this number. Without it (<see cref="int.MaxValue"/>): decimal above the range.</summary>
    internal const int WingdingsCycle = 10;

    /// <summary>The first number that <c>ea1Chs*</c> writes digit by digit. CSS <c>simp-chinese-informal</c>: 10000.</summary>
    internal const int SimplifiedPositionalFrom = 100;

    /// <summary>The first number that <c>ea1Cht*</c> writes digit by digit. CSS <c>trad-chinese-informal</c>: 10000.</summary>
    internal const int TraditionalPositionalFrom = 20;

    /// <summary>The first number that <c>ea1Jpn*</c> writes digit by digit. CSS <c>japanese-informal</c>: 10000.</summary>
    internal const int JapanesePositionalFrom = 10;

    /// <summary>The zero of the digit-by-digit forms, the white circle. CSS <c>cjk-decimal</c>: U+3007.</summary>
    internal const char PositionalZero = '\u25CB';

    /// <summary>Hebrew numbers above 22 repeat tav before one letter. Without it: the letter is repeated.</summary>
    internal static bool HebrewRepeatsTav => true;

    /// <summary>The letters of <c>arabic2Minus</c>: abjad order with ghain before zah.</summary>
    internal static string AbjadLetters => ComplexScriptCounters.ArabicAbjad;

    /// <summary>The letters of <c>hindiAlphaPeriod</c>: the vowels. Without it: the consonants.</summary>
    internal static string HindiAlphaLetters => ComplexScriptCounters.DevanagariVowels;

    /// <summary>The letters of <c>hindiAlpha1Period</c>: the consonants. Without it: the vowels.</summary>
    internal static string HindiAlpha1Letters => ComplexScriptCounters.DevanagariConsonants;

    /// <summary>
    /// An empty paragraph without an automatic number ends the sequences of its level and deeper, like one with text. Without
    /// it only a paragraph with text does.
    /// </summary>
    internal static bool EmptyParagraphBreaksSequence => true;

    /// <summary>
    /// An empty numbered paragraph takes no number, ends the deeper sequences and, when its scheme or start differs, that of
    /// its own level. Without it: it changes nothing.
    /// </summary>
    internal static bool EmptyNumberedParagraphRestarts => true;
}
