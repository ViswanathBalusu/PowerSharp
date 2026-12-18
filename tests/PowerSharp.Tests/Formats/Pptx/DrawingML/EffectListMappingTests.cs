// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of the effect list reader and writer (<see cref="EffectListReader"/>, <see cref="EffectListWriter"/>, T10.03.02). The expected records and the golden XML are worked
/// out by hand from the effect elements of ECMA-376 Part 1 section 20.1.8 (attribute names, order and defaults, the child order of <c>CT_EffectList</c>) as spec 10
/// SR-FMT-061 to SR-FMT-069 list them, and from the units of spec 10 section 3.2 (EMU, 1/60,000 degree, 1/100,000), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-060")]
[Requirement("SR-FMT-061")]
[Requirement("SR-FMT-062")]
[Requirement("SR-FMT-063")]
[Requirement("SR-FMT-064")]
[Requirement("SR-FMT-065")]
[Requirement("SR-FMT-066")]
[Requirement("SR-FMT-067")]
[Requirement("SR-FMT-068")]
[Requirement("SR-FMT-069")]
[Requirement("SR-FMT-113")]
public sealed class EffectListMappingTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string X = "urn:test:x";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0x00, 0x00, 0x00);

    // Every effect with every attribute away from its default, in schema order.
    private const string FullList =
        "<a:effectLst>"
        + "<a:blur rad=\"25400\" grow=\"0\"/>"
        + "<a:fillOverlay blend=\"mult\"><a:solidFill>" + Blue + "</a:solidFill></a:fillOverlay>"
        + "<a:glow rad=\"63500\">" + Red + "</a:glow>"
        + "<a:innerShdw blurRad=\"12700\" dist=\"25400\" dir=\"5400000\">" + Blue + "</a:innerShdw>"
        + "<a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" sx=\"90000\" sy=\"-23000\" kx=\"-1200000\" ky=\"600000\" algn=\"tl\" rotWithShape=\"0\">" + Red + "</a:outerShdw>"
        + "<a:prstShdw prst=\"shdw17\" dist=\"76200\" dir=\"13500000\">" + Blue + "</a:prstShdw>"
        + "<a:reflection blurRad=\"6350\" stA=\"52000\" stPos=\"1000\" endA=\"300\" endPos=\"35000\" dist=\"5000\" dir=\"5400000\" fadeDir=\"5500000\" sx=\"80000\" sy=\"-100000\""
        + " kx=\"100\" ky=\"-200\" algn=\"bl\" rotWithShape=\"0\"/>"
        + "<a:softEdge rad=\"127000\"/>"
        + "</a:effectLst>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static EffectList FullListRecord()
    {
        return new EffectList(
            Blur: new Blur(new Length(25_400), Grow: false),
            FillOverlay: new FillOverlay(Fill.Solid(s_blue), BlendMode.Multiply),
            Glow: new Glow(s_red, new Length(63_500)),
            InnerShadow: new InnerShadow(s_blue, new Length(12_700), new Length(25_400), new Angle(5_400_000)),
            OuterShadow: new OuterShadow(
                s_red,
                new Length(50_800),
                new Length(38_100),
                new Angle(2_700_000),
                new Ratio(90_000),
                new Ratio(-23_000),
                new Angle(-1_200_000),
                new Angle(600_000),
                RectAlignment.TopLeft,
                RotateWithShape: false),
            PresetShadow: new PresetShadow(PresetShadowKind.Shadow17, s_blue, new Length(76_200), new Angle(13_500_000)),
            Reflection: new Reflection(
                BlurRadius: new Length(6_350),
                StartOpacity: new Ratio(52_000),
                StartPosition: new Ratio(1_000),
                EndOpacity: new Ratio(300),
                EndPosition: new Ratio(35_000),
                Distance: new Length(5_000),
                Direction: new Angle(5_400_000),
                FadeDirection: new Angle(5_500_000),
                ScaleX: new Ratio(80_000),
                ScaleY: new Ratio(-100_000),
                SkewX: new Angle(100),
                SkewY: new Angle(-200),
                Alignment: RectAlignment.BottomLeft,
                RotateWithShape: false),
            SoftEdge: new SoftEdge(new Length(127_000)));
    }

    // The relationships of the part that is read; the fixtures have no images, so the host leads nowhere.
    private static RelationshipBlipHost ReadHost()
    {
        return new RelationshipBlipHost(new RelationshipCollection(PartName.Parse(SlidePart)), static _ => null);
    }

    private static RelationshipBlipWriteHost WriteHost()
    {
        return new RelationshipBlipWriteHost(new RelationshipCollection(PartName.Parse(SlidePart)), static image => image.PartName is { } name ? PartName.Parse(name) : null);
    }

    // A part <p:root ...>INNER</p:root>; the reader is moved to the first a:effectLst.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly PptxReadContext _context;

        public Harness(string inner)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            _context = new PptxReadContext(_scope);
            string xml = "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\">" + inner + "</p:root>";
            Reader = _context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        public EffectListReadResult ReadList()
        {
            while (Reader.Read())
            {
                if (EffectListReader.IsEffectList(Reader))
                {
                    return EffectListReader.Read(_context, Reader, ReadHost());
                }
            }

            Assert.Fail("The fixture has no a:effectLst.");
            return default;
        }

        public EffectListReadResult ReadWithoutMoving()
        {
            return EffectListReader.Read(_context, Reader, ReadHost());
        }

        public string NextElement()
        {
            while (Reader.Read())
            {
                if (Reader.NodeType == XmlNodeType.Element)
                {
                    return Reader.LocalName;
                }
            }

            return "(end)";
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static EffectListReadResult Read(string xml, out RecordingDiagnosticsSink sink)
    {
        using var h = new Harness(xml);
        EffectListReadResult result = h.ReadList();
        sink = h.Sink;
        return result;
    }

    private static EffectList ReadClean(string xml)
    {
        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return result.List;
    }

    // Writes <p:root ...>BODY</p:root> and returns what is inside the root.
    private static string Write(Action<PptxXmlWriter> body, OoxmlConformance conformance = OoxmlConformance.Transitional, RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            writer.StartRoot("root", namespaces);
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int start = text.IndexOf("<p:root", StringComparison.Ordinal);
        int open = text.IndexOf('>', start);
        if (text[open - 1] == '/')
        {
            return string.Empty;
        }

        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    private static string WriteList(EffectList? list, EffectListReadDetails? details = null, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        return Write(writer => EffectListWriter.Write(writer, list, WriteHost(), details), conformance);
    }

    // Reads a fixture and writes what was read with its details.
    private static string RoundTrip(string xml)
    {
        EffectListReadResult result = Read(xml, out _);
        return WriteList(result.List, result.Details);
    }

    // Compares hand-written XML with what was written as infosets: elements the reader kept come back as raw XML with their own namespace declarations.
    private static void AssertEquivalent(string expected, string actual, string? message = null)
    {
        Assert.IsTrue(XNode.DeepEquals(Parse(expected), Parse(actual)), (message ?? string.Empty) + "\nExpected: " + expected + "\nActual:   " + actual);
    }

    private static XElement Parse(string inner)
    {
        var root = XElement.Parse("<w xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\">" + inner + "</w>");
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    // The writer's spelling of hand-written XML: a space before "/>".
    private static string Canonical(string xml)
    {
        return xml.Replace("/>", " />", StringComparison.Ordinal).Replace("  />", " />", StringComparison.Ordinal);
    }

    // ---- recognition and position -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void IsEffectList_AndIsEffectProperties_RecognizeTheDrawingMlElements()
    {
        using var h = new Harness("<a:effectLst/><a:effectDag/><p:effectLst/><a:solidFill/>");
        Assert.AreEqual("root", h.NextElement());
        Assert.AreEqual("effectLst", h.NextElement());
        Assert.IsTrue(EffectListReader.IsEffectList(h.Reader));
        Assert.IsTrue(EffectListReader.IsEffectProperties(h.Reader));
        Assert.AreEqual("effectDag", h.NextElement());
        Assert.IsFalse(EffectListReader.IsEffectList(h.Reader));
        Assert.IsTrue(EffectListReader.IsEffectProperties(h.Reader));
        Assert.AreEqual("effectLst", h.NextElement());
        Assert.IsFalse(EffectListReader.IsEffectList(h.Reader), "Another namespace.");
        Assert.IsFalse(EffectListReader.IsEffectProperties(h.Reader));
        Assert.AreEqual("solidFill", h.NextElement());
        Assert.IsFalse(EffectListReader.IsEffectProperties(h.Reader));
    }

    [TestMethod]
    public void Read_NotOnAnEffectList_Throws()
    {
        using var h = new Harness("<a:solidFill/>");
        Assert.AreEqual("root", h.NextElement());
        Assert.AreEqual("solidFill", h.NextElement());
        _ = Assert.ThrowsExactly<ArgumentException>(() => h.ReadWithoutMoving());
    }

    [TestMethod]
    public void Read_EndsAtTheEndOfTheList()
    {
        using (var h = new Harness("<a:effectLst><a:glow>" + Red + "</a:glow></a:effectLst><a:after/>"))
        {
            _ = h.ReadList();
            Assert.AreEqual(XmlNodeType.EndElement, h.Reader.NodeType);
            Assert.AreEqual("effectLst", h.Reader.LocalName);
            Assert.AreEqual("after", h.NextElement());
        }

        using (var h = new Harness("<a:effectLst/><a:after/>"))
        {
            _ = h.ReadList();
            Assert.AreEqual(XmlNodeType.Element, h.Reader.NodeType);
            Assert.AreEqual("effectLst", h.Reader.LocalName);
            Assert.AreEqual("after", h.NextElement());
        }
    }

    // ---- reading (SR-FMT-060 to SR-FMT-069) -------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:effectLst/>")]
    [DataRow("<a:effectLst></a:effectLst>")]
    public void Read_EmptyList_IsTheExplicitNoEffects(string xml)
    {
        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);

        Assert.AreSame(EffectList.Empty, result.List);
        Assert.IsTrue(result.List.IsEmpty);
        Assert.AreSame(EffectListReadDetails.Empty, result.Details);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_EveryEffectWithEveryAttribute_MapsToTheRecords()
    {
        EffectList list = ReadClean(FullList);

        Assert.AreEqual(FullListRecord(), list);
    }

    [TestMethod]
    public void Read_EffectsWithoutAttributes_TakeTheSchemaDefaults()
    {
        EffectList list = ReadClean(
            "<a:effectLst><a:blur/><a:glow>" + Red + "</a:glow><a:innerShdw>" + Red + "</a:innerShdw><a:outerShdw>" + Red + "</a:outerShdw>"
            + "<a:prstShdw prst=\"shdw1\">" + Red + "</a:prstShdw><a:reflection/><a:softEdge rad=\"0\"/></a:effectLst>");

        Assert.AreEqual(new Blur(Length.Zero, Grow: true), list.Blur);
        Assert.AreEqual(new Glow(s_red, Length.Zero), list.Glow);
        Assert.AreEqual(new InnerShadow(s_red, Length.Zero, Length.Zero, Angle.Zero), list.InnerShadow);
        Assert.AreEqual(
            new OuterShadow(s_red, Length.Zero, Length.Zero, Angle.Zero, new Ratio(100_000), new Ratio(100_000), Angle.Zero, Angle.Zero, RectAlignment.Bottom, RotateWithShape: true),
            list.OuterShadow);
        Assert.AreEqual(new PresetShadow(PresetShadowKind.Shadow1, s_red, Length.Zero, Angle.Zero), list.PresetShadow);
        Assert.AreEqual(
            new Reflection(
                Length.Zero, new Ratio(100_000), Ratio.Zero, Ratio.Zero, new Ratio(100_000), Length.Zero, Angle.Zero, new Angle(5_400_000),
                new Ratio(100_000), new Ratio(100_000), Angle.Zero, Angle.Zero, RectAlignment.Bottom, RotateWithShape: true),
            list.Reflection);
        Assert.AreEqual(new SoftEdge(Length.Zero), list.SoftEdge);
        Assert.IsNull(list.FillOverlay);
    }

    [TestMethod]
    public void Read_EffectsOutOfSchemaOrder_ReadAsInOrder_AndAreWrittenInSchemaOrder()
    {
        // The children of FullList in reverse order (SR-FMT-061: read in any order).
        string reversed =
            "<a:effectLst>"
            + "<a:softEdge rad=\"127000\"/>"
            + "<a:reflection blurRad=\"6350\" stA=\"52000\" stPos=\"1000\" endA=\"300\" endPos=\"35000\" dist=\"5000\" dir=\"5400000\" fadeDir=\"5500000\" sx=\"80000\" sy=\"-100000\""
            + " kx=\"100\" ky=\"-200\" algn=\"bl\" rotWithShape=\"0\"/>"
            + "<a:prstShdw prst=\"shdw17\" dist=\"76200\" dir=\"13500000\">" + Blue + "</a:prstShdw>"
            + "<a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" sx=\"90000\" sy=\"-23000\" kx=\"-1200000\" ky=\"600000\" algn=\"tl\" rotWithShape=\"0\">" + Red + "</a:outerShdw>"
            + "<a:innerShdw blurRad=\"12700\" dist=\"25400\" dir=\"5400000\">" + Blue + "</a:innerShdw>"
            + "<a:glow rad=\"63500\">" + Red + "</a:glow>"
            + "<a:fillOverlay blend=\"mult\"><a:solidFill>" + Blue + "</a:solidFill></a:fillOverlay>"
            + "<a:blur rad=\"25400\" grow=\"0\"/>"
            + "</a:effectLst>";

        EffectList list = ReadClean(reversed);

        Assert.AreEqual(FullListRecord(), list);
        Assert.AreEqual(Canonical(FullList), RoundTrip(reversed), "The writer never emits the children out of schema order (SR-FMT-113).");
    }

    [TestMethod]
    public void Read_OneEffectAmongUnknownElements_ReadsTheEffect()
    {
        EffectListReadResult result = Read("<a:effectLst><p:before/><a:softEdge rad=\"12700\"/><a:unknown v=\"1\"/></a:effectLst>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new EffectList(SoftEdge: new SoftEdge(new Length(12_700))), result.List);
        string[] parents = ["effectLst", "effectLst"];
        CollectionAssert.AreEqual(parents, result.Details.PreservedElements.Select(static element => element.Parent).ToArray());
        AssertEquivalent("<a:effectLst><a:softEdge rad=\"12700\"/><p:before/><a:unknown v=\"1\"/></a:effectLst>", WriteList(result.List, result.Details), "Elements that are not effects go to the end.");
        sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    [DataRow("over", BlendMode.Over)]
    [DataRow("mult", BlendMode.Multiply)]
    [DataRow("screen", BlendMode.Screen)]
    [DataRow("darken", BlendMode.Darken)]
    [DataRow("lighten", BlendMode.Lighten)]
    public void Read_FillOverlay_MapsEveryBlendMode(string token, BlendMode expected)
    {
        EffectList list = ReadClean("<a:effectLst><a:fillOverlay blend=\"" + token + "\"><a:noFill/></a:fillOverlay></a:effectLst>");

        Assert.AreEqual(new FillOverlay(Fill.None, expected), list.FillOverlay);
        Assert.AreEqual("<a:effectLst><a:fillOverlay blend=\"" + token + "\"><a:noFill /></a:fillOverlay></a:effectLst>", WriteList(list));
    }

    [TestMethod]
    public void Read_FillOverlay_ReadsAnyFillKind()
    {
        EffectList list = ReadClean(
            "<a:effectLst><a:fillOverlay blend=\"screen\"><a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst>"
            + "<a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill></a:fillOverlay></a:effectLst>");

        var gradient = (GradientFill)list.FillOverlay!.Fill;
        Assert.AreEqual(BlendMode.Screen, list.FillOverlay.Blend);
        Assert.AreEqual(2, gradient.Stops.Count);
        Assert.AreEqual(new GradientStop(new Ratio(100_000), s_blue), gradient.Stops[1]);
        Assert.AreEqual(new LinearShading(new Angle(5_400_000), false), gradient.Shading);
    }

    [TestMethod]
    [DataRow("shdw1", PresetShadowKind.Shadow1)]
    [DataRow("shdw2", PresetShadowKind.Shadow2)]
    [DataRow("shdw9", PresetShadowKind.Shadow9)]
    [DataRow("shdw10", PresetShadowKind.Shadow10)]
    [DataRow("shdw19", PresetShadowKind.Shadow19)]
    [DataRow("shdw20", PresetShadowKind.Shadow20)]
    public void Read_PresetShadow_MapsTheTokens(string token, PresetShadowKind expected)
    {
        EffectList list = ReadClean("<a:effectLst><a:prstShdw prst=\"" + token + "\">" + Red + "</a:prstShdw></a:effectLst>");

        Assert.AreEqual(new PresetShadow(expected, s_red), list.PresetShadow);
        Assert.AreEqual("<a:effectLst><a:prstShdw prst=\"" + token + "\"><a:srgbClr val=\"FF0000\" /></a:prstShdw></a:effectLst>", WriteList(list));
    }

    [TestMethod]
    [DataRow("tl", RectAlignment.TopLeft)]
    [DataRow("t", RectAlignment.Top)]
    [DataRow("tr", RectAlignment.TopRight)]
    [DataRow("l", RectAlignment.Left)]
    [DataRow("ctr", RectAlignment.Center)]
    [DataRow("r", RectAlignment.Right)]
    [DataRow("bl", RectAlignment.BottomLeft)]
    [DataRow("b", RectAlignment.Bottom)]
    [DataRow("br", RectAlignment.BottomRight)]
    public void Read_Alignment_MapsEveryToken_OfBothElements(string token, RectAlignment expected)
    {
        EffectList list = ReadClean(
            "<a:effectLst><a:outerShdw algn=\"" + token + "\">" + Red + "</a:outerShdw><a:reflection algn=\"" + token + "\"/></a:effectLst>");

        Assert.AreEqual(expected, list.OuterShadow!.Alignment);
        Assert.AreEqual(expected, list.Reflection!.Alignment);
    }

    [TestMethod]
    public void Read_ColorChoice_KeepsTheDeclaredColorWithItsTransforms()
    {
        EffectList list = ReadClean("<a:effectLst><a:glow rad=\"101600\"><a:schemeClr val=\"accent1\"><a:alpha val=\"40000\"/><a:satMod val=\"175000\"/></a:schemeClr></a:glow></a:effectLst>");

        ColorSpec color = list.Glow!.Color;
        Assert.AreEqual(ColorKind.Scheme, color.Kind);
        Assert.AreEqual(SchemeColor.Accent1, color.Scheme);
        Assert.AreEqual(2, color.Transforms.Count);
        Assert.AreEqual(
            "<a:effectLst><a:glow rad=\"101600\"><a:schemeClr val=\"accent1\"><a:alpha val=\"40000\" /><a:satMod val=\"175000\" /></a:schemeClr></a:glow></a:effectLst>",
            WriteList(list));
    }

    // ---- faults -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnknownTokens_ReadAsTheDefault_ReportPS1002_AndAreWrittenBack()
    {
        string xml = "<a:effectLst><a:fillOverlay blend=\"hardLight\"><a:noFill/></a:fillOverlay><a:outerShdw algn=\"middle\">" + Red + "</a:outerShdw>"
            + "<a:prstShdw prst=\"shdw21\">" + Red + "</a:prstShdw><a:reflection algn=\"Bottom\"/></a:effectLst>";

        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(BlendMode.Over, result.List.FillOverlay!.Blend);
        Assert.AreEqual(RectAlignment.Bottom, result.List.OuterShadow!.Alignment);
        Assert.AreEqual(new PresetShadow(PresetShadowKind.Unknown, s_red, RawToken: "shdw21"), result.List.PresetShadow);
        Assert.AreEqual(RectAlignment.Bottom, result.List.Reflection!.Alignment, "Tokens are case-sensitive.");
        Assert.AreEqual("hardLight", result.Details.GetUnknownToken("fillOverlay@blend"));
        Assert.AreEqual("middle", result.Details.GetUnknownToken("outerShdw@algn"));
        Assert.AreEqual("Bottom", result.Details.GetUnknownToken("reflection@algn"));
        sink.AssertCount("PS1002", 4);
        Assert.AreEqual(Canonical(xml), WriteList(result.List, result.Details));
    }

    [TestMethod]
    public void Write_AnEditedValue_ReplacesTheUnknownToken()
    {
        EffectListReadResult result = Read("<a:effectLst><a:outerShdw algn=\"middle\">" + Red + "</a:outerShdw></a:effectLst>", out _);
        EffectList edited = result.List with { OuterShadow = result.List.OuterShadow! with { Alignment = RectAlignment.Center } };

        Assert.AreEqual("<a:effectLst><a:outerShdw algn=\"ctr\"><a:srgbClr val=\"FF0000\" /></a:outerShdw></a:effectLst>", WriteList(edited, result.Details));
    }

    [TestMethod]
    public void Read_MissingRequiredAttributes_ReportPS0410()
    {
        EffectListReadResult result = Read("<a:effectLst><a:fillOverlay><a:noFill/></a:fillOverlay><a:prstShdw>" + Red + "</a:prstShdw><a:softEdge/></a:effectLst>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new FillOverlay(Fill.None, BlendMode.Over), result.List.FillOverlay);
        Assert.AreEqual(new PresetShadow(PresetShadowKind.Unknown, s_red), result.List.PresetShadow);
        Assert.IsNull(result.List.PresetShadow!.RawToken);
        Assert.AreEqual(new SoftEdge(Length.Zero), result.List.SoftEdge);
        sink.AssertCount("PS0410", 3);

        // The required blend and radius are written, which repairs the file; a preset that was never named stays without prst.
        Assert.AreEqual(
            "<a:effectLst><a:fillOverlay blend=\"over\"><a:noFill /></a:fillOverlay><a:prstShdw><a:srgbClr val=\"FF0000\" /></a:prstShdw><a:softEdge rad=\"0\" /></a:effectLst>",
            WriteList(result.List, result.Details));
    }

    [TestMethod]
    [DataRow("<a:effectLst><a:fillOverlay blend=\"over\"/></a:effectLst>")]
    [DataRow("<a:effectLst><a:fillOverlay blend=\"over\"><a:bogus/></a:fillOverlay></a:effectLst>")]
    [DataRow("<a:effectLst><a:fillOverlay blend=\"over\"><a:solidFill/></a:fillOverlay></a:effectLst>")]
    public void Read_FillOverlayWithoutAFill_ReadsNoFillWithPS0410(string xml)
    {
        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new FillOverlay(Fill.None, BlendMode.Over), result.List.FillOverlay);
        sink.AssertCount("PS0410", 1);
    }

    [TestMethod]
    public void Read_ValuesOutsideTheirTypes_AreClampedWithPS0411()
    {
        EffectListReadResult result = Read("<a:effectLst><a:glow rad=\"-5\">" + Red + "</a:glow><a:reflection stA=\"150000\"/></a:effectLst>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(Length.Zero, result.List.Glow!.Radius, "ST_PositiveCoordinate starts at 0.");
        Assert.AreEqual(new Ratio(100_000), result.List.Reflection!.StartOpacity, "ST_PositiveFixedPercentage ends at 100,000.");
        sink.AssertCount("PS0411", 2);
    }

    [TestMethod]
    public void Read_InvalidValue_ReadsAsTheDefaultWithPS0410()
    {
        EffectListReadResult result = Read("<a:effectLst><a:blur rad=\"wide\" grow=\"maybe\"/></a:effectLst>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new Blur(Length.Zero, Grow: true), result.List.Blur);
        Assert.IsTrue(sink.Diagnostics.Count >= 2);
        sink.AssertNone("PS1002");
    }

    // ---- absent colors -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_EffectsWithoutAColor_ReadAsBlack_AndTheColorStaysOutOnWrite()
    {
        string xml = "<a:effectLst><a:glow rad=\"12700\"/><a:innerShdw dist=\"1\"/><a:outerShdw blurRad=\"2\"/><a:prstShdw prst=\"shdw3\"/></a:effectLst>";

        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(s_black, result.List.Glow!.Color);
        Assert.AreEqual(s_black, result.List.InnerShadow!.Color);
        Assert.AreEqual(s_black, result.List.OuterShadow!.Color);
        Assert.AreEqual(s_black, result.List.PresetShadow!.Color);
        Assert.IsTrue(result.Details.IsColorAbsent("glow"));
        Assert.IsTrue(result.Details.IsColorAbsent("prstShdw"));
        sink.AssertNone();
        Assert.AreEqual(Canonical(xml), WriteList(result.List, result.Details));
    }

    [TestMethod]
    public void Write_AColorSetOnAnEffectThatHadNone_IsWritten()
    {
        EffectListReadResult result = Read("<a:effectLst><a:glow rad=\"12700\"/></a:effectLst>", out _);
        EffectList edited = result.List with { Glow = result.List.Glow! with { Color = s_red } };

        Assert.AreEqual("<a:effectLst><a:glow rad=\"12700\"><a:srgbClr val=\"FF0000\" /></a:glow></a:effectLst>", WriteList(edited, result.Details));
        Assert.AreEqual("<a:effectLst><a:glow rad=\"12700\"><a:srgbClr val=\"000000\" /></a:glow></a:effectLst>", WriteList(result.List), "A list that was not read writes its color.");
    }

    // ---- what the records cannot hold (SR-FMT-111) ----------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_ElementsThatNoRecordMaps_GoBackWhereTheyWere()
    {
        string xml = "<a:effectLst>"
            + "<a:blur rad=\"1\"><a:extra/></a:blur>"
            + "<a:fillOverlay blend=\"darken\"><a:noFill/><a:solidFill>" + Red + "</a:solidFill></a:fillOverlay>"
            + "<a:outerShdw>" + Red + Blue + "</a:outerShdw>"
            + "<a:reflection><a:inside v=\"2\"/></a:reflection>"
            + "<a:unknownEffect/>"
            + "</a:effectLst>";

        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new FillOverlay(Fill.None, BlendMode.Darken), result.List.FillOverlay, "The first fill is the overlay's.");
        Assert.AreEqual(s_red, result.List.OuterShadow!.Color, "The first color is the shadow's.");
        sink.AssertCount("PS0406", 1);
        string[] parents = ["blur", "fillOverlay", "outerShdw", "reflection", "effectLst"];
        CollectionAssert.AreEqual(parents, result.Details.PreservedElements.Select(static element => element.Parent).ToArray());
        AssertEquivalent(xml, WriteList(result.List, result.Details));
    }

    [TestMethod]
    public void RoundTrip_ARepeatedEffect_IsKeptRightBehindTheFirst_SoTheOrderHolds()
    {
        string xml = "<a:effectLst><a:softEdge rad=\"2\"/><a:blur rad=\"1\"/><a:softEdge rad=\"3\"/><a:blur rad=\"4\"/></a:effectLst>";

        EffectListReadResult result = Read(xml, out _);

        Assert.AreEqual(new EffectList(Blur: new Blur(new Length(1)), SoftEdge: new SoftEdge(new Length(2))), result.List, "The first occurrence maps.");
        AssertEquivalent(
            "<a:effectLst><a:blur rad=\"1\"/><a:blur rad=\"4\"/><a:softEdge rad=\"2\"/><a:softEdge rad=\"3\"/></a:effectLst>",
            WriteList(result.List, result.Details));

        // Without the first, the repeated effect has nothing to follow and is left out.
        AssertEquivalent("<a:effectLst><a:softEdge rad=\"2\"/><a:softEdge rad=\"3\"/></a:effectLst>", WriteList(result.List with { Blur = null }, result.Details));
    }

    [TestMethod]
    public void RoundTrip_AFillOverlayKeepsWhatItsFillRecordCannotHold()
    {
        string xml = "<a:effectLst><a:fillOverlay blend=\"lighten\"><a:gradFill flip=\"diagonal\"/></a:fillOverlay></a:effectLst>";

        EffectListReadResult result = Read(xml, out _);

        Assert.IsNotNull(result.Details.OverlayFill);
        Assert.AreEqual(Canonical(xml), WriteList(result.List, result.Details));
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_Null_WritesNothing_AndReturnsFalse()
    {
        bool written = true;
        string xml = Write(writer => written = EffectListWriter.Write(writer, null, WriteHost()));

        Assert.IsFalse(written);
        Assert.AreEqual(string.Empty, xml);
    }

    [TestMethod]
    public void Write_EmptyList_IsTheEmptyElement()
    {
        Assert.AreEqual("<a:effectLst />", WriteList(EffectList.Empty));
        Assert.AreEqual("<a:effectLst />", WriteList(new EffectList()));
    }

    [TestMethod]
    public void Write_EveryEffect_InSchemaOrder_WithItsAttributesInOrder()
    {
        Assert.AreEqual(Canonical(FullList), WriteList(FullListRecord()));
    }

    [TestMethod]
    public void Write_ANewList_LeavesOutTheSchemaDefaults()
    {
        var list = new EffectList(
            Blur: Blur.Default,
            Glow: new Glow(s_red),
            InnerShadow: new InnerShadow(s_red),
            OuterShadow: OuterShadow.Default(s_red),
            PresetShadow: new PresetShadow(PresetShadowKind.Shadow20, s_red),
            Reflection: Reflection.Default,
            SoftEdge: new SoftEdge(Length.Zero));

        Assert.AreEqual(
            "<a:effectLst><a:blur /><a:glow><a:srgbClr val=\"FF0000\" /></a:glow><a:innerShdw><a:srgbClr val=\"FF0000\" /></a:innerShdw>"
            + "<a:outerShdw><a:srgbClr val=\"FF0000\" /></a:outerShdw><a:prstShdw prst=\"shdw20\"><a:srgbClr val=\"FF0000\" /></a:prstShdw>"
            + "<a:reflection /><a:softEdge rad=\"0\" /></a:effectLst>",
            WriteList(list));
    }

    [TestMethod]
    public void RoundTrip_DefaultsThatTheFileWrote_StayWritten()
    {
        string xml = "<a:effectLst><a:blur rad=\"0\" grow=\"1\"/>"
            + "<a:outerShdw blurRad=\"0\" dist=\"0\" dir=\"0\" sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\" algn=\"b\" rotWithShape=\"1\">" + Red + "</a:outerShdw>"
            + "<a:reflection blurRad=\"0\" stA=\"100000\" stPos=\"0\" endA=\"0\" endPos=\"100000\" dist=\"0\" dir=\"0\" fadeDir=\"5400000\" sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\""
            + " algn=\"b\" rotWithShape=\"1\"/></a:effectLst>";

        EffectListReadResult result = Read(xml, out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new EffectList(Blur: Blur.Default, OuterShadow: OuterShadow.Default(s_red), Reflection: Reflection.Default), result.List);
        sink.AssertNone();
        Assert.AreEqual(Canonical(xml), WriteList(result.List, result.Details));
        Assert.AreEqual("<a:effectLst><a:blur /><a:outerShdw><a:srgbClr val=\"FF0000\" /></a:outerShdw><a:reflection /></a:effectLst>", WriteList(result.List), "Without details the defaults are left out.");
    }

    [TestMethod]
    public void Write_Strict_WritesPercentagesWithAPercentSign()
    {
        var list = new EffectList(OuterShadow: OuterShadow.Default(s_red) with { ScaleX = new Ratio(50_000) });

        Assert.AreEqual("<a:effectLst><a:outerShdw sx=\"50%\"><a:srgbClr val=\"FF0000\" /></a:outerShdw></a:effectLst>", WriteList(list, conformance: OoxmlConformance.Strict));
    }

    [TestMethod]
    public void RoundTrip_EveryFixture_ReadsBackTheSameRecords_AndWritesTheSameText()
    {
        string[] fixtures =
        [
            "<a:effectLst/>",
            FullList,
            "<a:effectLst><a:softEdge rad=\"127000\"/><a:blur rad=\"25400\" grow=\"0\"/></a:effectLst>",
            "<a:effectLst><a:outerShdw blurRad=\"40000\" dist=\"23000\" dir=\"5400000\" rotWithShape=\"0\"><a:srgbClr val=\"000000\"><a:alpha val=\"35000\"/></a:srgbClr></a:outerShdw></a:effectLst>",
            "<a:effectLst><a:glow/><a:prstShdw prst=\"shdw99\"/></a:effectLst>",
            "<a:effectLst><a:fillOverlay blend=\"x\"/><a:blur/><a:blur/></a:effectLst>",
        ];

        foreach (string fixture in fixtures)
        {
            EffectListReadResult first = Read(fixture, out _);
            string written = WriteList(first.List, first.Details);
            EffectListReadResult second = Read(written, out _);

            Assert.AreEqual(first.List, second.List, fixture);
            Assert.AreEqual(written, WriteList(second.List, second.Details), fixture);
        }
    }

    [TestMethod]
    public void RegisterNamespaces_UsesTheDrawingMlNamespace_OnlyForAList()
    {
        var none = new NamespaceOrder("p", P);
        EffectListWriter.RegisterNamespaces(none, null);
        Assert.IsFalse(none.Contains("a"));

        var some = new NamespaceOrder("p", P);
        EffectListWriter.RegisterNamespaces(some, EffectList.Empty);
        Assert.IsTrue(some.Contains("a"));
    }
}
