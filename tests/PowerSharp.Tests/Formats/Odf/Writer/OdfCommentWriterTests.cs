// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The expected lists are one-off literals of single tests.
#pragma warning disable CA1861

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfCommentWriter"/> (T23.17.04, FR-ODP-388, the reverse of FR-ODP-323): the comments of a slide become <c>office:annotation</c>
/// elements; replies are linked with the LibreOffice extension or flattened with PS2353. The expected values are literals of the ODF vocabulary;
/// the read-back tests rebuild the comments with an independent reader of the written XML.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-388")]
[Requirement("FR-ODP-323")]
public sealed class OdfCommentWriterTests
{
    private static readonly XNamespace s_office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_svg = "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0";
    private static readonly XNamespace s_dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace s_meta = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    private static readonly XNamespace s_loext = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";

    private static readonly DateTimeOffset s_t1 = new(2025, 3, 4, 5, 6, 7, TimeSpan.Zero);
    private static readonly DateTimeOffset s_t2 = new(2025, 3, 4, 7, 6, 7, TimeSpan.FromHours(2));

    private sealed class Run : IDisposable
    {
        public Run(OdfVersion version = OdfVersion.Odf13, OdfExtensions extensions = OdfExtensions.LibreOffice)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Profile = new OdfTargetProfile(version, extensions);
            Writer = new OdfCommentWriter(Profile, Scope);
            Presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26") });
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
            Ada = Presentation.CommentAuthors.Add("Ada", "A");
            Grace = Presentation.CommentAuthors.Add("Grace", "GH");
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfTargetProfile Profile { get; }

        public OdfCommentWriter Writer { get; }

        public Presentation Presentation { get; }

        public Slide Slide { get; }

        public CommentAuthor Ada { get; }

        public CommentAuthor Grace { get; }

        public Comment Add(CommentAuthor author, string text, DateTimeOffset? created = null, Point2D? position = null, CommentStorage storage = CommentStorage.Modern)
        {
            return Slide.Comments.Add(author, text, new CommentOptions { Created = created ?? s_t1, Position = position, Storage = storage });
        }

        public XElement[] Annotations()
        {
            using var buffer = new MemoryStream();
            OdfXmlPartWriter.Write(
                buffer,
                OdfRootKind.Content,
                Profile.Version,
                xml =>
                {
                    xml.WriteStartElement("office", "body", s_office.NamespaceName);
                    xml.WriteStartElement("office", "presentation", s_office.NamespaceName);
                    xml.WriteStartElement("draw", "page", s_draw.NamespaceName);
                    Writer.Write(xml, Slide.Comments.ToArray());
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                },
                Scope);
            var root = XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray()));
            return [.. root.Descendants(s_draw + "page").Single().Elements(s_office + "annotation")];
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static Point2D At(long xMm, long yMm)
    {
        return new Point2D(new Length(xMm * 36_000), new Length(yMm * 36_000));
    }

    private static string Lines(XElement annotation)
    {
        return string.Join('\n', annotation.Elements(s_text + "p").Select(static p => p.Value));
    }

    private static string? Attr(XElement element, XName name)
    {
        return (string?)element.Attribute(name);
    }

    // ---- The annotation (FR-ODP-388) ----

    [TestMethod]
    public void Write_ACommentBecomesAnAnnotationWithAuthorDateInitialsPositionAndText()
    {
        using var run = new Run();
        _ = run.Add(run.Ada, "Check the numbers", s_t2, At(25, 40));

        XElement annotation = run.Annotations().Single();

        Assert.AreEqual("2.5cm", Attr(annotation, s_svg + "x"));
        Assert.AreEqual("4cm", Attr(annotation, s_svg + "y"));
        Assert.AreEqual("Ada", annotation.Element(s_dc + "creator")!.Value);
        Assert.AreEqual("2025-03-04T07:06:07+02:00", annotation.Element(s_dc + "date")!.Value);
        Assert.AreEqual("A", annotation.Element(s_meta + "creator-initials")!.Value);
        Assert.AreEqual("Check the numbers", Lines(annotation));
        Assert.IsNull(annotation.Attribute(s_office + "name"));
        Assert.IsNull(annotation.Attribute(s_loext + "resolved"));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Write_ReadBackEqualsTheComments_InOrderWithTextLinesAndSpecialCharacters()
    {
        using var run = new Run();
        string multi = "Line one\r\nLine two & <three>\n\nLast";
        _ = run.Add(run.Ada, multi, s_t1, At(10, 20));
        _ = run.Add(run.Grace, string.Empty, s_t2);
        _ = run.Add(run.Ada, "Tab\tand  spaces");

        XElement[] annotations = run.Annotations();

        Assert.AreEqual(3, annotations.Length);
        CollectionAssert.AreEqual(new[] { "Ada", "Grace", "Ada" }, annotations.Select(static a => a.Element(s_dc + "creator")!.Value).ToArray());
        Assert.AreEqual("Line one\nLine two & <three>\n\nLast", Lines(annotations[0]));
        Assert.AreEqual(1, annotations[1].Elements(s_text + "p").Count());
        Assert.AreEqual(string.Empty, Lines(annotations[1]));
        Assert.IsNull(annotations[1].Attribute(s_svg + "x"));
        Assert.AreEqual("GH", annotations[1].Element(s_meta + "creator-initials")!.Value);
        Assert.AreEqual("Tab\tand  spaces", string.Concat(annotations[2].Element(s_text + "p")!.Nodes().Select(static n => n switch
        {
            XText t => t.Value,
            XElement { Name.LocalName: "tab" } => "\t",
            XElement { Name.LocalName: "s" } s => new string(' ', int.Parse((string?)s.Attribute(XName.Get("c", s_text.NamespaceName)) ?? "1", CultureInfo.InvariantCulture)),
            _ => string.Empty,
        })));
    }

    [TestMethod]
    public void Write_InitialsAreLeftOutForOdf12AndTheOmissionIsRecorded()
    {
        using var run = new Run(OdfVersion.Odf12, OdfExtensions.None);
        _ = run.Add(run.Ada, "Text", s_t1);

        XElement annotation = run.Annotations().Single();

        Assert.IsNull(annotation.Element(s_meta + "creator-initials"));
        Assert.AreEqual("Ada", annotation.Element(s_dc + "creator")!.Value);
        Assert.AreEqual(1, run.Profile.GetOmissions().Count);
    }

    // ---- Replies and threads (FR-ODP-388) ----

    [TestMethod]
    public void Write_RepliesAreLinkedWithTheLibreOfficeExtension()
    {
        using var run = new Run();
        Comment first = run.Add(run.Ada, "Question", s_t1, At(10, 10));
        Comment reply1 = first.AddReply(run.Grace, "Answer", s_t2);
        Comment reply2 = first.AddReply(run.Ada, "Thanks", s_t2);
        Comment second = run.Add(run.Grace, "Another");

        XElement[] annotations = run.Annotations();

        Assert.AreEqual(4, annotations.Length);
        string name = "__Annotation__" + first.RefNumber.ToString(CultureInfo.InvariantCulture);
        Assert.AreEqual(name, Attr(annotations[0], s_office + "name"));
        Assert.IsNull(Attr(annotations[0], s_loext + "parent-name"));
        Assert.AreEqual(name, Attr(annotations[1], s_loext + "parent-name"));
        Assert.AreEqual(name, Attr(annotations[2], s_loext + "parent-name"));
        Assert.AreEqual("Answer", Lines(annotations[1]));
        Assert.AreEqual("Thanks", Lines(annotations[2]));
        Assert.IsNull(Attr(annotations[3], s_office + "name"));
        Assert.AreEqual("Another", Lines(annotations[3]));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
        Assert.AreEqual(0, run.Profile.GetOmissions().Count);
        Assert.AreNotEqual(reply1.RefNumber, reply2.RefNumber);
        Assert.AreNotEqual(first.RefNumber, second.RefNumber);
    }

    [TestMethod]
    public void Write_WithoutTheExtensionRepliesAreFlattenedAfterTheirParentAndPs2353IsReported()
    {
        using var run = new Run(OdfVersion.Odf13, OdfExtensions.None);
        Comment first = run.Add(run.Ada, "Question", s_t1, At(10, 10));
        _ = first.AddReply(run.Grace, "Answer", s_t2);
        _ = first.AddReply(run.Ada, "Thanks", s_t2);
        _ = run.Add(run.Grace, "Another");

        XElement[] annotations = run.Annotations();

        CollectionAssert.AreEqual(new[] { "Question", "Answer", "Thanks", "Another" }, annotations.Select(Lines).ToArray());
        Assert.IsTrue(annotations.All(static a => a.Attribute(s_office + "name") is null));
        Assert.IsTrue(annotations.All(static a => a.Attributes().All(x => x.Name.Namespace != s_loext)));
        // A reply without a position takes the position of its parent.
        Assert.AreEqual("1cm", Attr(annotations[1], s_svg + "x"));
        Assert.AreEqual("1cm", Attr(annotations[2], s_svg + "y"));
        Assert.IsNull(Attr(annotations[3], s_svg + "x"));

        // One diagnostic (reported once for the whole save) and one omission per reply.
        Diagnostic[] reported = [.. run.Sink.Diagnostics.Where(static d => d.Code.Value == "PS2353")];
        Assert.AreEqual(1, reported.Length);
        Assert.AreEqual(2, run.Profile.GetOmissions().Single(static l => l.Code == "PS2353" && l.Feature == "comment.reply").Occurrences);
    }

    [TestMethod]
    public void Write_AFlattenedReplyKeepsItsOwnPosition()
    {
        using var run = new Run(OdfVersion.Odf13, OdfExtensions.None);
        Comment first = run.Add(run.Ada, "Question", s_t1, At(10, 10));
        Comment reply = first.AddReply(run.Grace, "Answer", s_t2);
        reply.Position = At(50, 60);

        XElement[] annotations = run.Annotations();

        Assert.AreEqual("5cm", Attr(annotations[1], s_svg + "x"));
        Assert.AreEqual("6cm", Attr(annotations[1], s_svg + "y"));
    }

    [TestMethod]
    public void Write_ResolvedAndClosedModernCommentsAreMarkedWithTheExtension_ActiveAndLegacyAreNot()
    {
        using var run = new Run();
        Comment active = run.Add(run.Ada, "Active");
        Comment resolved = run.Add(run.Ada, "Resolved");
        resolved.Status = CommentStatus.Resolved;
        Comment closed = run.Add(run.Ada, "Closed");
        closed.Status = CommentStatus.Closed;
        Comment legacy = run.Add(run.Ada, "Legacy", storage: CommentStorage.Legacy);

        XElement[] annotations = run.Annotations();

        Assert.IsNull(Attr(annotations[0], s_loext + "resolved"));
        Assert.AreEqual("true", Attr(annotations[1], s_loext + "resolved"));
        Assert.AreEqual("true", Attr(annotations[2], s_loext + "resolved"));
        Assert.IsNull(Attr(annotations[3], s_loext + "resolved"));
        Assert.AreEqual(CommentStatus.Active, active.Status);
        Assert.IsNull(legacy.Status);
    }

    [TestMethod]
    public void Write_ResolvedIsNotWrittenWithoutTheExtension()
    {
        using var run = new Run(OdfVersion.Odf13, OdfExtensions.None);
        Comment resolved = run.Add(run.Ada, "Resolved");
        resolved.Status = CommentStatus.Resolved;

        XElement annotation = run.Annotations().Single();

        Assert.IsTrue(annotation.Attributes().All(static a => a.Name.Namespace != s_loext));
    }

    // ---- Seam to the page writer, input checks ----

    [TestMethod]
    public void ForSlide_IsACallbackThatWritesTheCommentsAtTheMomentThePageIsRendered()
    {
        using var run = new Run();
        _ = run.Add(run.Ada, "Hello", s_t1);

        PageShapes shapes = run.Writer.ForSlide(run.Slide.Comments.ToArray());

        Assert.IsNotNull(shapes);
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.ForSlide(null!));
    }

    [TestMethod]
    public void Write_EmptyListWritesNothing_AndNullArgumentsAreRejected()
    {
        using var run = new Run();

        Assert.AreEqual(0, run.Annotations().Length);
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfCommentWriter(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfCommentWriter(run.Profile, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => run.Writer.Write(null!, []));
    }
}
