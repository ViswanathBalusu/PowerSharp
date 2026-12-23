// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Comments;

/// <summary>
/// Tests of replies, the status of modern comments and the optional modern attributes: the flattening of replies to replies,
/// the storage and the time of a reply, the refusal of a status on a legacy comment and the defaults of the attributes
/// (T07.04.03, FR-DOM-165, FR-DOM-166, FR-DOM-172, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-165")]
[Requirement("FR-DOM-166")]
[Requirement("FR-DOM-172")]
public sealed class CommentReplyTests
{
    private static readonly Guid s_seed = new("8d1f6b02-47a3-4c95-b8e0-3a5c91d7f246");
    private static readonly DateTimeOffset s_noon = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedTimeProvider : TimeProvider
    {
        public FixedTimeProvider(DateTimeOffset now)
        {
            Now = now;
        }

        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            return Now;
        }
    }

    private static Presentation NewPresentation(TimeProvider? clock = null)
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = clock ?? new FixedTimeProvider(s_noon) });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static Comment AddComment(Presentation presentation, CommentStorage storage, out Slide slide, out CommentAuthor author)
    {
        slide = AddSlide(presentation);
        author = presentation.CommentAuthors.Add("Ada", "A");
        return slide.Comments.Add(author, "root", new CommentOptions { Storage = storage });
    }

    // ---- AddReply (FR-DOM-165) ----

    [TestMethod]
    [DataRow(CommentStorage.Legacy)]
    [DataRow(CommentStorage.Modern)]
    public void AddReply_AttachesToTheTopLevelCommentInBothStorages(CommentStorage storage)
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, storage, out Slide slide, out CommentAuthor ada);
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");

        Comment reply = root.AddReply(bob, "answer");

        Assert.AreEqual(storage, reply.Storage);
        Assert.AreSame(root, reply.Parent);
        Assert.AreSame(slide, reply.Slide);
        Assert.AreSame(bob, reply.Author);
        Assert.AreEqual("answer", reply.Text);
        Assert.AreEqual(s_noon, reply.Created);
        Assert.IsNull(reply.Position);
        Assert.AreEqual(0, reply.Replies.Count);
        CollectionAssert.AreEqual(new[] { reply }, root.Replies.ToArray());
        CollectionAssert.AreEqual(new[] { reply }, bob.Comments.ToArray());
        CollectionAssert.AreEqual(new[] { root }, slide.Comments.ToArray());
        CollectionAssert.AreEqual(new[] { root }, ada.Comments.ToArray());
    }

    [TestMethod]
    public void AddReply_ToAReply_AttachesToTheTopLevelCommentInOrder()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out CommentAuthor ada);

        Comment first = root.AddReply(ada, "first");
        Comment second = first.AddReply(ada, "to the first");
        Comment third = second.AddReply(ada, "to the second");

        Assert.AreSame(root, second.Parent);
        Assert.AreSame(root, third.Parent);
        CollectionAssert.AreEqual(new[] { first, second, third }, root.Replies.ToArray());
        Assert.AreEqual(0, first.Replies.Count);
        Assert.AreEqual(0, second.Replies.Count);
        Assert.AreEqual(0, third.Replies.Count);
    }

    [TestMethod]
    public void AddReply_AllocatesRefNumbersAfterTheCommentsAndEnumeratesDepthFirst()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Legacy, out Slide slide, out CommentAuthor ada);
        Comment reply = root.AddReply(ada, "r1");
        Comment other = slide.Comments.Add(ada, "second root");
        Comment late = reply.AddReply(ada, "r2");

        Assert.AreEqual(1, root.RefNumber);
        Assert.AreEqual(2, reply.RefNumber);
        Assert.AreEqual(3, other.RefNumber);
        Assert.AreEqual(4, late.RefNumber);
        CollectionAssert.AreEqual(new[] { root, reply, late, other }, presentation.EnumerateComments().ToArray());
    }

    [TestMethod]
    public void AddReply_CreatedGiven_WinsOverTheClockAndTheClockIsReadAtEachCall()
    {
        var clock = new FixedTimeProvider(s_noon);
        using Presentation presentation = NewPresentation(clock);
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out CommentAuthor ada);
        var given = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.FromHours(-5));

        Comment explicitTime = root.AddReply(ada, "given", given);
        clock.Now = s_noon.AddMinutes(90);
        Comment clockTime = root.AddReply(ada, "clock");

        Assert.AreEqual(given, explicitTime.Created);
        Assert.AreEqual(TimeSpan.FromHours(-5), explicitTime.Created!.Value.Offset);
        Assert.AreEqual(s_noon.AddMinutes(90), clockTime.Created);
    }

    [TestMethod]
    public void AddReply_RaisesTheVersionOnce()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out CommentAuthor ada);
        long version = presentation.Version;

        root.AddReply(ada, "r");

        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void AddReply_InvalidArguments_ThrowAndChangeNothing()
    {
        using Presentation presentation = NewPresentation();
        using Presentation other = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out CommentAuthor ada);
        CommentAuthor foreign = other.CommentAuthors.Add("Bob", "B");
        CommentAuthor removed = presentation.CommentAuthors.Add("Cy", "C");
        presentation.CommentAuthors.Remove(removed);
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => root.AddReply(null!, "t"));
        Assert.ThrowsExactly<ArgumentNullException>(() => root.AddReply(ada, null!));
        Assert.ThrowsExactly<ArgumentException>(() => root.AddReply(foreign, "t"));
        Assert.ThrowsExactly<ArgumentException>(() => root.AddReply(removed, "t"));

        Assert.AreEqual(0, root.Replies.Count);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void AddReply_ToARemovedComment_OrToAReplyOfARemovedComment_Throws()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out CommentAuthor ada);
        Comment reply = root.AddReply(ada, "r");
        Comment removedReply = root.AddReply(ada, "gone");
        removedReply.Remove();

        Assert.ThrowsExactly<InvalidOperationException>(() => removedReply.AddReply(ada, "t"));

        root.Remove();

        Assert.ThrowsExactly<InvalidOperationException>(() => root.AddReply(ada, "t"));
        Assert.ThrowsExactly<InvalidOperationException>(() => reply.AddReply(ada, "t"));
        Assert.AreEqual(1, root.Replies.Count);
    }

    // ---- Status (FR-DOM-166) ----

    [TestMethod]
    public void Status_OfAModernComment_IsActiveUntilSet()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out CommentAuthor ada);
        Comment reply = root.AddReply(ada, "r");
        long version = presentation.Version;

        Assert.AreEqual(CommentStatus.Active, root.Status);
        Assert.AreEqual(CommentStatus.Active, reply.Status);

        root.Status = CommentStatus.Resolved;
        reply.Status = CommentStatus.Closed;

        Assert.AreEqual(CommentStatus.Resolved, root.Status);
        Assert.AreEqual(CommentStatus.Closed, reply.Status);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Status_SameValue_RaisesNoVersionAndNullRestoresActive()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out _);
        long version = presentation.Version;

        root.Status = CommentStatus.Active;
        Assert.AreEqual(version, presentation.Version);

        root.Status = CommentStatus.Closed;
        root.Status = null;

        Assert.AreEqual(CommentStatus.Active, root.Status);
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void Status_UndefinedValue_ThrowsAndChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Modern, out _, out _);
        root.Status = CommentStatus.Resolved;
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => root.Status = (CommentStatus)9);

        Assert.AreEqual(CommentStatus.Resolved, root.Status);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Status_OfALegacyComment_IsNullAndSettingItThrows()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Legacy, out _, out CommentAuthor ada);
        Comment reply = root.AddReply(ada, "r");
        long version = presentation.Version;

        Assert.IsNull(root.Status);
        Assert.IsNull(reply.Status);
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Status = CommentStatus.Resolved);
        Assert.ThrowsExactly<InvalidOperationException>(() => root.Status = null);
        Assert.ThrowsExactly<InvalidOperationException>(() => reply.Status = CommentStatus.Closed);

        Assert.IsNull(root.Status);
        Assert.IsNull(reply.Status);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- The optional modern attributes (FR-DOM-172) ----

    [TestMethod]
    public void ModernAttributes_DefaultToNullOnEveryComment()
    {
        using Presentation presentation = NewPresentation();
        Comment modern = AddComment(presentation, CommentStorage.Modern, out Slide slide, out CommentAuthor ada);
        Comment legacy = slide.Comments.Add(ada, "l", new CommentOptions { Storage = CommentStorage.Legacy });
        Comment reply = modern.AddReply(ada, "r");

        foreach (Comment comment in new[] { modern, legacy, reply })
        {
            Assert.IsNull(comment.StartDate);
            Assert.IsNull(comment.DueDate);
            Assert.IsNull(comment.AssignedTo);
            Assert.IsNull(comment.Complete);
            Assert.IsNull(comment.Title);
        }
    }

    [TestMethod]
    public void ModernAttributes_OfAModernComment_AreSetClearedAndRaiseTheVersionOnlyOnChange()
    {
        using Presentation presentation = NewPresentation();
        Comment comment = AddComment(presentation, CommentStorage.Modern, out _, out _);
        var start = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.FromHours(1));
        var due = new DateTimeOffset(2026, 12, 18, 17, 0, 0, TimeSpan.Zero);
        const string Assignee = "{11111111-2222-3333-4444-555555555555}";
        long version = presentation.Version;

        comment.StartDate = start;
        comment.DueDate = due;
        comment.AssignedTo = Assignee;
        comment.Complete = 40;
        comment.Title = "Review";

        Assert.AreEqual(start, comment.StartDate);
        Assert.AreEqual(due, comment.DueDate);
        Assert.AreEqual(Assignee, comment.AssignedTo);
        Assert.AreEqual(40, comment.Complete);
        Assert.AreEqual("Review", comment.Title);
        Assert.AreEqual(version + 5, presentation.Version);

        comment.StartDate = start;
        comment.DueDate = due;
        comment.AssignedTo = Assignee;
        comment.Complete = 40;
        comment.Title = "Review";
        Assert.AreEqual(version + 5, presentation.Version);

        comment.StartDate = null;
        comment.DueDate = null;
        comment.AssignedTo = null;
        comment.Complete = null;
        comment.Title = null;
        Assert.IsNull(comment.StartDate);
        Assert.IsNull(comment.DueDate);
        Assert.IsNull(comment.AssignedTo);
        Assert.IsNull(comment.Complete);
        Assert.IsNull(comment.Title);
        Assert.AreEqual(version + 10, presentation.Version);
    }

    [TestMethod]
    public void ModernAttributes_OnALegacyCommentOrAReply_RefuseValuesButAcceptClearing()
    {
        using Presentation presentation = NewPresentation();
        Comment legacy = AddComment(presentation, CommentStorage.Legacy, out Slide slide, out CommentAuthor ada);
        Comment modern = slide.Comments.Add(ada, "m", new CommentOptions { Storage = CommentStorage.Modern });
        Comment reply = modern.AddReply(ada, "r");
        long version = presentation.Version;

        foreach (Comment comment in new[] { legacy, reply })
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => comment.StartDate = s_noon);
            Assert.ThrowsExactly<InvalidOperationException>(() => comment.DueDate = s_noon);
            Assert.ThrowsExactly<InvalidOperationException>(() => comment.AssignedTo = "x");
            Assert.ThrowsExactly<InvalidOperationException>(() => comment.Complete = 1);
            Assert.ThrowsExactly<InvalidOperationException>(() => comment.Title = "t");
            comment.StartDate = null;
            comment.DueDate = null;
            comment.AssignedTo = null;
            comment.Complete = null;
            comment.Title = null;
        }

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Complete_Negative_ThrowsAndChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Comment comment = AddComment(presentation, CommentStorage.Modern, out _, out _);
        comment.Complete = 10;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => comment.Complete = -1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => comment.Complete = 101);

        Assert.AreEqual(10, comment.Complete);
    }

    [TestMethod]
    public void Position_OfAReplyAddedByAReader_IsKept()
    {
        using Presentation presentation = NewPresentation();
        Comment root = AddComment(presentation, CommentStorage.Legacy, out _, out CommentAuthor ada);
        var position = new Point2D(new Length(1_587), new Length(3_175));

        Comment reply = root.AddReplyCore(ada, "r", null, position);

        Assert.AreEqual(position, reply.Position);
        Assert.IsNull(reply.Created);
    }
}
