// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.InkML;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Objects;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>
/// Tests of the mapping of ink content parts (T15.12.07, FR-MED-180, FR-MED-186, FR-MED-189, SR-MED-070, SR-MED-071, SR-MED-074): which class a content part becomes, that the annotations and Office metadata
/// of the InkML part are kept with their places, that ink actions keep their content, that recorded ink keeps the identifiers and times of its traces, and that the <c>mc:AlternateContent</c> fallback of an
/// ink content part stays. The InkML is written by hand the way Microsoft 365 writes it (W3C InkML Recommendation for the elements, MS-ODRAWXML and MS-PPTX for the content-part markup); the expected values
/// are what the documents say: <c>timeOffset</c> and <c>duration</c> are milliseconds (InkML 1.0 section 3.1.4), so 1200 ms is 12,000,000 ticks of 100 ns.
/// </summary>
/// <remarks>
/// The points come from the trace data decoder and the coordinate mapper (T15.12.03, T15.12.04) and the brushes from the brush mapper (T15.12.05), end to end. The test ink writes X and Y in himetric
/// (0.01 mm, 360 EMU), so "10 20" is (3,600, 7,200) EMU; the Office cm layout (1000 numbers per cm, so 360 EMU a number too) is used where pressure and time are tested.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-180")]
[Requirement("FR-MED-186")]
[Requirement("FR-MED-189")]
[Requirement("SR-MED-070")]
[Requirement("SR-MED-071")]
[Requirement("SR-MED-074")]
public sealed class InkContentPartMappingTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string InkPart = "/ppt/ink/ink1.xml";
    private const string InkRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string InkNs = "http://www.w3.org/2003/InkML";
    private const string MsInk = "http://schemas.microsoft.com/ink/2010/main";
    private const string Emma = "http://www.w3.org/2003/04/emma";

    private const string SlideNamespaces =
        " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:p14=\"" + P14 + "\" xmlns:a14=\"" + A14 + "\" xmlns:x=\"urn:test\" mc:Ignorable=\"x\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string InkNamespaces = " xmlns:inkml=\"" + InkNs + "\" xmlns:msink=\"" + MsInk + "\" xmlns:emma=\"" + Emma + "\"";

    // Definitions with himetric units, which PowerPoint 16.0 refuses (it wants cm) and other producers may write: a context with an ink source (X and Y in himetric) and a timestamp, and a brush.
    private const string Definitions =
        "<inkml:definitions>"
        + "<inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"inkSrc0\"><inkml:traceFormat>"
        + "<inkml:channel name=\"X\" type=\"integer\" max=\"32767\" units=\"himetric\"/><inkml:channel name=\"Y\" type=\"integer\" max=\"32767\" units=\"himetric\"/>"
        + "</inkml:traceFormat><inkml:channelProperties>"
        + "<inkml:channelProperty channel=\"X\" name=\"resolution\" value=\"1\" units=\"1/himetric\"/>"
        + "<inkml:channelProperty channel=\"Y\" name=\"resolution\" value=\"1\" units=\"1/himetric\"/>"
        + "</inkml:channelProperties></inkml:inkSource><inkml:timestamp xml:id=\"ts0\" timeString=\"2024-03-05T10:20:30.000\"/></inkml:context>"
        + "<inkml:brush xml:id=\"br0\"><inkml:brushProperty name=\"width\" value=\"0.035\" units=\"cm\"/><inkml:brushProperty name=\"color\" value=\"#E71224\"/></inkml:brush>"
        + "</inkml:definitions>";

    private const string Interpretation =
        "<inkml:annotationXML><emma:emma version=\"1.0\"><emma:interpretation id=\"interp0\" emma:medium=\"tactile\" emma:mode=\"ink\">"
        + "<emma:literal>word</emma:literal></emma:interpretation></emma:emma></inkml:annotationXML>";

    // Recorded ink: two traces in a group with times, and one trace without.
    private const string RecordedBody =
        Definitions
        + "<inkml:traceGroup xml:id=\"grp0\" msink:idx=\"7\">" + Interpretation
        + "<inkml:trace xml:id=\"tr0\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"1200\" duration=\"350\">10 20, 30 40, 50 60</inkml:trace>"
        + "<inkml:trace xml:id=\"tr1\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"2000.5\" duration=\"125\">70 80, 90 100</inkml:trace>"
        + "<inkml:futureThing xml:id=\"ft0\"/>"
        + "</inkml:traceGroup>"
        + "<inkml:trace xml:id=\"tr2\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2, 3 4</inkml:trace>";

    // Ink actions: definitions and an annotation, and no trace.
    private const string ActionsBody =
        Definitions + "<inkml:annotation type=\"actions\">lasso</inkml:annotation><msink:actions xml:id=\"a0\" msink:kind=\"lasso\"><msink:target ref=\"tr9\"/></msink:actions>";

    private const string NonVisual =
        "<p14:nvContentPartPr><p14:cNvPr id=\"4\" name=\"Ink 3\"/><p14:cNvContentPartPr>"
        + "<a14:cpLocks noGrp=\"1\" noRot=\"1\" noChangeAspect=\"1\"/></p14:cNvContentPartPr><p14:nvPr/></p14:nvContentPartPr>";

    private const string Xfrm = "<p14:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></p14:xfrm>";

    private const string ContentPart =
        "<p:contentPart p14:bwMode=\"auto\" r:id=\"rId2\">" + NonVisual + Xfrm + "<x:note n=\"1\"/></p:contentPart>";

    private const string FallbackPicture =
        "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Ink 3\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId3\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
        + "<p:spPr><a:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";

    private const string AlternateInk =
        "<mc:AlternateContent><mc:Choice Requires=\"p14\">" + ContentPart + "</mc:Choice><mc:Fallback>" + FallbackPicture + "</mc:Fallback></mc:AlternateContent>";

    private static readonly string[] s_ps1509 = ["PS1509"];
    private static readonly string[] s_traceIds = ["tr0", "tr1", "tr2"];
    private static readonly string[] s_keptTraceIds = ["t0", "t1", "t3"];
    private static readonly string[] s_actionItems = ["annotation", "actions"];

    // ---- harness ----

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required InkContentPartMapping Mapping { get; init; }

        public required ShapeReadState State { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required string[] Codes { get; init; }

        public Shape this[int index] => Tree.Shapes[index];
    }

    private sealed class Written
    {
        public required string Text { get; init; }

        public required XElement Tree { get; init; }
    }

    private static string InkMl(string body, string root = "inkml:ink")
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\n<" + root + InkNamespaces + " documentID=\"{6E0E5B0A-5D4A-4B63-9B53-0A4B3D9D1E10}\">" + body + "</" + root + ">";
    }

    private static Reading Read(
        string treeContent,
        string? ink = null,
        string inkContentType = "application/inkml+xml",
        bool understandP14 = true,
        ResourceLimits? limits = null,
        bool partPresent = true,
        InkTraceDataLimits? dataLimits = null,
        string relationship = InkRelationship)
    {
        string xml = "<p:sld" + SlideNamespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        MceOptions mce = understandP14
            ? new MceOptions { Understood = PptxUnderstoodNamespaces.Default.With(P14, A14) }
            : PptxUnderstoodNamespaces.MceOptions;
        var context = new PptxReadContext(scope, mceOptions: mce);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        byte[] inkBytes = Encoding.UTF8.GetBytes(ink ?? InkMl(RecordedBody));
        var nonVisual = new NonVisualPropertiesReader();
        var transforms = new ShapeTransformTable();
        var mapping = new InkContentPartMapping(
            nonVisual,
            id => id == "rId2" ? new PartReference("rId2", relationship, InkPart, inkContentType) : null,
            target => partPresent && target.PartName == InkPart ? new MemoryStream(inkBytes, writable: false) : null);
        mapping.DataLimits = dataLimits;

        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        _ = seams.RegisterChild(ShapeElementKind.ContentPart, "xfrm", transforms.CreateGraphicFrameReader());
        mapping.Register(seams);
        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        return new Reading
        {
            Tree = tree,
            Mapping = mapping,
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms },
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
        };
    }

    private static Written Write(Reading reading, out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var seams = new ShapeTreeWriteSeams();
        reading.Mapping.RegisterWriter(seams);
        var shapeTreeWriter = new ShapeTreeWriter(seams, reading.State);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, reading.Layout.MceContext, SlidePart);
            AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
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

        string text = Encoding.UTF8.GetString(stream.ToArray());
        return new Written { Text = text, Tree = XElement.Parse(text).Descendants(XName.Get("spTree", P)).Single() };
    }

    private static XElement Element(string xml)
    {
        return XElement.Parse("<root" + SlideNamespaces + " xmlns:fut=\"urn:test\">" + xml + "</root>").Elements().Single();
    }

    // Markup compared without namespace declarations and with the attributes in name order: neither carries meaning in XML.
    private static void AssertXml(XElement expected, XElement actual, string message)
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

    private static string TreeContent(string shape)
    {
        return Header + shape;
    }

    private static OperationScope NewScope(out CollectingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    // ---- classes ----

    [TestMethod]
    public void Read_InkWithTraces_IsAnInkShapeWithItsTracesInDocumentOrder()
    {
        Reading reading = Read(TreeContent(ContentPart));

        var ink = (InkShape)reading[0];
        Assert.AreEqual(ShapeKind.Ink, ink.Kind);
        CollectionAssert.AreEqual(s_traceIds, ink.Traces.Select(static t => t.Id).ToArray());
        CollectionAssert.AreEqual(new long[] { 3_600, 7_200, 10_800, 14_400, 18_000, 21_600 }, ink.Traces[0].Points.SelectMany(static p => new[] { p.X.Emu, p.Y.Emu }).ToArray());
        Assert.AreEqual(2, ink.Traces[1].Points.Count);
        Assert.AreEqual(1, ink.Brushes.Count, "The three traces and the context share the one brush br0.");
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
        Assert.AreEqual(InkPart, ink.Target.PartName);
        Assert.AreEqual(InkRelationship, ink.Target.RelationshipType, "The relationship type stays as read (SR-MED-070).");
        Assert.AreEqual("rId2", ink.Target.RelationshipId);
    }

    // PowerPoint writes and reads ink through a customXml relationship only (SR-MED-070); this type is one that a damaged file, or one of another producer, can have. PowerPoint drops
    // such a content part; PowerSharp must not.
    [TestMethod]
    [Requirement("SR-MED-070")]
    [Requirement("SR-MED-073")]
    public void EndToEnd_AnotherRelationshipType_KeepsTheInkAndTheType()
    {
        const string Annotation = "http://schemas.microsoft.com/office/2011/relationships/inkAnnotation";
        string ink = InkMl(RecordedBody);
        Reading reading = Read(TreeContent(ContentPart), ink, relationship: Annotation);

        var shape = (InkShape)reading[0];
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
        CollectionAssert.AreEqual(s_traceIds, shape.Traces.Select(static t => t.Id).ToArray());
        Assert.AreEqual(Annotation, shape.Target.RelationshipType);
        Assert.AreEqual(ink, WriteInk(shape));
        AssertXml(Element(ContentPart), Write(reading, out _).Tree.Elements(XName.Get("contentPart", P)).Single(), "The content part as read");

        // An edit changes the part, not what leads to it.
        shape.RemoveTrace(shape.Traces[2]);
        XElement written = Write(reading, out _).Tree.Elements(XName.Get("contentPart", P)).Single();
        Assert.AreEqual("rId2", written.Attribute(XName.Get("id", R))!.Value);
        Assert.AreEqual(Annotation, shape.Target.RelationshipType);
        var again = (InkShape)Read(TreeContent(ContentPart), WriteInk(shape), relationship: Annotation)[0];
        Assert.AreEqual("tr0 tr1", string.Join(' ', again.Traces.Select(static t => t.Id)));
    }

    [TestMethod]
    public void Read_InkWithoutTraces_IsInkActionsThatKeepTheirContent()
    {
        Reading reading = Read(TreeContent(ContentPart), InkMl(ActionsBody));

        var actions = (InkActionsShape)reading[0];
        Assert.AreEqual(ShapeKind.InkActions, actions.Kind);
        PreservedPayload content = actions.Content;
        Assert.AreEqual(InkNs, content.NamespaceUri);
        Assert.AreEqual("ink", content.LocalName);
        Assert.AreEqual("inkml", content.Prefix);

        // The content is the root element of the part with everything in it: the definitions, the annotation and the Office element with its attribute.
        var kept = XElement.Parse(content.Text!);
        var source = XElement.Parse(InkMl(ActionsBody));
        Assert.IsTrue(XNode.DeepEquals(source, kept), "The content of the ink actions is the root element as written:\n" + content.Text);
        Assert.AreEqual("{6E0E5B0A-5D4A-4B63-9B53-0A4B3D9D1E10}", (string?)kept.Attribute("documentID"));
        Assert.IsTrue(content.Text!.Contains("msink:kind=\"lasso\"", StringComparison.Ordinal));
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_InkActions_KeepTheirAnnotationsAndOfficeMetadata()
    {
        Reading reading = Read(TreeContent(ContentPart), InkMl(ActionsBody));

        Assert.IsTrue(reading.Mapping.TryGetPreservation(reading[0], out InkPartPreservation? kept));
        Assert.AreEqual(0, kept.Timing.Count, "Ink actions have no traces.");
        Assert.IsFalse(kept.IsRecorded);
        InkMetadataItem[] items = [.. kept.Metadata.Items];
        CollectionAssert.AreEqual(s_actionItems, items.Select(static i => i.LocalName).ToArray());
        Assert.AreEqual(InkMetadataKind.Annotation, items[0].Kind);
        Assert.AreEqual("actions", items[0].Type);
        Assert.AreEqual("lasso", XElement.Parse(items[0].Xml).Value);
        Assert.AreEqual(InkMetadataKind.ForeignElement, items[1].Kind);
        Assert.AreEqual(MsInk, items[1].NamespaceUri);
        Assert.AreEqual(new InkMetadataAnchor("ink", null, 2), items[1].Anchor, "Definitions are child 0 and the annotation child 1 of the root.");
        Assert.IsTrue(items[1].Xml.Contains("<msink:target ref=\"tr9\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Read_ShapeId_IsTheOneThatARecordingTargets()
    {
        // p:inkTgt spid of the timing tree of a recording (chapter 20) names the shape by the id of p14:cNvPr; chapter 09 reads it into Shape.Id.
        Reading reading = Read(TreeContent(ContentPart));

        Assert.AreEqual(4u, reading[0].Id);
        Assert.AreEqual("Ink 3", reading[0].Name);
    }

    [TestMethod]
    public void Read_ElementChildren_AreModeledOrKeptAtTheirAnchors()
    {
        Reading reading = Read(TreeContent(ContentPart));

        Shape ink = reading[0];
        Assert.IsTrue(reading.State.Transforms!.Get(ink) is not null, "p14:xfrm is read by the registered reader.");
        PreservedPayload[] kept = [.. ink.Preserved.Where(static p => p.Kind == PreservedKind.Element)];
        Assert.AreEqual(1, kept.Length);
        Assert.AreEqual("note", kept[0].LocalName);
        Assert.AreEqual(1, ink.Preserved.Count(static p => p.Kind == PreservedKind.Attribute), "p14:bwMode is kept; r:id is not an attribute payload.");
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
    }

    // ---- recordings ----

    [TestMethod]
    public void Read_RecordedInk_KeepsTheIdentifiersAndTimesOfItsTraces()
    {
        Reading reading = Read(TreeContent(ContentPart));

        var ink = (InkShape)reading[0];
        Assert.AreEqual(TimeSpan.FromTicks(12_000_000), ink.Traces[0].Start);
        Assert.AreEqual(TimeSpan.FromTicks(3_500_000), ink.Traces[0].Duration);
        Assert.AreEqual(TimeSpan.FromTicks(20_005_000), ink.Traces[1].Start, "2000.5 ms.");
        Assert.AreEqual(TimeSpan.FromTicks(1_250_000), ink.Traces[1].Duration);
        Assert.IsNull(ink.Traces[2].Start);
        Assert.IsNull(ink.Traces[2].Duration);

        Assert.IsTrue(reading.Mapping.TryGetPreservation(ink, out InkPartPreservation? kept));
        Assert.IsTrue(kept.IsRecorded);
        CollectionAssert.AreEqual(
            new InkRecordedTrace[]
            {
                new("tr0", "grp0", 1200, 350, "#ctx0"),
                new("tr1", "grp0", 2000.5, 125, "#ctx0"),
                new("tr2", null, null, null, "#ctx0"),
            },
            kept.Timing.ToArray());
    }

    [TestMethod]
    public void Read_InkWithoutTimes_IsNotARecording()
    {
        string body = Definitions + "<inkml:trace xml:id=\"t0\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2, 3 4</inkml:trace>";

        Reading reading = Read(TreeContent(ContentPart), InkMl(body));

        Assert.IsTrue(reading.Mapping.TryGetPreservation(reading[0], out InkPartPreservation? kept));
        Assert.IsFalse(kept.IsRecorded);
        Assert.AreEqual(1, kept.Timing.Count);
    }

    [TestMethod]
    public void Read_TraceTimes_AreRoundedToTicksAndNegativeDurationsAreAbsent()
    {
        string body = Definitions
            + "<inkml:trace xml:id=\"t0\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"-250\" duration=\"-5\">1 2</inkml:trace>"
            + "<inkml:trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"0.00005\" duration=\"0\">1 2</inkml:trace>";

        Reading reading = Read(TreeContent(ContentPart), InkMl(body));

        var ink = (InkShape)reading[0];
        Assert.AreEqual(TimeSpan.FromTicks(-2_500_000), ink.Traces[0].Start, "A negative offset is before the timestamp.");
        Assert.IsNull(ink.Traces[0].Duration, "The model has no negative duration; the value of the file stays in the timing references.");
        Assert.AreEqual(TimeSpan.FromTicks(1), ink.Traces[1].Start, "0.00005 ms is half a tick, which rounds away from zero.");
        Assert.AreEqual(TimeSpan.Zero, ink.Traces[1].Duration);
        Assert.IsTrue(reading.Mapping.TryGetPreservation(ink, out InkPartPreservation? kept));
        Assert.AreEqual(-5, kept.Timing[0].DurationMilliseconds);
    }

    // ---- annotations and Office metadata ----

    [TestMethod]
    public void Metadata_OfficeInk_KeepsAnnotationsForeignElementsAndAttributesWithTheirPlaces()
    {
        var metadata = InkPartMetadata.Collect(Encoding.UTF8.GetBytes(InkMl(RecordedBody)), NewScope(out _));

        Assert.AreEqual("{6E0E5B0A-5D4A-4B63-9B53-0A4B3D9D1E10}", metadata.DocumentId);
        CollectionAssert.AreEqual(
            new[] { ("inkml", InkNs), ("msink", MsInk), ("emma", Emma) },
            metadata.RootNamespaces.Select(static n => (n.Prefix, n.NamespaceUri)).ToArray());

        Assert.AreEqual(2, metadata.Items.Count);
        InkMetadataItem annotation = metadata.Items[0];
        Assert.AreEqual(InkMetadataKind.AnnotationXml, annotation.Kind);
        Assert.AreEqual(new InkMetadataAnchor("ink/traceGroup", "grp0", 0), annotation.Anchor);
        XElement emma = XElement.Parse(annotation.Xml).Elements().Single();
        Assert.AreEqual(XName.Get("emma", Emma), emma.Name);
        Assert.AreEqual("word", emma.Descendants(XName.Get("literal", Emma)).Single().Value);
        Assert.AreEqual("tactile", (string?)emma.Descendants(XName.Get("interpretation", Emma)).Single().Attribute(XName.Get("medium", Emma)));

        InkMetadataItem unknown = metadata.Items[1];
        Assert.AreEqual(InkMetadataKind.UnknownInkMlElement, unknown.Kind);
        Assert.AreEqual("futureThing", unknown.LocalName);
        Assert.AreEqual(new InkMetadataAnchor("ink/traceGroup", "grp0", 3), unknown.Anchor, "After the annotation and the two traces.");

        InkForeignAttribute attribute = metadata.Attributes.Single();
        Assert.AreEqual(MsInk, attribute.NamespaceUri);
        Assert.AreEqual("idx", attribute.LocalName);
        Assert.AreEqual("7", attribute.Value);
        Assert.AreEqual("traceGroup", attribute.OwnerLocalName);
        Assert.AreEqual(new InkMetadataAnchor("ink", null, 1), attribute.Owner, "The group is the second child of the root, after the definitions.");
    }

    [TestMethod]
    public void Metadata_AnItemWrittenAgain_ReadsBackAsTheSameElement()
    {
        var metadata = InkPartMetadata.Collect(Encoding.UTF8.GetBytes(InkMl(RecordedBody)), NewScope(out _));
        var builder = new StringBuilder();
        using (var writer = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        {
            writer.WriteStartElement("inkml", "traceGroup", InkNs);
            foreach (InkMetadataItem item in metadata.Items)
            {
                InkPartMetadata.Write(writer, item, NewScope(out _));
            }

            writer.WriteEndElement();
        }

        var written = XElement.Parse(builder.ToString());
        XElement source = XElement.Parse(InkMl(RecordedBody)).Elements(XName.Get("traceGroup", InkNs)).Single();
        XElement annotation = written.Elements(XName.Get("annotationXML", InkNs)).Single();
        Assert.IsTrue(
            XNode.DeepEquals(Normalize(source.Elements(XName.Get("annotationXML", InkNs)).Single()), Normalize(annotation)),
            "The annotation comes back with the emma markup it had:\n" + annotation);
        Assert.AreEqual("ft0", (string?)written.Elements(XName.Get("futureThing", InkNs)).Single().Attribute(XNamespace.Xml + "id"));
    }

    [TestMethod]
    public void Metadata_DocumentWithoutMetadata_IsEmpty()
    {
        var metadata = InkPartMetadata.Collect(Encoding.UTF8.GetBytes(InkMl(Definitions + "<inkml:trace>1 2</inkml:trace>")), NewScope(out _));

        Assert.IsTrue(metadata.IsEmpty);
        Assert.AreEqual(3, metadata.RootNamespaces.Count);
    }

    [TestMethod]
    public void Metadata_AnnotationsInContextsAndBrushes_AreKeptWhereTheyStand()
    {
        string body = "<inkml:definitions><inkml:context xml:id=\"c1\"><msink:flag xmlns:msink=\"" + MsInk + "\" v=\"1\"/></inkml:context>"
            + "<inkml:brush xml:id=\"b1\"><inkml:brushProperty name=\"width\" value=\"1\"><inkml:annotation>why</inkml:annotation></inkml:brushProperty></inkml:brush></inkml:definitions>";

        var metadata = InkPartMetadata.Collect(Encoding.UTF8.GetBytes(InkMl(body)), NewScope(out _));

        Assert.AreEqual(2, metadata.Items.Count);
        Assert.AreEqual(new InkMetadataAnchor("ink/definitions/context", "c1", 0), metadata.Items[0].Anchor);
        Assert.AreEqual(new InkMetadataAnchor("ink/definitions/brush/brushProperty", null, 0), metadata.Items[1].Anchor);
        Assert.AreEqual(InkMetadataKind.Annotation, metadata.Items[1].Kind);
    }

    [TestMethod]
    public void Metadata_NotInkMl_IsEmpty()
    {
        Assert.AreSame(InkPartMetadata.Empty, InkPartMetadata.Collect(Encoding.UTF8.GetBytes("<root/>"), NewScope(out _)));
        Assert.AreSame(InkPartMetadata.Empty, InkPartMetadata.Collect(Encoding.UTF8.GetBytes("<inkml:ink xmlns:inkml=\"" + InkNs + "\"><oops></inkml:ink>"), NewScope(out _)));
    }

    // ---- declined and invalid ----

    [TestMethod]
    public void Read_ATargetThatIsNotInkMl_IsLeftToTheDispatcher()
    {
        Reading reading = Read(TreeContent(ContentPart), inkContentType: "application/vnd.example+xml");

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_MalformedInkMl_ReportsPS1509AndKeepsTheContentPart()
    {
        Reading reading = Read(TreeContent(ContentPart), "<inkml:ink xmlns:inkml=\"" + InkNs + "\"><inkml:trace>1 2</inkml:ink>");

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_NotAnInkMlRoot_ReportsPS1509AndKeepsTheContentPart()
    {
        Reading reading = Read(TreeContent(ContentPart), "<notink/>");

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_AMissingInkPart_ReportsPS1509AndKeepsTheContentPart()
    {
        Reading reading = Read(TreeContent(ContentPart), partPresent: false);

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_APartOverTheXmlLimit_ReportsPS1509AndKeepsTheContentPart()
    {
        Reading reading = Read(TreeContent(ContentPart), ink: InkMl(RecordedBody + "<inkml:annotation>" + new string('x', 5_000) + "</inkml:annotation>"), limits: ResourceLimits.Server with { MaxXmlPartBytes = 4_000 });

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.IsTrue(reading.Codes.Contains("PS1509"), string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_AnInkPartWhoseOnlyTraceCannotBeDecoded_ReportsPS1509OnceAndKeepsTheContentPart()
    {
        string body = Definitions + "<inkml:trace xml:id=\"t0\" contextRef=\"#ctx0\" brushRef=\"#br0\">x y</inkml:trace>";

        Reading reading = Read(TreeContent(ContentPart), InkMl(body));

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_AnInkPartWithOnlyEmptyTraces_ReportsPS1509OnceAndKeepsTheContentPart()
    {
        string body = Definitions + "<inkml:trace xml:id=\"t0\" contextRef=\"#ctx0\" brushRef=\"#br0\"/><inkml:trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\">  </inkml:trace>";

        Reading reading = Read(TreeContent(ContentPart), InkMl(body));

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Read_AMalformedTrace_KeepsItsGoodPoints_AndReportsPS1509Once()
    {
        // t0 is good, t1 breaks at its third point, t2 is bad from the start, t3 is good. Two malformed traces still give one report.
        string body = Definitions
            + "<inkml:trace xml:id=\"t0\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2, 3 4</inkml:trace>"
            + "<inkml:trace xml:id=\"t1\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"10\" duration=\"5\">5 6, 7 8, 9 oops, 11 12</inkml:trace>"
            + "<inkml:trace xml:id=\"t2\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"20\">oops</inkml:trace>"
            + "<inkml:trace xml:id=\"t3\" contextRef=\"#ctx0\" brushRef=\"#br0\">13 14</inkml:trace>";

        Reading reading = Read(TreeContent(ContentPart), InkMl(body));

        var ink = (InkShape)reading[0];
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
        CollectionAssert.AreEqual(s_keptTraceIds, ink.Traces.Select(static t => t.Id).ToArray(), "The trace without a point is left out of the model.");
        Assert.AreEqual(2, ink.Traces[1].Points.Count, "The points before the fault are kept: 5 6 and 7 8.");
        Assert.AreEqual((1_800L, 2_160L), (ink.Traces[1].Points[0].X.Emu, ink.Traces[1].Points[0].Y.Emu));
        Assert.AreEqual((2_520L, 2_880L), (ink.Traces[1].Points[1].X.Emu, ink.Traces[1].Points[1].Y.Emu));
        Assert.IsTrue(reading.Mapping.TryGetPreservation(ink, out InkPartPreservation? kept));
        CollectionAssert.AreEqual(s_keptTraceIds, kept.Timing.Select(static t => t.TraceId).ToArray(), "The timing references stay parallel to the traces of the model.");
    }

    [TestMethod]
    public void Read_APartOverThePointLimit_ReportsPS1509Once_AcrossTraces()
    {
        // tr0 has three points and tr1 two, tr2 two: each is far below the limit of one trace, together they pass 4 (one budget for the part).
        Reading reading = Read(TreeContent(ContentPart), dataLimits: new InkTraceDataLimits { MaxPoints = 4 });

        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);
        Assert.AreEqual("PS1509", string.Join(",", reading.Codes));
        Assert.IsFalse(reading.Mapping.TryGetPreservation(reading[0], out _));
    }

    [TestMethod]
    public void Read_APartAtThePointLimit_IsMapped()
    {
        Reading reading = Read(TreeContent(ContentPart), dataLimits: new InkTraceDataLimits { MaxPoints = 7, MaxPointsPerTrace = 3 });

        Assert.IsInstanceOfType<InkShape>(reading[0]);
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
    }

    // ---- points, brush, timing and the frame, end to end ----

    // The layout of the existing Office fixtures: integer X and Y in cm with 1000 numbers per cm, pressure F up to 1023 and time T in milliseconds relative to a timestamp.
    private const string OfficeDefinitions =
        "<inkml:definitions><inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"inkSrc0\"><inkml:traceFormat>"
        + "<inkml:channel name=\"X\" type=\"integer\" max=\"32767\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" max=\"32767\" units=\"cm\"/>"
        + "<inkml:channel name=\"F\" type=\"integer\" max=\"1023\" units=\"dev\"/><inkml:channel name=\"T\" type=\"integer\" units=\"ms\" respectTo=\"#ts0\"/>"
        + "</inkml:traceFormat><inkml:channelProperties>"
        + "<inkml:channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/><inkml:channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>"
        + "<inkml:channelProperty channel=\"F\" name=\"resolution\" value=\"0\" units=\"1/dev\"/>"
        + "</inkml:channelProperties></inkml:inkSource><inkml:timestamp xml:id=\"ts0\" timeString=\"2024-03-05T10:20:30.000\"/></inkml:context>"
        + "<inkml:brush xml:id=\"br0\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/><inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>"
        + "<inkml:brushProperty name=\"color\" value=\"#E71224\"/><inkml:brushProperty name=\"transparency\" value=\"128\"/><inkml:brushProperty name=\"fitToCurve\" value=\"1\"/></inkml:brush>"
        + "</inkml:definitions>";

    [TestMethod]
    public void Read_OfficeInk_BecomesAnInkShapeWithPointsPressureTimeAndBrush()
    {
        string body = OfficeDefinitions
            + "<inkml:trace xml:id=\"tr0\" contextRef=\"#ctx0\" brushRef=\"#br0\" timeOffset=\"1200\" duration=\"40\">1000 2000 300 5000, 1500 2500 310 5016, 2000 3000 320 5040</inkml:trace>";

        Reading reading = Read(TreeContent(ContentPart), InkMl(body));

        var ink = (InkShape)reading[0];
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
        InkTrace trace = ink.Traces.Single();
        // 1000 numbers per cm: 1000 -> 1 cm = 360,000 EMU, 2000 -> 720,000, 1500 -> 540,000, 2500 -> 900,000, 3000 -> 1,080,000.
        CollectionAssert.AreEqual(new long[] { 360_000, 540_000, 720_000 }, trace.Points.Select(static p => p.X.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 720_000, 900_000, 1_080_000 }, trace.Points.Select(static p => p.Y.Emu).ToArray());
        CollectionAssert.AreEqual(new float?[] { 300f, 310f, 320f }, trace.Points.Select(static p => p.Pressure).ToArray());
        CollectionAssert.AreEqual(new TimeSpan?[] { TimeSpan.Zero, TimeSpan.FromTicks(160_000), TimeSpan.FromTicks(400_000) }, trace.Points.Select(static p => p.Time).ToArray());
        Assert.AreEqual(TimeSpan.FromTicks(12_000_000), trace.Start);
        Assert.AreEqual(TimeSpan.FromTicks(400_000), trace.Duration);

        InkBrush brush = trace.Brush;
        Assert.AreEqual("br0", brush.Id);
        Assert.AreEqual(ColorSpec.FromSrgb(0xE7, 0x12, 0x24), brush.Color);
        Assert.AreEqual(18_000L, brush.Width.Emu, "0.05 cm");
        Assert.AreEqual(18_000L, brush.Height.Emu);
        Assert.IsTrue(brush.FitToCurve);
        Assert.AreEqual(128.0 / 255.0, brush.Transparency.ToFraction(), 1e-5, "transparency 128 of 255");
    }

    [TestMethod]
    public void Read_InkInHimetric_ConvertsThroughTheResolutionOfTheInkSource()
    {
        Reading reading = Read(TreeContent(ContentPart));

        var ink = (InkShape)reading[0];
        // 1 number per himetric, 360 EMU each; 10 20 is (3,600, 7,200); the first trace is 10 20, 30 40, 50 60.
        CollectionAssert.AreEqual(new long[] { 3_600, 10_800, 18_000 }, ink.Traces[0].Points.Select(static p => p.X.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 7_200, 14_400, 21_600 }, ink.Traces[0].Points.Select(static p => p.Y.Emu).ToArray());
        Assert.AreEqual(12_600L, ink.Traces[0].Brush.Width.Emu, "0.035 cm");
        Assert.AreEqual(ColorSpec.FromSrgb(0xE7, 0x12, 0x24), ink.Traces[0].Brush.Color);
    }

    [TestMethod]
    public void TryGetFrameMapping_MapsTheBoxOfTheInkOntoTheExtentOfTheTransform()
    {
        // Points of the first trace span x 3,600..18,000 and y 7,200..21,600 over all traces x 360..32,400 and y 720..36,000 (tr1 90 100, tr2 1 2 and 3 4).
        Reading reading = Read(TreeContent(ContentPart));
        var ink = (InkShape)reading[0];

        Assert.IsTrue(InkContentPartMapping.TryGetFrameMapping(ink, out InkFrameMapping mapping));

        // 89 and 98 steps of 360 EMU, and one more that the frame counts.
        InkBounds bounds = InkBounds.Compute(ink.Traces)!.Value;
        Assert.AreEqual(new InkBounds(new Length(360), new Length(720), new Length(32_040), new Length(35_280)), bounds);
        // The extent of the p14:xfrm of the fixture is 3000 by 4000 EMU.
        Assert.AreEqual(3_000.0 / 32_400.0, mapping.ScaleX, 1e-12);
        Assert.AreEqual(4_000.0 / 35_640.0, mapping.ScaleY, 1e-12);
        (double x, double y) = mapping.ToFrame(bounds.Left, bounds.Top);
        Assert.AreEqual((0.0, 0.0), (x, y));
        (x, y) = mapping.ToFrame(new Length(32_400 + 360), new Length(36_000 + 360));
        Assert.AreEqual(3_000.0, x, 1e-9);
        Assert.AreEqual(4_000.0, y, 1e-9);
    }

    [TestMethod]
    public void TryGetFrameMapping_WithoutATransformOrPoints_IsRefused()
    {
        Reading reading = Read(TreeContent(ContentPart.Replace(Xfrm, string.Empty, StringComparison.Ordinal)));
        var ink = (InkShape)reading[0];

        Assert.IsFalse(InkContentPartMapping.TryGetFrameMapping(ink, out InkFrameMapping mapping));
        Assert.AreEqual(1.0, mapping.ScaleX);
        Assert.ThrowsExactly<ArgumentNullException>(() => InkContentPartMapping.TryGetFrameMapping(null!, out _));
    }
    // ---- AlternateContent fallback (SR-MED-074) ----

    [TestMethod]
    public void Read_InkInAlternateContent_IsAnInkShapeThatKnowsItsFallback()
    {
        Reading reading = Read(TreeContent(AlternateInk));

        var ink = (InkShape)reading[0];
        Assert.IsNotNull(ink.AlternateContent);
        Assert.AreEqual(ShapeKind.Picture, ink.AlternateContent.FallbackKind, "The fallback of an ink content part is a picture.");
        CollectionAssert.AreEqual(new[] { ("p14", P14) }, ink.AlternateContent.RequiredNamespaces.Select(static n => (n.Prefix, n.NamespaceUri)).ToArray());
        Assert.AreEqual(string.Empty, string.Join(",", reading.Codes));
    }

    [TestMethod]
    public void Write_AnUnmodifiedInkBlock_IsWrittenVerbatimWithItsFallback()
    {
        Reading reading = Read(TreeContent(AlternateInk));

        Written written = Write(reading, out CollectingDiagnosticsSink sink);

        XElement block = written.Tree.Elements(XName.Get("AlternateContent", Mc)).Single();
        AssertXml(Element(AlternateInk), block, "The block with its choice and its fallback");
        Assert.AreEqual(0, sink.Count);
        XElement fallback = block.Element(XName.Get("Fallback", Mc))!.Elements().Single();
        Assert.AreEqual(XName.Get("pic", P), fallback.Name);
        Assert.AreEqual("rId3", (string?)fallback.Descendants(XName.Get("blip", A)).Single().Attribute(XName.Get("embed", R)));
    }

    [TestMethod]
    public void Write_ARenamedInkInAlternateContent_KeepsTheFallbackPictureAndReportsPS0905()
    {
        Reading reading = Read(TreeContent(AlternateInk));
        reading[0].Name = "Signature";

        Written written = Write(reading, out CollectingDiagnosticsSink sink);

        XElement block = written.Tree.Elements(XName.Get("AlternateContent", Mc)).Single();
        XElement choice = block.Element(XName.Get("Choice", Mc))!.Elements().Single();
        XElement fallback = block.Element(XName.Get("Fallback", Mc))!.Elements().Single();
        Assert.AreEqual(XName.Get("contentPart", P), choice.Name);
        Assert.AreEqual("rId2", (string?)choice.Attribute(XName.Get("id", R)));
        Assert.AreEqual("Signature", (string?)choice.Descendants(XName.Get("cNvPr", P14)).Single().Attribute("name"));
        Assert.AreEqual(XName.Get("pic", P), fallback.Name, "The fallback is kept (SR-MED-074: no rendering service can produce another).");
        Assert.AreEqual("rId3", (string?)fallback.Descendants(XName.Get("blip", A)).Single().Attribute(XName.Get("embed", R)));
        Assert.AreEqual("Signature", (string?)fallback.Descendants(XName.Get("cNvPr", P)).Single().Attribute("name"), "SR-SHP-072: the same edit in every branch.");
        Assert.AreEqual(0, sink.Diagnostics.Count(static d => d.Code.Value == "PS0905"), string.Join(",", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    // ---- bare content part ----

    [TestMethod]
    public void Write_ABareInkContentPart_WritesTheElementPowerPointWrites()
    {
        Reading reading = Read(TreeContent(ContentPart));

        Written written = Write(reading, out CollectingDiagnosticsSink sink);

        AssertXml(Element(ContentPart), written.Tree.Elements(XName.Get("contentPart", P)).Single(), "The content part");
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Write_InkActions_WriteTheElementWithItsTarget()
    {
        Reading reading = Read(TreeContent(ContentPart), InkMl(ActionsBody));

        Written written = Write(reading, out _);

        AssertXml(Element(ContentPart), written.Tree.Elements(XName.Get("contentPart", P)).Single(), "The content part of ink actions");
    }

    [TestMethod]
    public void Write_ARenamedBareInk_WritesTheNewName()
    {
        Reading reading = Read(TreeContent(ContentPart));
        reading[0].Name = "Drawing";

        Written written = Write(reading, out _);

        XElement part = written.Tree.Elements(XName.Get("contentPart", P)).Single();
        Assert.AreEqual("Drawing", (string?)part.Descendants(XName.Get("cNvPr", P14)).Single().Attribute("name"));
        Assert.AreEqual("4", (string?)part.Descendants(XName.Get("cNvPr", P14)).Single().Attribute("id"));
    }

    // ---- read, edit, write (T15.12.06, FR-MED-187, SR-MED-073) ----

    private static string WriteInk(Shape shape)
    {
        return Encoding.UTF8.GetString(InkMLWriter.Write((InkShape)shape).Span);
    }

    private static InkPoint At(long x, long y)
    {
        return new InkPoint(new Length(x), new Length(y), null, null);
    }

    [TestMethod]
    [Requirement("FR-MED-187")]
    [Requirement("SR-MED-073")]
    public void EndToEnd_UneditedInk_GivesTheBytesThatWereRead()
    {
        string ink = InkMl(RecordedBody);
        Reading reading = Read(TreeContent(ContentPart), ink);
        reading[0].Name = "Renamed";

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(ink), InkMLWriter.Write((InkShape)reading[0]).ToArray());
    }

    [TestMethod]
    [Requirement("FR-MED-187")]
    [Requirement("SR-MED-073")]
    public void EndToEnd_AnEditedTrace_ChangesItsOwnTextOnly()
    {
        string ink = InkMl(RecordedBody.Replace("</inkml:definitions>", "<inkml:brush xml:id=\"br9\"><inkml:brushProperty name=\"color\" value=\"#00B050\"/></inkml:brush></inkml:definitions>", StringComparison.Ordinal));
        Reading reading = Read(TreeContent(ContentPart), ink);
        var shape = (InkShape)reading[0];
        shape.SetBrush(shape.Traces[1], shape.Brushes.Single(static b => b.Id == "br9"));

        const string Before = "<inkml:trace xml:id=\"tr1\" contextRef=\"#ctx0\" brushRef=\"#br0\"";
        Assert.Contains(Before, ink);
        Assert.AreEqual(ink.Replace(Before, Before.Replace("#br0", "#br9", StringComparison.Ordinal), StringComparison.Ordinal), WriteInk(shape));
    }

    [TestMethod]
    [Requirement("FR-MED-187")]
    [Requirement("SR-MED-073")]
    public void EndToEnd_AnEmptyTraceInTheMiddle_DoesNotShiftTheEdits()
    {
        const string Empty = "<inkml:trace xml:id=\"hole\" contextRef=\"#ctx0\" brushRef=\"#br0\"></inkml:trace>";
        const string Last = "<inkml:trace xml:id=\"last\" contextRef=\"#ctx0\" brushRef=\"#br0\">5 6</inkml:trace>";
        string ink = InkMl(Definitions + "<inkml:trace xml:id=\"first\" contextRef=\"#ctx0\" brushRef=\"#br0\">1 2</inkml:trace>" + Empty + Last);
        Reading reading = Read(TreeContent(ContentPart), ink);
        var shape = (InkShape)reading[0];
        Assert.AreEqual("first last", string.Join(' ', shape.Traces.Select(static t => t.Id)));
        Assert.AreEqual(ink, WriteInk(shape), "The part with the empty trace is not an edit.");

        shape.RemoveTrace(shape.Traces[1]);

        Assert.AreEqual(ink.Replace(Last, string.Empty, StringComparison.Ordinal), WriteInk(shape));
    }

    [TestMethod]
    [Requirement("FR-MED-183")]
    [Requirement("FR-MED-187")]
    public void EndToEnd_ACanvasTransform_RoundTrips()
    {
        // x' = 2y + 5, y' = -3x + 7 in himetric: the point (10, 20) is at (45, -23), which is (16,200, -8,280) EMU.
        string ink = InkMl(RecordedBody.Replace(
            "<inkml:timestamp",
            "<inkml:canvasTransform><inkml:mapping type=\"affine\"><inkml:affine>0 2 5, -3 0 7</inkml:affine></inkml:mapping></inkml:canvasTransform><inkml:timestamp",
            StringComparison.Ordinal));
        Reading reading = Read(TreeContent(ContentPart), ink);
        var shape = (InkShape)reading[0];
        Assert.AreEqual(At(16_200, -8_280), shape.Traces[0].Points[0]);

        // The same point again, and (11, 22) at (49, -26).
        InkTrace added = shape.AddTrace([At(16_200, -8_280), At(17_640, -9_360)], shape.Traces[0].Brush);
        string written = WriteInk(shape);
        Assert.Contains("contextRef=\"#ctx0\" brushRef=\"#br0\">10 20, 11 22</inkml:trace></inkml:ink>", written);

        var again = (InkShape)Read(TreeContent(ContentPart), written)[0];
        Assert.AreEqual(4, again.Traces.Count);
        for (int i = 0; i < 4; i++)
        {
            CollectionAssert.AreEqual(shape.Traces[i].Points.ToArray(), again.Traces[i].Points.ToArray(), "trace " + i);
        }

        Assert.AreEqual(added.Brush, again.Traces[3].Brush);
    }

    [TestMethod]
    [Requirement("FR-MED-187")]
    public void EndToEnd_TheFrameFollowsTheInk()
    {
        // The points span 1 to 90 and 2 to 100 himetric, which is 90 whole numbers or 32,400 EMU of width. A point 32,400 EMU to the right of the last one doubles the width, so the
        // frame of 3,000 becomes 6,000 wide and stays at its left edge.
        Reading reading = Read(TreeContent(ContentPart));
        var shape = (InkShape)reading[0];
        _ = shape.AddTrace([At(32_400 + 32_400, 720)], shape.Traces[0].Brush);

        Written written = Write(reading, out _);

        string expected = ContentPart.Replace("cx=\"3000\"", "cx=\"6000\"", StringComparison.Ordinal);
        AssertXml(Element(expected), written.Tree.Elements(XName.Get("contentPart", P)).Single(), "The content part");
        Assert.IsTrue(InkContentPartMapping.TryGetFrameMapping(shape, out InkFrameMapping mapping));
        Assert.AreEqual(3_000.0 / 32_400.0, mapping.ScaleX, 1e-12, "The old strokes keep their scale.");
    }

    [TestMethod]
    [Requirement("FR-MED-187")]
    [Requirement("SR-SHP-072")]
    public void EndToEnd_TheFrameOfInkInAlternateContent_FollowsTheInkInEveryBranch()
    {
        // The edit of the test above: the frame becomes twice as wide. The fallback picture is kept and gets the frame of the ink.
        Reading reading = Read(TreeContent(AlternateInk));
        var shape = (InkShape)reading[0];
        _ = shape.AddTrace([At(32_400 + 32_400, 720)], shape.Traces[0].Brush);

        XElement block = Write(reading, out _).Tree.Elements(XName.Get("AlternateContent", Mc)).Single();

        string expected = AlternateInk.Replace("cx=\"3000\"", "cx=\"6000\"", StringComparison.Ordinal);
        AssertXml(Element(expected), block, "The block");
    }

    [TestMethod]
    [Requirement("IR-MED-003")]
    public void EndToEnd_NewInk_IsWrittenWithItsFrame()
    {
        Reading reading = Read(TreeContent(ContentPart));
        InkBrush brush = ((InkShape)reading[0]).Traces[0].Brush;
        _ = reading.Tree.Shapes.AddInk([new InkTrace(null, brush, [At(100_000, 200_000), At(460_000, 920_000)], null, null)]);

        XElement block = Write(reading, out _).Tree.Elements(XName.Get("AlternateContent", Mc)).Single();
        XElement choice = block.Element(XName.Get("Choice", Mc))!;
        XElement transform = choice.Element(XName.Get("contentPart", P))!.Element(XName.Get("xfrm", P14))!;

        Assert.AreEqual("p14", choice.Attribute("Requires")!.Value);
        Assert.IsTrue(block.Element(XName.Get("Fallback", Mc))!.IsEmpty, "No rendering service can draw a fallback (SR-MED-074).");

        // The points, 360,000 by 720,000 EMU, and one step of 360.
        AssertXml(Element("<p14:xfrm><a:off x=\"100000\" y=\"200000\"/><a:ext cx=\"360360\" cy=\"720360\"/></p14:xfrm>"), transform, "The frame of new ink");
    }

    [TestMethod]
    public void RegisterWriter_Twice_IsRefused()
    {
        Reading reading = Read(TreeContent(ContentPart));
        var seams = new ShapeTreeWriteSeams();
        reading.Mapping.RegisterWriter(seams);

        Assert.IsNotNull(seams.Element);
        Assert.ThrowsExactly<InvalidOperationException>(() => reading.Mapping.RegisterWriter(seams));
    }

    [TestMethod]
    public void Register_Twice_IsRefused()
    {
        Reading reading = Read(TreeContent(ContentPart));
        var seams = new ShapeTreeSeams();
        reading.Mapping.Register(seams);

        Assert.ThrowsExactly<InvalidOperationException>(() => reading.Mapping.Register(seams));
    }
}
