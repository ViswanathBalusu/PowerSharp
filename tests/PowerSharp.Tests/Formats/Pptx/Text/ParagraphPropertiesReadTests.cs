// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the reader of <c>a:pPr</c> and the list-style levels (<see cref="ParagraphPropertiesReader"/>, T11.02.03, SR-TXT-040 to SR-TXT-050, SR-TXT-052 to SR-TXT-064).
/// The documents are written by hand; the expected values are worked out from the attribute definitions of ECMA-376 Part 1 section 21.1.2.2.7 (EMU for lengths, 1/1,000
/// percent for percentages, 1/100 point for point sizes and spacing) and from spec 11 section 5.2, not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-040")]
[Requirement("SR-TXT-041")]
[Requirement("SR-TXT-050")]
[Requirement("SR-TXT-052")]
[Requirement("SR-TXT-054")]
[Requirement("SR-TXT-060")]
[Requirement("SR-TXT-064")]
[Requirement("SR-TXT-042")]
[Requirement("SR-TXT-043")]
[Requirement("SR-TXT-044")]
[Requirement("SR-TXT-045")]
[Requirement("SR-TXT-046")]
[Requirement("SR-TXT-047")]
[Requirement("SR-TXT-048")]
[Requirement("SR-TXT-049")]
[Requirement("SR-TXT-053")]
[Requirement("SR-TXT-055")]
[Requirement("SR-TXT-057")]
[Requirement("SR-TXT-058")]
[Requirement("SR-TXT-059")]
[Requirement("SR-TXT-062")]
public sealed class ParagraphPropertiesReadTests
{
    private static ParagraphProperties Read(string pPr, ConformanceClass conformance = ConformanceClass.Transitional, RunPropertiesElementReader? defRPr = null)
    {
        using TextReadHarness harness = new(pPr, conformance);
        var target = new ParagraphProperties();
        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder, defRPr);
        harness.Finish();
        harness.Sink.AssertNone();
        return target;
    }

    // ---- attributes -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EmptyPPr_DeclaresNothing()
    {
        ParagraphProperties target = Read("<a:pPr/>");

        Assert.IsNull(target.MarginLeft);
        Assert.IsNull(target.MarginRight);
        Assert.IsNull(target.Level);
        Assert.IsNull(target.Indent);
        Assert.IsNull(target.Alignment);
        Assert.IsNull(target.DefaultTabSize);
        Assert.IsNull(target.RightToLeft);
        Assert.IsNull(target.EastAsianLineBreak);
        Assert.IsNull(target.FontAlignment);
        Assert.IsNull(target.LatinLineBreak);
        Assert.IsNull(target.HangingPunctuation);
        Assert.IsNull(target.LineSpacing);
        Assert.IsNull(target.SpaceBefore);
        Assert.IsNull(target.SpaceAfter);
        Assert.IsNull(target.BulletColor);
        Assert.IsNull(target.BulletSize);
        Assert.IsNull(target.BulletFont);
        Assert.IsNull(target.Bullet);
        Assert.IsNull(target.TabStops);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    public void AllElevenAttributes_AreRead()
    {
        ParagraphProperties target = Read(
            "<a:pPr marL=\"342900\" marR=\"114300\" lvl=\"2\" indent=\"-342900\" algn=\"just\" defTabSz=\"914400\" rtl=\"1\" eaLnBrk=\"0\" fontAlgn=\"base\" latinLnBrk=\"true\" hangingPunct=\"false\"/>");

        Assert.AreEqual(342_900, target.MarginLeft!.Value.Emu);
        Assert.AreEqual(114_300, target.MarginRight!.Value.Emu);
        Assert.AreEqual(2, target.Level);
        Assert.AreEqual(-342_900, target.Indent!.Value.Emu);
        Assert.AreEqual(TextAlignment.Justify, target.Alignment);
        Assert.AreEqual(914_400, target.DefaultTabSize!.Value.Emu);
        Assert.AreEqual(true, target.RightToLeft);
        Assert.AreEqual(false, target.EastAsianLineBreak);
        Assert.AreEqual(FontAlignment.Baseline, target.FontAlignment);
        Assert.AreEqual(true, target.LatinLineBreak);
        Assert.AreEqual(false, target.HangingPunctuation);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    [DataRow("l", TextAlignment.Left)]
    [DataRow("ctr", TextAlignment.Center)]
    [DataRow("r", TextAlignment.Right)]
    [DataRow("just", TextAlignment.Justify)]
    [DataRow("justLow", TextAlignment.JustifyLow)]
    [DataRow("dist", TextAlignment.Distributed)]
    [DataRow("thaiDist", TextAlignment.ThaiDistributed)]
    public void Alignment_ReadsEverySchemaToken(string token, TextAlignment expected)
    {
        ParagraphProperties target = Read("<a:pPr algn=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.Alignment);
        Assert.IsNull(target.AlignmentRawToken);
    }

    [TestMethod]
    [DataRow("auto", FontAlignment.Auto)]
    [DataRow("t", FontAlignment.Top)]
    [DataRow("ctr", FontAlignment.Center)]
    [DataRow("base", FontAlignment.Baseline)]
    [DataRow("b", FontAlignment.Bottom)]
    public void FontAlignment_ReadsEverySchemaToken(string token, FontAlignment expected)
    {
        ParagraphProperties target = Read("<a:pPr fontAlgn=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.FontAlignment);
    }

    [TestMethod]
    public void UnknownAlignmentTokens_AreKeptWithTheirTokenAndReportedWithPs1103()
    {
        using TextReadHarness harness = new("<a:pPr algn=\"middle\" fontAlgn=\"mid\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextAlignment.Unknown, target.Alignment);
        Assert.AreEqual("middle", target.AlignmentRawToken);
        Assert.AreEqual(FontAlignment.Unknown, target.FontAlignment);
        Assert.AreEqual("mid", target.FontAlignmentRawToken);
        Assert.AreEqual(2, harness.Sink.With("PS1103").Count);
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    public void Booleans_AreReadAsXsdBoolean(string text, bool expected)
    {
        ParagraphProperties target = Read("<a:pPr rtl=\"" + text + "\" eaLnBrk=\"" + text + "\" latinLnBrk=\"" + text + "\" hangingPunct=\"" + text + "\"/>");

        Assert.AreEqual(expected, target.RightToLeft);
        Assert.AreEqual(expected, target.EastAsianLineBreak);
        Assert.AreEqual(expected, target.LatinLineBreak);
        Assert.AreEqual(expected, target.HangingPunctuation);
    }

    [TestMethod]
    public void InvalidBoolean_IsReportedAndLeftUndeclared()
    {
        using TextReadHarness harness = new("<a:pPr rtl=\"yes\" hangingPunct=\"1\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.RightToLeft);
        Assert.AreEqual(true, target.HangingPunctuation);
        _ = harness.Sink.Only("PS0414");
    }

    // ---- level ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("4", 4)]
    [DataRow("8", 8)]
    public void Level_InRange_IsKept(string text, int expected)
    {
        ParagraphProperties target = Read("<a:pPr lvl=\"" + text + "\"/>");

        Assert.AreEqual(expected, target.Level);
    }

    [TestMethod]
    [DataRow("9")]
    [DataRow("15")]
    [DataRow("2147483647")]
    public void Level_Above8_IsClampedTo8WithPs1102(string text)
    {
        using TextReadHarness harness = new("<a:pPr lvl=\"" + text + "\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(8, target.Level);
        harness.Sink.AssertCodes("PS1102");
        Assert.AreEqual(DiagnosticSeverity.Warning, harness.Sink.Only("PS1102").Severity);
    }

    [TestMethod]
    public void Level_Negative_IsClampedTo0WithPs1103()
    {
        using TextReadHarness harness = new("<a:pPr lvl=\"-1\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(0, target.Level);
        harness.Sink.AssertCodes("PS1103");
    }

    [TestMethod]
    public void Level_OnAListStyleLevel_IsReadOnTheSameTerms()
    {
        using TextReadHarness harness = new("<a:lvl3pPr lvl=\"12\" marL=\"1\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(8, target.Level);
        Assert.AreEqual(1, target.MarginLeft!.Value.Emu);
        harness.Sink.AssertCodes("PS1102");
    }

    // ---- margins ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("marL", "0", 0)]
    [DataRow("marL", "51206400", 51_206_400)]
    [DataRow("marL", "51206401", 51_206_400)]
    [DataRow("marL", "-1", 0)]
    [DataRow("marR", "99999999", 51_206_400)]
    [DataRow("marR", "-5", 0)]
    public void Margins_AreClampedIntoZeroTo51206400WithPs1103WhenOutside(string attribute, string text, long expectedEmu)
    {
        using TextReadHarness harness = new("<a:pPr " + attribute + "=\"" + text + "\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Length actual = attribute == "marL" ? target.MarginLeft!.Value : target.MarginRight!.Value;
        Assert.AreEqual(expectedEmu, actual.Emu);
        harness.Sink.AssertCount("PS1103", expectedEmu.ToString(System.Globalization.CultureInfo.InvariantCulture) == text ? 0 : 1);
    }

    [TestMethod]
    [DataRow("-51206400", -51_206_400, 0)]
    [DataRow("51206400", 51_206_400, 0)]
    [DataRow("-51206401", -51_206_400, 1)]
    [DataRow("60000000", 51_206_400, 1)]
    public void Indent_IsClampedIntoPlusMinus51206400WithPs1103WhenOutside(string text, long expectedEmu, int diagnostics)
    {
        using TextReadHarness harness = new("<a:pPr indent=\"" + text + "\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(expectedEmu, target.Indent!.Value.Emu);
        harness.Sink.AssertCount("PS1103", diagnostics);
    }

    [TestMethod]
    public void DefaultTabSize_IsKept_AndANegativeOneIsKeptButReported()
    {
        ParagraphProperties positive = Read("<a:pPr defTabSz=\"457200\"/>");
        Assert.AreEqual(457_200, positive.DefaultTabSize!.Value.Emu);

        using TextReadHarness harness = new("<a:pPr defTabSz=\"-457200\"/>");
        var negative = new ParagraphProperties();
        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, negative, harness.Recorder);

        Assert.AreEqual(-457_200, negative.DefaultTabSize!.Value.Emu);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- spacing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Spacing_PercentForm_IsReadForAllThreeElements()
    {
        ParagraphProperties target = Read(
            "<a:pPr><a:lnSpc><a:spcPct val=\"150000\"/></a:lnSpc><a:spcBef><a:spcPct val=\"20000\"/></a:spcBef><a:spcAft><a:spcPct val=\"0\"/></a:spcAft></a:pPr>");

        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(150_000)), target.LineSpacing);
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(20_000)), target.SpaceBefore);
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(0)), target.SpaceAfter);
    }

    [TestMethod]
    public void Spacing_PointForm_IsReadAsCentipoints()
    {
        // 1200 centipoints are 12 pt, which is 12 * 12700 EMU.
        ParagraphProperties target = Read(
            "<a:pPr><a:lnSpc><a:spcPts val=\"1200\"/></a:lnSpc><a:spcBef><a:spcPts val=\"600\"/></a:spcBef><a:spcAft><a:spcPts val=\"0\"/></a:spcAft></a:pPr>");

        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(1_200)), target.LineSpacing);
        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(600)), target.SpaceBefore);
        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(0)), target.SpaceAfter);
        Assert.AreEqual(152_400, Length.FromCentipoints(1_200).Emu);
    }

    [TestMethod]
    public void Spacing_PercentString_IsReadInEitherConformanceClass()
    {
        ParagraphProperties transitional = Read("<a:pPr><a:lnSpc><a:spcPct val=\"90%\"/></a:lnSpc></a:pPr>");
        ParagraphProperties strict = Read("<a:pPr><a:lnSpc><a:spcPct val=\"90%\"/></a:lnSpc></a:pPr>", ConformanceClass.Strict);

        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(90_000)), transitional.LineSpacing);
        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(90_000)), strict.LineSpacing);
    }

    [TestMethod]
    public void Spacing_Percent_AboveTheRangeIsClampedWithPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:spcBef><a:spcPct val=\"20000000\"/></a:spcBef></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextSpacing.FromPercent(new Ratio(13_200_000)), target.SpaceBefore);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Spacing_Points_AboveTheRangeIsClampedWithPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:spcAft><a:spcPts val=\"200000\"/></a:spcAft></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(158_400)), target.SpaceAfter);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Spacing_WithTwoChoices_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:lnSpc><a:spcPts val=\"1000\"/><a:spcPct val=\"50000\"/></a:lnSpc></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(1_000)), target.LineSpacing);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Spacing_RepeatedElement_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:spcBef><a:spcPts val=\"100\"/></a:spcBef><a:spcBef><a:spcPts val=\"900\"/></a:spcBef></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(100)), target.SpaceBefore);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Spacing_EmptyElementOrUnknownChoice_DeclaresNothingAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:lnSpc/><a:spcBef><a:spcEms val=\"5\"/></a:spcBef><a:spcAft><a:spcPts/></a:spcAft></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.LineSpacing);
        Assert.IsNull(target.SpaceBefore);
        Assert.IsNull(target.SpaceAfter);
        Assert.IsTrue(harness.Sink.With("PS1103").Count >= 2);
    }

    // ---- bullet colour, size, typeface ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void BulletColor_FollowText_AndExplicit()
    {
        ParagraphProperties follow = Read("<a:pPr><a:buClrTx/></a:pPr>");
        ParagraphProperties explicitColor = Read("<a:pPr><a:buClr><a:srgbClr val=\"FF8000\"/></a:buClr></a:pPr>");

        Assert.IsInstanceOfType<BulletColor.FollowText>(follow.BulletColor);
        var explicitValue = (BulletColor.Explicit)explicitColor.BulletColor!;
        Assert.IsNotNull(explicitValue.Color);
    }

    [TestMethod]
    public void BulletColor_WithoutAColor_IsReportedAndDeclaresNothing()
    {
        using TextReadHarness harness = new("<a:pPr><a:buClr/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.BulletColor);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void BulletSize_FollowText_Percent_AndPoints()
    {
        ParagraphProperties follow = Read("<a:pPr><a:buSzTx/></a:pPr>");
        ParagraphProperties percent = Read("<a:pPr><a:buSzPct val=\"75000\"/></a:pPr>");
        ParagraphProperties points = Read("<a:pPr><a:buSzPts val=\"1400\"/></a:pPr>");

        Assert.IsInstanceOfType<BulletSize.FollowText>(follow.BulletSize);
        Assert.AreEqual(new Ratio(75_000), ((BulletSize.Percent)percent.BulletSize!).Value);
        Assert.AreEqual(Length.FromCentipoints(1_400), ((BulletSize.Points)points.BulletSize!).Value);
    }

    [TestMethod]
    public void BulletSize_PercentString_IsRead()
    {
        ParagraphProperties percent = Read("<a:pPr><a:buSzPct val=\"100%\"/></a:pPr>");

        Assert.AreEqual(new Ratio(100_000), ((BulletSize.Percent)percent.BulletSize!).Value);
    }

    [TestMethod]
    [DataRow("buSzPct", "24999", 25_000)]
    [DataRow("buSzPct", "400001", 400_000)]
    [DataRow("buSzPct", "0", 25_000)]
    public void BulletSize_Percent_IsClampedIntoItsRangeWithPs1103(string element, string text, int expectedUnits)
    {
        using TextReadHarness harness = new("<a:pPr><a:" + element + " val=\"" + text + "\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(expectedUnits, ((BulletSize.Percent)target.BulletSize!).Value.Units);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    [DataRow("99", 100)]
    [DataRow("400001", 400_000)]
    public void BulletSize_Points_IsClampedIntoItsRangeWithPs1103(string text, long expectedCentipoints)
    {
        using TextReadHarness harness = new("<a:pPr><a:buSzPts val=\"" + text + "\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(Length.FromCentipoints(expectedCentipoints), ((BulletSize.Points)target.BulletSize!).Value);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void BulletSize_WithoutVal_DeclaresNothing()
    {
        using TextReadHarness harness = new("<a:pPr><a:buSzPct/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.BulletSize);
        Assert.IsTrue(harness.Sink.Diagnostics.Count >= 1);
    }

    [TestMethod]
    public void BulletFont_FollowText_AndExplicit()
    {
        ParagraphProperties follow = Read("<a:pPr><a:buFontTx/></a:pPr>");
        ParagraphProperties explicitFont = Read(
            "<a:pPr><a:buFont typeface=\"Wingdings\" panose=\"05000000000000000000\" pitchFamily=\"2\" charset=\"2\"/></a:pPr>");

        Assert.IsInstanceOfType<BulletTypeface.FollowText>(follow.BulletFont);
        TextFont font = ((BulletTypeface.Explicit)explicitFont.BulletFont!).Font;
        Assert.AreEqual("Wingdings", font.Typeface);
        Assert.AreEqual("05000000000000000000", font.Panose);
        Assert.AreEqual((byte)2, font.PitchFamily);
        Assert.AreEqual((byte)2, font.Charset);
    }

    [TestMethod]
    public void BulletFont_NegativeCharset_IsReadAsAByte()
    {
        // charset is xsd:byte in the schema; -128 is the byte 0x80 (the OEM charset 128 is Shift-JIS, and 0xB2 is -78).
        ParagraphProperties target = Read("<a:pPr><a:buFont typeface=\"Arial\" charset=\"-78\"/></a:pPr>");

        TextFont font = ((BulletTypeface.Explicit)target.BulletFont!).Font;
        Assert.AreEqual((byte)178, font.Charset);
    }

    [TestMethod]
    public void BulletFont_WithoutTypeface_IsEmptyAndReported()
    {
        using TextReadHarness harness = new("<a:pPr><a:buFont/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(string.Empty, ((BulletTypeface.Explicit)target.BulletFont!).Font.Typeface);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void BulletFont_InvalidPanose_IsDroppedAndReported()
    {
        using TextReadHarness harness = new("<a:pPr><a:buFont typeface=\"Arial\" panose=\"12\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(((BulletTypeface.Explicit)target.BulletFont!).Font.Panose);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- bullet kinds -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void BuNone_ReadsAsNoBullet()
    {
        ParagraphProperties target = Read("<a:pPr><a:buNone/></a:pPr>");

        Assert.IsInstanceOfType<Bullet.None>(target.Bullet);
    }

    [TestMethod]
    public void BuChar_ReadsTheCharacterText()
    {
        ParagraphProperties target = Read("<a:pPr><a:buChar char=\"&#x2022;\"/></a:pPr>");

        Assert.AreEqual("\u2022", ((Bullet.Character)target.Bullet!).Char);
    }

    [TestMethod]
    public void BuChar_KeepsASurrogatePairWhole()
    {
        ParagraphProperties target = Read("<a:pPr><a:buChar char=\"&#x1F600;\"/></a:pPr>");

        Assert.AreEqual("\U0001F600", ((Bullet.Character)target.Bullet!).Char);
    }

    [TestMethod]
    [DataRow("<a:buChar/>")]
    [DataRow("<a:buChar char=\"\"/>")]
    public void BuChar_WithoutCharOrEmpty_DeclaresNothingAndReportsPs1103(string child)
    {
        using TextReadHarness harness = new("<a:pPr>" + child + "</a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.Bullet);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    [DataRow("alphaLcParenBoth", AutoNumberScheme.AlphaLcParenBoth)]
    [DataRow("alphaUcParenBoth", AutoNumberScheme.AlphaUcParenBoth)]
    [DataRow("alphaLcParenR", AutoNumberScheme.AlphaLcParenR)]
    [DataRow("alphaUcParenR", AutoNumberScheme.AlphaUcParenR)]
    [DataRow("alphaLcPeriod", AutoNumberScheme.AlphaLcPeriod)]
    [DataRow("alphaUcPeriod", AutoNumberScheme.AlphaUcPeriod)]
    [DataRow("arabicParenBoth", AutoNumberScheme.ArabicParenBoth)]
    [DataRow("arabicParenR", AutoNumberScheme.ArabicParenR)]
    [DataRow("arabicPeriod", AutoNumberScheme.ArabicPeriod)]
    [DataRow("arabicPlain", AutoNumberScheme.ArabicPlain)]
    [DataRow("romanLcParenBoth", AutoNumberScheme.RomanLcParenBoth)]
    [DataRow("romanUcParenBoth", AutoNumberScheme.RomanUcParenBoth)]
    [DataRow("romanLcParenR", AutoNumberScheme.RomanLcParenR)]
    [DataRow("romanUcParenR", AutoNumberScheme.RomanUcParenR)]
    [DataRow("romanLcPeriod", AutoNumberScheme.RomanLcPeriod)]
    [DataRow("romanUcPeriod", AutoNumberScheme.RomanUcPeriod)]
    [DataRow("circleNumDbPlain", AutoNumberScheme.CircleNumDbPlain)]
    [DataRow("circleNumWdBlackPlain", AutoNumberScheme.CircleNumWdBlackPlain)]
    [DataRow("circleNumWdWhitePlain", AutoNumberScheme.CircleNumWdWhitePlain)]
    [DataRow("arabicDbPeriod", AutoNumberScheme.ArabicDbPeriod)]
    [DataRow("arabicDbPlain", AutoNumberScheme.ArabicDbPlain)]
    [DataRow("ea1ChsPeriod", AutoNumberScheme.Ea1ChsPeriod)]
    [DataRow("ea1ChsPlain", AutoNumberScheme.Ea1ChsPlain)]
    [DataRow("ea1ChtPeriod", AutoNumberScheme.Ea1ChtPeriod)]
    [DataRow("ea1ChtPlain", AutoNumberScheme.Ea1ChtPlain)]
    [DataRow("ea1JpnChsDbPeriod", AutoNumberScheme.Ea1JpnChsDbPeriod)]
    [DataRow("ea1JpnKorPlain", AutoNumberScheme.Ea1JpnKorPlain)]
    [DataRow("ea1JpnKorPeriod", AutoNumberScheme.Ea1JpnKorPeriod)]
    [DataRow("arabic1Minus", AutoNumberScheme.Arabic1Minus)]
    [DataRow("arabic2Minus", AutoNumberScheme.Arabic2Minus)]
    [DataRow("hebrew2Minus", AutoNumberScheme.Hebrew2Minus)]
    [DataRow("thaiAlphaPeriod", AutoNumberScheme.ThaiAlphaPeriod)]
    [DataRow("thaiAlphaParenR", AutoNumberScheme.ThaiAlphaParenR)]
    [DataRow("thaiAlphaParenBoth", AutoNumberScheme.ThaiAlphaParenBoth)]
    [DataRow("thaiNumPeriod", AutoNumberScheme.ThaiNumPeriod)]
    [DataRow("thaiNumParenR", AutoNumberScheme.ThaiNumParenR)]
    [DataRow("thaiNumParenBoth", AutoNumberScheme.ThaiNumParenBoth)]
    [DataRow("hindiAlphaPeriod", AutoNumberScheme.HindiAlphaPeriod)]
    [DataRow("hindiNumPeriod", AutoNumberScheme.HindiNumPeriod)]
    [DataRow("hindiNumParenR", AutoNumberScheme.HindiNumParenR)]
    [DataRow("hindiAlpha1Period", AutoNumberScheme.HindiAlpha1Period)]
    public void BuAutoNum_ReadsEverySchemeToken(string token, AutoNumberScheme expected)
    {
        ParagraphProperties target = Read("<a:pPr><a:buAutoNum type=\"" + token + "\"/></a:pPr>");

        var bullet = (Bullet.AutoNumber)target.Bullet!;
        Assert.AreEqual(expected, bullet.Scheme);
        Assert.AreEqual(1, bullet.StartAt);
    }

    [TestMethod]
    public void BuAutoNum_ReadsStartAt()
    {
        ParagraphProperties target = Read("<a:pPr><a:buAutoNum type=\"arabicPeriod\" startAt=\"7\"/></a:pPr>");

        Assert.AreEqual(7, ((Bullet.AutoNumber)target.Bullet!).StartAt);
    }

    [TestMethod]
    [DataRow("0", 1)]
    [DataRow("32767", 32_767)]
    [DataRow("32768", 32_767)]
    public void BuAutoNum_StartAt_IsClampedIntoOneTo32767(string text, int expected)
    {
        using TextReadHarness harness = new("<a:pPr><a:buAutoNum type=\"arabicPeriod\" startAt=\"" + text + "\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(expected, ((Bullet.AutoNumber)target.Bullet!).StartAt);
        harness.Sink.AssertCount("PS1103", text == "32767" ? 0 : 1);
    }

    [TestMethod]
    public void BuAutoNum_UnknownScheme_IsKeptWithItsTokenAndReported()
    {
        using TextReadHarness harness = new("<a:pPr><a:buAutoNum type=\"klingonPeriod\" startAt=\"3\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        var bullet = (Bullet.AutoNumber)target.Bullet!;
        Assert.AreEqual(AutoNumberScheme.Unknown, bullet.Scheme);
        Assert.AreEqual("klingonPeriod", bullet.RawToken);
        Assert.AreEqual(3, bullet.StartAt);
        _ = harness.Sink.Only("PS1109");
    }

    [TestMethod]
    public void BuAutoNum_WithoutType_DeclaresNothingAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:buAutoNum startAt=\"3\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.IsNull(target.Bullet);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void BuBlip_IsKeptAsRawXmlWithItsRelationshipReference()
    {
        using TextReadHarness harness = new("<a:pPr><a:buNone/><a:buBlip><a:blip r:embed=\"rId7\"/></a:buBlip></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        // buNone took the kind group first, so the picture is a duplicate choice and is dropped.
        Assert.IsInstanceOfType<Bullet.None>(target.Bullet);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void BuBlip_Alone_IsPreservedInPlaceAndTakesTheKindGroup()
    {
        using TextReadHarness harness = new("<a:pPr><a:buClrTx/><a:buBlip><a:blip r:embed=\"rId7\"/></a:buBlip><a:buChar char=\"x\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.IsNull(target.Bullet);
        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual("Element a:buBlip BeforeChild(1)", TextReadHarness.Describe(payload));
        Assert.Contains("rId7", payload.Text!);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void BulletGroups_AreIndependent_AndAllFourCanBeDeclaredTogether()
    {
        ParagraphProperties target = Read(
            "<a:pPr><a:buClrTx/><a:buSzPct val=\"80000\"/><a:buFont typeface=\"Arial\"/><a:buChar char=\"-\"/></a:pPr>");

        Assert.IsInstanceOfType<BulletColor.FollowText>(target.BulletColor);
        Assert.AreEqual(new Ratio(80_000), ((BulletSize.Percent)target.BulletSize!).Value);
        Assert.AreEqual("Arial", ((BulletTypeface.Explicit)target.BulletFont!).Font.Typeface);
        Assert.AreEqual("-", ((Bullet.Character)target.Bullet!).Char);
    }

    [TestMethod]
    [DataRow("<a:buClrTx/><a:buClr><a:srgbClr val=\"000000\"/></a:buClr>")]
    [DataRow("<a:buSzTx/><a:buSzPct val=\"50000\"/>")]
    [DataRow("<a:buFontTx/><a:buFont typeface=\"Arial\"/>")]
    [DataRow("<a:buNone/><a:buChar char=\"x\"/>")]
    [DataRow("<a:buChar char=\"x\"/><a:buAutoNum type=\"arabicPeriod\"/>")]
    public void TwoChoicesOfOneBulletGroup_KeepTheFirstAndReportPs1103(string children)
    {
        using TextReadHarness harness = new("<a:pPr>" + children + "</a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        _ = harness.Sink.Only("PS1103");
        if (children.StartsWith("<a:buClrTx", StringComparison.Ordinal))
        {
            Assert.IsInstanceOfType<BulletColor.FollowText>(target.BulletColor);
        }
        else if (children.StartsWith("<a:buSzTx", StringComparison.Ordinal))
        {
            Assert.IsInstanceOfType<BulletSize.FollowText>(target.BulletSize);
        }
        else if (children.StartsWith("<a:buFontTx", StringComparison.Ordinal))
        {
            Assert.IsInstanceOfType<BulletTypeface.FollowText>(target.BulletFont);
        }
        else if (children.StartsWith("<a:buNone", StringComparison.Ordinal))
        {
            Assert.IsInstanceOfType<Bullet.None>(target.Bullet);
        }
        else
        {
            Assert.AreEqual("x", ((Bullet.Character)target.Bullet!).Char);
        }
    }

    // ---- tabs -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TabLst_Absent_IsNull_AndEmpty_IsADeclaredEmptyList()
    {
        ParagraphProperties absent = Read("<a:pPr/>");
        ParagraphProperties empty = Read("<a:pPr><a:tabLst/></a:pPr>");

        Assert.IsNull(absent.TabStops);
        Assert.IsNotNull(empty.TabStops);
        Assert.AreEqual(0, empty.TabStops.Count);
    }

    [TestMethod]
    public void TabLst_ReadsPositionAndAlignmentInFileOrder()
    {
        ParagraphProperties target = Read(
            "<a:pPr><a:tabLst><a:tab pos=\"914400\" algn=\"r\"/><a:tab pos=\"457200\" algn=\"ctr\"/><a:tab pos=\"1828800\" algn=\"dec\"/><a:tab pos=\"0\" algn=\"l\"/></a:tabLst></a:pPr>");

        TabStop[] tabs = [.. target.TabStops!];
        Assert.AreEqual(4, tabs.Length);
        Assert.AreEqual(914_400, tabs[0].Position.Emu);
        Assert.AreEqual(TabAlignment.Right, tabs[0].Alignment);
        Assert.AreEqual(457_200, tabs[1].Position.Emu);
        Assert.AreEqual(TabAlignment.Center, tabs[1].Alignment);
        Assert.AreEqual(1_828_800, tabs[2].Position.Emu);
        Assert.AreEqual(TabAlignment.Decimal, tabs[2].Alignment);
        Assert.AreEqual(0, tabs[3].Position.Emu);
        Assert.AreEqual(TabAlignment.Left, tabs[3].Alignment);
    }

    [TestMethod]
    public void Tab_AbsentPosReadsAs0_AndAbsentAlgnReadsAsLeft()
    {
        ParagraphProperties target = Read("<a:pPr><a:tabLst><a:tab/><a:tab pos=\"100\"/><a:tab algn=\"r\"/></a:tabLst></a:pPr>");

        TabStop[] tabs = [.. target.TabStops!];
        Assert.AreEqual(3, tabs.Length);
        Assert.AreEqual(0, tabs[0].Position.Emu);
        Assert.AreEqual(TabAlignment.Left, tabs[0].Alignment);
        Assert.AreEqual(100, tabs[1].Position.Emu);
        Assert.AreEqual(TabAlignment.Left, tabs[1].Alignment);
        Assert.AreEqual(0, tabs[2].Position.Emu);
        Assert.AreEqual(TabAlignment.Right, tabs[2].Alignment);
    }

    [TestMethod]
    public void Tab_UnknownAlignment_IsKeptWithItsTokenAndReported()
    {
        using TextReadHarness harness = new("<a:pPr><a:tabLst><a:tab pos=\"10\" algn=\"bar\"/></a:tabLst></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        TabStop tab = target.TabStops!.Single();
        Assert.AreEqual(TabAlignment.Unknown, tab.Alignment);
        Assert.AreEqual("bar", tab.RawToken);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void TabLst_With32Tabs_IsKeptWithoutADiagnostic()
    {
        string tabs = string.Concat(Enumerable.Range(1, 32).Select(static i => "<a:tab pos=\"" + (i * 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"/>"));
        ParagraphProperties target = Read("<a:pPr><a:tabLst>" + tabs + "</a:tabLst></a:pPr>");

        Assert.AreEqual(32, target.TabStops!.Count);
    }

    [TestMethod]
    public void TabLst_With33Tabs_KeepsAllAndReportsPs1104Once()
    {
        string tabs = string.Concat(Enumerable.Range(1, 33).Select(static i => "<a:tab pos=\"" + (i * 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"/>"));
        using TextReadHarness harness = new("<a:pPr><a:tabLst>" + tabs + "</a:tabLst></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        TabStop[] kept = [.. target.TabStops!];
        Assert.AreEqual(33, kept.Length);
        Assert.AreEqual(3_300, kept[32].Position.Emu);
        _ = harness.Sink.Only("PS1104");
    }

    [TestMethod]
    public void TabLst_Repeated_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:pPr><a:tabLst><a:tab pos=\"1\"/></a:tabLst><a:tabLst><a:tab pos=\"2\"/><a:tab pos=\"3\"/></a:tabLst></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);

        Assert.AreEqual(1, target.TabStops!.Count);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- default run properties ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void DefRPr_IsHandedToTheSeamWithTheDefaultRunProperties()
    {
        int calls = 0;
        RunProperties? received = null;
        string position = string.Empty;
        using TextReadHarness harness = new("<a:lvl1pPr><a:buNone/><a:defRPr sz=\"1800\"><a:solidFill><a:srgbClr val=\"000000\"/></a:solidFill></a:defRPr><a:buChar char=\"x\"/></a:lvl1pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(
            harness.Context,
            harness.Reader,
            target,
            harness.Recorder,
            (context, reader, recorder, runProperties) =>
            {
                calls++;
                received = runProperties;
                position = reader.NodeType + ":" + reader.LocalName + ":" + reader.GetAttribute("sz");
                Assert.IsNotNull(recorder);
                Assert.IsNotNull(context);
                while (reader.NodeType != XmlNodeType.EndElement || reader.LocalName != "defRPr")
                {
                    Assert.IsTrue(reader.Read());
                }
            });

        Assert.AreEqual(1, calls);
        Assert.AreSame(target.DefaultRunProperties, received);
        Assert.AreEqual("Element:defRPr:1800", position);
        Assert.IsInstanceOfType<Bullet.None>(target.Bullet);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void DefRPr_WithTheSeam_IsMappedAndCountsAsAChildForPreservationAnchors()
    {
        using TextReadHarness harness = new("<a:lvl1pPr><a:defRPr/><x:extra/></a:lvl1pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder, static (_, _, _, _) => { });
        harness.Finish();

        Assert.AreEqual("Element x:extra BeforeChild(1)", string.Join("|", TextReadHarness.Describe(target.Preserved)));
    }

    [TestMethod]
    public void DefRPr_WithoutTheSeam_IsKeptAsRawXml()
    {
        using TextReadHarness harness = new("<a:lvl1pPr><a:defRPr sz=\"2000\" b=\"1\"/></a:lvl1pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual("Element a:defRPr BeforeChild(0)", TextReadHarness.Describe(payload));
        Assert.Contains("sz=\"2000\"", payload.Text!);
    }

    [TestMethod]
    public void DefRPr_Repeated_KeepsTheFirstAndReportsPs1103()
    {
        int calls = 0;
        using TextReadHarness harness = new("<a:lvl1pPr><a:defRPr/><a:defRPr/></a:lvl1pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder, (_, _, _, _) => calls++);

        Assert.AreEqual(1, calls);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- preservation -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownChildren_AreKeptInPlace_AnchoredByTheMappedChildrenBeforeThem()
    {
        using TextReadHarness harness = new(
            "<a:pPr><x:first/><a:lnSpc><a:spcPct val=\"100000\"/></a:lnSpc><a:buNone/><x:second/><a:tabLst/><x:third a=\"1\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual("Element x:first BeforeChild(0)|Element x:second BeforeChild(2)|Element x:third BeforeChild(3)", string.Join("|", TextReadHarness.Describe(target.Preserved)));
    }

    [TestMethod]
    public void UnknownDrawingMlChild_IsKeptAsRawXml()
    {
        using TextReadHarness harness = new("<a:pPr><a:buSomething val=\"1\"/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual("Element a:buSomething BeforeChild(0)", TextReadHarness.Describe(target.Preserved.Single()));
    }

    [TestMethod]
    public void ExtLst_IsKeptAtTheExtensionListAnchor()
    {
        using TextReadHarness harness = new(
            "<a:pPr><a:buNone/><a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual(PreservedKind.Extension, payload.Kind);
        Assert.AreEqual(PreservedAnchor.ExtensionList, payload.Anchor);
        Assert.IsInstanceOfType<Bullet.None>(target.Bullet);
    }

    [TestMethod]
    public void UnknownAttributes_AreKeptAtTheAttributesAnchor_AndKnownOnesAreNot()
    {
        using TextReadHarness harness = new("<a:pPr algn=\"ctr\" dirty=\"0\" x:note=\"n\"/>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder);
        harness.Finish();

        Assert.AreEqual(TextAlignment.Center, target.Alignment);
        PreservedPayload[] payloads = [.. target.Preserved];
        Assert.AreEqual(2, payloads.Length);
        Assert.IsTrue(payloads.All(static p => p.Kind == PreservedKind.Attribute && p.Anchor == PreservedAnchor.Attributes));
        Assert.AreEqual("dirty|note", string.Join("|", payloads.Select(static p => p.LocalName)));
    }

    [TestMethod]
    public void WithoutARecorder_UnknownContentIsDropped_AndTheKnownContentIsRead()
    {
        using TextReadHarness harness = new("<a:pPr foo=\"1\" algn=\"r\"><x:extra/><a:buNone/></a:pPr>");
        var target = new ParagraphProperties();

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target);

        Assert.AreEqual(TextAlignment.Right, target.Alignment);
        Assert.IsInstanceOfType<Bullet.None>(target.Bullet);
        Assert.IsFalse(target.HasPreserved);
    }

    // ---- position, conformance, arguments --------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_LeavesTheReaderOnTheEndTag_OrOnTheStartTagOfAnEmptyElement()
    {
        using (TextReadHarness full = new("<a:pPr><a:buNone/></a:pPr><a:r/>"))
        {
            ParagraphPropertiesReader.Read(full.Context, full.Reader, new ParagraphProperties(), full.Recorder);
            Assert.AreEqual("EndElement:pPr", full.Position());
            Assert.IsTrue(full.Reader.Read());
            Assert.AreEqual("Element:r", full.Position());
        }

        using (TextReadHarness empty = new("<a:pPr algn=\"l\"/><a:r/>"))
        {
            ParagraphPropertiesReader.Read(empty.Context, empty.Reader, new ParagraphProperties(), empty.Recorder);
            Assert.AreEqual("Element:pPr", empty.Position());
            Assert.IsTrue(empty.Reader.Read());
            Assert.AreEqual("Element:r", empty.Position());
        }
    }

    [TestMethod]
    public void StrictNamespace_ReadsWithTheSameMapping()
    {
        ParagraphProperties target = Read(
            "<a:lvl2pPr algn=\"ctr\" marL=\"10\"><a:spcBef><a:spcPts val=\"600\"/></a:spcBef><a:buChar char=\"o\"/></a:lvl2pPr>", ConformanceClass.Strict);

        Assert.AreEqual(TextAlignment.Center, target.Alignment);
        Assert.AreEqual(10, target.MarginLeft!.Value.Emu);
        Assert.AreEqual(TextSpacing.FromPoints(Length.FromCentipoints(600)), target.SpaceBefore);
        Assert.AreEqual("o", ((Bullet.Character)target.Bullet!).Char);
    }

    [TestMethod]
    public void Read_NotOnAnElement_Throws()
    {
        using TextReadHarness harness = new("<a:pPr/>");
        while (harness.Reader.NodeType != XmlNodeType.EndElement && harness.Reader.Read())
        {
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => ParagraphPropertiesReader.Read(harness.Context, harness.Reader, new ParagraphProperties(), harness.Recorder));
    }

    [TestMethod]
    public void Read_RejectsNullArguments()
    {
        using TextReadHarness harness = new("<a:pPr/>");
        var target = new ParagraphProperties();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesReader.Read(null!, harness.Reader, target));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesReader.Read(harness.Context, null!, target));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesReader.Read(harness.Context, harness.Reader, null!));
    }
}
