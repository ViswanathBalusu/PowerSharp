// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// A shape tree read and written through the shape-tree reader and writer with the readers and the writer of preset geometry in the <c>p:spPr</c> seams, for the tests of <see cref="PresetGeometryWriter"/> (T09.05.02)
/// and of unknown preset tokens (T09.05.03). The reader of <c>p:spPr</c> here reads <c>a:xfrm</c> and <c>a:prstGeom</c> and drops the other children; the writer of its content is
/// <see cref="PresetGeometryWriter.Write(ShapeWriteServices, Shape)"/>.
/// </summary>
internal static partial class GeometryTreeHarness
{
    public const string SlidePart = "/ppt/slides/slide1.xml";
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    /// <summary>What a read produced.</summary>
    internal sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public required ShapeGeometryTable Geometries { get; init; }

        public required string[] Codes { get; init; }
    }

    /// <summary>Gets the markup of a <c>p:sp</c> whose <c>p:spPr</c> holds the given content.</summary>
    public static string Sp(int id, string spPrContent)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"S" + id.ToString(CultureInfo.InvariantCulture)
            + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + spPrContent + "</p:spPr></p:sp>";
    }

    /// <summary>Reads the shapes of a tree (the markup of its shape children) with the readers of the transform and the preset geometry.</summary>
    public static Reading Read(string shapes)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + Header + shapes + "</p:spTree></p:cSld></p:sld>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var seams = new ShapeTreeSeams();
        var transforms = new ShapeTransformTable();
        var geometries = new ShapeGeometryTable();
        var nonVisual = new NonVisualPropertiesReader(null);
        nonVisual.Register(seams);
        _ = seams.RegisterChild(ShapeElementKind.Sp, "spPr", ShapePropertiesReader(transforms, geometries));

        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        var layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill);
        return new Reading
        {
            Tree = tree,
            Layout = layout,
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms, Geometries = geometries },
            Geometries = geometries,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
        };
    }

    // A reader of p:spPr for these tests: it reads the transform and the preset geometry into the tables and drops the rest of the element.
    private static ShapeChildReader ShapePropertiesReader(ShapeTransformTable transforms, ShapeGeometryTable geometries)
    {
        return (services, reader, shape) =>
        {
            if (reader.IsEmptyElement)
            {
                return true;
            }

            int depth = reader.Depth;
            _ = reader.Read();
            while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
            {
                if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == A && reader.LocalName == "xfrm")
                {
                    transforms.SetRead(shape, TransformReader.ReadTransform(services.Context, reader, services.Recorder));
                    _ = reader.Read();
                }
                else if (reader.NodeType == XmlNodeType.Element && PresetGeometryReader.IsPresetGeometry(reader))
                {
                    geometries.SetRead(shape, PresetGeometryReader.Read(services.Context, reader, services.Recorder));
                    _ = reader.Read();
                }
                else if (reader.NodeType == XmlNodeType.Element && CustomGeometryReader.IsCustomGeometry(reader))
                {
                    geometries.SetRead(shape, CustomGeometryReader.Read(services.Context, reader, services.Recorder));
                    _ = reader.Read();
                }
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else
                {
                    _ = reader.Read();
                }
            }

            return true;
        };
    }

    /// <summary>Writes a tree that was read.</summary>
    public static XElement Write(Reading reading, out string[] codes)
    {
        return Write(reading.Tree, reading.Layout, reading.State, out codes);
    }

    /// <summary>Writes a tree made in memory whose shapes have the geometry that the table holds.</summary>
    public static XElement Write(ShapeTree tree, ShapeGeometryTable geometries, out string[] codes)
    {
        return Write(tree, PagePartLayout.Empty, new ShapeReadState { Geometries = geometries }, out codes);
    }

    private static XElement Write(ShapeTree tree, PagePartLayout layout, ShapeReadState state, out string[] codes)
    {
        var seams = new ShapeTreeWriteSeams { ShapePropertiesContent = static (services, shape) => PresetGeometryWriter.Write(services, shape) || CustomGeometryWriter.Write(services, shape) };
        var shapeTreeWriter = new ShapeTreeWriter(seams, state);
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        stream.Position = 0;
        using var text = new StreamReader(stream, Encoding.UTF8);
        return XElement.Parse(text.ReadToEnd()).Descendants(XName.Get("spTree", P)).Single();
    }

    /// <summary>Gets the <c>p:spPr</c> elements of the shapes of a written tree, in order.</summary>
    public static XElement[] ShapeProperties(XElement tree)
    {
        return [.. tree.Elements(XName.Get("sp", P)).Select(static sp => sp.Element(XName.Get("spPr", P))!)];
    }

    /// <summary>Gets the markup of a <c>p:spPr</c> written for geometry, to compare with text written out by hand.</summary>
    public static string Content(XElement element)
    {
        // A node that is written alone carries the declarations of the prefixes it uses; they say nothing about the content.
        return NamespaceDeclaration().Replace(string.Concat(element.Nodes().Select(static node => node.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))), string.Empty).Replace(" />", "/>", StringComparison.Ordinal);
    }

    [GeneratedRegex(" xmlns:[A-Za-z0-9]+=\"[^\"]*\"")]
    private static partial Regex NamespaceDeclaration();

    /// <summary>Parses markup that uses the prefixes of a slide.</summary>
    public static XElement Parse(string xml)
    {
        return XElement.Parse("<root" + Namespaces + ">" + xml + "</root>");
    }

    /// <summary>Compares markup with namespace declarations left out and attributes in name order: neither carries meaning in XML.</summary>
    public static void AssertSameXml(XElement expected, XElement actual, string message)
    {
        XElement left = Normalize(expected);
        XElement right = Normalize(actual);
        Assert.IsTrue(XNode.DeepEquals(left, right), message + ": expected\n" + left + "\nbut was\n" + right);
    }

    private static XElement Normalize(XElement element)
    {
        var copy = new XElement(element.Name, element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .OrderBy(static attribute => attribute.Name.NamespaceName, StringComparer.Ordinal)
            .ThenBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
            .Select(static attribute => new XAttribute(attribute.Name, attribute.Value)));
        foreach (XNode node in element.Nodes())
        {
            copy.Add(node is XElement child ? Normalize(child) : node);
        }

        return copy;
    }
}

/// <summary>
/// Tests of the writer of <c>a:prstGeom</c> (T09.05.02, SR-SHP-050, SR-SHP-051, FR-SHP-083): the markup written for default, adjusted and verbatim geometry, hand-written from ECMA-376 Part 1 section 20.1.9.18
/// (<c>CT_PresetGeometry2D</c>: attribute <c>prst</c>, optional child <c>a:avLst</c> of <c>a:gd</c> with <c>name</c> and <c>fmla</c>) and spec 09 section 3.5; the 187 tokens are those of the root of the ECMA-376
/// attachment <c>presetShapeDefinitions.xml</c>, read here with <see cref="XDocument"/> and not taken from the token table under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-050")]
[Requirement("SR-SHP-051")]
[Requirement("FR-SHP-083")]
public sealed class PresetGeometryWriterTests
{
    private static GeometryGuide Gd(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    // The p:spPr of one shape that holds the geometry, written from the model.
    private static (XElement SpPr, string[] Codes) WriteGeometry(ShapeGeometry? geometry)
    {
        var tree = new ShapeTree();
        var shape = new AutoShape { Name = "Box" };
        tree.Shapes.Add(shape);
        var geometries = new ShapeGeometryTable();
        geometries.Set(shape, geometry);
        XElement written = GeometryTreeHarness.Write(tree, geometries, out string[] codes);
        return (GeometryTreeHarness.ShapeProperties(written).Single(), codes);
    }

    private static void AssertGeometry(string expected, ShapeGeometry? geometry)
    {
        (XElement spPr, string[] codes) = WriteGeometry(geometry);

        GeometryTreeHarness.AssertSameXml(GeometryTreeHarness.Parse(expected.Length == 0 ? "<p:spPr/>" : "<p:spPr>" + expected + "</p:spPr>").Elements().Single(), spPr, "p:spPr");
        Assert.AreEqual(string.Empty, string.Join(", ", codes), "Nothing is reported on a write.");
    }

    // ---- default, adjusted ----

    [TestMethod]
    public void Write_DefaultGeometry_HasTheTokenAndAnEmptyAdjustmentList()
    {
        AssertGeometry("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", PresetGeometry.Create(PresetShape.Rectangle));
    }

    [TestMethod]
    public void Write_APresetWithAdjustValuesThatAreNotDeclared_WritesNoGuide()
    {
        // bentArrow has four adjust values; only declared ones are written (SR-SHP-050), the others keep their defaults.
        AssertGeometry("<a:prstGeom prst=\"bentArrow\"><a:avLst/></a:prstGeom>", PresetGeometry.Create(PresetShape.BentArrow));
    }

    [TestMethod]
    public void Write_AnAdjustValueSetThroughTheApi_IsWrittenAsValN()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 16_667);

        AssertGeometry("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 16667\"/></a:avLst></a:prstGeom>", geometry);
    }

    [TestMethod]
    public void Write_ANegativeAdjustValueAndOneBeyondTheHandleRange_AreWrittenAsGiven()
    {
        // FR-SHP-084: a value outside the range of the handles is kept as declared.
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj1", -12_000).WithAdjustment("adj2", 999_999_999_999);

        AssertGeometry(
            "<a:prstGeom prst=\"rightArrow\"><a:avLst><a:gd name=\"adj1\" fmla=\"val -12000\"/><a:gd name=\"adj2\" fmla=\"val 999999999999\"/></a:avLst></a:prstGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_SeveralAdjustValues_KeepTheirDeclarationOrder()
    {
        // WithAdjustment replaces the first declaration in place and adds a new name at the end.
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.LeftRightArrow)
            .WithAdjustment("adj2", 40_000)
            .WithAdjustment("adj1", 60_000)
            .WithAdjustment("adj2", 45_000);

        AssertGeometry(
            "<a:prstGeom prst=\"leftRightArrow\"><a:avLst><a:gd name=\"adj2\" fmla=\"val 45000\"/><a:gd name=\"adj1\" fmla=\"val 60000\"/></a:avLst></a:prstGeom>",
            geometry);
    }

    [TestMethod]
    public void Write_NamesThePresetDoesNotDefine_AreWrittenToo()
    {
        // FR-SHP-083: a declared name that the preset does not define is preserved, so it is written back.
        var geometry = new PresetGeometry(PresetShape.Rectangle, [Gd("extra", "val 3"), Gd("extra", "val 4")]);

        AssertGeometry("<a:prstGeom prst=\"rect\"><a:avLst><a:gd name=\"extra\" fmla=\"val 3\"/><a:gd name=\"extra\" fmla=\"val 4\"/></a:avLst></a:prstGeom>", geometry);
    }

    [TestMethod]
    public void Write_FormulasThatAreNotVal_AreWrittenInTheirCanonicalFormWhenConstructed()
    {
        // A formula that was not parsed from a file has no original text; it is written as `operator operands` with single spaces (FR-SHP-122).
        var geometry = new PresetGeometry(
            PresetShape.RoundRectangle,
            [new GeometryGuide("adj", new GuideFormula(GuideOperator.MultiplyDivide, GeometryValue.Of(100), GeometryValue.Of(3), GeometryValue.Of(4)))]);

        AssertGeometry("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"*/ 100 3 4\"/></a:avLst></a:prstGeom>", geometry);
    }

    [TestMethod]
    public void Write_ANameWithACharacterThatXmlForbids_IsEscapedAsAnXstring()
    {
        var geometry = new PresetGeometry(PresetShape.Unknown, [Gd("a\u0001b", "val 1")], "fut\u0002ure");

        AssertGeometry("<a:prstGeom prst=\"fut_x0002_ure\"><a:avLst><a:gd name=\"a_x0001_b\" fmla=\"val 1\"/></a:avLst></a:prstGeom>", geometry);
    }

    [TestMethod]
    public void Write_AShapeWithoutPresetGeometry_WritesNoElementAndReturnsFalse()
    {
        // No geometry and an entry that was cleared are the same: the shape inherits (FR-SHP-080).
        AssertGeometry(string.Empty, null);
    }

    [TestMethod]
    public void Write_ChecksItsArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PresetGeometryWriter.Write(null!, new AutoShape()));
        Assert.ThrowsExactly<ArgumentNullException>(() => PresetGeometryWriter.Write(null!, new AutoShape(), PresetGeometry.Create(PresetShape.Rectangle)));
    }

    [TestMethod]
    public void Write_DoesNotDependOnTheCulture()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", -1_234_567);
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = GeometryTreeHarness.Content(WriteGeometry(geometry).SpPr);
            foreach (string name in new[] { "tr-TR", "ar-SA", "fa-IR", "de-DE", "hi-IN" })
            {
                CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);
                Assert.AreEqual(invariant, GeometryTreeHarness.Content(WriteGeometry(geometry).SpPr), name);
            }

            StringAssert.Contains(invariant, "fmla=\"val -1234567\"");
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    // ---- read, write ----

    [TestMethod]
    public void RoundTrip_AFormulaThatIsUnchanged_IsWrittenVerbatim()
    {
        // The spaces, which a canonical form would not have, are those of the file (SR-SHP-051).
        const string Input = "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"*/   w  1   2\"/></a:avLst></a:prstGeom>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Input));

        XElement written = GeometryTreeHarness.Write(reading, out string[] codes);

        Assert.AreEqual(Input, GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
        Assert.AreEqual(string.Empty, string.Join(", ", reading.Codes) + string.Join(", ", codes));
    }

    [TestMethod]
    public void RoundTrip_AFormulaThatWasEdited_IsWrittenAsValN_AndTheOthersStayVerbatim()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(
            2,
            "<a:prstGeom prst=\"rightArrow\"><a:avLst><a:gd name=\"adj1\" fmla=\"val  30000\"/><a:gd name=\"adj2\" fmla=\"+-  50000 0  0\"/></a:avLst></a:prstGeom>"));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        var geometry = (PresetGeometry)reading.Geometries.Get(shape)!;
        reading.Geometries.Set(shape, geometry.WithAdjustment("adj1", 35_000));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual(
            "<a:prstGeom prst=\"rightArrow\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 35000\"/><a:gd name=\"adj2\" fmla=\"+-  50000 0  0\"/></a:avLst></a:prstGeom>",
            GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void RoundTrip_AFileWithoutAnAdjustmentList_GainsTheEmptyListPowerPointWrites()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, "<a:prstGeom prst=\"ellipse\"/>"));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual("<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>", GeometryTreeHarness.Content(GeometryTreeHarness.ShapeProperties(written).Single()));
    }

    [TestMethod]
    public void RoundTrip_ATransformAndGeometry_AreWrittenInSchemaOrder()
    {
        const string Input = "<a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm><a:prstGeom prst=\"triangle\"><a:avLst><a:gd name=\"adj\" fmla=\"val 25000\"/></a:avLst></a:prstGeom>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Input));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        GeometryTreeHarness.AssertSameXml(
            GeometryTreeHarness.Parse("<p:spPr>" + Input + "</p:spPr>").Elements().Single(),
            GeometryTreeHarness.ShapeProperties(written).Single(),
            "p:spPr");
    }

    [TestMethod]
    public void RoundTrip_PreservedAttributesAndChildren_GoBackInPlace()
    {
        // Attributes of a:prstGeom and of a:avLst, foreign children around and between the guides, a guide that is not valid (kept as the file had it), and a child after the list (FR-SHP-028).
        const string Input =
            "<a:prstGeom prst=\"roundRect\" foo=\"1\"><f:before xmlns:f=\"urn:f\"/>"
            + "<a:avLst bar=\"2\"><f:g0 xmlns:f=\"urn:f\"/><a:gd name=\"adj\" fmla=\"val 10000\"/><f:g1 xmlns:f=\"urn:f\"/><a:gd name=\"bad\" fmla=\"nope 1\"/><f:g2 xmlns:f=\"urn:f\"/></a:avLst>"
            + "<f:after xmlns:f=\"urn:f\"/></a:prstGeom>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Input));
        Assert.Contains("PS0907", reading.Codes, "The guide with an unknown operator is reported at the read.");

        XElement written = GeometryTreeHarness.Write(reading, out string[] codes);

        GeometryTreeHarness.AssertSameXml(
            GeometryTreeHarness.Parse("<p:spPr>" + Input + "</p:spPr>").Elements().Single(),
            GeometryTreeHarness.ShapeProperties(written).Single(),
            "p:spPr");
        Assert.AreEqual(string.Empty, string.Join(", ", codes));
    }

    [TestMethod]
    public void RoundTrip_PreservedContent_StaysWhenTheGeometryIsChanged()
    {
        const string Input =
            "<a:prstGeom prst=\"roundRect\" foo=\"1\"><a:avLst><f:g0 xmlns:f=\"urn:f\"/><a:gd name=\"adj\" fmla=\"val 10000\"/><f:g1 xmlns:f=\"urn:f\"/></a:avLst></a:prstGeom>";
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Input));
        Shape shape = reading.Tree.Descendants().OfType<Shape>().Single();
        reading.Geometries.Set(shape, PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 20_000));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        GeometryTreeHarness.AssertSameXml(
            GeometryTreeHarness.Parse(
                "<p:spPr><a:prstGeom prst=\"roundRect\" foo=\"1\"><a:avLst><f:g0 xmlns:f=\"urn:f\"/><a:gd name=\"adj\" fmla=\"val 20000\"/><f:g1 xmlns:f=\"urn:f\"/></a:avLst></a:prstGeom></p:spPr>")
                .Elements().Single(),
            GeometryTreeHarness.ShapeProperties(written).Single(),
            "p:spPr");
    }

    [TestMethod]
    public void RoundTrip_TheSecondWrite_IsTheFirst()
    {
        const string Input =
            "<a:prstGeom prst=\"wedgeRoundRectCallout\" foo=\"1\"><a:avLst><f:g0 xmlns:f=\"urn:f\"/><a:gd name=\"adj1\" fmla=\"val -20833\"/><a:gd name=\"adj2\" fmla=\"*/ ss 1 4\"/>"
            + "<a:gd name=\"adj3\" fmla=\"val 16667\"/></a:avLst></a:prstGeom>";
        XElement first = GeometryTreeHarness.Write(GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Input)), out _);

        XElement second = GeometryTreeHarness.Write(GeometryTreeHarness.Read(string.Concat(first.Elements(XName.Get("sp", GeometryTreeHarness.P)))), out _);

        GeometryTreeHarness.AssertSameXml(first, second, "The second write is the first");
    }

    // ---- the 187 tokens ----

    [TestMethod]
    public void EveryTokenOfTheSchema_IsWrittenAsItWasRead()
    {
        var document = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml"));
        // The attachment defines upDownArrow twice and has no definition of upArrow (errata that tools/GeometryGen documents), so the names are the distinct ones plus upArrow.
        string[] tokens = [.. document.Root!.Elements().Select(static e => e.Name.LocalName).Append("upArrow").Distinct(StringComparer.Ordinal)];
        Assert.HasCount(187, tokens, "ST_ShapeType has 187 tokens.");

        var shapes = new StringBuilder();
        for (int i = 0; i < tokens.Length; i++)
        {
            _ = shapes.Append(GeometryTreeHarness.Sp(i + 2, "<a:prstGeom prst=\"" + tokens[i] + "\"><a:avLst/></a:prstGeom>"));
        }

        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(shapes.ToString());
        Assert.AreEqual(string.Empty, string.Join(", ", reading.Codes), "No token of the schema is unknown.");
        XElement written = GeometryTreeHarness.Write(reading, out string[] codes);

        string[] actual = [.. GeometryTreeHarness.ShapeProperties(written).Select(static spPr => GeometryTreeHarness.Content(spPr))];
        Assert.HasCount(187, actual);
        for (int i = 0; i < tokens.Length; i++)
        {
            Assert.AreEqual("<a:prstGeom prst=\"" + tokens[i] + "\"><a:avLst/></a:prstGeom>", actual[i], tokens[i]);
        }

        Assert.AreEqual(string.Empty, string.Join(", ", codes));
    }

    [TestMethod]
    public void EveryPresetOfTheModel_IsWrittenWithItsToken()
    {
        var document = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml"));
        string[] tokens = [.. document.Root!.Elements().Select(static e => e.Name.LocalName).Append("upArrow").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

        var tree = new ShapeTree();
        var geometries = new ShapeGeometryTable();
        foreach (PresetShape preset in Enum.GetValues<PresetShape>().Where(static p => p != PresetShape.Unknown))
        {
            var shape = new AutoShape();
            tree.Shapes.Add(shape);
            geometries.Set(shape, PresetGeometry.Create(preset));
        }

        XElement written = GeometryTreeHarness.Write(tree, geometries, out _);

        string[] actual = [.. GeometryTreeHarness.ShapeProperties(written)
            .Select(static spPr => (string)spPr.Element(XName.Get("prstGeom", GeometryTreeHarness.A))!.Attribute("prst")!)
            .Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(tokens, actual);
    }
}
