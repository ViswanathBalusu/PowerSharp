// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Comments;

/// <summary>
/// Tests of the comment authors: ID allocation, the finders and the cascade of removing an author (T07.04.01, FR-DOM-160,
/// FR-DOM-161, FR-DOM-162, INV-DOM-6, spec 07 sections 3.4, 6.8 and 6.10).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-160")]
[Requirement("FR-DOM-161")]
[Requirement("FR-DOM-162")]
public sealed class CommentAuthorTests
{
    private static readonly Guid s_seed = new("9b2f0f6e-3c1d-4f6a-8a52-0d4c7a1e5b33");

    // ---- Fixtures ----

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    /// <summary>
    /// A stand-in for the comment of T07.04.02: it registers with its author, carries replies and removes itself and them the
    /// way the real comment does when its author is removed.
    /// </summary>
    private sealed class FakeComment : IAuthoredComment
    {
        public FakeComment(CommentAuthor author, FakeComment? parent = null)
        {
            Author = author;
            Parent = parent;
            author.RegisterComment(this);
            parent?.Replies.Add(this);
        }

        public CommentAuthor Author { get; }

        public FakeComment? Parent { get; }

        public List<FakeComment> Replies { get; } = [];

        public bool Removed { get; private set; }

        public int RemoveCalls { get; private set; }

        public void RemoveForAuthorRemoval()
        {
            RemoveCalls++;
            Remove();
        }

        private void Remove()
        {
            if (Removed)
            {
                return;
            }

            Removed = true;
            Author.UnregisterComment(this);
            Parent?.Replies.Remove(this);
            foreach (FakeComment reply in Replies.ToArray())
            {
                reply.Remove();
            }
        }
    }

    // ---- Add: identities and defaults (FR-DOM-161) ----

    [TestMethod]
    public void Add_FirstAuthor_HasLegacyIdZeroAndTheDocumentedDefaults()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor author = presentation.CommentAuthors.Add("Ada Lovelace", "AL");

        Assert.AreEqual("Ada Lovelace", author.Name);
        Assert.AreEqual("AL", author.Initials);
        Assert.AreEqual(0u, author.LegacyId);
        Assert.IsNotNull(author.ModernId);
        Assert.AreEqual("None", author.ProviderId);
        Assert.AreEqual("Ada Lovelace", author.UserId);
        Assert.AreEqual(0, author.ColorIndex);
        Assert.AreSame(presentation, author.Presentation);
        Assert.IsNull(author.Parent);
        Assert.AreEqual(1, presentation.CommentAuthors.Count);
    }

    [TestMethod]
    public void Add_Several_LegacyIdsAreLargestPlusOneAndColorsDiffer()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor a = presentation.CommentAuthors.Add("A", "A");
        CommentAuthor b = presentation.CommentAuthors.Add("B", "B");
        CommentAuthor c = presentation.CommentAuthors.Add("C", "C");

        CollectionAssert.AreEqual(new uint?[] { 0, 1, 2 }, new[] { a.LegacyId, b.LegacyId, c.LegacyId });
        Assert.AreEqual(0, a.ColorIndex);
        Assert.AreEqual(1, b.ColorIndex);
        Assert.AreEqual(2, c.ColorIndex);
        CollectionAssert.AreEqual(new[] { a, b, c }, presentation.CommentAuthors.ToArray());
    }

    [TestMethod]
    public void Add_ModernIds_AreTheUuid5SequenceOfTheSeedAndAreDistinct()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor a = presentation.CommentAuthors.Add("A", "A");
        CommentAuthor b = presentation.CommentAuthors.Add("B", "B");

        Assert.AreEqual(GuidIdAllocator.CreateNameBased(s_seed, "commentAuthor:1"), a.ModernId);
        Assert.AreEqual(GuidIdAllocator.CreateNameBased(s_seed, "commentAuthor:2"), b.ModernId);
        Assert.AreNotEqual(a.ModernId, b.ModernId);
        Assert.IsTrue(presentation.Ids.IsGuidUsed(a.ModernId!.Value));
    }

    [TestMethod]
    public void Add_SameSeedAndSameCalls_GiveTheSameIdentifiers()
    {
        using Presentation first = NewPresentation();
        using Presentation second = NewPresentation();

        CommentAuthor a1 = first.CommentAuthors.Add("A", "A");
        CommentAuthor a2 = second.CommentAuthors.Add("A", "A");

        Assert.AreEqual(a1.LegacyId, a2.LegacyId);
        Assert.AreEqual(a1.ModernId, a2.ModernId);
    }

    [TestMethod]
    public void Add_SameNameTwice_CreatesTwoAuthors()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor a = presentation.CommentAuthors.Add("Same", "S");
        CommentAuthor b = presentation.CommentAuthors.Add("Same", "S");

        Assert.AreNotSame(a, b);
        Assert.AreNotEqual(a.LegacyId, b.LegacyId);
        Assert.AreEqual(2, presentation.CommentAuthors.Count);
    }

    [TestMethod]
    public void Add_AfterTheLargestAuthorWasRemoved_DoesNotReuseItsLegacyId()
    {
        using Presentation presentation = NewPresentation();
        presentation.CommentAuthors.Add("A", "A");
        CommentAuthor b = presentation.CommentAuthors.Add("B", "B");
        Assert.IsTrue(presentation.CommentAuthors.Remove(b));

        CommentAuthor c = presentation.CommentAuthors.Add("C", "C");

        Assert.AreEqual(2u, c.LegacyId);
    }

    [TestMethod]
    public void Add_NullArguments_Throw()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.Add(null!, "A"));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.Add("A", null!));
        Assert.AreEqual(0, presentation.CommentAuthors.Count);
    }

    [TestMethod]
    public void Add_EmptyNameAndInitials_AreAccepted()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor author = presentation.CommentAuthors.Add(string.Empty, string.Empty);

        Assert.AreEqual(string.Empty, author.Name);
        Assert.AreEqual(string.Empty, author.UserId);
    }

    [TestMethod]
    public void Add_RecordsOneInsertAndRaisesTheVersionOnce()
    {
        using Presentation presentation = NewPresentation();
        long before = presentation.Version;

        presentation.CommentAuthors.Add("A", "A");

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void CommentAuthors_IsTheSameCollectionOnEveryRead()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthorCollection first = presentation.CommentAuthors;
        CommentAuthorCollection second = presentation.CommentAuthors;
        Assert.AreSame(first, second);
        Assert.AreEqual(0, presentation.CommentAuthors.Count);
    }

    // ---- Properties (FR-DOM-160) ----

    [TestMethod]
    public void Setters_ChangeTheValueAndRaiseTheVersionOnlyWhenItDiffers()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("A", "A");

        long version = presentation.Version;
        author.Name = "Grace";
        author.Initials = "GH";
        author.UserId = "user-1";
        author.ProviderId = "AD";
        author.ColorIndex = 5;

        Assert.AreEqual(version + 5, presentation.Version);
        Assert.AreEqual("Grace", author.Name);
        Assert.AreEqual("GH", author.Initials);
        Assert.AreEqual("user-1", author.UserId);
        Assert.AreEqual("AD", author.ProviderId);
        Assert.AreEqual(5, author.ColorIndex);

        author.Name = "Grace";
        author.Initials = "GH";
        author.UserId = "user-1";
        author.ProviderId = "AD";
        author.ColorIndex = 5;

        Assert.AreEqual(version + 5, presentation.Version);
    }

    [TestMethod]
    public void Setters_UserAndProviderAcceptNull()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("A", "A");

        author.UserId = null;
        author.ProviderId = null;

        Assert.IsNull(author.UserId);
        Assert.IsNull(author.ProviderId);
    }

    [TestMethod]
    public void Setters_InvalidValues_ThrowAndChangeNothing()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("A", "B");
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => author.Name = null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => author.Initials = null!);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => author.ColorIndex = -1);

        Assert.AreEqual("A", author.Name);
        Assert.AreEqual("B", author.Initials);
        Assert.AreEqual(0, author.ColorIndex);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void LegacyAndModernIds_HaveNoPublicSetters()
    {
        Assert.IsFalse(typeof(CommentAuthor).GetProperty(nameof(CommentAuthor.LegacyId))!.CanWrite);
        Assert.IsFalse(typeof(CommentAuthor).GetProperty(nameof(CommentAuthor.ModernId))!.CanWrite);
    }

    // ---- Finders (FR-DOM-161) ----

    [TestMethod]
    public void FindByName_ComparesOrdinallyAndReturnsTheFirstMatch()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor first = presentation.CommentAuthors.Add("Grace", "G1");
        presentation.CommentAuthors.Add("Grace", "G2");

        Assert.AreSame(first, presentation.CommentAuthors.FindByName("Grace"));
        Assert.IsNull(presentation.CommentAuthors.FindByName("grace"));
        Assert.IsNull(presentation.CommentAuthors.FindByName("Grace "));
        Assert.IsNull(presentation.CommentAuthors.FindByName("Missing"));
    }

    [TestMethod]
    public void FindByName_DoesNotFoldCultureSpecificCase()
    {
        using Presentation presentation = NewPresentation();
        presentation.CommentAuthors.Add("ISTANBUL", "I");

        Assert.IsNull(presentation.CommentAuthors.FindByName("istanbul"));
        Assert.IsNull(presentation.CommentAuthors.FindByName("İSTANBUL"));
    }

    [TestMethod]
    public void FindByName_DistinguishesCanonicallyEquivalentStrings()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor composed = presentation.CommentAuthors.Add("é", "E");

        Assert.AreSame(composed, presentation.CommentAuthors.FindByName("é"));
        Assert.IsNull(presentation.CommentAuthors.FindByName("é"));
    }

    [TestMethod]
    public void FindByNameAndInitials_NeedsBothToMatchOrdinally()
    {
        using Presentation presentation = NewPresentation();
        presentation.CommentAuthors.Add("Grace", "GH");
        CommentAuthor second = presentation.CommentAuthors.Add("Grace", "gh");

        Assert.AreSame(second, presentation.CommentAuthors.FindByNameAndInitials("Grace", "gh"));
        Assert.IsNotNull(presentation.CommentAuthors.FindByNameAndInitials("Grace", "GH"));
        Assert.IsNull(presentation.CommentAuthors.FindByNameAndInitials("Grace", "Gh"));
        Assert.IsNull(presentation.CommentAuthors.FindByNameAndInitials("grace", "GH"));
    }

    [TestMethod]
    public void Finders_NullArguments_Throw()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.FindByName(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.FindByNameAndInitials(null!, "A"));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.FindByNameAndInitials("A", null!));
    }

    [TestMethod]
    public void Finders_AfterRemoval_DoNotFindTheAuthor()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("Gone", "G");
        presentation.CommentAuthors.Remove(author);

        Assert.IsNull(presentation.CommentAuthors.FindByName("Gone"));
        Assert.IsNull(presentation.CommentAuthors.FindByNameAndInitials("Gone", "G"));
    }

    // ---- Removal and cascade (FR-DOM-162) ----

    [TestMethod]
    public void Remove_AuthorWithoutComments_DetachesItAndRaisesTheVersion()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("A", "A");
        long version = presentation.Version;

        bool removed = presentation.CommentAuthors.Remove(author);

        Assert.IsTrue(removed);
        Assert.AreEqual(0, presentation.CommentAuthors.Count);
        Assert.IsNull(author.Presentation);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void Remove_AuthorOfAnotherPresentation_ReturnsFalseAndChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        using Presentation other = NewPresentation();
        CommentAuthor foreign = other.CommentAuthors.Add("A", "A");
        var comment = new FakeComment(foreign);
        long version = presentation.Version;

        bool removed = presentation.CommentAuthors.Remove(foreign);

        Assert.IsFalse(removed);
        Assert.AreEqual(1, other.CommentAuthors.Count);
        Assert.IsFalse(comment.Removed);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Remove_Twice_SecondCallReturnsFalse()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("A", "A");

        Assert.IsTrue(presentation.CommentAuthors.Remove(author));
        Assert.IsFalse(presentation.CommentAuthors.Remove(author));
    }

    [TestMethod]
    public void Remove_Null_Throws()
    {
        using Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.Remove(null!));
    }

    [TestMethod]
    public void Remove_RemovesTheCommentsAndRepliesOfTheAuthor()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        var adaComment = new FakeComment(ada);
        var adaSecond = new FakeComment(ada);
        var bobComment = new FakeComment(bob);
        var adaReplyOnBob = new FakeComment(ada, bobComment);

        presentation.CommentAuthors.Remove(ada);

        Assert.IsTrue(adaComment.Removed);
        Assert.IsTrue(adaSecond.Removed);
        Assert.IsTrue(adaReplyOnBob.Removed);
        Assert.IsFalse(bobComment.Removed);
        Assert.AreEqual(0, bobComment.Replies.Count);
        Assert.AreEqual(1, bob.AuthoredComments.Count);
        Assert.AreEqual(0, ada.AuthoredComments.Count);
        Assert.AreSame(bob, presentation.CommentAuthors.Single());
    }

    [TestMethod]
    public void Remove_RemovesTheRepliesOfOtherAuthorsThatHangOnTheRemovedComments()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        var adaComment = new FakeComment(ada);
        var bobReply = new FakeComment(bob, adaComment);
        var bobOwn = new FakeComment(bob);

        presentation.CommentAuthors.Remove(ada);

        Assert.IsTrue(adaComment.Removed);
        Assert.IsTrue(bobReply.Removed);
        Assert.IsFalse(bobOwn.Removed);
        CollectionAssert.AreEqual(new IAuthoredComment[] { bobOwn }, bob.AuthoredComments.ToArray());
    }

    [TestMethod]
    public void Remove_AdaCommentWithAdaReplies_EachCommentIsTold()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        var top = new FakeComment(ada);
        var reply = new FakeComment(ada, top);

        presentation.CommentAuthors.Remove(ada);

        Assert.IsTrue(top.Removed);
        Assert.IsTrue(reply.Removed);
        Assert.AreEqual(1, top.RemoveCalls);
        Assert.AreEqual(1, reply.RemoveCalls);
        Assert.AreEqual(0, ada.AuthoredComments.Count);
    }

    [TestMethod]
    public void Remove_LeavesTheLegacyIdUsed()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor author = presentation.CommentAuthors.Add("A", "A");
        uint legacy = author.LegacyId!.Value;

        presentation.CommentAuthors.Remove(author);

        Assert.IsTrue(presentation.CommentAuthors.IsLegacyIdUsed(legacy));
        Assert.IsTrue(presentation.CommentAuthors.IsModernIdUsed(author.ModernId!.Value));
    }

    [TestMethod]
    public void Clear_RemovesEveryAuthorWithTheirComments()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");
        var adaComment = new FakeComment(ada);
        var bobComment = new FakeComment(bob);

        presentation.CommentAuthors.Clear();

        Assert.AreEqual(0, presentation.CommentAuthors.Count);
        Assert.IsTrue(adaComment.Removed);
        Assert.IsTrue(bobComment.Removed);
    }

    [TestMethod]
    public void Clear_EmptyCollection_ChangesNothing()
    {
        using Presentation presentation = NewPresentation();
        long version = presentation.Version;

        presentation.CommentAuthors.Clear();

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Unregister_ForgetsOneCommentAndIgnoresUnknownOnes()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        var first = new FakeComment(ada);
        var second = new FakeComment(ada);

        ada.UnregisterComment(first);
        ada.UnregisterComment(first);

        CollectionAssert.AreEqual(new IAuthoredComment[] { second }, ada.AuthoredComments.ToArray());
    }

    // ---- Loaded authors (spec 07 section 6.10) ----

    [TestMethod]
    public void AddLoaded_KeepsAndReservesTheIdsAndTheNextAuthorFollowsTheLargest()
    {
        using Presentation presentation = NewPresentation();
        Guid modern = new("11111111-2222-3333-4444-555555555555");

        CommentAuthor loaded = presentation.CommentAuthors.AddLoaded("Ada", "A", 7u, modern, "ada@example.test", "AD", 3);
        CommentAuthor next = presentation.CommentAuthors.Add("Bob", "B");

        Assert.AreEqual(7u, loaded.LegacyId);
        Assert.AreEqual(modern, loaded.ModernId);
        Assert.AreEqual("ada@example.test", loaded.UserId);
        Assert.AreEqual("AD", loaded.ProviderId);
        Assert.AreEqual(3, loaded.ColorIndex);
        Assert.AreEqual(8u, next.LegacyId);
        Assert.IsTrue(presentation.CommentAuthors.IsLegacyIdUsed(7u));
        Assert.IsTrue(presentation.CommentAuthors.IsModernIdUsed(modern));
        Assert.AreSame(loaded, presentation.CommentAuthors.FindByLegacyId(7u));
        Assert.AreSame(loaded, presentation.CommentAuthors.FindByModernId(modern));
        Assert.IsNull(presentation.CommentAuthors.FindByLegacyId(99u));
        Assert.IsNull(presentation.CommentAuthors.FindByModernId(Guid.Empty));
    }

    [TestMethod]
    public void AddLoaded_OneKindOfIdOnly_LeavesTheOtherNull()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor legacyOnly = presentation.CommentAuthors.AddLoaded("A", "A", 0u, null, null, null, 0);
        CommentAuthor modernOnly = presentation.CommentAuthors.AddLoaded("B", "B", null, new Guid("aaaaaaaa-0000-0000-0000-000000000001"), null, null, 1);

        Assert.IsNull(legacyOnly.ModernId);
        Assert.IsNull(legacyOnly.UserId);
        Assert.IsNull(modernOnly.LegacyId);
    }

    [TestMethod]
    public void AddLoaded_DuplicateIds_ThrowAndReserveNothing()
    {
        using Presentation presentation = NewPresentation();
        Guid modern = new("11111111-2222-3333-4444-555555555555");
        presentation.CommentAuthors.AddLoaded("A", "A", 1u, modern, null, null, 0);
        Guid fresh = new("11111111-2222-3333-4444-666666666666");

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CommentAuthors.AddLoaded("B", "B", 1u, fresh, null, null, 0));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CommentAuthors.AddLoaded("C", "C", 2u, modern, null, null, 0));

        Assert.AreEqual(1, presentation.CommentAuthors.Count);
        Assert.IsFalse(presentation.CommentAuthors.IsModernIdUsed(fresh));
        Assert.IsFalse(presentation.CommentAuthors.IsLegacyIdUsed(2u));
    }

    [TestMethod]
    public void AddLoaded_ColorIndexAsRead_IsKept()
    {
        using Presentation presentation = NewPresentation();

        CommentAuthor author = presentation.CommentAuthors.AddLoaded("A", "A", 0u, null, null, null, -4);

        Assert.AreEqual(-4, author.ColorIndex);
    }

    // ---- Conversion helpers (spec 07 section 6.8) ----

    [TestMethod]
    public void EnsureIds_AssignTheMissingIdOnceAndKeepExistingOnes()
    {
        using Presentation presentation = NewPresentation();
        CommentAuthor legacyOnly = presentation.CommentAuthors.AddLoaded("A", "A", 4u, null, null, null, 0);
        CommentAuthor modernOnly = presentation.CommentAuthors.AddLoaded("B", "B", null, new Guid("aaaaaaaa-0000-0000-0000-000000000001"), null, null, 0);

        Guid modern = presentation.CommentAuthors.EnsureModernId(legacyOnly);
        uint legacy = presentation.CommentAuthors.EnsureLegacyId(modernOnly);

        Assert.AreEqual(5u, legacy);
        Assert.AreEqual(GuidIdAllocator.CreateNameBased(s_seed, "commentAuthor:1"), modern);
        Assert.AreEqual(legacyOnly.ModernId, modern);
        Assert.AreEqual(modernOnly.LegacyId, legacy);
        Assert.AreEqual(modern, presentation.CommentAuthors.EnsureModernId(legacyOnly));
        Assert.AreEqual(legacy, presentation.CommentAuthors.EnsureLegacyId(modernOnly));
        Assert.AreEqual(4u, presentation.CommentAuthors.EnsureLegacyId(legacyOnly));
    }

    [TestMethod]
    public void EnsureIds_AuthorOutsideTheCollection_Throws()
    {
        using Presentation presentation = NewPresentation();
        using Presentation other = NewPresentation();
        CommentAuthor foreign = other.CommentAuthors.Add("A", "A");

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CommentAuthors.EnsureLegacyId(foreign));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CommentAuthors.EnsureModernId(foreign));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CommentAuthors.EnsureLegacyId(null!));
    }
}
