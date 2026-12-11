// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Comments;

/// <summary>
/// Tests of the conversion of comments between legacy and modern storage: threads, authors, indexes, positions, the data that
/// legacy storage cannot hold, the <c>PS0721</c> report once per slide and the rich body of modern comments (T07.04.06,
/// FR-DOM-170, FR-DOM-171, spec 07 section 6.8).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-170")]
[Requirement("FR-DOM-171")]
public sealed class CommentStorageConverterTests
{
    private static readonly Guid s_seed = new("2f9a6c40-7d18-4e53-91b6-a4c0d83e5f27");
    private const string RichBody = "<p188:txBody xmlns:p188=\"urn:x\"><a:p xmlns:a=\"urn:a\"><a:r><a:rPr b=\"1\"/><a:t>x</a:t></a:r></a:p></p188:txBody>";

    // ---- Fixtures ----

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static CollectingDiagnosticsSink Collect(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        return sink;
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static Comment Add(Slide slide, CommentAuthor author, string text, CommentStorage storage)
    {
        return slide.Comments.Add(author, text, new CommentOptions { Storage = storage });
    }

    private static int Convert(Presentation presentation, CommentStorage target)
    {
        return CommentStorageConverter.Convert(presentation, target);
    }

    // ---- Legacy to modern ----

    [TestMethod]
    public void ToModern_ConvertsAThreadAndKeepsRepliesPositionsAndRefNumbers()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        var position = new Point2D(MasterUnits.ToLength(300), MasterUnits.ToLength(-45));
        var created = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2));
        Comment root = slide.Comments.Add(ada, "line one\nline two", new CommentOptions { Storage = CommentStorage.Legacy, Position = position, Created = created });
        Comment reply = root.AddReply(bob, "answer");
        int rootRef = root.RefNumber;
        int replyRef = reply.RefNumber;

        int converted = Convert(presentation, CommentStorage.Modern);

        Assert.AreEqual(2, converted);
        Assert.AreEqual(CommentStorage.Modern, root.Storage);
        Assert.AreEqual(CommentStorage.Modern, reply.Storage);
        Assert.AreSame(root, reply.Parent);
        CollectionAssert.AreEqual(new[] { reply }, root.Replies.ToArray());
        Assert.AreEqual(rootRef, root.RefNumber);
        Assert.AreEqual(replyRef, reply.RefNumber);
        Assert.AreEqual(position, root.Position);
        Assert.AreEqual(created, root.Created);
        Assert.AreEqual("line one\nline two", root.Text);
        Assert.AreEqual(CommentStatus.Active, root.Status);
        Assert.AreEqual(CommentStatus.Active, reply.Status);
        Assert.IsInstanceOfType<SlideAnchor>(root.Anchor);
        Assert.IsNull(root.RichBodyXml);
        Assert.IsNotNull(root.ModernId);
        Assert.IsNotNull(reply.ModernId);
        Assert.AreNotEqual(root.ModernId, reply.ModernId);
        CollectionAssert.AreEqual(new[] { root, reply }, presentation.EnumerateComments().ToArray());
    }

    [TestMethod]
    public void ToModern_AssignsAMissingModernIdToTheAuthorAndKeepsAnExistingOne()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor legacyOnly = presentation.CommentAuthors.AddLoaded("Old", "O", 4u, null, null, null, 0);
        CommentAuthor both = presentation.CommentAuthors.Add("Ada", "A");
        Guid? existing = both.ModernId;
        Comment first = Add(slide, legacyOnly, "a", CommentStorage.Legacy);
        Comment second = Add(slide, both, "b", CommentStorage.Legacy);

        Convert(presentation, CommentStorage.Modern);

        Assert.IsNotNull(legacyOnly.ModernId);
        Assert.AreEqual(existing, both.ModernId);
        Assert.AreNotEqual(legacyOnly.ModernId, both.ModernId);
        Assert.IsNotNull(first.ModernId);
        Assert.IsNotNull(second.ModernId);
    }

    [TestMethod]
    public void ToModern_IsDeterministicForTheSameSeed()
    {
        Guid[] Run()
        {
            using Presentation presentation = NewPresentation();
            Slide slide = AddSlide(presentation);
            CommentAuthor ada = presentation.CommentAuthors.AddLoaded("Ada", "A", 0u, null, null, null, 0);
            Comment root = Add(slide, ada, "a", CommentStorage.Legacy);
            Comment reply = root.AddReply(ada, "b");
            Convert(presentation, CommentStorage.Modern);
            return [ada.ModernId!.Value, root.ModernId!.Value, reply.ModernId!.Value];
        }

        CollectionAssert.AreEqual(Run(), Run());
    }

    [TestMethod]
    public void ToModern_LeavesModernCommentsAndTheirRichBodiesAlone()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment legacy = Add(slide, ada, "old", CommentStorage.Legacy);
        Comment modern = Add(slide, ada, "rich", CommentStorage.Modern);
        modern.RichBodyXml = RichBody;
        modern.Status = CommentStatus.Resolved;
        modern.Title = "T";
        CollectingDiagnosticsSink sink = Collect(presentation);

        int converted = Convert(presentation, CommentStorage.Modern);

        Assert.AreEqual(1, converted);
        Assert.AreEqual(CommentStorage.Modern, legacy.Storage);
        Assert.AreEqual(RichBody, modern.RichBodyXml);
        Assert.AreEqual(CommentStatus.Resolved, modern.Status);
        Assert.AreEqual("T", modern.Title);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- Modern to legacy ----

    [TestMethod]
    public void ToLegacy_ConvertsAThreadWithIndexesPerAuthorInDocumentOrder()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.AddLoaded("Ada", "A", null, new Guid("aaaaaaaa-0000-0000-0000-000000000001"), null, null, 0);
        CommentAuthor bob = presentation.CommentAuthors.AddLoaded("Bob", "B", 9u, new Guid("bbbbbbbb-0000-0000-0000-000000000002"), null, null, 1);
        Comment a1 = Add(first, ada, "a1", CommentStorage.Modern);
        Comment b1 = a1.AddReply(bob, "b1");
        Comment a2 = a1.AddReply(ada, "a2");
        Comment b2 = Add(second, bob, "b2", CommentStorage.Modern);
        Comment a3 = Add(second, ada, "a3", CommentStorage.Modern);

        int converted = Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(5, converted);
        Assert.IsNotNull(ada.LegacyId);
        Assert.AreEqual<uint?>(9u, bob.LegacyId);
        Assert.AreNotEqual(ada.LegacyId, bob.LegacyId);
        Assert.AreEqual<uint?>(1u, a1.LegacyIdx);
        Assert.AreEqual<uint?>(2u, a2.LegacyIdx);
        Assert.AreEqual<uint?>(3u, a3.LegacyIdx);
        Assert.AreEqual<uint?>(1u, b1.LegacyIdx);
        Assert.AreEqual<uint?>(2u, b2.LegacyIdx);
        Assert.AreEqual(3u, ada.LegacyIndexes.LastIdx);
        Assert.AreEqual(2u, bob.LegacyIndexes.LastIdx);
        Assert.IsTrue(new[] { a1, a2, a3, b1, b2 }.All(static comment => comment.Storage == CommentStorage.Legacy));
        Assert.AreSame(a1, b1.Parent);
        Assert.AreSame(a1, a2.Parent);
        CollectionAssert.AreEqual(new[] { b1, a2 }, a1.Replies.ToArray());
        Assert.IsNull(a1.Status);
        Assert.ThrowsExactly<InvalidOperationException>(() => a1.Status = CommentStatus.Resolved);
    }

    [TestMethod]
    public void ToLegacy_WritesTheCreationTimeInUtcAndRoundsThePositionToEighthPoints()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        var created = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2));
        Comment positive = slide.Comments.Add(ada, "p", new CommentOptions { Storage = CommentStorage.Modern, Created = created, Position = new Point2D(new Length(2_382), new Length(2_380)) });
        Comment negative = slide.Comments.Add(ada, "n", new CommentOptions { Storage = CommentStorage.Modern, Position = new Point2D(new Length(-2_382), new Length(0)) });
        Comment none = Add(slide, ada, "none", CommentStorage.Modern);

        Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(created.UtcDateTime, positive.Created!.Value.UtcDateTime);
        Assert.AreEqual(TimeSpan.Zero, positive.Created!.Value.Offset);
        Assert.AreEqual(new Point2D(MasterUnits.ToLength(2), MasterUnits.ToLength(1)), positive.Position);
        Assert.AreEqual(new Point2D(MasterUnits.ToLength(-2), MasterUnits.ToLength(0)), negative.Position);
        Assert.IsNull(none.Position);
    }

    [TestMethod]
    public void ToLegacy_KeepsThePositionOfAShapeAnchoredComment()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape();
        slide.Shapes.Shapes.Add(shape);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(ada, "t", new CommentOptions { Storage = CommentStorage.Modern, Position = new Point2D(MasterUnits.ToLength(8), MasterUnits.ToLength(16)) });
        comment.Anchor = new ShapeAnchor(shape.Id, null);

        Convert(presentation, CommentStorage.Legacy);

        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
        Assert.AreEqual(new Point2D(MasterUnits.ToLength(8), MasterUnits.ToLength(16)), comment.Position);
    }

    [TestMethod]
    public void ToLegacy_GivesIndexesToLegacyCommentsThatHaveNone()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment legacy = Add(slide, ada, "l", CommentStorage.Legacy);
        Comment modern = Add(slide, ada, "m", CommentStorage.Modern);
        Comment indexed = Add(slide, ada, "i", CommentStorage.Legacy);
        indexed.LegacyIdx = 7;
        ada.LegacyIndexes.TryReserve(7);

        int converted = Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(1, converted);
        Assert.AreEqual<uint?>(8u, legacy.LegacyIdx);
        Assert.AreEqual<uint?>(9u, modern.LegacyIdx);
        Assert.AreEqual<uint?>(7u, indexed.LegacyIdx);
    }

    // ---- Losses (PS0721) ----

    [TestMethod]
    [DataRow("status")]
    [DataRow("closed")]
    [DataRow("shape")]
    [DataRow("textRange")]
    [DataRow("unknown")]
    [DataRow("rich")]
    [DataRow("start")]
    [DataRow("due")]
    [DataRow("assigned")]
    [DataRow("complete")]
    [DataRow("title")]
    public void ToLegacy_DroppingDataReportsPs0721OnceForTheSlide(string what)
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape();
        slide.Shapes.Shapes.Add(shape);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "t", CommentStorage.Modern);
        switch (what)
        {
            case "status": comment.Status = CommentStatus.Resolved; break;
            case "closed": comment.Status = CommentStatus.Closed; break;
            case "shape": comment.Anchor = new ShapeAnchor(shape.Id, null); break;
            case "textRange": comment.Anchor = new TextRangeAnchor(shape.Id, null, 0, 1); break;
            case "unknown": comment.Anchor = new UnknownAnchor("<x/>"); break;
            case "rich": comment.RichBodyXml = RichBody; break;
            case "start": comment.StartDate = DateTimeOffset.UnixEpoch; break;
            case "due": comment.DueDate = DateTimeOffset.UnixEpoch; break;
            case "assigned": comment.AssignedTo = "{00000000-0000-0000-0000-000000000001}"; break;
            case "complete": comment.Complete = 50; break;
            default: comment.Title = "Title"; break;
        }

        Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(1, sink.Diagnostics.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS0721", diagnostic.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("slide:" + slide.Id, diagnostic.ElementRef);
    }

    [TestMethod]
    public void ToLegacy_DroppedValuesAreGoneAfterTheConversion()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "t", CommentStorage.Modern);
        comment.Status = CommentStatus.Resolved;
        comment.StartDate = DateTimeOffset.UnixEpoch;
        comment.DueDate = DateTimeOffset.UnixEpoch;
        comment.AssignedTo = "x";
        comment.Complete = 10;
        comment.Title = "Title";
        comment.RichBodyXml = RichBody;
        Comment reply = comment.AddReply(ada, "r");
        reply.Status = CommentStatus.Closed;

        Convert(presentation, CommentStorage.Legacy);
        Convert(presentation, CommentStorage.Modern);

        Assert.AreEqual(CommentStatus.Active, comment.Status);
        Assert.AreEqual(CommentStatus.Active, reply.Status);
        Assert.IsNull(comment.StartDate);
        Assert.IsNull(comment.DueDate);
        Assert.IsNull(comment.AssignedTo);
        Assert.IsNull(comment.Complete);
        Assert.IsNull(comment.Title);
        Assert.IsNull(comment.RichBodyXml);
        Assert.AreEqual("t", comment.Text);
    }

    [TestMethod]
    public void ToLegacy_ReportsEachSlideThatLostDataOnceAndNoOtherSlide()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide lossy1 = AddSlide(presentation);
        Slide clean = AddSlide(presentation);
        Slide lossy2 = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        foreach (Slide slide in new[] { lossy1, lossy2 })
        {
            Comment resolved = Add(slide, ada, "a", CommentStorage.Modern);
            resolved.Status = CommentStatus.Resolved;
            Comment titled = Add(slide, ada, "b", CommentStorage.Modern);
            titled.Title = "t";
            resolved.AddReply(ada, "c").Status = CommentStatus.Closed;
        }

        Add(clean, ada, "plain", CommentStorage.Modern);

        Convert(presentation, CommentStorage.Legacy);

        CollectionAssert.AreEqual(
            new[] { "slide:" + lossy1.Id, "slide:" + lossy2.Id },
            sink.Diagnostics.Select(static diagnostic => diagnostic.ElementRef).ToArray());
        Assert.IsTrue(sink.Diagnostics.All(static diagnostic => diagnostic.Code.ToString() == "PS0721"));
    }

    [TestMethod]
    public void ToLegacy_PlainActiveSlideAnchoredCommentsLoseNothingAndReportNothing()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "t", CommentStorage.Modern);
        comment.AddReply(ada, "r");

        Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void ToModern_ReportsNoLoss()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Add(slide, ada, "t", CommentStorage.Legacy);

        Convert(presentation, CommentStorage.Modern);

        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void ToLegacy_WithoutAReporterStillConverts()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "t", CommentStorage.Modern);
        comment.Status = CommentStatus.Resolved;
        Assert.IsNull(presentation.EditDiagnostics);

        int converted = Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(1, converted);
        Assert.AreEqual(CommentStorage.Legacy, comment.Storage);
    }

    // ---- Rich body (FR-DOM-171) ----

    [TestMethod]
    public void RichBody_IsKeptWhileTheTextIsUnchangedAndReplacedWhenItChanges()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "same", CommentStorage.Modern);
        comment.RichBodyXml = RichBody;

        comment.Text = "same";
        Assert.AreEqual(RichBody, comment.RichBodyXml);

        comment.Text = "other";
        Assert.IsNull(comment.RichBodyXml);
        Assert.AreEqual("other", comment.Text);
    }

    [TestMethod]
    public void RichBody_IsDroppedWithPs0721WhenConvertedToLegacy()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "rich", CommentStorage.Modern);
        comment.RichBodyXml = RichBody;

        Convert(presentation, CommentStorage.Legacy);

        Assert.IsNull(comment.RichBodyXml);
        Assert.AreEqual("rich", comment.Text);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    // ---- Round trip, no-ops, versions and arguments ----

    [TestMethod]
    public void RoundTrip_KeepsTheModernIdsAndIndexes()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = Add(slide, ada, "t", CommentStorage.Legacy);

        Convert(presentation, CommentStorage.Modern);
        Guid? modernId = comment.ModernId;
        Convert(presentation, CommentStorage.Legacy);
        uint? idx = comment.LegacyIdx;
        Convert(presentation, CommentStorage.Modern);
        Convert(presentation, CommentStorage.Legacy);

        Assert.AreEqual(modernId, comment.ModernId);
        Assert.AreEqual(idx, comment.LegacyIdx);
        Assert.AreEqual<uint?>(1u, idx);
        Assert.AreEqual(1u, ada.LegacyIndexes.LastIdx);
    }

    [TestMethod]
    public void AsLoadedAndTheStorageEveryCommentHasConvertNothingAndLeaveTheVersion()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment modern = Add(slide, ada, "m", CommentStorage.Modern);
        modern.Status = CommentStatus.Resolved;
        modern.RichBodyXml = RichBody;
        long version = presentation.Version;

        Assert.AreEqual(0, Convert(presentation, CommentStorage.AsLoaded));
        Assert.AreEqual(0, Convert(presentation, CommentStorage.Modern));

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(CommentStorage.Modern, modern.Storage);
        Assert.AreEqual(CommentStatus.Resolved, modern.Status);
        Assert.AreEqual(RichBody, modern.RichBodyXml);
    }

    [TestMethod]
    public void AsLoaded_KeepsMixedStoragesAsTheyAre()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Comment legacy = Add(slide, ada, "l", CommentStorage.Legacy);
        Comment modern = Add(slide, ada, "m", CommentStorage.Modern);

        Convert(presentation, CommentStorage.AsLoaded);

        Assert.AreEqual(CommentStorage.Legacy, legacy.Storage);
        Assert.AreEqual(CommentStorage.Modern, modern.Storage);
    }

    [TestMethod]
    public void Convert_RaisesThePresentationVersion()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        Add(first, ada, "1", CommentStorage.Modern);
        Add(second, ada, "2", CommentStorage.Modern);
        long version = presentation.Version;

        Convert(presentation, CommentStorage.Legacy);

        Assert.IsGreaterThan(version, presentation.Version);
    }

    [TestMethod]
    public void Convert_RejectsANullPresentationAndAnUndefinedStorage()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => CommentStorageConverter.Convert(null!, CommentStorage.Legacy));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CommentStorageConverter.Convert(presentation, (CommentStorage)99));
    }

    [TestMethod]
    public void Convert_ComesBackWithEmptyPresentationsAndSlidesWithoutComments()
    {
        using Presentation presentation = NewPresentation();
        AddSlide(presentation);

        Assert.AreEqual(0, Convert(presentation, CommentStorage.Legacy));
        Assert.AreEqual(0, Convert(presentation, CommentStorage.Modern));
    }
}
