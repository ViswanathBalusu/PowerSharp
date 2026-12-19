// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the alternate-content shape writer (T09.02.08): an unmodified block is written verbatim; a modified one regenerates its selected branch, keeps the other
/// branches with the edits of SR-SHP-072 patched in, calls the fallback generator of the kind, and reports PS0905 once per save for branches kept stale. The expected
/// markup is written out here from ECMA-376 Part 1 (CT_NonVisualDrawingProps, CT_Transform2D) and Part 3 (mc:AlternateContent), not produced by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-071")]
[Requirement("SR-SHP-072")]
[Requirement("SR-SHP-073")]
[Requirement("SR-SHP-074")]
public sealed class AlternateContentWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
    private const string Future = "urn:example:future";
    private const string DecorativeUri = "{C183D7F6-B498-43B3-948B-1728B52AA6E4}";
    private const string ExampleUri = "http://example.com/2026/unknown-graphic";
    private const string PS0905 = "PS0905";
    private const string PS2112 = "PS2112";
    private const string PS0654 = "PS0654";

    private const string Namespaces =
        " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\" xmlns:adec=\"" + Adec + "\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string Xfrm = "<a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm>";

    private const string FutureChoiceStart = "<mc:Choice Requires=\"fut\" xmlns:fut=\"" + Future + "\">";

    // The shape of the selected choice, of an unsupported choice in front of it, and of the fallback: one ID and one name in every branch, as PowerPoint writes them.
    private const string ChosenShape =
        "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Shape\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Xfrm + "</p:spPr></p:sp>";

    private const string FutureShape =
        "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Shape\" descr=\"old\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
        + "<p:spPr><a:prstGeom prst=\"ellipse\"/></p:spPr><p:txBody><fut:glow/></p:txBody></p:sp>";

    private const string FallbackShape =
        "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Shape\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
        + "<p:spPr>" + Xfrm + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:extLst><p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"/></p:extLst></p:sp>";

    // Three branches: an unsupported choice, the selected choice and the fallback.
    private const string ThreeBranches =
        "<mc:AlternateContent>"
        + FutureChoiceStart + FutureShape + "</mc:Choice>"
        + "<mc:Choice Requires=\"a16\">" + ChosenShape + "</mc:Choice>"
        + "<mc:Fallback>" + FallbackShape + "</mc:Fallback>"
        + "</mc:AlternateContent>";

    private const string Tree =
        Header
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Before\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
        + ThreeBranches
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"5\" name=\"After\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";

    // Only the fallback is supported (SR-SHP-073).
    private const string FallbackSelected =
        Header
        + "<mc:AlternateContent>"
        + FutureChoiceStart + FutureShape + "</mc:Choice>"
        + "<mc:Fallback>" + FallbackShape + "</mc:Fallback>"
        + "</mc:AlternateContent>";

    // ---- harness ----

    public enum Readers
    {
        // No reader is registered: every child of a shape element is kept verbatim.
        None,

        // The non-visual reader, the transform reader of frames and readers of p:spPr and p:grpSpPr that read only the transform.
        Full,
    }

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public required ShapeTransformTable Transforms { get; init; }

        public required PptxNodeContentWriter Canonical { get; init; }

        public Shape Alternate => Tree.Descendants().First(static shape => shape.AlternateContent is not null);
    }

    private sealed class Written
    {
        public required string Text { get; init; }

        public required XElement Tree { get; init; }

        public XElement Block => Tree.Descendants(XName.Get("AlternateContent", Mc)).First();

        public XElement[] Branches => [.. Block.Elements()];
    }

    private sealed class Generator(Func<ShapeWriteServices, Shape, bool> write) : IFallbackGenerator
    {
        public List<Shape> Calls { get; } = [];

        public bool WriteFallback(ShapeWriteServices services, Shape shape)
        {
            Calls.Add(shape);
            return write(services, shape);
        }
    }

    private static OperationScope NewScope(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    // The canonical serialization of the page mappers plus isPhoto: an edit of isPhoto then changes the content hash of a block, which is an edit beyond SR-SHP-072.
    private static void PhotoCanonical(XmlWriter writer, ModelNode node)
    {
        CommonSlideDataMapper.DefaultCanonical(writer, node);
        if (node is Shape shape)
        {
            writer.WriteElementString("photo", shape.IsPhoto ? "1" : "0");
        }
    }

    private static Reading Read(string treeContent, Readers readers = Readers.Full, PptxNodeContentWriter? canonical = null)
    {
        canonical ??= CommonSlideDataMapper.DefaultCanonical;
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        OperationScope scope = NewScope(out _);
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
        NonVisualPropertiesReader? nonVisual = null;
        if (readers == Readers.Full)
        {
            nonVisual = new NonVisualPropertiesReader();
            nonVisual.Register(seams);
            _ = seams
                .RegisterChild(ShapeElementKind.GraphicFrame, "xfrm", transforms.CreateGraphicFrameReader())
                .RegisterChild(ShapeElementKind.Sp, "spPr", TransformOnlyReader(transforms))
                .RegisterChild(ShapeElementKind.GrpSp, "grpSpPr", TransformOnlyReader(transforms));
        }

        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(canonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        return new Reading
        {
            Tree = tree,
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms },
            Transforms = transforms,
            Canonical = canonical,
        };
    }

    // A reader of p:spPr and p:grpSpPr: it reads the transform into the table and drops the rest of the element.
    private static ShapeChildReader TransformOnlyReader(ShapeTransformTable table)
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
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "xfrm" && reader.NamespaceURI == A)
                {
                    if (shape is GroupShape group)
                    {
                        table.SetRead(group, TransformReader.ReadGroupTransform(services.Context, reader, services.Recorder));
                    }
                    else
                    {
                        table.SetRead(shape, TransformReader.ReadTransform(services.Context, reader, services.Recorder));
                    }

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

    private static Written Write(Reading reading, ShapeTreeWriteSeams? seams = null, OperationScope? scope = null)
    {
        scope ??= NewScope(out _);
        var shapeTreeWriter = new ShapeTreeWriter(seams, reading.State);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, reading.Layout.MceContext, SlidePart);
            AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(reading.Canonical, scope, SlidePart);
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

    private static int Count(CollectingDiagnosticsSink sink, string code)
    {
        return sink.Diagnostics.Count(diagnostic => diagnostic.Code.Value == code);
    }

    // The content of a written tree as markup, to read it again.
    private static string Content(XElement tree)
    {
        return string.Concat(tree.Nodes().Select(static node => node.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
    }

    private static XElement Element(string xml)
    {
        return XElement.Parse("<root" + Namespaces + " xmlns:fut=\"" + Future + "\">" + xml + "</root>").Elements().Single();
    }

    // Compares markup with namespace declarations left out and attributes in name order: neither carries meaning in XML.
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

    private static XElement CommonProperties(XElement branch)
    {
        return branch.Descendants(XName.Get("cNvPr", P)).First();
    }

    private static void AssertBranches(Written written, params string[] expected)
    {
        string[] actual = [.. written.Branches.Select(static branch => branch.Name.LocalName + ((string?)branch.Attribute("Requires") is { } requires ? "(" + requires + ")" : string.Empty))];
        CollectionAssert.AreEqual(expected, actual, "The branches of the block: " + written.Text);
    }

    // ---- unmodified ----

    [TestMethod]
    [DataRow(Readers.None)]
    [DataRow(Readers.Full)]
    public void Write_AnUnmodifiedBlockIsWrittenVerbatim(Readers readers)
    {
        Reading reading = Read(Tree, readers);
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, scope: scope);

        string block = reading.Alternate.AlternateContent!.Block.Text!;
        StringAssert.Contains(written.Text, block, "SR-SHP-071: the block is written byte for byte as recorded.");
        Assert.AreEqual(1, written.Tree.Descendants(XName.Get("AlternateContent", Mc)).Count());
        Assert.AreEqual(0, sink.Count, "Nothing is reported for an unmodified block: " + string.Join(", ", sink.Diagnostics.Select(static d => d.Code.Value)));
    }

    [TestMethod]
    public void Write_AShapeWhoseNonVisualPropertiesAreKeptVerbatimIsNotPatched()
    {
        // Without the non-visual reader the model does not hold the name; the empty name of the model is not an edit.
        Reading reading = Read(Tree, Readers.None);

        Written written = Write(reading);

        StringAssert.Contains(written.Text, reading.Alternate.AlternateContent!.Block.Text!);
    }

    // ---- SR-SHP-072: edits patched into every branch ----

    [TestMethod]
    public void Write_ARenameIsPatchedIntoEveryBranchAndNoBranchIsDropped()
    {
        Reading reading = Read(Tree);
        Shape shape = reading.Alternate;
        shape.Name = "Renamed";
        shape.Id = 9;
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, scope: scope);

        AssertBranches(written, "Choice(fut)", "Choice(a16)", "Fallback");
        foreach (XElement branch in written.Branches)
        {
            XElement cNvPr = CommonProperties(branch);
            Assert.AreEqual("Renamed", (string?)cNvPr.Attribute("name"), branch.Name.LocalName);
            Assert.AreEqual("9", (string?)cNvPr.Attribute("id"), branch.Name.LocalName);
        }

        // The kept branches keep everything else as read.
        AssertXml(Element(FutureShape.Replace("id=\"3\" name=\"Shape\"", "id=\"9\" name=\"Renamed\"", StringComparison.Ordinal)), written.Branches[0].Elements().Single(), "The unsupported choice");
        AssertXml(Element(FallbackShape.Replace("id=\"3\" name=\"Shape\"", "id=\"9\" name=\"Renamed\"", StringComparison.Ordinal)), written.Branches[2].Elements().Single(), "The fallback");
        Assert.AreEqual(0, Count(sink, PS0905), "SR-SHP-072: patched branches are not stale.");
        Assert.AreEqual(0, Count(sink, PS2112), "The fallback is no longer dropped.");
        Assert.AreEqual(0, Count(sink, PS0654), "No branch is dropped.");

        Reading again = Read(Content(written.Tree));
        Assert.AreEqual("Before|Renamed|After", string.Join('|', again.Tree.Shapes.Select(static s => s.Name)));
        Assert.AreEqual(9u, again.Alternate.Id);
        Assert.IsNotNull(again.Alternate.AlternateContent);
        Assert.IsFalse(again.Alternate.AlternateContent!.IsFallbackSelected);
    }

    [TestMethod]
    public void Write_AltTextTitleHiddenAndDecorativeArePatchedIntoEveryBranch()
    {
        Reading reading = Read(Tree);
        Shape shape = reading.Alternate;
        shape.AltText = "A cat";
        shape.AltTextTitle = "Cat";
        shape.IsHidden = true;
        shape.IsDecorative = true;

        Written written = Write(reading);

        const string Expected =
            "<p:cNvPr id=\"3\" name=\"Shape\" descr=\"A cat\" hidden=\"1\" title=\"Cat\"><a:extLst>"
            + "<a:ext uri=\"" + DecorativeUri + "\"><adec:decorative val=\"1\"/></a:ext></a:extLst></p:cNvPr>";
        foreach (XElement branch in written.Branches)
        {
            AssertXml(Element(Expected), CommonProperties(branch), branch.Name.LocalName + " " + (string?)branch.Attribute("Requires"));
        }

        Reading again = Read(Content(written.Tree));
        Assert.AreEqual("A cat", again.Alternate.AltText);
        Assert.IsTrue(again.Alternate.IsDecorative);
    }

    [TestMethod]
    public void Write_ClearedPropertiesAreRemovedFromEveryBranch()
    {
        const string Declared =
            "<p:cNvPr id=\"3\" name=\"Shape\" descr=\"d\" hidden=\"1\" title=\"t\"><a:extLst>"
            + "<a:ext uri=\"" + DecorativeUri + "\"><adec:decorative val=\"1\"/></a:ext></a:extLst></p:cNvPr>";
        string content = Header
            + "<mc:AlternateContent><mc:Choice Requires=\"a16\">"
            + ChosenShape.Replace("<p:cNvPr id=\"3\" name=\"Shape\"/>", Declared, StringComparison.Ordinal)
            + "</mc:Choice><mc:Fallback>"
            + FallbackShape.Replace("<p:cNvPr id=\"3\" name=\"Shape\"/>", Declared, StringComparison.Ordinal)
            + "</mc:Fallback></mc:AlternateContent>";
        Reading reading = Read(content);
        Shape shape = reading.Alternate;
        shape.AltText = null;
        shape.AltTextTitle = null;
        shape.IsHidden = false;
        shape.IsDecorative = false;

        Written written = Write(reading);

        // A declared hidden stays declared as 0 (FR-SHP-008); the decorative declaration goes with its value (spec 09 section 3.4) and the empty list with it.
        AssertXml(Element("<p:cNvPr id=\"3\" name=\"Shape\" hidden=\"0\"/>"), CommonProperties(written.Branches[1]), "The fallback");
        AssertXml(Element("<p:cNvPr id=\"3\" name=\"Shape\" hidden=\"0\"/>"), CommonProperties(written.Branches[0]), "The regenerated choice");
    }

    [TestMethod]
    public void Write_ATransformEditIsPatchedIntoEveryBranch()
    {
        Reading reading = Read(Tree);
        Shape shape = reading.Alternate;
        reading.Transforms.Set(
            shape,
            new DeclaredTransform(new Point2D(new Length(100), new Length(200)), new Size2D(new Length(300), new Length(400)), Angle.FromDegrees(90), true, null));

        Written written = Write(reading);

        const string NewXfrm = "<a:xfrm rot=\"5400000\" flipH=\"1\"><a:off x=\"100\" y=\"200\"/><a:ext cx=\"300\" cy=\"400\"/></a:xfrm>";
        AssertXml(
            Element("<p:spPr>" + NewXfrm + "<a:prstGeom prst=\"ellipse\"/></p:spPr>"),
            written.Branches[0].Descendants(XName.Get("spPr", P)).Single(),
            "A branch without a transform gets one, first in p:spPr");
        AssertXml(Element("<p:spPr>" + NewXfrm + "</p:spPr>"), written.Branches[1].Descendants(XName.Get("spPr", P)).Single(), "The regenerated choice");
        AssertXml(
            Element("<p:spPr>" + NewXfrm + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"),
            written.Branches[2].Descendants(XName.Get("spPr", P)).Single(),
            "The fallback keeps its geometry");
        AssertXml(
            Element("<p:extLst><p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"/></p:extLst>"),
            written.Branches[2].Elements().Single().Element(XName.Get("extLst", P))!,
            "SR-SHP-074: the shape-level extensions of a kept branch stay in order");
    }

    [TestMethod]
    public void Write_AFrameTransformIsPatchedIntoAPictureFallbackWithoutAddingARotation()
    {
        string content = Header
            + "<mc:AlternateContent><mc:Choice Requires=\"a16\">"
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"Frame\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + ExampleUri + "\"><x:thing xmlns:x=\"urn:x\"/></a:graphicData></a:graphic></p:graphicFrame>"
            + "</mc:Choice><mc:Fallback>"
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"Frame\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/>"
            + "<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm><a:prstGeom prst=\"rect\"/></p:spPr></p:pic>"
            + "</mc:Fallback></mc:AlternateContent>";
        Reading reading = Read(content);
        Shape frame = reading.Alternate;
        Assert.IsInstanceOfType<UnknownGraphicFrame>(frame);
        reading.Transforms.Set(
            frame,
            new DeclaredTransform(new Point2D(new Length(5), new Length(6)), new Size2D(new Length(7), new Length(8)), Angle.FromDegrees(90), null, null));

        Written written = Write(reading);

        // SR-SHP-080: an unknown frame does not render rotation, so neither branch gets one it did not have.
        AssertXml(
            Element("<p:xfrm><a:off x=\"5\" y=\"6\"/><a:ext cx=\"7\" cy=\"8\"/></p:xfrm>"),
            written.Branches[0].Elements().Single().Element(XName.Get("xfrm", P))!,
            "The regenerated frame");
        AssertXml(
            Element("<p:spPr><a:xfrm><a:off x=\"5\" y=\"6\"/><a:ext cx=\"7\" cy=\"8\"/></a:xfrm><a:prstGeom prst=\"rect\"/></p:spPr>"),
            written.Branches[1].Descendants(XName.Get("spPr", P)).Single(),
            "The picture fallback");
    }

    [TestMethod]
    public void Write_AGroupTransformIsPatchedWithItsChildSpace()
    {
        const string Group =
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"1\" y=\"2\"/><a:chExt cx=\"3\" cy=\"4\"/></a:xfrm></p:grpSpPr>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"In\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:grpSp>";
        Reading reading = Read(Header + "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + Group + "</mc:Choice><mc:Fallback>" + Group + "</mc:Fallback></mc:AlternateContent>");
        var group = (GroupShape)reading.Alternate;
        reading.Transforms.SetGroup(
            group,
            new DeclaredGroupTransform(new Point2D(new Length(10), new Length(20)), new Size2D(new Length(30), new Length(40)), null, null, null, null, null));

        Written written = Write(reading);

        AssertXml(
            Element("<a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"30\" cy=\"40\"/></a:xfrm>"),
            written.Branches[1].Elements().Single().Element(XName.Get("grpSpPr", P))!.Element(XName.Get("xfrm", A))!,
            "The fallback group: the child space that a group without one has, as the writer writes it");
        Assert.AreEqual(2, written.Branches[1].Descendants(XName.Get("sp", P)).Count() + written.Branches[1].Descendants(XName.Get("grpSp", P)).Count());
    }

    // ---- SR-SHP-073: only the fallback is supported ----

    [TestMethod]
    public void Write_WhenTheFallbackIsSelectedAnEditKeepsTheUnsupportedChoicePatched()
    {
        Reading reading = Read(FallbackSelected);
        Assert.IsTrue(reading.Alternate.AlternateContent!.IsFallbackSelected);
        reading.Alternate.Name = "Renamed";
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, scope: scope);

        AssertBranches(written, "Choice(fut)", "Fallback");
        AssertXml(
            Element(FutureShape.Replace("name=\"Shape\"", "name=\"Renamed\"", StringComparison.Ordinal)),
            written.Branches[0].Elements().Single(),
            "The unsupported choice is kept, patched");
        Assert.AreEqual("Renamed", (string?)CommonProperties(written.Branches[1]).Attribute("name"), "The fallback is regenerated from the model.");
        Assert.AreEqual(0, Count(sink, PS0905));
        Assert.AreEqual(0, Count(sink, PS0654), "The choices are not dropped.");
        Assert.AreEqual("Renamed", Read(Content(written.Tree)).Alternate.Name);
    }

    [TestMethod]
    public void Write_WhenTheFallbackIsSelectedOtherEditsKeepTheChoiceAndReportPS0905()
    {
        Reading reading = Read(FallbackSelected, canonical: PhotoCanonical);
        reading.Alternate.IsPhoto = true;
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, scope: scope);

        AssertBranches(written, "Choice(fut)", "Fallback");
        AssertXml(Element(FutureShape), written.Branches[0].Elements().Single(), "The unsupported choice is kept as read");
        Assert.AreEqual("1", (string?)written.Branches[1].Descendants(XName.Get("nvPr", P)).First().Attribute("isPhoto"), "The fallback is regenerated.");
        Assert.AreEqual(1, Count(sink, PS0905));
    }

    // ---- SR-SHP-071: other edits, the fallback generator and PS0905 ----

    [TestMethod]
    public void Write_OtherEditsWithoutAGeneratorKeepTheStaleBranchesAndReportPS0905()
    {
        Reading reading = Read(Tree, canonical: PhotoCanonical);
        reading.Alternate.IsPhoto = true;
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, scope: scope);

        AssertBranches(written, "Choice(fut)", "Choice(a16)", "Fallback");
        Assert.AreEqual("1", (string?)written.Branches[1].Descendants(XName.Get("nvPr", P)).First().Attribute("isPhoto"), "The selected choice is regenerated.");
        AssertXml(Element(FutureShape), written.Branches[0].Elements().Single(), "The other choice is kept");
        AssertXml(Element(FallbackShape), written.Branches[2].Elements().Single(), "The fallback is kept");
        Assert.AreEqual(1, Count(sink, PS0905));
        Assert.AreEqual(0, Count(sink, PS2112));
    }

    [TestMethod]
    public void Write_TheGeneratorOfTheKindWritesTheFallback()
    {
        Reading reading = Read(
            Header + "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + ChosenShape + "</mc:Choice><mc:Fallback>" + FallbackShape + "</mc:Fallback></mc:AlternateContent>",
            canonical: PhotoCanonical);
        Shape shape = reading.Alternate;
        shape.IsPhoto = true;
        var generator = new Generator((services, modeled) =>
        {
            services.Writer.StartElement("p", "sp");
            services.Writer.StartElement("p", "nvSpPr");
            services.Writer.StartElement("p", "cNvPr");
            services.Writer.WriteInt64("id", modeled.Id);
            services.Writer.WriteAttribute("name", "Generated");
            services.Writer.EndElement();
            services.Writer.StartElement("p", "cNvSpPr");
            services.Writer.EndElement();
            services.Writer.StartElement("p", "nvPr");
            services.Writer.EndElement();
            services.Writer.EndElement();
            services.Writer.StartElement("p", "spPr");
            services.Writer.EndElement();
            services.Writer.EndElement();
            return true;
        });
        var seams = new ShapeTreeWriteSeams();
        _ = seams.FallbackGenerators.Register(ShapeKind.AutoShape, generator);
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, seams, scope);

        Assert.AreEqual(1, generator.Calls.Count, "The generator is called once for the block.");
        Assert.AreSame(shape, generator.Calls[0]);
        AssertBranches(written, "Choice(a16)", "Fallback");
        AssertXml(
            Element("<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Generated\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"),
            written.Branches[1].Elements().Single(),
            "The generated fallback");
        Assert.AreEqual(0, Count(sink, PS0905), "A generated fallback is not stale.");
    }

    [TestMethod]
    public void Write_AGeneratorThatDeclinesKeepsTheOldFallback()
    {
        Reading reading = Read(Tree, canonical: PhotoCanonical);
        reading.Alternate.IsPhoto = true;
        var generator = new Generator(static (_, _) => false);
        var seams = new ShapeTreeWriteSeams();
        _ = seams.FallbackGenerators.Register(ShapeKind.AutoShape, generator);
        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        Written written = Write(reading, seams, scope);

        Assert.AreEqual(1, generator.Calls.Count);
        AssertXml(Element(FallbackShape), written.Branches[2].Elements().Single(), "The old fallback");
        Assert.AreEqual(1, Count(sink, PS0905));
    }

    [TestMethod]
    public void Write_AGeneratorIsNotCalledForAnUnmodifiedBlockOrForAnotherKind()
    {
        Reading reading = Read(Tree, canonical: PhotoCanonical);
        var generator = new Generator(static (_, _) => true);
        var seams = new ShapeTreeWriteSeams();
        _ = seams.FallbackGenerators.Register(ShapeKind.Picture, generator);

        _ = Write(reading, seams);
        reading.Alternate.IsPhoto = true;
        Written written = Write(reading, seams);

        Assert.AreEqual(0, generator.Calls.Count);
        AssertXml(Element(FallbackShape), written.Branches[2].Elements().Single(), "The fallback of an auto shape is kept");
    }

    [TestMethod]
    public void Write_PS0905IsReportedOncePerSave()
    {
        string content = Tree + ThreeBranches.Replace("id=\"3\"", "id=\"7\"", StringComparison.Ordinal);
        Reading reading = Read(content, canonical: PhotoCanonical);
        Shape[] alternates = [.. reading.Tree.Shapes.Where(static shape => shape.AlternateContent is not null)];
        Assert.AreEqual(2, alternates.Length);
        foreach (Shape shape in alternates)
        {
            shape.IsPhoto = true;
        }

        CollectingDiagnosticsSink sink;
        OperationScope scope = NewScope(out sink);

        _ = Write(reading, scope: scope);
        _ = Write(reading, scope: scope);

        Assert.AreEqual(1, Count(sink, PS0905), "Two stale blocks in two writes of one save give one diagnostic.");
    }

    [TestMethod]
    public void Write_ADeletedShapeDropsItsBlock()
    {
        Reading reading = Read(Tree);
        Shape shape = reading.Alternate;
        _ = reading.Tree.Shapes.Remove(shape);

        Written written = Write(reading);

        Assert.AreEqual(0, written.Tree.Descendants(XName.Get("AlternateContent", Mc)).Count(), "Spec 21 section 6.3 step 7, as before.");
    }

    // ---- the generator table ----

    [TestMethod]
    public void FallbackGenerators_AKindTakesOneGenerator()
    {
        var table = new FallbackGeneratorTable();
        var generator = new Generator(static (_, _) => true);
        _ = table.Register(ShapeKind.Model3D, generator);

        Assert.IsTrue(table.TryGet(ShapeKind.Model3D, out IFallbackGenerator? found));
        Assert.AreSame(generator, found);
        Assert.IsFalse(table.TryGet(ShapeKind.Picture, out _));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => table.Register(ShapeKind.Model3D, generator));
        _ = Assert.ThrowsExactly<ArgumentException>(() => table.Register((ShapeKind)(-7), generator));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => table.Register(ShapeKind.Picture, null!));
    }
}
