// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Comments;

/// <summary>
/// Tests of the legacy comment indexes of an author: <c>lastIdx + 1</c> allocation, <c>lastIdx</c> that stays at the largest index
/// used, duplicates that a reader can detect and the index state each author owns (T07.04.05, FR-DOM-169).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-169")]
public sealed class LegacyCommentIndexTests
{
    [TestMethod]
    public void Allocate_StartsAtOneAndEachIndexIsLastIdxPlusOne()
    {
        var index = new LegacyCommentIndex();

        Assert.AreEqual(0u, index.LastIdx);
        Assert.AreEqual(1u, index.Allocate());
        Assert.AreEqual(2u, index.Allocate());
        Assert.AreEqual(3u, index.Allocate());
        Assert.AreEqual(3u, index.LastIdx);
        Assert.AreEqual(3, index.Count);
    }

    [TestMethod]
    public void TryReserve_KeepsTheValueRaisesLastIdxAndRefusesDuplicates()
    {
        var index = new LegacyCommentIndex();

        Assert.IsTrue(index.TryReserve(7));
        Assert.IsTrue(index.TryReserve(3));
        Assert.IsFalse(index.TryReserve(7));
        Assert.IsFalse(index.TryReserve(3));

        Assert.AreEqual(7u, index.LastIdx);
        Assert.IsTrue(index.IsUsed(3));
        Assert.IsTrue(index.IsUsed(7));
        Assert.IsFalse(index.IsUsed(5));
        Assert.AreEqual(2, index.Count);
        Assert.AreEqual(8u, index.Allocate());
    }

    [TestMethod]
    public void TryReserve_Zero_IsAcceptedAndDoesNotRaiseLastIdx()
    {
        var index = new LegacyCommentIndex();

        Assert.IsTrue(index.TryReserve(0));

        Assert.AreEqual(0u, index.LastIdx);
        Assert.AreEqual(1u, index.Allocate());
    }

    [TestMethod]
    public void DeclareLastIdx_RaisesButNeverLowers()
    {
        var index = new LegacyCommentIndex();
        index.TryReserve(4);

        index.DeclareLastIdx(2);
        Assert.AreEqual(4u, index.LastIdx);

        index.DeclareLastIdx(10);
        Assert.AreEqual(10u, index.LastIdx);

        // 5..10 were used by comments that are gone; they are not given again.
        Assert.AreEqual(11u, index.Allocate());
        Assert.IsFalse(index.IsUsed(10), "A declared lastIdx is not an index in use; only the comments' own indexes are.");
    }

    [TestMethod]
    public void Allocate_AtTheLargestValue_TakesTheLowestUnusedIndex()
    {
        var index = new LegacyCommentIndex();
        index.TryReserve(1);
        index.TryReserve(2);
        index.TryReserve(4);
        index.TryReserve(uint.MaxValue);

        Assert.AreEqual(uint.MaxValue, index.LastIdx);
        Assert.AreEqual(3u, index.Allocate());
        Assert.AreEqual(5u, index.Allocate());
        Assert.AreEqual(uint.MaxValue, index.LastIdx);
    }

    [TestMethod]
    public void Allocate_IsDeterministic()
    {
        var first = new LegacyCommentIndex();
        var second = new LegacyCommentIndex();
        foreach (uint reserved in new uint[] { 9, 2, 5 })
        {
            first.TryReserve(reserved);
            second.TryReserve(reserved);
        }

        for (int i = 0; i < 20; i++)
        {
            Assert.AreEqual(first.Allocate(), second.Allocate());
        }
    }

    [TestMethod]
    public void Authors_NumberTheirCommentsIndependently()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("0c4e9a17-52d8-4f3b-9e61-b7a2d8c05f93") });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = presentation.CommentAuthors.Add("Bob", "B");

        Assert.AreNotSame(ada.LegacyIndexes, bob.LegacyIndexes);
        Assert.AreEqual(1u, ada.LegacyIndexes.Allocate());
        Assert.AreEqual(2u, ada.LegacyIndexes.Allocate());
        Assert.AreEqual(1u, bob.LegacyIndexes.Allocate());
        Assert.AreEqual(2u, ada.LegacyIndexes.LastIdx);
        Assert.AreEqual(1u, bob.LegacyIndexes.LastIdx);
    }
}
