// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the pattern model of T10.01.03: <see cref="PatternFill"/> and the 54-token table of
/// <see cref="PresetPatternTokens"/>. The expected tokens are the <c>ST_PresetPatternVal</c> list of SR-FMT-020 typed out here,
/// in schema order, together with the member each one maps to.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-040")]
[Requirement("IR-FMT-004")]
[Requirement("SR-FMT-020")]
public sealed class PatternTokenTests
{
    private static readonly (string Token, string Member)[] s_expected =
    [
        ("pct5", "Percent5"), ("pct10", "Percent10"), ("pct20", "Percent20"), ("pct25", "Percent25"), ("pct30", "Percent30"),
        ("pct40", "Percent40"), ("pct50", "Percent50"), ("pct60", "Percent60"), ("pct70", "Percent70"), ("pct75", "Percent75"),
        ("pct80", "Percent80"), ("pct90", "Percent90"), ("horz", "Horizontal"), ("vert", "Vertical"),
        ("ltHorz", "LightHorizontal"), ("ltVert", "LightVertical"), ("dkHorz", "DarkHorizontal"), ("dkVert", "DarkVertical"),
        ("narHorz", "NarrowHorizontal"), ("narVert", "NarrowVertical"), ("dashHorz", "DashedHorizontal"),
        ("dashVert", "DashedVertical"), ("cross", "Cross"), ("dnDiag", "DownwardDiagonal"), ("upDiag", "UpwardDiagonal"),
        ("ltDnDiag", "LightDownwardDiagonal"), ("ltUpDiag", "LightUpwardDiagonal"), ("dkDnDiag", "DarkDownwardDiagonal"),
        ("dkUpDiag", "DarkUpwardDiagonal"), ("wdDnDiag", "WideDownwardDiagonal"), ("wdUpDiag", "WideUpwardDiagonal"),
        ("dashDnDiag", "DashedDownwardDiagonal"), ("dashUpDiag", "DashedUpwardDiagonal"), ("diagCross", "DiagonalCross"),
        ("smCheck", "SmallCheckerBoard"), ("lgCheck", "LargeCheckerBoard"), ("smGrid", "SmallGrid"), ("lgGrid", "LargeGrid"),
        ("dotGrid", "DottedGrid"), ("smConfetti", "SmallConfetti"), ("lgConfetti", "LargeConfetti"),
        ("horzBrick", "HorizontalBrick"), ("diagBrick", "DiagonalBrick"), ("solidDmnd", "SolidDiamond"),
        ("openDmnd", "OutlinedDiamond"), ("dotDmnd", "DottedDiamond"), ("plaid", "Plaid"), ("sphere", "Sphere"),
        ("weave", "Weave"), ("divot", "Divot"), ("shingle", "Shingle"), ("wave", "Wave"), ("trellis", "Trellis"),
        ("zigZag", "ZigZag"),
    ];

    [TestMethod]
    public void TokenTable_HasFiftyFourDistinctSchemaTokens()
    {
        Assert.AreEqual(54, s_expected.Length);
        Assert.AreEqual(54, PresetPatternTokens.Count);
        Assert.AreEqual(54, new HashSet<string>(Array.ConvertAll(s_expected, static e => e.Token), StringComparer.Ordinal).Count);
        Assert.AreEqual(54, (int)PresetPattern.Unknown);
        Assert.AreEqual(55, Enum.GetValues<PresetPattern>().Length);
    }

    [TestMethod]
    public void EveryMember_MapsToItsSchemaTokenAndBack_FromUtf16AndUtf8()
    {
        for (int i = 0; i < s_expected.Length; i++)
        {
            (string token, string member) = s_expected[i];
            var pattern = (PresetPattern)i;

            Assert.AreEqual(member, pattern.ToString(), token);
            Assert.AreEqual(token, PresetPatternTokens.GetToken(pattern), member);
            Assert.AreSame(PresetPatternTokens.GetToken(pattern), PresetPatternTokens.GetToken(pattern), member);
            Assert.AreEqual(pattern, PresetPatternTokens.GetPattern(token.AsSpan()), token);
            Assert.AreEqual(pattern, PresetPatternTokens.GetPattern(Encoding.UTF8.GetBytes(token)), token);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("PCT5")]
    [DataRow("Horz")]
    [DataRow("pct5 ")]
    [DataRow(" pct5")]
    [DataRow("pct")]
    [DataRow("pct15")]
    [DataRow("percent5")]
    [DataRow("zigzag")]
    [DataRow("unknownPatternTokenLongerThanSixteen")]
    [DataRow("h\u00F6rz")]
    public void TokensNotInTheSchema_MapToUnknown(string token)
    {
        Assert.AreEqual(PresetPattern.Unknown, PresetPatternTokens.GetPattern(token.AsSpan()));
        Assert.AreEqual(PresetPattern.Unknown, PresetPatternTokens.GetPattern(Encoding.UTF8.GetBytes(token)));
    }

    [TestMethod]
    public void UnknownAndUndefinedMembers_HaveNoToken()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetPatternTokens.GetToken(PresetPattern.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetPatternTokens.GetToken((PresetPattern)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetPatternTokens.GetToken((PresetPattern)1000));
    }

    [TestMethod]
    public void NonAsciiUtf8_MapsToUnknown()
    {
        byte[] bytes = [(byte)'h', 0xC3, 0xB6, (byte)'r', (byte)'z'];

        Assert.AreEqual(PresetPattern.Unknown, PresetPatternTokens.GetPattern(bytes));
    }

    // ---- PatternFill ----

    [TestMethod]
    public void PatternFill_HoldsPresetColorsAndRawTokenAsDeclared()
    {
        var fg = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
        var bg = ColorSpec.FromScheme(SchemeColor.Background1);

        var known = new PatternFill(PresetPattern.DarkDownwardDiagonal, fg, bg);
        var unknown = new PatternFill(PresetPattern.Unknown, null, null, "futurePattern");
        var absent = new PatternFill(null, null, bg);

        Assert.AreEqual(PresetPattern.DarkDownwardDiagonal, known.Pattern);
        Assert.AreEqual(fg, known.Foreground);
        Assert.AreEqual(bg, known.Background);
        Assert.IsNull(known.RawToken);

        Assert.AreEqual(PresetPattern.Unknown, unknown.Pattern);
        Assert.IsNull(unknown.Foreground);
        Assert.AreEqual("futurePattern", unknown.RawToken);

        Assert.IsNull(absent.Pattern);
        Assert.IsNull(absent.Foreground);
        Assert.AreEqual(bg, absent.Background);

        (PresetPattern? pattern, ColorSpec? foreground, ColorSpec? background, string? raw) = unknown;
        Assert.AreEqual(PresetPattern.Unknown, pattern);
        Assert.IsNull(foreground);
        Assert.IsNull(background);
        Assert.AreEqual("futurePattern", raw);
    }

    [TestMethod]
    public void PatternFill_HasValueEqualityOverAllFourMembers()
    {
        var fg = ColorSpec.FromSrgb(1, 2, 3);
        var bg = ColorSpec.FromSrgb(4, 5, 6);
        var a = new PatternFill(PresetPattern.Wave, fg, bg);
        var b = new PatternFill(PresetPattern.Wave, ColorSpec.FromHex("010203"), ColorSpec.FromHex("040506"));

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, a with { Pattern = PresetPattern.Weave });
        Assert.AreNotEqual(a, a with { Pattern = null });
        Assert.AreNotEqual(a, a with { Foreground = bg });
        Assert.AreNotEqual(a, a with { Foreground = null });
        Assert.AreNotEqual(a, a with { Background = null });
        Assert.AreNotEqual(a, a with { RawToken = "wave" });
        Assert.AreNotEqual<Fill>(a, Fill.None);
    }

    [TestMethod]
    public void FillPattern_BuildsAPatternFillAndRejectsBadArguments()
    {
        var fg = ColorSpec.FromSrgb(0, 0, 0);
        var bg = ColorSpec.FromSrgb(255, 255, 255);

        PatternFill fill = Fill.Pattern(PresetPattern.Percent50, fg, bg);

        Assert.AreEqual(new PatternFill(PresetPattern.Percent50, fg, bg), fill);
        Assert.IsNull(fill.RawToken);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Fill.Pattern(PresetPattern.Unknown, fg, bg));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Fill.Pattern((PresetPattern)(-1), fg, bg));
        Assert.ThrowsExactly<ArgumentNullException>(() => Fill.Pattern(PresetPattern.Plaid, null!, bg));
        Assert.ThrowsExactly<ArgumentNullException>(() => Fill.Pattern(PresetPattern.Plaid, fg, null!));
    }
}
