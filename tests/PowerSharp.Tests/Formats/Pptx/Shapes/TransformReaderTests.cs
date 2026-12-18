// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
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
/// Tests of the reader of <c>a:xfrm</c>, <c>p:xfrm</c> and the group transform (T09.02.05, SR-SHP-040 to SR-SHP-044, SR-SHP-046): full, partial and absent forms, rotations outside the
/// turn, and clamping to the simple types. The expected values are written out from ECMA-376 Part 1 (EMU values, 1/60,000 degree, the ranges of <c>ST_Coordinate</c> and
/// <c>ST_PositiveCoordinate</c>) and from spec 09 section 5.4, not taken from the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-040")]
[Requirement("SR-SHP-041")]
[Requirement("SR-SHP-042")]
[Requirement("SR-SHP-043")]
[Requirement("SR-SHP-044")]
[Requirement("SR-SHP-046")]
public sealed class TransformReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // The ends of ST_Coordinate and ST_PositiveCoordinate in EMU (ECMA-376 Part 1 section 20.1.10.16: +/-27,273,042,316,900 with the lower end at -27,273,042,329,600).
    private const long MaxCoordinate = 27_273_042_316_900;
    private const long MinCoordinate = -27_273_042_329_600;

    private sealed class Run
    {
        public required DeclaredTransform? Transform { get; init; }

        public required DeclaredGroupTransform? GroupTransform { get; init; }

        public required PreservedPayload[] Preserved { get; init; }

        public required string[] Codes { get; init; }

        public required GroupShape Node { get; init; }
    }

    private static Run Read(string xfrm, bool group = false, bool withRecorder = false)
    {
        string xml = "<p:spPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\">" + xfrm + "</p:spPr>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var node = new GroupShape();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "xfrm"))
        {
        }

        DeclaredTransform? transform = null;
        DeclaredGroupTransform? groupTransform = null;
        PreservedPayload[] kept;
        if (group)
        {
            GroupTransformRead read = TransformReader.ReadGroupTransform(context, reader, withRecorder ? recorder : null);
            groupTransform = read.Transform;
            kept = [.. read.Preserved];
        }
        else
        {
            TransformRead read = TransformReader.ReadTransform(context, reader, withRecorder ? recorder : null);
            transform = read.Transform;
            kept = [.. read.Preserved];
        }

        while (reader.Read())
        {
        }

        recorder.Complete();
        return new Run
        {
            Transform = transform,
            GroupTransform = groupTransform,
            Preserved = kept,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
            Node = node,
        };
    }

    private static Length Emu(long value)
    {
        return new Length(value);
    }

    // ---- full forms ----

    [TestMethod]
    public void ReadTransform_FullForm_MapsEveryComponent()
    {
        Run run = Read("<a:xfrm rot=\"5400000\" flipH=\"1\" flipV=\"0\"><a:off x=\"914400\" y=\"-457200\"/><a:ext cx=\"1828800\" cy=\"685800\"/></a:xfrm>");

        DeclaredTransform transform = run.Transform!;
        Assert.AreEqual(new Point2D(Emu(914_400), Emu(-457_200)), transform.Offset);
        Assert.AreEqual(new Size2D(Emu(1_828_800), Emu(685_800)), transform.Extent);
        Assert.AreEqual(new Angle(5_400_000), transform.Rotation);
        Assert.AreEqual(true, transform.FlipHorizontal);
        Assert.AreEqual(false, transform.FlipVertical);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void ReadTransform_WithoutAttributes_LeavesRotationAndFlipsUndeclared()
    {
        Run run = Read("<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>");

        DeclaredTransform transform = run.Transform!;
        Assert.IsNull(transform.Rotation);
        Assert.IsNull(transform.FlipHorizontal);
        Assert.IsNull(transform.FlipVertical);
        Assert.AreEqual(new Point2D(Emu(1), Emu(2)), transform.Offset);
        Assert.AreEqual(new Size2D(Emu(3), Emu(4)), transform.Extent);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void ReadTransform_ChildrenInEitherOrder_AreRead()
    {
        Run run = Read("<a:xfrm><a:ext cx=\"3\" cy=\"4\"/><a:off x=\"1\" y=\"2\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(1), Emu(2)), run.Transform!.Offset);
        Assert.AreEqual(new Size2D(Emu(3), Emu(4)), run.Transform.Extent);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void ReadTransform_OffsetsAsUniversalMeasures_AreConvertedToEmu()
    {
        // 1 in = 914,400 EMU, 1 cm = 360,000 EMU, so 2.5 cm = 900,000 EMU.
        Run run = Read("<a:xfrm><a:off x=\"1in\" y=\"2.5cm\"/><a:ext cx=\"10\" cy=\"20\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(914_400), Emu(900_000)), run.Transform!.Offset);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void ReadTransform_ExtremeValuesInsideTheRange_AreKept()
    {
        Run run = Read("<a:xfrm><a:off x=\"-27273042329600\" y=\"27273042316900\"/><a:ext cx=\"27273042316900\" cy=\"0\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(MinCoordinate), Emu(MaxCoordinate)), run.Transform!.Offset);
        Assert.AreEqual(new Size2D(Emu(MaxCoordinate), Emu(0)), run.Transform.Extent);
        AssertNoDiagnostics(run.Codes);
    }

    // ---- partial and empty forms ----

    [TestMethod]
    public void ReadTransform_OnlyOffset_KeepsItAndReportsPs0903()
    {
        Run run = Read("<a:xfrm rot=\"60000\"><a:off x=\"5\" y=\"6\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(5), Emu(6)), run.Transform!.Offset);
        Assert.IsNull(run.Transform.Extent);
        Assert.AreEqual(new Angle(60_000), run.Transform.Rotation);
        AssertSequence(run.Codes, "PS0903");
    }

    [TestMethod]
    public void ReadTransform_OnlyExtent_KeepsItAndReportsPs0903()
    {
        Run run = Read("<a:xfrm><a:ext cx=\"7\" cy=\"8\"/></a:xfrm>");

        Assert.IsNull(run.Transform!.Offset);
        Assert.AreEqual(new Size2D(Emu(7), Emu(8)), run.Transform.Extent);
        AssertSequence(run.Codes, "PS0903");
    }

    [TestMethod]
    public void ReadTransform_EmptyElement_IsAnEmptyTransformAndReportsPs0903()
    {
        Run run = Read("<a:xfrm/>");

        Assert.IsTrue(run.Transform!.IsEmpty);
        AssertSequence(run.Codes, "PS0903");
    }

    [TestMethod]
    public void ReadTransform_OnlyAttributes_KeepsThemAndReportsPs0903()
    {
        Run run = Read("<a:xfrm flipV=\"true\"/>");

        Assert.AreEqual(true, run.Transform!.FlipVertical);
        Assert.IsNull(run.Transform.Offset);
        Assert.IsNull(run.Transform.Extent);
        AssertSequence(run.Codes, "PS0903");
    }

    [TestMethod]
    public void ReportAbsent_NonPlaceholder_ReportsPs0903()
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(
            new MemoryStream(Encoding.UTF8.GetBytes("<p:spPr xmlns:p=\"" + P + "\"/>")),
            PartName,
            ownsStream: true);
        _ = reader.Read();

        bool reported = TransformReader.ReportAbsent(reader, new AutoShape());

        Assert.IsTrue(reported);
        AssertSequence(sink.Diagnostics.Select(static d => d.Code.Value).ToArray(), "PS0903");
    }

    [TestMethod]
    public void ReportAbsent_Placeholder_ReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(
            new MemoryStream(Encoding.UTF8.GetBytes("<p:spPr xmlns:p=\"" + P + "\"/>")),
            PartName,
            ownsStream: true);
        _ = reader.Read();
        var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Title, 0, PlaceholderOrientation.Horizontal, PlaceholderSize.Full, false) };

        bool reported = TransformReader.ReportAbsent(reader, shape);

        Assert.IsFalse(reported);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- group transforms ----

    [TestMethod]
    public void ReadGroupTransform_FullForm_MapsTheChildSpaceToo()
    {
        Run run = Read(
            "<a:xfrm rot=\"-60000\" flipH=\"1\"><a:off x=\"100\" y=\"200\"/><a:ext cx=\"300\" cy=\"400\"/><a:chOff x=\"-10\" y=\"-20\"/><a:chExt cx=\"3000\" cy=\"4000\"/></a:xfrm>",
            group: true);

        DeclaredGroupTransform transform = run.GroupTransform!;
        Assert.AreEqual(new Point2D(Emu(100), Emu(200)), transform.Offset);
        Assert.AreEqual(new Size2D(Emu(300), Emu(400)), transform.Extent);
        Assert.AreEqual(new Point2D(Emu(-10), Emu(-20)), transform.ChildOffset);
        Assert.AreEqual(new Size2D(Emu(3000), Emu(4000)), transform.ChildExtent);
        Assert.AreEqual(new Angle(-60_000), transform.Rotation);
        Assert.AreEqual(true, transform.FlipHorizontal);
        Assert.IsNull(transform.FlipVertical);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void ReadGroupTransform_WithoutChildSpace_IsValid()
    {
        Run run = Read("<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>", group: true);

        Assert.IsNull(run.GroupTransform!.ChildOffset);
        Assert.IsNull(run.GroupTransform.ChildExtent);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void ReadGroupTransform_OnlyOneOfTheChildSpaceElements_ReportsPs0903()
    {
        Run run = Read("<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"5\" y=\"6\"/></a:xfrm>", group: true);

        Assert.AreEqual(new Point2D(Emu(5), Emu(6)), run.GroupTransform!.ChildOffset);
        Assert.IsNull(run.GroupTransform.ChildExtent);
        AssertSequence(run.Codes, "PS0903");
    }

    [TestMethod]
    public void ReadGroupTransform_WithoutOffset_ReportsPs0903()
    {
        Run run = Read("<a:xfrm><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"5\" y=\"6\"/><a:chExt cx=\"7\" cy=\"8\"/></a:xfrm>", group: true);

        Assert.IsNull(run.GroupTransform!.Offset);
        Assert.AreEqual(new Size2D(Emu(7), Emu(8)), run.GroupTransform.ChildExtent);
        AssertSequence(run.Codes, "PS0903");
    }

    [TestMethod]
    public void ReadTransform_ChildSpaceElementsOfAShapeTransform_AreNotItsComponents()
    {
        Run run = Read("<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"5\" y=\"6\"/></a:xfrm>", withRecorder: true);

        Assert.AreEqual(1, run.Preserved.Length, "The element of the child space is not part of CT_Transform2D: it is kept.");
        Assert.AreEqual("chOff", run.Preserved[0].LocalName);
        AssertNoDiagnostics(run.Codes);
    }

    // ---- rotations ----

    [TestMethod]
    public void ReadTransform_NegativeAndOverRangeRotations_AreKeptAsRead()
    {
        // One turn is 21,600,000; -90 degrees is -5,400,000; 720 degrees and a half is 43,200,000 + 1,800,000 - 1,800,000.
        Assert.AreEqual(new Angle(-5_400_000), Read("<a:xfrm rot=\"-5400000\"/>").Transform!.Rotation);
        Assert.AreEqual(new Angle(21_600_000), Read("<a:xfrm rot=\"21600000\"/>").Transform!.Rotation);
        Assert.AreEqual(new Angle(43_200_000), Read("<a:xfrm rot=\"43200000\"/>").Transform!.Rotation);
        Assert.AreEqual(new Angle(0), Read("<a:xfrm rot=\"0\"/>").Transform!.Rotation);
    }

    [TestMethod]
    public void ReadTransform_RotationBeyondTheIntegerRange_IsClampedWithPs0411()
    {
        Run run = Read("<a:xfrm rot=\"3000000000\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></a:xfrm>");

        Assert.AreEqual(new Angle(int.MaxValue), run.Transform!.Rotation);
        AssertSequence(run.Codes, "PS0411");
    }

    [TestMethod]
    public void ReadTransform_UnreadableAttributes_AreUndeclaredAndReported()
    {
        Run run = Read("<a:xfrm rot=\"north\" flipH=\"maybe\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></a:xfrm>");

        Assert.IsNull(run.Transform!.Rotation);
        Assert.IsNull(run.Transform.FlipHorizontal);
        AssertSequence(run.Codes, "PS0410", "PS0414");
    }

    // ---- clamping ----

    [TestMethod]
    public void ReadTransform_CoordinatesOutsideTheirRange_AreClampedWithPs0909()
    {
        Run run = Read("<a:xfrm><a:off x=\"30000000000000\" y=\"-30000000000000\"/><a:ext cx=\"30000000000000\" cy=\"-5\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(MaxCoordinate), Emu(MinCoordinate)), run.Transform!.Offset);
        Assert.AreEqual(new Size2D(Emu(MaxCoordinate), Emu(0)), run.Transform.Extent);
        AssertSequence(run.Codes, "PS0909", "PS0909", "PS0909", "PS0909");
    }

    [TestMethod]
    public void ReadTransform_ValueBeyondTheLongRange_IsClampedWithPs0909()
    {
        Run run = Read("<a:xfrm><a:off x=\"99999999999999999999\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(MaxCoordinate), Emu(0)), run.Transform!.Offset);
        AssertSequence(run.Codes, "PS0909");
    }

    [TestMethod]
    public void ReadGroupTransform_ChildSpaceOutsideItsRange_IsClampedWithPs0909()
    {
        Run run = Read(
            "<a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"-27273042329601\" y=\"0\"/><a:chExt cx=\"27273042316901\" cy=\"1\"/></a:xfrm>",
            group: true);

        Assert.AreEqual(new Point2D(Emu(MinCoordinate), Emu(0)), run.GroupTransform!.ChildOffset);
        Assert.AreEqual(new Size2D(Emu(MaxCoordinate), Emu(1)), run.GroupTransform.ChildExtent);
        AssertSequence(run.Codes, "PS0909", "PS0909");
    }

    [TestMethod]
    public void ReadTransform_MissingCoordinate_IsReportedAndReadsAsZero()
    {
        Run run = Read("<a:xfrm><a:off y=\"9\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>");

        Assert.AreEqual(new Point2D(Emu(0), Emu(9)), run.Transform!.Offset);
        AssertSequence(run.Codes, "PS0410");
    }

    // ---- preservation ----

    [TestMethod]
    public void ReadTransform_WithARecorder_KeepsUnknownAttributesAndChildrenAtTheirAnchors()
    {
        Run run = Read(
            "<a:xfrm foo=\"bar\" rot=\"1\"><a:off x=\"1\" y=\"2\"/><f:later xmlns:f=\"urn:future\" k=\"v\"/><a:ext cx=\"3\" cy=\"4\"/><a:off x=\"9\" y=\"9\"/></a:xfrm>",
            withRecorder: true);

        Assert.AreEqual(new Point2D(Emu(1), Emu(2)), run.Transform!.Offset, "The first a:off wins.");
        PreservedPayload[] kept = run.Preserved;
        Assert.AreEqual(3, kept.Length);
        Assert.AreEqual(PreservedKind.Attribute, kept[0].Kind);
        Assert.AreEqual("foo", kept[0].LocalName);
        Assert.AreEqual(PreservedKind.Element, kept[1].Kind);
        Assert.AreEqual("later", kept[1].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept[1].Anchor, "One known child, a:off, comes before it.");
        Assert.AreEqual(PreservedKind.Element, kept[2].Kind);
        Assert.AreEqual("off", kept[2].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), kept[2].Anchor, "Two known children, a:off and a:ext, come before it.");
        Assert.AreEqual(3, run.Node.Preserved.Count, "The node that owns the transform holds the same payloads.");
        Assert.IsFalse(run.Codes.Contains("PS0410"), "No value is faulty. (The future namespace is neither understood nor ignorable, so PS0653 and PS2110 are reported.)");
    }

    [TestMethod]
    public void ReadTransform_WithoutARecorder_DropsWhatItDoesNotKnowWithoutFailing()
    {
        Run run = Read("<a:xfrm foo=\"bar\"><a:off x=\"1\" y=\"2\"/><f:later xmlns:f=\"urn:future\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>");

        Assert.IsEmpty(run.Preserved);
        Assert.AreEqual(0, run.Node.Preserved.Count);
        Assert.AreEqual(new Size2D(Emu(3), Emu(4)), run.Transform!.Extent);
    }

    // ---- the graphic frame ----

    [TestMethod]
    public void CreateGraphicFrameReader_TakesThePXfrmOfAGraphicFrame()
    {
        const string tree =
            "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"9\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"urn:example\"/></a:graphic></p:graphicFrame>";
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\"><p:cSld><p:spTree>" + tree + "</p:spTree></p:cSld></p:sld>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var shapeTree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, shapeTree, scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        Shape? seen = null;
        DeclaredTransform? declared = null;
        ShapeTreeSeams seams = new ShapeTreeSeams().RegisterChild(
            ShapeElementKind.GraphicFrame,
            "xfrm",
            TransformReader.CreateGraphicFrameReader(
                (shape, read) =>
                {
                    seen = shape;
                    declared = read.Transform;
                }));
        _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(shapeTree);
        while (reader.Read())
        {
        }

        recorder.Complete();

        Assert.AreSame(shapeTree.Shapes[0], seen);
        Assert.AreEqual(new Point2D(Emu(1), Emu(2)), declared!.Offset);
        Assert.AreEqual(new Size2D(Emu(3), Emu(4)), declared.Extent);
        Assert.AreEqual(new Angle(60_000), declared.Rotation);
        Assert.IsFalse(
            shapeTree.Shapes[0].Preserved.Any(static payload => payload.LocalName == "xfrm"),
            "The transform was read, so the dispatcher does not keep it verbatim.");
    }

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] values = actual.ToArray();
        CollectionAssert.AreEqual(expected, values, "Actual: " + string.Join(", ", values));
    }

    private static void AssertNoDiagnostics(string[] codes)
    {
        Assert.AreEqual(0, codes.Length, "Diagnostics: " + string.Join(", ", codes));
    }
}
