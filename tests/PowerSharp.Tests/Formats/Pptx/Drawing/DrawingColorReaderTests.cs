// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Mce;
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
/// Tests of the color choice reader (<see cref="DrawingColorReader"/>, T04.07.01, SR-CORE-001 to SR-CORE-008). The documents are written by hand, and the expected
/// values are worked out from the attribute definitions of ECMA-376 Part 1 section 20.1.2.3 and from spec 04 section 5.1: hexadecimal digits, 1/100,000 units
/// for percentages (1 percent is 1,000) and 1/60,000 degree for angles (1 degree is 60,000), not taken from the code under test.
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
[Requirement("SR-CORE-008")]
public sealed class DrawingColorReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";

    private static readonly string[] s_missingScRgbPaths = ["a:root/a:solidFill/a:scrgbClr/@r", "a:root/a:solidFill/a:scrgbClr/@b"];
    private static readonly int[] s_extraIndexes = [1, 2, 3];
    private static readonly string[] s_extraNames = ["prstClr", "sysClr", "srgbClr"];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A part <a:root>INNER</a:root> with the reader positioned on the first element child of the root, which is the parent that holds the color choice.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;

        public Harness(string inner, ConformanceClass conformance = ConformanceClass.Transitional)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(_scope, conformance: conformance);
            string ns = conformance == ConformanceClass.Strict ? AStrict : A;
            string xml = "<a:root xmlns:a=\"" + ns + "\">" + inner + "</a:root>";
            Reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            _ = Reader.Read();
            do
            {
                _ = Reader.Read();
            }
            while (Reader.NodeType != XmlNodeType.Element);

            Values = new PptxValueReader(context, Reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        public PptxValueReader Values { get; }

        public ExtraChoiceSink Extras { get; } = new();

        public ColorSpec? Read()
        {
            return DrawingColorReader.ReadChoice(Reader, Values, Extras);
        }

        // The element the reader is on, by local name and node type, for the position checks.
        public string Position()
        {
            return Reader.NodeType + ":" + Reader.LocalName;
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    // The preservation sink of a model node that records what it is given.
    private sealed class ExtraChoiceSink : IMcePreservationSink
    {
        public List<(string Xml, int Index)> Elements { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Elements.Add((rawXml, childIndex));
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Assert.Fail("A color choice never preserves an attribute.");
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Assert.Fail("A color choice never preserves a block.");
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Assert.Fail("A color choice never preserves a wrapper.");
        }
    }

    private static Harness Fill(string color, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        return new Harness("<a:solidFill>" + color + "</a:solidFill>", conformance);
    }

    // ---- sRGB -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("4472c4", 0x44, 0x72, 0xC4)]
    [DataRow("000000", 0, 0, 0)]
    [DataRow("FFFFFF", 255, 255, 255)]
    public void Srgb_ReadsSixHexDigitsInEitherCase(string hex, int r, int g, int b)
    {
        using Harness h = Fill("<a:srgbClr val=\"" + hex + "\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Srgb, spec.Kind);
        Assert.AreEqual(new Rgb24((byte)r, (byte)g, (byte)b), spec.Srgb);
        Assert.AreEqual(0, spec.Transforms.Count);
        h.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("44GG44")]
    [DataRow("4472C")]
    [DataRow("4472C400")]
    [DataRow("#4472C4")]
    public void Srgb_InvalidValueBecomesAnUnknownSpecThatKeepsTheTextWithPs0417(string text)
    {
        using Harness h = Fill("<a:srgbClr val=\"" + text + "\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Unknown, spec.Kind);
        Assert.AreEqual(text, spec.UnknownToken);
        Diagnostic diagnostic = h.Sink.Only("PS0417");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(1, h.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Srgb_MissingValueBecomesAnUnknownSpecWithAnEmptyTokenAndPs0410()
    {
        using Harness h = Fill("<a:srgbClr/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Unknown, spec.Kind);
        Assert.AreEqual(string.Empty, spec.UnknownToken);
        Diagnostic diagnostic = h.Sink.Only("PS0410");
        Assert.AreEqual(SlidePart, diagnostic.Location!.PartName);
        Assert.AreEqual("a:root/a:solidFill/a:srgbClr/@val", diagnostic.Location!.XmlPath);
    }

    // ---- scRGB ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("r=\"50000\" g=\"25000\" b=\"100000\"")]
    [DataRow("r=\"50%\" g=\"25%\" b=\"100%\"")]
    public void ScRgb_ReadsThePercentagesInBothLexicalForms(string attributes)
    {
        using Harness h = Fill("<a:scrgbClr " + attributes + "/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.ScRgb, spec.Kind);
        Assert.AreEqual(50_000, spec.ScRgb.R.Units);
        Assert.AreEqual(25_000, spec.ScRgb.G.Units);
        Assert.AreEqual(100_000, spec.ScRgb.B.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void ScRgb_ValuesOutsideZeroToOneHundredPercentAreKeptAsRead()
    {
        using Harness h = Fill("<a:scrgbClr r=\"-10000\" g=\"150000\" b=\"0\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(-10_000, spec.ScRgb.R.Units);
        Assert.AreEqual(150_000, spec.ScRgb.G.Units);
        Assert.AreEqual(0, spec.ScRgb.B.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void ScRgb_MissingAttributesReadAsZeroWithPs0410ForEach()
    {
        using Harness h = Fill("<a:scrgbClr g=\"40000\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.ScRgb, spec.Kind);
        Assert.AreEqual(0, spec.ScRgb.R.Units);
        Assert.AreEqual(40_000, spec.ScRgb.G.Units);
        Assert.AreEqual(0, spec.ScRgb.B.Units);
        h.Sink.AssertCount("PS0410", 2);
        h.Sink.AssertCount(2);
        CollectionAssert.AreEquivalent(
            s_missingScRgbPaths,
            h.Sink.With("PS0410").Select(d => d.Location!.XmlPath).ToArray());
    }

    [TestMethod]
    public void ScRgb_InvalidAttributeReadsAsZeroWithPs0410()
    {
        using Harness h = Fill("<a:scrgbClr r=\"half\" g=\"0\" b=\"0\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(0, spec.ScRgb.R.Units);
        _ = h.Sink.Only("PS0410");
    }

    // ---- HSL --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Hsl_ReadsHueInSixtyThousandthsOfADegreeAndThePercentages()
    {
        using Harness h = Fill("<a:hslClr hue=\"10800000\" sat=\"50000\" lum=\"75%\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Hsl, spec.Kind);
        Assert.AreEqual(180 * 60_000, spec.Hsl.Hue.Units);
        Assert.AreEqual(50_000, spec.Hsl.Saturation.Units);
        Assert.AreEqual(75_000, spec.Hsl.Luminance.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Hsl_MissingAttributesReadAsZeroWithPs0410()
    {
        using Harness h = Fill("<a:hslClr sat=\"100000\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(0, spec.Hsl.Hue.Units);
        Assert.AreEqual(100_000, spec.Hsl.Saturation.Units);
        Assert.AreEqual(0, spec.Hsl.Luminance.Units);
        h.Sink.AssertCount("PS0410", 2);
        h.Sink.AssertCount(2);
    }

    [TestMethod]
    public void Hsl_HueOfAFullTurnIsNormalizedAndReported()
    {
        using Harness h = Fill("<a:hslClr hue=\"21600000\" sat=\"0\" lum=\"0\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(0, spec.Hsl.Hue.Units);
        _ = h.Sink.Only("PS0411");
    }

    // ---- system -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void System_ReadsTheColorAndTheLastColor()
    {
        using Harness h = Fill("<a:sysClr val=\"windowText\" lastClr=\"0A0B0c\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.System, spec.Kind);
        Assert.AreEqual(SystemColor.WindowText, spec.System);
        Assert.AreEqual(new Rgb24(0x0A, 0x0B, 0x0C), spec.LastColor);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void System_WithoutLastColorHasNone_AndATokenStartingWithADigitIsRecognized()
    {
        using Harness h = Fill("<a:sysClr val=\"3dDkShadow\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(SystemColor.ThreeDDarkShadow, spec.System);
        Assert.IsNull(spec.LastColor);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void System_UnknownTokenKeepsTheRawTextAndTheLastColor()
    {
        using Harness h = Fill("<a:sysClr val=\"WindowText\" lastClr=\"112233\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.System, spec.Kind);
        Assert.AreEqual(SystemColor.Unknown, spec.System);
        Assert.AreEqual("WindowText", spec.UnknownToken);
        Assert.AreEqual(new Rgb24(0x11, 0x22, 0x33), spec.LastColor);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void System_InvalidLastColorIsDroppedWithPs0417()
    {
        using Harness h = Fill("<a:sysClr val=\"window\" lastClr=\"12345\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(SystemColor.Window, spec.System);
        Assert.IsNull(spec.LastColor);
        _ = h.Sink.Only("PS0417");
    }

    [TestMethod]
    public void System_MissingValueGivesAnUnknownSystemColorWithAnEmptyTokenAndPs0410()
    {
        using Harness h = Fill("<a:sysClr lastClr=\"112233\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.System, spec.Kind);
        Assert.AreEqual(SystemColor.Unknown, spec.System);
        Assert.AreEqual(string.Empty, spec.UnknownToken);
        _ = h.Sink.Only("PS0410");
    }

    // ---- scheme -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("bg1", SchemeColor.Background1)]
    [DataRow("tx2", SchemeColor.Text2)]
    [DataRow("accent6", SchemeColor.Accent6)]
    [DataRow("hlink", SchemeColor.Hyperlink)]
    [DataRow("folHlink", SchemeColor.FollowedHyperlink)]
    [DataRow("phClr", SchemeColor.PlaceholderColor)]
    [DataRow("dk1", SchemeColor.Dark1)]
    [DataRow("lt2", SchemeColor.Light2)]
    public void Scheme_ReadsTheSlot(string token, SchemeColor expected)
    {
        using Harness h = Fill("<a:schemeClr val=\"" + token + "\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Scheme, spec.Kind);
        Assert.AreEqual(expected, spec.Scheme);
        Assert.IsNull(spec.UnknownToken);
        h.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("Accent1")]
    [DataRow("accent7")]
    [DataRow("")]
    public void Scheme_UnknownTokenKeepsTheRawTextWithoutADiagnosticOfItsOwn(string token)
    {
        using Harness h = Fill("<a:schemeClr val=\"" + token + "\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Scheme, spec.Kind);
        Assert.AreEqual(SchemeColor.Unknown, spec.Scheme);
        Assert.AreEqual(token, spec.UnknownToken);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Scheme_MissingValueGivesAnUnknownSlotWithAnEmptyTokenAndPs0410()
    {
        using Harness h = Fill("<a:schemeClr/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Scheme, spec.Kind);
        Assert.AreEqual(SchemeColor.Unknown, spec.Scheme);
        Assert.AreEqual(string.Empty, spec.UnknownToken);
        _ = h.Sink.Only("PS0410");
    }

    // ---- preset -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("black", PresetColor.Black)]
    [DataRow("dkBlue", PresetColor.DkBlue)]
    [DataRow("ltGray", PresetColor.LtGray)]
    public void Preset_ReadsTheMemberOfTheToken_AliasesIncluded(string token, PresetColor expected)
    {
        using Harness h = Fill("<a:prstClr val=\"" + token + "\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(expected, spec.Preset);
        Assert.AreEqual(token, PresetColors.GetToken(spec.Preset));
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Preset_UnknownTokenKeepsTheRawText()
    {
        using Harness h = Fill("<a:prstClr val=\"Black\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(PresetColor.Unknown, spec.Preset);
        Assert.AreEqual("Black", spec.UnknownToken);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Preset_MissingValueGivesAnUnknownPresetWithAnEmptyTokenAndPs0410()
    {
        using Harness h = Fill("<a:prstClr/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(PresetColor.Unknown, spec.Preset);
        Assert.AreEqual(string.Empty, spec.UnknownToken);
        _ = h.Sink.Only("PS0410");
    }

    // ---- unknown elements -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownElement_BecomesAnUnknownSpecHoldingTheWholeElementAsXml()
    {
        using Harness h = Fill("<a:labClr l=\"50000\"><a:detail k=\"v\"/>text</a:labClr>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Unknown, spec.Kind);
        Assert.IsNotNull(spec.UnknownToken);
        var element = XElement.Parse(spec.UnknownToken);
        Assert.AreEqual(XName.Get("labClr", A), element.Name);
        Assert.AreEqual("50000", (string?)element.Attribute("l"));
        XElement child = element.Elements().Single();
        Assert.AreEqual(XName.Get("detail", A), child.Name);
        Assert.AreEqual("v", (string?)child.Attribute("k"));
        Assert.AreEqual("text", element.Nodes().OfType<XText>().Single().Value);
        Assert.AreEqual(0, h.Extras.Elements.Count);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void UnknownElement_IsTheChoice_AndALaterKnownColorIsAnExtra()
    {
        using Harness h = Fill("<a:labClr/><a:srgbClr val=\"FF0000\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Unknown, spec.Kind);
        Assert.AreEqual(XName.Get("labClr", A), XElement.Parse(spec.UnknownToken!).Name);
        (string xml, int index) = h.Extras.Elements.Single();
        Assert.AreEqual(1, index);
        Assert.AreEqual(XName.Get("srgbClr", A), XElement.Parse(xml).Name);
        _ = h.Sink.Only("PS0406");
    }

    // ---- several choices --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TwoChoices_TheFirstIsUsedAndTheSecondGoesToTheSinkWithPs0406()
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"/><a:schemeClr val=\"accent1\"><a:lumMod val=\"50000\"/></a:schemeClr>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.Srgb, spec.Kind);
        Assert.AreEqual(new Rgb24(0xFF, 0, 0), spec.Srgb);

        (string xml, int index) = h.Extras.Elements.Single();
        Assert.AreEqual(1, index);
        var kept = XElement.Parse(xml);
        Assert.AreEqual(XName.Get("schemeClr", A), kept.Name);
        Assert.AreEqual("accent1", (string?)kept.Attribute("val"));
        XElement transform = kept.Elements().Single();
        Assert.AreEqual(XName.Get("lumMod", A), transform.Name);
        Assert.AreEqual("50000", (string?)transform.Attribute("val"));

        Diagnostic diagnostic = h.Sink.Only("PS0406");
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual("a:root/a:solidFill/a:schemeClr", diagnostic.Location!.XmlPath);
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    public void ThreeChoices_EveryLaterOneIsKeptInOrderWithItsPosition_AndTheDiagnosticIsReportedOnce()
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"/>\n  <a:prstClr val=\"red\"/><a:sysClr val=\"window\"/><a:srgbClr val=\"00FF00\"/>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(new Rgb24(0xFF, 0, 0), spec.Srgb);
        CollectionAssert.AreEqual(s_extraIndexes, h.Extras.Elements.Select(e => e.Index).ToArray());
        CollectionAssert.AreEqual(
            s_extraNames,
            h.Extras.Elements.Select(e => XElement.Parse(e.Xml).Name.LocalName).ToArray());
        h.Sink.AssertCount("PS0406", 1);
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    public void TwoChoices_WithoutASinkTheExtraIsDroppedAndStillReported()
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"/><a:srgbClr val=\"00FF00\"/>");
        ColorSpec? spec = DrawingColorReader.ReadChoice(h.Reader, h.Values);
        Assert.IsNotNull(spec);
        Assert.AreEqual(new Rgb24(0xFF, 0, 0), spec.Srgb);
        _ = h.Sink.Only("PS0406");
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    // ---- the parent and the position of the reader --------------------------------------------------------------------------------------

    [TestMethod]
    public void EmptyParent_HasNoChoiceAndTheReaderStaysOnItsStartTag()
    {
        using Harness h = new("<a:solidFill/><a:next/>");
        Assert.IsNull(h.Read());
        Assert.AreEqual("Element:solidFill", h.Position());
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void ParentWithOnlyWhiteSpaceAndComments_HasNoChoice()
    {
        using Harness h = new("<a:solidFill>\n  <!-- none -->\n</a:solidFill><a:next/>");
        Assert.IsNull(h.Read());
        Assert.AreEqual("EndElement:solidFill", h.Position());
        _ = h.Reader.Read();
        Assert.AreEqual("Element:next", h.Position());
    }

    [TestMethod]
    [DataRow("<a:srgbClr val=\"FF0000\"/>")]
    [DataRow("<a:srgbClr val=\"FF0000\"></a:srgbClr>")]
    [DataRow("<a:srgbClr val=\"FF0000\"><a:alpha val=\"50000\"/><a:lumMod val=\"50000\"><a:deep/></a:lumMod></a:srgbClr>")]
    [DataRow("<a:labClr l=\"1\"/>")]
    [DataRow("<a:srgbClr val=\"FF0000\"/><a:prstClr val=\"red\"/>")]
    public void TheReaderEndsOnTheEndTagOfTheParent_WhateverTheContentOfTheColor(string color)
    {
        using Harness h = new("<a:solidFill>" + color + "</a:solidFill><a:next/>");
        Assert.IsNotNull(h.Read());
        Assert.AreEqual("EndElement:solidFill", h.Position());
        Assert.AreEqual(1, h.Reader.Depth);
        Assert.IsTrue(h.Reader.Read());
        Assert.AreEqual("Element:next", h.Position());
    }

    [TestMethod]
    public void TheContentOfAColorElementIsSkippedUntilTheTransformReaderIsAttached()
    {
        using Harness h = Fill("<a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/><a:foreign/></a:schemeClr>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(SchemeColor.Accent1, spec.Scheme);
        h.Sink.AssertNone();
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    public void TheParentCanBeAnyElement_AndItsOwnAttributesAreNotRead()
    {
        using Harness h = new("<a:gs pos=\"50000\"><a:srgbClr val=\"102030\"/></a:gs>");
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(new Rgb24(0x10, 0x20, 0x30), spec.Srgb);
        Assert.AreEqual("EndElement:gs", h.Position());
    }

    [TestMethod]
    public void TheReaderMayBeOnAnAttributeOfTheParent()
    {
        using Harness h = new("<a:gs pos=\"50000\"><a:srgbClr val=\"102030\"/></a:gs>");
        Assert.IsTrue(h.Reader.MoveToFirstAttribute());
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(new Rgb24(0x10, 0x20, 0x30), spec.Srgb);
    }

    [TestMethod]
    public void ArgumentsAreChecked()
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"/>");
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorReader.ReadChoice(null!, h.Values));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorReader.ReadChoice(h.Reader, null!));
        _ = h.Reader.Read();
        _ = h.Reader.Read();
        _ = h.Reader.Read();
        Assert.AreEqual(XmlNodeType.EndElement, h.Reader.NodeType);
        _ = Assert.ThrowsExactly<ArgumentException>(() => DrawingColorReader.ReadChoice(h.Reader, h.Values));
    }

    // ---- value syntax and conformance -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Strict_ReadsTheSameWithTheSameCode()
    {
        using Harness h = Fill("<a:scrgbClr r=\"50%\" g=\"25%\" b=\"100%\"/>", ConformanceClass.Strict);
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(ColorKind.ScRgb, spec.Kind);
        Assert.AreEqual(50_000, spec.ScRgb.R.Units);
        Assert.AreEqual(25_000, spec.ScRgb.G.Units);
        Assert.AreEqual(100_000, spec.ScRgb.B.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Strict_IntegerPercentagesAreAcceptedAndNoted()
    {
        using Harness h = Fill("<a:hslClr hue=\"5400000\" sat=\"50000\" lum=\"50%\"/>", ConformanceClass.Strict);
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(90 * 60_000, spec.Hsl.Hue.Units);
        Assert.AreEqual(50_000, spec.Hsl.Saturation.Units);
        Assert.AreEqual(50_000, spec.Hsl.Luminance.Units);
        h.Sink.AssertCount("PS0412", 1);
        h.Sink.AssertCount(1);
    }

    [TestMethod]
    public void Strict_AllModelsAndUnknownElementsAreReadInTheStrictNamespace()
    {
        using Harness h = Fill(
            "<a:srgbClr val=\"010203\"/><a:schemeClr val=\"tx1\"/>",
            ConformanceClass.Strict);
        ColorSpec? spec = h.Read();
        Assert.IsNotNull(spec);
        Assert.AreEqual(new Rgb24(1, 2, 3), spec.Srgb);
        (string xml, int _) = h.Extras.Elements.Single();

        // Names are Transitional for the mappers, and so is the XML that is kept.
        Assert.AreEqual(XName.Get("schemeClr", A), XElement.Parse(xml).Name);
        _ = h.Sink.Only("PS0406");
    }
}
