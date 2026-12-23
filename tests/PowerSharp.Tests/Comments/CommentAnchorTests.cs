// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Comments;

/// <summary>
/// Tests of comment anchors: each anchor kind, the validation against the comment's slide, the legacy and reply rules, and the
/// retargeting of comments to the slide with <c>PS0709</c> when the shape they are anchored to is deleted (T07.04.04, FR-DOM-167,
/// FR-DOM-168, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-167")]
[Requirement("FR-DOM-168")]
public sealed class CommentAnchorTests
{
    private static readonly Guid s_seed = new("5c0e7a91-3b2d-4f68-9a14-d7e2b86f0c35");
    private static readonly Guid s_creationA = new("11111111-2222-3333-4444-555555555555");
    private static readonly Guid s_creationB = new("66666666-7777-8888-9999-000000000000");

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

    private static AutoShape AddShape(Slide slide, Guid? creationId = null)
    {
        var shape = new AutoShape { CreationId = creationId };
        slide.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static Comment AddModern(Presentation presentation, Slide slide, CommentAnchor? anchor = null)
    {
        CommentAuthor author = presentation.CommentAuthors.FindByName("Ada") ?? presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(author, "text", new CommentOptions { Storage = CommentStorage.Modern });
        if (anchor is not null)
        {
            comment.Anchor = anchor;
        }

        return comment;
    }

    private static Comment AddLegacy(Presentation presentation, Slide slide)
    {
        CommentAuthor author = presentation.CommentAuthors.FindByName("Ada") ?? presentation.CommentAuthors.Add("Ada", "A");
        return slide.Comments.Add(author, "text", new CommentOptions { Storage = CommentStorage.Legacy });
    }

    // ---- The anchor kinds ----

    [TestMethod]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void Anchor_IsTheSlideUntilAnotherAnchorIsSet(CommentStorage storage)
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment comment = storage == CommentStorage.Legacy ? AddLegacy(presentation, slide) : AddModern(presentation, slide);

        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
        Assert.AreEqual(new SlideAnchor(), comment.Anchor);
    }

    [TestMethod]
    public void Anchor_ShapeAnchorNamesAShapeOfTheSlide()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, s_creationA);
        Comment comment = AddModern(presentation, slide);
        long before = presentation.Version;

        comment.Anchor = new ShapeAnchor(shape.Id, s_creationA);

        Assert.AreEqual(new ShapeAnchor(shape.Id, s_creationA), comment.Anchor);
        Assert.IsGreaterThan(before, presentation.Version);
    }

    [TestMethod]
    public void Anchor_ShapeAnchorMayOmitTheCreationIdAndTheShapeMayHaveNone()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape withId = AddShape(slide, s_creationA);
        AutoShape withoutId = AddShape(slide);
        withoutId.CreationId = null;
        Comment comment = AddModern(presentation, slide);

        comment.Anchor = new ShapeAnchor(withId.Id, null);
        Assert.AreEqual(new ShapeAnchor(withId.Id, null), comment.Anchor);

        comment.Anchor = new ShapeAnchor(withoutId.Id, s_creationB);
        Assert.AreEqual(new ShapeAnchor(withoutId.Id, s_creationB), comment.Anchor);
    }

    [TestMethod]
    public void Anchor_ShapeAnchorFindsAShapeInsideAGroup()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var outer = new GroupShape();
        var inner = new GroupShape();
        var leaf = new AutoShape();
        inner.Shapes.Add(leaf);
        outer.Shapes.Add(inner);
        slide.Shapes.Shapes.Add(outer);
        Comment comment = AddModern(presentation, slide);

        comment.Anchor = new ShapeAnchor(leaf.Id, null);

        Assert.AreEqual(new ShapeAnchor(leaf.Id, null), comment.Anchor);
    }

    [TestMethod]
    public void Anchor_TextRangeAnchorNamesAShapeAndAUtf16Range()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, s_creationA);
        Comment comment = AddModern(presentation, slide);

        comment.Anchor = new TextRangeAnchor(shape.Id, s_creationA, 3, 0);
        Assert.AreEqual(new TextRangeAnchor(shape.Id, s_creationA, 3, 0), comment.Anchor);

        comment.Anchor = new TextRangeAnchor(shape.Id, null, 0, int.MaxValue);
        Assert.AreEqual(new TextRangeAnchor(shape.Id, null, 0, int.MaxValue), comment.Anchor);
    }

    [TestMethod]
    public void Anchor_UnknownAnchorKeepsItsRawXmlAndNeedsNoShape()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment comment = AddModern(presentation, slide);
        const string Raw = "<p188:unknownAnchor xmlns:p188=\"http://schemas.microsoft.com/office/powerpoint/2018/8/main\"><x/></p188:unknownAnchor>";

        comment.Anchor = new UnknownAnchor(Raw);

        Assert.AreEqual(Raw, ((UnknownAnchor)comment.Anchor).RawXml);
    }

    [TestMethod]
    public void Anchor_SettingTheSlideAnchorAgainClearsAShapeAnchor()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide, new ShapeAnchor(shape.Id, null));

        comment.Anchor = new SlideAnchor();

        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
    }

    [TestMethod]
    public void Anchor_SettingAnEqualAnchorChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide, new ShapeAnchor(shape.Id, null));
        long before = presentation.Version;

        comment.Anchor = new ShapeAnchor(shape.Id, null);

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Anchors_CompareByValue()
    {
        Assert.AreEqual(new ShapeAnchor(4, s_creationA), new ShapeAnchor(4, s_creationA));
        Assert.AreNotEqual(new ShapeAnchor(4, s_creationA), new ShapeAnchor(4, null));
        Assert.AreNotEqual<CommentAnchor>(new ShapeAnchor(4, null), new TextRangeAnchor(4, null, 0, 0));
        Assert.AreEqual(new UnknownAnchor("<a/>"), new UnknownAnchor("<a/>"));
    }

    // ---- Invalid anchors ----

    [TestMethod]
    public void Anchor_ShapeThatIsNotOnTheSlideIsRefusedAndNothingChanges()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment comment = AddModern(presentation, slide);
        long before = presentation.Version;

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new ShapeAnchor(77, null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new TextRangeAnchor(77, null, 0, 1));

        StringAssert.Contains(ex.Message, "77");
        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Anchor_ShapeOfAnotherSlideIsRefused()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AutoShape onSecond = AddShape(second);
        Comment comment = AddModern(presentation, first);

        _ = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new ShapeAnchor(onSecond.Id, null));
        comment.Anchor = new ShapeAnchor(AddShape(first).Id, null);
    }

    [TestMethod]
    public void Anchor_ShapeThatIsRemovedIsRefused()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide);
        _ = slide.Shapes.Shapes.Remove(shape);

        _ = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new ShapeAnchor(shape.Id, null));
    }

    [TestMethod]
    public void Anchor_CreationIdOfAnotherShapeIsRefused()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, s_creationA);
        Comment comment = AddModern(presentation, slide);

        _ = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new ShapeAnchor(shape.Id, s_creationB));
        _ = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new TextRangeAnchor(shape.Id, s_creationB, 0, 1));
    }

    [TestMethod]
    [DataRow(-1, 0)]
    [DataRow(0, -1)]
    [DataRow(int.MaxValue, 1)]
    [DataRow(5, int.MaxValue)]
    public void Anchor_TextRangeOutsideNonNegativeIntRangeIsRefused(int start, int length)
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => comment.Anchor = new TextRangeAnchor(shape.Id, null, start, length));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void Anchor_UnknownAnchorWithoutXmlIsRefused(string raw)
    {
        using Presentation presentation = NewPresentation();
        Comment comment = AddModern(presentation, AddSlide(presentation));

        _ = Assert.ThrowsExactly<ArgumentException>(() => comment.Anchor = new UnknownAnchor(raw));
    }

    [TestMethod]
    public void Anchor_NullIsRefused()
    {
        using Presentation presentation = NewPresentation();
        Comment comment = AddModern(presentation, AddSlide(presentation));

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => comment.Anchor = null!);
    }

    // ---- Legacy comments, replies and removed comments ----

    [TestMethod]
    public void Anchor_LegacyCommentCanOnlyBeAnchoredToItsSlide()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddLegacy(presentation, slide);
        long before = presentation.Version;

        comment.Anchor = new SlideAnchor();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => comment.Anchor = new ShapeAnchor(shape.Id, null));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => comment.Anchor = new TextRangeAnchor(shape.Id, null, 0, 1));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => comment.Anchor = new UnknownAnchor("<a/>"));

        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Anchor_ReplyHasTheAnchorOfItsThreadAndCannotBeAnchoredItself()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment root = AddModern(presentation, slide, new ShapeAnchor(shape.Id, null));
        Comment reply = root.AddReply(root.Author, "answer");

        Assert.AreEqual(new ShapeAnchor(shape.Id, null), reply.Anchor);
        reply.Anchor = new ShapeAnchor(shape.Id, null);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => reply.Anchor = new SlideAnchor());

        root.Anchor = new SlideAnchor();
        Assert.IsInstanceOfType<SlideAnchor>(reply.Anchor);
    }

    [TestMethod]
    public void Anchor_RemovedCommentCanBeAnchoredToTheSlideOnly()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide);
        comment.Remove();

        comment.Anchor = new SlideAnchor();
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => comment.Anchor = new ShapeAnchor(shape.Id, null));
    }

    // ---- Shape deletion (FR-DOM-168) ----

    [TestMethod]
    public void Remove_RetargetsTheCommentsOfTheShapeToTheSlideAndReportsPs0709()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape anchored = AddShape(slide, s_creationA);
        AutoShape other = AddShape(slide);
        Comment onShape = AddModern(presentation, slide, new ShapeAnchor(anchored.Id, s_creationA));
        Comment onText = AddModern(presentation, slide, new TextRangeAnchor(anchored.Id, null, 2, 3));
        Comment onOther = AddModern(presentation, slide, new ShapeAnchor(other.Id, null));
        Comment onUnknown = AddModern(presentation, slide, new UnknownAnchor("<a/>"));
        Comment onSlide = AddModern(presentation, slide);

        bool removed = slide.Shapes.Shapes.Remove(anchored);

        Assert.IsTrue(removed);
        Assert.IsInstanceOfType<SlideAnchor>(onShape.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onText.Anchor);
        Assert.AreEqual(new ShapeAnchor(other.Id, null), onOther.Anchor);
        Assert.AreEqual(new UnknownAnchor("<a/>"), onUnknown.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onSlide.Anchor);
        Assert.AreEqual(2, sink.Diagnostics.Count);
        Assert.IsTrue(sink.Diagnostics.All(static diagnostic => diagnostic.Code.ToString() == "PS0709"));
        CollectionAssert.AreEquivalent(
            new[] { "slide:" + slide.Id + "/comment:" + onShape.RefNumber, "slide:" + slide.Id + "/comment:" + onText.RefNumber },
            sink.Diagnostics.Select(static diagnostic => diagnostic.ElementRef).ToArray());
    }

    [TestMethod]
    public void RemoveAt_RetargetsTheComment()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        _ = AddShape(slide);
        AutoShape anchored = AddShape(slide);
        Comment comment = AddModern(presentation, slide, new ShapeAnchor(anchored.Id, null));

        slide.Shapes.Shapes.RemoveAt(1);

        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Clear_RetargetsEveryCommentOfTheRemovedShapes()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape first = AddShape(slide);
        AutoShape second = AddShape(slide);
        Comment onFirst = AddModern(presentation, slide, new ShapeAnchor(first.Id, null));
        Comment onSecond = AddModern(presentation, slide, new TextRangeAnchor(second.Id, null, 0, 1));

        slide.Shapes.Shapes.Clear();

        Assert.IsInstanceOfType<SlideAnchor>(onFirst.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onSecond.Anchor);
        Assert.AreEqual(2, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_OfAGroupRetargetsTheCommentsOfEveryShapeInsideIt()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        var outer = new GroupShape();
        var inner = new GroupShape();
        var leaf = new AutoShape();
        var sibling = new AutoShape();
        inner.Shapes.Add(leaf);
        outer.Shapes.Add(inner);
        outer.Shapes.Add(sibling);
        slide.Shapes.Shapes.Add(outer);
        AutoShape untouched = AddShape(slide);
        Comment onGroup = AddModern(presentation, slide, new ShapeAnchor(outer.Id, null));
        Comment onLeaf = AddModern(presentation, slide, new ShapeAnchor(leaf.Id, null));
        Comment onSibling = AddModern(presentation, slide, new TextRangeAnchor(sibling.Id, null, 0, 2));
        Comment onUntouched = AddModern(presentation, slide, new ShapeAnchor(untouched.Id, null));

        _ = slide.Shapes.Shapes.Remove(outer);

        Assert.IsInstanceOfType<SlideAnchor>(onGroup.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onLeaf.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onSibling.Anchor);
        Assert.AreEqual(new ShapeAnchor(untouched.Id, null), onUntouched.Anchor);
        Assert.AreEqual(3, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_OfTheLastChildOfAGroupRetargetsTheCommentsOfTheEmptiedGroupToo()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        var outer = new GroupShape();
        var inner = new GroupShape();
        var leaf = new AutoShape();
        inner.Shapes.Add(leaf);
        outer.Shapes.Add(inner);
        slide.Shapes.Shapes.Add(outer);
        Comment onLeaf = AddModern(presentation, slide, new ShapeAnchor(leaf.Id, null));
        Comment onInner = AddModern(presentation, slide, new ShapeAnchor(inner.Id, null));
        Comment onOuter = AddModern(presentation, slide, new ShapeAnchor(outer.Id, null));

        _ = inner.Shapes.Remove(leaf);

        Assert.AreEqual(0, slide.Shapes.Shapes.Count);
        Assert.IsInstanceOfType<SlideAnchor>(onLeaf.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onInner.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(onOuter.Anchor);
        Assert.AreEqual(3, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_OfOneChildOfAGroupKeepsTheCommentsOfTheRest()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        var group = new GroupShape();
        var first = new AutoShape();
        var second = new AutoShape();
        group.Shapes.Add(first);
        group.Shapes.Add(second);
        slide.Shapes.Shapes.Add(group);
        Comment onFirst = AddModern(presentation, slide, new ShapeAnchor(first.Id, null));
        Comment onSecond = AddModern(presentation, slide, new ShapeAnchor(second.Id, null));
        Comment onGroup = AddModern(presentation, slide, new ShapeAnchor(group.Id, null));

        _ = group.Shapes.Remove(first);

        Assert.IsInstanceOfType<SlideAnchor>(onFirst.Anchor);
        Assert.AreEqual(new ShapeAnchor(second.Id, null), onSecond.Anchor);
        Assert.AreEqual(new ShapeAnchor(group.Id, null), onGroup.Anchor);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_RetargetsTheRepliesWithTheirThreadWithOneDiagnosticForTheThread()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment root = AddModern(presentation, slide, new ShapeAnchor(shape.Id, null));
        Comment reply = root.AddReply(root.Author, "answer");

        _ = slide.Shapes.Shapes.Remove(shape);

        Assert.IsInstanceOfType<SlideAnchor>(root.Anchor);
        Assert.IsInstanceOfType<SlideAnchor>(reply.Anchor);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_LeavesTheCommentsOfOtherSlidesAlone()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AutoShape onFirst = AddShape(first);
        AutoShape onSecond = AddShape(second);
        Comment commentOnFirst = AddModern(presentation, first, new ShapeAnchor(onFirst.Id, null));
        Comment commentOnSecond = AddModern(presentation, second, new ShapeAnchor(onSecond.Id, null));
        Assert.AreEqual(onFirst.Id, onSecond.Id, "The fixture needs equal shape IDs on both slides.");

        _ = first.Shapes.Shapes.Remove(onFirst);

        Assert.IsInstanceOfType<SlideAnchor>(commentOnFirst.Anchor);
        Assert.AreEqual(new ShapeAnchor(onSecond.Id, null), commentOnSecond.Anchor);
        Assert.AreEqual(1, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_RetargetsWithoutAReporterAndRecordsTheRetargetingWithTheRemoval()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide, new ShapeAnchor(shape.Id, null));
        long before = presentation.Version;

        _ = slide.Shapes.Shapes.Remove(shape);

        presentation.EditDiagnostics = null;
        Assert.IsInstanceOfType<SlideAnchor>(comment.Anchor);
        Assert.IsGreaterThan(before, presentation.Version);
    }

    [TestMethod]
    public void Remove_OfAShapeWithoutCommentsReportsNothing()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        _ = AddModern(presentation, slide, new UnknownAnchor("<a/>"));

        _ = slide.Shapes.Shapes.Remove(shape);

        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_FromAGroupOutsideAnyTreeRetargetsNothing()
    {
        using Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide);
        Comment comment = AddModern(presentation, slide, new ShapeAnchor(shape.Id, null));
        var detached = new GroupShape();
        detached.Shapes.Add(new AutoShape());

        detached.Shapes.RemoveAt(0);

        Assert.AreEqual(new ShapeAnchor(shape.Id, null), comment.Anchor);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }
}
