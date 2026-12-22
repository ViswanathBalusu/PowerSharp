// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>Formats the label of an automatic number (spec 11 section 6.3, FR-TXT-068 to FR-TXT-070).</summary>
/// <remarks>No host culture data is read, and the label string is the only allocation.</remarks>
internal static class AutoNumberFormatter
{
    /// <summary>The largest number that a label is defined for (FR-TXT-068).</summary>
    internal const int MaxValue = NumberingDeviations.NumberPeriod;

    private const char FullWidthZero = '\uFF10';
    private const char FullWidthPeriod = '\uFF0E';

    /// <summary>
    /// Gets the label of a number. <see cref="AutoNumberScheme.Unknown"/> and a value that is not a member format like
    /// <see cref="AutoNumberScheme.ArabicPeriod"/>. A number above <see cref="MaxValue"/> starts again at 1, as measured in
    /// PowerPoint (32768 shows as 1); the alphabetic schemes start again sooner (<see cref="NumberingDeviations"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than 1.</exception>
    internal static string Format(AutoNumberScheme scheme, int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        value = ((value - 1) % Period(scheme)) + 1;

        // The longest labels repeat one of at least 11 letters; every other one fits in the constant part.
        Span<char> buffer = stackalloc char[48 + (value / 11)];
        int start = scheme is AutoNumberScheme.AlphaLcParenBoth or AutoNumberScheme.AlphaUcParenBoth or AutoNumberScheme.ArabicParenBoth
            or AutoNumberScheme.RomanLcParenBoth or AutoNumberScheme.RomanUcParenBoth or AutoNumberScheme.ThaiAlphaParenBoth
            or AutoNumberScheme.ThaiNumParenBoth ? 1 : 0;
        buffer[0] = '(';
        int length = start + WriteNumber(buffer[start..], scheme, value);
        char suffix = Suffix(scheme);
        if (suffix != '\0')
        {
            buffer[length++] = suffix;
        }

        return new string(buffer[..length]);
    }

    private static int WriteNumber(Span<char> destination, AutoNumberScheme scheme, int value)
    {
        return scheme switch
        {
            AutoNumberScheme.AlphaLcParenBoth or AutoNumberScheme.AlphaLcParenR or AutoNumberScheme.AlphaLcPeriod
                => LatinCounters.WriteRepeated(destination, "abcdefghijklmnopqrstuvwxyz", value),
            AutoNumberScheme.AlphaUcParenBoth or AutoNumberScheme.AlphaUcParenR or AutoNumberScheme.AlphaUcPeriod
                => LatinCounters.WriteRepeated(destination, "ABCDEFGHIJKLMNOPQRSTUVWXYZ", value),
            AutoNumberScheme.RomanLcParenBoth or AutoNumberScheme.RomanLcParenR or AutoNumberScheme.RomanLcPeriod
                => LatinCounters.WriteRoman(destination, value, upper: false),
            AutoNumberScheme.RomanUcParenBoth or AutoNumberScheme.RomanUcParenR or AutoNumberScheme.RomanUcPeriod
                => LatinCounters.WriteRoman(destination, value, upper: true),
            AutoNumberScheme.CircleNumDbPlain => EastAsianCounters.WriteCircled(destination, value),
            AutoNumberScheme.CircleNumWdBlackPlain => EastAsianCounters.WriteCircledBlack(destination, Wingdings(value)),
            AutoNumberScheme.CircleNumWdWhitePlain => EastAsianCounters.WriteCircledSansSerif(destination, Wingdings(value)),
            AutoNumberScheme.ArabicDbPeriod or AutoNumberScheme.ArabicDbPlain => LatinCounters.WriteDecimal(destination, value, FullWidthZero),
            AutoNumberScheme.Ea1ChsPeriod or AutoNumberScheme.Ea1ChsPlain
                => EastAsianCounters.WriteChinese(destination, value, NumberingDeviations.SimplifiedPositionalFrom),
            AutoNumberScheme.Ea1ChtPeriod or AutoNumberScheme.Ea1ChtPlain
                => EastAsianCounters.WriteChinese(destination, value, NumberingDeviations.TraditionalPositionalFrom),
            AutoNumberScheme.Ea1JpnChsDbPeriod or AutoNumberScheme.Ea1JpnKorPlain or AutoNumberScheme.Ea1JpnKorPeriod
                => EastAsianCounters.WriteJapanese(destination, value, NumberingDeviations.JapanesePositionalFrom),
            AutoNumberScheme.Arabic1Minus => LatinCounters.WriteRepeated(destination, ComplexScriptCounters.ArabicHijai, value),
            AutoNumberScheme.Arabic2Minus => LatinCounters.WriteRepeated(destination, NumberingDeviations.AbjadLetters, value),
            AutoNumberScheme.Hebrew2Minus => ComplexScriptCounters.WriteHebrew(destination, value),
            AutoNumberScheme.ThaiAlphaPeriod or AutoNumberScheme.ThaiAlphaParenR or AutoNumberScheme.ThaiAlphaParenBoth
                => LatinCounters.WriteRepeated(destination, ComplexScriptCounters.Thai, value),
            AutoNumberScheme.ThaiNumPeriod or AutoNumberScheme.ThaiNumParenR or AutoNumberScheme.ThaiNumParenBoth
                => LatinCounters.WriteDecimal(destination, value, ComplexScriptCounters.ThaiZero),
            AutoNumberScheme.HindiAlphaPeriod => LatinCounters.WriteRepeated(destination, NumberingDeviations.HindiAlphaLetters, value),
            AutoNumberScheme.HindiAlpha1Period => LatinCounters.WriteRepeated(destination, NumberingDeviations.HindiAlpha1Letters, value),
            AutoNumberScheme.HindiNumPeriod or AutoNumberScheme.HindiNumParenR
                => LatinCounters.WriteDecimal(destination, value, ComplexScriptCounters.DevanagariZero),
            _ => LatinCounters.WriteDecimal(destination, value),
        };
    }

    private static int Period(AutoNumberScheme scheme)
    {
        return scheme switch
        {
            AutoNumberScheme.AlphaLcParenBoth or AutoNumberScheme.AlphaLcParenR or AutoNumberScheme.AlphaLcPeriod
                or AutoNumberScheme.AlphaUcParenBoth or AutoNumberScheme.AlphaUcParenR or AutoNumberScheme.AlphaUcPeriod
                or AutoNumberScheme.ThaiAlphaPeriod or AutoNumberScheme.ThaiAlphaParenR or AutoNumberScheme.ThaiAlphaParenBoth
                or AutoNumberScheme.HindiAlphaPeriod or AutoNumberScheme.HindiAlpha1Period => NumberingDeviations.AlphabeticPeriod,
            AutoNumberScheme.Arabic1Minus or AutoNumberScheme.Arabic2Minus or AutoNumberScheme.Hebrew2Minus
                => NumberingDeviations.RightToLeftPeriod,
            _ => NumberingDeviations.NumberPeriod,
        };
    }

    private static int Wingdings(int value)
    {
        return ((value - 1) % NumberingDeviations.WingdingsCycle) + 1;
    }

    private static char Suffix(AutoNumberScheme scheme)
    {
        return scheme switch
        {
            AutoNumberScheme.ArabicPlain or AutoNumberScheme.ArabicDbPlain or AutoNumberScheme.CircleNumDbPlain
                or AutoNumberScheme.CircleNumWdBlackPlain or AutoNumberScheme.CircleNumWdWhitePlain or AutoNumberScheme.Ea1ChsPlain
                or AutoNumberScheme.Ea1ChtPlain or AutoNumberScheme.Ea1JpnKorPlain => '\0',
            AutoNumberScheme.AlphaLcParenBoth or AutoNumberScheme.AlphaUcParenBoth or AutoNumberScheme.AlphaLcParenR
                or AutoNumberScheme.AlphaUcParenR or AutoNumberScheme.ArabicParenBoth or AutoNumberScheme.ArabicParenR
                or AutoNumberScheme.RomanLcParenBoth or AutoNumberScheme.RomanUcParenBoth or AutoNumberScheme.RomanLcParenR
                or AutoNumberScheme.RomanUcParenR or AutoNumberScheme.ThaiAlphaParenR or AutoNumberScheme.ThaiAlphaParenBoth
                or AutoNumberScheme.ThaiNumParenR or AutoNumberScheme.ThaiNumParenBoth or AutoNumberScheme.HindiNumParenR => ')',
            AutoNumberScheme.ArabicDbPeriod or AutoNumberScheme.Ea1JpnChsDbPeriod => FullWidthPeriod,
            AutoNumberScheme.Arabic1Minus or AutoNumberScheme.Arabic2Minus or AutoNumberScheme.Hebrew2Minus => '-',
            _ => '.',
        };
    }
}
