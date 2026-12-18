// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
/// Tests of the legacy comments part of a slide (<see cref="LegacyCommentsMapper"/>, T07.16.02, SR-DOM-042 to SR-DOM-044, FR-DOM-175): the <c>p:cm</c> comments of
/// <c>p:cmLst</c> with their positions in eighth points, the <c>dt</c> time with the offset that <c>timeZoneBias</c> gives, the replies of <c>p15:threadingInfo</c>, the
/// repairs for unknown authors and repeated indexes, and what the model does not know. The documents and the expected values are written by hand from ECMA-376 Part 1
/// section 19.4.1 and [MS-PPTX] 2.2.10: one eighth point is 1/576 inch, that is 1,587.5 EMU, and one point is 12,700 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-042")]
[Requirement("SR-DOM-043")]
[Requirement("SR-DOM-044")]
[Requirement("FR-DOM-175")]
public sealed class LegacyCommentsMapperTests
{
    private const string PartName = "/ppt/comments/comment1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string X = "urn:test:x";
    private const string ThreadingUri = "{C676402C-5697-4E1C-873F-D02D1690AC5C}";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    // p15 joins the understood namespaces of the reader at M4 (spec 06); here the reader of a deck of that milestone is used.
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default.With(P15) };

    private static readonly Guid s_seed = new("5d0c2c7e-81f0-4b1a-9f55-3f3f0a6c7d12");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // One read of one part into the first slide of a new presentation whose authors 0 (Ada) and 1 (Grace) exist: what was read, kept and reported.
    private sealed class Loaded : IDisposable
    {
        public Loaded(string xml, bool authors = true)
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            if (authors)
            {
                _ = Presentation.CommentAuthors.AddLoaded("Ada Lovelace", "AL", 0, null, null, null, 0);
                _ = Presentation.CommentAuthors.AddLoaded("Grace Hopper", "GH", 1, null, null, null, 1);
            }

            Slide = AddSlide(Presentation);
            Sink = new RecordingDiagnosticsSink();
            PartNode = new TestNode("comments part");
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            Count = LegacyCommentsMapper.Read(context, reader, Slide, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public TestNode PartNode { get; }

        public int Count { get; }

        public SlideCommentCollection Comments => Slide.Comments;

        public CommentAuthor Ada => Presentation.CommentAuthors[0];

        public CommentAuthor Grace => Presentation.CommentAuthors[1];

        public string Write()
        {
            return WritePart(Slide, PartNode);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static string WritePart(Slide slide, ModelNode? partNode)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope);
            LegacyCommentsMapper.Write(writer, emitter, slide, partNode);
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
        XElement root = XDocument.Parse(xml).Root!;
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    private static string List(string content, string extraNamespaces = "")
    {
        return Declaration + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\"" + extraNamespaces + ">" + content + "</p:cmLst>";
    }

    private static string Comment(int authorId, string? dt, int idx, string text, string pos = "<p:pos x=\"0\" y=\"0\"/>", string extension = "")
    {
        return "<p:cm authorId=\"" + authorId + "\"" + (dt is null ? string.Empty : " dt=\"" + dt + "\"") + " idx=\"" + idx + "\">"
            + pos + "<p:text>" + text + "</p:text>" + extension + "</p:cm>";
    }

    private static string Threading(int? bias, int? parentAuthor = null, int? parentIdx = null)
    {
        string biasText = bias is { } value ? " timeZoneBias=\"" + value + "\"" : string.Empty;
        string parent = parentAuthor is null ? string.Empty : "<p15:parentCm authorId=\"" + parentAuthor + "\" idx=\"" + parentIdx + "\"/>";
        string element = parent.Length == 0 ? "<p15:threadingInfo" + biasText + "/>" : "<p15:threadingInfo" + biasText + ">" + parent + "</p15:threadingInfo>";
        return "<p:extLst><p:ext uri=\"" + ThreadingUri + "\">" + element + "</p:ext></p:extLst>";
    }

    private static void AssertInstant(DateTimeOffset expected, DateTimeOffset? actual)
    {
        Assert.IsNotNull(actual);
        Assert.AreEqual(expected.UtcDateTime, actual.Value.UtcDateTime);
        Assert.AreEqual(expected.Offset, actual.Value.Offset);
    }

    private static DateTimeOffset At(int hour, int minute, int second, int offsetMinutes)
    {
        return new DateTimeOffset(2012, 2, 14, hour, minute, second, TimeSpan.FromMinutes(offsetMinutes));
    }

    // ---- reading: comments and positions ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_CommentsAndTheirReplies_AreThreadedByTheParentOfTheThreadingInfo()
    {
        string xml = List(
            Comment(0, "2012-02-14T10:23:36.000", 1, "First", "<p:pos x=\"10\" y=\"20\"/>", Threading(-120))
            + Comment(1, "2012-02-14T11:00:00.000", 1, "Reply", "<p:pos x=\"10\" y=\"20\"/>", Threading(-120, 0, 1))
            + Comment(0, "2012-02-14T12:00:00.000", 2, "Second", "<p:pos x=\"0\" y=\"0\"/>", Threading(-120)));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(3, loaded.Count);
        Assert.AreEqual(2, loaded.Comments.Count);
        Comment first = loaded.Comments[0];
        Comment second = loaded.Comments[1];
        Assert.AreEqual("First", first.Text);
        Assert.AreSame(loaded.Ada, first.Author);
        Assert.AreEqual(CommentStorage.Legacy, first.Storage);
        Assert.AreEqual(1u, first.LegacyIdx);
        Assert.IsNull(first.Parent);
        Assert.AreEqual(1, first.Replies.Count);
        Comment reply = first.Replies[0];
        Assert.AreEqual("Reply", reply.Text);
        Assert.AreSame(loaded.Grace, reply.Author);
        Assert.AreSame(first, reply.Parent);
        Assert.AreEqual(CommentStorage.Legacy, reply.Storage);
        Assert.AreEqual(1u, reply.LegacyIdx);
        Assert.AreEqual("Second", second.Text);
        Assert.AreEqual(2u, second.LegacyIdx);
        Assert.AreEqual(0, second.Replies.Count);

        // Ref numbers follow the document: the comment, its reply, the next comment.
        Assert.AreEqual(1, first.RefNumber);
        Assert.AreEqual(2, reply.RefNumber);
        Assert.AreEqual(3, second.RefNumber);
        CollectionAssert.AreEqual(new[] { first, reply, second }, loaded.Presentation.EnumerateComments().ToArray());
        CollectionAssert.AreEqual(new[] { first, second }, loaded.Ada.Comments.ToArray());
        CollectionAssert.AreEqual(new[] { reply }, loaded.Grace.Comments.ToArray());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_PositionsInEighthPoints_AreExactLengths()
    {
        string xml = List(
            Comment(0, null, 1, "a", "<p:pos x=\"8\" y=\"16\"/>")
            + Comment(0, null, 2, "b", "<p:pos x=\"1\" y=\"3\"/>")
            + Comment(0, null, 3, "c", "<p:pos x=\"-8\" y=\"576\"/>"));

        using var loaded = new Loaded(xml);

        // 8 eighth points are one point (12,700 EMU); 1 is 1,587.5 EMU and 3 are 4,762.5 EMU, which round half away from zero; 576 are one inch (914,400 EMU).
        Assert.AreEqual(new Point2D(new Length(12_700), new Length(25_400)), loaded.Comments[0].Position);
        Assert.AreEqual(new Point2D(new Length(1_588), new Length(4_763)), loaded.Comments[1].Position);
        Assert.AreEqual(new Point2D(new Length(-12_700), new Length(914_400)), loaded.Comments[2].Position);
    }

    [TestMethod]
    public void Read_MissingPosition_LeavesNoPosition_AndMissingCoordinatesReadAsZeroWithPs0410()
    {
        string xml = List(
            "<p:cm authorId=\"0\" idx=\"1\"><p:text>none</p:text></p:cm>"
            + "<p:cm authorId=\"0\" idx=\"2\"><p:pos x=\"8\"/><p:text>half</p:text></p:cm>");

        using var loaded = new Loaded(xml);

        Assert.IsNull(loaded.Comments[0].Position);
        Assert.AreEqual(new Point2D(new Length(12_700), Length.Zero), loaded.Comments[1].Position);
        loaded.Sink.AssertCodes("PS0410");
    }

    [TestMethod]
    public void Read_TextWithEscapesAndNoText_IsDecodedOrEmpty()
    {
        string xml = List(
            Comment(0, null, 1, "a_x0007_b&#xD;&#xA;c &amp; d")
            + "<p:cm authorId=\"0\" idx=\"2\"><p:pos x=\"0\" y=\"0\"/></p:cm>"
            + Comment(0, null, 3, string.Empty));

        using var loaded = new Loaded(xml);

        Assert.AreEqual("a\u0007b\r\nc & d", loaded.Comments[0].Text);
        Assert.AreEqual(string.Empty, loaded.Comments[1].Text);
        Assert.AreEqual(string.Empty, loaded.Comments[2].Text);
    }

    [TestMethod]
    public void Read_ARootThatIsNotTheCommentList_ReportsPs2108AndReadsNothing()
    {
        string xml = Declaration + "<p:cmAuthorLst xmlns:p=\"" + P + "\"><p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\"/></p:cmAuthorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Count);
        Assert.AreEqual(0, loaded.Comments.Count);
        loaded.Sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_AnEmptyList_ReadsNoComment()
    {
        using var loaded = new Loaded(Declaration + "<p:cmLst xmlns:p=\"" + P + "\"/>");

        Assert.AreEqual(0, loaded.Count);
        loaded.Sink.AssertNone();
    }

    // ---- reading: the time (SR-DOM-044) ------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_TimeWithoutOffset_TakesTheNegatedTimeZoneBias()
    {
        // The bias is minutes west of UTC: -120 is UTC+02:00, 480 is UTC-08:00 and 0 is UTC.
        string xml = List(
            Comment(0, "2012-02-14T10:23:36.000", 1, "east", extension: Threading(-120))
            + Comment(0, "2012-02-14T10:23:36", 2, "west", extension: Threading(480))
            + Comment(0, "2012-02-14T10:23:36.000", 3, "utc", extension: Threading(0))
            + Comment(0, "2012-02-14T10:23:36.000", 4, "half", extension: Threading(-330)));

        using var loaded = new Loaded(xml);

        AssertInstant(At(10, 23, 36, 120), loaded.Comments[0].Created);
        Assert.AreEqual(new DateTime(2012, 2, 14, 8, 23, 36, DateTimeKind.Utc), loaded.Comments[0].Created!.Value.UtcDateTime);
        AssertInstant(At(10, 23, 36, -480), loaded.Comments[1].Created);
        Assert.AreEqual(new DateTime(2012, 2, 14, 18, 23, 36, DateTimeKind.Utc), loaded.Comments[1].Created!.Value.UtcDateTime);
        AssertInstant(At(10, 23, 36, 0), loaded.Comments[2].Created);
        AssertInstant(At(10, 23, 36, 330), loaded.Comments[3].Created);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_TimeWithAnOffset_KeepsItAndIgnoresTheBias()
    {
        string xml = List(
            Comment(0, "2012-02-14T10:23:36Z", 1, "z", extension: Threading(300))
            + Comment(0, "2012-02-14T10:23:36+01:00", 2, "plus", extension: Threading(300))
            + Comment(0, "2012-02-14T10:23:36.5-03:30", 3, "minus"));

        using var loaded = new Loaded(xml);

        AssertInstant(At(10, 23, 36, 0), loaded.Comments[0].Created);
        AssertInstant(At(10, 23, 36, 60), loaded.Comments[1].Created);
        Assert.AreEqual(At(10, 23, 36, -210).AddMilliseconds(500).UtcDateTime, loaded.Comments[2].Created!.Value.UtcDateTime);
        Assert.AreEqual(TimeSpan.FromMinutes(-210), loaded.Comments[2].Created!.Value.Offset);
    }

    [TestMethod]
    public void Read_TimeWithoutOffsetAndWithoutBias_IsLocalTimeAtOffsetZero()
    {
        using var loaded = new Loaded(List(Comment(0, "2012-02-14T10:23:36.000", 1, "floating") + Comment(0, null, 2, "none")));

        AssertInstant(At(10, 23, 36, 0), loaded.Comments[0].Created);
        Assert.IsNull(loaded.Comments[1].Created);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_TimeThatTheBiasWouldPushOutOfRange_StaysAtOffsetZero()
    {
        // 0001-01-01T00:00 at UTC+01:00 would be before the first instant of a DateTimeOffset.
        using var loaded = new Loaded(List(Comment(0, "0001-01-01T00:00:00", 1, "edge", extension: Threading(-60))));

        Assert.AreEqual(new DateTimeOffset(1, 1, 1, 0, 0, 0, TimeSpan.Zero), loaded.Comments[0].Created);
    }

    [TestMethod]
    public void Read_ABiasBeyondFourteenHours_IsClampedWithPs0411()
    {
        using var loaded = new Loaded(List(Comment(0, "2012-02-14T10:23:36", 1, "wide", extension: Threading(-900))));

        AssertInstant(At(10, 23, 36, 840), loaded.Comments[0].Created);
        loaded.Sink.AssertCodes("PS0411");
    }

    [TestMethod]
    public void Read_ATimeThatIsNoDateTime_IsReportedAndLeftOut()
    {
        using var loaded = new Loaded(List(Comment(0, "yesterday", 1, "bad")));

        Assert.IsNull(loaded.Comments[0].Created);
        loaded.Sink.AssertCodes("PS0416");
    }

    // ---- reading: replies -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_AReplyToAReply_IsAttachedToTheTopLevelComment()
    {
        string xml = List(
            Comment(0, null, 1, "root")
            + Comment(1, null, 1, "reply", extension: Threading(null, 0, 1))
            + Comment(0, null, 2, "reply to the reply", extension: Threading(null, 1, 1)));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(1, loaded.Comments.Count);
        Comment root = loaded.Comments[0];
        Assert.AreEqual(2, root.Replies.Count);
        Assert.AreEqual("reply", root.Replies[0].Text);
        Assert.AreEqual("reply to the reply", root.Replies[1].Text);
        Assert.AreSame(root, root.Replies[1].Parent);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_AReplyThatComesBeforeItsParent_IsAttachedOnceTheParentExists()
    {
        string xml = List(
            Comment(1, null, 1, "reply", extension: Threading(null, 0, 1))
            + Comment(0, null, 1, "root"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(1, loaded.Comments.Count);
        Assert.AreEqual("root", loaded.Comments[0].Text);
        Assert.AreEqual("reply", loaded.Comments[0].Replies.Single().Text);
        Assert.AreEqual(2, loaded.Count);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_AReplyWithoutAParent_OrWithItselfAsTheParent_BecomesATopLevelCommentWithPs0410()
    {
        string xml = List(
            Comment(0, null, 1, "lost", extension: Threading(null, 0, 77))
            + Comment(1, null, 1, "self", extension: Threading(null, 1, 1)));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Comments.Count);
        Assert.AreEqual("lost", loaded.Comments[0].Text);
        Assert.AreEqual("self", loaded.Comments[1].Text);
        loaded.Sink.AssertCodes("PS0410", "PS0410");
    }

    [TestMethod]
    public void Read_AParentCmWithoutItsKeys_IsReportedAndTheCommentStaysTopLevel()
    {
        string xml = List(
            Comment(0, null, 1, "root")
            + Comment(1, null, 1, "broken", extension: "<p:extLst><p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo><p15:parentCm authorId=\"0\"/></p15:threadingInfo></p:ext></p:extLst>"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Comments.Count);
        loaded.Sink.AssertCodes("PS0410");
    }

    // ---- reading: repairs -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_AnUnknownAuthor_CreatesOnePlaceholderWithTheNamedIdAndReportsPs0707Once()
    {
        string xml = List(
            Comment(9, null, 1, "one")
            + Comment(9, null, 2, "two")
            + Comment(0, null, 1, "known"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(3, loaded.Presentation.CommentAuthors.Count);
        CommentAuthor placeholder = loaded.Presentation.CommentAuthors[2];
        Assert.AreEqual("Unknown", placeholder.Name);
        Assert.AreEqual(string.Empty, placeholder.Initials);
        Assert.AreEqual(9u, placeholder.LegacyId);
        Assert.IsNull(placeholder.UserId);
        Assert.AreSame(placeholder, loaded.Comments[0].Author);
        Assert.AreSame(placeholder, loaded.Comments[1].Author);
        Assert.AreSame(loaded.Ada, loaded.Comments[2].Author);
        Assert.AreEqual(1u, loaded.Comments[0].LegacyIdx);
        Assert.AreEqual(2u, loaded.Comments[1].LegacyIdx);
        loaded.Sink.AssertCodes("PS0707");
    }

    [TestMethod]
    public void Read_NoAuthorsAtAll_EveryCommentGetsAPlaceholder()
    {
        using var loaded = new Loaded(List(Comment(0, null, 1, "a") + Comment(1, null, 1, "b") + Comment(0, null, 2, "c")), authors: false);

        Assert.AreEqual(2, loaded.Presentation.CommentAuthors.Count);
        Assert.AreEqual(0u, loaded.Presentation.CommentAuthors[0].LegacyId);
        Assert.AreEqual(1u, loaded.Presentation.CommentAuthors[1].LegacyId);
        Assert.AreSame(loaded.Presentation.CommentAuthors[0], loaded.Comments[2].Author);
        Assert.AreEqual(2, loaded.Sink.With("PS0707").Count);
    }

    [TestMethod]
    public void Read_AMissingAuthorId_UsesAPlaceholderWithAFreeIdAndReportsPs0410()
    {
        using var loaded = new Loaded(List("<p:cm idx=\"1\"><p:pos x=\"0\" y=\"0\"/><p:text>a</p:text></p:cm><p:cm idx=\"2\"><p:pos x=\"0\" y=\"0\"/><p:text>b</p:text></p:cm>"));

        Assert.AreEqual(3, loaded.Presentation.CommentAuthors.Count);
        CommentAuthor placeholder = loaded.Presentation.CommentAuthors[2];
        Assert.AreEqual("Unknown", placeholder.Name);
        Assert.AreEqual(2u, placeholder.LegacyId);
        Assert.AreSame(placeholder, loaded.Comments[0].Author);
        Assert.AreSame(placeholder, loaded.Comments[1].Author);
        loaded.Sink.AssertCodesInAnyOrder("PS0410", "PS0707");
    }

    [TestMethod]
    public void Read_RepeatedIndexes_AreRenumberedAndTheFirstCommentKeepsIt()
    {
        string xml = List(
            Comment(0, null, 1, "first")
            + Comment(0, null, 1, "again")
            + Comment(0, null, 5, "five")
            + Comment(1, null, 1, "grace")
            + Comment(1, null, 2, "answer", extension: Threading(null, 0, 1)));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(1u, loaded.Comments[0].LegacyIdx);
        Assert.AreEqual(2u, loaded.Comments[1].LegacyIdx);
        Assert.AreEqual(5u, loaded.Comments[2].LegacyIdx);
        Assert.AreEqual(1u, loaded.Comments[3].LegacyIdx);

        // The parent index 1 of author 0 is the first comment that had it.
        Assert.AreEqual("answer", loaded.Comments[0].Replies.Single().Text);
        Assert.AreEqual(5u, loaded.Ada.LegacyIndexes.LastIdx);
        loaded.Sink.AssertCodes("PS0708");

        // A new index follows the largest used.
        Assert.AreEqual(6u, loaded.Ada.LegacyIndexes.Allocate());
    }

    [TestMethod]
    public void Read_AMissingIndex_GetsTheNextFreeOneWithPs0410()
    {
        using var loaded = new Loaded(List(Comment(0, null, 3, "three") + "<p:cm authorId=\"0\"><p:pos x=\"0\" y=\"0\"/><p:text>none</p:text></p:cm>"));

        Assert.AreEqual(3u, loaded.Comments[0].LegacyIdx);
        Assert.AreEqual(4u, loaded.Comments[1].LegacyIdx);
        loaded.Sink.AssertCodes("PS0410");
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_CommentsAndRepliesOfTheModel_AreTheExactPart()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada Lovelace", "AL");
        CommentAuthor grace = presentation.CommentAuthors.Add("Grace Hopper", "GH");
        Slide slide = AddSlide(presentation);
        Comment first = slide.Comments.Add(
            ada,
            "Check <this> & that",
            new CommentOptions
            {
                Storage = CommentStorage.Legacy,
                Created = new DateTimeOffset(2026, 12, 11, 9, 30, 15, 250, TimeSpan.FromHours(1)),
                Position = new Point2D(new Length(12_700), new Length(25_400)),
            });
        _ = first.AddReply(grace, "Agreed", new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        _ = slide.Comments.Add(ada, "Later", new CommentOptions { Storage = CommentStorage.Legacy, Created = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero) });

        string text = WritePart(slide, partNode: null);

        string expected = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cm authorId=\"0\" dt=\"2026-12-11T08:30:15.250Z\" idx=\"1\"><p:pos x=\"8\" y=\"16\" /><p:text>Check &lt;this&gt; &amp; that</p:text></p:cm>"
            + "<p:cm authorId=\"1\" dt=\"2026-12-11T09:00:00.000Z\" idx=\"1\"><p:pos x=\"0\" y=\"0\" /><p:text>Agreed</p:text>"
            + "<p:extLst><p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo><p15:parentCm authorId=\"0\" idx=\"1\" /></p15:threadingInfo></p:ext></p:extLst></p:cm>"
            + "<p:cm authorId=\"0\" dt=\"2026-12-12T00:00:00.000Z\" idx=\"2\"><p:pos x=\"0\" y=\"0\" /><p:text>Later</p:text></p:cm>"
            + "</p:cmLst>";
        Assert.AreEqual(expected, text);
        Assert.AreEqual(2u, ada.LegacyIndexes.LastIdx);
        Assert.AreEqual(1u, grace.LegacyIndexes.LastIdx);
    }

    [TestMethod]
    public void Write_ModernCommentsAndAnEmptySlide_AreLeftOut()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Slide slide = AddSlide(presentation);
        Assert.IsFalse(LegacyCommentsMapper.HasComments(slide));
        _ = slide.Comments.Add(ada, "modern", new CommentOptions { Storage = CommentStorage.Modern });

        Assert.IsFalse(LegacyCommentsMapper.HasComments(slide));
        Assert.AreEqual(Declaration + "<p:cmLst xmlns:p=\"" + P + "\" />", WritePart(slide, partNode: null));
        _ = slide.Comments.Add(ada, "legacy", new CommentOptions { Storage = CommentStorage.Legacy });
        Assert.IsTrue(LegacyCommentsMapper.HasComments(slide));
        Assert.IsFalse(WritePart(slide, partNode: null).Contains("modern", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Write_ACommentWithoutATime_OmitsDt()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Slide slide = AddSlide(presentation);
        Comment comment = slide.Comments.Add(ada, "t", new CommentOptions { Storage = CommentStorage.Legacy });
        comment.Created = null;

        string text = WritePart(slide, partNode: null);

        Assert.IsTrue(text.Contains("<p:cm authorId=\"0\" idx=\"1\">", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void Write_SubMillisecondTimes_AreTruncatedToMillisecondsInUtc()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Slide slide = AddSlide(presentation);
        _ = slide.Comments.Add(
            ada,
            "t",
            new CommentOptions { Storage = CommentStorage.Legacy, Created = new DateTimeOffset(2026, 1, 2, 23, 30, 0, TimeSpan.FromHours(-5)).AddTicks(9_999) });

        Assert.IsTrue(WritePart(slide, partNode: null).Contains("dt=\"2026-01-03T04:30:00.000Z\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Write_LegacyCommentsWithoutKeys_GetTheAuthorIdAndTheNextIndexInDocumentOrder()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor modernOnly = presentation.CommentAuthors.AddLoaded("Modern", "M", legacyId: null, Guid.NewGuid(), "u", "p", 0);
        Slide slide = AddSlide(presentation);
        Comment first = slide.Comments.AddLoaded(modernOnly, "a", CommentStorage.Legacy, null, null);
        Comment second = slide.Comments.AddLoaded(modernOnly, "b", CommentStorage.Legacy, null, null);

        Assert.AreEqual(2, LegacyCommentsMapper.EnsureLegacyKeys(presentation));

        Assert.AreEqual(0u, modernOnly.LegacyId);
        Assert.AreEqual(1u, first.LegacyIdx);
        Assert.AreEqual(2u, second.LegacyIdx);
        Assert.AreEqual(0, LegacyCommentsMapper.EnsureLegacyKeys(presentation));
        string text = WritePart(slide, partNode: null);
        Assert.IsTrue(text.Contains("<p:cm authorId=\"0\" idx=\"2\">", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void Write_AnUnchangedText_ReadsBackSoThatAControlCharacterAndALineBreakSurvive()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Slide slide = AddSlide(presentation);
        _ = slide.Comments.Add(ada, "bell\u0007 line1\nline2\r\nline3 _x0041_", new CommentOptions { Storage = CommentStorage.Legacy });
        string text = WritePart(slide, partNode: null);

        Assert.IsTrue(text.Contains("bell_x0007_", StringComparison.Ordinal), text);
        using var loaded = new Loaded(text, authors: false);

        Assert.AreEqual("bell\u0007 line1\nline2\r\nline3 _x0041_", loaded.Comments[0].Text);
    }

    // ---- round trips ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_ACommentPartOfPowerPoint_IsWrittenBackByteForByte()
    {
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cm authorId=\"0\" dt=\"2012-02-14T10:23:36.000\" idx=\"1\"><p:pos x=\"10\" y=\"20\" /><p:text>Plain</p:text>"
            + "<p:extLst><p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo timeZoneBias=\"-120\" /></p:ext></p:extLst></p:cm>"
            + "<p:cm authorId=\"1\" dt=\"2012-02-14T10:30:00.000\" idx=\"1\"><p:pos x=\"10\" y=\"20\" /><p:text>Reply</p:text>"
            + "<p:extLst><p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo timeZoneBias=\"-120\"><p15:parentCm authorId=\"0\" idx=\"1\" /></p15:threadingInfo></p:ext></p:extLst></p:cm>"
            + "<p:cm authorId=\"0\" dt=\"2012-02-14T08:00:00Z\" idx=\"2\"><p:pos x=\"-1\" y=\"576\" /><p:text>Utc</p:text></p:cm>"
            + "<p:cm authorId=\"1\" dt=\"2012-02-14T08:00:00\" idx=\"2\"><p:pos x=\"0\" y=\"0\" /><p:text>Floating</p:text></p:cm>"
            + "<p:cm authorId=\"1\" idx=\"3\"><p:pos x=\"0\" y=\"0\" /><p:text /></p:cm>"
            + "</p:cmLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_TheTimeOfAnUnchangedComment_KeepsItsLexicalForm()
    {
        // 36.0 and 36 and an offset form are all the same instant as their normal forms, but the file keeps what it had while the comment is unchanged.
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\">"
            + "<p:cm authorId=\"0\" dt=\"2012-02-14T10:23:36.0+05:30\" idx=\"1\"><p:pos x=\"0\" y=\"0\" /><p:text>a</p:text></p:cm>"
            + "<p:cm authorId=\"0\" dt=\"2012-02-14T10:23\" idx=\"2\"><p:pos x=\"0\" y=\"0\" /><p:text>b</p:text></p:cm>"
            + "</p:cmLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(xml, loaded.Write());
    }

    [TestMethod]
    public void Write_AfterTheTimeChanged_WritesUtcAndDropsTheBias()
    {
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cm authorId=\"0\" dt=\"2012-02-14T10:23:36.000\" idx=\"1\"><p:pos x=\"0\" y=\"0\" /><p:text>a</p:text>"
            + "<p:extLst><p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo timeZoneBias=\"-120\" /></p:ext></p:extLst></p:cm>"
            + "</p:cmLst>";
        using var loaded = new Loaded(xml);

        loaded.Comments[0].Created = new DateTimeOffset(2020, 5, 6, 7, 8, 9, TimeSpan.FromHours(2));

        string text = loaded.Write();
        Assert.IsTrue(text.Contains("dt=\"2020-05-06T05:08:09.000Z\"", StringComparison.Ordinal), text);
        Assert.IsFalse(text.Contains("timeZoneBias", StringComparison.Ordinal), text);
        Assert.IsFalse(text.Contains("extLst", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void Write_AfterTheModelChanged_WritesTheNewValues()
    {
        string xml = List(Comment(0, "2012-02-14T10:23:36Z", 1, "old", "<p:pos x=\"8\" y=\"8\"/>"));
        using var loaded = new Loaded(xml);
        Comment comment = loaded.Comments[0];

        comment.Text = "new text";
        comment.Position = new Point2D(new Length(25_400), new Length(38_100));
        Comment reply = comment.AddReply(loaded.Grace, "added", At(12, 0, 0, 0));

        string text = loaded.Write();
        Assert.IsTrue(text.Contains("<p:pos x=\"16\" y=\"24\" /><p:text>new text</p:text>", StringComparison.Ordinal), text);
        Assert.IsTrue(text.Contains("dt=\"2012-02-14T10:23:36Z\"", StringComparison.Ordinal), text);

        // The reply is a reply of the first comment: parentCm names its author and index.
        Assert.IsTrue(text.Contains("<p15:parentCm authorId=\"0\" idx=\"1\" />", StringComparison.Ordinal), text);
        Assert.AreEqual(1u, reply.LegacyIdx);
        using var again = new Loaded(text);
        Assert.AreEqual("added", again.Comments[0].Replies.Single().Text);
    }

    [TestMethod]
    public void RoundTrip_ExtensionsOfAComment_KeepTheirOrderAndTheUriAsWritten()
    {
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\" xmlns:x=\"" + X + "\">"
            + "<p:cm authorId=\"0\" idx=\"1\"><p:pos x=\"0\" y=\"0\" /><p:text>t</p:text>"
            + "<p:extLst>"
            + "<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:first a=\"1\" /></p:ext>"
            + "<p:ext uri=\"c676402c-5697-4e1c-873f-d02d1690ac5c\"><p15:threadingInfo timeZoneBias=\"60\" /></p:ext>"
            + "<p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:last /></p:ext>"
            + "</p:extLst></p:cm>"
            + "</p:cmLst>";

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.Comments[0].HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownContentOfCommentsAndOfTheList_IsKeptAtItsPlace()
    {
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\" x:version=\"2\">"
            + "<x:before />"
            + "<p:cm authorId=\"0\" idx=\"1\" x:color=\"red\"><x:note>kept</x:note><p:pos x=\"0\" y=\"0\" /><p:text>one</p:text><x:other n=\"1\" /></p:cm>"
            + "<x:between />"
            + "<p:cm authorId=\"0\" idx=\"2\"><p:pos x=\"0\" y=\"0\" /><p:text>two</p:text></p:cm>"
            + "<x:after />"
            + "</p:cmLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.IsTrue(loaded.PartNode.HasPreserved);
        Assert.IsTrue(loaded.Comments[0].HasPreserved);

        // An unknown child after the known ones is moved in front of p:pos, as the unknown children of every element are.
        string expected = xml.Replace("<x:note>kept</x:note><p:pos x=\"0\" y=\"0\" /><p:text>one</p:text><x:other n=\"1\" />", "<x:note>kept</x:note><x:other n=\"1\" /><p:pos x=\"0\" y=\"0\" /><p:text>one</p:text>", StringComparison.Ordinal);
        AssertSameXml(expected, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AReplyAddedToACommentWithUnknownContent_KeepsTheUnknownContent()
    {
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\">"
            + "<p:cm authorId=\"0\" idx=\"1\" x:color=\"red\"><x:note>kept</x:note><p:pos x=\"0\" y=\"0\" /><p:text>one</p:text></p:cm>"
            + "</p:cmLst>";
        using var loaded = new Loaded(xml);

        _ = loaded.Comments[0].AddReply(loaded.Grace, "reply", At(1, 2, 3, 0));

        string text = loaded.Write();
        Assert.IsTrue(text.Contains("x:color=\"red\"", StringComparison.Ordinal) || text.Contains("color=\"red\"", StringComparison.Ordinal), text);
        Assert.IsTrue(text.Contains("<x:note", StringComparison.Ordinal), text);
        Assert.IsTrue(text.IndexOf("<x:note", StringComparison.Ordinal) < text.IndexOf("<p:pos", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void RoundTrip_ASecondThreadingExtension_IsPreservedNotLost()
    {
        string xml = Declaration
            + "<p:cmLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cm authorId=\"0\" idx=\"1\"><p:pos x=\"0\" y=\"0\" /><p:text>t</p:text>"
            + "<p:extLst>"
            + "<p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo timeZoneBias=\"5\" /></p:ext>"
            + "<p:ext uri=\"" + ThreadingUri + "\"><p15:threadingInfo timeZoneBias=\"9\" /></p:ext>"
            + "</p:extLst></p:cm>"
            + "</p:cmLst>";

        using var loaded = new Loaded(xml);

        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AGeneratedPart_ReadsBackToTheSameModel()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada Lovelace", "AL");
        CommentAuthor grace = presentation.CommentAuthors.Add("Grace Hopper", "GH");
        Slide slide = AddSlide(presentation);
        Comment root = slide.Comments.Add(
            ada,
            "root",
            new CommentOptions
            {
                Storage = CommentStorage.Legacy,
                Created = new DateTimeOffset(2026, 3, 4, 5, 6, 7, 89, TimeSpan.Zero),
                Position = new Point2D(new Length(1_588), new Length(914_400)),
            });
        _ = root.AddReply(grace, "reply", new DateTimeOffset(2026, 3, 4, 6, 0, 0, TimeSpan.Zero));
        string text = WritePart(slide, partNode: null);

        using var loaded = new Loaded(text);

        Comment readRoot = loaded.Comments.Single();
        Assert.AreEqual("root", readRoot.Text);
        Assert.AreEqual(root.Created, readRoot.Created);
        Assert.AreEqual(root.Position, readRoot.Position);
        Assert.AreEqual(1u, readRoot.LegacyIdx);
        Assert.AreEqual("reply", readRoot.Replies.Single().Text);
        Assert.AreSame(loaded.Grace, readRoot.Replies.Single().Author);
        Assert.AreEqual(text, loaded.Write());
    }
}
