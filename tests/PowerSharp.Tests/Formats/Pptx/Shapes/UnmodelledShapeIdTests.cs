// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the IDs in shapes that are kept as raw XML (T09.07.06, spec 09 section 6.14). The reader has no factory for pictures here, so a <c>p:pic</c> is an <see cref="UnknownShape"/>; a group below the
/// depth limit is kept whole on the group that holds it, with shapes inside that the model does not have. Every expected ID is worked out by hand: the first occurrence in document order keeps its ID, later ones take the maximum plus one in document order.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-271")]
[Requirement("FR-SHP-273")]
[Requirement("FR-SHP-274")]
public sealed class UnmodelledShapeIdTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Ps0902 = "PS0902";

    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    // ---- harness ----

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required CollectingDiagnosticsSink Sink { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public uint[] Ids => [.. Tree.Descendants().Select(static shape => shape.Id)];

        public string[] Names => [.. Tree.Descendants().Select(static shape => shape.Name)];

        public Diagnostic[] Repairs => [.. Sink.Diagnostics.Where(static diagnostic => diagnostic.Code.Value == Ps0902)];
    }

    private static string Sp(uint id, string name)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Group(uint id, string name, string children)
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + children + "</p:grpSp>";
    }

    private static Reading Read(string treeContent, ResourceLimits? limits = null)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var seams = new ShapeTreeSeams();
        var nonVisual = new NonVisualPropertiesReader();
        nonVisual.Register(seams);
        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        return new Reading
        {
            Tree = tree,
            Sink = sink,
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            State = new ShapeReadState { NonVisual = nonVisual },
        };
    }

    private static XElement Write(Reading reading)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter(null, reading.State);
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

        return XElement.Parse(Encoding.UTF8.GetString(stream.ToArray())).Descendants(XName.Get("spTree", P)).Single();
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(argument => argument.Key == name).Value;
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] WrittenIds(XElement tree)
    {
        return [.. tree.Descendants(XName.Get("cNvPr", P)).Select(static element => (string)element.Attribute("id")!)];
    }

    private static readonly ResourceLimits s_oneLevel = ResourceLimits.Server with { MaxGroupDepth = 1 };

    [TestMethod]
    public void AnUnknownShape_HasTheIdOfItsElement_WhichCountsForTheMaximum()
    {
        // P 7, A 2, B 2 (a duplicate of A): the maximum is 7, so B becomes 8.
        Reading reading = Read(Header + Pic(7, "P") + Sp(2, "A") + Sp(2, "B"));

        Assert.IsInstanceOfType<UnknownShape>(reading.Tree.Shapes[0]);
        CollectionAssert.AreEqual(new uint[] { 7, 2, 8 }, reading.Ids);
        AssertSequence(WrittenIds(Write(reading)), "1", "7", "2", "8");
    }

    [TestMethod]
    public void AnUnknownShape_ThatRepeatsAnId_IsRenumberedInItsElement()
    {
        // A 4, P 4 (a duplicate), C 9: P becomes 10.
        Reading reading = Read(Header + Sp(4, "A") + Pic(4, "P&amp;Q") + Sp(9, "C"));

        CollectionAssert.AreEqual(new uint[] { 4, 10, 9 }, reading.Ids);
        Diagnostic repair = reading.Repairs.Single();
        Assert.AreEqual("4", Argument(repair, "oldId"));
        Assert.AreEqual("10", Argument(repair, "newId"));
        Assert.AreEqual("P&Q", Argument(repair, "name"));
        AssertSequence(WrittenIds(Write(reading)), "1", "4", "10", "9");
    }

    [TestMethod]
    public void AModeledShape_ThatRepeatsTheIdOfAnUnknownShape_IsRenumbered()
    {
        Reading reading = Read(Header + Pic(4, "P") + Sp(4, "B"));

        CollectionAssert.AreEqual(new uint[] { 4, 5 }, reading.Ids);
        AssertSequence(WrittenIds(Write(reading)), "1", "4", "5");
    }

    [TestMethod]
    public void ShapesInsideAGroupThatIsKeptWhole_CountWhereTheyStand()
    {
        // G 2, deep 3, x 5, y 2 (a duplicate of G), B 5 (a duplicate of x): the maximum is 5, so y becomes 6 and B 7.
        Reading reading = Read(Header + Group(2, "G", Group(3, "deep", Sp(5, "x") + Sp(2, "y"))) + Sp(5, "B"), s_oneLevel);

        CollectionAssert.AreEqual(new uint[] { 2, 7 }, reading.Ids);
        AssertSequence(reading.Repairs.Select(static repair => Argument(repair, "name")), "y", "B");
        AssertSequence(WrittenIds(Write(reading)), "1", "2", "3", "5", "6", "7");
    }

    [TestMethod]
    public void BranchesInsideAKeptElement_ShareTheirIds()
    {
        // The branches of one block are one shape, so 5 and 5 are no duplicates of each other; A has 5 already, so both become 6.
        string deep = Group(2, "G", Group(3, "deep", "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + Sp(5, "x") + "</mc:Choice><mc:Fallback>" + Sp(5, "x") + "</mc:Fallback></mc:AlternateContent>"));

        Reading alone = Read(Header + deep, s_oneLevel);
        Assert.AreEqual(0, alone.Repairs.Length);
        AssertSequence(WrittenIds(Write(alone)), "1", "2", "3", "5", "5");

        Reading repeated = Read(Header + Sp(5, "A") + deep, s_oneLevel);
        Assert.AreEqual(1, repeated.Repairs.Length);
        AssertSequence(WrittenIds(Write(repeated)), "1", "5", "2", "3", "6", "6");
    }

    [TestMethod]
    public void AnUnknownShapeInABlock_GetsItsNewIdInEveryBranch()
    {
        Reading reading = Read(
            Header + Sp(4, "A") + "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + Pic(4, "P") + "</mc:Choice><mc:Fallback>" + Pic(4, "P") + "</mc:Fallback></mc:AlternateContent>");

        CollectionAssert.AreEqual(new uint[] { 4, 5 }, reading.Ids);
        AssertSequence(WrittenIds(Write(reading)), "1", "4", "5", "5");
    }

    [TestMethod]
    public void IdsInUnknownGraphicData_CountForTheMaximumOnly()
    {
        // The picture of an object is no shape of the tree: it repeats the 2 of A and stays. The 50 raises the maximum, so C becomes 51.
        const string Frame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"3\" name=\"F\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1\" cy=\"1\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"urn:future\">";
        Reading reading = Read(Header + Sp(2, "A") + Frame + Pic(2, "o") + Pic(50, "p") + "</a:graphicData></a:graphic></p:graphicFrame>" + Sp(2, "C"));

        CollectionAssert.AreEqual(new uint[] { 2, 3, 51 }, reading.Ids);
        AssertSequence(WrittenIds(Write(reading)), "1", "2", "3", "2", "50", "51");
    }

    [TestMethod]
    public void AnUnknownShape_KeepsItsId_WhenTheTreeAroundItChanges()
    {
        Reading reading = Read(Header + Pic(7, "P") + Sp(2, "A"));
        reading.Tree.Shapes.Insert(0, new AutoShape { Name = "New" });

        Reading again = Read(string.Concat(Write(reading).Elements().Select(static element => element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))));

        CollectionAssert.AreEqual(new uint[] { 8, 7, 2 }, again.Ids);
        Assert.AreEqual(0, again.Repairs.Length);
    }

    [TestMethod]
    public void AGroupThatIsKeptWholeInABlock_LosesItsDuplicates()
    {
        // A has the 5 of x, which becomes 6; the block is not written as it was recorded.
        string deep = "<mc:AlternateContent><mc:Choice Requires=\"a16\">" + Group(3, "deep", Sp(5, "x")) + "</mc:Choice></mc:AlternateContent>";
        Reading reading = Read(Header + Sp(5, "A") + Group(2, "G", deep), s_oneLevel);

        AssertSequence(WrittenIds(Write(reading)), "1", "5", "2", "3", "6");
    }

    [TestMethod]
    public void AClone_OfAGroupWithAGroupThatIsKeptWhole_IsWrittenWithIdsOfItsOwn()
    {
        // The largest ID is 5, inside the kept group: the clone is 6, and the three IDs in its copy of the element follow.
        string slide = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + Header + Group(2, "G", Group(3, "deep", Sp(4, "x") + Sp(5, "y"))) + "</p:spTree></p:cSld></p:sld>";
        using Presentation deck = PageRoundTrip.Load(new RepairDeck().With(RepairDeck.Slide1, slide).Build().Build(), new LoadOptions { Limits = s_oneLevel });
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        _ = shapes.InsertClone(1, shapes[0]);

        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        using Presentation saved = PageRoundTrip.Load(output.ToArray());

        string[] written = WrittenIds(PageRoundTrip.ReadSource(saved.Slides[0]).Descendants(XName.Get("spTree", P)).Single());
        AssertSequence(written, "1", "2", "3", "4", "5", "6", "7", "8", "9");
    }

    [TestMethod]
    public void TheWriter_RefusesARawIdThatIsUsedTwice()
    {
        Reading reading = Read(Header + Group(2, "G", Group(3, "deep", Sp(4, "x"))), s_oneLevel);
        PreservedContent content = reading.Tree.Shapes[0].Preserved;
        PreservedPayload deep = content.Single(static payload => payload.LocalName == "grpSp");
        content.Add(PreservedPayload.CreateXml(deep.Format, deep.Kind, deep.Anchor, deep.NamespaceUri, deep.LocalName, deep.Text!, deep.Prefix, deep.Namespaces));
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter(null, reading.State);
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
        var session = new PageWriteSession(writer, new PreservedXmlEmitter(scope, reading.Layout.MceContext, SlidePart), save, ExtensionListHandler.Default, reading.Layout, shapeTreeWriter);

        // Without the plan, which settles the IDs, the second element still has the 3.
        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => shapeTreeWriter.Write(session, reading.Tree));

        StringAssert.Contains(error.Message, "shape ID 3");
    }

    private static string Pic(uint id, string name)
    {
        return "<p:pic><p:nvPicPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>";
    }
}
