// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the text enumerations, their token tables and the value types and closed hierarchies of the text model
/// (T11.01.01, FR-TXT-006, FR-TXT-007, FR-TXT-008, IR-TXT-002, spec 11 sections 3.3, 4.1 and 5).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-006")]
[Requirement("FR-TXT-007")]
[Requirement("FR-TXT-008")]
[Requirement("IR-TXT-002")]
public sealed class TextValueTests
{
    // The schema tokens are written out here, independently of the tables under test, in the order of ECMA-376-1:2016.
    private static readonly string[] s_alignment = ["l", "ctr", "r", "just", "justLow", "dist", "thaiDist"];
    private static readonly string[] s_anchor = ["t", "ctr", "b", "just", "dist"];
    private static readonly string[] s_verticalText = ["horz", "vert", "vert270", "wordArtVert", "eaVert", "mongolianVert", "wordArtVertRtl"];
    private static readonly string[] s_verticalOverflow = ["overflow", "ellipsis", "clip"];
    private static readonly string[] s_horizontalOverflow = ["overflow", "clip"];
    private static readonly string[] s_wrapping = ["none", "square"];
    private static readonly string[] s_fontAlign = ["auto", "t", "ctr", "base", "b"];
    private static readonly string[] s_tabAlign = ["l", "ctr", "r", "dec"];
    private static readonly string[] s_strike = ["noStrike", "sngStrike", "dblStrike"];
    private static readonly string[] s_caps = ["none", "small", "all"];

    private static readonly string[] s_underline =
    [
        "none", "words", "sng", "dbl", "heavy", "dotted", "dottedHeavy", "dash", "dashHeavy", "dashLong", "dashLongHeavy",
        "dotDash", "dotDashHeavy", "dotDotDash", "dotDotDashHeavy", "wavy", "wavyHeavy", "wavyDbl",
    ];

    private static readonly string[] s_autoNumber =
    [
        "alphaLcParenBoth", "alphaUcParenBoth", "alphaLcParenR", "alphaUcParenR", "alphaLcPeriod", "alphaUcPeriod",
        "arabicParenBoth", "arabicParenR", "arabicPeriod", "arabicPlain",
        "romanLcParenBoth", "romanUcParenBoth", "romanLcParenR", "romanUcParenR", "romanLcPeriod", "romanUcPeriod",
        "circleNumDbPlain", "circleNumWdBlackPlain", "circleNumWdWhitePlain", "arabicDbPeriod", "arabicDbPlain",
        "ea1ChsPeriod", "ea1ChsPlain", "ea1ChtPeriod", "ea1ChtPlain", "ea1JpnChsDbPeriod", "ea1JpnKorPlain", "ea1JpnKorPeriod",
        "arabic1Minus", "arabic2Minus", "hebrew2Minus",
        "thaiAlphaPeriod", "thaiAlphaParenR", "thaiAlphaParenBoth", "thaiNumPeriod", "thaiNumParenR", "thaiNumParenBoth",
        "hindiAlphaPeriod", "hindiNumPeriod", "hindiNumParenR", "hindiAlpha1Period",
    ];

    private static readonly string[] s_warp =
    [
        "textNoShape", "textPlain", "textStop", "textTriangle", "textTriangleInverted", "textChevron", "textChevronInverted",
        "textRingInside", "textRingOutside", "textArchUp", "textArchDown", "textCircle", "textButton", "textArchUpPour",
        "textArchDownPour", "textCirclePour", "textButtonPour", "textCurveUp", "textCurveDown", "textCanUp", "textCanDown",
        "textWave1", "textWave2", "textDoubleWave1", "textWave4", "textInflate", "textDeflate", "textInflateBottom",
        "textDeflateBottom", "textInflateTop", "textDeflateTop", "textDeflateInflate", "textDeflateInflateDeflate",
        "textFadeRight", "textFadeLeft", "textFadeUp", "textFadeDown", "textSlantUp", "textSlantDown", "textCascadeUp",
        "textCascadeDown",
    ];

    // ---- Token tables ----

    /// <summary>Checks one table against the schema tokens: every member round-trips, Unknown is last, spelling is exact.</summary>
    private static void AssertTable<TEnum>(TextEnumTokens<TEnum> table, string[] schemaTokens, TEnum unknown)
        where TEnum : unmanaged, Enum
    {
        string name = typeof(TEnum).Name;
        TEnum[] members = Enum.GetValues<TEnum>();

        // One member per token plus Unknown, numbered from zero in schema order, Unknown last.
        Assert.AreEqual(schemaTokens.Length + 1, members.Length, name + " member count");
        Assert.AreEqual(schemaTokens.Length, table.Count, name + " table size");
        CollectionAssert.AreEqual(schemaTokens, table.Tokens.ToArray(), name + " tokens");
        Assert.AreEqual(schemaTokens.Length, schemaTokens.Distinct(StringComparer.Ordinal).Count(), name + " distinct tokens");
        Assert.AreEqual(unknown, members[^1], name + " Unknown is the last member");
        Assert.AreEqual(unknown, table.Unknown, name + " table Unknown");
        Assert.AreEqual("Unknown", unknown.ToString(), name);

        for (int i = 0; i < schemaTokens.Length; i++)
        {
            var member = (TEnum)(object)i;
            Assert.IsTrue(Enum.IsDefined(member), name + " member " + i);
            Assert.AreNotEqual(unknown, member, name);
            Assert.IsTrue(table.IsKnown(member), name + " IsKnown " + i);
            Assert.AreEqual(schemaTokens[i], table.ToToken(member), name + " ToToken " + i);
            Assert.AreEqual(member, table.Parse(schemaTokens[i]), name + " Parse " + schemaTokens[i]);
            Assert.AreEqual(member, table.Parse(schemaTokens[i].AsSpan()), name + " Parse span " + schemaTokens[i]);

            // Tokens are case-sensitive and exact: other spellings are Unknown.
            string upper = schemaTokens[i].ToUpperInvariant();
            if (!string.Equals(upper, schemaTokens[i], StringComparison.Ordinal))
            {
                Assert.AreEqual(unknown, table.Parse(upper), name + " upper-case " + upper);
            }

            Assert.AreEqual(unknown, table.Parse(schemaTokens[i] + " "), name + " trailing space");
            Assert.AreEqual(unknown, table.Parse(" " + schemaTokens[i]), name + " leading space");
        }

        Assert.AreEqual(unknown, table.Parse(string.Empty), name);
        Assert.AreEqual(unknown, table.Parse("noSuchToken"), name);
        Assert.IsFalse(table.IsKnown(unknown), name);
        Assert.IsFalse(table.IsKnown((TEnum)(object)(schemaTokens.Length + 1)), name);
        Assert.IsFalse(table.IsKnown((TEnum)(object)(-1)), name);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.ToToken(unknown), name);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => table.ToToken((TEnum)(object)(schemaTokens.Length + 1)), name);
        Assert.ThrowsExactly<ArgumentNullException>(() => table.Parse((string)null!), name);
    }

    [TestMethod]
    public void TextAlignment_HasSevenMembersAndTheSchemaTokens()
    {
        AssertTable(TextTokens.Alignment, s_alignment, TextAlignment.Unknown);
        Assert.AreEqual(7, TextTokens.Alignment.Count);
        Assert.AreEqual(TextAlignment.ThaiDistributed, TextTokens.Alignment.Parse("thaiDist"));
        Assert.AreEqual(TextAlignment.JustifyLow, TextTokens.Alignment.Parse("justLow"));
    }

    [TestMethod]
    public void TextAnchor_MapsAllFiveTokens()
    {
        AssertTable(TextTokens.Anchor, s_anchor, TextAnchor.Unknown);
        Assert.AreEqual(TextAnchor.Justified, TextTokens.Anchor.Parse("just"));
        Assert.AreEqual(TextAnchor.Distributed, TextTokens.Anchor.Parse("dist"));
    }

    [TestMethod]
    public void VerticalTextKind_HasSevenMembersAndTheSchemaTokens()
    {
        AssertTable(TextTokens.VerticalText, s_verticalText, VerticalTextKind.Unknown);
        Assert.AreEqual(7, TextTokens.VerticalText.Count);
        Assert.AreEqual(VerticalTextKind.WordArtVerticalRtl, TextTokens.VerticalText.Parse("wordArtVertRtl"));
        Assert.AreEqual(VerticalTextKind.Vertical270, TextTokens.VerticalText.Parse("vert270"));
    }

    [TestMethod]
    public void OverflowAndWrappingEnumerations_MapTheirTokens()
    {
        AssertTable(TextTokens.VerticalOverflow, s_verticalOverflow, TextVerticalOverflow.Unknown);
        AssertTable(TextTokens.HorizontalOverflow, s_horizontalOverflow, TextHorizontalOverflow.Unknown);
        AssertTable(TextTokens.Wrapping, s_wrapping, TextWrapping.Unknown);
        Assert.AreEqual(TextVerticalOverflow.Ellipsis, TextTokens.VerticalOverflow.Parse("ellipsis"));
        Assert.AreEqual(TextHorizontalOverflow.Unknown, TextTokens.HorizontalOverflow.Parse("ellipsis"));
        Assert.AreEqual(TextWrapping.Square, TextTokens.Wrapping.Parse("square"));
    }

    [TestMethod]
    public void FontAlignmentAndTabAlignment_MapTheirTokens()
    {
        AssertTable(TextTokens.FontAlign, s_fontAlign, FontAlignment.Unknown);
        AssertTable(TextTokens.TabAlign, s_tabAlign, TabAlignment.Unknown);
        Assert.AreEqual(FontAlignment.Baseline, TextTokens.FontAlign.Parse("base"));
        Assert.AreEqual(TabAlignment.Decimal, TextTokens.TabAlign.Parse("dec"));
    }

    [TestMethod]
    public void TextUnderline_HasEighteenMembersAndTheSchemaTokens()
    {
        AssertTable(TextTokens.Underline, s_underline, TextUnderline.Unknown);
        Assert.AreEqual(18, TextTokens.Underline.Count);
        Assert.AreEqual(TextUnderline.Single, TextTokens.Underline.Parse("sng"));
        Assert.AreEqual(TextUnderline.Double, TextTokens.Underline.Parse("dbl"));
        Assert.AreEqual(TextUnderline.WavyDouble, TextTokens.Underline.Parse("wavyDbl"));
        Assert.AreEqual(TextUnderline.DotDotDashHeavy, TextTokens.Underline.Parse("dotDotDashHeavy"));
    }

    [TestMethod]
    public void TextStrikeAndTextCaps_MapTheirTokens()
    {
        AssertTable(TextTokens.Strike, s_strike, TextStrike.Unknown);
        AssertTable(TextTokens.Caps, s_caps, TextCaps.Unknown);
        Assert.AreEqual(TextStrike.None, TextTokens.Strike.Parse("noStrike"));
        Assert.AreEqual(TextStrike.Double, TextTokens.Strike.Parse("dblStrike"));
        Assert.AreEqual(TextCaps.Small, TextTokens.Caps.Parse("small"));

        // The strike tokens are not the caps tokens: "none" is not a strike token.
        Assert.AreEqual(TextStrike.Unknown, TextTokens.Strike.Parse("none"));
    }

    [TestMethod]
    public void AutoNumberScheme_HasFortyOneMembersAndTheSchemaTokens()
    {
        AssertTable(TextTokens.AutoNumber, s_autoNumber, AutoNumberScheme.Unknown);
        Assert.AreEqual(41, TextTokens.AutoNumber.Count);
        Assert.AreEqual(41, (int)AutoNumberScheme.Unknown);

        // Each member name is its token with an upper-case first letter.
        for (int i = 0; i < s_autoNumber.Length; i++)
        {
            string expectedName = char.ToUpperInvariant(s_autoNumber[i][0]) + s_autoNumber[i][1..];
            Assert.AreEqual(expectedName, ((AutoNumberScheme)i).ToString(), "member " + i);
        }
    }

    [TestMethod]
    public void TextWarpPreset_HasFortyOneMembersAndTheSchemaTokens()
    {
        AssertTable(TextTokens.WarpPreset, s_warp, TextWarpPreset.Unknown);
        Assert.AreEqual(41, TextTokens.WarpPreset.Count);
        Assert.AreEqual(TextWarpPreset.NoShape, TextTokens.WarpPreset.Parse("textNoShape"));
        Assert.AreEqual(TextWarpPreset.CascadeDown, TextTokens.WarpPreset.Parse("textCascadeDown"));

        // Each member name is its token without the "text" prefix.
        for (int i = 0; i < s_warp.Length; i++)
        {
            Assert.AreEqual(s_warp[i]["text".Length..], ((TextWarpPreset)i).ToString(), "member " + i);
        }
    }

    [TestMethod]
    public void UnknownToken_IsNotAnyMember_AndKeepsNothingInTheEnumeration()
    {
        // An enumeration cannot hold the raw token: the value is Unknown and the owner keeps the spelling (SR-TXT-167).
        Assert.AreEqual(TextAlignment.Unknown, TextTokens.Alignment.Parse("distributed"));
        Assert.AreEqual(AutoNumberScheme.Unknown, TextTokens.AutoNumber.Parse("arabicperiod"));
        Assert.AreEqual(TextWarpPreset.Unknown, TextTokens.WarpPreset.Parse("NoShape"));
        Assert.AreEqual(TextUnderline.Unknown, TextTokens.Underline.Parse("single"));
    }

    [TestMethod]
    public void TokenTable_RejectsAnUnknownMemberThatIsNotTheNextValue()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new TextEnumTokens<TextCaps>(["none", "small"], TextCaps.Unknown));
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextEnumTokens<TextCaps>(null!, TextCaps.Unknown));
    }

    // ---- Theme font references and TextFont ----

    [TestMethod]
    [Requirement("FR-TXT-085")]
    [DataRow("+mj-lt", ThemeFontRef.MajorLatin)]
    [DataRow("+mn-lt", ThemeFontRef.MinorLatin)]
    [DataRow("+mj-ea", ThemeFontRef.MajorEastAsian)]
    [DataRow("+mn-ea", ThemeFontRef.MinorEastAsian)]
    [DataRow("+mj-cs", ThemeFontRef.MajorComplexScript)]
    [DataRow("+mn-cs", ThemeFontRef.MinorComplexScript)]
    public void TextFont_SixThemeTypefaces_AreRecognized(string typeface, ThemeFontRef expected)
    {
        var font = new TextFont(typeface);

        Assert.AreEqual(expected, font.ThemeReference);
        Assert.AreEqual(typeface, font.Typeface);
        Assert.AreEqual(font, TextFont.FromTheme(expected));
        Assert.AreEqual(typeface, TextFont.FromTheme(expected).Typeface);
    }

    [TestMethod]
    [Requirement("FR-TXT-085")]
    [DataRow("Calibri")]
    [DataRow("")]
    [DataRow("+mj-LT")]
    [DataRow("+MJ-lt")]
    [DataRow("+mj-xx")]
    [DataRow("+mj-l")]
    [DataRow("+mj-lt ")]
    [DataRow(" +mj-lt")]
    [DataRow("mj-lt")]
    [DataRow("+mn-ltx")]
    [DataRow("+mj")]
    public void TextFont_OtherTypefaces_AreNotThemeReferences(string typeface)
    {
        Assert.IsNull(new TextFont(typeface).ThemeReference);
    }

    [TestMethod]
    public void TextFont_ThemeReferenceEnum_HasTheSixMembers()
    {
        Assert.AreEqual(6, Enum.GetValues<ThemeFontRef>().Length);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextFont.FromTheme((ThemeFontRef)6));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextFont.FromTheme((ThemeFontRef)(-1)));
    }

    [TestMethod]
    public void TextFont_KeepsPanosePitchFamilyAndCharset()
    {
        var font = new TextFont("Arial", "020B0604020202020204", 34, 134);

        Assert.AreEqual("Arial", font.Typeface);
        Assert.AreEqual("020B0604020202020204", font.Panose);
        Assert.AreEqual((byte)34, font.PitchFamily);
        Assert.AreEqual((byte)134, font.Charset);

        (string typeface, string? panose, byte? pitch, byte? charset) = font;
        Assert.AreEqual("Arial", typeface);
        Assert.AreEqual("020B0604020202020204", panose);
        Assert.AreEqual((byte)34, pitch);
        Assert.AreEqual((byte)134, charset);

        var plain = new TextFont("Arial");
        Assert.IsNull(plain.Panose);
        Assert.IsNull(plain.PitchFamily);
        Assert.IsNull(plain.Charset);
    }

    [TestMethod]
    public void TextFont_Validation_RejectsNullTypefaceAndBadPanose()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextFont(null!));
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new TextFont("A", "0123"));
        Assert.AreEqual("panose", exception.ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new TextFont("A", "02GB0604020202020204"));
        Assert.ThrowsExactly<ArgumentException>(() => new TextFont("A", "020B06040202020202040"));
        Assert.IsNotNull(new TextFont("A", "abcdefABCDEF01234567").Panose);

        var font = new TextFont("A");
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = font with { Typeface = null! });
        Assert.ThrowsExactly<ArgumentException>(() => _ = font with { Panose = "zz" });
    }

    [TestMethod]
    public void TextFont_HasValueEquality()
    {
        Assert.AreEqual(new TextFont("Arial", "020B0604020202020204", 34, 0), new TextFont("Arial", "020B0604020202020204", 34, 0));
        Assert.AreNotEqual(new TextFont("Arial"), new TextFont("Arial", charset: 0));
        Assert.AreNotEqual(new TextFont("Arial"), new TextFont("arial"));
        Assert.AreEqual(new TextFont("Arial").GetHashCode(), new TextFont("Arial").GetHashCode());
        Assert.AreEqual(new TextFont("Arial") with { Charset = 1 }, new TextFont("Arial", charset: 1));
    }

    // ---- TabStop ----

    [TestMethod]
    public void TabStop_KeepsPositionInEmuAndAlignment()
    {
        var tab = new TabStop(new Length(914_400), TabAlignment.Decimal);

        Assert.AreEqual(914_400L, tab.Position.Emu);
        Assert.AreEqual(TabAlignment.Decimal, tab.Alignment);
        Assert.IsNull(tab.RawToken);
        Assert.AreEqual(tab, new TabStop(new Length(914_400), TabAlignment.Decimal));
        Assert.AreNotEqual(tab, new TabStop(new Length(914_400), TabAlignment.Left));
        Assert.AreEqual(new TabStop(Length.Zero, TabAlignment.Left), default);
    }

    [TestMethod]
    public void TabStop_PositionBeyondCoordinate32_Throws()
    {
        Assert.AreEqual(int.MaxValue, new TabStop(new Length(int.MaxValue), TabAlignment.Left).Position.Emu);
        Assert.AreEqual(int.MinValue, new TabStop(new Length(int.MinValue), TabAlignment.Left).Position.Emu);
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TabStop(new Length(int.MaxValue + 1L), TabAlignment.Left));
        Assert.AreEqual("position", exception.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TabStop(new Length(int.MinValue - 1L), TabAlignment.Left));
    }

    [TestMethod]
    public void TabStop_UnknownAlignment_KeepsItsRawToken()
    {
        var tab = new TabStop(new Length(100), TabAlignment.Unknown, "bar");

        Assert.AreEqual(TabAlignment.Unknown, tab.Alignment);
        Assert.AreEqual("bar", tab.RawToken);
        Assert.AreNotEqual(tab, new TabStop(new Length(100), TabAlignment.Unknown, "other"));
        Assert.AreEqual("rawToken", Assert.ThrowsExactly<ArgumentException>(() => new TabStop(Length.Zero, TabAlignment.Unknown)).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new TabStop(Length.Zero, TabAlignment.Unknown, string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => new TabStop(Length.Zero, TabAlignment.Left, "l"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TabStop(Length.Zero, (TabAlignment)9));
    }

    // ---- TextSpacing ----

    [TestMethod]
    [Requirement("FR-TXT-044")]
    public void TextSpacing_Percent_KeepsTheDeclaredForm()
    {
        var spacing = TextSpacing.FromPercent(Ratio.FromPercent(90));

        Assert.AreEqual(TextSpacingUnit.Percent, spacing.Unit);
        Assert.AreEqual(90_000, spacing.Percent.Units);
        Assert.AreEqual(Length.Zero, spacing.Points);
        Assert.AreNotEqual(TextSpacing.FromPoints(Length.Zero), TextSpacing.FromPercent(Ratio.Zero), "0 % and 0 pt are different declared forms");
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(90_000)), spacing);
        Assert.AreEqual(TextSpacingUnit.Percent, default(TextSpacing).Unit);
    }

    [TestMethod]
    [Requirement("FR-TXT-044")]
    public void TextSpacing_Percent_AcceptsZeroTo13200Percent()
    {
        Assert.AreEqual(0, TextSpacing.FromPercent(Ratio.Zero).Percent.Units);
        Assert.AreEqual(13_200_000, TextSpacing.FromPercent(new Ratio(13_200_000)).Percent.Units);
        Assert.AreEqual(100_000, TextSpacing.FromPercent(Ratio.One).Percent.Units);

        ArgumentOutOfRangeException above = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextSpacing.FromPercent(new Ratio(13_200_001)));
        Assert.AreEqual("percent", above.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextSpacing.FromPercent(new Ratio(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextSpacing.FromPercent(new Ratio(int.MaxValue)));
    }

    [TestMethod]
    [Requirement("FR-TXT-044")]
    public void TextSpacing_Points_AcceptsZeroTo1584Points()
    {
        var spacing = TextSpacing.FromPoints(Length.FromPoints(12));

        Assert.AreEqual(TextSpacingUnit.Points, spacing.Unit);
        Assert.AreEqual(12 * Length.EmuPerPoint, spacing.Points.Emu);
        Assert.AreEqual(0, spacing.Percent.Units);
        Assert.AreEqual(0L, TextSpacing.FromPoints(Length.Zero).Points.Emu);
        Assert.AreEqual(1584 * Length.EmuPerPoint, TextSpacing.FromPoints(Length.FromPoints(1584)).Points.Emu);

        ArgumentOutOfRangeException above = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextSpacing.FromPoints(Length.FromCentipoints(158_401)));
        Assert.AreEqual("points", above.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextSpacing.FromPoints(Length.FromCentipoints(-1)));
    }

    [TestMethod]
    [Requirement("FR-TXT-007")]
    public void TextSpacing_Points_RoundToHundredthsOfAPointHalfAwayFromZero()
    {
        // 127 EMU is 1/100 pt. 63 EMU is below half of it, 64 EMU above.
        Assert.AreEqual(0L, TextSpacing.FromPoints(new Length(63)).Points.Emu);
        Assert.AreEqual(127L, TextSpacing.FromPoints(new Length(64)).Points.Emu);
        Assert.AreEqual(127L * 1000, TextSpacing.FromPoints(new Length((127L * 1000) + 40)).Points.Emu);
        Assert.AreEqual(127L * 1001, TextSpacing.FromPoints(new Length((127L * 1000) + 70)).Points.Emu);

        // A value that rounds into the range is accepted, one that rounds out of it is not.
        Assert.AreEqual(158_400L * 127, TextSpacing.FromPoints(new Length((158_400L * 127) + 63)).Points.Emu);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextSpacing.FromPoints(new Length((158_400L * 127) + 64)));
        Assert.AreEqual(0L, TextSpacing.FromPoints(new Length(-63)).Points.Emu);
    }

    // ---- Bullets ----

    [TestMethod]
    [Requirement("FR-TXT-062")]
    public void AutoNumber_StartAt_AcceptsOneTo32767()
    {
        Assert.AreEqual(1, new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod).StartAt);
        Assert.AreEqual(1, new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1).StartAt);
        Assert.AreEqual(32_767, new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 32_767).StartAt);

        ArgumentOutOfRangeException zero = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 0));
        Assert.AreEqual("startAt", zero.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 32_768));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, -5));

        var bullet = new Bullet.AutoNumber(AutoNumberScheme.AlphaLcPeriod, 3);
        Assert.AreEqual(7, (bullet with { StartAt = 7 }).StartAt);
        Assert.AreEqual("StartAt", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = bullet with { StartAt = 0 }).ParamName);
    }

    [TestMethod]
    [Requirement("FR-TXT-062")]
    public void AutoNumber_AcceptsEveryScheme()
    {
        for (int i = 0; i < 41; i++)
        {
            var scheme = (AutoNumberScheme)i;
            var bullet = new Bullet.AutoNumber(scheme);
            Assert.AreEqual(scheme, bullet.Scheme);
            Assert.IsNull(bullet.RawToken);
        }
    }

    [TestMethod]
    [Requirement("FR-TXT-070")]
    public void AutoNumber_UnknownScheme_KeepsItsRawToken()
    {
        var bullet = new Bullet.AutoNumber(AutoNumberScheme.Unknown, 4, "futureScheme");

        Assert.AreEqual(AutoNumberScheme.Unknown, bullet.Scheme);
        Assert.AreEqual("futureScheme", bullet.RawToken);
        Assert.AreEqual(4, bullet.StartAt);
        Assert.AreEqual(bullet, new Bullet.AutoNumber(AutoNumberScheme.Unknown, 4, "futureScheme"));
        Assert.AreNotEqual(bullet, new Bullet.AutoNumber(AutoNumberScheme.Unknown, 4, "otherScheme"));
        Assert.AreEqual("rawToken", Assert.ThrowsExactly<ArgumentException>(() => new Bullet.AutoNumber(AutoNumberScheme.Unknown)).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1, "arabicPeriod"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Bullet.AutoNumber((AutoNumberScheme)99));
    }

    [TestMethod]
    [Requirement("FR-TXT-061")]
    public void BulletCharacter_KeepsAnyNonEmptyText()
    {
        Assert.AreEqual("•", new Bullet.Character("•").Char);
        Assert.AreEqual("\U0001F600", new Bullet.Character("\U0001F600").Char);
        Assert.AreEqual("ab", new Bullet.Character("ab").Char);
        Assert.AreEqual(" ", new Bullet.Character(" ").Char);
        Assert.AreEqual(new Bullet.Character("-"), new Bullet.Character("-"));

        new Bullet.Character("x").Deconstruct(out string value);
        Assert.AreEqual("x", value);
    }

    [TestMethod]
    [Requirement("FR-TXT-061")]
    public void BulletCharacter_Validation_RejectsEmptyAndInvalidXmlText()
    {
        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Character(string.Empty)).ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => new Bullet.Character(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Character("\u0000"));
        Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Character("￾"));
        Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Character("\uD800"));
        Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Character("\uDC00"));
        Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Character("a\uD800b"));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new Bullet.Character("-") with { Char = string.Empty });
    }

    [TestMethod]
    [Requirement("FR-TXT-064")]
    public void BulletSizePercent_AcceptsTwentyFiveToFourHundredPercent()
    {
        Assert.AreEqual(25_000, new BulletSize.Percent(Ratio.FromPercent(25)).Value.Units);
        Assert.AreEqual(400_000, new BulletSize.Percent(Ratio.FromPercent(400)).Value.Units);
        Assert.AreEqual(100_000, new BulletSize.Percent(Ratio.One).Value.Units);

        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Percent(new Ratio(24_999))).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Percent(new Ratio(400_001)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Percent(Ratio.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Percent(new Ratio(-100_000)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new BulletSize.Percent(Ratio.One) with { Value = new Ratio(1) });
    }

    [TestMethod]
    [Requirement("FR-TXT-064")]
    public void BulletSizePoints_AcceptsOneToFourThousandPoints()
    {
        Assert.AreEqual(Length.FromPoints(1), new BulletSize.Points(Length.FromPoints(1)).Value);
        Assert.AreEqual(Length.FromPoints(4000), new BulletSize.Points(Length.FromPoints(4000)).Value);
        Assert.AreEqual(Length.FromCentipoints(1250), new BulletSize.Points(Length.FromCentipoints(1250)).Value);

        Assert.AreEqual("value", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Points(Length.FromCentipoints(99))).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Points(Length.FromCentipoints(400_001)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Points(Length.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BulletSize.Points(Length.FromPoints(-10)));

        // Whole 1/100 pt, half away from zero.
        Assert.AreEqual(100L * 127, new BulletSize.Points(new Length((100L * 127) + 63)).Value.Emu);
        Assert.AreEqual(101L * 127, new BulletSize.Points(new Length((100L * 127) + 64)).Value.Emu);
    }

    [TestMethod]
    public void BulletColorAndTypeface_ExplicitChoices_RequireTheirValue()
    {
        var red = ColorSpec.FromSrgb(255, 0, 0);
        var font = new TextFont("Wingdings", charset: 2);

        Assert.AreSame(red, new BulletColor.Explicit(red).Color);
        Assert.AreSame(font, new BulletTypeface.Explicit(font).Font);
        Assert.AreEqual("color", Assert.ThrowsExactly<ArgumentNullException>(() => new BulletColor.Explicit(null!)).ParamName);
        Assert.AreEqual("font", Assert.ThrowsExactly<ArgumentNullException>(() => new BulletTypeface.Explicit(null!)).ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new BulletColor.Explicit(red) with { Color = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new BulletTypeface.Explicit(font) with { Font = null! });

        Assert.AreEqual(new BulletColor.FollowText(), new BulletColor.FollowText());
        Assert.AreEqual(new BulletSize.FollowText(), new BulletSize.FollowText());
        Assert.AreEqual(new BulletTypeface.FollowText(), new BulletTypeface.FollowText());
        Assert.AreEqual(new BulletTypeface.Explicit(new TextFont("Wingdings", charset: 2)), new BulletTypeface.Explicit(font));
        Assert.AreEqual(new BulletColor.Explicit(ColorSpec.FromSrgb(255, 0, 0)), new BulletColor.Explicit(red));
        Assert.AreNotEqual<BulletColor>(new BulletColor.FollowText(), new BulletColor.Explicit(red));
    }

    // ---- Autofit ----

    [TestMethod]
    [Requirement("FR-TXT-025")]
    [Requirement("FR-TXT-026")]
    public void AutofitNormal_KeepsDeclaredValuesExactly()
    {
        var declared = new Autofit.Normal(Ratio.FromPercent(92.5), Ratio.FromPercent(20));
        Assert.AreEqual(92_500, declared.FontScale!.Value.Units);
        Assert.AreEqual(20_000, declared.LineSpacingReduction!.Value.Units);

        var empty = new Autofit.Normal();
        Assert.IsNull(empty.FontScale);
        Assert.IsNull(empty.LineSpacingReduction);
        Assert.AreNotEqual(empty, new Autofit.Normal(Ratio.One), "a declared 100 % differs from not declared");
        Assert.AreEqual(new Autofit.Normal(Ratio.One, Ratio.Zero), new Autofit.Normal(Ratio.One, Ratio.Zero));
    }

    [TestMethod]
    [Requirement("FR-TXT-026")]
    public void AutofitNormal_Ranges_AreEnforced()
    {
        Assert.AreEqual(1_000, new Autofit.Normal(new Ratio(1_000)).FontScale!.Value.Units);
        Assert.AreEqual(100_000, new Autofit.Normal(new Ratio(100_000)).FontScale!.Value.Units);
        Assert.AreEqual(0, new Autofit.Normal(null, Ratio.Zero).LineSpacingReduction!.Value.Units);
        Assert.AreEqual(13_200_000, new Autofit.Normal(null, new Ratio(13_200_000)).LineSpacingReduction!.Value.Units);

        Assert.AreEqual("fontScale", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Autofit.Normal(new Ratio(999))).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Autofit.Normal(new Ratio(100_001)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Autofit.Normal(Ratio.Zero));
        Assert.AreEqual("lineSpacingReduction", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Autofit.Normal(null, new Ratio(-1))).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Autofit.Normal(null, new Ratio(13_200_001)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new Autofit.Normal() with { FontScale = new Ratio(0) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new Autofit.Normal() with { LineSpacingReduction = new Ratio(-1) });
    }

    // ---- FieldType ----

    [TestMethod]
    [Requirement("FR-TXT-161")]
    public void FieldType_WellKnownValues_HaveTheirTokensAndKinds()
    {
        Assert.AreEqual("slidenum", FieldType.SlideNumber.Token);
        Assert.AreEqual(FieldKind.SlideNumber, FieldType.SlideNumber.Kind);
        Assert.AreEqual("datetime", FieldType.DateTime.Token);
        Assert.AreEqual(FieldKind.DateTime, FieldType.DateTime.Kind);
        Assert.AreEqual(0, FieldType.DateTime.DateTimeFormatNumber);
        Assert.AreEqual("datetimeFigureOut", FieldType.DateTimeFigureOut.Token);
        Assert.AreEqual(FieldKind.DateTime, FieldType.DateTimeFigureOut.Kind);
        Assert.IsNull(FieldType.DateTimeFigureOut.DateTimeFormatNumber);
        Assert.AreEqual("header", FieldType.Header.Token);
        Assert.AreEqual(FieldKind.Header, FieldType.Header.Kind);
        Assert.AreEqual("footer", FieldType.Footer.Token);
        Assert.AreEqual(FieldKind.Footer, FieldType.Footer.Kind);
        Assert.IsNull(FieldType.SlideNumber.DateTimeFormatNumber);
    }

    [TestMethod]
    [Requirement("FR-TXT-161")]
    public void FieldType_DateTimeFormats_OneToThirteen()
    {
        for (int n = 1; n <= 13; n++)
        {
            var type = FieldType.DateTimeFormat(n);
            Assert.AreEqual("datetime" + n.ToString(CultureInfo.InvariantCulture), type.Token);
            Assert.AreEqual(FieldKind.DateTime, type.Kind);
            Assert.AreEqual(n, type.DateTimeFormatNumber);
            Assert.AreEqual(type, new FieldType(type.Token));
        }

        Assert.AreEqual("n", Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FieldType.DateTimeFormat(0)).ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FieldType.DateTimeFormat(14));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FieldType.DateTimeFormat(-1));
        Assert.AreEqual(FieldType.DateTime, new FieldType("datetime"));
    }

    [TestMethod]
    [Requirement("FR-TXT-161")]
    [Requirement("FR-TXT-167")]
    [DataRow("datetime0")]
    [DataRow("datetime14")]
    [DataRow("datetime01")]
    [DataRow("datetime+1")]
    [DataRow("datetime1 ")]
    [DataRow("datetime100")]
    [DataRow("datetimeX")]
    [DataRow("DATETIME")]
    [DataRow("SlideNum")]
    [DataRow("Header")]
    [DataRow("slidenum ")]
    [DataRow("page")]
    [DataRow("")]
    public void FieldType_OtherTokens_AreUnknownAndKeptAsRead(string token)
    {
        var type = new FieldType(token);

        Assert.AreEqual(FieldKind.Unknown, type.Kind);
        Assert.AreEqual(token, type.Token);
        Assert.IsNull(type.DateTimeFormatNumber);
    }

    [TestMethod]
    public void FieldType_Default_IsTheFieldWithoutAType()
    {
        FieldType type = default;

        Assert.AreEqual(string.Empty, type.Token);
        Assert.AreEqual(FieldKind.Unknown, type.Kind);
        Assert.AreEqual(new FieldType(string.Empty), type);
        Assert.AreEqual(type.GetHashCode(), new FieldType(string.Empty).GetHashCode());
        Assert.AreNotEqual(new FieldType("x"), type);
        Assert.AreEqual(new FieldType("custom"), new FieldType("custom"));
        Assert.AreNotEqual(new FieldType("custom"), new FieldType("Custom"));
    }

    [TestMethod]
    public void FieldType_Validation_RejectsNullAndInvalidXmlText()
    {
        Assert.AreEqual("token", Assert.ThrowsExactly<ArgumentNullException>(() => new FieldType(null!)).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new FieldType("a\u0001b"));
        Assert.ThrowsExactly<ArgumentException>(() => new FieldType("a\uD800"));
    }

    [TestMethod]
    public void FieldKind_HasTheFiveKinds()
    {
        FieldKind[] expected = [FieldKind.Unknown, FieldKind.SlideNumber, FieldKind.DateTime, FieldKind.Header, FieldKind.Footer];
        CollectionAssert.AreEqual(expected, Enum.GetValues<FieldKind>());
    }

    // ---- Closed hierarchies (IR-TXT-002) ----

    private static void AssertClosed(Type root, params Type[] expected)
    {
        Assert.IsTrue(root.IsAbstract, root.Name);
        Assert.IsTrue(root.IsPublic, root.Name);

        // The only constructor of the base that another assembly could reach is the protected copy constructor that the
        // compiler writes for every record, and the one without a parameter is not reachable, so a record that derives from the
        // base cannot be declared outside the assembly.
        foreach (ConstructorInfo constructor in root.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            ParameterInfo[] parameters = constructor.GetParameters();
            bool isCopy = parameters.Length == 1 && parameters[0].ParameterType == root;
            Assert.IsFalse(constructor.IsPublic, root.Name + " public constructor");
            if (!isCopy)
            {
                Assert.IsFalse(constructor.IsFamily || constructor.IsFamilyOrAssembly, root.Name + " constructor reachable outside the assembly");
            }
        }

        Type[] actual = [.. typeof(Bullet).Assembly.GetTypes().Where(t => t.IsSubclassOf(root))];
        CollectionAssert.AreEquivalent(expected, actual, root.Name + " subclasses");
        foreach (Type type in actual)
        {
            Assert.IsTrue(type.IsSealed, type.FullName);
            Assert.IsTrue(type.IsNestedPublic, type.FullName);
            Assert.AreSame(root, type.DeclaringType, type.FullName);
            Assert.AreSame(root, type.BaseType, type.FullName);
        }
    }

    [TestMethod]
    public void BulletHierarchy_IsClosedOverNoneCharacterAutoNumberAndPicture()
    {
        AssertClosed(typeof(Bullet), typeof(Bullet.None), typeof(Bullet.Character), typeof(Bullet.AutoNumber), typeof(Bullet.Picture));
    }

    [TestMethod]
    public void BulletGroupHierarchies_AreClosed()
    {
        AssertClosed(typeof(BulletColor), typeof(BulletColor.FollowText), typeof(BulletColor.Explicit));
        AssertClosed(typeof(BulletSize), typeof(BulletSize.FollowText), typeof(BulletSize.Percent), typeof(BulletSize.Points));
        AssertClosed(typeof(BulletTypeface), typeof(BulletTypeface.FollowText), typeof(BulletTypeface.Explicit));
    }

    [TestMethod]
    public void UnderlineAndAutofitHierarchies_AreClosed()
    {
        AssertClosed(typeof(UnderlineLine), typeof(UnderlineLine.FollowText), typeof(UnderlineLine.Explicit));
        AssertClosed(typeof(UnderlineFill), typeof(UnderlineFill.FollowText), typeof(UnderlineFill.Explicit));
        AssertClosed(typeof(Autofit), typeof(Autofit.None), typeof(Autofit.Normal), typeof(Autofit.Shape));
    }

    // Switch expressions over each hierarchy that name every case. C# 14 cannot prove such a switch exhaustive, so the
    // discard arm throws; the reflection tests above fail when a case is added, and these switches then need the new arm.
    private static string Describe(Bullet bullet)
    {
        return bullet switch
        {
            Bullet.None => "none",
            Bullet.Character c => "char:" + c.Char,
            Bullet.AutoNumber a => "auto:" + a.StartAt.ToString(CultureInfo.InvariantCulture),
            Bullet.Picture => "picture",
            _ => throw new InvalidOperationException("Unhandled bullet " + bullet.GetType().Name),
        };
    }

    private static string Describe(BulletColor color)
    {
        return color switch
        {
            BulletColor.FollowText => "follow",
            BulletColor.Explicit e => "color:" + e.Color.Kind,
            _ => throw new InvalidOperationException("Unhandled bullet colour " + color.GetType().Name),
        };
    }

    private static string Describe(BulletSize size)
    {
        return size switch
        {
            BulletSize.FollowText => "follow",
            BulletSize.Percent p => "pct:" + p.Value.Units.ToString(CultureInfo.InvariantCulture),
            BulletSize.Points p => "pts:" + p.Value.Emu.ToString(CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException("Unhandled bullet size " + size.GetType().Name),
        };
    }

    private static string Describe(BulletTypeface face)
    {
        return face switch
        {
            BulletTypeface.FollowText => "follow",
            BulletTypeface.Explicit e => "font:" + e.Font.Typeface,
            _ => throw new InvalidOperationException("Unhandled bullet typeface " + face.GetType().Name),
        };
    }

    private static string Describe(UnderlineLine line)
    {
        return line switch
        {
            UnderlineLine.FollowText => "follow",
            _ => throw new InvalidOperationException("Unhandled underline line " + line.GetType().Name),
        };
    }

    private static string Describe(UnderlineFill fill)
    {
        return fill switch
        {
            UnderlineFill.FollowText => "follow",
            _ => throw new InvalidOperationException("Unhandled underline fill " + fill.GetType().Name),
        };
    }

    private static string Describe(Autofit autofit)
    {
        return autofit switch
        {
            Autofit.None => "none",
            Autofit.Normal n => "normal:" + (n.FontScale?.Units ?? 0).ToString(CultureInfo.InvariantCulture),
            Autofit.Shape => "shape",
            _ => throw new InvalidOperationException("Unhandled autofit " + autofit.GetType().Name),
        };
    }

    [TestMethod]
    public void SwitchExpressions_OverTheClosedHierarchies_CoverEveryCase()
    {
        Assert.AreEqual("none", Describe(new Bullet.None()));
        Assert.AreEqual("char:*", Describe(new Bullet.Character("*")));
        Assert.AreEqual("auto:5", Describe(new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 5)));
        Assert.AreEqual("follow", Describe(new BulletColor.FollowText()));
        Assert.AreEqual("color:Srgb", Describe(new BulletColor.Explicit(ColorSpec.FromSrgb(1, 2, 3))));
        Assert.AreEqual("follow", Describe(new BulletSize.FollowText()));
        Assert.AreEqual("pct:100000", Describe(new BulletSize.Percent(Ratio.One)));
        Assert.AreEqual("pts:127000", Describe(new BulletSize.Points(Length.FromPoints(10))));
        Assert.AreEqual("follow", Describe(new BulletTypeface.FollowText()));
        Assert.AreEqual("font:Arial", Describe(new BulletTypeface.Explicit(new TextFont("Arial"))));
        Assert.AreEqual("follow", Describe(new UnderlineLine.FollowText()));
        Assert.AreEqual("follow", Describe(new UnderlineFill.FollowText()));
        Assert.AreEqual("none", Describe(new Autofit.None()));
        Assert.AreEqual("normal:90000", Describe(new Autofit.Normal(new Ratio(90_000))));
        Assert.AreEqual("shape", Describe(new Autofit.Shape()));
    }

    [TestMethod]
    public void ClosedHierarchies_AreValueEqual()
    {
        Assert.AreEqual(new Bullet.None(), new Bullet.None());
        Assert.AreNotEqual<Bullet>(new Bullet.None(), new Bullet.Character("-"));
        Assert.AreEqual(new Autofit.Shape(), new Autofit.Shape());
        Assert.AreNotEqual<Autofit>(new Autofit.Shape(), new Autofit.None());
        Assert.AreEqual(new Bullet.AutoNumber(AutoNumberScheme.RomanLcPeriod, 2).GetHashCode(), new Bullet.AutoNumber(AutoNumberScheme.RomanLcPeriod, 2).GetHashCode());
        Assert.AreNotEqual(new Bullet.AutoNumber(AutoNumberScheme.RomanLcPeriod, 2), new Bullet.AutoNumber(AutoNumberScheme.RomanLcPeriod, 3));
    }

    // ---- Public surface ----

    [TestMethod]
    public void ValueTypes_AreImmutable()
    {
        foreach (Type type in new[] { typeof(TabStop), typeof(TextSpacing), typeof(FieldType) })
        {
            Assert.IsTrue(type.IsValueType, type.Name);
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                Assert.IsNull(property.SetMethod, type.Name + "." + property.Name + " has a setter");
            }

            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Assert.IsTrue(field.IsInitOnly, type.Name + "." + field.Name + " is not readonly");
            }
        }
    }

    [TestMethod]
    public void Default_OfEveryEnumeration_IsTheFirstSchemaMember()
    {
        Assert.AreEqual(TextAlignment.Left, DefaultOf<TextAlignment>());
        Assert.AreEqual(TextAnchor.Top, DefaultOf<TextAnchor>());
        Assert.AreEqual(VerticalTextKind.Horizontal, DefaultOf<VerticalTextKind>());
        Assert.AreEqual(TextVerticalOverflow.Overflow, DefaultOf<TextVerticalOverflow>());
        Assert.AreEqual(TextHorizontalOverflow.Overflow, DefaultOf<TextHorizontalOverflow>());
        Assert.AreEqual(TextWrapping.None, DefaultOf<TextWrapping>());
        Assert.AreEqual(FontAlignment.Auto, DefaultOf<FontAlignment>());
        Assert.AreEqual(TabAlignment.Left, DefaultOf<TabAlignment>());
        Assert.AreEqual(TextUnderline.None, DefaultOf<TextUnderline>());
        Assert.AreEqual(TextStrike.None, DefaultOf<TextStrike>());
        Assert.AreEqual(TextCaps.None, DefaultOf<TextCaps>());
        Assert.AreEqual(AutoNumberScheme.AlphaLcParenBoth, DefaultOf<AutoNumberScheme>());
        Assert.AreEqual(TextWarpPreset.NoShape, DefaultOf<TextWarpPreset>());
    }

    private static T DefaultOf<T>()
    {
        return default!;
    }
}
