// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the writer of <c>a:pPr</c> and the list-style levels (<see cref="ParagraphPropertiesWriter"/>, T11.02.04, SR-TXT-050 to SR-TXT-052, SR-TXT-054, SR-TXT-056, SR-TXT-061,
/// SR-TXT-163, SR-TXT-164, SR-TXT-167). The expected texts are written by hand from the attribute and child order of <c>CT_TextParagraphProperties</c> in ECMA-376 Part 1 section
/// 21.1.2.2.7 (the children are <c>lnSpc</c>, <c>spcBef</c>, <c>spcAft</c>, the four bullet groups, <c>tabLst</c>, <c>defRPr</c>, <c>extLst</c>) and the value forms of spec 11
/// section 5.2; the round-trip tests read the fixtures of the reader tests with <see cref="ParagraphPropertiesReader"/>, write them and read the result again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-050")]
[Requirement("SR-TXT-051")]
[Requirement("SR-TXT-052")]
[Requirement("SR-TXT-054")]
[Requirement("SR-TXT-056")]
[Requirement("SR-TXT-061")]
[Requirement("SR-TXT-163")]
[Requirement("SR-TXT-164")]
[Requirement("SR-TXT-167")]
public sealed class ParagraphPropertiesWriteTests
{
    private const string ExtLst = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // Stands in for the writer of run properties (T11.02.06): writes an element with the size of the properties, when they declare one.
    private static bool WriteSizeOnly(PptxXmlWriter writer, PreservedXmlEmitter? emitter, string prefix, string elementName, RunProperties source)
    {
        if (source.Size is not { } size)
        {
            return false;
        }

        writer.StartElement(prefix, elementName);
        writer.WriteInt64("sz", size.ToCentipoints());
        writer.EndElement();
        return true;
    }

    private static string Write(
        ParagraphProperties source,
        string element = "pPr",
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        bool withEmitter = true,
        RunPropertiesElementWriter? defaultRunProperties = null,
        RecordingDiagnosticsSink? sink = null)
    {
        sink ??= new RecordingDiagnosticsSink();
        string xml = TextPropertiesWriteHarness.Run(
            (writer, emitter, scope) => ParagraphPropertiesWriter.Write(
                writer,
                scope,
                TextPropertiesWriteHarness.PartName,
                element,
                source,
                withEmitter ? emitter : null,
                defaultRunProperties),
            sink,
            [source],
            conformance);
        return TextPropertiesWriteHarness.WithoutDeclarations(xml);
    }

    private static ParagraphProperties Read(string pPr, ConformanceClass conformance = ConformanceClass.Transitional, RunPropertiesElementReader? defRPr = null)
    {
        using TextReadHarness harness = new(pPr, conformance);
        var target = new ParagraphProperties();
        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder, defRPr);
        harness.Finish();
        return target;
    }

    // Reads a fixture, writes it and reads the written text; both reads must give the same model, and the written text is returned.
    private static string RoundTrip(string pPr)
    {
        ParagraphProperties first = Read(pPr);
        string element = pPr[1..pPr.IndexOfAny([' ', '>', '/'], 1)];
        element = element[(element.IndexOf(':', StringComparison.Ordinal) + 1)..];
        string written = Write(first, element);
        ParagraphProperties second = Read(written);
        Assert.AreEqual(Dump(first), Dump(second), "Written: " + written);
        Assert.AreEqual(written, Write(second, element), "A second write differs.");
        return written;
    }

    private static string Dump(ParagraphProperties p)
    {
        string tabs = p.TabStops is null
            ? "-"
            : string.Join(",", p.TabStops.Select(static t => t.Position.Emu + ":" + t.Alignment + "/" + t.RawToken));
        string preserved = string.Join(
            ",",
            p.Preserved.Select(static x => TextReadHarness.Describe(x) + "=" + TextPropertiesWriteHarness.WithoutDeclarations(x.Text ?? string.Empty)));
        return string.Join(
            ";",
            "lvl=" + p.Level,
            "marL=" + p.MarginLeft?.Emu,
            "marR=" + p.MarginRight?.Emu,
            "indent=" + p.Indent?.Emu,
            "algn=" + p.Alignment + "/" + p.AlignmentRawToken,
            "defTabSz=" + p.DefaultTabSize?.Emu,
            "rtl=" + p.RightToLeft,
            "eaLnBrk=" + p.EastAsianLineBreak,
            "fontAlgn=" + p.FontAlignment + "/" + p.FontAlignmentRawToken,
            "latinLnBrk=" + p.LatinLineBreak,
            "hangingPunct=" + p.HangingPunctuation,
            "lnSpc=" + Describe(p.LineSpacing),
            "spcBef=" + Describe(p.SpaceBefore),
            "spcAft=" + Describe(p.SpaceAfter),
            "buClr=" + p.BulletColor,
            "buSz=" + p.BulletSize,
            "buFont=" + p.BulletFont,
            "bu=" + p.Bullet,
            "tabs=" + tabs,
            "preserved=" + preserved);
    }

    private static string Describe(TextSpacing? spacing)
    {
        return spacing is not { } s ? "-" : s.Unit + ":" + s.Percent.Units + ":" + s.Points.Emu;
    }

    private static int Index(string text, string value)
    {
        int index = text.IndexOf(value, StringComparison.Ordinal);
        Assert.IsTrue(index >= 0, "Missing " + value + " in " + text);
        return index;
    }

    // ---- element and attributes ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NothingDeclared_IsWrittenAsAnEmptyElement_WhateverItsName()
    {
        Assert.AreEqual("<a:pPr />", Write(new ParagraphProperties()));
        Assert.AreEqual("<a:defPPr />", Write(new ParagraphProperties(), "defPPr"));
        Assert.AreEqual("<a:lvl9pPr />", Write(new ParagraphProperties(), "lvl9pPr"));
    }

    [TestMethod]
    public void AllElevenAttributes_AreWrittenInSchemaOrder_WithBooleansAsOneAndZero()
    {
        var source = new ParagraphProperties
        {
            // Set in an order that is not the schema order.
            HangingPunctuation = true,
            LatinLineBreak = false,
            FontAlignment = FontAlignment.Baseline,
            EastAsianLineBreak = true,
            RightToLeft = false,
            DefaultTabSize = new Length(457_200),
            Alignment = TextAlignment.Center,
            Indent = new Length(-285_750),
            Level = 2,
            MarginRight = new Length(12_700),
            MarginLeft = new Length(342_900),
        };

        Assert.AreEqual(
            "<a:pPr marL=\"342900\" marR=\"12700\" lvl=\"2\" indent=\"-285750\" algn=\"ctr\" defTabSz=\"457200\" rtl=\"0\" eaLnBrk=\"1\" fontAlgn=\"base\" latinLnBrk=\"0\" hangingPunct=\"1\" />",
            Write(source));
    }

    [TestMethod]
    public void ADeclaredDefault_IsWritten_AndAnUndeclaredOneIsNot()
    {
        var source = new ParagraphProperties { Level = 0, MarginLeft = Length.Zero, Alignment = TextAlignment.Left, EastAsianLineBreak = true };

        Assert.AreEqual("<a:pPr marL=\"0\" lvl=\"0\" algn=\"l\" eaLnBrk=\"1\" />", Write(source));
    }

    [TestMethod]
    public void Level_IsWrittenOnAListStyleLevelToo()
    {
        Assert.AreEqual("<a:lvl3pPr lvl=\"8\" />", Write(new ParagraphProperties { Level = 8 }, "lvl3pPr"));
    }

    [TestMethod]
    public void EveryAlignmentAndFontAlignmentToken_IsWritten()
    {
        // ST_TextAlignType and ST_TextFontAlignType, written out by hand.
        (TextAlignment Member, string Token)[] alignments =
        [
            (TextAlignment.Left, "l"), (TextAlignment.Center, "ctr"), (TextAlignment.Right, "r"), (TextAlignment.Justify, "just"), (TextAlignment.JustifyLow, "justLow"),
            (TextAlignment.Distributed, "dist"), (TextAlignment.ThaiDistributed, "thaiDist"),
        ];
        (FontAlignment Member, string Token)[] fontAlignments =
            [(FontAlignment.Auto, "auto"), (FontAlignment.Top, "t"), (FontAlignment.Center, "ctr"), (FontAlignment.Baseline, "base"), (FontAlignment.Bottom, "b")];

        foreach ((TextAlignment member, string token) in alignments)
        {
            Assert.AreEqual("<a:pPr algn=\"" + token + "\" />", Write(new ParagraphProperties { Alignment = member }), token);
        }

        foreach ((FontAlignment member, string token) in fontAlignments)
        {
            Assert.AreEqual("<a:pPr fontAlgn=\"" + token + "\" />", Write(new ParagraphProperties { FontAlignment = member }), token);
        }
    }

    [TestMethod]
    public void UnknownTokens_AreWrittenBackAsTheirRawToken()
    {
        const string Fixture = "<a:pPr algn=\"JUST\" fontAlgn=\"middle\" />";

        Assert.AreEqual(Fixture, RoundTrip(Fixture));
    }

    [TestMethod]
    [DataRow("true", "1")]
    [DataRow("false", "0")]
    [DataRow("1", "1")]
    [DataRow("0", "0")]
    public void Booleans_AreWrittenAsOneOrZeroWhateverFormTheFileUsed(string read, string written)
    {
        string fixture = "<a:pPr rtl=\"" + read + "\" eaLnBrk=\"" + read + "\" latinLnBrk=\"" + read + "\" hangingPunct=\"" + read + "\" />";
        string expected = "<a:pPr rtl=\"" + written + "\" eaLnBrk=\"" + written + "\" latinLnBrk=\"" + written + "\" hangingPunct=\"" + written + "\" />";

        Assert.AreEqual(expected, RoundTrip(fixture));
    }

    [TestMethod]
    public void NegativeDefaultTabSize_IsWrittenAsTheFileDeclaredIt()
    {
        Assert.AreEqual("<a:pPr defTabSz=\"-914400\" />", RoundTrip("<a:pPr defTabSz=\"-914400\" />"));
    }

    [TestMethod]
    public void ValueOutsideItsRange_IsWrittenBackAsInTheFile_WhileUnedited()
    {
        // SR-TXT-162: the model holds the clamped value, and the lexical value of the file is written back while the property is unedited (TextValueForms).
        string written = RoundTrip("<a:pPr marL=\"99999999\" marR=\"-5\" lvl=\"12\" indent=\"-99999999\" />");

        Assert.AreEqual("<a:pPr marL=\"99999999\" marR=\"-5\" lvl=\"12\" indent=\"-99999999\" />", written);
    }

    // ---- spacing (SR-TXT-050) ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Spacing_IsWrittenInTheFormThatWasDeclared_InTheOrderLnSpcSpcBefSpcAft()
    {
        var source = new ParagraphProperties
        {
            SpaceAfter = TextSpacing.FromPercent(Ratio.FromPercent(50)),
            SpaceBefore = TextSpacing.FromPoints(new Length(1_200 * 127)),
            LineSpacing = TextSpacing.FromPercent(new Ratio(90_000)),
        };

        // 1200 centipoints is 12 pt; 12 pt is 152400 EMU, and 1/100 pt is 127 EMU.
        Assert.AreEqual(
            "<a:pPr><a:lnSpc><a:spcPct val=\"90000\" /></a:lnSpc><a:spcBef><a:spcPts val=\"1200\" /></a:spcBef><a:spcAft><a:spcPct val=\"50000\" /></a:spcAft></a:pPr>",
            Write(source));
    }

    [TestMethod]
    public void Spacing_Extremes_AreWritten()
    {
        var source = new ParagraphProperties
        {
            LineSpacing = TextSpacing.FromPercent(new Ratio(13_200_000)),
            SpaceBefore = TextSpacing.FromPoints(Length.FromCentipoints(158_400)),
            SpaceAfter = TextSpacing.FromPoints(Length.Zero),
        };

        Assert.AreEqual(
            "<a:pPr><a:lnSpc><a:spcPct val=\"13200000\" /></a:lnSpc><a:spcBef><a:spcPts val=\"158400\" /></a:spcBef><a:spcAft><a:spcPts val=\"0\" /></a:spcAft></a:pPr>",
            Write(source));
    }

    [TestMethod]
    public void Spacing_PercentInStrictOutput_IsAPercentString()
    {
        var source = new ParagraphProperties { LineSpacing = TextSpacing.FromPercent(new Ratio(92_500)), SpaceBefore = TextSpacing.FromPoints(Length.FromCentipoints(600)) };

        Assert.AreEqual(
            "<a:pPr><a:lnSpc><a:spcPct val=\"92.5%\" /></a:lnSpc><a:spcBef><a:spcPts val=\"600\" /></a:spcBef></a:pPr>",
            Write(source, conformance: OoxmlConformance.Strict));
    }

    [TestMethod]
    public void Spacing_ReadFromAPercentString_RoundTripsToTheIntegerForm()
    {
        Assert.AreEqual(
            "<a:pPr><a:lnSpc><a:spcPct val=\"92500\" /></a:lnSpc></a:pPr>",
            RoundTrip("<a:pPr><a:lnSpc><a:spcPct val=\"92.5%\"/></a:lnSpc></a:pPr>"));
    }

    // ---- bullets (SR-TXT-057 to SR-TXT-062, SR-TXT-061) ---------------------------------------------------------------------------------

    [TestMethod]
    public void BulletColor_FollowText_AndExplicit()
    {
        Assert.AreEqual("<a:pPr><a:buClrTx /></a:pPr>", Write(new ParagraphProperties { BulletColor = new BulletColor.FollowText() }));
        Assert.AreEqual(
            "<a:pPr><a:buClr><a:srgbClr val=\"FF0000\" /></a:buClr></a:pPr>",
            Write(new ParagraphProperties { BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(0xFF, 0x00, 0x00)) }));
        Assert.AreEqual(
            "<a:pPr><a:buClr><a:schemeClr val=\"accent1\" /></a:buClr></a:pPr>",
            Write(new ParagraphProperties { BulletColor = new BulletColor.Explicit(ColorSpec.FromScheme(SchemeColor.Accent1)) }));
    }

    [TestMethod]
    public void BulletSize_FollowText_Percent_AndPoints()
    {
        Assert.AreEqual("<a:pPr><a:buSzTx /></a:pPr>", Write(new ParagraphProperties { BulletSize = new BulletSize.FollowText() }));
        Assert.AreEqual("<a:pPr><a:buSzPct val=\"80000\" /></a:pPr>", Write(new ParagraphProperties { BulletSize = new BulletSize.Percent(new Ratio(80_000)) }));
        Assert.AreEqual("<a:pPr><a:buSzPct val=\"25000\" /></a:pPr>", Write(new ParagraphProperties { BulletSize = new BulletSize.Percent(new Ratio(25_000)) }));
        Assert.AreEqual("<a:pPr><a:buSzPct val=\"400000\" /></a:pPr>", Write(new ParagraphProperties { BulletSize = new BulletSize.Percent(new Ratio(400_000)) }));
        Assert.AreEqual("<a:pPr><a:buSzPts val=\"1400\" /></a:pPr>", Write(new ParagraphProperties { BulletSize = new BulletSize.Points(Length.FromCentipoints(1_400)) }));
    }

    [TestMethod]
    public void BulletSize_PercentInStrictOutput_IsAPercentString()
    {
        Assert.AreEqual(
            "<a:pPr><a:buSzPct val=\"80%\" /></a:pPr>",
            Write(new ParagraphProperties { BulletSize = new BulletSize.Percent(new Ratio(80_000)) }, conformance: OoxmlConformance.Strict));
    }

    [TestMethod]
    public void BulletFont_FollowText_AndExplicit_WithTheFontAttributesInSchemaOrder()
    {
        Assert.AreEqual("<a:pPr><a:buFontTx /></a:pPr>", Write(new ParagraphProperties { BulletFont = new BulletTypeface.FollowText() }));
        Assert.AreEqual(
            "<a:pPr><a:buFont typeface=\"Arial\" /></a:pPr>",
            Write(new ParagraphProperties { BulletFont = new BulletTypeface.Explicit(new TextFont("Arial")) }));

        // charset 134 is written as -122 and pitchFamily 34 as 34 (xsd:byte, SR-TXT-099); panose keeps its case.
        var font = new TextFont("Wingdings", "05000000000000000000", pitchFamily: 34, charset: 134);
        Assert.AreEqual(
            "<a:pPr><a:buFont typeface=\"Wingdings\" panose=\"05000000000000000000\" pitchFamily=\"34\" charset=\"-122\" /></a:pPr>",
            Write(new ParagraphProperties { BulletFont = new BulletTypeface.Explicit(font) }));
    }

    [TestMethod]
    public void BulletFont_EmptyTypeface_AndByteBoundaries()
    {
        Assert.AreEqual(
            "<a:pPr><a:buFont typeface=\"\" pitchFamily=\"127\" charset=\"-128\" /></a:pPr>",
            Write(new ParagraphProperties { BulletFont = new BulletTypeface.Explicit(new TextFont(string.Empty, pitchFamily: 127, charset: 128)) }));
        Assert.AreEqual(
            "<a:pPr><a:buFont typeface=\"x\" pitchFamily=\"0\" charset=\"-1\" /></a:pPr>",
            Write(new ParagraphProperties { BulletFont = new BulletTypeface.Explicit(new TextFont("x", pitchFamily: 0, charset: 255)) }));
    }

    [TestMethod]
    public void BulletFont_NegativeCharsetOfAFile_IsWrittenBackAsTheFileHadIt()
    {
        Assert.AreEqual(
            "<a:pPr><a:buFont typeface=\"SimSun\" charset=\"-122\" /></a:pPr>",
            RoundTrip("<a:pPr><a:buFont typeface=\"SimSun\" charset=\"-122\"/></a:pPr>"));
    }

    [TestMethod]
    public void BulletKinds_None_Character_AndAutoNumber()
    {
        Assert.AreEqual("<a:pPr><a:buNone /></a:pPr>", Write(new ParagraphProperties { Bullet = new Bullet.None() }));
        Assert.AreEqual("<a:pPr><a:buChar char=\"•\" /></a:pPr>", Write(new ParagraphProperties { Bullet = new Bullet.Character("•") }));
        Assert.AreEqual("<a:pPr><a:buChar char=\"&amp;\" /></a:pPr>", Write(new ParagraphProperties { Bullet = new Bullet.Character("&") }));
        Assert.AreEqual(
            "<a:pPr><a:buAutoNum type=\"romanUcPeriod\" /></a:pPr>",
            Write(new ParagraphProperties { Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod) }));
    }

    [TestMethod]
    public void BuChar_KeepsASurrogatePairWhole()
    {
        string written = RoundTrip("<a:pPr><a:buChar char=\"\U0001F600\"/></a:pPr>");

        Assert.AreEqual("\U0001F600", ((Bullet.Character)Read(written).Bullet!).Char);
    }

    [TestMethod]
    public void BuAutoNum_StartAt_IsWrittenOnlyWhenItIsNotOne()
    {
        Assert.AreEqual(
            "<a:pPr><a:buAutoNum type=\"arabicPeriod\" /></a:pPr>",
            Write(new ParagraphProperties { Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1) }));
        Assert.AreEqual(
            "<a:pPr><a:buAutoNum type=\"arabicPeriod\" startAt=\"2\" /></a:pPr>",
            Write(new ParagraphProperties { Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 2) }));
        Assert.AreEqual(
            "<a:pPr><a:buAutoNum type=\"alphaLcParenR\" startAt=\"32767\" /></a:pPr>",
            Write(new ParagraphProperties { Bullet = new Bullet.AutoNumber(AutoNumberScheme.AlphaLcParenR, 32_767) }));
    }

    [TestMethod]
    public void BuAutoNum_EverySchemeToken_IsWritten()
    {
        // The 41 tokens of ST_TextAutonumberScheme, written out by hand; each is read and written back.
        string[] tokens =
        [
            "alphaLcParenBoth", "alphaUcParenBoth", "alphaLcParenR", "alphaUcParenR", "alphaLcPeriod", "alphaUcPeriod", "arabicParenBoth", "arabicParenR", "arabicPeriod",
            "arabicPlain", "romanLcParenBoth", "romanUcParenBoth", "romanLcParenR", "romanUcParenR", "romanLcPeriod", "romanUcPeriod", "circleNumDbPlain", "circleNumWdBlackPlain",
            "circleNumWdWhitePlain", "arabicDbPeriod", "arabicDbPlain", "ea1ChsPeriod", "ea1ChsPlain", "ea1ChtPeriod", "ea1ChtPlain", "ea1JpnChsDbPeriod", "ea1JpnKorPlain",
            "ea1JpnKorPeriod", "arabic1Minus", "arabic2Minus", "hebrew2Minus", "thaiAlphaPeriod", "thaiAlphaParenR", "thaiAlphaParenBoth", "thaiNumPeriod", "thaiNumParenR",
            "thaiNumParenBoth", "hindiAlphaPeriod", "hindiNumPeriod", "hindiNumParenR", "hindiAlpha1Period",
        ];
        Assert.HasCount(41, tokens);

        foreach (string token in tokens)
        {
            string fixture = "<a:pPr><a:buAutoNum type=\"" + token + "\" /></a:pPr>";

            Assert.AreEqual(fixture, RoundTrip(fixture), token);
        }
    }

    [TestMethod]
    public void BuAutoNum_UnknownScheme_IsWrittenBackAsItsToken()
    {
        const string Fixture = "<a:pPr><a:buAutoNum type=\"klingonPlain\" startAt=\"7\" /></a:pPr>";

        Assert.AreEqual(Fixture, RoundTrip(Fixture));
    }

    [TestMethod]
    public void TheFourBulletGroups_AreWrittenInTheOrderColorSizeFontKind_WhateverTheOrderTheyWereSet()
    {
        var source = new ParagraphProperties
        {
            Bullet = new Bullet.Character("-"),
            BulletFont = new BulletTypeface.Explicit(new TextFont("Arial")),
            BulletSize = new BulletSize.Percent(new Ratio(80_000)),
            BulletColor = new BulletColor.FollowText(),
        };

        Assert.AreEqual(
            "<a:pPr><a:buClrTx /><a:buSzPct val=\"80000\" /><a:buFont typeface=\"Arial\" /><a:buChar char=\"-\" /></a:pPr>",
            Write(source));
    }

    // ---- tabs (SR-TXT-052, SR-TXT-053, SR-TXT-054) ----------------------------------------------------------------------------------------

    [TestMethod]
    public void TabLst_AbsentIsNotWritten_AndADeclaredEmptyListIsWritten()
    {
        var declaredEmpty = new ParagraphProperties();
        declaredEmpty.SetTabStops([]);

        Assert.AreEqual("<a:pPr />", Write(new ParagraphProperties()));
        Assert.AreEqual("<a:pPr><a:tabLst /></a:pPr>", Write(declaredEmpty));
    }

    [TestMethod]
    public void Tabs_AreWrittenWithPosAndAlgn_InTheOrderOfTheList()
    {
        var source = new ParagraphProperties();
        source.SetTabStops(
        [
            new TabStop(new Length(1_828_800), TabAlignment.Decimal),
            new TabStop(new Length(914_400), TabAlignment.Left),
            new TabStop(new Length(2_743_200), TabAlignment.Right),
            new TabStop(new Length(0), TabAlignment.Center),
        ]);

        // The API sorts the list by position.
        Assert.AreEqual(
            "<a:pPr><a:tabLst><a:tab pos=\"0\" algn=\"ctr\" /><a:tab pos=\"914400\" algn=\"l\" /><a:tab pos=\"1828800\" algn=\"dec\" /><a:tab pos=\"2743200\" algn=\"r\" /></a:tabLst></a:pPr>",
            Write(source));
    }

    [TestMethod]
    public void Tab_WithAnUnknownAlignment_IsWrittenBackAsItsToken_AndAbsentAttributesAreWrittenAsTheirDefaults()
    {
        string written = RoundTrip("<a:pPr><a:tabLst><a:tab pos=\"100\" algn=\"decimal\"/><a:tab algn=\"r\"/><a:tab pos=\"300\"/></a:tabLst></a:pPr>");

        // Absent pos reads as 0 and absent algn as l; the writer writes both (SR-TXT-052).
        Assert.AreEqual(
            "<a:pPr><a:tabLst><a:tab pos=\"100\" algn=\"decimal\" /><a:tab pos=\"0\" algn=\"r\" /><a:tab pos=\"300\" algn=\"l\" /></a:tabLst></a:pPr>",
            written);
    }

    [TestMethod]
    public void TabLst_WithTheDeclaredOrderOfAFile_KeepsDuplicatesAndOrder()
    {
        const string Fixture = "<a:pPr><a:tabLst><a:tab pos=\"500\" algn=\"l\" /><a:tab pos=\"100\" algn=\"l\" /><a:tab pos=\"100\" algn=\"r\" /></a:tabLst></a:pPr>";

        Assert.AreEqual(Fixture, RoundTrip(Fixture));
    }

    private static string TabFixture(int count)
    {
        var builder = new System.Text.StringBuilder("<a:pPr><a:tabLst>");
        for (int i = 0; i < count; i++)
        {
            builder.Append("<a:tab pos=\"").Append((i + 1) * 1000).Append("\" algn=\"l\"/>");
        }

        return builder.Append("</a:tabLst></a:pPr>").ToString();
    }

    [TestMethod]
    public void TabLst_With32Tabs_IsWrittenWholeWithoutADiagnostic()
    {
        ParagraphProperties source = Read(TabFixture(32));
        var sink = new RecordingDiagnosticsSink();

        string written = Write(source, sink: sink);

        Assert.AreEqual(32, written.Split("<a:tab ").Length - 1);
        sink.AssertNone();
    }

    [TestMethod]
    public void TabLst_With33Tabs_WritesTheFirst32AndReportsPs1104_AndTheModelKeepsAll33()
    {
        ParagraphProperties source = Read(TabFixture(33));
        Assert.HasCount(33, source.TabStops!);
        var sink = new RecordingDiagnosticsSink();

        string written = Write(source, sink: sink);

        Assert.AreEqual(32, written.Split("<a:tab ").Length - 1);
        Assert.Contains("<a:tab pos=\"32000\" algn=\"l\" />", written);
        Assert.DoesNotContain("pos=\"33000\"", written);
        Assert.HasCount(33, source.TabStops!);
        _ = sink.Only("PS1104");
    }

    // ---- default run properties (SR-TXT-055) -----------------------------------------------------------------------------------------

    [TestMethod]
    public void DefRPr_IsHandedToTheSeamWithTheDefaultRunProperties_AndWrittenAfterTheTabs()
    {
        var source = new ParagraphProperties { Bullet = new Bullet.None() };
        source.SetTabStops([new TabStop(new Length(100), TabAlignment.Left)]);
        source.DefaultRunProperties.Size = Length.FromCentipoints(1_800);
        RunProperties? received = null;
        string? receivedPrefix = null;
        string? receivedName = null;
        bool hadEmitter = false;

        string written = Write(
            source,
            "lvl1pPr",
            defaultRunProperties: (writer, emitter, prefix, name, runs) =>
            {
                received = runs;
                receivedPrefix = prefix;
                receivedName = name;
                hadEmitter = emitter is not null;
                return WriteSizeOnly(writer, emitter, prefix, name, runs);
            });

        Assert.AreSame(source.DefaultRunProperties, received);
        Assert.AreEqual("a", receivedPrefix);
        Assert.AreEqual("defRPr", receivedName);
        Assert.IsTrue(hadEmitter);
        Assert.AreEqual(
            "<a:lvl1pPr><a:buNone /><a:tabLst><a:tab pos=\"100\" algn=\"l\" /></a:tabLst><a:defRPr sz=\"1800\" /></a:lvl1pPr>",
            written);
    }

    [TestMethod]
    public void DefRPr_ThatTheSeamDoesNotWrite_LeavesNoElement_AndPreservedContentStaysInPlace()
    {
        ParagraphProperties source = Read("<a:lvl1pPr><a:buNone/><a:defRPr/><x:after/></a:lvl1pPr>", defRPr: static (_, _, _, _) => { });

        string written = Write(source, "lvl1pPr", defaultRunProperties: WriteSizeOnly);

        Assert.AreEqual("<a:lvl1pPr><a:buNone /><x:after /></a:lvl1pPr>", written.Replace("<x:after/>", "<x:after />", StringComparison.Ordinal));
    }

    [TestMethod]
    public void DefRPr_WithoutTheSeam_IsNotWritten_AndTheRawElementTheReaderKeptIsWrittenBack()
    {
        string written = RoundTrip("<a:lvl1pPr><a:buNone /><a:defRPr sz=\"2000\" b=\"1\" /></a:lvl1pPr>");

        Assert.AreEqual(1, written.Split("<a:defRPr").Length - 1);
        Assert.IsTrue(Index(written, "<a:buNone") < Index(written, "<a:defRPr"), written);
    }

    [TestMethod]
    public void DefRPr_ThroughTheSeam_RoundTripsInItsPlace()
    {
        ParagraphProperties first = Read(
            "<a:lvl1pPr><a:buNone/><a:defRPr sz=\"1800\"/><x:after/></a:lvl1pPr>",
            defRPr: static (_, reader, _, target) => target.Size = Length.FromCentipoints(long.Parse(reader.GetAttribute("sz")!, System.Globalization.CultureInfo.InvariantCulture)));

        string written = Write(first, "lvl1pPr", defaultRunProperties: WriteSizeOnly);

        Assert.IsTrue(Index(written, "<a:buNone") < Index(written, "<a:defRPr sz=\"1800\""), written);
        Assert.IsTrue(Index(written, "<a:defRPr") < Index(written, "<x:after"), written);
    }

    // ---- order, preserved content, extensions (SR-TXT-051, SR-TXT-056, SR-TXT-163, SR-TXT-164) ---------------------------------------------

    [TestMethod]
    public void Children_AreWrittenInTheOrderOfSr051()
    {
        var source = new ParagraphProperties
        {
            Bullet = new Bullet.None(),
            BulletFont = new BulletTypeface.FollowText(),
            BulletSize = new BulletSize.FollowText(),
            BulletColor = new BulletColor.FollowText(),
            SpaceAfter = TextSpacing.FromPoints(Length.Zero),
            SpaceBefore = TextSpacing.FromPoints(Length.Zero),
            LineSpacing = TextSpacing.FromPercent(new Ratio(100_000)),
        };
        source.SetTabStops([]);
        source.DefaultRunProperties.Size = Length.FromCentipoints(1_000);

        string written = Write(source, defaultRunProperties: WriteSizeOnly);

        string[] names = ["<a:lnSpc", "<a:spcBef", "<a:spcAft", "<a:buClrTx", "<a:buSzTx", "<a:buFontTx", "<a:buNone", "<a:tabLst", "<a:defRPr"];
        int last = -1;
        foreach (string name in names)
        {
            int at = Index(written, name);
            Assert.IsTrue(at > last, name + " is out of order in " + written);
            last = at;
        }
    }

    [TestMethod]
    public void BuBlip_TheReaderKept_IsWrittenBackWhereTheKindGroupStood()
    {
        string written = RoundTrip(
            "<a:pPr><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:buClrTx/><a:buBlip><a:blip r:embed=\"rId7\"/></a:buBlip><a:tabLst><a:tab pos=\"1\" algn=\"l\"/></a:tabLst></a:pPr>");

        Assert.IsTrue(Index(written, "<a:buClrTx") < Index(written, "<a:buBlip") && Index(written, "<a:buBlip") < Index(written, "<a:tabLst"), written);
        Assert.Contains("rId7", written);
    }

    [TestMethod]
    public void UnknownChildren_AreWrittenBackBetweenTheMappedChildrenWhereTheyStood()
    {
        string written = RoundTrip("<a:pPr><x:first/><a:lnSpc><a:spcPct val=\"100000\"/></a:lnSpc><a:buNone/><x:second/><a:tabLst/><x:third a=\"1\"/></a:pPr>");

        Assert.IsTrue(
            Index(written, "<x:first") < Index(written, "<a:lnSpc")
            && Index(written, "<a:lnSpc") < Index(written, "<a:buNone")
            && Index(written, "<a:buNone") < Index(written, "<x:second")
            && Index(written, "<x:second") < Index(written, "<a:tabLst")
            && Index(written, "<a:tabLst") < Index(written, "<x:third"),
            written);
    }

    [TestMethod]
    public void UnknownDrawingMlChild_IsWrittenBack()
    {
        string written = RoundTrip("<a:pPr><a:buSomething val=\"1\"/></a:pPr>");

        Assert.Contains("<a:buSomething", written);
    }

    [TestMethod]
    public void PreservedContent_BehindARemovedChild_IsStillWritten()
    {
        ParagraphProperties source = Read("<a:pPr><a:lnSpc><a:spcPct val=\"100000\"/></a:lnSpc><a:buNone/><x:late/></a:pPr>");
        source.LineSpacing = null;
        source.Bullet = null;

        Assert.AreEqual("<a:pPr><x:late /></a:pPr>", Write(source).Replace("<x:late/>", "<x:late />", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ExtensionList_IsWrittenLast()
    {
        string written = RoundTrip("<a:pPr><a:buNone/><x:between/>" + ExtLst + "</a:pPr>");

        Assert.IsTrue(Index(written, "<a:buNone") < Index(written, "<x:between") && Index(written, "<x:between") < Index(written, "<a:extLst"), written);
        Assert.IsTrue(written.EndsWith("</a:extLst></a:pPr>", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void UnknownAttributes_AreWrittenAfterTheKnownOnes()
    {
        string written = RoundTrip("<a:pPr algn=\"ctr\" dirty=\"0\" x:note=\"n\" marL=\"5\" />");

        Assert.IsTrue(written.StartsWith("<a:pPr marL=\"5\" algn=\"ctr\" dirty=\"0\" ", StringComparison.Ordinal), written);
        Assert.Contains("note=\"n\"", written);
    }

    [TestMethod]
    public void WithoutAnEmitter_PreservedContentIsDropped_AndTheKnownContentIsWritten()
    {
        ParagraphProperties source = Read("<a:pPr foo=\"1\" algn=\"r\"><x:extra/><a:buNone/><a:buSomething/>" + ExtLst + "</a:pPr>");
        Assert.IsTrue(source.HasPreserved);

        Assert.AreEqual("<a:pPr algn=\"r\"><a:buNone /></a:pPr>", Write(source, withEmitter: false));
    }

    // ---- round trips of the reader fixtures (T11.02.03) ----------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:pPr />")]
    [DataRow("<a:pPr marL=\"342900\" marR=\"12700\" lvl=\"2\" indent=\"-285750\" algn=\"ctr\" defTabSz=\"457200\" rtl=\"0\" eaLnBrk=\"1\" fontAlgn=\"base\" latinLnBrk=\"0\" hangingPunct=\"1\" />")]
    [DataRow("<a:pPr><a:lnSpc><a:spcPct val=\"90000\" /></a:lnSpc><a:spcBef><a:spcPts val=\"1200\" /></a:spcBef><a:spcAft><a:spcPct val=\"0\" /></a:spcAft></a:pPr>")]
    [DataRow("<a:pPr><a:buClr><a:srgbClr val=\"FF0000\" /></a:buClr><a:buSzPts val=\"1400\" /><a:buFont typeface=\"Arial\" panose=\"020B0604020202020204\" pitchFamily=\"34\" charset=\"0\" /><a:buChar char=\"-\" /></a:pPr>")]
    [DataRow("<a:pPr><a:buClrTx /><a:buSzTx /><a:buFontTx /><a:buAutoNum type=\"arabicPeriod\" startAt=\"4\" /></a:pPr>")]
    [DataRow("<a:pPr><a:buNone /><a:tabLst><a:tab pos=\"914400\" algn=\"dec\" /></a:tabLst></a:pPr>")]
    [DataRow("<a:lvl4pPr marL=\"1600200\" lvl=\"3\" indent=\"-228600\"><a:buChar char=\"&#x2022;\" /></a:lvl4pPr>")]
    [DataRow("<a:defPPr><a:buNone /></a:defPPr>")]
    public void CanonicalFixtures_WriteBackToTheSameText(string fixture)
    {
        // The framework writer writes a character as UTF-8 and not as a character reference, so the reference of the fixture is compared as the character.
        string expected = fixture.Replace("&#x2022;", "•", StringComparison.Ordinal);

        Assert.AreEqual(expected, RoundTrip(fixture));
    }

    [TestMethod]
    public void TheSameModel_WritesTheSameBytes()
    {
        ParagraphProperties source = Read("<a:pPr algn=\"r\" x:n=\"1\"><a:buNone/><x:late/>" + ExtLst + "</a:pPr>");

        Assert.AreEqual(Write(source), Write(source));
    }

    [TestMethod]
    public void Write_RejectsNullArguments()
    {
        var sink = new RecordingDiagnosticsSink();
        _ = TextPropertiesWriteHarness.Run(
            (writer, emitter, scope) =>
            {
                Assert.IsNotNull(emitter);
                var source = new ParagraphProperties();
                string part = TextPropertiesWriteHarness.PartName;
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesWriter.Write(null!, scope, part, "pPr", source));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesWriter.Write(writer, null!, part, "pPr", source));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesWriter.Write(writer, scope, null!, "pPr", source));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesWriter.Write(writer, scope, part, null!, source));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesWriter.Write(writer, scope, part, "pPr", null!));
                _ = Assert.ThrowsExactly<ArgumentNullException>(() => ParagraphPropertiesWriter.Write(writer, scope, part, "pPr", source, prefix: null!));
            },
            sink);
    }
}
