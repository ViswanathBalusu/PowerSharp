// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests of the color element writer (<see cref="DrawingColorWriter"/>, T04.08.01, SR-CORE-001 to SR-CORE-006, SR-CORE-011, SR-CORE-012, SR-CORE-042). The expected XML is written
/// out by hand from the attribute definitions of ECMA-376 Part 1 section 20.1.2.3 and from spec 04 section 5.1: six uppercase hexadecimal digits, 1/100,000 units for
/// percentages (1 percent is 1,000, written as a percent string in Strict), 1/60,000 degree for angles, and the system color table of spec 04 section 6.11, not taken from the
/// code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-001")]
[Requirement("SR-CORE-002")]
[Requirement("SR-CORE-003")]
[Requirement("SR-CORE-004")]
[Requirement("SR-CORE-005")]
[Requirement("SR-CORE-006")]
[Requirement("SR-CORE-007")]
[Requirement("SR-CORE-011")]
[Requirement("SR-CORE-012")]
public sealed class DrawingColorWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly string[] s_cultures = ["tr-TR", "ar-SA", "fa-IR", "de-DE", "hi-IN"];

    // The tokens of ST_SchemeColorVal (ECMA-376 Part 1 section 20.1.10.54).
    private static readonly string[] s_schemeTokens =
    [
        "bg1", "tx1", "bg2", "tx2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink", "phClr", "dk1", "lt1", "dk2", "lt2",
    ];

    // The system color table of spec 04 section 6.11, in the order of the spec.
    private static readonly (string Token, string Hex)[] s_systemTable =
    [
        ("scrollBar", "C8C8C8"), ("background", "000000"), ("activeCaption", "99B4D1"),
        ("inactiveCaption", "BFCDDB"), ("menu", "F0F0F0"), ("window", "FFFFFF"),
        ("windowFrame", "646464"), ("menuText", "000000"), ("windowText", "000000"),
        ("captionText", "000000"), ("activeBorder", "B4B4B4"), ("inactiveBorder", "F4F7FC"),
        ("appWorkspace", "ABABAB"), ("highlight", "0078D7"), ("highlightText", "FFFFFF"),
        ("btnFace", "F0F0F0"), ("btnShadow", "A0A0A0"), ("grayText", "6D6D6D"),
        ("btnText", "000000"), ("inactiveCaptionText", "000000"), ("btnHighlight", "FFFFFF"),
        ("3dDkShadow", "696969"), ("3dLight", "E3E3E3"), ("infoText", "000000"),
        ("infoBk", "FFFFE1"), ("hotLight", "0066CC"), ("gradientActiveCaption", "B9D1EA"),
        ("gradientInactiveCaption", "D7E4F2"), ("menuHighlight", "3399FF"), ("menuBar", "F0F0F0"),
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // Writes a part <a:root><a:solidFill>CHOICE</a:solidFill></a:root> and returns the whole text.
    private static string WritePart(
        ColorSpec spec,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        RecordingDiagnosticsSink? sink = null,
        string prefix = "a",
        bool addMissingLastColor = true)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            writer.StartRoot("root", new NamespaceOrder(prefix, Namespace(conformance)));
            writer.StartElement(prefix, "solidFill");
            DrawingColorWriter.WriteChoice(writer, spec, prefix, addMissingLastColor);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Namespace(OoxmlConformance conformance)
    {
        return conformance == OoxmlConformance.Strict ? AStrict : A;
    }

    private static string Part(string choice, OoxmlConformance conformance = OoxmlConformance.Transitional, string prefix = "a")
    {
        return Declaration
            + "<" + prefix + ":root xmlns:" + prefix + "=\"" + Namespace(conformance) + "\"><" + prefix + ":solidFill>"
            + choice
            + "</" + prefix + ":solidFill></" + prefix + ":root>";
    }

    private static ColorSpec ReadChoice(string choice, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope, conformance: conformance);
        string ns = conformance == ConformanceClass.Strict ? AStrict : A;
        string xml = "<a:root xmlns:a=\"" + ns + "\"><a:solidFill>" + choice + "</a:solidFill></a:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        _ = reader.Read();
        do
        {
            _ = reader.Read();
        }
        while (reader.NodeType != XmlNodeType.Element);

        ColorSpec? spec = DrawingColorReader.ReadChoice(reader, new PptxValueReader(context, reader));
        Assert.IsNotNull(spec);
        return spec;
    }

    // ---- sRGB -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    [DataRow(OoxmlConformance.Ecma376First)]
    public void Srgb_WritesSixUppercaseHexDigits(OoxmlConformance conformance)
    {
        string text = WritePart(ColorSpec.FromHex("4472c4"), conformance);
        Assert.AreEqual(Part("<a:srgbClr val=\"4472C4\" />", conformance == OoxmlConformance.Ecma376First ? OoxmlConformance.Transitional : conformance), text);
    }

    [TestMethod]
    [DataRow(0, 0, 0, "000000")]
    [DataRow(255, 255, 255, "FFFFFF")]
    [DataRow(1, 2, 3, "010203")]
    [DataRow(171, 205, 239, "ABCDEF")]
    public void Srgb_KeepsLeadingZerosAndUsesUppercase(int r, int g, int b, string hex)
    {
        string text = WritePart(ColorSpec.FromSrgb((byte)r, (byte)g, (byte)b));
        Assert.AreEqual(Part("<a:srgbClr val=\"" + hex + "\" />"), text);
    }

    // ---- scRGB ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ScRgb_Transitional_WritesIntegerPercentagesInSchemaOrder()
    {
        var spec = ColorSpec.FromScRgb(new Ratio(50_000), new Ratio(25_000), new Ratio(100_000));
        Assert.AreEqual(Part("<a:scrgbClr r=\"50000\" g=\"25000\" b=\"100000\" />"), WritePart(spec));
    }

    [TestMethod]
    public void ScRgb_Strict_WritesPercentStrings()
    {
        var spec = ColorSpec.FromScRgb(new Ratio(50_000), new Ratio(12_345), new Ratio(100_000));
        Assert.AreEqual(
            Part("<a:scrgbClr r=\"50%\" g=\"12.345%\" b=\"100%\" />", OoxmlConformance.Strict),
            WritePart(spec, OoxmlConformance.Strict));
    }

    [TestMethod]
    public void ScRgb_ValuesOutsideZeroToOneHundredPercentAreWrittenAsStored()
    {
        // ST_Percentage is an unrestricted integer, so scRGB values outside 0 to 100 percent are legal and are not clamped.
        var sink = new RecordingDiagnosticsSink();
        var spec = ColorSpec.FromScRgb(new Ratio(-10_000), new Ratio(150_000), Ratio.Zero);
        Assert.AreEqual(Part("<a:scrgbClr r=\"-10000\" g=\"150000\" b=\"0\" />"), WritePart(spec, sink: sink));
        sink.AssertNone();
    }

    // ---- HSL --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Hsl_Transitional_WritesHueInSixtyThousandthsAndIntegerPercentages()
    {
        // 210 degrees is 12,600,000 units.
        var spec = ColorSpec.FromHsl(new Angle(12_600_000), new Ratio(75_000), new Ratio(50_000));
        Assert.AreEqual(Part("<a:hslClr hue=\"12600000\" sat=\"75000\" lum=\"50000\" />"), WritePart(spec));
    }

    [TestMethod]
    public void Hsl_Strict_WritesThePercentagesAsPercentStringsAndTheHueAsAnInteger()
    {
        var spec = ColorSpec.FromHsl(new Angle(12_600_000), new Ratio(75_000), new Ratio(50_000));
        Assert.AreEqual(
            Part("<a:hslClr hue=\"12600000\" sat=\"75%\" lum=\"50%\" />", OoxmlConformance.Strict),
            WritePart(spec, OoxmlConformance.Strict));
    }

    [TestMethod]
    public void Hsl_HueOutsideOneTurnIsNormalizedAndReportedWithPs0420()
    {
        var sink = new RecordingDiagnosticsSink();
        var spec = ColorSpec.FromHsl(new Angle(-60_000), Ratio.Zero, Ratio.One);

        // ST_PositiveFixedAngle is 0 up to, not including, 360 degrees: -1 degree is 359 degrees, which is 21,540,000 units.
        Assert.AreEqual(Part("<a:hslClr hue=\"21540000\" sat=\"0\" lum=\"100000\" />"), WritePart(spec, sink: sink));
        Diagnostic diagnostic = sink.Only("PS0420");
        Assert.AreEqual(SlidePart, diagnostic.Location!.PartName);
        Assert.AreEqual("a:root/a:solidFill/a:hslClr/@hue", diagnostic.Location!.XmlPath);
    }

    // ---- system colors ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void System_CreatedThroughTheApiGetsLastClrFromTheTableOfSpecSection611()
    {
        Assert.AreEqual(30, s_systemTable.Length);
        for (int i = 0; i < s_systemTable.Length; i++)
        {
            (string token, string hex) = s_systemTable[i];
            SystemColor color = ColorTokens.GetSystemColor(token);
            Assert.AreNotEqual(SystemColor.Unknown, color, token);
            Assert.AreEqual(
                Part("<a:sysClr val=\"" + token + "\" lastClr=\"" + hex + "\" />"),
                WritePart(ColorSpec.FromSystem(color)),
                token);
        }
    }

    [TestMethod]
    public void System_WithALastColorWritesItAfterValWhateverTheTableSays()
    {
        // windowText is black in the table; the recorded value wins.
        var spec = ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(0x12, 0xAB, 0xEF));
        Assert.AreEqual(Part("<a:sysClr val=\"windowText\" lastClr=\"12ABEF\" />"), WritePart(spec));
    }

    [TestMethod]
    public void System_WithoutAddingTheTableValueWritesOnlyWhatTheSpecHas()
    {
        Assert.AreEqual(
            Part("<a:sysClr val=\"window\" />"),
            WritePart(ColorSpec.FromSystem(SystemColor.Window), addMissingLastColor: false));
        Assert.AreEqual(
            Part("<a:sysClr val=\"window\" lastClr=\"ABCDEF\" />"),
            WritePart(ColorSpec.FromSystem(SystemColor.Window, new Rgb24(0xAB, 0xCD, 0xEF)), addMissingLastColor: false));
    }

    [TestMethod]
    public void System_UnknownTokenIsWrittenAsReadAndHasNoTableValue()
    {
        Assert.AreEqual(
            Part("<a:sysClr val=\"WindowText\" />"),
            WritePart(ColorSpec.FromUnknownToken(ColorKind.System, "WindowText")));
        Assert.AreEqual(
            Part("<a:sysClr val=\"futureColor\" lastClr=\"010203\" />"),
            WritePart(ColorSpec.FromUnknownToken(ColorKind.System, "futureColor", new Rgb24(1, 2, 3))));
    }

    // ---- scheme colors ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Scheme_WritesTheSchemaTokenOfEverySlot()
    {
        foreach (string token in s_schemeTokens)
        {
            SchemeColor slot = ColorTokens.GetSchemeColor(token);
            Assert.AreNotEqual(SchemeColor.Unknown, slot, token);
            Assert.AreEqual(Part("<a:schemeClr val=\"" + token + "\" />"), WritePart(ColorSpec.FromScheme(slot)), token);
        }
    }

    [TestMethod]
    public void Scheme_UnknownTokenIsWrittenWithItsCase()
    {
        Assert.AreEqual(
            Part("<a:schemeClr val=\"Accent1\" />"),
            WritePart(ColorSpec.FromUnknownToken(ColorKind.Scheme, "Accent1")));
        Assert.AreEqual(
            Part("<a:schemeClr val=\"\" />"),
            WritePart(ColorSpec.FromUnknownToken(ColorKind.Scheme, string.Empty)));
    }

    // ---- preset colors ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("aliceBlue")]
    [DataRow("black")]
    [DataRow("dkBlue")]
    [DataRow("darkBlue")]
    [DataRow("ltSlateGray")]
    [DataRow("lightSlateGray")]
    [DataRow("medSeaGreen")]
    [DataRow("mediumSeaGreen")]
    [DataRow("dkGrey")]
    [DataRow("darkGrey")]
    public void Preset_WritesTheTokenOfTheStoredMemberSoAliasesComeBackUnchanged(string token)
    {
        PresetColor color = PresetColors.FromToken(token);
        Assert.AreNotEqual(PresetColor.Unknown, color, token);
        Assert.AreEqual(Part("<a:prstClr val=\"" + token + "\" />"), WritePart(ColorSpec.FromPreset(color)));
    }

    [TestMethod]
    public void Preset_UnknownTokenIsWrittenAsRead()
    {
        Assert.AreEqual(
            Part("<a:prstClr val=\"DarkBlue\" />"),
            WritePart(ColorSpec.FromUnknownToken(ColorKind.Preset, "DarkBlue")));
    }

    // ---- unknown specs ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Unknown_ElementXmlIsWrittenVerbatimAsTheChildOfTheParent()
    {
        const string Element = "<a:foo xmlns:a=\"" + A + "\" x=\"1\"><a:bar/>text</a:foo>";
        Assert.AreEqual(Part(Element), WritePart(ColorSpec.FromUnknown(Element)));
    }

    [TestMethod]
    public void Unknown_ElementInAnotherNamespaceIsWrittenVerbatim()
    {
        const string Element = "<x:custom xmlns:x=\"urn:example:x\" v=\"7\"/>";
        Assert.AreEqual(Part(Element), WritePart(ColorSpec.FromUnknown(Element)));
    }

    [TestMethod]
    [DataRow("44GG44")]
    [DataRow("4472C")]
    [DataRow("#4472C4")]
    public void Unknown_InvalidSrgbTextIsWrittenBackAsTheValAttribute(string text)
    {
        Assert.AreEqual(Part("<a:srgbClr val=\"" + text + "\" />"), WritePart(ColorSpec.FromUnknown(text)));
    }

    [TestMethod]
    public void Unknown_EmptyTokenIsAnSrgbElementWithoutVal()
    {
        Assert.AreEqual(Part("<a:srgbClr />"), WritePart(ColorSpec.FromUnknown(string.Empty)));
    }

    // ---- namespace and prefix (SR-CORE-011) -------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    public void Element_UsesThePrefixOfTheParentAndDeclaresNoNamespaceOfItsOwn(OoxmlConformance conformance)
    {
        string text = WritePart(ColorSpec.FromScheme(SchemeColor.Accent1), conformance, prefix: "dml");

        Assert.AreEqual(Part("<dml:schemeClr val=\"accent1\" />", conformance, "dml"), text);

        // The only declaration in the part is the one of the root.
        Assert.AreEqual(1, CountOccurrences(text, "xmlns"));
    }

    [TestMethod]
    public void Element_WithAnUndeclaredPrefixFails()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        writer.StartRoot("root", new NamespaceOrder("a", A));
        writer.StartElement("a", "solidFill");
        _ = Assert.ThrowsExactly<ArgumentException>(() => DrawingColorWriter.WriteChoice(writer, ColorSpec.FromSrgb(1, 2, 3), "zz"));
    }

    [TestMethod]
    public void WriteChoice_RejectsNullArguments()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        var spec = ColorSpec.FromSrgb(1, 2, 3);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteChoice(null!, spec));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteChoice(writer, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteChoice(writer, spec, null!));
    }

    [TestMethod]
    public void WriteChoice_BeforeTheRootIsStartedFails()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => DrawingColorWriter.WriteChoice(writer, ColorSpec.FromSrgb(1, 2, 3)));
    }

    // ---- round trip through the reader ------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:srgbClr val=\"4472C4\" />", false)]
    [DataRow("<a:scrgbClr r=\"50000\" g=\"25000\" b=\"100000\" />", false)]
    [DataRow("<a:scrgbClr r=\"50%\" g=\"12.345%\" b=\"100%\" />", true)]
    [DataRow("<a:hslClr hue=\"12600000\" sat=\"75000\" lum=\"50000\" />", false)]
    [DataRow("<a:hslClr hue=\"12600000\" sat=\"75%\" lum=\"50%\" />", true)]
    [DataRow("<a:sysClr val=\"windowText\" lastClr=\"000000\" />", false)]
    [DataRow("<a:sysClr val=\"highlight\" lastClr=\"0078D7\" />", true)]
    [DataRow("<a:schemeClr val=\"accent1\" />", false)]
    [DataRow("<a:schemeClr val=\"folHlink\" />", true)]
    [DataRow("<a:prstClr val=\"dkBlue\" />", false)]
    [DataRow("<a:prstClr val=\"darkBlue\" />", true)]
    [DataRow("<a:schemeClr val=\"Accent1\" />", false)]
    [DataRow("<a:sysClr val=\"nope\" lastClr=\"010203\" />", false)]
    [DataRow("<a:prstClr val=\"nope\" />", false)]
    [DataRow("<a:srgbClr val=\"44GG44\" />", false)]
    public void RoundTrip_ReaderThenWriterGivesTheElementBack(string choice, bool strict)
    {
        ConformanceClass read = strict ? ConformanceClass.Strict : ConformanceClass.Transitional;
        OoxmlConformance write = strict ? OoxmlConformance.Strict : OoxmlConformance.Transitional;
        ColorSpec spec = ReadChoice(choice, read);
        Assert.AreEqual(Part(choice, write), WritePart(spec, write, addMissingLastColor: false));
    }

    [TestMethod]
    public void RoundTrip_ReaderThenWriterGivesAnUnknownElementBack()
    {
        const string Element = "<a:newColor xmlns:a=\"" + A + "\" val=\"1\" />";
        ColorSpec spec = ReadChoice(Element);
        Assert.AreEqual(ColorKind.Unknown, spec.Kind);
        string text = WritePart(spec);

        // The reader keeps the element as XML text with the declarations it needs; the writer gives that text back, which a parser reads as the same element.
        var document = new XmlDocument();
        document.LoadXml(text);
        XmlNode? written = document.DocumentElement?.FirstChild?.FirstChild;
        Assert.IsNotNull(written);
        Assert.AreEqual("newColor", written.LocalName);
        Assert.AreEqual(A, written.NamespaceURI);
        Assert.AreEqual("1", written.Attributes?["val"]?.Value);
    }

    [TestMethod]
    public void RoundTrip_ASecondWriteOfTheReadSpecIsByteIdentical()
    {
        ColorSpec spec = ReadChoice("<a:hslClr hue=\"600000\" sat=\"75%\" lum=\"50%\"/>", ConformanceClass.Strict);
        string first = WritePart(spec, OoxmlConformance.Strict);
        Assert.AreEqual(first, WritePart(ReadChoice("<a:hslClr hue=\"600000\" sat=\"75%\" lum=\"50%\"/>", ConformanceClass.Strict), OoxmlConformance.Strict));
    }

    // ---- invariance ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Output_IsTheSameInEveryCulture()
    {
        ColorSpec[] specs =
        [
            ColorSpec.FromHex("0a1B2c"),
            ColorSpec.FromScRgb(new Ratio(12_345), new Ratio(-1_500), new Ratio(100_000)),
            ColorSpec.FromHsl(new Angle(12_600_000), new Ratio(33_333), new Ratio(66_667)),
            ColorSpec.FromSystem(SystemColor.Highlight),
        ];

        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            foreach (OoxmlConformance conformance in new[] { OoxmlConformance.Transitional, OoxmlConformance.Strict })
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                string[] invariant = specs.Select(spec => WritePart(spec, conformance)).ToArray();
                foreach (string name in s_cultures)
                {
                    CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);
                    string[] actual = specs.Select(spec => WritePart(spec, conformance)).ToArray();
                    CollectionAssert.AreEqual(invariant, actual, name);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
