// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Comments;

/// <summary>
/// Tests of the comment model and the slide comment collection: the choice of storage, the creation time from the
/// <see cref="TimeProvider"/>, the depth-first enumeration in slide order, ref numbers that are never reused and the removal of
/// comments (T07.04.02, FR-DOM-163, FR-DOM-164, FR-DOM-173, FR-DOM-174, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-163")]
[Requirement("FR-DOM-164")]
[Requirement("FR-DOM-173")]
[Requirement("FR-DOM-174")]
public sealed class CommentModelTests
{
    private static readonly Guid s_seed = new("5c0d3a7e-91f2-4b6c-a1d4-27e8b0c9f314");
    private static readonly DateTimeOffset s_noon = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    // ---- Fixtures ----

    /// <summary>A clock that returns the time it is given, so that tests assert exact creation times.</summary>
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

    private static int[] RefNumbers(IEnumerable<Comment> comments)
    {
        return [.. comments.Select(static c => c.RefNumber)];
    }

    // ---- Add: storage choice (FR-DOM-164) ----

    [TestMethod]
    public void Add_OnNewPresentation_IsModernWithTheTimeFromTheTimeProvider()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");

        Comment comment = slide.Comments.Add(author, "Check this");

        Assert.AreEqual(CommentStorage.Modern, presentation.CommentStorage);
        Assert.AreEqual(CommentStorage.Modern, comment.Storage);
        Assert.AreEqual(s_noon, comment.Created);
        Assert.AreEqual("Check this", comment.Text);
        Assert.AreSame(author, comment.Author);
        Assert.IsNull(comment.Position);
        Assert.IsNull(comment.Parent);
        Assert.AreEqual(0, comment.Replies.Count);
    }

    [TestMethod]
    public void Add_TakesTheCurrentTimeOfTheClockAtEachCall()
    {
        var clock = new FixedTimeProvider(s_noon);
        using Presentation presentation = NewPresentation(clock);
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");

        Comment first = slide.Comments.Add(author, "one");
        clock.Now = s_noon.AddHours(3);
        Comment second = slide.Comments.Add(author, "two");

        Assert.AreEqual(s_noon, first.Created);
        Assert.AreEqual(s_noon.AddHours(3), second.Created);
    }

    [TestMethod]
    public void Add_CreatedOption_WinsOverTheClock()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        var given = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.FromHours(2));

        Comment comment = slide.Comments.Add(author, "t", new CommentOptions { Created = given });

        Assert.AreEqual(given, comment.Created);
        Assert.AreEqual(TimeSpan.FromHours(2), comment.Created!.Value.Offset);
    }

    [TestMethod]
    public void Add_PositionOption_IsKept()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        var position = new Point2D(new Length(914_400), new Length(457_200));

        Comment comment = slide.Comments.Add(author, "t", new CommentOptions { Position = position });

        Assert.AreEqual(position, comment.Position);
    }

    [TestMethod]
    public void Add_StorageOption_WinsOverThePresentation()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");

        Comment legacy = slide.Comments.Add(author, "l", new CommentOptions { Storage = CommentStorage.Legacy });
        presentation.CommentStorage = CommentStorage.Legacy;
        Comment modern = slide.Comments.Add(author, "m", new CommentOptions { Storage = CommentStorage.Modern });

        Assert.AreEqual(CommentStorage.Legacy, legacy.Storage);
        Assert.AreEqual(CommentStorage.Modern, modern.Storage);
    }

    [TestMethod]
    public void Add_PresentationStorageLegacy_AddsLegacyComments()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        presentation.CommentStorage = CommentStorage.Legacy;

        Comment comment = slide.Comments.Add(author, "t");

        Assert.AreEqual(CommentStorage.Legacy, comment.Storage);
    }

    [TestMethod]
    public void Add_AsLoadedWithoutComments_IsModern()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        presentation.CommentStorage = CommentStorage.AsLoaded;

        Comment comment = slide.Comments.Add(author, "t");

        Assert.AreEqual(CommentStorage.Modern, comment.Storage);
    }

    [TestMethod]
    public void Add_AsLoadedWithComments_FollowsTheFirstCommentInDocumentOrder()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        presentation.CommentStorage = CommentStorage.AsLoaded;
        Comment legacyOnSecond = second.Comments.AddLoaded(author, "old", CommentStorage.Legacy, null, null);
        Comment modernOnFirst = first.Comments.AddLoaded(author, "new", CommentStorage.Modern, null, null);

        Comment followsFirst = second.Comments.Add(author, "a");
        modernOnFirst.Remove();
        followsFirst.Remove();
        Comment followsLegacy = first.Comments.Add(author, "b");

        Assert.AreEqual(CommentStorage.Modern, followsFirst.Storage);
        Assert.AreEqual(CommentStorage.Legacy, followsLegacy.Storage);
        Assert.AreEqual(CommentStorage.Legacy, legacyOnSecond.Storage);
    }

    [TestMethod]
    public void Add_StorageOptionAsLoaded_IsTheSameAsNotGiven()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        presentation.CommentStorage = CommentStorage.Legacy;

        Comment comment = slide.Comments.Add(author, "t", new CommentOptions { Storage = CommentStorage.AsLoaded });

        Assert.AreEqual(CommentStorage.Legacy, comment.Storage);
    }

    // ---- Add: validation and registration ----

    [TestMethod]
    public void Add_InvalidArguments_ThrowAndChangeNothing()
    {
        using Presentation presentation = NewPresentation();
        using Presentation other = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor foreign = other.CommentAuthors.Add("Bob", "B");
        CommentAuthor removed = presentation.CommentAuthors.Add("Cy", "C");
        presentation.CommentAuthors.Remove(removed);
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => slide.Comments.Add(null!, "t"));
        Assert.ThrowsExactly<ArgumentNullException>(() => slide.Comments.Add(author, null!));
        Assert.ThrowsExactly<ArgumentException>(() => slide.Comments.Add(foreign, "t"));
        Assert.ThrowsExactly<ArgumentException>(() => slide.Comments.Add(removed, "t"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => slide.Comments.Add(author, "t", new CommentOptions { Storage = (CommentStorage)99 }));

        Assert.AreEqual(0, slide.Comments.Count);
        Assert.AreEqual(0, author.Comments.Count);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Add_AttachesToTheSlideRegistersWithTheAuthorAndRaisesTheVersionOnce()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        long before = presentation.Version;

        Comment first = slide.Comments.Add(ada, "one");
        long afterFirst = presentation.Version;
        Comment second = slide.Comments.Add(bob, "two");
        Comment third = slide.Comments.Add(ada, "three");

        Assert.AreEqual(before + 1, afterFirst);
        Assert.AreEqual(afterFirst + 2, presentation.Version);
        Assert.AreSame(slide, ((ModelNode)first).Parent);
        Assert.AreSame(slide, first.Slide);
        Assert.AreSame(presentation, first.Presentation);
        CollectionAssert.AreEqual(new[] { first, second, third }, slide.Comments.ToArray());
        CollectionAssert.AreEqual(new[] { first, third }, ada.Comments.ToArray());
        CollectionAssert.AreEqual(new[] { second }, bob.Comments.ToArray());
    }

    [TestMethod]
    public void Comments_OfASlide_IsOneLiveCollectionAndEmptyForANewSlide()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");

        SlideCommentCollection comments = slide.Comments;
        Comment comment = comments.Add(author, "t");

        Assert.AreEqual(0, AddSlide(presentation).Comments.Count);
        Assert.AreSame(comments, slide.Comments);
        Assert.AreEqual(1, comments.Count);
        Assert.AreSame(comment, comments[0]);
        Assert.IsTrue(comments.Contains(comment));
    }

    // ---- Properties ----

    [TestMethod]
    public void Setters_ChangeTheValueAndRaiseTheVersionOnlyWhenItDiffers()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(author, "old");
        long version = presentation.Version;
        DateTimeOffset when = s_noon.AddDays(1);
        var position = new Point2D(new Length(1), new Length(2));

        comment.Text = "old";
        comment.Created = s_noon;
        comment.Position = null;
        Assert.AreEqual(version, presentation.Version);

        comment.Text = "new";
        comment.Created = when;
        comment.Position = position;
        Assert.AreEqual(version + 3, presentation.Version);
        Assert.AreEqual("new", comment.Text);
        Assert.AreEqual(when, comment.Created);
        Assert.AreEqual(position, comment.Position);

        comment.Created = null;
        comment.Position = null;
        Assert.IsNull(comment.Created);
        Assert.IsNull(comment.Position);
        Assert.AreEqual(version + 5, presentation.Version);
    }

    [TestMethod]
    public void Text_Null_ThrowsAndChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment comment = slide.Comments.Add(presentation.CommentAuthors.Add("Ada", "A"), "keep");

        Assert.ThrowsExactly<ArgumentNullException>(() => comment.Text = null!);

        Assert.AreEqual("keep", comment.Text);
    }

    [TestMethod]
    public void CommentStorage_Setter_ValidatesAndRaisesTheVersionOnlyOnChange()
    {
        using Presentation presentation = NewPresentation();
        long version = presentation.Version;

        presentation.CommentStorage = CommentStorage.Modern;
        Assert.AreEqual(version, presentation.Version);

        presentation.CommentStorage = CommentStorage.Legacy;
        Assert.AreEqual(CommentStorage.Legacy, presentation.CommentStorage);
        Assert.AreEqual(version + 1, presentation.Version);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.CommentStorage = (CommentStorage)7);
        Assert.AreEqual(CommentStorage.Legacy, presentation.CommentStorage);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void Create_StartsAtVersionZeroWithModernStorageAndTheGivenClock()
    {
        var clock = new FixedTimeProvider(s_noon);
        using Presentation presentation = NewPresentation(clock);

        Assert.AreEqual(0L, presentation.Version);
        Assert.AreEqual(CommentStorage.Modern, presentation.CommentStorage);
        Assert.AreSame(clock, presentation.TimeProvider);
    }

    // ---- Enumeration (FR-DOM-173) ----

    [TestMethod]
    public void EnumerateComments_IsDepthFirstInSlideOrder()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        Slide third = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");

        // Created out of slide order on purpose: the enumeration follows the slides, not the creation order.
        Comment onSecond = second.Comments.Add(ada, "s2c1");
        Comment onFirstA = first.Comments.Add(ada, "s1c1");
        Comment onFirstB = first.Comments.Add(bob, "s1c2");
        Comment replyToA1 = onFirstA.AddReplyCore(bob, "r1", null, null);
        Comment replyToA2 = onFirstA.AddReplyCore(ada, "r2", null, null);
        Comment replyToB = onFirstB.AddReplyCore(ada, "r3", null, null);
        Comment replyOnSecond = onSecond.AddReplyCore(bob, "r4", null, null);

        Comment[] expected = [onFirstA, replyToA1, replyToA2, onFirstB, replyToB, onSecond, replyOnSecond];
        CollectionAssert.AreEqual(expected, presentation.EnumerateComments().ToArray());
        Assert.AreEqual(0, third.Comments.Count);
    }

    [TestMethod]
    public void EnumerateComments_WithoutCommentsOrSlides_IsEmpty()
    {
        using Presentation presentation = NewPresentation();
        Assert.AreEqual(0, presentation.EnumerateComments().Count());

        AddSlide(presentation);
        Assert.AreEqual(0, presentation.EnumerateComments().Count());
    }

    [TestMethod]
    public void EnumerateComments_LeavesOutTheCommentsOfARemovedSlide()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment kept = second.Comments.Add(author, "kept");
        first.Comments.Add(author, "gone");

        presentation.Slides.DetachItem(first);

        CollectionAssert.AreEqual(new[] { kept }, presentation.EnumerateComments().ToArray());
    }

    // ---- Ref numbers (FR-DOM-174) ----

    [TestMethod]
    public void RefNumbers_AreAllocatedInCreationOrderStartingAtOne()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");

        Comment a = first.Comments.Add(author, "a");
        Comment b = first.Comments.Add(author, "b");
        Comment c = second.Comments.Add(author, "c");
        Comment reply = a.AddReplyCore(author, "r", null, null);

        int[] expected = [1, 2, 3, 4];
        CollectionAssert.AreEqual(expected, new[] { a.RefNumber, b.RefNumber, c.RefNumber, reply.RefNumber });
    }

    [TestMethod]
    public void RefNumbers_AreNeverReusedAfterDeletions()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment one = slide.Comments.Add(author, "1");
        Comment two = slide.Comments.Add(author, "2");
        Comment three = slide.Comments.Add(author, "3");
        Comment replyToThree = three.AddReplyCore(author, "r", null, null);

        two.Remove();
        replyToThree.Remove();
        Comment four = slide.Comments.Add(author, "4");
        three.Remove();
        one.Remove();
        Comment five = slide.Comments.Add(author, "5");
        Comment sixReply = five.AddReplyCore(author, "6", null, null);

        Assert.AreEqual(4, replyToThree.RefNumber);
        Assert.AreEqual(5, four.RefNumber);
        Assert.AreEqual(6, five.RefNumber);
        Assert.AreEqual(7, sixReply.RefNumber);
        Assert.AreEqual(2, two.RefNumber, "A removed comment keeps its number.");
        int[] remaining = [5, 6, 7];
        CollectionAssert.AreEqual(remaining, RefNumbers(presentation.EnumerateComments()));
    }

    [TestMethod]
    public void RefNumbers_AfterAuthorRemoval_AreNotReused()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        slide.Comments.Add(ada, "1");
        slide.Comments.Add(bob, "2");

        presentation.CommentAuthors.Remove(ada);
        Comment next = slide.Comments.Add(bob, "3");

        Assert.AreEqual(3, next.RefNumber);
    }

    [TestMethod]
    public void RefNumbers_WithTheSameSeedAndCalls_AreTheSame()
    {
        int[] Run()
        {
            using Presentation presentation = NewPresentation();
            Slide slide = AddSlide(presentation);
            CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
            Comment a = slide.Comments.Add(author, "a");
            slide.Comments.Add(author, "b").Remove();
            a.AddReplyCore(author, "r", null, null);
            slide.Comments.Add(author, "c");
            return RefNumbers(presentation.EnumerateComments());
        }

        CollectionAssert.AreEqual(Run(), Run());
        int[] expected = [1, 3, 4];
        CollectionAssert.AreEqual(expected, Run());
    }

    // ---- Remove (FR-DOM-162, INV-DOM-6) ----

    [TestMethod]
    public void Remove_TopLevel_DetachesItWithItsRepliesAndForgetsThemAtTheirAuthors()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        Comment keep = slide.Comments.Add(ada, "keep");
        Comment top = slide.Comments.Add(ada, "top");
        Comment reply = top.AddReplyCore(bob, "reply", null, null);
        long before = presentation.Version;

        top.Remove();

        Assert.AreEqual(before + 1, presentation.Version);
        CollectionAssert.AreEqual(new[] { keep }, slide.Comments.ToArray());
        CollectionAssert.AreEqual(new[] { keep }, ada.Comments.ToArray());
        Assert.AreEqual(0, bob.Comments.Count);
        Assert.IsNull(top.Slide);
        Assert.IsNull(top.Presentation);
        Assert.IsNull(reply.Slide, "A reply of a removed comment is not on a slide either.");
        Assert.AreSame(top, reply.Parent);
        CollectionAssert.AreEqual(new[] { reply }, top.Replies.ToArray());
    }

    [TestMethod]
    public void Remove_Reply_LeavesTheParent()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment top = slide.Comments.Add(author, "top");
        Comment first = top.AddReplyCore(author, "one", null, null);
        Comment second = top.AddReplyCore(author, "two", null, null);

        first.Remove();

        CollectionAssert.AreEqual(new[] { second }, top.Replies.ToArray());
        CollectionAssert.AreEqual(new[] { top, second }, author.Comments.ToArray());
        Assert.IsNull(first.Parent);
        Assert.IsNull(first.Slide);
    }

    [TestMethod]
    public void Remove_Twice_DoesNothingTheSecondTime()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Comment comment = slide.Comments.Add(presentation.CommentAuthors.Add("Ada", "A"), "t");
        comment.Remove();
        long version = presentation.Version;

        comment.Remove();

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(0, slide.Comments.Count);
    }

    [TestMethod]
    public void RemovingAnAuthor_RemovesTheirCommentsAndRepliesAndTheRepliesToThem()
    {
        using Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        Comment adaTop = first.Comments.Add(ada, "ada top");
        Comment bobReplyToAda = adaTop.AddReplyCore(bob, "bob on ada", null, null);
        Comment bobTop = first.Comments.Add(bob, "bob top");
        Comment adaReplyToBob = bobTop.AddReplyCore(ada, "ada on bob", null, null);
        Comment bobOnSecond = second.Comments.Add(bob, "bob second");

        presentation.CommentAuthors.Remove(ada);

        CollectionAssert.AreEqual(new[] { bobTop, bobOnSecond }, presentation.EnumerateComments().ToArray());
        CollectionAssert.AreEqual(new[] { bobTop, bobOnSecond }, bob.Comments.ToArray());
        Assert.AreEqual(0, bobTop.Replies.Count);
        Assert.IsNull(adaTop.Slide);
        Assert.IsNull(bobReplyToAda.Slide);
        Assert.IsNull(adaReplyToBob.Slide);
    }

    [TestMethod]
    public void ClearingTheAuthors_RemovesEveryComment()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        Comment top = slide.Comments.Add(ada, "t");
        top.AddReplyCore(bob, "r", null, null);

        presentation.CommentAuthors.Clear();

        Assert.AreEqual(0, slide.Comments.Count);
        Assert.AreEqual(0, presentation.EnumerateComments().Count());
    }

    // ---- Replies ----

    [TestMethod]
    public void AddReplyCore_TakesTheStorageOfTheParentAndRegistersWithTheAuthor()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        presentation.CommentStorage = CommentStorage.Modern;
        Comment legacy = slide.Comments.Add(ada, "l", new CommentOptions { Storage = CommentStorage.Legacy });

        Comment reply = legacy.AddReplyCore(bob, "r", s_noon, null);

        Assert.AreEqual(CommentStorage.Legacy, reply.Storage);
        Assert.AreSame(legacy, reply.Parent);
        Assert.AreSame(slide, reply.Slide);
        Assert.AreEqual(s_noon, reply.Created);
        CollectionAssert.AreEqual(new[] { reply }, legacy.Replies.ToArray());
        CollectionAssert.AreEqual(new[] { reply }, bob.Comments.ToArray());
        Assert.AreEqual(0, reply.Replies.Count);
    }

    [TestMethod]
    public void AddReplyCore_ToAReplyOrARemovedComment_Throws()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment top = slide.Comments.Add(author, "t");
        Comment reply = top.AddReplyCore(author, "r", null, null);
        Comment removed = slide.Comments.Add(author, "x");
        removed.Remove();

        Assert.ThrowsExactly<InvalidOperationException>(() => reply.AddReplyCore(author, "rr", null, null));
        Assert.ThrowsExactly<InvalidOperationException>(() => removed.AddReplyCore(author, "rr", null, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => top.AddReplyCore(null!, "rr", null, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => top.AddReplyCore(author, null!, null, null));
        Assert.AreEqual(0, reply.Replies.Count);
    }

    // ---- AddLoaded (format readers) ----

    [TestMethod]
    public void AddLoaded_KeepsTheStorageAndTheMissingCreationTimeAndIgnoresTheClockAndTheChoice()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        presentation.CommentStorage = CommentStorage.Modern;
        var position = new Point2D(new Length(10), new Length(20));

        Comment comment = slide.Comments.AddLoaded(author, "t", CommentStorage.Legacy, null, position);

        Assert.AreEqual(CommentStorage.Legacy, comment.Storage);
        Assert.IsNull(comment.Created);
        Assert.AreEqual(position, comment.Position);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => slide.Comments.AddLoaded(author, "t", CommentStorage.AsLoaded, null, null));
    }
}
