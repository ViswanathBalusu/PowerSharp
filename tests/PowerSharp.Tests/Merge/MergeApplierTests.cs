// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>What the merged deck has when the sides changed different things (T40.04.02, T40.04.03, T40.04.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-006")]
[Requirement("FR-ENH-008")]
public sealed class MergeApplierTests
{
    [TestMethod]
    public void EqualDecks_GiveTheSameDeck()
    {
        using var decks = new MergeDecks();
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        AssertSame(decks.Base, result.Merged);
        Assert.IsEmpty(result.FromOurs);
        Assert.IsEmpty(result.FromTheirs);
    }

    [TestMethod]
    public void DifferentProperties_OfOneShape_AreBothTaken()
    {
        using var decks = new MergeDecks(static ours => MergeDecks.Move(ours, "Box", 300, 300), static theirs => MergeDecks.Fill(theirs, "Box", 200, 0, 0));
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        Shape box = MergeDecks.Find(result.Merged, "Box");
        Assert.AreEqual(300, box.Transform!.Offset!.Value.X.ToPoints(), 0.01);
        Assert.AreEqual(((AutoShape)MergeDecks.Find(decks.Theirs, "Box")).Format.Fill, ((AutoShape)box).Format.Fill);
        Assert.IsNotEmpty(result.FromOurs);
        Assert.IsNotEmpty(result.FromTheirs);
    }

    [TestMethod]
    public void Paragraphs_AreMergedOneByOne()
    {
        using var decks = new MergeDecks(
            static ours => MergeDecks.TextOf(ours, "Text").Paragraphs[0].Runs.First().Text = "First point of ours",
            static theirs =>
            {
                TextBody(theirs).Paragraphs[2].Runs.First().Text = "Third point of theirs";
                _ = TextBody(theirs).AddParagraph("Fourth point");
            });
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        Assert.AreEqual("First point of ours|Second point|Third point of theirs|Fourth point", MergeDecks.Lines(result.Merged, "Text"));

        static PowerSharp.RichText.TextBody TextBody(Presentation deck)
        {
            return MergeDecks.TextOf(deck, "Text");
        }
    }

    [TestMethod]
    public void Cells_AreMergedOneByOne()
    {
        using var decks = new MergeDecks(
            static ours => ((Table)MergeDecks.Find(ours, "Table"))[0, 0].EnsureTextBody().SetText("Ours"),
            static theirs => ((Table)MergeDecks.Find(theirs, "Table"))[1, 1].EnsureTextBody().SetText("Theirs"));
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        var table = (Table)MergeDecks.Find(result.Merged, "Table");
        Assert.AreEqual("Ours", table[0, 0].TextBody!.Paragraphs[0].Text);
        Assert.AreEqual("Theirs", table[1, 1].TextBody!.Paragraphs[0].Text);
    }

    [TestMethod]
    public void NewShapesOfBothSides_AreInTheMergedDeck_AndTheRefsOfOursStay()
    {
        using var decks = new MergeDecks(
            static ours => ours.Slides[0].Shapes.Shapes.AddTextBox(MergeDecks.Box(500, 50), "Of ours").Name = "Mine",
            static theirs => theirs.Slides[0].Shapes.Shapes.AddTextBox(MergeDecks.Box(500, 200), "Of theirs").Name = "Other");
        var mine = ElementRef.Of(MergeDecks.Find(decks.Ours, "Mine"));
        var other = ElementRef.Of(MergeDecks.Find(decks.Theirs, "Other"));

        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        Assert.AreEqual(mine, ElementRef.Of(MergeDecks.Find(result.Merged, "Mine")));
        var added = ElementRef.Of(MergeDecks.Find(result.Merged, "Other"));
        Assert.AreEqual(mine, other, "Both sides give the new shape the same ID.");
        Assert.AreNotEqual(mine, added);
        Assert.AreEqual(added, result.Remapped.Single(pair => pair.TheirsRef.Equals(other)).MergedRef);
    }

    [TestMethod]
    public void AnAddedConnector_LeadsToTheMergedShapes()
    {
        using var decks = new MergeDecks(
            static ours => ours.Slides[1].Shapes.Shapes.AddTextBox(MergeDecks.Box(500, 50), "Of ours").Name = "Mine",
            static theirs =>
            {
                AutoShape added = theirs.Slides[1].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, MergeDecks.Box(350, 400, 100));
                added.Name = "New";
                theirs.Slides[1].Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(MergeDecks.Find(theirs, "Left"), 2), ConnectorEndpoint.To(added, 0)).Name = "New line";
            });
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        var line = (Connector)MergeDecks.Find(result.Merged, "New line");
        Assert.AreEqual(MergeDecks.Find(result.Merged, "Left").Id, line.Start!.Value.ShapeId);
        Assert.AreEqual(MergeDecks.Find(result.Merged, "New").Id, line.End!.Value.ShapeId);
        var old = (Connector)MergeDecks.Find(result.Merged, "Line");
        Assert.AreEqual(MergeDecks.Find(result.Merged, "Right").Id, old.End!.Value.ShapeId);
    }

    [TestMethod]
    public void Slides_AreAddedRemovedAndMoved()
    {
        using var decks = new MergeDecks(
            static ours => MergeDecks.TextOf(ours, "Text").Paragraphs[1].Runs.First().Text = "Changed",
            static theirs =>
            {
                Slide added = theirs.Slides.Add(theirs.Masters[0].Layouts[6]);
                added.Shapes.Shapes.AddTextBox(MergeDecks.Box(50, 50), "New slide").Name = "Added";
                theirs.Slides.Move(added, 1);
                theirs.Slides.RemoveAt(2);
            });
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        Assert.AreEqual("Text,Added,End", string.Join(',', result.Merged.Slides.Select(static slide => slide.Shapes.Shapes[0].Name)));
        Assert.AreEqual("First point|Changed|Third point", MergeDecks.Lines(result.Merged, "Text"));
    }

    [TestMethod]
    public void OneSideOnly_GivesThatSide()
    {
        Action<Presentation> edit = static deck =>
        {
            MergeDecks.Fill(deck, "Box", 1, 2, 3);
            MergeDecks.TextOf(deck, "End").SetText("Bye");
            deck.Slides[0].EnsureNotes().Text = "Say hello";
            deck.Slides[2].Hidden = true;
            deck.Slides[1].Name = "Numbers";
            _ = deck.Sections.Add("All", deck.Slides[0]);
            deck.Properties.Core.Subject = "Merge";
            _ = deck.Slides[0].Comments.Add(deck.CommentAuthors.Add("Reviewer", "R"), "Really?");
            deck.Masters[0].Theme.Name = "Renamed";
            _ = MergeDecks.Find(deck, "Left").ParentCollection!.Remove(MergeDecks.Find(deck, "Left"));
        };
        using var fromTheirs = new MergeDecks(null, edit);
        using var fromOurs = new MergeDecks(edit);

        using MergeResult theirs = fromTheirs.Merge();
        using MergeResult ours = fromOurs.Merge();

        Assert.IsNotNull(theirs.Merged, MergeDecks.Conflicts(theirs));
        Assert.IsNotNull(ours.Merged, MergeDecks.Conflicts(ours));
        AssertSame(fromTheirs.Theirs, theirs.Merged);
        AssertSame(fromOurs.Ours, ours.Merged);
        Assert.AreEqual("Really?", Assert.ContainsSingle(theirs.Merged.Slides[0].Comments).Text);
    }

    [TestMethod]
    public void NewSectionsOfBothSides_AreAConflict_AndARenameOutlivesNewBounds()
    {
        using var both = new MergeDecks(static ours => ours.Sections.Add("Ours", ours.Slides[0]), static theirs => theirs.Sections.Add("Theirs", theirs.Slides[0]));
        using MergeResult failed = both.Merge();
        using var renamed = new MergeDecks(static ours => ours.Sections[0].Name = "Renamed", static theirs => theirs.Sections.Add("More", theirs.Slides[2]), static deck => deck.Sections.Add("First", deck.Slides[0]));
        using MergeResult merged = renamed.Merge();

        Assert.IsNull(failed.Merged);
        MergeConflict conflict = Assert.ContainsSingle(failed.Conflicts);
        Assert.AreEqual("Section name Ours Theirs", conflict.ElementKind + " " + conflict.Property + " " + conflict.OursValue + " " + conflict.TheirsValue);
        Assert.IsNotNull(merged.Merged, MergeDecks.Conflicts(merged));
        Assert.AreEqual("Renamed,More", string.Join(',', merged.Merged.Sections.Select(static section => section.Name)));
    }

    [TestMethod]
    public void TheDecks_StayAsTheyWere_AndTheMergeIsDeterministic()
    {
        using var decks = new MergeDecks(static ours => MergeDecks.Fill(ours, "Box", 1, 2, 3), static theirs => MergeDecks.Fill(theirs, "Box", 3, 2, 1));
        (long, long, long) versions = (decks.Base.Version, decks.Ours.Version, decks.Theirs.Version);

        using MergeResult first = decks.Merge(MergePolicy.KeepBoth);
        using MergeResult second = decks.Merge(MergePolicy.KeepBoth);

        Assert.AreEqual(versions, (decks.Base.Version, decks.Ours.Version, decks.Theirs.Version));
        Assert.AreEqual(first.ToJson(), second.ToJson());
        CollectionAssert.AreEqual(Saved(first.Merged!), Saved(second.Merged!));

        static byte[] Saved(Presentation deck)
        {
            using var stream = new MemoryStream();
            deck.Save(stream, DocumentFormat.Pptx);
            return stream.ToArray();
        }
    }

    internal static void AssertSame(Presentation expected, Presentation actual)
    {
        DeckDiff diff = Presentation.Diff(expected, actual);
        Assert.IsTrue(diff.IsEmpty, string.Join('\n', diff.Changes));
    }
}
