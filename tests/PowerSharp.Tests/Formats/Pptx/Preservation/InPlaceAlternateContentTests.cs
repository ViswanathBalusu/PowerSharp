// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using ShapeSeams = PowerSharp.Formats.Pptx.Shapes.ShapeTreeSeams;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of <c>mc:AlternateContent</c> blocks in places where the model has no node for what their branches hold (spec 21 section 6.3, open question 11; spec 11 SR-TXT-165, open question 18): the part is
/// written with the block or with the content of its branch, never with both, and what was written once is written the same again. The parts are written by hand; an unedited part is compared with its
/// own source. Also tests of preserved attributes that an element would have twice. All of it was found by the shape and text fuzz targets (T09.17.05, T11.25.03).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-106")]
[Requirement("SR-PPTX-041")]
[Requirement("SR-PPTX-042")]
[Requirement("SR-TXT-165")]
public sealed partial class InPlaceAlternateContentTests
{
    private const string PartText = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";

    private const string Prefixes = " xmlns:a=\"" + A + "\" xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\" xmlns:x=\"urn:test:x\"";
    private const string TreeHeader = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";
    private const string Rect = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Ellipse = "<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>";
    private const string MovePath = "<a:path><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo></a:path>";
    private const string ClosePath = "<a:path><a:moveTo><a:pt x=\"1\" y=\"1\"/></a:moveTo><a:close/></a:path>";
    private const string Gd = "<a:gd name=\"adj\" fmla=\"val 10\"/>";
    private const string Run = "<a:r><a:t>one</a:t></a:r>";

    // ---- markup ----

    // A block whose choice the reader selects (a16 is understood), with a fallback.
    private static string Chosen(string content, string fallback = "")
    {
        return "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + content + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>";
    }

    // A block whose fallback the reader selects (x is not understood).
    private static string FellBack(string content, string choice = "")
    {
        return "<mc:AlternateContent><mc:Choice Requires=\"x\">" + choice + "</mc:Choice><mc:Fallback>" + content + "</mc:Fallback></mc:AlternateContent>";
    }

    private static string Custom(string lists)
    {
        return "<a:custGeom>" + lists + "</a:custGeom>";
    }

    private static string Sp(string spPr, string nonVisual = "<p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/>")
    {
        return "<p:sp><p:nvSpPr>" + nonVisual + "</p:nvSpPr><p:spPr>" + spPr + "</p:spPr></p:sp>";
    }

    private static string Slide(string shapes)
    {
        return "<p:sld" + Prefixes + "><p:cSld><p:spTree>" + TreeHeader + shapes + "</p:spTree></p:cSld></p:sld>";
    }

    private static string TextPart(string content)
    {
        return "<a:txBody" + Prefixes + "><p:txBody>" + content + "</p:txBody></a:txBody>";
    }

    private static string Text(string paragraphs, string bodyProperties = "<a:bodyPr/>")
    {
        return TextPart(bodyProperties + "<a:lstStyle/>" + paragraphs);
    }

    // ---- the readers and writers ----

    private sealed class SlideReading
    {
        public required ShapeTree Tree { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public Shape Shape => Tree.Shapes[0];
    }

    private static SlideReading ReadSlide(string part)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(part)), PartText, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var seams = new ShapeSeams();
        var transforms = new ShapeTransformTable();
        var geometries = new ShapeGeometryTable();
        var nonVisual = new NonVisualPropertiesReader(null);
        nonVisual.Register(seams);
        GeometryMapping.Register(seams, transforms, geometries, null, reportMissingTransform: false);
        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, PartText);
        return new SlideReading
        {
            Tree = tree,
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms, Geometries = geometries },
        };
    }

    private static string WriteSlide(SlideReading reading, out string[] codes)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var shapeTreeWriter = new ShapeTreeWriter(new ShapeTreeWriteSeams { ShapePropertiesContent = GeometryMapping.CreateContentWriter(null) }, reading.State);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartText))
        {
            var emitter = new PreservedXmlEmitter(scope, reading.Layout.MceContext, PartText);
            AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, PartText);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, reading.Layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, reading.Tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, reading.Tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(reading.Tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static TextBody ReadText(string part, out TextBodyReadResult details)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(part)), PartText, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, new TextBodyProperties(), scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "txBody" && reader.NamespaceURI == P))
        {
        }

        TextBody body = TextBodyReader.Read(context, reader, NewHost(), out details, recorder);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return body;
    }

    private static string WriteText(TextBody body, TextBodyReadResult details, out string[] codes)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, PartText);
        using (var writer = new PptxXmlWriter(stream, scope, PartText))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", A);
            _ = namespaces.Use("p", P);
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "txBody", namespaces);
            TextBodyWriter.Write(writer, scope, PartText, "p", body, NewHost(), emitter, details);
            writer.EndElement();
            writer.Complete();
        }

        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(PartText)));
    }

    private static string RoundTripSlide(string part, out string[] codes)
    {
        return WriteSlide(ReadSlide(part), out codes);
    }

    private static string RoundTripText(string part, out string[] codes)
    {
        return WriteText(ReadText(part, out TextBodyReadResult details), details, out codes);
    }

    // ---- comparisons ----

    // The first element below the root, as text without declarations: what a prefix is bound to is checked by the second read, and where it is declared carries no meaning.
    private static string Content(string part, string localName)
    {
        XElement element = XDocument.Parse(part, System.Xml.Linq.LoadOptions.PreserveWhitespace).Descendants(XName.Get(localName, P)).First();
        return Declarations().Replace(element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), string.Empty).Replace(" />", "/>", StringComparison.Ordinal);
    }

    [GeneratedRegex(" xmlns(:[A-Za-z0-9]+)?=\"[^\"]*\"")]
    private static partial Regex Declarations();

    private static void AssertSlide(string expectedShapes, string written)
    {
        Assert.AreEqual("<p:spTree>" + TreeHeader + expectedShapes + "</p:spTree>", Content(written, "spTree"));
        Assert.AreEqual(written, RoundTripSlide(written, out _), "The second write is the first.");
    }

    private static void AssertText(string expectedBody, string written)
    {
        Assert.AreEqual("<p:txBody>" + expectedBody + "</p:txBody>", Content(written, "txBody"));
        Assert.AreEqual(written, RoundTripText(written, out _), "The second write is the first.");
    }

    // After an edit, the root can still declare a prefix that only the block that is gone needed, because it is written before the content is compared: the next write leaves it out, and is stable.
    private static void AssertEditedSlide(string expectedShapes, string written)
    {
        Assert.AreEqual("<p:spTree>" + TreeHeader + expectedShapes + "</p:spTree>", Content(written, "spTree"));
        string second = RoundTripSlide(written, out _);
        Assert.AreEqual(Content(written, "spTree"), Content(second, "spTree"));
        Assert.AreEqual(second, RoundTripSlide(second, out _));
    }

    private static void AssertSlideIsKept(string shapes)
    {
        string written = RoundTripSlide(Slide(shapes), out string[] codes);

        AssertSlide(shapes, written);
        Assert.AreEqual(string.Empty, string.Join(", ", codes), "Nothing is lost, so nothing is reported.");
    }

    // ---- unedited, in the properties of a shape ----

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Unedited_InThePathList_IsWrittenOnce(bool choice)
    {
        string block = choice ? Chosen(MovePath, ClosePath) : FellBack(MovePath, ClosePath);

        AssertSlideIsKept(Sp(Custom("<a:pathLst>" + block + ClosePath + "</a:pathLst>")));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Unedited_InThePathList_BehindAPath_KeepsItsPlace(bool choice)
    {
        string block = choice ? Chosen(MovePath, ClosePath) : FellBack(MovePath, ClosePath);

        AssertSlideIsKept(Sp(Custom("<a:pathLst>" + ClosePath + block + "</a:pathLst>")));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Unedited_InThePresetGeometry_IsWrittenOnce(bool choice)
    {
        const string List = "<a:avLst>" + Gd + "</a:avLst>";
        string block = choice ? Chosen(List, "<a:avLst/>") : FellBack(List, "<a:avLst/>");

        AssertSlideIsKept(Sp("<a:prstGeom prst=\"roundRect\">" + block + "</a:prstGeom>"));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Unedited_InTheAdjustmentList_IsWrittenOnce(bool choice)
    {
        string block = choice ? Chosen(Gd) : FellBack(Gd);

        AssertSlideIsKept(Sp("<a:prstGeom prst=\"roundRect\"><a:avLst>" + block + "</a:avLst></a:prstGeom>"));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Unedited_AroundTheGeometry_IsWrittenOnce(bool choice)
    {
        AssertSlideIsKept(Sp(choice ? Chosen(Rect, Ellipse) : FellBack(Rect, Ellipse)));
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Unedited_InTheNonVisualProperties_IsWrittenOnce(bool choice)
    {
        const string Name = "<p:cNvPr id=\"2\" name=\"S\"/>";
        string block = choice ? Chosen(Name) : FellBack(Name);

        AssertSlideIsKept(Sp(Rect, block + "<p:cNvSpPr/><p:nvPr/>"));
    }

    [TestMethod]
    public void Unedited_BetweenTheChildrenOfTheShapeProperties_KeepsItsPlace()
    {
        const string Transform = "<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>";

        AssertSlideIsKept(Sp(Chosen(Transform) + Rect + "<a:noFill/>"));
        AssertSlideIsKept(Sp(Transform + FellBack(Rect) + "<a:noFill/>"));
        AssertSlideIsKept(Sp(Transform + Rect + Chosen("<a:noFill/>", "<a:grpFill/>") + "<a:ln/>"));
    }

    [TestMethod]
    public void Unedited_WithABranchWithoutElements_IsWrittenAsRecorded()
    {
        AssertSlideIsKept(Sp(Custom("<a:pathLst>" + FellBack(string.Empty, ClosePath) + MovePath + "</a:pathLst>")));
    }

    [TestMethod]
    public void Unedited_Nested_IsWrittenOnceAtEveryLevel()
    {
        AssertSlideIsKept(Sp(Custom("<a:pathLst>" + Chosen(FellBack(MovePath, ClosePath) + ClosePath, ClosePath) + "</a:pathLst>")));
    }

    [TestMethod]
    public void Unedited_SeveralInOneParent_AreWrittenOnceInTheirOrder()
    {
        AssertSlideIsKept(Sp(Custom("<a:pathLst>" + Chosen(MovePath) + FellBack(ClosePath) + ClosePath + Chosen(ClosePath) + "</a:pathLst>")));
    }

    [TestMethod]
    public void Unedited_AmongTheShapesWithABlockInside_IsWrittenOnce()
    {
        // The shape list tracks the outer block by its shape; the inner one is in the text of the outer.
        AssertSlideIsKept(Chosen(Sp(Chosen(Rect, Ellipse))));
    }

    [TestMethod]
    public void Unedited_AmongTheShapes_WithAnIdThatTheReaderRepaired_IsWrittenWithTheNewId()
    {
        // Found by the shape-tree fuzz target: both shapes have no ID, so the reader gives them 2 and 3; and the shape of the block repeats the ID of the shape in front of it.
        const string NoId = "<p:sp><p:nvSpPr><p:cNvPr name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        foreach (string shapes in new[] { FellBack(NoId) + NoId, Sp(string.Empty) + FellBack(Sp(string.Empty)) })
        {
            SlideReading first = ReadSlide(Slide(shapes));
            string written = WriteSlide(first, out _);
            SlideReading second = ReadSlide(written);

            CollectionAssert.AreEqual(new uint[] { 2, 3 }, first.Tree.Shapes.Select(static shape => shape.Id).ToArray(), shapes);
            CollectionAssert.AreEqual(new uint[] { 2, 3 }, second.Tree.Shapes.Select(static shape => shape.Id).ToArray(), written);
            Assert.AreEqual(Content(written, "spTree"), Content(WriteSlide(second, out _), "spTree"));
        }
    }

    [TestMethod]
    public void Unedited_APrefixUsedInRequiresOnly_IsDeclaredOnTheRoot()
    {
        // a16 and x are named by Requires values and by no element or attribute.
        string written = RoundTripSlide(Slide(Sp("<a:prstGeom prst=\"rect\">" + "<mc:AlternateContent><mc:Choice Requires=\"x\"/><mc:Choice Requires=\"a16\"><a:avLst/></mc:Choice></mc:AlternateContent></a:prstGeom>")), out _);

        XElement root = XDocument.Parse(written).Root!;
        Assert.AreEqual(A16, root.GetNamespaceOfPrefix("a16")?.NamespaceName);
        Assert.AreEqual("urn:test:x", root.GetNamespaceOfPrefix("x")?.NamespaceName);
        Assert.AreEqual(written, RoundTripSlide(written, out _));
    }

    // ---- edited ----

    [TestMethod]
    public void Edited_WithAChoiceSelected_KeepsTheConditionAroundTheNewContent()
    {
        SlideReading reading = ReadSlide(Slide(Sp(Chosen(Rect, Ellipse) + "<a:ln/>")));
        reading.State.Geometries!.Set(reading.Shape, PresetGeometry.Create(PresetShape.Triangle));

        string written = WriteSlide(reading, out string[] codes);

        AssertEditedSlide(Sp("<mc:AlternateContent><mc:Choice Requires=\"a16\"><a:prstGeom prst=\"triangle\"><a:avLst/></a:prstGeom></mc:Choice></mc:AlternateContent><a:ln/>"), written);
        CollectionAssert.Contains(codes, "PS2112");
    }

    [TestMethod]
    public void Edited_WithTheFallbackSelected_IsWrittenWithoutABlock()
    {
        SlideReading reading = ReadSlide(Slide(Sp(FellBack(Rect, Ellipse))));
        reading.State.Geometries!.Set(reading.Shape, PresetGeometry.Create(PresetShape.Triangle));

        string written = WriteSlide(reading, out string[] codes);

        AssertEditedSlide(Sp("<a:prstGeom prst=\"triangle\"><a:avLst/></a:prstGeom>"), written);
        CollectionAssert.Contains(codes, "PS2112");
    }

    [TestMethod]
    public void Edited_ContentDeleted_DropsTheBlock()
    {
        // A placeholder, because any other shape whose geometry is taken away is written with the default of the model.
        const string Placeholder = "<p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr><p:ph/></p:nvPr>";
        SlideReading reading = ReadSlide(Slide(Sp(Chosen(Rect, Ellipse) + "<a:ln/>", Placeholder)));
        reading.State.Geometries!.Set(reading.Shape, null);

        string written = WriteSlide(reading, out string[] codes);

        AssertEditedSlide(Sp("<a:ln/>", Placeholder), written);
        CollectionAssert.Contains(codes, "PS2112");
    }

    [TestMethod]
    public void Edited_InsideTheGeometry_IsNotLost()
    {
        SlideReading reading = ReadSlide(Slide(Sp("<a:prstGeom prst=\"roundRect\"><a:avLst>" + FellBack(Gd) + "</a:avLst></a:prstGeom>")));
        var geometry = (PresetGeometry)reading.State.Geometries!.Get(reading.Shape)!;
        reading.State.Geometries.Set(reading.Shape, geometry.WithAdjustment("adj", 99));

        string written = WriteSlide(reading, out _);

        StringAssert.Contains(written, "val 99", StringComparison.Ordinal);
        Assert.IsFalse(written.Contains("val 10\"", StringComparison.Ordinal), written);
        string second = RoundTripSlide(written, out _);
        Assert.AreEqual(Content(written, "spTree"), Content(second, "spTree"));
    }

    [TestMethod]
    public void Edited_ElsewhereInTheShape_KeepsTheBlock()
    {
        SlideReading reading = ReadSlide(Slide(Sp(Chosen(Rect, Ellipse))));
        reading.Shape.Name = "T";

        string written = WriteSlide(reading, out string[] codes);

        AssertEditedSlide(Sp(Chosen(Rect, Ellipse), "<p:cNvPr id=\"2\" name=\"T\"/><p:cNvSpPr/><p:nvPr/>"), written);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    public void Edited_TheName_InABlockOfTheNonVisualProperties_IsNotLost()
    {
        SlideReading reading = ReadSlide(Slide(Sp(Rect, FellBack("<p:cNvPr id=\"2\" name=\"S\"/>") + "<p:cNvSpPr/><p:nvPr/>")));
        reading.Shape.Name = "T";

        string written = WriteSlide(reading, out _);

        AssertEditedSlide(Sp(Rect, "<p:cNvPr id=\"2\" name=\"T\"/><p:cNvSpPr/><p:nvPr/>"), written);
    }

    // ---- text ----

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Text_UneditedInTheBodyProperties_IsWrittenOnce(bool choice)
    {
        string properties = "<a:bodyPr>" + (choice ? Chosen("<a:spAutoFit/>", "<a:noAutofit/>") : FellBack("<a:spAutoFit/>", "<a:noAutofit/>")) + "</a:bodyPr>";

        string written = RoundTripText(Text("<a:p>" + Run + "</a:p>", properties), out string[] codes);

        AssertText(properties + "<a:lstStyle/><a:p>" + Run + "</a:p>", written);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Text_UneditedInTheRunProperties_IsWrittenOnce(bool choice)
    {
        const string Font = "<a:latin typeface=\"Arial\"/>";
        string paragraph = "<a:p><a:r><a:rPr>" + (choice ? Chosen(Font) : FellBack(Font)) + "</a:rPr><a:t>one</a:t></a:r></a:p>";

        string written = RoundTripText(Text(paragraph), out string[] codes);

        AssertText("<a:bodyPr/><a:lstStyle/>" + paragraph, written);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    public void Text_UneditedAroundAParagraph_IsWrittenOnce()
    {
        string paragraphs = FellBack("<a:p>" + Run + "</a:p>", "<a:p/>") + "<a:p/>";

        string written = RoundTripText(Text(paragraphs), out string[] codes);

        AssertText("<a:bodyPr/><a:lstStyle/>" + paragraphs, written);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Text_UneditedAroundOrInEveryElement_IsWrittenOnce(bool choice)
    {
        const string Font = "<a:latin typeface=\"Arial\"/>";
        const string Properties = "<a:rPr lang=\"en-US\">" + Font + "</a:rPr>";
        const string FieldStart = "<a:fld id=\"{00000000-0000-0000-0000-000000000001}\" type=\"slidenum\">";
        string Block(string content)
        {
            return choice ? Chosen(content, "<x:other/>") : FellBack(content, "<x:other/>");
        }

        string[] bodies =
        [
            // The children of the body.
            Block("<a:bodyPr/>") + "<a:lstStyle/><a:p>" + Run + "</a:p>",
            "<a:bodyPr/>" + Block("<a:lstStyle/>") + "<a:p>" + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/>" + Block("<a:p>" + Run + "</a:p><a:p/>") + "<a:p/>",
            "<a:bodyPr/><a:lstStyle><a:lvl1pPr>" + Block("<a:buNone/>") + "</a:lvl1pPr></a:lstStyle><a:p/>",

            // The items of a paragraph and its properties.
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + Block(Run) + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + Block(FieldStart + "<a:t>1</a:t></a:fld>") + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + Block("<a:br/>") + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Block("<a:pPr algn=\"ctr\"/>") + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p><a:pPr algn=\"ctr\">" + Block("<a:buNone/>") + "</a:pPr>" + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + Block("<a:endParaRPr lang=\"en-US\"/>") + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + "<a:endParaRPr lang=\"en-US\">" + Block(Font) + "</a:endParaRPr></a:p>",

            // The children of a run, a field and a break.
            "<a:bodyPr/><a:lstStyle/><a:p><a:r>" + Block(Properties) + "<a:t>one</a:t></a:r></a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p><a:r>" + Properties + Block("<a:t>one</a:t>") + "</a:r></a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + FieldStart + Block(Properties) + "<a:t>1</a:t></a:fld></a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + FieldStart + "<a:rPr lang=\"en-US\">" + Block(Font) + "</a:rPr><a:t>1</a:t></a:fld></a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + FieldStart + Properties + Block("<a:pPr algn=\"ctr\"/>") + "<a:t>1</a:t></a:fld></a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + "<a:br>" + Block(Properties) + "</a:br>" + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/><a:p>" + Run + "<a:br><a:rPr lang=\"en-US\">" + Block(Font) + "</a:rPr></a:br>" + Run + "</a:p>",

            // Blocks in blocks (SR-TXT-165).
            "<a:bodyPr/><a:lstStyle/><a:p>" + Block(Run + Block(Run) + "<a:br/>") + Run + "</a:p>",
            "<a:bodyPr/><a:lstStyle/>" + Block("<a:p><a:r>" + Block("<a:rPr lang=\"en-US\">" + Block(Font) + "</a:rPr>") + "<a:t>one</a:t></a:r></a:p>"),
        ];
        foreach (string body in bodies)
        {
            string written = RoundTripText(TextPart(body), out string[] codes);

            AssertText(body, written);
            Assert.IsEmpty(codes, body);
        }
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Text_UneditedInAnEquation_IsWrittenOnce(bool choice)
    {
        // The item keeps the markup of the equation, and its model is read from that; ECMA-376 Part 1 section 22.1.2 has the elements.
        const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
        const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
        const string MathRun = "<m:r><m:t>x</m:t></m:r>";
        const string Fraction = "<m:f><m:num>" + MathRun + "</m:num><m:den>" + MathRun + "</m:den></m:f>";
        string Block(string content)
        {
            return choice ? Chosen(content, "<x:other/>") : FellBack(content, "<x:other/>");
        }

        string[] equations =
        [
            "<m:oMath>" + Block(MathRun) + MathRun + "</m:oMath>",
            "<m:oMath>" + Block(Fraction) + "</m:oMath>",
            "<m:oMath><m:f>" + Block("<m:num>" + MathRun + "</m:num>") + "<m:den>" + MathRun + "</m:den></m:f></m:oMath>",
            "<m:oMathPara>" + Block("<m:oMath>" + MathRun + "</m:oMath>") + "</m:oMathPara>",
            Block("<m:oMath>" + MathRun + "</m:oMath>"),
        ];
        foreach (string equation in equations)
        {
            string body = "<a:bodyPr/><a:lstStyle/><a:p>" + Run + "<a14:m xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + M + "\">" + equation + "</a14:m></a:p>";

            string written = RoundTripText(TextPart(body), out _);

            Assert.AreEqual(1, Regex.Count(written, "<mc:AlternateContent"), equation);
            Assert.AreEqual(Regex.Count(equation, "<m:t>"), Regex.Count(written, "<m:t>"), equation);
            Assert.AreEqual(written, RoundTripText(written, out _), equation);
        }
    }

    [TestMethod]
    [DataRow(true, DisplayName = "a choice is selected")]
    [DataRow(false, DisplayName = "the fallback is selected")]
    public void Text_EditedInAnyElement_IsWrittenOnceWithTheEdit(bool choice)
    {
        const string FieldStart = "<a:fld id=\"{00000000-0000-0000-0000-000000000001}\" type=\"slidenum\">";
        const string Arial = "<a:rPr><a:latin typeface=\"Arial\"/></a:rPr>";
        const string Calibri = "<a:rPr><a:latin typeface=\"Calibri\"/></a:rPr>";
        string Block(string content)
        {
            return choice ? Chosen(content, "<x:other/>") : FellBack(content, "<x:other/>");
        }

        string Edited(string content)
        {
            return choice ? "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + content + "</mc:Choice></mc:AlternateContent>" : content;
        }

        static void SetFont(RunProperties properties)
        {
            properties.Latin = new TextFont("Calibri");
        }

        (string Before, Action<TextBody> Edit, string After)[] cases =
        [
            (Block("<a:bodyPr/>") + "<a:lstStyle/><a:p/>", static body => body.Properties.Wrap = TextWrapping.None, Edited("<a:bodyPr wrap=\"none\"/>") + "<a:lstStyle/><a:p/>"),
            ("<a:bodyPr/><a:lstStyle/><a:p>" + Block(Run) + "<a:r><a:t>two</a:t></a:r></a:p>", static body => ((PowerSharp.RichText.Run)body.Paragraphs[0].Items[0]).Text = "new", "<a:bodyPr/><a:lstStyle/><a:p>" + Edited("<a:r><a:t>new</a:t></a:r>") + "<a:r><a:t>two</a:t></a:r></a:p>"),
            ("<a:bodyPr/><a:lstStyle/><a:p><a:r>" + Block(Arial) + "<a:t>one</a:t></a:r></a:p>", static body => SetFont(((PowerSharp.RichText.Run)body.Paragraphs[0].Items[0]).Properties), "<a:bodyPr/><a:lstStyle/><a:p><a:r>" + Edited(Calibri) + "<a:t>one</a:t></a:r></a:p>"),
            ("<a:bodyPr/><a:lstStyle/><a:p>" + FieldStart + Block(Arial) + "<a:t>1</a:t></a:fld></a:p>", static body => SetFont(((TextField)body.Paragraphs[0].Items[0]).Properties), "<a:bodyPr/><a:lstStyle/><a:p>" + FieldStart + Edited(Calibri) + "<a:t>1</a:t></a:fld></a:p>"),
            ("<a:bodyPr/><a:lstStyle/><a:p><a:br>" + Block(Arial) + "</a:br></a:p>", static body => SetFont(((LineBreak)body.Paragraphs[0].Items[0]).Properties), "<a:bodyPr/><a:lstStyle/><a:p><a:br>" + Edited(Calibri) + "</a:br></a:p>"),
        ];
        foreach ((string before, Action<TextBody> edit, string after) in cases)
        {
            TextBody body = ReadText(TextPart(before), out TextBodyReadResult details);
            edit(body);

            string written = WriteText(body, details, out string[] codes);

            Assert.AreEqual("<p:txBody>" + after + "</p:txBody>", Content(written, "txBody"), before);
            CollectionAssert.Contains(codes, "PS2112", before);
            Assert.AreEqual(Content(written, "txBody"), Content(RoundTripText(written, out _), "txBody"), before);
        }
    }

    [TestMethod]
    public void Text_UneditedInsideABlockAmongTheItems_IsWrittenOnce()
    {
        string paragraph = "<a:p>" + Chosen("<a:r><a:rPr>" + Chosen("<a:latin typeface=\"Arial\"/>") + "</a:rPr><a:t>one</a:t></a:r>") + "</a:p>";

        string written = RoundTripText(Text(paragraph), out string[] codes);

        AssertText("<a:bodyPr/><a:lstStyle/>" + paragraph, written);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    public void Text_EditedRunProperties_KeepTheConditionAroundTheNewContent()
    {
        TextBody body = ReadText(Text("<a:p><a:r><a:rPr>" + Chosen("<a:latin typeface=\"Arial\"/>") + "</a:rPr><a:t>one</a:t></a:r></a:p>"), out TextBodyReadResult details);
        ((PowerSharp.RichText.Run)body.Paragraphs[0].Items[0]).Properties.Latin = new TextFont("Calibri");

        string written = WriteText(body, details, out string[] codes);

        Assert.AreEqual(
            "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr><mc:AlternateContent><mc:Choice Requires=\"a16\"><a:latin typeface=\"Calibri\"/></mc:Choice></mc:AlternateContent></a:rPr><a:t>one</a:t></a:r></a:p></p:txBody>",
            Content(written, "txBody"));
        Assert.AreEqual(Content(written, "txBody"), Content(RoundTripText(written, out _), "txBody"));
        CollectionAssert.Contains(codes, "PS2112");
    }

    [TestMethod]
    public void Text_ADuplicateOfTheParagraphProperties_DoesNotGrowThePart()
    {
        // The second a:pPr is dropped, as it always was; the block in it has no place any more.
        string written = RoundTripText(Text("<a:p><a:pPr algn=\"ctr\"/><a:pPr>" + FellBack("<a:buNone/>") + "</a:pPr>" + Run + "</a:p>"), out _);

        Assert.AreEqual(written, RoundTripText(written, out _));
        Assert.IsLessThanOrEqualTo(1, Regex.Count(written, "<a:buNone"));
    }

    [TestMethod]
    public void Text_ABlockInADuplicateOfTheParagraphProperties_DoesNotTakeTheRunBehindIt()
    {
        // Found by the text fuzz target: the branch of the dropped block has as many elements as the paragraph has runs behind it.
        string written = RoundTripText(Text("<a:p><a:pPr/><a:pPr>" + Chosen("<x:o/>") + "</a:pPr>" + Run + "</a:p>"), out _);

        TextBody body = ReadText(written, out _);
        Assert.HasCount(1, body.Paragraphs[0].Items);
        Assert.AreEqual("one", ((PowerSharp.RichText.Run)body.Paragraphs[0].Items[0]).Text);
        Assert.AreEqual(written, RoundTripText(written, out _));
    }

    // ---- attributes that an element would have twice ----

    [TestMethod]
    public void AttributesAndElements_OfSeveralNonVisualProperties_AreWrittenOnce()
    {
        static string NonVisual(string value)
        {
            return "<p:nvSpPr><p:cNvPr id=\"2\" na=\"" + value + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>";
        }

        string written = RoundTripSlide(Slide("<p:sp>" + NonVisual("1") + NonVisual("2") + NonVisual("3") + "<p:spPr/></p:sp>"), out _);

        XElement properties = XDocument.Parse(written).Descendants(XName.Get("sp", P)).Single().Descendants(XName.Get("cNvPr", P)).Single();
        Assert.AreEqual("1", (string?)properties.Attribute("na"), "The shape has the properties of the first element.");
        Assert.AreEqual(written, RoundTripSlide(written, out _));
    }

    [TestMethod]
    public void AttributesOfANamespace_OfSeveralNonVisualProperties_AreWrittenOnce()
    {
        static string NonVisual(string prefix, string value)
        {
            return "<p:nvSpPr><p:cNvPr id=\"2\" xmlns:" + prefix + "=\"urn:test:y\" " + prefix + ":na=\"" + value + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>";
        }

        string written = RoundTripSlide(Slide("<p:sp>" + NonVisual("y", "1") + NonVisual("z", "2") + NonVisual("y", "3") + "<p:spPr/></p:sp>"), out _);

        XElement properties = XDocument.Parse(written).Descendants(XName.Get("sp", P)).Single().Descendants(XName.Get("cNvPr", P)).Single();
        Assert.AreEqual("1", (string?)properties.Attribute(XName.Get("na", "urn:test:y")));
        Assert.AreEqual(Content(written, "spTree"), Content(RoundTripSlide(written, out _), "spTree"));
    }
}
