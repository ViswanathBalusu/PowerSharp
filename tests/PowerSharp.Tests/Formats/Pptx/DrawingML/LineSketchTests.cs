// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of the sketched line style (<see cref="LineSketch"/>, <see cref="LineSketchMapping"/>, T10.02.05). No Microsoft 365 file was available: every fixture is written by hand
/// from the schema of [MS-ODRAWXML] 2.38 (<c>CT_LineSketchStyleProperties</c>: a geometry child, <c>ask:type</c> with a choice of four empty elements, <c>ask:seed</c>, <c>a:extLst</c> and
/// the attribute <c>sd</c> of type <c>xsd:unsignedInt</c>), and the expected values are worked out from that schema, not taken from the code under test. The form that Office writes is
/// taken from the schema; what a real Office file looks like still has to be confirmed (the <c>uri</c> of the <c>a:ext</c> in particular, which no published page names).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-097")]
[Requirement("SR-FMT-055")]
[Requirement("SR-FMT-111")]
public sealed class LineSketchTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Ask = "http://schemas.microsoft.com/office/drawing/2018/sketchyshapes";
    private const string SketchUri = "{C807C97D-BFC1-408E-A445-0C87EB9F89A2}";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string RectGeometry = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";

    private static readonly string[] s_typeNames = ["None", "Curved", "Freehand", "Scribble"];
    private static readonly XNamespace s_a = A;
    private static readonly XNamespace s_ask = Ask;

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string SketchExtension(string attributes, string children, string uri = SketchUri)
    {
        return "<a:ext uri=\"" + uri + "\"><ask:lineSketchStyleProps" + attributes + ">" + children + "</ask:lineSketchStyleProps></a:ext>";
    }

    private static string Type(string element)
    {
        return "<ask:type><ask:" + element + "/></ask:type>";
    }

    // Reads an a:ln that holds the given extensions.
    private static LineReadResult ReadLine(string extensions, out RecordingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        string xml = "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:ask=\"" + Ask + "\"><a:ln w=\"12700\">" + Red
            + "<a:extLst>" + extensions + "</a:extLst></a:ln></p:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "ln")
            {
                return LineReader.Read(context, reader);
            }
        }

        Assert.Fail("The fixture has no line.");
        return default;
    }

    private static LineSketch? SketchOf(string extension, out RecordingDiagnosticsSink sink)
    {
        return ReadLine(extension, out sink).Line.Sketch;
    }

    // The extension as the line reader keeps it, for the tests of the mapping on its own.
    private static LineExtension KeptExtension(string extension)
    {
        LineReadResult result = ReadLine(extension, out _);
        return result.Details.Extensions.First(LineSketchMapping.IsSketchExtension);
    }

    // Writes inside a:extLst of a root that declares a, p and r, as the line writer does, and returns the XML of the extension list.
    private static XElement Write(Action<PptxXmlWriter> body)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            writer.StartRoot("root", namespaces);
            writer.StartElement("a", "extLst");
            body(writer);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        var document = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        return document.Root!.Elements().Single();
    }

    private static XElement WriteSketch(LineSketch sketch, LineExtension? original = null, string? geometry = null)
    {
        XElement list = Write(writer => LineSketchMapping.Write(writer, "a", sketch, original, geometry));
        return list;
    }

    // A fixture fragment that uses the prefixes a and ask, parsed with them declared, without the declarations on the elements: names are compared by namespace, not by prefix.
    private static XElement Fixture(string fragment)
    {
        var wrapper = XElement.Parse("<w xmlns:a=\"" + A + "\" xmlns:ask=\"" + Ask + "\">" + fragment + "</w>");
        return WithoutDeclarations(wrapper.Elements().Single());
    }

    private static XElement WithoutDeclarations(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy;
    }

    private static XElement Properties(XElement list)
    {
        XElement extension = list.Elements(s_a + "ext").Single();
        return extension.Elements().Single();
    }

    // ---- the model --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void LineSketch_KeepsTypeAndSeed_AndHasValueEquality()
    {
        var sketch = new LineSketch(LineSketchType.Freehand, 7u);

        Assert.AreEqual(LineSketchType.Freehand, sketch.Type);
        Assert.AreEqual(7u, sketch.Seed);
        Assert.AreEqual(new LineSketch(LineSketchType.Freehand, 7u), sketch);
        Assert.AreNotEqual(new LineSketch(LineSketchType.Freehand, 8u), sketch);
        Assert.AreNotEqual(new LineSketch(LineSketchType.Curved, 7u), sketch);
        Assert.IsNull(new LineSketch(LineSketchType.Curved).Seed);
        (LineSketchType type, uint? seed) = sketch;
        Assert.AreEqual(LineSketchType.Freehand, type);
        Assert.AreEqual(7u, seed);
    }

    [TestMethod]
    public void LineSketchType_HasTheFourMembersOfTheChoice()
    {
        CollectionAssert.AreEqual(s_typeNames, Enum.GetNames<LineSketchType>());
    }

    [TestMethod]
    public void LineSketch_AnUndefinedType_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineSketch((LineSketchType)9));
        var sketch = new LineSketch(LineSketchType.Curved);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sketch with { Type = (LineSketchType)(-1) });
    }

    [TestMethod]
    public void LineProperties_HoldsTheSketch_InEqualityWithAndDeconstruct()
    {
        var sketch = new LineSketch(LineSketchType.Scribble, 99u);
        var line = new LineProperties(width: new Length(12_700), sketch: sketch);

        Assert.AreEqual(sketch, line.Sketch);
        Assert.AreEqual(line, new LineProperties(width: new Length(12_700), sketch: new LineSketch(LineSketchType.Scribble, 99u)));
        Assert.AreNotEqual(line, new LineProperties(width: new Length(12_700), sketch: new LineSketch(LineSketchType.Scribble, 100u)));
        Assert.AreNotEqual(line, new LineProperties(width: new Length(12_700)));
        Assert.AreEqual(sketch, line.With(width: new Length(1)).Sketch);
        Assert.AreEqual(new LineSketch(LineSketchType.Curved), line.With(sketch: new LineSketch(LineSketchType.Curved)).Sketch);
        Assert.IsNull((line with { Sketch = null }).Sketch);
        (_, _, _, _, _, _, _, _, _, LineSketch? deconstructed) = line;
        Assert.AreEqual(sketch, deconstructed);
    }

    [TestMethod]
    public void LineDefaults_Resolve_KeepsTheSketch_AndDeclaresNoDefaultOne()
    {
        var sketch = new LineSketch(LineSketchType.Curved, 5u);

        Assert.AreEqual(sketch, LineDefaults.Resolve(new LineProperties(sketch: sketch)).Sketch);
        Assert.IsNull(LineDefaults.Resolve(new LineProperties()).Sketch);
        Assert.IsNull(LineDefaults.Resolve(null).Sketch);
    }

    // ---- equivalence ------------------------------------------------------------------------------------------------------------------

    private static LineProperties Visible(LineSketch? sketch)
    {
        return new LineProperties(width: new Length(12_700), fill: Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), sketch: sketch);
    }

    [TestMethod]
    public void Equivalence_NoSketchAndASketchOfTypeNone_AreTheSameLine_WhateverTheSeed()
    {
        var context = new EmptyContext();

        Assert.IsTrue(Visible(null).IsEquivalentTo(Visible(new LineSketch(LineSketchType.None, 12u)), context));
        Assert.IsTrue(Visible(new LineSketch(LineSketchType.None, 1u)).IsEquivalentTo(Visible(new LineSketch(LineSketchType.None, 2u)), context));
    }

    [TestMethod]
    public void Equivalence_RealSketches_AreEquivalentOnlyWhenTypeAndSeedAreEqual()
    {
        var context = new EmptyContext();
        var curved = new LineSketch(LineSketchType.Curved, 3u);

        Assert.IsTrue(Visible(curved).IsEquivalentTo(Visible(new LineSketch(LineSketchType.Curved, 3u)), context));
        Assert.IsFalse(Visible(curved).IsEquivalentTo(Visible(new LineSketch(LineSketchType.Curved, 4u)), context));
        Assert.IsFalse(Visible(curved).IsEquivalentTo(Visible(new LineSketch(LineSketchType.Curved)), context));
        Assert.IsFalse(Visible(curved).IsEquivalentTo(Visible(new LineSketch(LineSketchType.Freehand, 3u)), context));
        Assert.IsFalse(Visible(curved).IsEquivalentTo(Visible(null), context));
        Assert.IsFalse(Visible(null).IsEquivalentTo(Visible(curved), context));
    }

    private sealed class EmptyContext : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("lineSketchNone", LineSketchType.None)]
    [DataRow("lineSketchCurved", LineSketchType.Curved)]
    [DataRow("lineSketchFreehand", LineSketchType.Freehand)]
    [DataRow("lineSketchScribble", LineSketchType.Scribble)]
    public void Read_EachTypeOfTheChoice_MapsWithItsSeed(string element, LineSketchType expected)
    {
        LineSketch? sketch = SketchOf(SketchExtension(" sd=\"1219033472\"", RectGeometry + Type(element)), out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(new LineSketch(expected, 1_219_033_472u), sketch);
    }

    [TestMethod]
    public void Read_TheSketchIsInTheLine_AndTheExtensionStaysInTheList()
    {
        LineReadResult result = ReadLine(SketchExtension(" sd=\"5\"", RectGeometry + Type("lineSketchCurved")), out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(new Length(12_700), result.Line.Width);
        Assert.AreEqual(new LineSketch(LineSketchType.Curved, 5u), result.Line.Sketch);
        Assert.AreEqual(SketchUri, result.Details.Extensions.Single().Uri);
        Assert.IsTrue(LineSketchMapping.IsSketchExtension(result.Details.Extensions.Single()));
    }

    [TestMethod]
    public void Read_ALineWithoutTheExtension_HasNoSketch()
    {
        LineReadResult result = ReadLine("<a:ext uri=\"{ABCD}\"><x:data xmlns:x=\"urn:test\"/></a:ext>", out _);

        Assert.IsNull(result.Line.Sketch);
        Assert.IsFalse(LineSketchMapping.IsSketchExtension(result.Details.Extensions.Single()));
        Assert.IsNull(LineSketchMapping.Read(result.Details.Extensions.Single()));
    }

    [TestMethod]
    public void Read_TheSeedBoundsOfUnsignedInt_AreExact()
    {
        Assert.AreEqual(0u, SketchOf(SketchExtension(" sd=\"0\"", Type("lineSketchCurved")), out RecordingDiagnosticsSink zero)!.Seed);
        zero.AssertNone();
        Assert.AreEqual(uint.MaxValue, SketchOf(SketchExtension(" sd=\"4294967295\"", Type("lineSketchCurved")), out RecordingDiagnosticsSink max)!.Seed);
        max.AssertNone();
    }

    [TestMethod]
    public void Read_ASeedAboveUnsignedInt_IsClamped_WithPS0411()
    {
        LineSketch? sketch = SketchOf(SketchExtension(" sd=\"4294967296\"", Type("lineSketchCurved")), out RecordingDiagnosticsSink sink);

        Assert.AreEqual(uint.MaxValue, sketch!.Seed);
        sink.AssertCodes("PS0411");
    }

    [TestMethod]
    public void Read_ASeedThatIsNoNumber_ReadsAsNone_WithPS0410()
    {
        LineSketch? sketch = SketchOf(SketchExtension(" sd=\"abc\"", Type("lineSketchFreehand")), out RecordingDiagnosticsSink sink);

        Assert.AreEqual(LineSketchType.Freehand, sketch!.Type);
        Assert.IsNull(sketch.Seed);
        sink.AssertCodes("PS0410");
    }

    [TestMethod]
    public void Read_ANegativeSeed_IsClampedToZero_WithPS0411()
    {
        LineSketch? sketch = SketchOf(SketchExtension(" sd=\"-3\"", Type("lineSketchFreehand")), out RecordingDiagnosticsSink sink);

        Assert.AreEqual(0u, sketch!.Seed);
        sink.AssertCodes("PS0411");
    }

    [TestMethod]
    public void Read_ASeedThatTheSeedElementDeclares_IsTheSeed_AndTheAttributeWinsWhenBothAreThere()
    {
        Assert.AreEqual(77u, SketchOf(SketchExtension(string.Empty, Type("lineSketchCurved") + "<ask:seed>77</ask:seed>"), out _)!.Seed);
        Assert.AreEqual(5u, SketchOf(SketchExtension(" sd=\"5\"", Type("lineSketchCurved") + "<ask:seed>77</ask:seed>"), out _)!.Seed);
        Assert.IsNull(SketchOf(SketchExtension(string.Empty, Type("lineSketchCurved")), out _)!.Seed);
    }

    [TestMethod]
    public void Read_ATypeThatIsAbsentOrEmpty_IsNone()
    {
        Assert.AreEqual(new LineSketch(LineSketchType.None, 1u), SketchOf(SketchExtension(" sd=\"1\"", RectGeometry), out RecordingDiagnosticsSink absent));
        absent.AssertNone();
        Assert.AreEqual(new LineSketch(LineSketchType.None, 1u), SketchOf(SketchExtension(" sd=\"1\"", "<ask:type/>"), out RecordingDiagnosticsSink empty));
        empty.AssertNone();
    }

    [TestMethod]
    public void Read_ATypeChoiceThatTheSchemaDoesNotKnow_IsNone_WithPS1002()
    {
        LineSketch? sketch = SketchOf(SketchExtension(" sd=\"1\"", "<ask:type><ask:lineSketchWobbly/></ask:type>"), out RecordingDiagnosticsSink sink);

        Assert.AreEqual(new LineSketch(LineSketchType.None, 1u), sketch);
        sink.AssertCodes("PS1002");
    }

    [TestMethod]
    public void Read_TheFirstSketchExtensionGivesTheSketch_ByTheElementAndNotByTheUri()
    {
        string first = SketchExtension(" sd=\"1\"", Type("lineSketchScribble"), "{11111111-2222-3333-4444-555555555555}");
        string second = SketchExtension(" sd=\"2\"", Type("lineSketchCurved"));

        LineReadResult result = ReadLine(first + second, out _);

        Assert.AreEqual(new LineSketch(LineSketchType.Scribble, 1u), result.Line.Sketch);
        Assert.AreEqual(2, result.Details.Extensions.Length);
    }

    [TestMethod]
    public void Read_ASketchElementThatIsNotTheFirstChildOfTheExtension_IsNotTheSketchExtension()
    {
        string extension = "<a:ext uri=\"{ABCD}\"><x:other xmlns:x=\"urn:test\"/><ask:lineSketchStyleProps sd=\"1\">" + Type("lineSketchCurved") + "</ask:lineSketchStyleProps></a:ext>";

        Assert.IsNull(SketchOf(extension, out _));
    }

    [TestMethod]
    public void Read_ThePresetGeometryChild_IsKeptAsTheXmlOfTheFile()
    {
        const string Geometry = "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 12345\"/></a:avLst></a:prstGeom>";
        LineExtension kept = KeptExtension(SketchExtension(" sd=\"1\"", Geometry + Type("lineSketchCurved")));

        LineSketchRead read = LineSketchMapping.Read(kept)!;

        Assert.IsTrue(XNode.DeepEquals(Fixture(Geometry), WithoutDeclarations(XElement.Parse(read.GeometryXml!))));
        Assert.IsNull(read.ExtensionListXml);
    }

    [TestMethod]
    public void Read_TheCustomGeometryChild_IsKeptWithEveryPathCommand()
    {
        const string Geometry = "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/>"
            + "<a:pathLst><a:path w=\"100\" h=\"50\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:cubicBezTo><a:pt x=\"10\" y=\"0\"/><a:pt x=\"90\" y=\"50\"/><a:pt x=\"100\" y=\"50\"/></a:cubicBezTo></a:path></a:pathLst></a:custGeom>";
        LineExtension kept = KeptExtension(SketchExtension(" sd=\"1\"", Geometry + Type("lineSketchScribble")));

        LineSketchRead read = LineSketchMapping.Read(kept)!;

        var actual = XElement.Parse(read.GeometryXml!);
        Assert.AreEqual(s_a + "custGeom", actual.Name);
        Assert.AreEqual(2, actual.Descendants(s_a + "path").Single().Elements().Count());
        Assert.AreEqual("100", actual.Descendants(s_a + "path").Single().Attribute("w")!.Value);
        Assert.AreEqual("90", actual.Descendants(s_a + "cubicBezTo").Single().Elements(s_a + "pt").ElementAt(1).Attribute("x")!.Value);
    }

    [TestMethod]
    public void Read_TheExtensionListChildOfTheElement_IsKept()
    {
        LineExtension kept = KeptExtension(SketchExtension(" sd=\"1\"", RectGeometry + Type("lineSketchCurved") + "<a:extLst><a:ext uri=\"{FEDC}\"><x:v xmlns:x=\"urn:test\" a=\"1\"/></a:ext></a:extLst>"));

        LineSketchRead read = LineSketchMapping.Read(kept)!;

        var list = XElement.Parse(read.ExtensionListXml!);
        Assert.AreEqual(s_a + "extLst", list.Name);
        Assert.AreEqual("{FEDC}", list.Elements().Single().Attribute("uri")!.Value);
        Assert.AreEqual("urn:test", list.Descendants().Last().Name.NamespaceName);
    }

    [TestMethod]
    public void Read_MoreThanTheLimitOfExtensions_LeavesTheLaterSketchUnmapped()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxExtensionsPerList = 1 };
        string filler = "<a:ext uri=\"{ABCD}\"/>";

        LineReadResult result = ReadLine(filler + SketchExtension(" sd=\"1\"", Type("lineSketchCurved")), out _, limits);

        Assert.IsNull(result.Line.Sketch);
        Assert.AreEqual(1, result.Details.Extensions.Length);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(LineSketchType.None, "lineSketchNone")]
    [DataRow(LineSketchType.Curved, "lineSketchCurved")]
    [DataRow(LineSketchType.Freehand, "lineSketchFreehand")]
    [DataRow(LineSketchType.Scribble, "lineSketchScribble")]
    public void Write_ANewSketch_IsWrittenInTheFormOfOffice(LineSketchType type, string element)
    {
        XElement list = WriteSketch(new LineSketch(type, 1_219_033_472u));

        XElement extension = list.Elements(s_a + "ext").Single();
        Assert.AreEqual(SketchUri, extension.Attribute("uri")!.Value);
        XElement properties = extension.Elements().Single();
        Assert.AreEqual(s_ask + "lineSketchStyleProps", properties.Name);
        Assert.AreEqual("1219033472", properties.Attribute("sd")!.Value);
        Assert.AreEqual(1, properties.Attributes().Count(static attribute => !attribute.IsNamespaceDeclaration));
        XElement typeElement = properties.Elements().Single();
        Assert.AreEqual(s_ask + "type", typeElement.Name);
        Assert.AreEqual(s_ask + element, typeElement.Elements().Single().Name);
        Assert.IsFalse(typeElement.Elements().Single().HasElements);
    }

    [TestMethod]
    public void Write_ASketchWithoutASeed_WritesNoSd()
    {
        XElement properties = Properties(WriteSketch(new LineSketch(LineSketchType.Curved)));

        Assert.IsNull(properties.Attribute("sd"));
    }

    [TestMethod]
    public void Write_TheLargestSeed_IsWrittenInFull()
    {
        XElement properties = Properties(WriteSketch(new LineSketch(LineSketchType.Curved, uint.MaxValue)));

        Assert.AreEqual("4294967295", properties.Attribute("sd")!.Value);
    }

    [TestMethod]
    public void Write_ANewSketch_HasNoGeometryUnlessTheCallerGivesOne()
    {
        Assert.AreEqual(1, Properties(WriteSketch(new LineSketch(LineSketchType.Curved, 1u))).Elements().Count());

        XElement properties = Properties(WriteSketch(new LineSketch(LineSketchType.Curved, 1u), geometry: "<a:prstGeom xmlns:a=\"" + A + "\" prst=\"ellipse\"><a:avLst/></a:prstGeom>"));

        CollectionAssert.AreEqual(new XName[] { s_a + "prstGeom", s_ask + "type" }, properties.Elements().Select(static element => element.Name).ToArray());
        Assert.AreEqual("ellipse", properties.Elements().First().Attribute("prst")!.Value);
    }

    [TestMethod]
    public void Write_AChangedSketch_KeepsTheGeometryTheUriAndTheExtensionListOfTheFile()
    {
        const string Custom = "<a:custGeom><a:avLst/><a:pathLst><a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"1\" y=\"2\"/></a:moveTo><a:lnTo><a:pt x=\"9\" y=\"8\"/></a:lnTo></a:path></a:pathLst></a:custGeom>";
        LineExtension original = KeptExtension(SketchExtension(
            " sd=\"1\"",
            Custom + Type("lineSketchCurved") + "<a:extLst><a:ext uri=\"{FEDC}\"><x:v xmlns:x=\"urn:test\"/></a:ext></a:extLst>",
            "{11111111-2222-3333-4444-555555555555}"));

        XElement list = WriteSketch(new LineSketch(LineSketchType.Scribble, 2u), original);

        XElement extension = list.Elements(s_a + "ext").Single();
        Assert.AreEqual("{11111111-2222-3333-4444-555555555555}", extension.Attribute("uri")!.Value);
        XElement properties = extension.Elements().Single();
        Assert.AreEqual("2", properties.Attribute("sd")!.Value);
        CollectionAssert.AreEqual(new XName[] { s_a + "custGeom", s_ask + "type", s_a + "extLst" }, properties.Elements().Select(static element => element.Name).ToArray());
        Assert.AreEqual(s_ask + "lineSketchScribble", properties.Element(s_ask + "type")!.Elements().Single().Name);
        XElement path = properties.Element(s_a + "custGeom")!.Descendants(s_a + "path").Single();
        Assert.AreEqual("10", path.Attribute("w")!.Value);
        Assert.AreEqual("9", path.Element(s_a + "lnTo")!.Element(s_a + "pt")!.Attribute("x")!.Value);
        Assert.AreEqual("{FEDC}", properties.Element(s_a + "extLst")!.Elements().Single().Attribute("uri")!.Value);
    }

    [TestMethod]
    public void Write_ASketchThatIsUnchanged_IsTheExtensionAsTheFileWroteIt()
    {
        const string SeedElement = "<ask:seed>31</ask:seed>";
        LineExtension original = KeptExtension(SketchExtension(string.Empty, RectGeometry + Type("lineSketchFreehand") + SeedElement));
        LineSketch sketch = LineSketchMapping.Read(original)!.Sketch;
        Assert.AreEqual(new LineSketch(LineSketchType.Freehand, 31u), sketch);

        XElement properties = Properties(WriteSketch(sketch, original));

        Assert.AreEqual(s_ask + "seed", properties.Elements().Last().Name);
        Assert.AreEqual("31", properties.Elements().Last().Value);
    }

    [TestMethod]
    public void Write_ASketchThatIsUnchangedExceptTheSeedElement_ReplacesItWithSd()
    {
        LineExtension original = KeptExtension(SketchExtension(string.Empty, RectGeometry + Type("lineSketchFreehand") + "<ask:seed>31</ask:seed>"));

        XElement properties = Properties(WriteSketch(new LineSketch(LineSketchType.Freehand, 32u), original));

        Assert.AreEqual("32", properties.Attribute("sd")!.Value);
        Assert.IsNull(properties.Element(s_ask + "seed"));
    }

    [TestMethod]
    public void Write_IsDeterministic()
    {
        var sketch = new LineSketch(LineSketchType.Curved, 123u);

        Assert.AreEqual(WriteSketch(sketch).ToString(System.Xml.Linq.SaveOptions.DisableFormatting), WriteSketch(sketch).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    // ---- round trip -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(LineSketchType.None, null)]
    [DataRow(LineSketchType.Curved, 0u)]
    [DataRow(LineSketchType.Freehand, 1219033472u)]
    [DataRow(LineSketchType.Scribble, 4294967295u)]
    public void RoundTrip_AWrittenSketch_ReadsBackEqual(LineSketchType type, uint? seed)
    {
        var sketch = new LineSketch(type, seed);
        XElement list = WriteSketch(sketch, geometry: "<a:prstGeom xmlns:a=\"" + A + "\" prst=\"rect\"><a:avLst/></a:prstGeom>");

        LineReadResult read = ReadLine(list.Elements().Single().ToString(System.Xml.Linq.SaveOptions.DisableFormatting), out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(sketch, read.Line.Sketch);
    }

    [TestMethod]
    [DataRow("lineSketchNone", LineSketchType.None)]
    [DataRow("lineSketchCurved", LineSketchType.Curved)]
    [DataRow("lineSketchFreehand", LineSketchType.Freehand)]
    [DataRow("lineSketchScribble", LineSketchType.Scribble)]
    public void RoundTrip_AFileSketchOfEachType_IsWrittenBackWithTheSameContent(string element, LineSketchType type)
    {
        string fixture = SketchExtension(" sd=\"2347543290\"", "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + Type(element));
        LineExtension kept = KeptExtension(fixture);
        LineSketch sketch = LineSketchMapping.Read(kept)!.Sketch;

        XElement written = Properties(WriteSketch(sketch, kept));

        Assert.AreEqual(new LineSketch(type, 2_347_543_290u), sketch);
        Assert.IsTrue(XNode.DeepEquals(Fixture(fixture).Elements().Single(), WithoutDeclarations(written)));
    }

    [TestMethod]
    public void RoundTrip_ARegeneratedSketch_KeepsTheGeometryOfTheFileExactly()
    {
        const string Geometry = "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"4\" h=\"4\" fill=\"none\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"4\" y=\"4\"/></a:lnTo></a:path></a:pathLst></a:custGeom>";
        LineExtension kept = KeptExtension(SketchExtension(" sd=\"9\"", Geometry + Type("lineSketchCurved")));

        XElement written = Properties(WriteSketch(new LineSketch(LineSketchType.Freehand, 9u), kept));

        Assert.IsTrue(XNode.DeepEquals(Fixture(Geometry), WithoutDeclarations(written.Element(s_a + "custGeom")!)));
    }
}
