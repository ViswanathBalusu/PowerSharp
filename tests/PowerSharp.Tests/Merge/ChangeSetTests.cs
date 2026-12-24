// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>What the sides changed, by the elements of the base (T40.04.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-006")]
[Requirement("FR-ENH-011")]
public sealed class ChangeSetTests
{
    [TestMethod]
    public void Pages_ArePairedWithTheBase()
    {
        using var decks = new MergeDecks(static deck =>
        {
            deck.Slides.RemoveAt(1);
            deck.Slides.Move(deck.Slides[1], 0);
            _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        });

        var ours = new ChangeSet(decks.Base, decks.Ours, MergeOptions.Default.EveryChange);

        Assert.AreSame(decks.Ours.Slides[1], ours.Find(decks.Base.Slides[0]));
        Assert.IsNull(ours.Find(decks.Base.Slides[1]));
        Assert.AreSame(decks.Ours.Slides[0], ours.Find(decks.Base.Slides[2]));
        Assert.AreEqual(1, decks.Base.Slides.Count(ours.IsMoved));
        Assert.IsFalse(ours.IsPaired(decks.Ours.Slides[2]));
        Assert.IsTrue(ours.IsPaired(decks.Ours.Masters[0]));
        Assert.AreSame(decks.Ours.Masters[0].Layouts[6], ours.Find(decks.Base.Masters[0].Layouts[6]));
    }

    [TestMethod]
    public void Shapes_ArePairedWithTheBase()
    {
        using var decks = new MergeDecks(static deck =>
        {
            Shape box = MergeDecks.Find(deck, "Box");
            _ = box.ParentCollection!.Remove(box);
            deck.Slides[0].Shapes.Shapes.AddTextBox(MergeDecks.Box(10, 400), "Something else").Name = "New";
        });

        ShapePairs pairs = new ChangeSet(decks.Base, decks.Ours, MergeOptions.Default.EveryChange).Shapes(decks.Base.Slides[0], decks.Ours.Slides[0]);

        Assert.AreEqual("Text", pairs.SideOf(MergeDecks.Find(decks.Base, "Text"))!.Name);
        Assert.IsNull(pairs.SideOf(MergeDecks.Find(decks.Base, "Box")));
        Assert.IsNull(pairs.BaseOf(MergeDecks.Find(decks.Ours, "New")));
    }

    [TestMethod]
    public void IndependentAndEqualEdits_AreNoConflicts()
    {
        using var independent = new MergeDecks(static deck => MergeDecks.Move(deck, "Box", 10, 10), static deck => MergeDecks.Fill(deck, "Box", 1, 2, 3));
        using var equal = new MergeDecks(static deck => MergeDecks.Move(deck, "Box", 10, 10), static deck => MergeDecks.Move(deck, "Box", 10, 10));

        using MergeResult first = independent.Merge();
        using MergeResult second = equal.Merge();

        Assert.IsEmpty(MergeDecks.Conflicts(first));
        Assert.IsEmpty(MergeDecks.Conflicts(second));
    }

    [TestMethod]
    public void AMoveOfASlide_AndAnEditOfIt_BothApply()
    {
        using var decks = new MergeDecks(static deck => deck.Slides.Move(deck.Slides[0], 2), static deck => MergeDecks.TextOf(deck, "Text").Paragraphs[0].Text = "Edited");

        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        Assert.AreEqual("Edited|Second point|Third point", MergeDecks.Lines(result.Merged, "Text"));
        Assert.AreEqual(decks.Base.Slides[0].Id, result.Merged.Slides[2].Id);
    }

    [TestMethod]
    public void DifferentPlacesOfOneSlide_AreAConflict()
    {
        using var decks = new MergeDecks(static deck => deck.Slides.Move(deck.Slides[0], 1), static deck => deck.Slides.Move(deck.Slides[0], 2));

        using MergeResult result = decks.Merge();

        Assert.IsNull(result.Merged);
        Assert.IsNotEmpty(result.Conflicts);
    }
}
