// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Numbering;

[TestClass]
[Requirement("FR-TXT-068")]
public sealed class LatinCounterTests
{
    // The values of TR-TXT-005.
    private static readonly int[] s_values = [1, 2, 9, 10, 20, 21, 26, 27, 49, 50, 51, 99, 100, 3999, 4000, 32767];

    // Letters start again after 780: 3999 shows as 99, 4000 as 100 and 32767 as 7.
    private static readonly string[] s_alpha =
    [
        "a", "b", "i", "j", "t", "u", "z", "aa", "ww", "xx", "yy", "uuuu", "vvvv",
        "uuuu", "vvvv", "g",
    ];

    private static readonly string[] s_roman =
    [
        "i", "ii", "ix", "x", "xx", "xxi", "xxvi", "xxvii", "xlix", "l", "li", "xcix", "c",
        "mmmcmxcix", "mmmm", new string('m', 32) + "dcclxvii",
    ];

    [TestMethod]
    [DataRow(AutoNumberScheme.AlphaLcParenBoth, "(", ")")]
    [DataRow(AutoNumberScheme.AlphaLcParenR, "", ")")]
    [DataRow(AutoNumberScheme.AlphaLcPeriod, "", ".")]
    public void LowerCaseLetters(AutoNumberScheme scheme, string prefix, string suffix)
    {
        NumberingGoldens.Check(scheme, prefix, suffix, s_values, s_alpha);
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.AlphaUcParenBoth, "(", ")")]
    [DataRow(AutoNumberScheme.AlphaUcParenR, "", ")")]
    [DataRow(AutoNumberScheme.AlphaUcPeriod, "", ".")]
    public void UpperCaseLetters(AutoNumberScheme scheme, string prefix, string suffix)
    {
        NumberingGoldens.Check(scheme, prefix, suffix, s_values, Array.ConvertAll(s_alpha, static s => s.ToUpperInvariant()));
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.ArabicParenBoth, "(", ")")]
    [DataRow(AutoNumberScheme.ArabicParenR, "", ")")]
    [DataRow(AutoNumberScheme.ArabicPeriod, "", ".")]
    [DataRow(AutoNumberScheme.ArabicPlain, "", "")]
    public void Decimals(AutoNumberScheme scheme, string prefix, string suffix)
    {
        NumberingGoldens.Check(
            scheme,
            prefix,
            suffix,
            s_values,
            ["1", "2", "9", "10", "20", "21", "26", "27", "49", "50", "51", "99", "100", "3999", "4000", "32767"]);
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.RomanLcParenBoth, "(", ")")]
    [DataRow(AutoNumberScheme.RomanLcParenR, "", ")")]
    [DataRow(AutoNumberScheme.RomanLcPeriod, "", ".")]
    public void LowerCaseRoman(AutoNumberScheme scheme, string prefix, string suffix)
    {
        NumberingGoldens.Check(scheme, prefix, suffix, s_values, s_roman);
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.RomanUcParenBoth, "(", ")")]
    [DataRow(AutoNumberScheme.RomanUcParenR, "", ")")]
    [DataRow(AutoNumberScheme.RomanUcPeriod, "", ".")]
    public void UpperCaseRoman(AutoNumberScheme scheme, string prefix, string suffix)
    {
        NumberingGoldens.Check(scheme, prefix, suffix, s_values, Array.ConvertAll(s_roman, static s => s.ToUpperInvariant()));
    }

    [TestMethod]
    public void Format_AboveTheLargestNumber_StartsAgainAtOne()
    {
        Assert.AreEqual("1.", AutoNumberFormatter.Format(AutoNumberScheme.ArabicPeriod, 32768));
    }

    [TestMethod]
    public void Letters_StartAgainAfter780()
    {
        NumberingGoldens.Check(AutoNumberScheme.AlphaLcPeriod, "", ".", [780, 781, 1560, 1561], [new string('z', 30), "a", new string('z', 30), "a"]);
    }

    [TestMethod]
    public void Format_BelowOne_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AutoNumberFormatter.Format(AutoNumberScheme.ArabicPeriod, 0));
    }

    [TestMethod]
    public void Format_AllocatesOnlyTheString()
    {
        _ = AutoNumberFormatter.Format(AutoNumberScheme.RomanUcParenBoth, 3888);
        long before = GC.GetAllocatedBytesForCurrentThread();
        string label = AutoNumberFormatter.Format(AutoNumberScheme.RomanUcParenBoth, 3888);
        long used = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual("(MMMDCCCLXXXVIII)", label);
        Assert.IsLessThanOrEqualTo(64L + (2 * label.Length), used);
    }
}
