// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Numbering;

[TestClass]
[Requirement("FR-TXT-068")]
[Requirement("FR-TXT-069")]
public sealed class ComplexScriptCounterTests
{
    private static readonly int[] s_values = [1, 2, 28, 29, 100];

    [TestMethod]
    public void Arabic_Hijai()
    {
        Check(AutoNumberScheme.Arabic1Minus, "", "-", "أ", "ب", "ي", "أأ", "طططط");
    }

    [TestMethod]
    public void Arabic_Abjad()
    {
        Check(AutoNumberScheme.Arabic2Minus, "", "-", "أ", "ب", "ظ", "أأ", "عععع");
    }

    // 28 = 22 + 6, 29 = 22 + 7 and 100 = 22 * 4 + 12: one tav for every 22.
    [TestMethod]
    public void Hebrew()
    {
        Check(AutoNumberScheme.Hebrew2Minus, "", "-", "א", "ב", "תו", "תז", "תתתתל");
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.ThaiAlphaPeriod, "", ".")]
    [DataRow(AutoNumberScheme.ThaiAlphaParenR, "", ")")]
    [DataRow(AutoNumberScheme.ThaiAlphaParenBoth, "(", ")")]
    public void ThaiLetters(AutoNumberScheme scheme, string prefix, string suffix)
    {
        Check(scheme, prefix, suffix, "ก", "ข", "ฟ", "ภ", "ตตต");
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.ThaiNumPeriod, "", ".")]
    [DataRow(AutoNumberScheme.ThaiNumParenR, "", ")")]
    [DataRow(AutoNumberScheme.ThaiNumParenBoth, "(", ")")]
    public void ThaiDigits(AutoNumberScheme scheme, string prefix, string suffix)
    {
        Check(scheme, prefix, suffix, "๑", "๒", "๒๘", "๒๙", "๑๐๐");
    }

    // The 16 vowels: 28 = 16 + 12, 29 = 16 + 13 and 100 = 16 * 6 + 4.
    [TestMethod]
    public void HindiAlpha_IsTheVowels()
    {
        Check(AutoNumberScheme.HindiAlphaPeriod, "", ".", "अ", "आ", "ऐऐ", "ऑऑ", "ईईईईईईई");
    }

    // The 34 consonants: 100 = 34 * 2 + 32.
    [TestMethod]
    public void HindiAlpha1_IsTheConsonants()
    {
        Check(AutoNumberScheme.HindiAlpha1Period, "", ".", "क", "ख", "ल", "ळ", "षषष");
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.HindiNumPeriod, ".")]
    [DataRow(AutoNumberScheme.HindiNumParenR, ")")]
    public void DevanagariDigits(AutoNumberScheme scheme, string suffix)
    {
        Check(scheme, "", suffix, "१", "२", "२८", "२९", "१००");
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.Arabic1Minus, 392, 14, 'ي')]
    [DataRow(AutoNumberScheme.Arabic2Minus, 392, 14, 'ظ')]
    [DataRow(AutoNumberScheme.Hebrew2Minus, 392, 18, 'צ')]
    [DataRow(AutoNumberScheme.ThaiAlphaPeriod, 780, 20, 'ก')]
    [DataRow(AutoNumberScheme.HindiAlphaPeriod, 780, 49, 'ऐ')]
    public void Letters_StartAgainAfterTheirPeriod(AutoNumberScheme scheme, int period, int length, char last)
    {
        string label = AutoNumberFormatter.Format(scheme, period);

        Assert.AreEqual(length + 1, label.Length);
        Assert.AreEqual(last, label[^2]);
        Assert.AreEqual(AutoNumberFormatter.Format(scheme, 1), AutoNumberFormatter.Format(scheme, period + 1));
    }

    private static void Check(AutoNumberScheme scheme, string prefix, string suffix, params string[] counts)
    {
        NumberingGoldens.Check(scheme, prefix, suffix, s_values, counts);
    }
}
