// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.DeckMerge;

/// <summary>Merges decks with seeded edits and holds every change of theirs to the rule of TR-ENH-003: the merged deck has it, or a conflict names it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-003")]
[Requirement("FR-ENH-006")]
public sealed class MergeNothingLostTests
{
    private static readonly string[] s_names = ["Text", "Box", "Table", "Left", "Right", "Line", "End"];

    public static IEnumerable<int> Seeds => Enumerable.Range(1, 60);

    [TestMethod]
    [DynamicData(nameof(Seeds))]
    [Timeout(TestTimeouts.Slow)]
    public void AChangeOfTheirs_IsInTheMergedDeck_OrAConflict(int seed)
    {
        using var decks = new MergeDecks(deck => Edit(deck, new Random(seed), "ours"), deck => Edit(deck, new Random(seed + 1000), "theirs"));
        using MergeResult ours = decks.Merge(MergePolicy.PreferOurs);
        using MergeResult theirs = decks.Merge(MergePolicy.PreferTheirs);

        Hold(decks.Theirs, theirs, "theirs");
        Hold(decks.Ours, ours, "ours");

        // Nobody removes a slide here, so what a side added is there whichever side is preferred.
        string[] added = [.. Names(decks.Ours).Concat(Names(decks.Theirs)).Where(static name => name.Contains("ew ours", StringComparison.Ordinal) || name.Contains("ew theirs", StringComparison.Ordinal))];
        CollectionAssert.IsSubsetOf(added, Names(ours.Merged!));
        CollectionAssert.IsSubsetOf(added, Names(theirs.Merged!));

        string[] comments = [.. Comments(decks.Ours).Concat(Comments(decks.Theirs))];
        CollectionAssert.IsSubsetOf(comments, Comments(ours.Merged!));
        CollectionAssert.IsSubsetOf(comments, Comments(theirs.Merged!));

        void Hold(Presentation side, MergeResult result, string name)
        {
            // With its side preferred, everything that a side changed is in the merged deck, but for what is said to be unsupported.
            DeckDiff changes = Presentation.Diff(decks.Base, side);
            string[] left = [.. Presentation.Diff(side, result.Merged!).Changes.Select(Key)];
            DiffChange[] gone = [.. Presentation.Diff(side, result.Merged!).Changes.Where(static change => change.Kind == DiffChangeKind.Removed)];
            string[] added = [.. changes.Changes.Where(static change => change.Kind == DiffChangeKind.Added).Select(static change => change.AfterRef!.ToString())];
            DiffChange[] lost = [.. gone.Where(change => added.Contains(change.BeforeRef!.ToString()))];
            Assert.IsEmpty(lost, $"seed {seed}: what {name} added is lost: {string.Join("; ", lost.Select(static change => change.ToString()))}\n{MergeDecks.Conflicts(result)}");
            foreach (DiffChange change in changes.Changes)
            {
                string key = Key(change);
                // An unsupported conflict only speaks for the element that it names.
                bool isNamed = result.Conflicts.Any(conflict => conflict.IsUnsupported && conflict.BaseRef is { } place && change.BeforeRef is { } changed
                    && (changed.WithRange(null).ToString() + "/").StartsWith(place.WithRange(null).ToString() + "/", StringComparison.Ordinal));
                Assert.IsTrue(isNamed || change.Kind != DiffChangeKind.Changed || !left.Contains(key), $"seed {seed}: the change {change} of {name} is lost.\n{MergeDecks.Conflicts(result)}");
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Seeds))]
    [Timeout(TestTimeouts.Slow)]
    public void WithoutChangesOfOurs_TheMergedDeckIsTheirs(int seed)
    {
        using var decks = new MergeDecks(null, deck => Edit(deck, new Random(seed), "theirs"));
        using MergeResult result = decks.Merge();

        Assert.IsNotNull(result.Merged, MergeDecks.Conflicts(result));
        MergeApplierTests.AssertSame(decks.Theirs, result.Merged);
    }

    private static string[] Comments(Presentation deck)
    {
        return [.. deck.Slides.SelectMany(static slide => slide.Comments).Select(static comment => comment.Text)];
    }

    private static string[] Names(Presentation deck)
    {
        return [.. deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).Select(static shape => shape.Name)];
    }

    private static string Key(DiffChange change)
    {
        // The change of a property of an element that both have.
        return (change.BeforeRef?.WithRange(null).ToString() ?? string.Empty) + "|" + change.PropertyPath;
    }

    private static void Edit(Presentation deck, Random random, string side)
    {
        for (int i = 0; i < 5; i++)
        {
            string name = s_names[random.Next(s_names.Length)];
            Shape? shape = deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).FirstOrDefault(shape => shape.Name == name);
            switch (random.Next(13))
            {
                case 0 when shape is AutoShape text:
                    text.EnsureTextBody().Paragraphs[random.Next(text.TextBody!.Paragraphs.Count)].Text = "Text of " + side + " " + random.Next(100);
                    break;
                case 1 when shape is not null && shape is not Connector:
                    shape.Transform = shape.Transform! with { Offset = MergeDecks.Box(random.Next(400), random.Next(300)).Location };
                    break;
                case 2 when shape is AutoShape:
                    MergeDecks.Fill(deck, name, (byte)random.Next(256), 0, 0);
                    break;
                case 3:
                    deck.Slides[random.Next(deck.Slides.Count)].Shapes.Shapes.AddTextBox(MergeDecks.Box(random.Next(400), random.Next(300)), "New of " + side).Name = "New " + side + i;
                    break;
                case 4 when shape is Table table:
                    table[random.Next(2), random.Next(2)].EnsureTextBody().SetText("Cell of " + side);
                    break;
                case 5:
                    deck.Slides[random.Next(deck.Slides.Count)].EnsureNotes().Text = "Notes of " + side + random.Next(100);
                    break;
                case 6 when deck.Slides.Count > 1:
                    deck.Slides.Move(deck.Slides[random.Next(deck.Slides.Count)], random.Next(deck.Slides.Count));
                    break;
                case 7:
                    deck.Slides.Add(deck.Masters[0].Layouts[6]).Shapes.Shapes.AddTextBox(MergeDecks.Box(50, 50), "Slide of " + side + i).Name = "On new " + side + i;
                    break;
                case 9:
                    Slide slide = deck.Slides[random.Next(deck.Slides.Count)];
                    _ = slide.Comments.Add(deck.CommentAuthors.Count > 0 ? deck.CommentAuthors[0] : deck.CommentAuthors.Add("Reviewer", "R"), "Comment of " + side + i, new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, i, side.Length, TimeSpan.Zero) });
                    break;
                case 10 when deck.Sections.Count == 0:
                    _ = deck.Sections.Add("Section of " + side, deck.Slides[0]);
                    break;
                case 11:
                    deck.Masters[0].Theme.Name = "Theme of " + side + random.Next(100);
                    break;
                case 8 when shape is not null:
                    _ = shape.ParentCollection!.Remove(shape);
                    break;
                default:
                    deck.Properties.Core.Subject = "Subject of " + side + random.Next(100);
                    break;
            }
        }
    }
}
