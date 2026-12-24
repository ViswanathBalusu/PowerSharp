// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Testing;
using PowerSharp.Tests.DeckMerge;

namespace PowerSharp.Tests.Diff;

/// <summary>Which comments of two versions of a deck are the same.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-001")]
public sealed class CommentMatcherTests
{
    [TestMethod]
    public void ANewCommentOnAnEarlierSlide_LeavesTheOthersAlone()
    {
        using var decks = new MergeDecks(static ours => Add(ours, 0, "New", 1), arrange: static deck => Add(deck, 2, "Known", 0));
        using Presentation saved = MergeDecks.Copy(decks.Ours);

        DiffChange change = Assert.ContainsSingle(Presentation.Diff(decks.Base, saved).Changes);

        Assert.AreEqual("Added Comment", change.Kind + " " + change.ElementKind);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CommentsOfTheSameSecond_AreToldApart(bool removeFirst)
    {
        using var decks = new MergeDecks(
            ours =>
            {
                ours.Slides[0].Comments[removeFirst ? 0 : 1].Remove();
            },
            arrange: static deck =>
            {
                Add(deck, 0, "First", 0);
                Add(deck, 0, "Second", 0);
            });
        using Presentation saved = MergeDecks.Copy(decks.Ours);

        DiffChange change = Assert.ContainsSingle(Presentation.Diff(decks.Base, saved).Changes);

        Assert.AreEqual(DiffChangeKind.Removed, change.Kind);
        Assert.AreEqual(removeFirst ? "First" : "Second", change.BeforeValue!.Value.GetString());
    }

    private static void Add(Presentation deck, int slide, string text, int minute)
    {
        CommentAuthor author = deck.CommentAuthors.Count > 0 ? deck.CommentAuthors[0] : deck.CommentAuthors.Add("Reviewer", "R");
        _ = deck.Slides[slide].Comments.Add(author, text, new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, minute, 0, TimeSpan.Zero) });
    }
}
