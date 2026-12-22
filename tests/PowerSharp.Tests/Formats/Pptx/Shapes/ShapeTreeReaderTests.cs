// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the dispatch of <c>p:spTree</c> to the model classes (T09.02.03, SR-SHP-001, SR-SHP-002, FR-SHP-002): every element kind plus an unknown element
/// in a hand-written part, the registered readers and graphic-data handlers, the anchors of what is preserved, alternate content, the root properties and the
/// limits. The expected classes, order, anchors and texts are written out here from the specification, not taken from the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-001")]
[Requirement("SR-SHP-002")]
[Requirement("FR-SHP-002")]
public sealed class ShapeTreeReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    private const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";
    private const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ExampleUri = "http://example.com/2026/unknown-graphic";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"7\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string TableFrame =
        "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"9\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData></a:graphic></p:graphicFrame>";

    private const string ChartFrame =
        "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"12\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"5\" y=\"6\"/><a:ext cx=\"7\" cy=\"8\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"" + ChartUri + "\"/></a:graphic></p:graphicFrame>";

    private const string ExampleGraphicData = "<a:graphicData uri=\"" + ExampleUri + "\"><x:thing xmlns:x=\"urn:x\" k=\"v\"/></a:graphicData>";

    private const string ExampleFrame =
        "<p:graphicFrame bwMode=\"gray\" foo=\"bar\"><p:nvGraphicFramePr><p:cNvPr id=\"13\" name=\"Example\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>"
        + "<a:graphic>" + ExampleGraphicData + "</a:graphic>"
        + "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:keep xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:graphicFrame>";

    private const string Hologram = "<f:hologram xmlns:f=\"urn:future\" depth=\"3\"/>";

    // ---- harness ----

    private sealed class Run
    {
        public required ShapeTree Tree { get; init; }

        public required ShapeTreeReadResult Result { get; init; }

        public required AlternateContentLayout? Layout { get; init; }
    }

    private static Run Read(string treeContent, ShapeTreeSeams? seams = null, ResourceLimits? limits = null, bool withPreserver = false, CollectingDiagnosticsSink? sink = null)
    {
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\">"
            + "<p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        AlternateContentPreserver? preserver = withPreserver ? new AlternateContentPreserver(recorder, reader) : null;
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var shapeReader = new ShapeTreeReader(context, reader, recorder, preserver, seams);
        ShapeTreeReadResult result = shapeReader.Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout? layout = null;
        if (preserver is not null)
        {
            layout = preserver.Complete(static (writer, node) => writer.WriteElementString("p", "sp", P, string.Empty));
        }
        else
        {
            recorder.Complete();
        }

        return new Run { Tree = tree, Result = result, Layout = layout };
    }

    private static string[] TypeNames(IEnumerable<Shape> shapes)
    {
        return [.. shapes.Select(shape => shape.GetType().Name)];
    }

    // Payload text is the element as the writer of the recorder serialized it: the same element and attributes, with the declarations it needs.
    // Compares the markup and ignores namespace declarations and the spacing of empty elements.
    private static void AssertXml(string expected, string? actual, string? message = null)
    {
        XElement expectedElement = Parse(expected);
        XElement actualElement = Parse(actual ?? string.Empty);
        Strip(expectedElement);
        Strip(actualElement);
        Assert.IsTrue(XNode.DeepEquals(expectedElement, actualElement), (message ?? "Markup differs") + ": expected " + expectedElement + " but was " + actualElement);
    }

    private static XElement Parse(string xml)
    {
        string root = "<root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\">" + xml + "</root>";
        return XElement.Parse(root).Elements().Single();
    }

    private static void Strip(XElement element)
    {
        foreach (XElement node in element.DescendantsAndSelf())
        {
            node.Attributes().Where(attribute => attribute.IsNamespaceDeclaration).Remove();
        }
    }

    private static Shape At(ShapeCollection shapes, int index)
    {
        return shapes[index];
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // Registers readers of the non-visual properties of every kind that read p:cNvPr into Id and Name, as T09.02.04 will.
    private static ShapeTreeSeams NonVisualSeams(GraphicDataUriTable? graphicData = null)
    {
        ShapeChildReader read = (services, reader, shape) =>
        {
            while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "cNvPr"))
            {
            }

            shape.Id = uint.Parse(reader.GetAttribute("id")!, System.Globalization.CultureInfo.InvariantCulture);
            shape.Name = reader.GetAttribute("name")!;
            return true;
        };
        return new ShapeTreeSeams(graphicData)
            .RegisterChild(ShapeElementKind.Sp, "nvSpPr", read)
            .RegisterChild(ShapeElementKind.CxnSp, "nvCxnSpPr", read)
            .RegisterChild(ShapeElementKind.GrpSp, "nvGrpSpPr", read)
            .RegisterChild(ShapeElementKind.GraphicFrame, "nvGraphicFramePr", read);
    }

    // ---- dispatch ----

    [TestMethod]
    public void Read_CreatesTheClassOfEveryElementKindInDocumentOrder()
    {
        string content = Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Inner\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"5\" name=\"Line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>"
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"6\" name=\"Nested\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"8\" name=\"Deep\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:grpSp>"
            + "</p:grpSp>"
            + TableFrame
            + ChartFrame
            + ExampleFrame
            + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"14\" name=\"Top line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>"
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"10\" name=\"Pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>"
            + "<p:contentPart r:id=\"rId9\"/>"
            + "<p14:contentPart xmlns:p14=\"" + P14 + "\" r:id=\"rId10\"/>"
            + Hologram
            + "<p:extLst><p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:tree xmlns:x=\"urn:x\"/></p:ext></p:extLst>";

        Run run = Read(content);

        AssertSequence(
            TypeNames(run.Tree.Shapes),
            "AutoShape", "GroupShape", "UnknownGraphicFrame", "UnknownGraphicFrame", "UnknownGraphicFrame", "Connector",
            "UnknownShape", "UnknownShape", "UnknownShape", "UnknownShape");
        var group = (GroupShape)At(run.Tree.Shapes, 1);
        AssertSequence(TypeNames(group.Shapes), "AutoShape", "Connector", "GroupShape");
        var nested = (GroupShape)At(group.Shapes, 2);
        AssertSequence(TypeNames(nested.Shapes), "AutoShape");
        Assert.AreEqual(14, run.Result.ShapeCount, "10 top-level shapes, the 3 in the group and the 1 in the nested group.");
        Assert.AreSame(run.Tree, group.Parent, "Shapes are owned by the tree.");
        Assert.AreSame(group, nested.Parent);
    }

    [TestMethod]
    public void Read_FramesAreFoundByUriAndUnregisteredKindsAreKeptVerbatim()
    {
        Run run = Read(Header + TableFrame + ChartFrame + ExampleFrame);

        var table = (UnknownGraphicFrame)At(run.Tree.Shapes, 0);
        var chart = (UnknownGraphicFrame)At(run.Tree.Shapes, 1);
        var example = (UnknownGraphicFrame)At(run.Tree.Shapes, 2);

        Assert.AreEqual(TableUri, table.GraphicDataUri);
        AssertXml("<a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData>", table.GraphicData.Text);
        Assert.AreEqual(ChartUri, chart.GraphicDataUri);
        AssertXml("<a:graphicData uri=\"" + ChartUri + "\"/>", chart.GraphicData.Text);
        Assert.AreEqual(ExampleUri, example.GraphicDataUri);
        AssertXml(ExampleGraphicData, example.GraphicData.Text, "SR-SHP-009: the graphic data is kept as read");
        Assert.AreEqual("graphicData", example.GraphicData.LocalName);
        Assert.AreEqual(A, example.GraphicData.NamespaceUri);
    }

    [TestMethod]
    public void Read_KeepsTheChildrenOfAFrameThatNoReaderTookAtTheirAnchors()
    {
        Run run = Read(Header + ExampleFrame);

        var frame = (UnknownGraphicFrame)At(run.Tree.Shapes, 0);

        // nvGraphicFramePr (child 0) and xfrm (child 1) have no reader: both are in front of the first known child, a:graphic.
        PreservedPayload[] kept = [.. frame.Preserved.Where(payload => payload.Kind == PreservedKind.Element)];
        AssertSequence(kept.Select(payload => payload.LocalName).ToArray(), "nvGraphicFramePr", "xfrm");
        Assert.IsTrue(kept.All(payload => payload.Anchor == PreservedAnchor.BeforeChild(0)));
        AssertXml("<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>", kept[1].Text);
        PreservedPayload extension = frame.Preserved.Single(payload => payload.Kind == PreservedKind.Extension);
        Assert.AreEqual("{11111111-2222-3333-4444-555555555555}", extension.ExtensionUri);
        Assert.AreEqual(PreservedAnchor.ExtensionList, extension.Anchor);
        Assert.IsTrue(run.Result.ExtensionLists.ContainsKey(frame), "The order of the extension list is returned for the writer.");
        Assert.AreEqual("gray", frame.BlackWhiteModeToken, "bwMode of a graphic frame is the black-and-white mode (SR-SHP-006).");
        PreservedPayload attribute = frame.Preserved.Single(payload => payload.Kind == PreservedKind.Attribute);
        Assert.AreEqual("foo", attribute.LocalName);
        Assert.AreEqual("bar", attribute.Text);
        Assert.AreEqual(PreservedAnchor.Attributes, attribute.Anchor);
    }

    [TestMethod]
    public void Read_UnknownElementsKeepTheirZPositionAndTheirText()
    {
        Run run = Read(
            Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"First\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + Hologram
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Last\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>");

        AssertSequence(TypeNames(run.Tree.Shapes), "AutoShape", "UnknownShape", "AutoShape");
        var unknown = (UnknownShape)At(run.Tree.Shapes, 1);
        Assert.AreEqual("urn:future", unknown.Element.NamespaceUri);
        Assert.AreEqual("hologram", unknown.Element.LocalName);
        AssertXml(Hologram, unknown.Element.Text);
        Assert.AreEqual(0, run.Tree.Preserved.Count(payload => payload.Kind == PreservedKind.Element), "An unknown element is a shape, not a payload of the tree.");
    }

    [TestMethod]
    public void Read_AnUnresolvedPictureAndContentPartAreKeptAsUnknownShapes()
    {
        Run run = Read(
            Header
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"10\" name=\"Pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>"
            + "<p:contentPart r:id=\"rId9\"/>");

        var picture = (UnknownShape)At(run.Tree.Shapes, 0);
        var part = (UnknownShape)At(run.Tree.Shapes, 1);

        Assert.AreEqual("pic", picture.Element.LocalName);
        Assert.AreEqual(P, picture.Element.NamespaceUri);
        AssertXml("<p:contentPart r:id=\"rId9\"/>", part.Element.Text);
    }

    // ---- registered readers ----

    [TestMethod]
    public void Read_CallsTheRegisteredReadersOfTheChildrenAndAnchorsWhatIsLeftBehindThem()
    {
        var seen = new List<string>();
        ShapeTreeSeams seams = new ShapeTreeSeams()
            .RegisterChild(ShapeElementKind.Sp, "spPr", (services, reader, shape) =>
            {
                seen.Add(reader.LocalName + ":" + shape.GetType().Name);
                return true;
            });

        Run run = Read(
            Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm/></p:spPr><p:style/><p:txBody/></p:sp>",
            seams);

        var shape = (AutoShape)At(run.Tree.Shapes, 0);
        AssertSequence(seen, "spPr:AutoShape");
        PreservedPayload[] kept = [.. shape.Preserved];
        AssertSequence(kept.Select(payload => payload.LocalName).ToArray(), "nvSpPr", "style", "txBody");
        AssertSequence(
            kept.Select(payload => payload.Anchor),
            PreservedAnchor.BeforeChild(0), PreservedAnchor.BeforeChild(1), PreservedAnchor.BeforeChild(1));
    }

    [TestMethod]
    public void Read_TheNonVisualReadersFillTheShapesAndTheTreeKeepsTheFileIds()
    {
        Run run = Read(
            Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"4\" name=\"C\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp></p:grpSp>"
            + TableFrame,
            NonVisualSeams());

        var group = (GroupShape)At(run.Tree.Shapes, 1);
        var table = (UnknownGraphicFrame)At(run.Tree.Shapes, 2);

        Assert.AreEqual(2u, At(run.Tree.Shapes, 0).Id);
        Assert.AreEqual("A", At(run.Tree.Shapes, 0).Name);
        Assert.AreEqual(3u, group.Id);
        Assert.AreEqual("G", group.Name);
        Assert.AreEqual(4u, At(group.Shapes, 0).Id);
        Assert.AreEqual("C", At(group.Shapes, 0).Name);
        Assert.AreEqual(9u, table.Id, "The non-visual properties of a frame are read into the frame before its content is known.");
        Assert.AreEqual("Table", table.Name);
        Assert.AreEqual(0, table.Preserved.Count(payload => payload.LocalName == "nvGraphicFramePr"), "A child that a reader took is not preserved.");
        Assert.AreEqual(0, group.Preserved.Count(payload => payload.LocalName == "nvGrpSpPr"));
        Assert.AreSame(run.Tree.FindById(4), At(group.Shapes, 0));
    }

    [TestMethod]
    public void Read_ADrawingHandlerReceivesTheStagingFrameAndTheReaderOnGraphicData()
    {
        var calls = new List<string>();
        UnknownGraphicFrame? received = null;
        GraphicDataUriTable table = new GraphicDataUriTable().Register(GraphicDataKind.Chart, (services, reader, staging, uri) =>
        {
            calls.Add(reader.NodeType + ":" + reader.LocalName + ":" + uri + ":" + staging.Name + ":" + staging.Id);
            received = staging;
            staging.SetContent(uri, PreservedPayload.CreateXml(
                PreservedFormat.Ooxml,
                PreservedKind.Element,
                PreservedAnchor.BeforeChild(0),
                A,
                "graphicData",
                "<a:graphicData uri=\"" + uri + "\"/>",
                prefix: "a",
                namespaces: [new PreservedNamespace("a", A)]));
            return staging;
        });
        Run run = Read(Header + ChartFrame + TableFrame, NonVisualSeams(table));

        AssertSequence(calls, "Element:graphicData:" + ChartUri + ":Chart:12");
        Assert.AreSame(received, At(run.Tree.Shapes, 0), "The handler returned the staging frame and the tree holds it.");
        Assert.AreEqual(12u, At(run.Tree.Shapes, 0).Id);
        Assert.AreEqual(TableUri, ((GraphicFrame)At(run.Tree.Shapes, 1)).GraphicDataUri, "A kind without a handler stays an unknown frame.");
    }

    [TestMethod]
    public void Read_ADecliningHandlerLeavesTheElementToPreservation()
    {
        GraphicDataUriTable table = new GraphicDataUriTable().Register(GraphicDataKind.Table, (services, reader, staging, uri) => null);

        Run run = Read(Header + TableFrame, new ShapeTreeSeams(table));

        var frame = (UnknownGraphicFrame)At(run.Tree.Shapes, 0);
        AssertXml("<a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData>", frame.GraphicData.Text);
    }

    [TestMethod]
    public void Read_PictureFactoryAndContentPartReadersAreCalledForTheirElements()
    {
        var seams = new ShapeTreeSeams
        {
            PictureFactory = (services, reader) =>
            {
                reader.Skip();
                return new AutoShape();
            },
            ContentPartResolver = id => id == "rId9"
                ? new PartReference("rId9", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml", "/ppt/ink/ink1.xml", "application/inkml+xml")
                : null,
        };

        Run run = Read(
            Header
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"10\" name=\"Pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>"
            + "<p:contentPart r:id=\"rId9\" bwMode=\"ltGray\"><p:nvContentPartPr/></p:contentPart>"
            + "<p:contentPart r:id=\"rId11\"/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"After\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>",
            seams);

        AssertSequence(TypeNames(run.Tree.Shapes), "AutoShape", "UnknownContentPart", "UnknownShape", "AutoShape");
        var part = (UnknownContentPart)At(run.Tree.Shapes, 1);
        Assert.AreEqual("/ppt/ink/ink1.xml", part.Target.PartName);
        Assert.AreEqual("ltGray", part.BlackWhiteModeToken);
        AssertXml("<p:contentPart r:id=\"rId9\" bwMode=\"ltGray\"><p:nvContentPartPr/></p:contentPart>", part.Element.Text);
        Assert.AreEqual(1, part.Element.RelationshipReferences.Count, "The r:id is recorded so copies can remap it.");
    }

    [TestMethod]
    public void Read_UseBgFillOfAShapeIsReadAndOtherAttributesAreKept()
    {
        Run run = Read(
            Header
            + "<p:sp useBgFill=\"1\" extra=\"x\"><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>");

        var first = (AutoShape)At(run.Tree.Shapes, 0);
        var second = (AutoShape)At(run.Tree.Shapes, 1);

        Assert.IsTrue(first.UseBackgroundFill);
        Assert.IsFalse(second.UseBackgroundFill);
        PreservedPayload attribute = first.Preserved.Single(payload => payload.Kind == PreservedKind.Attribute);
        Assert.AreEqual("extra", attribute.LocalName);
        Assert.AreEqual(0, second.Preserved.Count(payload => payload.Kind == PreservedKind.Attribute));
    }

    [TestMethod]
    public void Read_ADuplicateHeaderElementIsAnUnknownShape()
    {
        Run run = Read(Header + "<p:nvGrpSpPr><p:cNvPr id=\"99\" name=\"\"/></p:nvGrpSpPr>");

        AssertSequence(TypeNames(run.Tree.Shapes), "UnknownShape");
        Assert.AreEqual(7u, run.Tree.RootId);
    }

    // ---- group payloads ----

    [TestMethod]
    public void Read_AttachingChildrenDoesNotMoveThePayloadsKeptOnTheGroup()
    {
        Run run = Read(
            Header
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"5\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:extLst><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000002}\"><x:g xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:grpSp>");

        var group = (GroupShape)At(run.Tree.Shapes, 0);

        Assert.AreEqual(2, group.Shapes.Count);
        PreservedPayload[] elements = [.. group.Preserved.Where(payload => payload.Kind == PreservedKind.Element)];
        AssertSequence(elements.Select(payload => payload.LocalName).ToArray(), "nvGrpSpPr", "grpSpPr");
        Assert.IsTrue(elements.All(payload => payload.Anchor == PreservedAnchor.BeforeChild(0)), "Both come before the first child, as in the file.");
        Assert.AreEqual(PreservedAnchor.ExtensionList, group.Preserved.Single(payload => payload.Kind == PreservedKind.Extension).Anchor);
        Assert.IsTrue(run.Result.ExtensionLists.ContainsKey(group));
    }

    // ---- root ----

    [TestMethod]
    public void Read_KeepsTheRootPropertiesAndTheRootIdOfTheFile()
    {
        Run run = Read(
            Header + "<p:sp><p:nvSpPr><p:cNvPr id=\"1\" name=\"Takes 1\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>",
            NonVisualSeams());

        Assert.AreEqual(7u, run.Tree.RootId);
        AssertSequence(run.Tree.RootProperties.Select(payload => payload.LocalName).ToArray(), "nvGrpSpPr", "grpSpPr");
        AssertXml("<p:nvGrpSpPr><p:cNvPr id=\"7\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>", run.Tree.RootProperties[0].Text);
        AssertXml(
            "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>",
            run.Tree.RootProperties[1].Text);
        Assert.AreEqual(1u, At(run.Tree.Shapes, 0).Id, "The root has ID 7, so a shape of the file may have the ID 1 that a new tree gives its root.");
        Assert.AreSame(At(run.Tree.Shapes, 0), run.Tree.FindById(1));
        Assert.IsNull(run.Tree.FindById(7), "No shape has the root's ID.");
    }

    [TestMethod]
    public void Read_ATreeWithoutRootPropertiesKeepsTheDefaults()
    {
        Run run = Read("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>", NonVisualSeams());

        Assert.AreEqual(1u, run.Tree.RootId);
        Assert.AreEqual(2, run.Tree.RootProperties.Count);
        Assert.AreEqual(2u, At(run.Tree.Shapes, 0).Id);
    }

    [TestMethod]
    [DataRow("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"first\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:nvSpPr><p:cNvPr id=\"3\" name=\"second\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>")]
    [DataRow("<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"2\" name=\"first\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:nvCxnSpPr><p:cNvPr id=\"3\" name=\"second\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>")]
    public void Read_ASecondSetOfNonVisualProperties_IsDroppedWithPS2123(string shape)
    {
        var sink = new CollectingDiagnosticsSink();

        var seams = new ShapeTreeSeams();
        new NonVisualPropertiesReader(null).Register(seams);
        Run run = Read(Header + shape, seams, sink: sink);

        Assert.AreEqual(1, run.Tree.Shapes.Count);
        Assert.AreEqual("PS2123", string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code)));
    }

    [TestMethod]
    public void Read_AnEmptyTreeHasNoShapes()
    {
        Run run = Read(Header);

        Assert.AreEqual(0, run.Tree.Shapes.Count);
        Assert.AreEqual(0, run.Result.ShapeCount);
    }

    [TestMethod]
    public void Read_ATreeThatHoldsShapesAlreadyIsRefused()
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        tree.Shapes.Add(new Connector());
        using PptxPartReader reader = context.OpenStream(
            new MemoryStream(Encoding.UTF8.GetBytes("<p:spTree xmlns:p=\"" + P + "\"/>")), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        _ = reader.Read();

        Assert.ThrowsExactly<InvalidOperationException>(() => new ShapeTreeReader(context, reader, recorder).Read(tree));
    }

    [TestMethod]
    public void Read_ARootThatIsNotSpTreeIsRefused()
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(
            new MemoryStream(Encoding.UTF8.GetBytes("<p:cSld xmlns:p=\"" + P + "\"/>")), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        _ = reader.Read();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new ShapeTreeReader(context, reader, recorder).Read(tree));
        Assert.AreEqual("tree", exception.ParamName);
    }

    // ---- alternate content ----

    [TestMethod]
    public void Read_ShapesOfTheSelectedBranchAreCreatedInPlaceAndBoundToTheirBlock()
    {
        Run run = Read(
            Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Before\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice>"
            + "<mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Fallback\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Fallback></mc:AlternateContent>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"5\" name=\"After\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>",
            NonVisualSeams(),
            withPreserver: true);

        AssertSequence(run.Tree.Shapes.Select(shape => shape.Name).ToArray(), "Before", "Chosen", "After");
        AlternateContentBlock block = run.Layout!.Blocks.Single();
        Assert.AreSame(run.Tree, block.Container);
        Assert.AreEqual(1, block.Items.Count(item => item.Node is not null), "One shape is bound to the block: the one of the selected branch.");
        Assert.AreSame(At(run.Tree.Shapes, 1), block.Items.Single(item => item.Node is not null).Node);
        Assert.AreEqual(1, run.Tree.Preserved.Count(payload => payload.Kind == PreservedKind.AlternateContent));
        Assert.IsTrue(
            run.Tree.Preserved.Single(payload => payload.Kind == PreservedKind.AlternateContent).Anchor.IsChildRelative,
            "The block is anchored to a gap between shapes; how the bound shape and the block are written back is T09.02.06.");
    }

    // ---- limits ----

    [TestMethod]
    public void Read_GroupsNestingBeyondTheLimit_AreKeptAsPayloadsAndReportedOnce()
    {
        string Group(string inner)
        {
            return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + inner + "</p:grpSp>";
        }
        var limits = new ResourceLimits { MaxGroupDepth = 2 };

        Run ok = Read(Header + Group(Group("<p:sp/>")), limits: limits);
        Assert.AreEqual(3, ok.Result.ShapeCount);

        // FR-SHP-302: the group beyond the limit stays in the file on the deepest modeled group (ShapeLimitTests has the details); the load does not fail.
        Run beyond = Read(Header + Group(Group(Group("<p:sp/>"))), limits: limits);
        Assert.AreEqual(2, beyond.Result.ShapeCount);
        var deepest = (GroupShape)((GroupShape)At(beyond.Tree.Shapes, 0)).Shapes[0];
        Assert.IsEmpty(deepest.Shapes);
        Assert.AreEqual(1, deepest.Preserved.Count(static p => p.LocalName == "grpSp"));
    }

    [TestMethod]
    public void Read_MoreShapesThanTheLimitFail()
    {
        var limits = new ResourceLimits { MaxShapesPerSlide = 3 };

        Run ok = Read(Header + "<p:sp/><p:sp/><p:cxnSp/>", limits: limits);
        Assert.AreEqual(3, ok.Result.ShapeCount);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => _ = Read(Header + "<p:sp/><p:sp/><p:cxnSp/><p:sp/>", limits: limits));
    }

    // ---- graphic data table ----

    [TestMethod]
    [DataRow("http://schemas.openxmlformats.org/drawingml/2006/table", "Table")]
    [DataRow("http://schemas.openxmlformats.org/drawingml/2006/chart", "Chart")]
    [DataRow("http://schemas.microsoft.com/office/drawing/2014/chartex", "ChartEx")]
    [DataRow("http://schemas.openxmlformats.org/drawingml/2006/diagram", "SmartArt")]
    [DataRow("http://schemas.openxmlformats.org/presentationml/2006/ole", "Ole")]
    [DataRow("http://schemas.openxmlformats.org/drawingml/2006/compatibility", "LegacyDiagram")]
    [DataRow("http://schemas.microsoft.com/office/powerpoint/2016/slidezoom", "SlideZoom")]
    [DataRow("http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom", "SectionZoom")]
    [DataRow("http://schemas.microsoft.com/office/powerpoint/2016/summaryzoom", "SummaryZoom")]
    [DataRow("http://schemas.microsoft.com/office/drawing/2017/model3d", "Model3D")]
    public void GraphicDataUriTable_NamesTheKindsOfSpecSection33(string uri, string expectedName)
    {
        GraphicDataKind expected = Enum.Parse<GraphicDataKind>(expectedName);
        Assert.IsTrue(GraphicDataUriTable.TryGetKind(uri, out GraphicDataKind kind));
        Assert.AreEqual(expected, kind);
        Assert.AreEqual(uri, GraphicDataUriTable.GetUri(expected));
    }

    [TestMethod]
    public void GraphicDataUriTable_ReadsStrictUrisAndRefusesTheRest()
    {
        Assert.IsTrue(GraphicDataUriTable.TryGetKind("http://purl.oclc.org/ooxml/drawingml/table", out GraphicDataKind table));
        Assert.AreEqual(GraphicDataKind.Table, table);
        Assert.IsFalse(GraphicDataUriTable.TryGetKind("http://schemas.openxmlformats.org/drawingml/2006/Table", out _), "The lookup is case-sensitive.");
        Assert.IsFalse(GraphicDataUriTable.TryGetKind(ExampleUri, out _));
        Assert.IsFalse(GraphicDataUriTable.TryGetKind(string.Empty, out _));
        Assert.IsFalse(GraphicDataUriTable.TryGetKind(null, out _));
    }

    [TestMethod]
    public void GraphicDataUriTable_RefusesASecondHandlerForAKind()
    {
        GraphicDataUriTable table = new GraphicDataUriTable().Register(GraphicDataKind.Ole, (services, reader, staging, uri) => null);

        Assert.ThrowsExactly<InvalidOperationException>(() => table.Register(GraphicDataKind.Ole, (services, reader, staging, uri) => null));
        Assert.IsTrue(table.TryGetHandler("http://schemas.openxmlformats.org/presentationml/2006/ole", out _));
        Assert.IsFalse(table.TryGetHandler(TableUri, out _));
        Assert.IsFalse(table.TryGetHandler(null, out _));
    }

    [TestMethod]
    public void ShapeChildTracker_CountsTheKnownChildrenInFrontOfAPosition()
    {
        var tracker = new ShapeChildTracker();
        tracker.Add(false);
        tracker.Add(true);
        tracker.Add(true);
        tracker.Add(false);

        Assert.AreEqual(4, tracker.Count);
        Assert.AreEqual(0, tracker.KnownBefore(0));
        Assert.AreEqual(0, tracker.KnownBefore(1));
        Assert.AreEqual(1, tracker.KnownBefore(2));
        Assert.AreEqual(2, tracker.KnownBefore(3));
        Assert.AreEqual(2, tracker.KnownBefore(4));
        Assert.AreEqual(2, tracker.KnownBefore(40), "A position beyond the children added counts all of them.");
        Assert.AreEqual(0, tracker.KnownBefore(-3));
    }
}
