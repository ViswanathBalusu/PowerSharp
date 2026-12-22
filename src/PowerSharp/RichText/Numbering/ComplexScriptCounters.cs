// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>Arabic, Hebrew, Thai and Devanagari counting (spec 11 section 6.3). Labels are logical strings; layout reorders them.</summary>
/// <remarks>
/// The alphabets are those that PowerPoint shows; which scheme uses which is in <see cref="NumberingDeviations"/>.
/// </remarks>
internal static class ComplexScriptCounters
{
    /// <summary>The zero of the Thai digits.</summary>
    internal const char ThaiZero = '\u0E50';

    /// <summary>The zero of the Devanagari digits.</summary>
    internal const char DevanagariZero = '\u0966';

    /// <summary>The 28 letters in hija'i order, the first as alef with hamza above.</summary>
    internal const string ArabicHijai =
        "\u0623\u0628\u062A\u062B\u062C\u062D\u062E\u062F\u0630\u0631\u0632\u0633\u0634\u0635\u0636\u0637\u0638\u0639\u063A\u0641\u0642\u0643\u0644\u0645\u0646\u0647\u0648\u064A";

    /// <summary>The 28 letters in abjad order, ending dad, ghain, zah as PowerPoint has it (the standard order: dad, zah, ghain).</summary>
    internal const string ArabicAbjad =
        "\u0623\u0628\u062C\u062F\u0647\u0648\u0632\u062D\u0637\u064A\u0643\u0644\u0645\u0646\u0633\u0639\u0641\u0635\u0642\u0631\u0634\u062A\u062B\u062E\u0630\u0636\u063A\u0638";

    /// <summary>The 22 Hebrew letters from alef to tav, without the final forms.</summary>
    internal const string Hebrew =
        "\u05D0\u05D1\u05D2\u05D3\u05D4\u05D5\u05D6\u05D7\u05D8\u05D9\u05DB\u05DC\u05DE\u05E0\u05E1\u05E2\u05E4\u05E6\u05E7\u05E8\u05E9\u05EA";

    /// <summary>The 41 Thai consonants of the <c>thai-alphabetic</c> style (without U+0E03, U+0E05 and U+0E06).</summary>
    internal const string Thai =
        "\u0E01\u0E02\u0E04\u0E07\u0E08\u0E09\u0E0A\u0E0B\u0E0C\u0E0D\u0E0E\u0E0F\u0E10\u0E11\u0E12\u0E13\u0E14\u0E15\u0E16\u0E17\u0E18"
        + "\u0E19\u0E1A\u0E1B\u0E1C\u0E1D\u0E1E\u0E1F\u0E20\u0E21\u0E22\u0E23\u0E25\u0E27\u0E28\u0E29\u0E2A\u0E2B\u0E2C\u0E2D\u0E2E";

    /// <summary>The 34 Devanagari consonants from ka to ha, without U+0929, U+0931 and U+0934.</summary>
    internal const string DevanagariConsonants =
        "\u0915\u0916\u0917\u0918\u0919\u091A\u091B\u091C\u091D\u091E\u091F\u0920\u0921\u0922\u0923\u0924\u0925\u0926\u0927\u0928"
        + "\u092A\u092B\u092C\u092D\u092E\u092F\u0930\u0932\u0933\u0935\u0936\u0937\u0938\u0939";

    /// <summary>The 16 independent Devanagari vowels, U+0905 to U+0914.</summary>
    internal const string DevanagariVowels =
        "\u0905\u0906\u0907\u0908\u0909\u090A\u090B\u090C\u090D\u090E\u090F\u0910\u0911\u0912\u0913\u0914";

    /// <summary>Writes a Hebrew number: one tav for every 22 and one letter for the rest.</summary>
    internal static int WriteHebrew(Span<char> destination, int value)
    {
        if (!NumberingDeviations.HebrewRepeatsTav)
        {
            return LatinCounters.WriteRepeated(destination, Hebrew, value);
        }

        int tavs = (value - 1) / Hebrew.Length;
        destination[..tavs].Fill(Hebrew[^1]);
        destination[tavs] = Hebrew[(value - 1) % Hebrew.Length];
        return tavs + 1;
    }
}
