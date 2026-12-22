// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the anchor monikers of modern comments (<see cref="CommentMonikerMapper"/>, T07.16.05, SR-DOM-054, FR-DOM-167, FR-DOM-168): the slide, drawing-element and text
/// monikers and <c>p188:unknownAnchor</c> map to the anchor types, the monikers of groups, connectors, pictures and ink keep their kind, <c>ac:context</c> is kept, a shape that
/// the slide lacks retargets the comment to the slide with PS0709, and an anchor that the model made is written as the moniker of PowerPoint. The documents and the expected
/// monikers are written by hand from [MS-PPTX] 2.1.5 and 5.14.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-054")]
[Requirement("FR-DOM-167")]
[Requirement("FR-DOM-168")]
public sealed class CommentMonikerMapperTests
{
    private const string PartName = "/ppt/comments/modernComment_100_00000001.xml";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string Pc = "http://schemas.microsoft.com/office/powerpoint/2013/main/command";
    private const string Ac = "http://schemas.microsoft.com/office/drawing/2013/main/command";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string IdAda = "{0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D}";
    private const string IdFirst = "{11111111-AAAA-4BBB-8CCC-222222222222}";
    private const string IdSecond = "{33333333-AAAA-4BBB-8CCC-444444444444}";
    private const uint SlideCreationId = 1234567890;

    private static readonly Guid s_seed = new("3d8f1b52-7c04-4e9a-b6d1-5a2e0c9f4b87");
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default };
    private static readonly Guid s_boxCreation = new("c0cee6a7-1111-4222-8333-444455556666");
    private static readonly Guid s_leafCreation = new("dd000000-2222-4333-8444-555566667777");
    private static readonly Guid s_groupCreation = new("e1e1e1e1-3333-4444-8555-666677778888");
    private static readonly Guid s_lineCreation = new("f2f2f2f2-4444-4555-8666-777788889999");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A deck with one slide and these shapes: a text box with a creation ID, a shape without one, a group with a creation ID that holds a shape with one, and a connector.
    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Ada = Presentation.CommentAuthors.AddLoaded("Ada Lovelace", "AL", legacyId: null, new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), "ada", "AD", 0);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            Slide.CreationId = SlideCreationId;
            Box = new AutoShape { CreationId = s_boxCreation };
            Plain = new AutoShape();
            Leaf = new AutoShape { CreationId = s_leafCreation };
            Group = new GroupShape { CreationId = s_groupCreation };
            Group.Shapes.Add(Leaf);
            Line = new Connector { CreationId = s_lineCreation };
            Slide.Shapes.Shapes.Add(Box);
            Slide.Shapes.Shapes.Add(Plain);
            Plain.CreationId = null;
            Slide.Shapes.Shapes.Add(Group);
            Slide.Shapes.Shapes.Add(Line);
            PartNode = new TestNode("comments part");
            Sink = new RecordingDiagnosticsSink();
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public CommentAuthor Ada { get; }

        public AutoShape Box { get; }

        public AutoShape Plain { get; }

        public GroupShape Group { get; }

        public AutoShape Leaf { get; }

        public Connector Line { get; }

        public TestNode PartNode { get; }

        public RecordingDiagnosticsSink Sink { get; private set; }

        public Comment First => Slide.Comments[0];

        public int Read(string xml, ResourceLimits? limits = null)
        {
            Sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            int count = ModernCommentsMapper.Read(context, reader, Slide, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
            return count;
        }

        public string Write()
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            using var stream = new MemoryStream();
            using (var writer = new PptxXmlWriter(stream, scope, PartName))
            {
                var emitter = new PreservedXmlEmitter(scope);
                ModernCommentsMapper.Write(writer, emitter, Slide, PartNode);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        // A modern comment of the model, without the XML of a file.
        public Comment AddComment(CommentAnchor? anchor = null)
        {
            Comment comment = Slide.Comments.Add(Ada, "text", new CommentOptions { Storage = CommentStorage.Modern });
            if (anchor is not null)
            {
                comment.Anchor = anchor;
            }

            return comment;
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    private static string Braced(Guid value)
    {
        return value.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
    }

    private static string Num(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Mk(string name, uint id, Guid? creationId = null)
    {
        return "<ac:" + name + " id=\"" + Num(id) + "\"" + (creationId is { } guid ? " creationId=\"" + Braced(guid) + "\"" : string.Empty) + " />";
    }

    // The slide monikers of a file whose slide is the one of the fixture.
    private static string SlideMonikers(Fixture fixture)
    {
        return "<pc:docMk /><pc:sldMk cId=\"" + Num(SlideCreationId) + "\" sldId=\"" + Num(fixture.Slide.Id) + "\" />";
    }

    private static string SldMkLst(Fixture fixture)
    {
        return "<pc:sldMkLst xmlns:pc=\"" + Pc + "\">" + SlideMonikers(fixture) + "</pc:sldMkLst>";
    }

    private static string DeMkLst(Fixture fixture, string monikers)
    {
        return "<ac:deMkLst xmlns:pc=\"" + Pc + "\" xmlns:ac=\"" + Ac + "\">" + SlideMonikers(fixture) + monikers + "</ac:deMkLst>";
    }

    private static string TxMkLst(Fixture fixture, string monikers, string textMoniker)
    {
        return "<ac:txMkLst xmlns:pc=\"" + Pc + "\" xmlns:ac=\"" + Ac + "\">" + SlideMonikers(fixture) + monikers + textMoniker + "</ac:txMkLst>";
    }

    private static string Body(string text)
    {
        return "<p188:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:rPr lang=\"en-US\" /><a:t>" + text + "</a:t></a:r></a:p></p188:txBody>";
    }

    // One comment with the anchor and the children after it.
    private static string Cm(string id, string children)
    {
        return "<p188:cm id=\"" + id + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\">" + children + "</p188:cm>";
    }

    private static string List(string content)
    {
        return Declaration + "<p188:cmLst xmlns:p188=\"" + P188 + "\" xmlns:a=\"" + A + "\">" + content + "</p188:cmLst>";
    }

    private static string Part(string anchor)
    {
        return List(Cm(IdFirst, anchor + Body("Hello")));
    }

    private static XElement WithoutDeclarations(string xml)
    {
        XElement root = XDocument.Parse(xml, System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    // The infoset of the parts is the same, whatever the namespace declarations of the anchor elements.
    private static void AssertSameXml(string expected, string actual)
    {
        Assert.IsTrue(XNode.DeepEquals(WithoutDeclarations(expected), WithoutDeclarations(actual)), actual);
    }

    // The anchor element of the n-th comment of a written part, as XML text with its declarations.
    private static string AnchorOf(string part, int index = 0)
    {
        XNamespace p188 = P188;
        XElement comment = XDocument.Parse(part).Root!.Elements(p188 + "cm").ElementAt(index);
        return comment.Elements().First().ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    // The anchor of a written comment is the expected element, whatever its namespace declarations.
    private static void AssertAnchor(string expected, string part, int index = 0)
    {
        string actual = AnchorOf(part, index);
        Assert.IsTrue(XNode.DeepEquals(WithoutDeclarations(expected), WithoutDeclarations(actual)), actual);
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_SlideMoniker_IsTheSlideAnchorAndItsXmlIsWrittenAgain()
    {
        using var fixture = new Fixture();

        // The monikers name another slide than the one of the part: the file's XML is kept as it is.
        string anchor = "<pc:sldMkLst xmlns:pc=\"" + Pc + "\"><pc:docMk/><pc:sldMk cId=\"7\" sldId=\"999\"/></pc:sldMkLst>";
        string xml = Part(anchor);
        Assert.AreEqual(1, fixture.Read(xml));

        Assert.AreEqual(new SlideAnchor(), fixture.First.Anchor);
        Assert.IsNotNull(fixture.First.AnchorXml);
        Assert.IsFalse(fixture.First.HasPreserved);
        fixture.Sink.AssertNone();
        AssertSameXml(xml, fixture.Write());
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Read_CommentWithoutAnAnchorElement_IsTheSlideAnchorAndWritesTheSlideMoniker()
    {
        using var fixture = new Fixture();

        _ = fixture.Read(List(Cm(IdFirst, Body("Hello"))));

        Assert.AreEqual(new SlideAnchor(), fixture.First.Anchor);
        Assert.IsNull(fixture.First.AnchorXml);
        AssertAnchor(SldMkLst(fixture), fixture.Write());
    }

    [TestMethod]
    [DataRow("spMk")]
    [DataRow("grpSpMk")]
    [DataRow("cxnSpMk")]
    [DataRow("picMk")]
    [DataRow("inkMk")]
    [DataRow("graphicFrameMk")]
    public void Read_DrawingMoniker_IsAShapeAnchorAndKeepsItsKind(string moniker)
    {
        using var fixture = new Fixture();
        string anchor = DeMkLst(fixture, Mk(moniker, fixture.Box.Id, s_boxCreation));

        _ = fixture.Read(Part(anchor));

        Assert.AreEqual(new ShapeAnchor(fixture.Box.Id, s_boxCreation), fixture.First.Anchor);
        fixture.Sink.AssertNone();
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Read_MonikersOfAGroupAndAConnector_AreShapeAnchorsOfThem()
    {
        using var fixture = new Fixture();
        string group = DeMkLst(fixture, Mk("grpSpMk", fixture.Group.Id, s_groupCreation));
        string connector = DeMkLst(fixture, Mk("cxnSpMk", fixture.Line.Id, s_lineCreation));

        _ = fixture.Read(List(Cm(IdFirst, group + Body("a")) + Cm(IdSecond, connector + Body("b"))));

        Assert.AreEqual(new ShapeAnchor(fixture.Group.Id, s_groupCreation), fixture.Slide.Comments[0].Anchor);
        Assert.AreEqual(new ShapeAnchor(fixture.Line.Id, s_lineCreation), fixture.Slide.Comments[1].Anchor);
        fixture.Sink.AssertNone();
        string written = fixture.Write();
        AssertAnchor(group, written, 0);
        AssertAnchor(connector, written, 1);
    }

    [TestMethod]
    public void Read_ShapeInAGroup_IsTheAnchorOfTheLastMonikerAndTheGroupPathIsKept()
    {
        using var fixture = new Fixture();
        string anchor = DeMkLst(fixture, Mk("grpSpMk", fixture.Group.Id, s_groupCreation) + Mk("spMk", fixture.Leaf.Id, s_leafCreation));

        _ = fixture.Read(Part(anchor));

        Assert.AreEqual(new ShapeAnchor(fixture.Leaf.Id, s_leafCreation), fixture.First.Anchor);
        fixture.Sink.AssertNone();
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Read_ShapeMonikerWithoutACreationId_IsAShapeAnchorWithoutOne()
    {
        using var fixture = new Fixture();

        _ = fixture.Read(Part(DeMkLst(fixture, Mk("spMk", fixture.Plain.Id))));

        Assert.AreEqual(new ShapeAnchor(fixture.Plain.Id, null), fixture.First.Anchor);
        fixture.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_TextMoniker_IsATextRangeAnchorAndKeepsTheContext()
    {
        using var fixture = new Fixture();
        string anchor = TxMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation), "<ac:txMk cp=\"3\" len=\"5\"><ac:context len=\"12\" hash=\"987654321\"/></ac:txMk>");

        _ = fixture.Read(Part(anchor));

        Assert.AreEqual(new TextRangeAnchor(fixture.Box.Id, s_boxCreation, 3, 5), fixture.First.Anchor);
        fixture.Sink.AssertNone();
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Write_TextRangeThatTheModelChanged_HasNoContext()
    {
        using var fixture = new Fixture();
        string anchor = TxMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation), "<ac:txMk cp=\"3\" len=\"5\"><ac:context len=\"12\" hash=\"987654321\"/></ac:txMk>");
        _ = fixture.Read(Part(anchor));

        fixture.First.Anchor = new TextRangeAnchor(fixture.Box.Id, s_boxCreation, 4, 2);

        string expected = TxMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation), "<ac:txMk cp=\"4\" len=\"2\" />");
        AssertAnchor(expected, fixture.Write());

        // The anchor of the file again: its XML, context included, is written again.
        fixture.First.Anchor = new TextRangeAnchor(fixture.Box.Id, s_boxCreation, 3, 5);
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Read_UnknownAnchor_KeepsItsXml()
    {
        using var fixture = new Fixture();
        string anchor = "<p188:unknownAnchor><a:t>kept</a:t></p188:unknownAnchor>";

        _ = fixture.Read(Part(anchor));

        UnknownAnchor unknown = Assert.IsInstanceOfType<UnknownAnchor>(fixture.First.Anchor);
        Assert.IsTrue(unknown.RawXml.Contains(">kept</a:t></p188:unknownAnchor>", StringComparison.Ordinal), unknown.RawXml);
        Assert.IsFalse(fixture.First.HasPreserved);
        fixture.Sink.AssertNone();
        AssertSameXml(Part(anchor), fixture.Write());
        AssertAnchor(unknown.RawXml, fixture.Write());
    }

    [TestMethod]
    public void Read_MonikerOfAnotherKind_IsAnUnknownAnchorAndIsWrittenAgain()
    {
        using var fixture = new Fixture();
        string anchor = "<pc:sldLayoutMkLst xmlns:pc=\"" + Pc + "\"><pc:docMk/><pc:sldLayoutMk id=\"3\" creationId=\"5\"/></pc:sldLayoutMkLst>";

        _ = fixture.Read(Part(anchor));

        Assert.IsInstanceOfType<UnknownAnchor>(fixture.First.Anchor);
        fixture.Sink.AssertNone();
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Read_ListsThatTheModelCannotMap_AreUnknownAnchors()
    {
        using var fixture = new Fixture();
        string box = Mk("spMk", fixture.Box.Id, s_boxCreation);
        string[] anchors =
        [
            // A drawing moniker that the model does not know.
            DeMkLst(fixture, "<ac:chartMk id=\"" + Num(fixture.Box.Id) + "\"/>"),
            // No drawing moniker, and no slide moniker.
            DeMkLst(fixture, string.Empty),
            "<ac:deMkLst xmlns:pc=\"" + Pc + "\" xmlns:ac=\"" + Ac + "\"><pc:docMk/>" + box + "</ac:deMkLst>",
            // An ID that is not a number.
            DeMkLst(fixture, "<ac:spMk id=\"x\"/>"),
            // A range that starts below zero, and one that ends beyond the largest 32-bit integer.
            TxMkLst(fixture, box, "<ac:txMk cp=\"-1\" len=\"2\"/>"),
            TxMkLst(fixture, box, "<ac:txMk cp=\"2147483647\" len=\"1\"/>"),
            // A text moniker without the range, and a slide list with a drawing moniker.
            TxMkLst(fixture, box, string.Empty),
            "<pc:sldMkLst xmlns:pc=\"" + Pc + "\" xmlns:ac=\"" + Ac + "\"><pc:docMk/><pc:sldMk cId=\"1\" sldId=\"256\"/>" + box + "</pc:sldMkLst>",
        ];

        foreach (string anchor in anchors)
        {
            using var each = new Fixture();
            _ = each.Read(Part(anchor));

            UnknownAnchor unknown = Assert.IsInstanceOfType<UnknownAnchor>(each.First.Anchor, anchor);
            each.Sink.AssertNone();
            AssertAnchor(unknown.RawXml, each.Write());
        }
    }

    [TestMethod]
    public void Read_ShapeThatTheSlideLacks_RetargetsTheCommentToTheSlideWithPs0709()
    {
        using var fixture = new Fixture();
        uint missing = fixture.Line.Id + 100;
        string shape = DeMkLst(fixture, Mk("spMk", missing, new Guid("99999999-9999-4999-8999-999999999999")));
        string text = TxMkLst(fixture, Mk("spMk", missing), "<ac:txMk cp=\"0\" len=\"1\"/>");

        _ = fixture.Read(List(Cm(IdFirst, shape + Body("a")) + Cm(IdSecond, text + Body("b"))));

        Assert.AreEqual(new SlideAnchor(), fixture.Slide.Comments[0].Anchor);
        Assert.AreEqual(new SlideAnchor(), fixture.Slide.Comments[1].Anchor);
        fixture.Sink.AssertCodes("PS0709", "PS0709");

        // The comments are written with the moniker of the slide.
        string written = fixture.Write();
        AssertAnchor(SldMkLst(fixture), written, 0);
        AssertAnchor(SldMkLst(fixture), written, 1);
    }

    [TestMethod]
    public void Read_ShapeWithAnotherCreationId_IsFoundByItsCreationId()
    {
        using var fixture = new Fixture();

        // The ID of the moniker is the one of the box, but the creation ID is the one of the leaf: the leaf is the shape that the editor meant.
        _ = fixture.Read(Part(DeMkLst(fixture, Mk("spMk", fixture.Box.Id, s_leafCreation))));

        Assert.AreEqual(new ShapeAnchor(fixture.Leaf.Id, s_leafCreation), fixture.First.Anchor);
        fixture.Sink.AssertNone();

        // The anchor is not the one of the XML any more: the moniker is made from it.
        string expected = DeMkLst(fixture, Mk("grpSpMk", fixture.Group.Id, s_groupCreation) + Mk("spMk", fixture.Leaf.Id, s_leafCreation));
        AssertAnchor(expected, fixture.Write());
    }

    [TestMethod]
    public void Read_ShapeWithAnotherCreationIdThatNoShapeHas_RetargetsToTheSlide()
    {
        using var fixture = new Fixture();

        _ = fixture.Read(Part(DeMkLst(fixture, Mk("spMk", fixture.Box.Id, new Guid("99999999-9999-4999-8999-999999999999")))));

        Assert.AreEqual(new SlideAnchor(), fixture.First.Anchor);
        fixture.Sink.AssertCodes("PS0709");
    }

    [TestMethod]
    public void Read_AnchorElementAfterTheAnchor_StaysPreservedContent()
    {
        using var fixture = new Fixture();
        string first = DeMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation));
        string second = SldMkLst(fixture);

        _ = fixture.Read(Part(first + second));

        Assert.AreEqual(new ShapeAnchor(fixture.Box.Id, s_boxCreation), fixture.First.Anchor);
        Assert.IsTrue(fixture.First.HasPreserved);
        string written = fixture.Write();
        AssertAnchor(first, written);
        AssertSameXml(Part(first + second), written);
    }

    [TestMethod]
    public void Read_AnchorsLargerThanThePreservedLimit_FailWithTheLimitCode()
    {
        using var fixture = new Fixture();
        string anchor = "<p188:unknownAnchor><x:big xmlns:x=\"urn:test:x\">" + new string('x', 300) + "</x:big></p188:unknownAnchor>";

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => fixture.Read(Part(anchor), ResourceLimits.Server with { MaxPreservedBytesPerPart = 100 }));

        Assert.AreEqual(LimitIds.MaxPreservedBytesPerPart, exception.LimitId);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_AnchorsOfTheModel_AreTheMonikers()
    {
        using var fixture = new Fixture();
        string groupPath = Mk("grpSpMk", fixture.Group.Id, s_groupCreation);
        (CommentAnchor Anchor, string Expected)[] cases =
        [
            (new SlideAnchor(), SldMkLst(fixture)),
            (new ShapeAnchor(fixture.Box.Id, s_boxCreation), DeMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation))),
            // The creation ID of the shape is written when the anchor has none, and none when neither has one.
            (new ShapeAnchor(fixture.Box.Id, null), DeMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation))),
            (new ShapeAnchor(fixture.Plain.Id, null), DeMkLst(fixture, Mk("spMk", fixture.Plain.Id))),
            (new ShapeAnchor(fixture.Group.Id, s_groupCreation), DeMkLst(fixture, Mk("grpSpMk", fixture.Group.Id, s_groupCreation))),
            (new ShapeAnchor(fixture.Line.Id, s_lineCreation), DeMkLst(fixture, Mk("cxnSpMk", fixture.Line.Id, s_lineCreation))),
            (new ShapeAnchor(fixture.Leaf.Id, s_leafCreation), DeMkLst(fixture, groupPath + Mk("spMk", fixture.Leaf.Id, s_leafCreation))),
            (new TextRangeAnchor(fixture.Box.Id, s_boxCreation, 2, 7), TxMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation), "<ac:txMk cp=\"2\" len=\"7\" />")),
            (new TextRangeAnchor(fixture.Leaf.Id, null, 0, 0), TxMkLst(fixture, groupPath + Mk("spMk", fixture.Leaf.Id, s_leafCreation), "<ac:txMk cp=\"0\" len=\"0\" />")),
            (new UnknownAnchor("<p188:unknownAnchor xmlns:p188=\"" + P188 + "\"><a:t xmlns:a=\"" + A + "\">kept</a:t></p188:unknownAnchor>"),
                "<p188:unknownAnchor xmlns:p188=\"" + P188 + "\"><a:t xmlns:a=\"" + A + "\">kept</a:t></p188:unknownAnchor>"),
        ];

        foreach ((CommentAnchor anchor, string expected) in cases)
        {
            using var each = new Fixture();
            _ = each.AddComment(anchor);

            // The text of the part has the moniker as the writer makes it, byte for byte.
            string written = each.Write();
            Assert.IsTrue(written.Contains(expected, StringComparison.Ordinal), written);
        }
    }

    [TestMethod]
    public void Write_UnknownAnchorThatIsNotWellFormed_IsTheSlideMoniker()
    {
        using var fixture = new Fixture();
        _ = fixture.AddComment(new UnknownAnchor("<p188:unknownAnchor>"));

        AssertAnchor(SldMkLst(fixture), fixture.Write());
    }

    [TestMethod]
    public void Write_ShapeThatIsNoLongerOnTheSlide_IsAShapeMonikerOfTheAnchor()
    {
        using var fixture = new Fixture();
        Comment comment = fixture.AddComment(new ShapeAnchor(fixture.Plain.Id, null));

        // The slide drops the shape without the tracker: the writer still writes what the anchor says.
        comment.ReplaceAnchor(new ShapeAnchor(fixture.Line.Id + 100, s_boxCreation));

        AssertAnchor(DeMkLst(fixture, Mk("spMk", fixture.Line.Id + 100, s_boxCreation)), fixture.Write());
    }

    [TestMethod]
    public void Write_CommentWhoseShapeWasDeleted_IsTheSlideMoniker()
    {
        using var fixture = new Fixture();
        _ = fixture.Read(Part(DeMkLst(fixture, Mk("grpSpMk", fixture.Group.Id, s_groupCreation) + Mk("spMk", fixture.Leaf.Id, s_leafCreation))));
        fixture.Presentation.EditDiagnostics = new DiagnosticsReporter(new RecordingDiagnosticsSink());

        _ = fixture.Slide.Shapes.Shapes.Remove(fixture.Group);

        Assert.AreEqual(new SlideAnchor(), fixture.First.Anchor);
        AssertAnchor(SldMkLst(fixture), fixture.Write());
    }

    [TestMethod]
    public void Write_AnchorSetBackToTheValueOfTheFile_WritesTheFileXmlAgain()
    {
        using var fixture = new Fixture();
        string anchor = DeMkLst(fixture, Mk("picMk", fixture.Box.Id, s_boxCreation));
        _ = fixture.Read(Part(anchor));

        fixture.First.Anchor = new SlideAnchor();
        AssertAnchor(SldMkLst(fixture), fixture.Write());

        fixture.First.Anchor = new ShapeAnchor(fixture.Box.Id, s_boxCreation);
        AssertAnchor(anchor, fixture.Write());
    }

    [TestMethod]
    public void Write_ThenRead_ReproducesEveryAnchor()
    {
        using var fixture = new Fixture();
        CommentAnchor[] anchors =
        [
            new SlideAnchor(),
            new ShapeAnchor(fixture.Box.Id, s_boxCreation),
            new ShapeAnchor(fixture.Plain.Id, null),
            new ShapeAnchor(fixture.Group.Id, s_groupCreation),
            new ShapeAnchor(fixture.Leaf.Id, s_leafCreation),
            new ShapeAnchor(fixture.Line.Id, s_lineCreation),
            new TextRangeAnchor(fixture.Box.Id, s_boxCreation, 5, 11),
            new TextRangeAnchor(fixture.Leaf.Id, s_leafCreation, 0, 0),
            new UnknownAnchor("<p188:unknownAnchor xmlns:p188=\"" + P188 + "\"><a:t xmlns:a=\"" + A + "\">kept</a:t></p188:unknownAnchor>"),
        ];
        foreach (CommentAnchor anchor in anchors)
        {
            _ = fixture.AddComment(anchor);
        }

        string written = fixture.Write();

        using var reread = new Fixture();
        _ = reread.Read(written);
        Assert.AreEqual(anchors.Length, reread.Slide.Comments.Count);
        for (int i = 0; i < anchors.Length; i++)
        {
            Assert.AreEqual(anchors[i], reread.Slide.Comments[i].Anchor, anchors[i].ToString());
        }

        reread.Sink.AssertNone();
        Assert.AreEqual(written, reread.Write());
    }

    [TestMethod]
    public void SwitchToLegacy_DropsTheXmlOfTheAnchor()
    {
        using var fixture = new Fixture();
        _ = fixture.Read(Part(DeMkLst(fixture, Mk("spMk", fixture.Box.Id, s_boxCreation))));
        Assert.IsNotNull(fixture.First.AnchorXml);

        bool lost = fixture.First.SwitchToLegacy();

        Assert.IsTrue(lost);
        Assert.IsNull(fixture.First.AnchorXml);
        Assert.AreEqual(new SlideAnchor(), fixture.First.Anchor);
    }

    [TestMethod]
    public void IsAnchorElement_IsTheMonikerNamespacesAndTheUnknownAnchor()
    {
        Assert.IsTrue(CommentMonikerMapper.IsAnchorElement(Pc, "sldMkLst"));
        Assert.IsTrue(CommentMonikerMapper.IsAnchorElement(Ac, "deMkLst"));
        Assert.IsTrue(CommentMonikerMapper.IsAnchorElement(Ac, "txMkLst"));
        Assert.IsTrue(CommentMonikerMapper.IsAnchorElement(P188, "unknownAnchor"));
        Assert.IsFalse(CommentMonikerMapper.IsAnchorElement(P188, "pos"));
        Assert.IsFalse(CommentMonikerMapper.IsAnchorElement("urn:test:pc", "sldMkLst"));
    }
}
