// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests that references to a duplicated shape ID keep naming the first occurrence after the repair of the shape tree (T09.07.03, FR-SHP-272, spec 09 section 6.14 step 4).
/// Each kind of reference is tested through the reader that exists for it: connector ends through the shape tree reader and writer, comment anchors through the modern comments
/// mapper. The animation targets of a slide have no reader or writer yet (the timing part is not mapped, T20.06), so the rule is proved at the seam they will use: the raw
/// <c>spid</c> of an <see cref="ElementReference"/> is resolved against the repaired tree with <see cref="ShapeTree.FindById"/>. Every expected ID is worked out here by hand
/// from the algorithm of the section (first occurrence in document order keeps its ID, later ones take the maximum plus one in document order).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-272")]
public sealed class DuplicateIdReferenceTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string CommentsPart = "/ppt/comments/modernComment_100_00000001.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string Pc = "http://schemas.microsoft.com/office/powerpoint/2013/main/command";
    private const string Ac = "http://schemas.microsoft.com/office/drawing/2013/main/command";
    private const string IdAda = "{0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D}";
    private const string IdFirst = "{11111111-AAAA-4BBB-8CCC-222222222222}";
    private const string IdSecond = "{33333333-AAAA-4BBB-8CCC-444444444444}";
    private const string IdThird = "{55555555-AAAA-4BBB-8CCC-666666666666}";
    private const uint SlideCreationId = 1234567890;

    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private static readonly Guid s_seed = new("3d8f1b52-7c04-4e9a-b6d1-5a2e0c9f4b87");
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default };

    // ---- harness ----

    // A deck with one slide whose shape tree was read from XML by the real reader, so that the slide holds the repaired tree.
    private sealed class Fixture : IDisposable
    {
        private readonly ShapeReadState _state;
        private readonly PagePartLayout _layout;

        public Fixture(string treeContent)
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Ada = Presentation.CommentAuthors.AddLoaded("Ada Lovelace", "AL", legacyId: null, new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), "ada", "AD", 0);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            Slide.CreationId = SlideCreationId;
            (_state, _layout) = ReadTree(Slide.Shapes, treeContent);
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public CommentAuthor Ada { get; }

        public ShapeTree Tree => Slide.Shapes;

        public int ReadComments(string comments)
        {
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<p188:cmLst xmlns:p188=\"" + P188 + "\" xmlns:a=\"" + A + "\">" + comments + "</p188:cmLst>";
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), CommentsPart, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, new TestNode("comments part"), scope);
            int count = ModernCommentsMapper.Read(context, reader, Slide, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
            return count;
        }

        public string WriteComments()
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
            using var stream = new MemoryStream();
            using (var writer = new PptxXmlWriter(stream, scope, CommentsPart))
            {
                ModernCommentsMapper.Write(writer, new PreservedXmlEmitter(scope), Slide, new TestNode("comments part"));
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        public XElement WriteTree()
        {
            return WriteTreeOf(Tree, _state, _layout);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    private static string Num(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Sp(uint id, string name)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + Num(id) + "\" name=\"" + name + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Group(uint id, string name, string children)
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + Num(id) + "\" name=\"" + name + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + children + "</p:grpSp>";
    }

    // A connector glued to the start shape site startIndex and to the end shape site endIndex, or free at an end whose ID is null.
    private static string Cxn(uint id, string name, uint? start, int startIndex, uint? end, int endIndex)
    {
        string startElement = start is { } s ? "<a:stCxn id=\"" + Num(s) + "\" idx=\"" + startIndex.ToString(CultureInfo.InvariantCulture) + "\"/>" : string.Empty;
        string endElement = end is { } e ? "<a:endCxn id=\"" + Num(e) + "\" idx=\"" + endIndex.ToString(CultureInfo.InvariantCulture) + "\"/>" : string.Empty;
        return "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"" + Num(id) + "\" name=\"" + name + "\"/><p:cNvCxnSpPr>" + startElement + endElement + "</p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>";
    }

    // Reads the content of a p:spTree into the tree with the real shape tree reader, which repairs the duplicate IDs.
    private static (ShapeReadState State, PagePartLayout Layout) ReadTree(ShapeTree tree, string treeContent)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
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
        var layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill);
        return (new ShapeReadState { NonVisual = nonVisual }, layout);
    }

    private static XElement WriteTreeOf(ShapeTree tree, ShapeReadState state, PagePartLayout layout)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter(null, state);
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

        return XElement.Parse(Encoding.UTF8.GetString(stream.ToArray())).Descendants(XName.Get("spTree", P)).Single();
    }

    private static string[] ShapeIds(XElement tree)
    {
        return [.. tree.Descendants(XName.Get("cNvPr", P)).Select(static element => (string)element.Attribute("id")!)];
    }

    private static void AssertIds(ShapeTree tree, params uint[] expected)
    {
        CollectionAssert.AreEqual(expected, Ids(tree));
    }

    private static void AssertStrings(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static uint[] Ids(ShapeTree tree)
    {
        return [.. tree.Descendants().Select(static shape => shape.Id)];
    }

    // The ids of the a:stCxn and a:endCxn elements of the connector with the name, as written.
    private static (string? Start, string? End) WrittenEnds(XElement tree, string connectorName)
    {
        XElement connector = tree.Descendants(XName.Get("cxnSp", P)).Single(element => (string?)element.Descendants(XName.Get("cNvPr", P)).First().Attribute("name") == connectorName);
        return (
            (string?)connector.Descendants(XName.Get("stCxn", A)).SingleOrDefault()?.Attribute("id"),
            (string?)connector.Descendants(XName.Get("endCxn", A)).SingleOrDefault()?.Attribute("id"));
    }

    // ---- connector ends ----

    [TestMethod]
    public void Connector_EndsThatNameADuplicatedId_StillResolveToTheFirstOccurrenceAfterTheRepair()
    {
        // Document order: A 2, B 3, C 2 (a duplicate of A), D 3 (a duplicate of B), the connector 5, which is glued to 2 and 3. The maximum is 5, so C becomes 6 and D 7.
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Sp(2, "C") + Sp(3, "D") + Cxn(5, "Link", 2, 1, 3, 0));

        AssertIds(fixture.Tree, 2, 3, 6, 7, 5);
        var link = (Connector)fixture.Tree.Descendants().Single(static shape => shape.Name == "Link");
        Assert.AreEqual(new ConnectionEnd(2, 1), link.Start, "The ends are references by ID and are not rewritten (section 6.14 step 4).");
        Assert.AreEqual(new ConnectionEnd(3, 0), link.End);
        Assert.AreEqual("A", fixture.Tree.FindById(link.Start!.Value.ShapeId)!.Name, "The start still resolves to the first occurrence of 2.");
        Assert.AreEqual("B", fixture.Tree.FindById(link.End!.Value.ShapeId)!.Name, "The end still resolves to the first occurrence of 3.");

        // The model accepts the ends as targets, which checks them against the same lookup.
        link.Start = new ConnectionEnd(2, 1);
        link.End = new ConnectionEnd(3, 0);
        Assert.AreEqual(new ConnectionEnd(2, 1), link.Start);
    }

    [TestMethod]
    public void Connector_EndsAreWrittenWithTheSameIdsWhileTheDuplicatesAreWrittenWithTheirNewIds()
    {
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Sp(2, "C") + Sp(3, "D") + Cxn(5, "Link", 2, 1, 3, 0));

        XElement written = fixture.WriteTree();

        AssertStrings(ShapeIds(written), "1", "2", "3", "6", "7", "5"); // The root, A, B, the renumbered C and D, then the connector.
        (string? start, string? end) = WrittenEnds(written, "Link");
        Assert.AreEqual("2", start, "a:stCxn is written unchanged.");
        Assert.AreEqual("3", end, "a:endCxn is written unchanged.");
        XElement[] connections = [.. written.Descendants(XName.Get("stCxn", A)).Concat(written.Descendants(XName.Get("endCxn", A)))];
        Assert.AreEqual("1", (string?)connections.Single(static element => element.Name.LocalName == "stCxn").Attribute("idx"));
        Assert.AreEqual("0", (string?)connections.Single(static element => element.Name.LocalName == "endCxn").Attribute("idx"));
    }

    [TestMethod]
    public void Connector_BeforeAndInsideGroups_KeepsItsEndsWhenTheDuplicateIsNestedOrComesLater()
    {
        // Document order: the connector 4 (glued to 2 and 9, both declared after it), A 2, a group G 3 that holds c 4 (a duplicate of the connector) and d 2 (a duplicate of A), B 9.
        // The maximum is 9, so c becomes 10 and d 11. The ends name shapes that come later in document order, and they still resolve to the first of each ID.
        using var fixture = new Fixture(Header + Cxn(4, "Link", 2, 0, 9, 3) + Sp(2, "A") + Group(3, "G", Sp(4, "c") + Sp(2, "d")) + Sp(9, "B"));

        AssertIds(fixture.Tree, 4, 2, 3, 10, 11, 9);
        var link = (Connector)fixture.Tree.Shapes[0];
        Assert.AreEqual(new ConnectionEnd(2, 0), link.Start);
        Assert.AreEqual(new ConnectionEnd(9, 3), link.End);
        Assert.AreSame(fixture.Tree.Shapes[1], fixture.Tree.FindById(2), "2 resolves to A, not to the nested duplicate d.");
        Assert.AreSame(link, fixture.Tree.FindById(4), "4 resolves to the connector, not to the nested duplicate c.");

        (string? start, string? end) = WrittenEnds(fixture.WriteTree(), "Link");
        Assert.AreEqual("2", start);
        Assert.AreEqual("9", end);
    }

    [TestMethod]
    public void Connector_AConnectorThatIsItselfADuplicate_IsRenumberedAndKeepsItsEnds()
    {
        // The second connector repeats the ID 4 of the first. It becomes 7 (the maximum is 6), and its ends, which name the duplicated 2 and 4, keep naming the first occurrences.
        using var fixture = new Fixture(Header + Sp(2, "A") + Cxn(4, "First", 2, 0, null, 0) + Sp(6, "B") + Cxn(4, "Second", 2, 2, 4, 1));

        AssertIds(fixture.Tree, 2, 4, 6, 7);
        var second = (Connector)fixture.Tree.FindById(7)!;
        Assert.AreEqual("Second", second.Name);
        Assert.AreEqual(new ConnectionEnd(2, 2), second.Start);
        Assert.AreEqual(new ConnectionEnd(4, 1), second.End);
        Assert.AreEqual("First", fixture.Tree.FindById(4)!.Name, "The end that names 4 resolves to the first connector.");

        XElement written = fixture.WriteTree();
        AssertStrings(ShapeIds(written), "1", "2", "4", "6", "7");
        Assert.AreEqual(("2", "4"), WrittenEnds(written, "Second"));
        Assert.AreEqual(("2", (string?)null), WrittenEnds(written, "First"));
    }

    [TestMethod]
    public void Connector_ADuplicateInAnAlternateContentBlock_IsRenumberedInEveryBranchAndTheEndStillNamesTheFirstOccurrence()
    {
        // The shape of the block repeats the 2 of A. The maximum is 20 (the alias of the fallback), so the shape becomes 21 in both branches, and the connector still names 2.
        const string Block =
            "<mc:AlternateContent>"
            + "<mc:Choice Requires=\"a16\"><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice>"
            + "<mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id=\"20\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Fallback>"
            + "</mc:AlternateContent>";
        using var fixture = new Fixture(Header + Sp(2, "A") + Block + Cxn(5, "Link", 2, 0, 21, 0));

        AssertIds(fixture.Tree, 2, 21, 5);
        var link = (Connector)fixture.Tree.Shapes[2];
        Assert.AreEqual("A", fixture.Tree.FindById(link.Start!.Value.ShapeId)!.Name);
        Assert.AreEqual("Chosen", fixture.Tree.FindById(link.End!.Value.ShapeId)!.Name, "An end that names the new ID 21 of the renumbered shape is also kept as it is.");

        XElement written = fixture.WriteTree();
        AssertStrings(ShapeIds(written), "1", "2", "21", "21", "5");
        Assert.AreEqual(("2", "21"), WrittenEnds(written, "Link"));
    }

    // ---- comment anchors ----

    private static string Mk(string name, uint id)
    {
        return "<ac:" + name + " id=\"" + Num(id) + "\" />";
    }

    private static string SlideMonikers(Fixture fixture)
    {
        return "<pc:docMk /><pc:sldMk cId=\"" + Num(SlideCreationId) + "\" sldId=\"" + Num(fixture.Slide.Id) + "\" />";
    }

    private static string DeMkLst(Fixture fixture, string monikers)
    {
        return "<ac:deMkLst xmlns:pc=\"" + Pc + "\" xmlns:ac=\"" + Ac + "\">" + SlideMonikers(fixture) + monikers + "</ac:deMkLst>";
    }

    private static string TxMkLst(Fixture fixture, string monikers, int start, int length)
    {
        return "<ac:txMkLst xmlns:pc=\"" + Pc + "\" xmlns:ac=\"" + Ac + "\">" + SlideMonikers(fixture) + monikers
            + "<ac:txMk cp=\"" + start.ToString(CultureInfo.InvariantCulture) + "\" len=\"" + length.ToString(CultureInfo.InvariantCulture) + "\" /></ac:txMkLst>";
    }

    private static string Cm(string id, string anchor)
    {
        return "<p188:cm id=\"" + id + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\">" + anchor
            + "<p188:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:rPr lang=\"en-US\" /><a:t>Hello</a:t></a:r></a:p></p188:txBody></p188:cm>";
    }

    // The ID and the element name of the last drawing moniker of the n-th comment of a written part.
    private static (string Name, string Id) WrittenMoniker(string part, int index)
    {
        XNamespace p188 = P188;
        XElement anchor = XDocument.Parse(part).Root!.Elements(p188 + "cm").ElementAt(index).Elements().First();
        XElement moniker = anchor.Elements().Last(static element => element.Name.LocalName.EndsWith("Mk", StringComparison.Ordinal) && element.Name.LocalName != "sldMk" && element.Name.LocalName != "docMk" && element.Name.LocalName != "txMk");
        return (moniker.Name.LocalName, (string)moniker.Attribute("id")!);
    }

    [TestMethod]
    public void CommentAnchor_ThatNamesADuplicatedId_StillResolvesToTheFirstOccurrenceAfterTheRepair()
    {
        // A 2, B 3, C 2 (a duplicate of A, a connector), D 3 (a duplicate of B). The maximum is 3, so C becomes 4 and D 5.
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Cxn(2, "C", null, 0, null, 0) + Sp(3, "D"));
        AssertIds(fixture.Tree, 2, 3, 4, 5);

        int count = fixture.ReadComments(
            Cm(IdFirst, DeMkLst(fixture, Mk("spMk", 2)))
            + Cm(IdSecond, TxMkLst(fixture, Mk("spMk", 3), 4, 6))
            + Cm(IdThird, DeMkLst(fixture, Mk("cxnSpMk", 4))));

        Assert.AreEqual(3, count);
        Assert.AreEqual(new ShapeAnchor(2, null), fixture.Slide.Comments[0].Anchor, "The anchor names the first occurrence of 2 and is not retargeted.");
        Assert.AreEqual(new TextRangeAnchor(3, null, 4, 6), fixture.Slide.Comments[1].Anchor);
        Assert.AreEqual(new ShapeAnchor(4, null), fixture.Slide.Comments[2].Anchor, "An anchor that names the new ID of the renumbered shape resolves to that shape.");
        Assert.AreEqual("A", fixture.Tree.FindById(2)!.Name);
        Assert.AreEqual("B", fixture.Tree.FindById(3)!.Name);
        Assert.AreEqual("C", fixture.Tree.FindById(4)!.Name);
    }

    [TestMethod]
    public void CommentAnchor_OfAComment_IsWrittenWithTheSameIdAsRead()
    {
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Cxn(2, "C", null, 0, null, 0) + Sp(3, "D"));
        _ = fixture.ReadComments(Cm(IdFirst, DeMkLst(fixture, Mk("spMk", 2))) + Cm(IdSecond, TxMkLst(fixture, Mk("spMk", 3), 0, 2)));

        string part = fixture.WriteComments();

        Assert.AreEqual(("spMk", "2"), WrittenMoniker(part, 0));
        Assert.AreEqual(("spMk", "3"), WrittenMoniker(part, 1));
    }

    [TestMethod]
    public void CommentAnchor_OfTheModel_IsWrittenAsTheMonikerOfTheFirstOccurrence()
    {
        // The first occurrence of 2 is a shape (spMk) and the duplicate, which is renumbered to 4, is a connector (cxnSpMk). An anchor that names 2 has to be written as the shape.
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Cxn(2, "C", null, 0, null, 0));
        AssertIds(fixture.Tree, 2, 3, 4);

        Comment comment = fixture.Slide.Comments.Add(fixture.Ada, "text", new CommentOptions { Storage = CommentStorage.Modern });
        comment.Anchor = new ShapeAnchor(2, null);
        Comment renumbered = fixture.Slide.Comments.Add(fixture.Ada, "text", new CommentOptions { Storage = CommentStorage.Modern });
        renumbered.Anchor = new ShapeAnchor(4, null);

        string part = fixture.WriteComments();

        Assert.AreEqual(("spMk", "2"), WrittenMoniker(part, 0));
        Assert.AreEqual(("cxnSpMk", "4"), WrittenMoniker(part, 1));
    }

    // ---- animation targets ----

    [TestMethod]
    public void AnimationTarget_RawShapeId_ResolvesToTheFirstOccurrenceAfterTheRepair()
    {
        // The timing part of a slide is not mapped yet (no reader or writer for p:timing exists before T20.06), so this proves the rule at the seam an animation target uses:
        // the raw spid of the file, held by ElementReference as the model holds it, is looked up in the repaired tree of the slide with ShapeTree.FindById.
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Sp(2, "C") + Group(4, "G", Sp(3, "D")));
        AssertIds(fixture.Tree, 2, 3, 5, 4, 6);

        var shapeTarget = ElementReference.ForShape(2);
        var nestedTarget = ElementReference.ForShape(3, "bookmark");
        var inkTarget = ElementReference.ForInk(2);

        Assert.AreEqual("A", fixture.Tree.FindById(shapeTarget.ShapeId!.Value)!.Name, "spid 2 is the first occurrence, not C.");
        Assert.AreEqual("B", fixture.Tree.FindById(nestedTarget.ShapeId!.Value)!.Name, "spid 3 is the first occurrence, not the shape D inside the group.");
        Assert.AreEqual("A", fixture.Tree.FindById(inkTarget.ShapeId!.Value)!.Name);
        Assert.AreEqual("C", fixture.Tree.FindById(5)!.Name, "The renumbered shapes are found by their new IDs.");
        Assert.AreEqual("D", fixture.Tree.FindById(6)!.Name);
    }

    [TestMethod]
    public void NoDuplicates_LeaveEveryReferenceResolvingToItsShape()
    {
        using var fixture = new Fixture(Header + Sp(2, "A") + Sp(3, "B") + Cxn(4, "Link", 2, 0, 3, 1));

        AssertIds(fixture.Tree, 2, 3, 4);
        var link = (Connector)fixture.Tree.Shapes[2];
        Assert.AreEqual("A", fixture.Tree.FindById(link.Start!.Value.ShapeId)!.Name);
        Assert.AreEqual("B", fixture.Tree.FindById(link.End!.Value.ShapeId)!.Name);
        Assert.AreEqual(("2", "3"), WrittenEnds(fixture.WriteTree(), "Link"));
    }
}
