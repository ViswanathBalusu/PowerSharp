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
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the modern comments part (<see cref="ModernCommentsMapper"/>, T07.16.04, SR-DOM-051 to SR-DOM-053, SR-DOM-057): the comments of <c>p188:cmLst</c> with their
/// attributes, position, replies, status and body are read into the comments of a slide and written back with braced upper-case GUIDs and UTC times, a rich body is kept
/// while the text is unchanged, and what the model does not know is kept. The documents and the expected texts are written by hand from [MS-PPTX] 2.1.5 and 5.14.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-051")]
[Requirement("SR-DOM-052")]
[Requirement("SR-DOM-053")]
[Requirement("SR-DOM-057")]
[Requirement("FR-DOM-171")]
public sealed class ModernCommentsMapperTests
{
    private const string PartName = "/ppt/comments/modernComment_100_00000001.xml";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Pc = "http://schemas.microsoft.com/office/powerpoint/2013/main/command";
    private const string Ac = "http://schemas.microsoft.com/office/drawing/2013/main/command";
    private const string SlideAnchorXml = "<pc:sldMkLst xmlns:pc=\"" + Pc + "\"><pc:docMk /><pc:sldMk cId=\"0\" sldId=\"256\" /></pc:sldMkLst>";
    private const string X = "urn:test:x";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private const string IdAda = "{0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D}";
    private const string IdGrace = "{F0E1D2C3-B4A5-4968-8776-655443322110}";
    private const string IdUnknownAuthor = "{AAAAAAAA-BBBB-4CCC-8DDD-EEEEEEEEEEEE}";
    private const string IdFirst = "{11111111-AAAA-4BBB-8CCC-222222222222}";
    private const string IdSecond = "{33333333-AAAA-4BBB-8CCC-444444444444}";
    private const string IdReply1 = "{55555555-AAAA-4BBB-8CCC-666666666666}";
    private const string IdReply2 = "{77777777-AAAA-4BBB-8CCC-888888888888}";

    private static readonly Guid s_seed = new("6e2b8c14-91d3-4f07-a5c8-0d4b7e3f9a62");
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default };

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // A presentation with the two authors that the documents of these tests name, and one slide.
    private static (Presentation Presentation, Slide Slide, CommentAuthor Ada, CommentAuthor Grace) NewDeck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.AddLoaded("Ada Lovelace", "AL", legacyId: null, new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), "ada", "AD", 0);
        CommentAuthor grace = presentation.CommentAuthors.AddLoaded("Grace Hopper", "GH", legacyId: null, new Guid("f0e1d2c3-b4a5-4968-8776-655443322110"), "grace", "AD", 1);
        return (presentation, AddSlide(presentation), ada, grace);
    }

    // One read of one part into the slide of a deck: what was read, kept and reported.
    private sealed class Loaded : IDisposable
    {
        public Loaded(string xml, ResourceLimits? limits = null)
        {
            (Presentation presentation, Slide slide, CommentAuthor ada, CommentAuthor grace) = NewDeck();
            Presentation = presentation;
            Slide = slide;
            Ada = ada;
            Grace = grace;
            Sink = new RecordingDiagnosticsSink();
            PartNode = new TestNode("comments part");
            using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            Count = ModernCommentsMapper.Read(context, reader, Slide, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public CommentAuthor Ada { get; }

        public CommentAuthor Grace { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public TestNode PartNode { get; }

        public int Count { get; }

        public Comment First => Slide.Comments[0];

        public string Write()
        {
            return WritePart(Slide, PartNode);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    private static string WritePart(Slide slide, ModelNode? partNode)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope);
            ModernCommentsMapper.Write(writer, emitter, slide, partNode);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The preserved fragments of unknown namespaces are written as self-contained XML, so they carry their own namespace declarations: the comparison is of
    // the infoset (names, attribute order, text) without the declarations.
    private static void AssertSameXml(string expected, string actual)
    {
        XElement expectedRoot = WithoutDeclarations(expected);
        XElement actualRoot = WithoutDeclarations(actual);
        Assert.IsTrue(XNode.DeepEquals(expectedRoot, actualRoot), actual);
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

    // The part with the namespaces that the writer declares on the root, in the order it declares them.
    private static string List(string content, string extraNamespaces = "")
    {
        return Declaration + "<p188:cmLst xmlns:p188=\"" + P188 + "\" xmlns:a=\"" + A + "\"" + extraNamespaces + ">" + content + "</p188:cmLst>";
    }

    // The part as PowerPoint writes a body of one plain paragraph.
    private static string Body(string text, string element = "p188:txBody")
    {
        return "<" + element + "><a:bodyPr /><a:lstStyle /><a:p><a:r><a:rPr lang=\"en-US\" /><a:t>" + text + "</a:t></a:r></a:p></" + element + ">";
    }

    private static string Cm(string attributes, string children)
    {
        return "<p188:cm " + attributes + ">" + SlideAnchorXml + children + "</p188:cm>";
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    // The type is a percent string ([MS-PPTX] 2.16.3.3); the number alone is what earlier versions of PowerSharp wrote.
    [TestMethod]
    [DataRow("0%", 0)]
    [DataRow("75%", 75)]
    [DataRow("33.5%", 34)]
    [DataRow("100%", 100)]
    [DataRow("75", 75)]
    [DataRow("101", 100)]
    [DataRow("much", null)]
    public void Read_Completion_IsInWholePercent(string text, int? expected)
    {
        using var loaded = new Loaded(List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.123Z\" complete=\"" + text + "\"", Body("Hello"))));

        Assert.AreEqual(expected, loaded.First.Complete);
    }

    [TestMethod]
    public void Read_CommentWithEveryAttribute_MapsThemAndThePosition()
    {
        string xml = List(Cm(
            "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" status=\"resolved\" created=\"2026-03-04T05:06:07.123Z\""
            + " startDate=\"2026-03-05T00:00:00.000Z\" dueDate=\"2026-03-06T12:30:00.500Z\" assignedTo=\"" + IdGrace + "\" complete=\"75%\" title=\"Fix the axis\"",
            "<p188:pos x=\"914400\" y=\"457200\" />" + Body("Hello")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(1, loaded.Count);
        Assert.AreEqual(1, loaded.Slide.Comments.Count);
        Comment comment = loaded.First;
        Assert.AreEqual(CommentStorage.Modern, comment.Storage);
        Assert.AreSame(loaded.Ada, comment.Author);
        Assert.AreEqual("Hello", comment.Text);
        Assert.AreEqual(CommentStatus.Resolved, comment.Status);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 4, 5, 6, 7, 123, TimeSpan.Zero), comment.Created);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 5, 0, 0, 0, TimeSpan.Zero), comment.StartDate);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 6, 12, 30, 0, 500, TimeSpan.Zero), comment.DueDate);
        Assert.AreEqual(IdGrace.Trim('{', '}').ToLowerInvariant(), comment.AssignedTo!.Trim('{', '}').ToLowerInvariant());
        Assert.AreEqual(75, comment.Complete);
        Assert.AreEqual("Fix the axis", comment.Title);
        Assert.AreEqual(new Point2D(new Length(914400), new Length(457200)), comment.Position);
        Assert.AreEqual(new Guid("11111111-aaaa-4bbb-8ccc-222222222222"), comment.ModernId);
        Assert.IsTrue(loaded.Ada.Comments.Contains(comment));
        Assert.IsNull(comment.RichBodyXml);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_CommentWithoutOptionalAttributes_HasTheDefaults()
    {
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("x")));

        using var loaded = new Loaded(xml);

        Comment comment = loaded.First;
        Assert.AreEqual(CommentStatus.Active, comment.Status);
        Assert.IsNull(comment.StartDate);
        Assert.IsNull(comment.DueDate);
        Assert.IsNull(comment.AssignedTo);
        Assert.IsNull(comment.Complete);
        Assert.IsNull(comment.Title);
        Assert.IsNull(comment.Position);
        Assert.AreEqual(0, comment.Replies.Count);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("active", CommentStatus.Active)]
    [DataRow("resolved", CommentStatus.Resolved)]
    [DataRow("closed", CommentStatus.Closed)]
    public void Read_StatusTokens_MapToTheStatus(string token, CommentStatus expected)
    {
        string xml = List(
            Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" status=\"" + token + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("x")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(expected, loaded.First.Status);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_UnknownStatusToken_IsActiveAndReportedPs2308()
    {
        string xml = List(
            Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" status=\"pending\" created=\"2026-03-04T05:06:07.000Z\"", Body("x")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(CommentStatus.Active, loaded.First.Status);
        loaded.Sink.AssertCodes("PS2308");
    }

    [TestMethod]
    public void Read_CreatedWithoutOffsetIsUtc_AndWithOffsetKeepsTheInstant()
    {
        string xml = List(
            Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.250\"", Body("a"))
            + Cm("id=\"" + IdSecond + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07+02:00\"", Body("b")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(new DateTimeOffset(2026, 3, 4, 5, 6, 7, 250, TimeSpan.Zero), loaded.Slide.Comments[0].Created);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 4, 3, 6, 7, TimeSpan.Zero), loaded.Slide.Comments[1].Created!.Value.ToUniversalTime());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_MissingOrInvalidCreated_IsNullAndReported()
    {
        string xml = List(
            Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\"", Body("a"))
            + Cm("id=\"" + IdSecond + "\" authorId=\"" + IdAda + "\" created=\"yesterday\"", Body("b")));

        using var loaded = new Loaded(xml);

        Assert.IsNull(loaded.Slide.Comments[0].Created);
        Assert.IsNull(loaded.Slide.Comments[1].Created);
        Assert.IsTrue(loaded.Sink.Codes.Contains("PS0410"));
        Assert.IsTrue(loaded.Sink.Codes.Contains("PS0416"));
    }

    [TestMethod]
    public void Read_Replies_AreCommentsOfTheParentInFileOrderWithTheirOwnAuthorStatusAndTime()
    {
        string xml = List(Cm(
            "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"",
            "<p188:replyLst>"
            + "<p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdGrace + "\" status=\"resolved\" created=\"2026-03-04T06:00:00.000Z\">" + Body("First reply") + "</p188:reply>"
            + "<p188:reply id=\"" + IdReply2 + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T07:00:00.000Z\">" + Body("Second reply") + "</p188:reply>"
            + "</p188:replyLst>"
            + Body("Question")));

        using var loaded = new Loaded(xml);

        Comment root = loaded.First;
        Assert.AreEqual("Question", root.Text);
        Assert.AreEqual(2, root.Replies.Count);
        Comment first = root.Replies[0];
        Assert.AreSame(root, first.Parent);
        Assert.AreEqual(CommentStorage.Modern, first.Storage);
        Assert.AreSame(loaded.Grace, first.Author);
        Assert.AreEqual("First reply", first.Text);
        Assert.AreEqual(CommentStatus.Resolved, first.Status);
        Assert.AreEqual(new DateTimeOffset(2026, 3, 4, 6, 0, 0, TimeSpan.Zero), first.Created);
        Assert.AreEqual(new Guid("55555555-aaaa-4bbb-8ccc-666666666666"), first.ModernId);
        Comment second = root.Replies[1];
        Assert.AreSame(loaded.Ada, second.Author);
        Assert.AreEqual("Second reply", second.Text);
        Assert.AreEqual(CommentStatus.Active, second.Status);
        Assert.AreEqual(1, loaded.Slide.Comments.Count, "replies are not top-level comments");
        Assert.IsTrue(loaded.Grace.Comments.Contains(first));
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ThePartIsAddedAfterTheCommentsTheSlideHas()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, _) = NewDeck();
        using (presentation)
        {
            Comment existing = slide.Comments.Add(ada, "legacy one", new CommentOptions { Storage = CommentStorage.Legacy });
            string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("modern")));
            var sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, new TestNode("part"), scope);

            int count = ModernCommentsMapper.Read(context, reader, slide, recorder);

            Assert.AreEqual(1, count);
            Assert.AreEqual(2, slide.Comments.Count);
            Assert.AreSame(existing, slide.Comments[0]);
            Assert.AreEqual(CommentStorage.Modern, slide.Comments[1].Storage);
            Assert.IsTrue(ModernCommentsMapper.HasComments(slide));
        }
    }

    [TestMethod]
    public void Read_PlainBodyOfSeveralParagraphs_IsTheTextWithLineFeedsAndKeepsNoXml()
    {
        string body = "<p188:txBody><a:bodyPr /><a:lstStyle />"
            + "<a:p><a:r><a:rPr lang=\"en-US\" dirty=\"0\" /><a:t>one </a:t></a:r><a:r><a:rPr lang=\"en-US\" /><a:t>and two</a:t></a:r></a:p>"
            + "<a:p><a:endParaRPr lang=\"en-US\" /></a:p>"
            + "<a:p><a:r><a:t>three</a:t></a:r></a:p>"
            + "</p188:txBody>";
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", body));

        using var loaded = new Loaded(xml);

        Assert.AreEqual("one and two\n\nthree", loaded.First.Text);
        Assert.IsNull(loaded.First.RichBodyXml);
    }

    [TestMethod]
    [DataRow("<a:p><a:r><a:rPr lang=\"en-US\" b=\"1\" /><a:t>bold</a:t></a:r></a:p>", "bold")]
    [DataRow("<a:p><a:r><a:rPr lang=\"de-DE\" /><a:t>bold</a:t></a:r></a:p>", "bold")]
    [DataRow("<a:p><a:pPr algn=\"ctr\" /><a:r><a:t>bold</a:t></a:r></a:p>", "bold")]
    [DataRow("<a:p><a:r><a:t>bo</a:t></a:r><a:br /><a:r><a:t>ld</a:t></a:r></a:p>", "bo\vld")]
    [DataRow("<a:p><a:fld id=\"{00000000-0000-0000-0000-000000000001}\" type=\"datetime1\"><a:t>1/2/2026</a:t></a:fld></a:p>", "1/2/2026")]
    [DataRow("<a:p><a:r><a:rPr lang=\"en-US\"><a:solidFill><a:srgbClr val=\"FF0000\" /></a:solidFill></a:rPr><a:t>bold</a:t></a:r></a:p>", "bold")]
    public void Read_RichBody_KeepsTheXmlAndTheText(string paragraph, string expectedText)
    {
        string body = "<p188:txBody><a:bodyPr /><a:lstStyle />" + paragraph + "</p188:txBody>";
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", body));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(expectedText, loaded.First.Text);
        Assert.IsNotNull(loaded.First.RichBodyXml);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void Read_BodyWithAttributesOnBodyPr_IsRich()
    {
        string body = "<p188:txBody><a:bodyPr wrap=\"none\" /><a:lstStyle /><a:p><a:r><a:t>x</a:t></a:r></a:p></p188:txBody>";
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", body));

        using var loaded = new Loaded(xml);

        Assert.IsNotNull(loaded.First.RichBodyXml);
        Assert.AreEqual("x", loaded.First.Text);
    }

    [TestMethod]
    public void Read_EscapedControlCharacterInText_IsDecoded()
    {
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("Bell_x0007_")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual("Bell\u0007", loaded.First.Text);
    }

    [TestMethod]
    public void Read_UnknownAuthor_CreatesOneAuthorNamedUnknownWithThatGuidAndReportsPs0707Once()
    {
        string xml = List(
            Cm("id=\"" + IdFirst + "\" authorId=\"" + IdUnknownAuthor + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("a"))
            + Cm("id=\"" + IdSecond + "\" authorId=\"" + IdUnknownAuthor + "\" created=\"2026-03-04T05:06:08.000Z\"", Body("b")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(3, loaded.Presentation.CommentAuthors.Count);
        CommentAuthor placeholder = loaded.Presentation.CommentAuthors[2];
        Assert.AreEqual("Unknown", placeholder.Name);
        Assert.AreEqual(new Guid("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee"), placeholder.ModernId);
        Assert.AreSame(placeholder, loaded.Slide.Comments[0].Author);
        Assert.AreSame(placeholder, loaded.Slide.Comments[1].Author);
        loaded.Sink.AssertCodes("PS0707");
    }

    [TestMethod]
    public void Read_MissingAuthorId_UsesOneUnknownAuthorWithAFreshGuid()
    {
        string xml = List(
            Cm("id=\"" + IdFirst + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("a"))
            + Cm("id=\"" + IdSecond + "\" created=\"2026-03-04T05:06:08.000Z\"", Body("b")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(3, loaded.Presentation.CommentAuthors.Count);
        CommentAuthor placeholder = loaded.Presentation.CommentAuthors[2];
        Assert.AreEqual("Unknown", placeholder.Name);
        Assert.IsNotNull(placeholder.ModernId);
        Assert.AreSame(placeholder, loaded.Slide.Comments[0].Author);
        Assert.AreSame(placeholder, loaded.Slide.Comments[1].Author);
        Assert.IsTrue(loaded.Sink.Codes.Contains("PS0410"));
        Assert.IsTrue(loaded.Sink.Codes.Contains("PS0707"));
    }

    [TestMethod]
    public void Read_MissingOrInvalidId_GivesTheCommentADistinctGuid()
    {
        string xml = List(
            Cm("authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("a"))
            + Cm("id=\"nope\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("b")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.IsNotNull(loaded.Slide.Comments[0].ModernId);
        Assert.IsNotNull(loaded.Slide.Comments[1].ModernId);
        Assert.AreNotEqual(loaded.Slide.Comments[0].ModernId, loaded.Slide.Comments[1].ModernId);
        Assert.IsTrue(loaded.Sink.Codes.Contains("PS0410"));
    }

    [TestMethod]
    public void Read_RepeatedGuid_GivesTheLaterCommentANewGuidAndReportsPs2109()
    {
        string xml = List(Cm(
            "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"",
            "<p188:replyLst><p188:reply id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:08.000Z\">" + Body("r") + "</p188:reply></p188:replyLst>" + Body("c")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(new Guid("11111111-aaaa-4bbb-8ccc-222222222222"), loaded.First.ModernId);
        Assert.IsNotNull(loaded.First.Replies[0].ModernId);
        Assert.AreNotEqual(loaded.First.ModernId, loaded.First.Replies[0].ModernId);
        loaded.Sink.AssertCodes("PS2109");
    }

    [TestMethod]
    public void Read_ARootThatIsNotTheCommentList_ReportsPs2108AndReadsNothing()
    {
        string xml = Declaration + "<p188:authorLst xmlns:p188=\"" + P188 + "\"><p188:author id=\"" + IdAda + "\" name=\"A\" /></p188:authorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Count);
        Assert.AreEqual(0, loaded.Slide.Comments.Count);
        loaded.Sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_ACommentListInTheLegacyNamespace_IsNotTheModernList()
    {
        string xml = Declaration + "<p:cmLst xmlns:p=\"" + P + "\" />";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Count);
        loaded.Sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_MoreCommentsThanTheLimit_FailsWithTheLimitCode()
    {
        string one = Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("a"));
        string reply = "<p188:replyLst><p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\">" + Body("r") + "</p188:reply></p188:replyLst>";
        string two = Cm("id=\"" + IdSecond + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", reply + Body("b"));

        // Three comments and replies together: the third is over the limit of two.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => new Loaded(List(one + two), ResourceLimits.Server with { MaxCommentsPerSlide = 2 }));

        Assert.AreEqual(LimitIds.MaxCommentsPerSlide, exception.LimitId);
    }

    [TestMethod]
    public void Read_RichBodiesLargerThanThePreservedLimit_FailWithTheLimitCode()
    {
        string body = "<p188:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:rPr b=\"1\" /><a:t>" + new string('x', 200) + "</a:t></a:r></a:p></p188:txBody>";
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", body));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => new Loaded(xml, ResourceLimits.Server with { MaxPreservedBytesPerPart = 100 }));

        Assert.AreEqual(LimitIds.MaxPreservedBytesPerPart, exception.LimitId);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_CommentsOfTheModel_AreTheExactPart()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, CommentAuthor grace) = NewDeck();
        using (presentation)
        {
            Comment comment = slide.Comments.AddLoaded(ada, "Line one\nLine two", CommentStorage.Modern, new DateTimeOffset(2026, 3, 4, 5, 6, 7, 123, TimeSpan.Zero), new Point2D(new Length(100), new Length(-200)));
            comment.ModernId = new Guid("11111111-aaaa-4bbb-8ccc-222222222222");
            comment.Status = CommentStatus.Resolved;
            comment.StartDate = new DateTimeOffset(2026, 3, 5, 0, 0, 0, TimeSpan.Zero);
            comment.DueDate = new DateTimeOffset(2026, 3, 6, 12, 30, 0, 500, TimeSpan.Zero);
            comment.AssignedTo = IdGrace;
            comment.Complete = 40;
            comment.Title = "Axis <fix>";
            Comment reply = comment.AddReply(grace, "Done", new DateTimeOffset(2026, 3, 4, 6, 0, 0, TimeSpan.Zero));
            reply.ModernId = new Guid("55555555-aaaa-4bbb-8ccc-666666666666");
            reply.Status = CommentStatus.Closed;

            string text = WritePart(slide, partNode: null);

            string expected = List(
                "<p188:cm id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" status=\"resolved\" created=\"2026-03-04T05:06:07.123Z\" startDate=\"2026-03-05T00:00:00.000Z\""
                + " dueDate=\"2026-03-06T12:30:00.500Z\" assignedTo=\"" + IdGrace + "\" complete=\"40%\" title=\"Axis &lt;fix&gt;\">"
                + SlideAnchorXml + "<p188:pos x=\"100\" y=\"-200\" />"
                + "<p188:replyLst>"
                + "<p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdGrace + "\" status=\"closed\" created=\"2026-03-04T06:00:00.000Z\">" + Body("Done") + "</p188:reply>"
                + "</p188:replyLst>"
                + "<p188:txBody><a:bodyPr /><a:lstStyle />"
                + "<a:p><a:r><a:rPr lang=\"en-US\" /><a:t>Line one</a:t></a:r></a:p>"
                + "<a:p><a:r><a:rPr lang=\"en-US\" /><a:t>Line two</a:t></a:r></a:p>"
                + "</p188:txBody>"
                + "</p188:cm>");
            Assert.AreEqual(expected, text);
        }
    }

    [TestMethod]
    public void Write_CreatedInAnotherOffset_IsWrittenInUtcWithMillisecondsAndZ()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, _) = NewDeck();
        using (presentation)
        {
            Comment comment = slide.Comments.AddLoaded(ada, "x", CommentStorage.Modern, new DateTimeOffset(2026, 12, 31, 23, 59, 59, 987, TimeSpan.FromHours(-5)), position: null);
            comment.ModernId = new Guid("11111111-aaaa-4bbb-8ccc-222222222222");

            string text = WritePart(slide, partNode: null);

            Assert.IsTrue(text.Contains("created=\"2027-01-01T04:59:59.987Z\"", StringComparison.Ordinal), text);
        }
    }

    [TestMethod]
    public void Write_ActiveStatusAndAbsentOptionalAttributes_AreLeftOut()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, _) = NewDeck();
        using (presentation)
        {
            Comment comment = slide.Comments.AddLoaded(ada, string.Empty, CommentStorage.Modern, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), position: null);
            comment.ModernId = new Guid("11111111-aaaa-4bbb-8ccc-222222222222");

            string text = WritePart(slide, partNode: null);

            string expected = List(
                "<p188:cm id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\">"
                + SlideAnchorXml + "<p188:txBody><a:bodyPr /><a:lstStyle /><a:p><a:endParaRPr lang=\"en-US\" /></a:p></p188:txBody>"
                + "</p188:cm>");
            Assert.AreEqual(expected, text);
        }
    }

    [TestMethod]
    public void Write_ACommentMadeByAdd_GetsBracedUpperCaseGuidsAndItsAuthorAModernId()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide slide = AddSlide(presentation);
        CommentAuthor legacyOnly = presentation.CommentAuthors.AddLoaded("Legacy", "L", 7, modernId: null, userId: null, providerId: null, 0);
        Comment comment = slide.Comments.Add(legacyOnly, "hi", new CommentOptions { Storage = CommentStorage.Modern, Created = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero) });

        string text = WritePart(slide, partNode: null);

        Assert.IsNotNull(comment.ModernId);
        Assert.IsNotNull(legacyOnly.ModernId);
        string id = "{" + comment.ModernId.Value.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant() + "}";
        string authorId = "{" + legacyOnly.ModernId.Value.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant() + "}";
        Assert.IsTrue(text.Contains("<p188:cm id=\"" + id + "\" authorId=\"" + authorId + "\"", StringComparison.Ordinal), text);
        Assert.IsTrue(text.Contains("<a:t>hi</a:t>", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void EnsureIds_GivesTheAuthorsOfTheCommentsAModernIdBeforeTheAuthorsPartIsWritten()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.AddLoaded("Legacy", "L", 7, modernId: null, userId: null, providerId: null, 0);
        Comment comment = slide.Comments.Add(author, "hi", new CommentOptions { Storage = CommentStorage.Modern });
        Comment reply = comment.AddReply(author, "re");

        ModernCommentsMapper.EnsureIds(slide);
        Guid? commentId = comment.ModernId;
        Guid? replyId = reply.ModernId;
        ModernCommentsMapper.EnsureIds(slide);

        Assert.IsNotNull(author.ModernId);
        Assert.IsNotNull(commentId);
        Assert.IsNotNull(replyId);
        Assert.AreNotEqual(commentId, replyId);
        Assert.AreEqual(commentId, comment.ModernId, "the call is idempotent");
    }

    [TestMethod]
    public void Write_OnlyModernCommentsAreWritten_AndHasCommentsSaysSo()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, _) = NewDeck();
        using (presentation)
        {
            _ = slide.Comments.Add(ada, "legacy", new CommentOptions { Storage = CommentStorage.Legacy });

            Assert.IsFalse(ModernCommentsMapper.HasComments(slide));
            Assert.AreEqual(Declaration + "<p188:cmLst xmlns:p188=\"" + P188 + "\" />", WritePart(slide, partNode: null));

            _ = slide.Comments.Add(ada, "modern", new CommentOptions { Storage = CommentStorage.Modern });

            Assert.IsTrue(ModernCommentsMapper.HasComments(slide));
            string text = WritePart(slide, partNode: null);
            Assert.IsTrue(text.Contains("<a:t>modern</a:t>", StringComparison.Ordinal), text);
            Assert.IsFalse(text.Contains("legacy", StringComparison.Ordinal), text);
        }
    }

    [TestMethod]
    public void Write_ACharacterThatXmlForbids_IsEscapedAndReadsBack()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, _) = NewDeck();
        using (presentation)
        {
            Comment comment = slide.Comments.AddLoaded(ada, "Bell\u0007", CommentStorage.Modern, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), position: null);
            comment.ModernId = new Guid("11111111-aaaa-4bbb-8ccc-222222222222");
            comment.Title = "T\u0007";

            string text = WritePart(slide, partNode: null);

            Assert.IsTrue(text.Contains("<a:t>Bell_x0007_</a:t>", StringComparison.Ordinal), text);
            Assert.IsTrue(text.Contains("title=\"T_x0007_\"", StringComparison.Ordinal), text);
            using var loaded = new Loaded(text);
            Assert.AreEqual("Bell\u0007", loaded.First.Text);
            Assert.AreEqual("T\u0007", loaded.First.Title);
        }
    }

    [TestMethod]
    public void Write_TextWithCarriageReturnsAndTrailingLineFeed_MakesOneParagraphPerLine()
    {
        (Presentation presentation, Slide slide, CommentAuthor ada, _) = NewDeck();
        using (presentation)
        {
            Comment comment = slide.Comments.AddLoaded(ada, "a\r\nb\n", CommentStorage.Modern, new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), position: null);
            comment.ModernId = new Guid("11111111-aaaa-4bbb-8ccc-222222222222");

            string text = WritePart(slide, partNode: null);

            string paragraphs = "<a:p><a:r><a:rPr lang=\"en-US\" /><a:t>a</a:t></a:r></a:p><a:p><a:r><a:rPr lang=\"en-US\" /><a:t>b</a:t></a:r></a:p><a:p><a:endParaRPr lang=\"en-US\" /></a:p>";
            Assert.IsTrue(text.Contains("<a:lstStyle />" + paragraphs + "</p188:txBody>", StringComparison.Ordinal), text);
        }
    }

    // ---- round trips and preservation -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_APartOfPowerPoint_IsWrittenBackByteForByte()
    {
        string xml = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" status=\"resolved\" created=\"2026-03-04T05:06:07.123Z\" startDate=\"2026-03-05T00:00:00.000Z\""
                + " dueDate=\"2026-03-06T12:30:00.500Z\" assignedTo=\"" + IdGrace + "\" complete=\"100%\" title=\"Fix\"",
                "<p188:pos x=\"914400\" y=\"457200\" />"
                + "<p188:replyLst>"
                + "<p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdGrace + "\" status=\"closed\" created=\"2026-03-04T06:00:00.000Z\">" + Body("One") + "</p188:reply>"
                + "<p188:reply id=\"" + IdReply2 + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T07:00:00.000Z\">" + Body("Two") + "</p188:reply>"
                + "</p188:replyLst>"
                + Body("Question"))
            + Cm("id=\"" + IdSecond + "\" authorId=\"" + IdGrace + "\" created=\"2026-03-05T05:06:07.000Z\"", Body("Another")));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.AreEqual(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_UnknownAttributesChildrenAndExtensionsOfCommentsAndReplies_AreKeptInPlace()
    {
        string anchor = "<pc:sldMkLst xmlns:pc=\"urn:test:pc\"><pc:docMk /><pc:sldMk cId=\"1\" sldId=\"256\" /></pc:sldMkLst>";
        string xml = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\" x:flag=\"1\"",
                anchor
                + "<p188:pos x=\"1\" y=\"2\" />"
                + "<x:afterPos>kept</x:afterPos>"
                + "<p188:replyLst>"
                + "<p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdGrace + "\" created=\"2026-03-04T06:00:00.000Z\" x:mark=\"r\">"
                + "<x:beforeBody />" + Body("Reply")
                + "<p188:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:replyExt /></p:ext></p188:extLst>"
                + "</p188:reply>"
                + "</p188:replyLst>"
                + Body("Root")
                + "<x:afterBody />"
                + "<p188:extLst>"
                + "<p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:one /></p:ext>"
                + "<p188:ext uri=\"{AAAAAAAA-0000-1111-2222-333333333333}\"><x:two /></p188:ext>"
                + "</p188:extLst>"
                + "<x:last />"),
            " xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"");

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.First.HasPreserved);
        Assert.IsTrue(loaded.First.Replies[0].HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownContentOfTheListItself_StaysBetweenTheComments()
    {
        string xml = List(
            "<x:before />"
            + Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("a"))
            + "<x:between />"
            + Cm("id=\"" + IdSecond + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("b"))
            + "<p188:extLst><p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:one /></p:ext></p188:extLst>",
            " xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\" x:version=\"2\"");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.IsTrue(loaded.PartNode.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AnEmptyExtensionListAndAnEmptyReplyList_AreDropped()
    {
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", "<p188:replyLst />" + Body("a") + "<p188:extLst />"));

        using var loaded = new Loaded(xml);

        Assert.IsFalse(loaded.First.HasPreserved);
        Assert.AreEqual(List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("a"))), loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_ASecondPositionBodyOrReplyList_IsKeptAsUnknownContent()
    {
        string xml = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"",
                "<p188:pos x=\"1\" y=\"2\" />" + Body("first") + "<p188:pos x=\"3\" y=\"4\" />"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual("first", loaded.First.Text);
        Assert.AreEqual(new Point2D(new Length(1), new Length(2)), loaded.First.Position);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void Write_ASetText_ReplacesTheRichBodyWithPlainParagraphs()
    {
        string rich = "<p188:txBody><a:bodyPr /><a:lstStyle /><a:p><a:r><a:rPr lang=\"en-US\" b=\"1\" /><a:t>bold</a:t></a:r></a:p></p188:txBody>";
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", rich));
        using var loaded = new Loaded(xml);
        Assert.IsNotNull(loaded.First.RichBodyXml);

        loaded.First.Text = "plain";

        Assert.IsNull(loaded.First.RichBodyXml);
        Assert.AreEqual(List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("plain"))), loaded.Write());
    }

    [TestMethod]
    public void Write_AfterTheModelChanged_WritesTheNewValuesAndKeepsWhatIsPreserved()
    {
        string xml = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\" title=\"old\" x:keep=\"yes\"",
                "<p188:pos x=\"1\" y=\"2\" />" + Body("text")
                + "<p188:extLst><p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:one /></p:ext></p188:extLst>"),
            " xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"");
        using var loaded = new Loaded(xml);

        loaded.First.Status = CommentStatus.Closed;
        loaded.First.Title = null;
        loaded.First.Position = null;
        loaded.First.Complete = 5;
        Comment reply = loaded.First.AddReply(loaded.Grace, "new reply", new DateTimeOffset(2026, 3, 9, 8, 7, 6, TimeSpan.Zero));
        reply.ModernId = new Guid("55555555-aaaa-4bbb-8ccc-666666666666");

        string expected = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" status=\"closed\" created=\"2026-03-04T05:06:07.000Z\" complete=\"5%\" x:keep=\"yes\"",
                "<p188:replyLst><p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdGrace + "\" created=\"2026-03-09T08:07:06.000Z\">" + Body("new reply") + "</p188:reply></p188:replyLst>"
                + Body("text")
                + "<p188:extLst><p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:one /></p:ext></p188:extLst>"),
            " xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"");
        AssertSameXml(expected, loaded.Write());
    }

    [TestMethod]
    public void Write_APreservedChildBehindAKnownChildThatIsNoLongerThere_IsStillWritten()
    {
        string xml = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"",
                "<p188:pos x=\"1\" y=\"2\" />" + Body("text") + "<x:tail />"),
            " xmlns:x=\"" + X + "\"");
        using var loaded = new Loaded(xml);

        loaded.First.Position = null;

        string expected = List(
            Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", Body("text") + "<x:tail />"),
            " xmlns:x=\"" + X + "\"");
        AssertSameXml(expected, loaded.Write());
    }

    [TestMethod]
    public void Write_AddingAndRemovingReplies_DoesNotMoveThePreservedChildren()
    {
        string anchor = "<x:anchor />";
        string xml = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"",
                anchor + "<p188:pos x=\"1\" y=\"2\" />" + Body("text") + "<x:tail />"),
            " xmlns:x=\"" + X + "\"");
        using var loaded = new Loaded(xml);

        Comment reply = loaded.First.AddReply(loaded.Grace, "r", new DateTimeOffset(2026, 3, 9, 8, 7, 6, TimeSpan.Zero));
        reply.ModernId = new Guid("55555555-aaaa-4bbb-8ccc-666666666666");
        string withReply = loaded.Write();
        reply.Remove();
        string withoutReply = loaded.Write();

        string expectedWith = List(
            Cm(
                "id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"",
                anchor + "<p188:pos x=\"1\" y=\"2\" />"
                + "<p188:replyLst><p188:reply id=\"" + IdReply1 + "\" authorId=\"" + IdGrace + "\" created=\"2026-03-09T08:07:06.000Z\">" + Body("r") + "</p188:reply></p188:replyLst>"
                + Body("text") + "<x:tail />"),
            " xmlns:x=\"" + X + "\"");
        AssertSameXml(expectedWith, withReply);
        AssertSameXml(xml, withoutReply);
    }

    [TestMethod]
    public void Read_EmptyBodyElement_IsAnEmptyTextWithNoXml()
    {
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", "<p188:txBody />"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(string.Empty, loaded.First.Text);
        Assert.IsNull(loaded.First.RichBodyXml);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_CommentWithoutABody_HasEmptyTextAndIsWrittenWithOne()
    {
        string xml = List(Cm("id=\"" + IdFirst + "\" authorId=\"" + IdAda + "\" created=\"2026-03-04T05:06:07.000Z\"", string.Empty));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(string.Empty, loaded.First.Text);
        Assert.IsTrue(loaded.Write().Contains("<a:p><a:endParaRPr lang=\"en-US\" /></a:p>", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RoundTrip_TheGuidsOfTheFile_ArePreservedInBracesAndUpperCase()
    {
        string xml = List(Cm("id=\"0a0b0c0d-1111-4222-8333-444455556666\" authorId=\"0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d\" created=\"2026-03-04T05:06:07.000Z\"", Body("a")));

        using var loaded = new Loaded(xml);

        string text = loaded.Write();
        Assert.IsTrue(text.Contains("id=\"{0A0B0C0D-1111-4222-8333-444455556666}\" authorId=\"" + IdAda + "\"", StringComparison.Ordinal), text);
    }
}
