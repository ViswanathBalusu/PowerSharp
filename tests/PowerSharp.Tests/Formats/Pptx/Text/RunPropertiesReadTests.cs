// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the reader of <c>a:rPr</c>, <c>a:defRPr</c> and <c>a:endParaRPr</c> (<see cref="RunPropertiesReader"/>, T11.02.05, SR-TXT-080 to SR-TXT-093, SR-TXT-096, SR-TXT-098 to SR-TXT-103).
/// The documents are written by hand; the expected values are worked out from the attribute definitions of ECMA-376 Part 1 section 21.1.2.3.9 (1/100 point for sizes, spacing and
/// kerning, 1/1,000 percent for the baseline, byte values for <c>charset</c> and <c>pitchFamily</c>) and from spec 11 section 5.3, not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-080")]
[Requirement("SR-TXT-081")]
[Requirement("SR-TXT-082")]
[Requirement("SR-TXT-084")]
[Requirement("SR-TXT-090")]
[Requirement("SR-TXT-092")]
[Requirement("SR-TXT-096")]
[Requirement("SR-TXT-098")]
[Requirement("SR-TXT-099")]
[Requirement("SR-TXT-100")]
[Requirement("SR-TXT-101")]
[Requirement("SR-TXT-102")]
[Requirement("SR-TXT-103")]
public sealed class RunPropertiesReadTests
{
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";

    private static RelationshipHyperlinkHost NewHost(Action<RelationshipCollection>? relationships = null)
    {
        var collection = new RelationshipCollection(PartName.Parse(TextReadHarness.PartName));
        relationships?.Invoke(collection);
        return new RelationshipHyperlinkHost(collection);
    }

    private static RunProperties Read(string rPr, ConformanceClass conformance = ConformanceClass.Transitional, Action<RelationshipCollection>? relationships = null)
    {
        using TextReadHarness harness = new(rPr, conformance);
        var target = new RunProperties();
        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(relationships), harness.Recorder);
        harness.Finish();
        harness.Sink.AssertNone();
        return target;
    }

    // ---- attributes -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EmptyRPr_DeclaresNothing()
    {
        RunProperties target = Read("<a:rPr/>");

        Assert.IsNull(target.Kumimoji);
        Assert.IsNull(target.Language);
        Assert.IsNull(target.AlternateLanguage);
        Assert.IsNull(target.Size);
        Assert.IsNull(target.Bold);
        Assert.IsNull(target.Italic);
        Assert.IsNull(target.Underline);
        Assert.IsNull(target.Strike);
        Assert.IsNull(target.KerningMinSize);
        Assert.IsNull(target.Caps);
        Assert.IsNull(target.Spacing);
        Assert.IsNull(target.NormalizeHeight);
        Assert.IsNull(target.Baseline);
        Assert.IsNull(target.NoProof);
        Assert.IsNull(target.Dirty);
        Assert.IsNull(target.SpellingError);
        Assert.IsNull(target.SmartTagClean);
        Assert.IsNull(target.SmartTagId);
        Assert.IsNull(target.Bookmark);
        Assert.IsNull(target.Latin);
        Assert.IsNull(target.EastAsian);
        Assert.IsNull(target.ComplexScript);
        Assert.IsNull(target.Symbol);
        Assert.IsNull(target.Highlight);
        Assert.IsNull(target.ClickHyperlink);
        Assert.IsNull(target.HoverHyperlink);
        Assert.IsNull(target.RightToLeft);
        Assert.IsFalse(target.HasPreserved);

        // The schema defaults are the effective values, not declared ones.
        Assert.IsTrue(target.EffectiveDirty);
        Assert.IsFalse(target.EffectiveSpellingError);
        Assert.IsTrue(target.EffectiveSmartTagClean);
        Assert.AreEqual(0u, target.EffectiveSmartTagId);
    }

    [TestMethod]
    public void All19Attributes_AreRead()
    {
        RunProperties target = Read(
            "<a:rPr kumimoji=\"1\" lang=\"en-US\" altLang=\"ja-JP\" sz=\"2400\" b=\"1\" i=\"0\" u=\"dbl\" strike=\"sngStrike\" kern=\"1200\" cap=\"small\" spc=\"-150\" "
            + "normalizeH=\"true\" baseline=\"30000\" noProof=\"1\" dirty=\"0\" err=\"1\" smtClean=\"0\" smtId=\"7\" bmk=\"_GoBack\"/>");

        Assert.AreEqual(true, target.Kumimoji);
        Assert.AreEqual("en-US", target.Language);
        Assert.AreEqual("ja-JP", target.AlternateLanguage);
        Assert.AreEqual(2400, target.Size!.Value.ToCentipoints());
        Assert.AreEqual(304_800, target.Size!.Value.Emu);
        Assert.AreEqual(true, target.Bold);
        Assert.AreEqual(false, target.Italic);
        Assert.AreEqual(TextUnderline.Double, target.Underline);
        Assert.AreEqual(TextStrike.Single, target.Strike);
        Assert.AreEqual(1200, target.KerningMinSize!.Value.ToCentipoints());
        Assert.AreEqual(TextCaps.Small, target.Caps);
        Assert.AreEqual(-150, target.Spacing!.Value.ToCentipoints());
        Assert.AreEqual(-19_050, target.Spacing!.Value.Emu);
        Assert.AreEqual(true, target.NormalizeHeight);
        Assert.AreEqual(30_000, target.Baseline!.Value.Units);
        Assert.AreEqual(true, target.NoProof);
        Assert.AreEqual(false, target.Dirty);
        Assert.AreEqual(true, target.SpellingError);
        Assert.AreEqual(false, target.SmartTagClean);
        Assert.AreEqual(7u, target.SmartTagId);
        Assert.AreEqual("_GoBack", target.Bookmark);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("false", false)]
    [DataRow("1", true)]
    [DataRow("0", false)]
    public void Booleans_AreReadAsXsdBoolean(string text, bool expected)
    {
        RunProperties target = Read(
            "<a:rPr kumimoji=\"" + text + "\" b=\"" + text + "\" i=\"" + text + "\" normalizeH=\"" + text + "\" noProof=\"" + text + "\" dirty=\"" + text + "\" err=\"" + text
            + "\" smtClean=\"" + text + "\"/>");

        Assert.AreEqual(expected, target.Kumimoji);
        Assert.AreEqual(expected, target.Bold);
        Assert.AreEqual(expected, target.Italic);
        Assert.AreEqual(expected, target.NormalizeHeight);
        Assert.AreEqual(expected, target.NoProof);
        Assert.AreEqual(expected, target.Dirty);
        Assert.AreEqual(expected, target.SpellingError);
        Assert.AreEqual(expected, target.SmartTagClean);
    }

    [TestMethod]
    public void InvalidBoolean_IsReportedAndLeftUndeclared()
    {
        using TextReadHarness harness = new("<a:rPr b=\"maybe\" i=\"1\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.IsNull(target.Bold);
        Assert.AreEqual(true, target.Italic);
        _ = harness.Sink.Only("PS0414");
    }

    [TestMethod]
    [DataRow("none", TextUnderline.None)]
    [DataRow("words", TextUnderline.Words)]
    [DataRow("sng", TextUnderline.Single)]
    [DataRow("dbl", TextUnderline.Double)]
    [DataRow("heavy", TextUnderline.Heavy)]
    [DataRow("dotted", TextUnderline.Dotted)]
    [DataRow("dottedHeavy", TextUnderline.DottedHeavy)]
    [DataRow("dash", TextUnderline.Dash)]
    [DataRow("dashHeavy", TextUnderline.DashHeavy)]
    [DataRow("dashLong", TextUnderline.DashLong)]
    [DataRow("dashLongHeavy", TextUnderline.DashLongHeavy)]
    [DataRow("dotDash", TextUnderline.DotDash)]
    [DataRow("dotDashHeavy", TextUnderline.DotDashHeavy)]
    [DataRow("dotDotDash", TextUnderline.DotDotDash)]
    [DataRow("dotDotDashHeavy", TextUnderline.DotDotDashHeavy)]
    [DataRow("wavy", TextUnderline.Wavy)]
    [DataRow("wavyHeavy", TextUnderline.WavyHeavy)]
    [DataRow("wavyDbl", TextUnderline.WavyDouble)]
    public void Underline_ReadsEverySchemaToken(string token, TextUnderline expected)
    {
        RunProperties target = Read("<a:rPr u=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.Underline);
        Assert.IsNull(target.UnderlineRawToken);
    }

    [TestMethod]
    [DataRow("noStrike", TextStrike.None)]
    [DataRow("sngStrike", TextStrike.Single)]
    [DataRow("dblStrike", TextStrike.Double)]
    public void Strike_ReadsEverySchemaToken(string token, TextStrike expected)
    {
        RunProperties target = Read("<a:rPr strike=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.Strike);
        Assert.IsNull(target.StrikeRawToken);
    }

    [TestMethod]
    [DataRow("none", TextCaps.None)]
    [DataRow("small", TextCaps.Small)]
    [DataRow("all", TextCaps.All)]
    public void Caps_ReadsEverySchemaToken(string token, TextCaps expected)
    {
        RunProperties target = Read("<a:rPr cap=\"" + token + "\"/>");

        Assert.AreEqual(expected, target.Caps);
        Assert.IsNull(target.CapsRawToken);
    }

    [TestMethod]
    public void UnknownTokens_AreKeptWithTheirTokenAndReportedWithPs1103()
    {
        using TextReadHarness harness = new("<a:rPr u=\"squiggle\" strike=\"tripleStrike\" cap=\"ALL\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(TextUnderline.Unknown, target.Underline);
        Assert.AreEqual("squiggle", target.UnderlineRawToken);
        Assert.AreEqual(TextStrike.Unknown, target.Strike);
        Assert.AreEqual("tripleStrike", target.StrikeRawToken);
        Assert.AreEqual(TextCaps.Unknown, target.Caps);
        Assert.AreEqual("ALL", target.CapsRawToken);
        Assert.AreEqual(3, harness.Sink.With("PS1103").Count);
    }

    [TestMethod]
    public void EmptyToken_IsReportedAndLeftUndeclared()
    {
        using TextReadHarness harness = new("<a:rPr u=\"\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.IsNull(target.Underline);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    [DataRow("en-US")]
    [DataRow("EN-us")]
    [DataRow("zh-Hans-CN")]
    [DataRow("en_US")]
    [DataRow("0409")]
    [DataRow("")]
    public void Languages_AreKeptVerbatim(string text)
    {
        RunProperties target = Read("<a:rPr lang=\"" + text + "\" altLang=\"" + text + "\"/>");

        Assert.AreEqual(text, target.Language);
        Assert.AreEqual(text, target.AlternateLanguage);
    }

    [TestMethod]
    public void Bookmark_IsKeptVerbatim()
    {
        RunProperties target = Read("<a:rPr bmk=\"  Mark_x005F_1 \"/>");

        Assert.AreEqual("  Mark_x005F_1 ", target.Bookmark);
    }

    [TestMethod]
    [DataRow("100", 100)]
    [DataRow("1800", 1800)]
    [DataRow("400000", 400_000)]
    public void Size_ReadsTheRangeOfTheType(string text, int centipoints)
    {
        RunProperties target = Read("<a:rPr sz=\"" + text + "\"/>");

        Assert.AreEqual(centipoints, target.Size!.Value.ToCentipoints());
    }

    [TestMethod]
    [DataRow("99", 100)]
    [DataRow("0", 100)]
    [DataRow("-5", 100)]
    [DataRow("400001", 400_000)]
    [DataRow("999999999", 400_000)]
    public void Size_OutOfRange_IsClampedWithPs1103(string text, int expected)
    {
        using TextReadHarness harness = new("<a:rPr sz=\"" + text + "\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(expected, target.Size!.Value.ToCentipoints());
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Size_NotANumber_IsReportedAndLeftUndeclared()
    {
        using TextReadHarness harness = new("<a:rPr sz=\"big\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.IsNull(target.Size);
        Assert.IsGreaterThan(0, harness.Sink.Count);
    }

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("1200", 1200)]
    [DataRow("400000", 400_000)]
    public void Kern_ReadsTheRangeOfTheType(string text, int centipoints)
    {
        RunProperties target = Read("<a:rPr kern=\"" + text + "\"/>");

        Assert.AreEqual(centipoints, target.KerningMinSize!.Value.ToCentipoints());
    }

    [TestMethod]
    [DataRow("-1", 0)]
    [DataRow("400001", 400_000)]
    public void Kern_OutOfRange_IsClampedWithPs1103(string text, int expected)
    {
        using TextReadHarness harness = new("<a:rPr kern=\"" + text + "\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(expected, target.KerningMinSize!.Value.ToCentipoints());
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("-400000", -400_000)]
    [DataRow("400000", 400_000)]
    [DataRow("300", 300)]
    [DataRow("2pt", 200)]
    [DataRow("-0.5pt", -50)]
    public void Spacing_ReadsIntegersAndUniversalMeasures(string text, int centipoints)
    {
        RunProperties target = Read("<a:rPr spc=\"" + text + "\"/>");

        Assert.AreEqual(centipoints, target.Spacing!.Value.ToCentipoints());
    }

    [TestMethod]
    [DataRow("-400001", -400_000)]
    [DataRow("400001", 400_000)]
    public void Spacing_OutOfRange_IsClampedWithPs1103(string text, int expected)
    {
        using TextReadHarness harness = new("<a:rPr spc=\"" + text + "\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(expected, target.Spacing!.Value.ToCentipoints());
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("30000", 30_000)]
    [DataRow("-25000", -25_000)]
    [DataRow("-25%", -25_000)]
    [DataRow("12.5%", 12_500)]
    public void Baseline_ReadsIntegerAndPercentForms(string text, int units)
    {
        RunProperties target = Read("<a:rPr baseline=\"" + text + "\"/>");

        Assert.AreEqual(units, target.Baseline!.Value.Units);
    }

    [TestMethod]
    public void Baseline_BeyondTheSetterRange_IsKeptAsTheFileHoldsIt()
    {
        // FR-TXT-084: readers keep any ST_Percentage even though the setter accepts -100 % to 100 %.
        RunProperties target = Read("<a:rPr baseline=\"250000\"/>");

        Assert.AreEqual(250_000, target.Baseline!.Value.Units);
    }

    [TestMethod]
    [DataRow("0", 0u)]
    [DataRow("4294967295", 4_294_967_295u)]
    [DataRow("2147483648", 2_147_483_648u)]
    public void SmtId_ReadsTheRangeOfUnsignedInt(string text, uint expected)
    {
        RunProperties target = Read("<a:rPr smtId=\"" + text + "\"/>");

        Assert.AreEqual(expected, target.SmartTagId);
    }

    [TestMethod]
    [DataRow("-1", 0u)]
    [DataRow("4294967296", 4_294_967_295u)]
    public void SmtId_OutOfRange_IsClampedWithPs1103(string text, uint expected)
    {
        using TextReadHarness harness = new("<a:rPr smtId=\"" + text + "\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(expected, target.SmartTagId);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- highlight --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Highlight_ReadsTheColourChoiceWithItsTransforms()
    {
        RunProperties target = Read("<a:rPr><a:highlight><a:srgbClr val=\"FFFF00\"><a:alpha val=\"50000\"/></a:srgbClr></a:highlight></a:rPr>");

        ColorSpec color = target.Highlight!;
        Assert.AreEqual(ColorKind.Srgb, color.Kind);
        Assert.AreEqual(new Rgb24(0xFF, 0xFF, 0x00), color.Srgb);
        Assert.AreEqual(1, color.Transforms.Count);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    public void Highlight_SchemeColour_IsRead()
    {
        RunProperties target = Read("<a:rPr><a:highlight><a:schemeClr val=\"accent2\"/></a:highlight></a:rPr>");

        Assert.AreEqual(ColorKind.Scheme, target.Highlight!.Kind);
        Assert.AreEqual(SchemeColor.Accent2, target.Highlight!.Scheme);
    }

    [TestMethod]
    public void Highlight_Empty_DeclaresNothingWithPs1103()
    {
        using TextReadHarness harness = new("<a:rPr><a:highlight/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.IsNull(target.Highlight);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Highlight_Repeated_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new(
            "<a:rPr><a:highlight><a:srgbClr val=\"FF0000\"/></a:highlight><a:highlight><a:srgbClr val=\"00FF00\"/></a:highlight></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(new Rgb24(0xFF, 0, 0), target.Highlight!.Srgb);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- fonts ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void FourFonts_AreReadIntoTheirSlots()
    {
        RunProperties target = Read(
            "<a:rPr><a:latin typeface=\"Calibri\" panose=\"020F0502020204030204\" pitchFamily=\"34\" charset=\"0\"/><a:ea typeface=\"MS Gothic\" pitchFamily=\"49\" charset=\"128\"/>"
            + "<a:cs typeface=\"Arial\"/><a:sym typeface=\"Wingdings\" charset=\"2\"/></a:rPr>");

        TextFont latin = target.Latin!;
        Assert.AreEqual("Calibri", latin.Typeface);
        Assert.AreEqual("020F0502020204030204", latin.Panose);
        Assert.AreEqual((byte)34, latin.PitchFamily);
        Assert.AreEqual((byte)0, latin.Charset);
        TextFont eastAsian = target.EastAsian!;
        Assert.AreEqual("MS Gothic", eastAsian.Typeface);
        Assert.IsNull(eastAsian.Panose);
        Assert.AreEqual((byte)49, eastAsian.PitchFamily);
        Assert.AreEqual((byte)128, eastAsian.Charset);
        TextFont complexScript = target.ComplexScript!;
        Assert.AreEqual("Arial", complexScript.Typeface);
        Assert.IsNull(complexScript.PitchFamily);
        Assert.IsNull(complexScript.Charset);
        TextFont symbol = target.Symbol!;
        Assert.AreEqual("Wingdings", symbol.Typeface);
        Assert.AreEqual((byte)2, symbol.Charset);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    [DataRow("-122", (byte)134)]
    [DataRow("-128", (byte)128)]
    [DataRow("-1", (byte)255)]
    [DataRow("127", (byte)127)]
    [DataRow("255", (byte)255)]
    public void CharsetAndPitchFamily_NegativeValuesGet256Added(string text, byte expected)
    {
        RunProperties target = Read("<a:rPr><a:latin typeface=\"x\" charset=\"" + text + "\" pitchFamily=\"" + text + "\"/></a:rPr>");

        Assert.AreEqual(expected, target.Latin!.Charset);
        Assert.AreEqual(expected, target.Latin!.PitchFamily);
    }

    [TestMethod]
    [DataRow("-129")]
    [DataRow("256")]
    public void CharsetOutOfByteRange_IsIgnoredWithPs1103(string text)
    {
        using TextReadHarness harness = new("<a:rPr><a:latin typeface=\"x\" charset=\"" + text + "\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual("x", target.Latin!.Typeface);
        Assert.IsNull(target.Latin!.Charset);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void FontWithoutTypeface_ReadsAsEmptyWithPs1103()
    {
        using TextReadHarness harness = new("<a:rPr><a:ea charset=\"-122\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(string.Empty, target.EastAsian!.Typeface);
        Assert.AreEqual((byte)134, target.EastAsian!.Charset);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void Font_WithMalformedPanose_IsIgnoredWithPs1103()
    {
        using TextReadHarness harness = new("<a:rPr><a:latin typeface=\"x\" panose=\"123\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.IsNull(target.Latin!.Panose);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void ThemeFontReference_IsRecognised()
    {
        RunProperties target = Read("<a:rPr><a:latin typeface=\"+mj-lt\"/><a:ea typeface=\"+mn-ea\"/></a:rPr>");

        Assert.AreEqual(ThemeFontRef.MajorLatin, target.Latin!.ThemeReference);
        Assert.AreEqual(ThemeFontRef.MinorEastAsian, target.EastAsian!.ThemeReference);
    }

    [TestMethod]
    public void Font_Repeated_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:rPr><a:latin typeface=\"First\"/><a:latin typeface=\"Second\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual("First", target.Latin!.Typeface);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- right to left ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Rtl_WithoutVal_IsTrue()
    {
        RunProperties target = Read("<a:rPr><a:rtl/></a:rPr>");

        Assert.AreEqual(true, target.RightToLeft);
    }

    [TestMethod]
    [DataRow("1", true)]
    [DataRow("true", true)]
    [DataRow("0", false)]
    [DataRow("false", false)]
    public void Rtl_WithVal_IsRead(string text, bool expected)
    {
        RunProperties target = Read("<a:rPr><a:rtl val=\"" + text + "\"/></a:rPr>");

        Assert.AreEqual(expected, target.RightToLeft);
    }

    [TestMethod]
    public void Rtl_WithAnInvalidVal_DeclaresNothingAndIsReported()
    {
        using TextReadHarness harness = new("<a:rPr><a:rtl val=\"sideways\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.IsNull(target.RightToLeft);
        _ = harness.Sink.Only("PS0414");
    }

    [TestMethod]
    public void Rtl_Repeated_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new("<a:rPr><a:rtl val=\"0\"/><a:rtl/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(false, target.RightToLeft);
        _ = harness.Sink.Only("PS1103");
    }

    // ---- hyperlinks -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void HlinkClickAndMouseOver_AreReadThroughTheHyperlinkMapping()
    {
        RunProperties target = Read(
            "<a:rPr><a:hlinkClick r:id=\"rId1\" tooltip=\"Go\"/><a:hlinkMouseOver r:id=\"rId2\"/></a:rPr>",
            relationships: relationships =>
            {
                _ = relationships.Add(HyperlinkType, "https://example.org/click", TargetMode.External, "rId1");
                _ = relationships.Add(HyperlinkType, "https://example.org/hover", TargetMode.External, "rId2");
            });

        Hyperlink click = target.ClickHyperlink!;
        Assert.AreEqual(HyperlinkActionType.Url, click.ActionType);
        Assert.AreEqual("https://example.org/click", click.Url);
        Assert.AreEqual("Go", click.Tooltip);
        Hyperlink hover = target.HoverHyperlink!;
        Assert.AreEqual(HyperlinkActionType.Url, hover.ActionType);
        Assert.AreEqual("https://example.org/hover", hover.Url);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    public void HlinkClick_ActionWithoutRelationship_IsRead()
    {
        RunProperties target = Read("<a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\"/></a:rPr>");

        Assert.AreEqual(HyperlinkActionType.NextSlide, target.ClickHyperlink!.ActionType);
        Assert.IsNull(target.HoverHyperlink);
    }

    [TestMethod]
    public void HlinkClick_ExtensionsTheMappingDoesNotModel_AreReturnedToTheCaller()
    {
        using TextReadHarness harness = new(
            "<a:rPr><a:hlinkClick r:id=\"rId1\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:data v=\"1\"/></a:ext></a:extLst></a:hlinkClick>"
            + "<a:hlinkMouseOver r:id=\"rId1\"><a:extLst><a:ext uri=\"{AAAAAAAA-2222-3333-4444-555555555555}\"><x:hover/></a:ext></a:extLst></a:hlinkMouseOver></a:rPr>");
        var target = new RunProperties();
        RelationshipHyperlinkHost host = NewHost(relationships => _ = relationships.Add(HyperlinkType, "https://example.org/", TargetMode.External, "rId1"));

        RunPropertiesReadResult result = RunPropertiesReader.Read(harness.Context, harness.Reader, target, host, harness.Recorder);

        Assert.AreEqual(1, result.ClickExtensions.Length);
        Assert.Contains("{11111111-2222-3333-4444-555555555555}", result.ClickExtensions[0]);
        Assert.Contains("x:data", result.ClickExtensions[0]);
        Assert.AreEqual(1, result.HoverExtensions.Length);
        Assert.Contains("x:hover", result.HoverExtensions[0]);
        Assert.AreEqual("https://example.org/", target.ClickHyperlink!.Url);
    }

    [TestMethod]
    public void HlinkClick_WithoutExtensions_ReturnsNone()
    {
        using TextReadHarness harness = new("<a:rPr><a:hlinkClick r:id=\"\"/></a:rPr>");

        RunPropertiesReadResult result = RunPropertiesReader.Read(harness.Context, harness.Reader, new RunProperties(), NewHost(), harness.Recorder);

        Assert.AreEqual(0, result.ClickExtensions.Length);
        Assert.AreEqual(0, result.HoverExtensions.Length);
    }

    [TestMethod]
    public void HlinkClick_Repeated_KeepsTheFirstAndReportsPs1103()
    {
        using TextReadHarness harness = new(
            "<a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=lastslide\"/><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=firstslide\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);

        Assert.AreEqual(HyperlinkActionType.LastSlide, target.ClickHyperlink!.ActionType);
        _ = harness.Sink.Only("PS1103");
    }

    [TestMethod]
    public void HlinkHover_IsNotATextElement_AndIsKeptAsRawXml()
    {
        // In text the hover element is a:hlinkMouseOver; a:hlinkHover belongs to p:cNvPr.
        using TextReadHarness harness = new("<a:rPr><a:hlinkHover r:id=\"\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);
        harness.Finish();

        Assert.IsNull(target.HoverHyperlink);
        Assert.AreEqual("Element a:hlinkHover BeforeChild(0)", TextReadHarness.Describe(target.Preserved.Single()));
    }

    // ---- children kept until E10 maps them -------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:ln>", "a:ln")]
    [DataRow("<a:noFill/>", "a:noFill")]
    [DataRow("<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>", "a:solidFill")]
    [DataRow("<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs></a:gsLst></a:gradFill>", "a:gradFill")]
    [DataRow("<a:blipFill><a:blip r:embed=\"rId9\"/></a:blipFill>", "a:blipFill")]
    [DataRow("<a:pattFill prst=\"pct5\"/>", "a:pattFill")]
    [DataRow("<a:grpFill/>", "a:grpFill")]
    [DataRow("<a:effectLst><a:glow rad=\"63500\"/></a:effectLst>", "a:effectLst")]
    [DataRow("<a:effectDag/>", "a:effectDag")]
    [DataRow("<a:uLnTx/>", "a:uLnTx")]
    [DataRow("<a:uLn w=\"9525\"/>", "a:uLn")]
    [DataRow("<a:uFillTx/>", "a:uFillTx")]
    [DataRow("<a:uFill><a:solidFill><a:srgbClr val=\"00B050\"/></a:solidFill></a:uFill>", "a:uFill")]
    public void LineFillEffectAndUnderlineChildren_AreKeptInPlaceAsRawXml(string child, string name)
    {
        using TextReadHarness harness = new("<a:rPr>" + child + "</a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);
        harness.Finish();

        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual("Element " + name + " BeforeChild(0)", TextReadHarness.Describe(payload));
        Assert.Contains(name.Substring(2), payload.Text!);
        harness.Sink.AssertNone();
    }

    [TestMethod]
    public void PreservedChildren_AreAnchoredByTheMappedChildrenBeforeThem()
    {
        using TextReadHarness harness = new(
            "<a:rPr><a:ln/><a:solidFill/><a:highlight><a:srgbClr val=\"FFFF00\"/></a:highlight><a:uLnTx/><a:latin typeface=\"A\"/><a:uFillTx/><x:extra/><a:rtl/><a:effectLst/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);
        harness.Finish();

        // Mapped children: highlight (child 2), latin (4), rtl (7).
        Assert.AreEqual(
            "Element a:ln BeforeChild(0)|Element a:solidFill BeforeChild(0)|Element a:uLnTx BeforeChild(1)|Element a:uFillTx BeforeChild(2)|Element x:extra BeforeChild(2)|Element a:effectLst BeforeChild(3)",
            string.Join("|", TextReadHarness.Describe(target.Preserved)));
        Assert.IsNotNull(target.Highlight);
        Assert.AreEqual("A", target.Latin!.Typeface);
        Assert.AreEqual(true, target.RightToLeft);
    }

    [TestMethod]
    public void ChildrenInAnyOrder_AreAllRead()
    {
        RunProperties target = Read("<a:rPr><a:rtl/><a:sym typeface=\"S\"/><a:latin typeface=\"L\"/><a:highlight><a:srgbClr val=\"010203\"/></a:highlight></a:rPr>");

        Assert.AreEqual(true, target.RightToLeft);
        Assert.AreEqual("S", target.Symbol!.Typeface);
        Assert.AreEqual("L", target.Latin!.Typeface);
        Assert.AreEqual(new Rgb24(1, 2, 3), target.Highlight!.Srgb);
    }

    // ---- preservation -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ExtLst_IsKeptAtTheExtensionListAnchor()
    {
        using TextReadHarness harness = new(
            "<a:rPr><a:latin typeface=\"A\"/><a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);
        harness.Finish();

        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual(PreservedKind.Extension, payload.Kind);
        Assert.AreEqual(PreservedAnchor.ExtensionList, payload.Anchor);
        Assert.AreEqual("A", target.Latin!.Typeface);
    }

    [TestMethod]
    public void UnknownChildren_AreKeptInPlace()
    {
        using TextReadHarness harness = new("<a:rPr><x:first/><a:latin typeface=\"A\"/><a:unknownThing val=\"1\"/><x:third a=\"1\"/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);
        harness.Finish();

        Assert.AreEqual(
            "Element x:first BeforeChild(0)|Element a:unknownThing BeforeChild(1)|Element x:third BeforeChild(1)",
            string.Join("|", TextReadHarness.Describe(target.Preserved)));
    }

    [TestMethod]
    public void UnknownAttributes_AreKeptAtTheAttributesAnchor_AndTheNineteenKnownOnesAreNot()
    {
        using TextReadHarness harness = new(
            "<a:rPr kumimoji=\"0\" lang=\"en-US\" altLang=\"de-DE\" sz=\"1800\" b=\"0\" i=\"0\" u=\"none\" strike=\"noStrike\" kern=\"0\" cap=\"none\" spc=\"0\" normalizeH=\"0\" baseline=\"0\" "
            + "noProof=\"0\" dirty=\"0\" err=\"0\" smtClean=\"0\" smtId=\"0\" bmk=\"m\" x:note=\"n\" extra=\"e\"/>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost(), harness.Recorder);
        harness.Finish();

        PreservedPayload[] payloads = [.. target.Preserved];
        Assert.AreEqual(2, payloads.Length);
        Assert.IsTrue(payloads.All(static p => p.Kind == PreservedKind.Attribute && p.Anchor == PreservedAnchor.Attributes));
        Assert.AreEqual("note|extra", string.Join("|", payloads.Select(static p => p.LocalName)));
    }

    [TestMethod]
    public void WithoutARecorder_UnknownContentIsDropped_AndTheKnownContentIsRead()
    {
        using TextReadHarness harness = new("<a:rPr foo=\"1\" b=\"1\"><x:extra/><a:ln/><a:latin typeface=\"A\"/><a:extLst/></a:rPr>");
        var target = new RunProperties();

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, target, NewHost());

        Assert.AreEqual(true, target.Bold);
        Assert.AreEqual("A", target.Latin!.Typeface);
        Assert.IsFalse(target.HasPreserved);
    }

    // ---- the three element names, the seam, position, conformance and arguments ------------------------------------------------------

    [TestMethod]
    [DataRow("rPr")]
    [DataRow("defRPr")]
    [DataRow("endParaRPr")]
    public void TheSameReaderServesTheThreeElementNames(string name)
    {
        RunProperties target = Read("<a:" + name + " sz=\"1400\" b=\"1\"><a:latin typeface=\"Aptos\"/></a:" + name + ">");

        Assert.AreEqual(1400, target.Size!.Value.ToCentipoints());
        Assert.AreEqual(true, target.Bold);
        Assert.AreEqual("Aptos", target.Latin!.Typeface);
    }

    [TestMethod]
    public void CreateElementReader_FitsTheDefRPrSeamOfTheParagraphReader()
    {
        using TextReadHarness harness = new("<a:lvl1pPr algn=\"ctr\"><a:defRPr sz=\"2000\" i=\"1\"><a:hlinkClick r:id=\"rId1\"/></a:defRPr><x:extra/></a:lvl1pPr>");
        var target = new ParagraphProperties();
        RelationshipHyperlinkHost host = NewHost(relationships => _ = relationships.Add(HyperlinkType, "https://example.org/d", TargetMode.External, "rId1"));

        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, harness.Recorder, RunPropertiesReader.CreateElementReader(host));
        harness.Finish();

        Assert.AreEqual(TextAlignment.Center, target.Alignment);
        Assert.AreEqual(2000, target.DefaultRunProperties.Size!.Value.ToCentipoints());
        Assert.AreEqual(true, target.DefaultRunProperties.Italic);
        Assert.AreEqual("https://example.org/d", target.DefaultRunProperties.ClickHyperlink!.Url);
        Assert.AreEqual("Element x:extra BeforeChild(1)", string.Join("|", TextReadHarness.Describe(target.Preserved)));
        harness.Sink.AssertNone("PS1103");
    }

    [TestMethod]
    public void Read_LeavesTheReaderOnTheEndTag_OrOnTheStartTagOfAnEmptyElement()
    {
        using (TextReadHarness full = new("<a:rPr><a:rtl/></a:rPr><a:r/>"))
        {
            _ = RunPropertiesReader.Read(full.Context, full.Reader, new RunProperties(), NewHost(), full.Recorder);
            Assert.AreEqual("EndElement:rPr", full.Position());
            Assert.IsTrue(full.Reader.Read());
            Assert.AreEqual("Element:r", full.Position());
        }

        using (TextReadHarness empty = new("<a:rPr b=\"1\"/><a:r/>"))
        {
            _ = RunPropertiesReader.Read(empty.Context, empty.Reader, new RunProperties(), NewHost(), empty.Recorder);
            Assert.AreEqual("Element:rPr", empty.Position());
            Assert.IsTrue(empty.Reader.Read());
            Assert.AreEqual("Element:r", empty.Position());
        }
    }

    [TestMethod]
    public void Read_AfterHyperlinksAndFonts_LeavesTheReaderOnTheEndTag()
    {
        using TextReadHarness harness = new("<a:rPr><a:latin typeface=\"A\"/><a:hlinkClick r:id=\"\"><a:extLst/></a:hlinkClick><a:highlight><a:srgbClr val=\"000000\"/></a:highlight></a:rPr><a:r/>");

        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, new RunProperties(), NewHost(), harness.Recorder);

        Assert.AreEqual("EndElement:rPr", harness.Position());
        Assert.IsTrue(harness.Reader.Read());
        Assert.AreEqual("Element:r", harness.Position());
    }

    [TestMethod]
    public void StrictNamespace_ReadsWithTheSameMappingAndAcceptsPercentStrings()
    {
        RunProperties target = Read(
            "<a:rPr sz=\"1100\" baseline=\"-25%\" u=\"sng\"><a:latin typeface=\"A\" charset=\"-122\"/><a:highlight><a:srgbClr val=\"FF0000\"><a:lumMod val=\"50%\"/></a:srgbClr></a:highlight><a:rtl/></a:rPr>",
            ConformanceClass.Strict);

        Assert.AreEqual(1100, target.Size!.Value.ToCentipoints());
        Assert.AreEqual(-25_000, target.Baseline!.Value.Units);
        Assert.AreEqual(TextUnderline.Single, target.Underline);
        Assert.AreEqual((byte)134, target.Latin!.Charset);
        Assert.AreEqual(new Rgb24(0xFF, 0, 0), target.Highlight!.Srgb);
        Assert.AreEqual(true, target.RightToLeft);
    }

    [TestMethod]
    public void Read_RejectsBadArguments()
    {
        using TextReadHarness harness = new("<a:rPr/>");
        var target = new RunProperties();
        RelationshipHyperlinkHost host = NewHost();

        Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesReader.Read(null!, harness.Reader, target, host));
        Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesReader.Read(harness.Context, null!, target, host));
        Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesReader.Read(harness.Context, harness.Reader, null!, host));
        Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesReader.Read(harness.Context, harness.Reader, target, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesReader.CreateElementReader(null!));
    }

    [TestMethod]
    public void Read_OffAnElement_Throws()
    {
        using TextReadHarness harness = new("<a:rPr/>");
        _ = harness.Reader.Read();
        Assert.AreNotEqual(System.Xml.XmlNodeType.Element, harness.Reader.NodeType);

        Assert.ThrowsExactly<ArgumentException>(() => RunPropertiesReader.Read(harness.Context, harness.Reader, new RunProperties(), NewHost()));
    }

    [TestMethod]
    public void NoImmutableArrayDefaults_InTheResultOfAnEmptyElement()
    {
        using TextReadHarness harness = new("<a:rPr/>");

        RunPropertiesReadResult result = RunPropertiesReader.Read(harness.Context, harness.Reader, new RunProperties(), NewHost(), harness.Recorder);

        Assert.IsFalse(result.ClickExtensions.IsDefault);
        Assert.IsFalse(result.HoverExtensions.IsDefault);
        Assert.AreEqual(ImmutableArray<string>.Empty.Length, result.ClickExtensions.Length);
    }
}
