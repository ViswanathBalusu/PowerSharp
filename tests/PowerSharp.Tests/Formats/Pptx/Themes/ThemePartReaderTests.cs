// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>
/// Tests of the theme part reader (<see cref="ThemePartReader"/>, T08.01.05, SR-THM-001 to SR-THM-009, SR-THM-020). The theme XML is written by the team for these tests
/// (no value comes from an Office theme), and the expected values are worked out by hand from ECMA-376 Part 1 sections 20.1.4 and 20.1.6, spec 08 section 5.1 and the slot
/// table in the remarks of the reader: hexadecimal colors as written, <c>xsd:byte</c> values as the unsigned byte with the same bits (-122 + 256 = 134), and anchors as the
/// slot of the known child that follows the preserved content.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-THM-001")]
[Requirement("SR-THM-002")]
[Requirement("SR-THM-003")]
[Requirement("SR-THM-004")]
[Requirement("SR-THM-005")]
[Requirement("SR-THM-006")]
[Requirement("SR-THM-007")]
[Requirement("SR-THM-008")]
[Requirement("SR-THM-009")]
public sealed class ThemePartReaderTests
{
    private const string PartName = "/ppt/theme/theme1.xml";
    internal const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    internal const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    internal const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    internal const string X = "urn:test:x";
    internal const string Thm15 = "http://schemas.microsoft.com/office/thememl/2012/main";
    internal const string FamilyUri = "{05A4C25C-085E-4340-85A3-A5531E510DB2}";
    internal const string Roots = " xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\"";

    private static readonly Guid s_familyId = new("8f1c2a3b-4d5e-4f60-8a1b-2c3d4e5f6a7b");
    private static readonly Guid s_variantId = new("0a1b2c3d-4e5f-4061-8273-94a5b6c7d8e9");
    private static readonly string[] s_fillNames = ["solidFill", "gradFill", "pattFill"];
    private static readonly string[] s_lineWidths = ["9525", "19050", "28575"];
    private static readonly string[] s_backgroundNames = ["solidFill", "noFill", "blipFill"];
    private static readonly string[] s_themeAttributes = ["future=1", "note=kept"];

    // The twelve slots of a scheme in schema order, with colors chosen for these tests.
    internal const string TeamSlots =
        "<a:dk1><a:sysClr val=\"windowText\" lastClr=\"111111\"/></a:dk1>"
        + "<a:lt1><a:sysClr val=\"window\" lastClr=\"FEFEFE\"/></a:lt1>"
        + "<a:dk2><a:srgbClr val=\"203040\"/></a:dk2>"
        + "<a:lt2><a:srgbClr val=\"F0E0D0\"/></a:lt2>"
        + "<a:accent1><a:srgbClr val=\"A1B2C3\"/></a:accent1>"
        + "<a:accent2><a:srgbClr val=\"123456\"/></a:accent2>"
        + "<a:accent3><a:srgbClr val=\"654321\"/></a:accent3>"
        + "<a:accent4><a:srgbClr val=\"0F1E2D\"/></a:accent4>"
        + "<a:accent5><a:srgbClr val=\"3C4B5A\"/></a:accent5>"
        + "<a:accent6><a:srgbClr val=\"697887\"/></a:accent6>"
        + "<a:hlink><a:srgbClr val=\"2468AC\"/></a:hlink>"
        + "<a:folHlink><a:srgbClr val=\"13579B\"/></a:folHlink>";

    internal const string DarkSlots =
        "<a:dk1><a:srgbClr val=\"FAFAFA\"/></a:dk1>"
        + "<a:lt1><a:srgbClr val=\"0A0A0A\"/></a:lt1>"
        + "<a:dk2><a:srgbClr val=\"EEEEEE\"/></a:dk2>"
        + "<a:lt2><a:srgbClr val=\"222222\"/></a:lt2>"
        + "<a:accent1><a:srgbClr val=\"B1C2D3\"/></a:accent1>"
        + "<a:accent2><a:srgbClr val=\"223344\"/></a:accent2>"
        + "<a:accent3><a:srgbClr val=\"556677\"/></a:accent3>"
        + "<a:accent4><a:srgbClr val=\"8899AA\"/></a:accent4>"
        + "<a:accent5><a:srgbClr val=\"BBCCDD\"/></a:accent5>"
        + "<a:accent6><a:srgbClr val=\"334455\"/></a:accent6>"
        + "<a:hlink><a:srgbClr val=\"6688AA\"/></a:hlink>"
        + "<a:folHlink><a:srgbClr val=\"AA8866\"/></a:folHlink>";

    internal const string FontScheme =
        "<a:fontScheme name=\"Team Fonts\">"
        + "<a:majorFont>"
        + "<a:latin typeface=\"Heading Sans\" panose=\"020b0604020202020204\" pitchFamily=\"34\" charset=\"0\"/>"
        + "<a:ea typeface=\"\"/>"
        + "<a:cs typeface=\"Heading Naskh\" charset=\"-78\"/>"
        + "<a:font script=\"Jpan\" typeface=\"Heading JP\"/>"
        + "<a:font script=\"Viet\" typeface=\"Heading VN\"/>"
        + "<a:font script=\"Uigh\" typeface=\"Heading UG\"/>"
        + "<a:extLst><a:ext uri=\"{AAAAAAAA-1111-4111-8111-111111111111}\"><x:fontNote/></a:ext></a:extLst>"
        + "</a:majorFont>"
        + "<a:minorFont>"
        + "<a:latin typeface=\"Body Serif\"/>"
        + "<a:ea typeface=\"Body EA\" charset=\"-122\"/>"
        + "<a:cs typeface=\"\"/>"
        + "<a:font script=\"Hans\" typeface=\"Body SC\"/>"
        + "</a:minorFont>"
        + "</a:fontScheme>";

    internal const string FormatScheme =
        "<a:fmtScheme name=\"Team Formats\">"
        + "<a:fillStyleLst>"
        + "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>"
        + "<a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"phClr\"><a:tint val=\"50000\"/></a:schemeClr></a:gs>"
        + "<a:gs pos=\"100000\"><a:schemeClr val=\"phClr\"/></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>"
        + "<a:futureFill/>"
        + "<a:pattFill prst=\"pct5\"><a:fgClr><a:schemeClr val=\"phClr\"/></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\"/></a:bgClr></a:pattFill>"
        + "</a:fillStyleLst>"
        + "<a:lnStyleLst>"
        + "<a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln>"
        + "<a:ln w=\"19050\"/>"
        + "<a:ln w=\"28575\"/>"
        + "</a:lnStyleLst>"
        + "<a:effectStyleLst>"
        + "<a:effectStyle><a:effectLst/></a:effectStyle>"
        + "<a:effectStyle><a:effectLst/><a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:sp3d/></a:effectStyle>"
        + "<a:effectStyle><a:effectLst><a:outerShdw blurRad=\"40000\" dist=\"20000\" dir=\"5400000\"><a:srgbClr val=\"000000\"><a:alpha val=\"38000\"/></a:srgbClr></a:outerShdw></a:effectLst></a:effectStyle>"
        + "</a:effectStyleLst>"
        + "<a:bgFillStyleLst>"
        + "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>"
        + "<a:noFill/>"
        + "<a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>"
        + "</a:bgFillStyleLst>"
        + "</a:fmtScheme>";

    internal const string ObjectDefaults =
        "<a:objectDefaults>"
        + "<a:spDef><a:spPr/><a:bodyPr/><a:lstStyle/><a:style><a:lnRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:lnRef>"
        + "<a:fillRef idx=\"3\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
        + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></a:style></a:spDef>"
        + "<a:lnDef><a:spPr/><a:bodyPr/><a:lstStyle/></a:lnDef>"
        + "<a:txDef><a:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1\" cy=\"1\"/></a:xfrm></a:spPr><a:bodyPr wrap=\"none\"/><a:lstStyle/></a:txDef>"
        + "<a:extLst><a:ext uri=\"{DDDDDDDD-4444-4444-8444-444444444444}\"><x:defaultsNote/></a:ext></a:extLst>"
        + "</a:objectDefaults>";

    internal const string ColorMap =
        "<a:clrMap bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" "
        + "accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    // A theme with every element of spec 08 section 5.1, and unknown content at several places.
    private static readonly string s_fullTheme =
        "<a:theme" + Roots + " name=\"Team Theme\" future=\"1\" x:note=\"kept\">"
        + "<a:themeElements>"
        + "<a:futureElement/>"
        + "<a:clrScheme name=\"Team Colors\">" + TeamSlots
        + "<a:extLst><a:ext uri=\"{BBBBBBBB-2222-4222-8222-222222222222}\"><x:colorNote/></a:ext></a:extLst>"
        + "</a:clrScheme>"
        + FontScheme
        + FormatScheme
        + "<a:extLst><a:ext uri=\"{CCCCCCCC-3333-4333-8333-333333333333}\"><x:elementsNote/></a:ext></a:extLst>"
        + "</a:themeElements>"
        + ObjectDefaults
        + "<a:futureThemeChild/>"
        + "<a:extraClrSchemeLst>"
        + "<a:extraClrScheme><a:clrScheme name=\"Team Dark\">" + DarkSlots + "</a:clrScheme>" + ColorMap + "</a:extraClrScheme>"
        + "</a:extraClrSchemeLst>"
        + "<a:custClrLst>"
        + "<a:custClr name=\"Brand Red\"><a:srgbClr val=\"B22222\"/></a:custClr>"
        + "<a:custClr><a:schemeClr val=\"accent2\"><a:lumMod val=\"75000\"/></a:schemeClr></a:custClr>"
        + "</a:custClrLst>"
        + "<a:extLst>"
        + "<a:ext uri=\"{EEEEEEEE-5555-4555-8555-555555555555}\"><x:themeNote/></a:ext>"
        + "<a:ext uri=\"" + FamilyUri + "\"><thm15:themeFamily xmlns:thm15=\"" + Thm15 + "\" name=\"Team Family\" id=\"{8F1C2A3B-4D5E-4F60-8A1B-2C3D4E5F6A7B}\" "
        + "vid=\"{0A1B2C3D-4E5F-4061-8273-94A5B6C7D8E9}\"/></a:ext>"
        + "</a:extLst>"
        + "</a:theme>";

    /// <summary>Gets the theme with every element of spec 08 section 5.1 and unknown content at several places, which the writer tests round-trip too.</summary>
    internal static string FullTheme => s_fullTheme;

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static (Theme? Theme, RecordingDiagnosticsSink Sink) ReadTheme(string xml, ResourceLimits? limits = null, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope, conformance: conformance);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        Theme? theme = ThemePartReader.Read(context, reader);
        while (reader.Read())
        {
        }

        return (theme, sink);
    }

    private static (ThemeOverride? Override, RecordingDiagnosticsSink Sink) ReadOverride(string xml)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/theme/themeOverride1.xml", ownsStream: true);
        ThemeOverride? result = ThemePartReader.ReadOverride(context, reader);
        return (result, sink);
    }

    // A theme with a color and font scheme around the given format scheme and other children of a:theme.
    internal static string MinimalTheme(string colors = TeamSlots, string fonts = FontScheme, string formats = FormatScheme, string after = "")
    {
        return "<a:theme" + Roots + " name=\"T\"><a:themeElements><a:clrScheme name=\"C\">" + colors + "</a:clrScheme>" + fonts + formats
            + "</a:themeElements>" + after + "</a:theme>";
    }

    private static PreservedPayload Single(ModelNode node, PreservedAnchor anchor)
    {
        IReadOnlyList<PreservedPayload> payloads = node.Preserved.GetAt(anchor);
        Assert.AreEqual(1, payloads.Count, "payloads at " + anchor);
        return payloads[0];
    }

    private static XElement Parse(PreservedPayload payload)
    {
        return XElement.Parse(payload.Text!);
    }

    private static ColorSpec Hex(string hex)
    {
        return ColorSpec.FromHex(hex);
    }

    // ---- the theme and its color scheme (SR-THM-001, SR-THM-002) -------------------------------------------------------------------

    [TestMethod]
    public void Read_FullTheme_ReadsNameAndEveryColorSlot()
    {
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        sink.AssertNone();
        Assert.AreEqual("Team Theme", theme.Name);
        ColorScheme colors = theme.Colors;
        Assert.AreEqual("Team Colors", colors.Name);
        Assert.AreEqual(ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(0x11, 0x11, 0x11)), colors.Dark1);
        Assert.AreEqual(ColorSpec.FromSystem(SystemColor.Window, new Rgb24(0xFE, 0xFE, 0xFE)), colors.Light1);
        Assert.AreEqual(Hex("203040"), colors.Dark2);
        Assert.AreEqual(Hex("F0E0D0"), colors.Light2);
        Assert.AreEqual(Hex("A1B2C3"), colors.Accent1);
        Assert.AreEqual(Hex("123456"), colors.Accent2);
        Assert.AreEqual(Hex("654321"), colors.Accent3);
        Assert.AreEqual(Hex("0F1E2D"), colors.Accent4);
        Assert.AreEqual(Hex("3C4B5A"), colors.Accent5);
        Assert.AreEqual(Hex("697887"), colors.Accent6);
        Assert.AreEqual(Hex("2468AC"), colors.Hyperlink);
        Assert.AreEqual(Hex("13579B"), colors.FollowedHyperlink);
        Assert.AreSame(theme, colors.Parent);
    }

    [TestMethod]
    public void Read_StrictTheme_ReadsTheSameModel()
    {
        string xml = "<a:theme xmlns:a=\"" + AStrict + "\" name=\"Strict\"><a:themeElements><a:clrScheme name=\"S\">" + TeamSlots + "</a:clrScheme>"
            + FontScheme.Replace("<a:extLst><a:ext uri=\"{AAAAAAAA-1111-4111-8111-111111111111}\"><x:fontNote/></a:ext></a:extLst>", string.Empty, StringComparison.Ordinal)
            + "<a:fmtScheme name=\"F\"><a:fillStyleLst><a:noFill/><a:noFill/><a:noFill/></a:fillStyleLst><a:lnStyleLst><a:ln/><a:ln/><a:ln/></a:lnStyleLst>"
            + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
            + "<a:bgFillStyleLst><a:noFill/><a:noFill/><a:noFill/></a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(xml, conformance: ConformanceClass.Strict);
        Assert.IsNotNull(theme);
        sink.AssertNone();
        Assert.AreEqual("Strict", theme.Name);
        Assert.AreEqual(Hex("A1B2C3"), theme.Colors.Accent1);
        Assert.AreEqual("Heading Sans", theme.Fonts.Major.Latin.Typeface);
        Assert.AreEqual(3, theme.Formats.Entries(FormatStyleList.Fill).Count);
    }

    [TestMethod]
    public void Read_OtherRoot_ReportsPs2108AndReadsNothing()
    {
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme("<a:themeOverride xmlns:a=\"" + A + "\"/>");
        Assert.IsNull(theme);
        sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_MissingSlotsAndSchemeColorSlot_TakeTheDefaultThemeAndReportPs0802Once()
    {
        // dk2 is missing and accent1 refers to a slot, which a slot cannot (FR-THM-021): both take the value of the default theme.
        string slots = TeamSlots
            .Replace("<a:dk2><a:srgbClr val=\"203040\"/></a:dk2>", string.Empty, StringComparison.Ordinal)
            .Replace("<a:accent1><a:srgbClr val=\"A1B2C3\"/></a:accent1>", "<a:accent1><a:schemeClr val=\"accent2\"/></a:accent1>", StringComparison.Ordinal);
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme(colors: slots));
        Assert.IsNotNull(theme);
        ColorScheme source = BuiltInThemes.Default.Colors;
        Assert.AreEqual(source.Dark2, theme.Colors.Dark2);
        Assert.AreEqual(source.Accent1, theme.Colors.Accent1);
        Assert.AreEqual(Hex("123456"), theme.Colors.Accent2);
        sink.AssertCodes("PS0802");
    }

    [TestMethod]
    public void Read_SecondColorChoiceInSlot_IsKeptInsideTheSlotWithPs0406()
    {
        string slots = TeamSlots.Replace(
            "<a:accent3><a:srgbClr val=\"654321\"/></a:accent3>",
            "<a:accent3><a:srgbClr val=\"654321\"/><a:prstClr val=\"red\"/></a:accent3>",
            StringComparison.Ordinal);
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme(colors: slots));
        Assert.IsNotNull(theme);
        Assert.AreEqual(Hex("654321"), theme.Colors.Accent3);
        sink.AssertCodes("PS0406");

        // accent3 is slot 6, so what it holds besides its color sits at the content slot 100 + 6.
        PreservedPayload extra = Single(theme.Colors, PreservedAnchor.BeforeChild(106));
        Assert.AreEqual("prstClr", extra.LocalName);
        Assert.AreEqual("red", Parse(extra).Attribute("val")!.Value);
    }

    // ---- the font scheme (SR-THM-003) -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_FontScheme_KeepsTypefacesHintsAndScriptFontsAsWritten()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        FontScheme fonts = theme.Fonts;
        Assert.AreEqual("Team Fonts", fonts.Name);
        Assert.AreEqual(new ThemeFont("Heading Sans", "020b0604020202020204", 34, 0), fonts.Major.Latin);
        Assert.AreEqual(ThemeFont.Empty, fonts.Major.EastAsian);

        // -78 is the signed spelling of 0xB2 (178): the unsigned byte with the same bits.
        Assert.AreEqual(new ThemeFont("Heading Naskh", null, null, 178), fonts.Major.ComplexScript);
        CollectionAssert.AreEqual(
            new[] { new ScriptFont("Jpan", "Heading JP"), new ScriptFont("Viet", "Heading VN"), new ScriptFont("Uigh", "Heading UG") },
            fonts.Major.Scripts.ToArray());
        Assert.AreEqual(new ThemeFont("Body Serif"), fonts.Minor.Latin);
        Assert.AreEqual(new ThemeFont("Body EA", null, null, 134), fonts.Minor.EastAsian);
        Assert.AreEqual(ThemeFont.Empty, fonts.Minor.ComplexScript);
        CollectionAssert.AreEqual(new[] { new ScriptFont("Hans", "Body SC") }, fonts.Minor.Scripts.ToArray());
    }

    [TestMethod]
    [DataRow("-122", 134)]
    [DataRow("134", 134)]
    [DataRow("-1", 255)]
    [DataRow("127", 127)]
    public void Read_Charset_IsTheUnsignedByteWithTheSameBits(string text, int expected)
    {
        string fonts = FontScheme.Replace("charset=\"-122\"", "charset=\"" + text + "\"", StringComparison.Ordinal);
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme(fonts: fonts));
        Assert.IsNotNull(theme);
        sink.AssertNone();
        Assert.AreEqual((byte)expected, theme.Fonts.Minor.EastAsian.Charset);
    }

    [TestMethod]
    public void Read_MissingLatin_KeepsTheDefaultTypefaceAndReportsPs0805()
    {
        string fonts = FontScheme.Replace("<a:latin typeface=\"Body Serif\"/>", string.Empty, StringComparison.Ordinal);
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme(fonts: fonts));
        Assert.IsNotNull(theme);
        Assert.AreEqual(BuiltInThemes.Default.Fonts.Minor.Latin, theme.Fonts.Minor.Latin);
        Assert.AreEqual("Heading Sans", theme.Fonts.Major.Latin.Typeface);
        sink.AssertCodes("PS0805");
    }

    [TestMethod]
    public void Read_ScriptCodeNotFourLetters_IsKeptWithPs0808()
    {
        string fonts = FontScheme.Replace("<a:font script=\"Hans\"", "<a:font script=\"Hans-CN\"", StringComparison.Ordinal);
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme(fonts: fonts));
        Assert.IsNotNull(theme);
        Assert.AreEqual("Body SC", theme.Fonts.Minor.GetScriptFont("hans-cn"));
        sink.AssertCodes("PS0808");
    }

    [TestMethod]
    public void Read_TooManyScriptFonts_ThrowsTheLimit()
    {
        var limits = new ResourceLimits { MaxScriptFontsPerCollection = 2 };
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadTheme(s_fullTheme, limits));
    }

    // ---- the format scheme (SR-THM-004) ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_FormatScheme_KeepsEveryEntryAsItsElementInOrder()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        FormatScheme formats = theme.Formats;
        Assert.AreEqual("Team Formats", formats.Name);
        CollectionAssert.AreEqual(s_fillNames, formats.Entries(FormatStyleList.Fill).Select(static e => e.LocalName).ToArray());
        CollectionAssert.AreEqual(s_lineWidths, formats.Entries(FormatStyleList.Line).Select(static e => Parse(e).Attribute("w")!.Value).ToArray());
        Assert.AreEqual(3, formats.Entries(FormatStyleList.Effect).Count);
        Assert.IsTrue(formats.Entries(FormatStyleList.Effect).All(static e => e.LocalName == "effectStyle"));
        CollectionAssert.AreEqual(s_backgroundNames, formats.Entries(FormatStyleList.BackgroundFill).Select(static e => e.LocalName).ToArray());

        // phClr stays unresolved (FR-THM-063), and the entries are whole elements of the DrawingML namespace.
        XElement gradient = Parse(formats.Entries(FormatStyleList.Fill)[1]);
        Assert.AreEqual(XName.Get("gradFill", A), gradient.Name);
        Assert.AreEqual(2, gradient.Descendants(XName.Get("schemeClr", A)).Count(static e => e.Attribute("val")!.Value == "phClr"));
        XElement effect = Parse(formats.Entries(FormatStyleList.Effect)[1]);
        Assert.IsNotNull(effect.Element(XName.Get("scene3d", A)));
        Assert.IsNotNull(effect.Element(XName.Get("sp3d", A)));

        // The image of the background fill keeps its relationship reference.
        PreservedPayload blip = formats.Entries(FormatStyleList.BackgroundFill)[2];
        Assert.AreEqual(1, blip.RelationshipReferences.Count);
        Assert.AreEqual("rId1", blip.GetRelationshipId(blip.RelationshipReferences[0]));
    }

    [TestMethod]
    public void Read_UnknownElementInFillList_IsKeptAtItsGapWithoutMovingStyleIndexes()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);

        // a:futureFill stands after two entries of the fill list, whose slots start at 100,000,000: it goes back in front of the third entry.
        PreservedPayload future = Single(theme.Formats, PreservedAnchor.BeforeChild(100_000_002));
        Assert.AreEqual("futureFill", future.LocalName);
        Assert.AreEqual(3, theme.Formats.Entries(FormatStyleList.Fill).Count);
        Assert.AreEqual("pattFill", theme.Formats.Entries(FormatStyleList.Fill)[2].LocalName);
    }

    [TestMethod]
    public void Read_ShortStyleLists_AreKeptAsReadWithPs0807()
    {
        string formats = "<a:fmtScheme name=\"F\"><a:fillStyleLst><a:noFill/></a:fillStyleLst><a:lnStyleLst><a:ln/><a:ln/><a:ln/></a:lnStyleLst>"
            + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
            + "</a:fmtScheme>";
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme(formats: formats));
        Assert.IsNotNull(theme);
        Assert.AreEqual(1, theme.Formats.Entries(FormatStyleList.Fill).Count);
        Assert.AreEqual(3, theme.Formats.Entries(FormatStyleList.Line).Count);
        Assert.AreEqual(0, theme.Formats.Entries(FormatStyleList.BackgroundFill).Count);
        Assert.AreEqual(2, sink.With("PS0807").Count);
    }

    // ---- object defaults, variants, custom colors, family (SR-THM-005 to SR-THM-008) ------------------------------------------------

    [TestMethod]
    public void Read_ObjectDefaults_KeepsEachDefaultAsItsElement()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        ObjectDefaults defaults = theme.ObjectDefaults;
        Assert.AreEqual("spDef", defaults.Shape!.ToPayload("spDef").LocalName);
        Assert.AreEqual("lnDef", defaults.Line!.ToPayload("lnDef").LocalName);
        Assert.AreEqual("txDef", defaults.Text!.ToPayload("txDef").LocalName);
        Assert.AreEqual("minor", Parse(defaults.Shape.ToPayload("spDef")).Descendants(XName.Get("fontRef", A)).Single().Attribute("idx")!.Value);

        // The transform of a default is kept, though it is ignored (FR-THM-080).
        Assert.IsNotNull(Parse(defaults.Text.ToPayload("txDef")).Descendants(XName.Get("xfrm", A)).SingleOrDefault());
        Assert.AreEqual(0, defaults.Preserved.GetAt(PreservedAnchor.PartLevel).Count);
    }

    [TestMethod]
    public void Read_ExtraColorScheme_ReadsColorsAndTheColorMap()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        ExtraColorScheme variant = theme.ExtraColorSchemes.Single();
        Assert.AreEqual("Team Dark", variant.Name);
        Assert.AreEqual(Hex("FAFAFA"), variant.Colors.Dark1);
        Assert.AreEqual(Hex("AA8866"), variant.Colors.FollowedHyperlink);
        Assert.IsNotNull(variant.Map);
        Assert.AreEqual(ThemeColorSlot.Dark1, variant.Map.Background1);
    }

    [TestMethod]
    public void Read_TooManyVariants_ThrowsTheLimit()
    {
        string variant = "<a:extraClrScheme><a:clrScheme name=\"V\">" + DarkSlots + "</a:clrScheme></a:extraClrScheme>";
        string xml = MinimalTheme(after: "<a:extraClrSchemeLst>" + variant + variant + "</a:extraClrSchemeLst>");
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadTheme(xml, new ResourceLimits { MaxExtraColorSchemes = 1 }));
    }

    [TestMethod]
    public void Read_CustomColors_KeepsNamesAndColorsInOrder()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        Assert.AreEqual(2, theme.CustomColors.Count);
        Assert.AreEqual(new CustomColor("Brand Red", Hex("B22222")), theme.CustomColors[0]);
        CustomColor second = theme.CustomColors[1];
        Assert.IsNull(second.Name);
        Assert.AreEqual(ColorKind.Scheme, second.Color.Kind);
        Assert.AreEqual(SchemeColor.Accent2, second.Color.Scheme);
        Assert.AreEqual(1, second.Color.Transforms.Count);
    }

    [TestMethod]
    public void Read_CustomColorWithoutColor_IsDroppedWithPs0410()
    {
        string xml = MinimalTheme(after: "<a:custClrLst><a:custClr name=\"Empty\"/><a:custClr name=\"Kept\"><a:srgbClr val=\"010203\"/></a:custClr></a:custClrLst>");
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(xml);
        Assert.IsNotNull(theme);
        Assert.AreEqual(new CustomColor("Kept", Hex("010203")), theme.CustomColors.Single());
        sink.AssertCodes("PS0410");
    }

    [TestMethod]
    public void Read_ThemeFamily_IsSetAfterEveryOtherComponent()
    {
        // The object defaults, the variants and the custom colors are read after nothing would clear the family again; it survives them all.
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        Assert.AreEqual(new ThemeFamily("Team Family", s_familyId, s_variantId), theme.Family);

        // The family went to the model, so the theme keeps only the other extension.
        PreservedPayload other = Single(theme, PreservedAnchor.ExtensionList);
        Assert.AreEqual("{EEEEEEEE-5555-4555-8555-555555555555}", other.ExtensionUri);
        ExtensionListLayout? layout = ThemePartReader.GetExtensionLayout(theme);
        Assert.IsNotNull(layout);
        CollectionAssert.AreEqual(
            new[] { "{EEEEEEEE-5555-4555-8555-555555555555}", FamilyUri },
            layout.Entries.Select(static e => e.Uri).ToArray());
        Assert.IsTrue(layout.Entries[1].IsHandedToOwner);
    }

    [TestMethod]
    public void Read_NoFamily_LeavesFamilyNull()
    {
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme(MinimalTheme());
        Assert.IsNotNull(theme);
        Assert.IsNull(theme.Family);
        sink.AssertNone();
    }

    [TestMethod]
    public void ExtensionList_FamilyRow_WritesTheFamilyBack()
    {
        Assert.IsTrue(PptxExtensions.Default.TryGet(A, "theme", FamilyUri, out PptxExtensionRow? shipped));
        Assert.IsTrue(ThemePartReader.Extensions.TryGet(A, "theme", shipped.Uri, out PptxExtensionRow? row));
        Assert.AreEqual(shipped.ElementNamespace, row.ElementNamespace);

        var theme = new Theme { Family = new ThemeFamily("Team Family", s_familyId, s_variantId) };
        string xml = WriteThemeExtensions(theme);
        XElement ext = XElement.Parse(xml).Element(XName.Get("extLst", A))!.Element(XName.Get("ext", A))!;
        Assert.AreEqual(FamilyUri, ext.Attribute("uri")!.Value);
        XElement family = ext.Element(XName.Get("themeFamily", Thm15))!;
        Assert.AreEqual("Team Family", family.Attribute("name")!.Value);
        Assert.AreEqual("{8F1C2A3B-4D5E-4F60-8A1B-2C3D4E5F6A7B}", family.Attribute("id")!.Value);
        Assert.AreEqual("{0A1B2C3D-4E5F-4061-8273-94A5B6C7D8E9}", family.Attribute("vid")!.Value);

        // A theme without a family has no extension to write, so no list is written.
        Assert.IsFalse(WriteThemeExtensions(new Theme()).Contains("extLst", StringComparison.Ordinal));
    }

    private static string WriteThemeExtensions(Theme theme)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            writer.StartRoot("theme", new NamespaceOrder("a", A));
            _ = ThemePartReader.ExtensionList.Write(writer, "a", A, "theme", theme, theme.Preserved, null, static (_, _) => Assert.Fail("No payload is written."));
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // ---- preserved content (SR-THM-009) ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnknownContentOfTheTheme_IsKeptAtItsSlots()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);

        // The attributes of a:theme that the model has no member for, the one in an ignorable namespace included.
        string[] attributes = theme.Preserved.GetAt(PreservedAnchor.Attributes).Select(static p => p.LocalName + "=" + p.Text).ToArray();
        CollectionAssert.AreEquivalent(s_themeAttributes, attributes);

        // a:futureThemeChild follows a:objectDefaults (slot 1): it goes back in front of slot 2, a:extraClrSchemeLst.
        Assert.AreEqual("futureThemeChild", Single(theme, PreservedAnchor.BeforeChild(2)).LocalName);

        // a:futureElement leads a:themeElements, whose slots start at 100; the extension list of a:themeElements is kept whole at its slot 103.
        Assert.AreEqual("futureElement", Single(theme, PreservedAnchor.BeforeChild(100)).LocalName);
        PreservedPayload elementsExtensions = Single(theme, PreservedAnchor.BeforeChild(103));
        Assert.AreEqual("extLst", elementsExtensions.LocalName);
        Assert.AreEqual("{CCCCCCCC-3333-4333-8333-333333333333}", Parse(elementsExtensions).Element(XName.Get("ext", A))!.Attribute("uri")!.Value);
    }

    [TestMethod]
    public void Read_ExtensionsOfSchemesAndDefaults_AreKeptOnTheirNodes()
    {
        (Theme? theme, _) = ReadTheme(s_fullTheme);
        Assert.IsNotNull(theme);
        Assert.AreEqual("{BBBBBBBB-2222-4222-8222-222222222222}", Single(theme.Colors, PreservedAnchor.ExtensionList).ExtensionUri);
        Assert.AreEqual("{AAAAAAAA-1111-4111-8111-111111111111}", Single(theme.Fonts.Major, PreservedAnchor.ExtensionList).ExtensionUri);
        Assert.AreEqual("{DDDDDDDD-4444-4444-8444-444444444444}", Single(theme.ObjectDefaults, PreservedAnchor.ExtensionList).ExtensionUri);
        Assert.IsNotNull(ThemePartReader.GetExtensionLayout(theme.Colors));
        Assert.IsNotNull(ThemePartReader.GetExtensionLayout(theme.Fonts.Major));
        Assert.IsNull(ThemePartReader.GetExtensionLayout(theme.Fonts.Minor));
        Assert.AreEqual(0, theme.Fonts.Minor.Preserved.Count);
    }

    [TestMethod]
    public void Read_SecondColorScheme_IsKeptLikeAnUnknownChild()
    {
        string xml = "<a:theme" + Roots + " name=\"T\"><a:themeElements><a:clrScheme name=\"C\">" + TeamSlots + "</a:clrScheme>"
            + "<a:clrScheme name=\"Second\">" + DarkSlots + "</a:clrScheme>" + FontScheme + FormatScheme + "</a:themeElements></a:theme>";
        (Theme? theme, _) = ReadTheme(xml);
        Assert.IsNotNull(theme);
        Assert.AreEqual("C", theme.Colors.Name);
        PreservedPayload second = Single(theme, PreservedAnchor.BeforeChild(101));
        Assert.AreEqual("Second", Parse(second).Attribute("name")!.Value);
    }

    [TestMethod]
    public void Read_ThemeWithoutSchemes_ReportsPs0802AndPs0805()
    {
        (Theme? theme, RecordingDiagnosticsSink sink) = ReadTheme("<a:theme xmlns:a=\"" + A + "\" name=\"Empty\"><a:themeElements/></a:theme>");
        Assert.IsNotNull(theme);
        Assert.AreEqual("Empty", theme.Name);
        Assert.AreEqual(3, theme.Formats.Entries(FormatStyleList.Fill).Count);
        sink.AssertCodesInAnyOrder("PS0802", "PS0805");
    }

    // ---- theme override parts (SR-THM-020) ------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-THM-020")]
    public void ReadOverride_ColorsOnly_LeavesFontsAndFormatsNull()
    {
        (ThemeOverride? result, RecordingDiagnosticsSink sink) = ReadOverride("<a:themeOverride xmlns:a=\"" + A + "\"><a:clrScheme name=\"O\">" + DarkSlots + "</a:clrScheme></a:themeOverride>");
        Assert.IsNotNull(result);
        sink.AssertNone();
        Assert.IsNotNull(result.Colors);
        Assert.AreEqual("O", result.Colors.Name);
        Assert.AreEqual(Hex("B1C2D3"), result.Colors.Accent1);
        Assert.IsNull(result.Fonts);
        Assert.IsNull(result.Formats);
    }

    [TestMethod]
    [Requirement("SR-THM-020")]
    public void ReadOverride_AllComponents_ReadsEachScheme()
    {
        string xml = "<a:themeOverride xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"x\">"
            + "<a:clrScheme name=\"O\">" + TeamSlots + "</a:clrScheme>" + FontScheme + FormatScheme + "<a:futureOverride/></a:themeOverride>";
        (ThemeOverride? result, _) = ReadOverride(xml);
        Assert.IsNotNull(result);
        Assert.AreEqual("Team Fonts", result.Fonts!.Name);
        Assert.AreEqual(3, result.Formats!.Entries(FormatStyleList.Line).Count);
        Assert.AreSame(result, result.Formats.Parent);
        Assert.AreEqual("futureOverride", Single(result, PreservedAnchor.BeforeChild(3)).LocalName);
    }

    [TestMethod]
    public void ReadOverride_OtherRoot_ReportsPs2108()
    {
        (ThemeOverride? result, RecordingDiagnosticsSink sink) = ReadOverride("<a:theme xmlns:a=\"" + A + "\"/>");
        Assert.IsNull(result);
        sink.AssertCodes("PS2108");
    }
}
