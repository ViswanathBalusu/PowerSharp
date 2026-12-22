// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Numbering;

[TestClass]
[Requirement("FR-TXT-068")]
[Requirement("FR-TXT-069")]
public sealed class EastAsianCounterTests
{
    private static readonly int[] s_values = [1, 2, 9, 10, 11, 20, 21, 26, 100, 101, 110, 111, 1000, 1001, 1010, 9999, 10000, 32767];

    // As CSS simp-chinese-informal up to 99, then one digit per place with the white circle for zero.
    private static readonly string[] s_simplified =
    [
        "一", "二", "九", "十", "十一", "二十", "二十一", "二十六", "一○○", "一○一", "一一○", "一一一", "一○○○", "一○○一", "一○一○",
        "九九九九", "一○○○○", "三二七六七",
    ];

    // As CSS up to 19, then digit by digit.
    private static readonly string[] s_traditional =
    [
        "一", "二", "九", "十", "十一", "二○", "二一", "二六", "一○○", "一○一", "一一○", "一一一", "一○○○", "一○○一", "一○一○",
        "九九九九", "一○○○○", "三二七六七",
    ];

    // Digit by digit from 10.
    private static readonly string[] s_japanese =
    [
        "一", "二", "九", "一○", "一一", "二○", "二一", "二六", "一○○", "一○一", "一一○", "一一一", "一○○○", "一○○一", "一○一○",
        "九九九九", "一○○○○", "三二七六七",
    ];

    [TestMethod]
    [DataRow(AutoNumberScheme.Ea1ChsPeriod, ".")]
    [DataRow(AutoNumberScheme.Ea1ChsPlain, "")]
    public void SimplifiedChinese(AutoNumberScheme scheme, string suffix)
    {
        NumberingGoldens.Check(scheme, "", suffix, s_values, s_simplified);
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.Ea1ChtPeriod, ".")]
    [DataRow(AutoNumberScheme.Ea1ChtPlain, "")]
    public void TraditionalChinese(AutoNumberScheme scheme, string suffix)
    {
        NumberingGoldens.Check(scheme, "", suffix, s_values, s_traditional);
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.Ea1JpnChsDbPeriod, "\uFF0E")]
    [DataRow(AutoNumberScheme.Ea1JpnKorPeriod, ".")]
    [DataRow(AutoNumberScheme.Ea1JpnKorPlain, "")]
    public void Japanese(AutoNumberScheme scheme, string suffix)
    {
        NumberingGoldens.Check(scheme, "", suffix, s_values, s_japanese);
    }

    // The CSS longhand styles themselves, which the thresholds of NumberingDeviations cut short.
    [TestMethod]
    [DataRow(101, "一百零一", "百一")]
    [DataRow(110, "一百一十", "百十")]
    [DataRow(1010, "一千零一十", "千十")]
    [DataRow(9999, "九千九百九十九", "九千九百九十九")]
    public void LonghandStyles_AreThoseOfCss(int value, string chinese, string japanese)
    {
        char[] buffer = new char[16];

        Assert.AreEqual(chinese, new string(buffer, 0, EastAsianCounters.WriteChinese(buffer, value, 10000)));
        Assert.AreEqual(japanese, new string(buffer, 0, EastAsianCounters.WriteJapanese(buffer, value, 10000)));
    }

    [TestMethod]
    [DataRow(AutoNumberScheme.ArabicDbPeriod, "\uFF0E")]
    [DataRow(AutoNumberScheme.ArabicDbPlain, "")]
    public void FullWidthDecimals(AutoNumberScheme scheme, string suffix)
    {
        NumberingGoldens.Check(
            scheme,
            "",
            suffix,
            [1, 2, 9, 10, 20, 21, 26, 27, 49, 50, 51, 99, 100, 3999, 4000, 32767],
            ["１", "２", "９", "１０", "２０", "２１", "２６", "２７", "４９", "５０", "５１", "９９", "１００", "３９９９", "４０００", "３２７６７"]);
    }

    [TestMethod]
    public void CircledDigits_FallBackToDecimalAboveTwenty()
    {
        NumberingGoldens.Check(
            AutoNumberScheme.CircleNumDbPlain,
            "",
            "",
            [1, 2, 9, 10, 20, 21, 50, 51, 32767, 32768],
            ["①", "②", "⑨", "⑩", "⑳", "21", "50", "51", "32767", "①"]);
    }

    [TestMethod]
    public void WingdingsNegativeCircledDigits_RepeatEveryTen()
    {
        NumberingGoldens.Check(
            AutoNumberScheme.CircleNumWdBlackPlain,
            "",
            "",
            [1, 2, 9, 10, 11, 20, 21, 51, 32767, 32768],
            ["❶", "❷", "❾", "❿", "❶", "❿", "❶", "❶", "❼", "❶"]);
    }

    [TestMethod]
    public void WingdingsSansSerifCircledDigits_RepeatEveryTen()
    {
        NumberingGoldens.Check(
            AutoNumberScheme.CircleNumWdWhitePlain,
            "",
            "",
            [1, 2, 9, 10, 11, 21, 51, 32767],
            ["➀", "➁", "➈", "➉", "➀", "➀", "➀", "➆"]);
    }
}
