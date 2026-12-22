// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Slides;

/// <summary>T07.09.02: removing and moving slides, with what refers to them (spec 07 sections 6.5 and 6.6).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-024")]
[Requirement("FR-DOM-025")]
public sealed class SlideRemoveMoveTests
{
    [TestMethod]
    public void Remove_DropsEveryReferenceAsOneChange_AndUndoAndRedoFollow()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide[] slides = SlideEditDeck.AddSlides(presentation, 3);
        Slide gone = slides[1];
        gone.Notes = new NotesSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ann", "A");
        _ = gone.Comments.Add(author, "On the slide that goes").AddReply(author, "Reply");
        Comment kept = slides[0].Comments.Add(author, "Kept");
        Section first = presentation.Sections.Add("First", slides[0]);
        Section second = presentation.Sections.Add("Second", gone);
        Section third = presentation.Sections.Add("Third", slides[2]);
        CustomShow show = presentation.CustomShows.Add("Show", [gone, slides[2], gone]);
        presentation.ViewProperties.Outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline.SetCollapsed(gone, collapsed: true);
        Shape link = slides[0].Shapes.Shapes[0];
        link.ClickAction = Hyperlink.ToSlide(gone);
        Shape other = slides[2].Shapes.Shapes[0];
        other.ClickAction = Hyperlink.ToSlide(slides[0]);
        CollectingDiagnosticsSink diagnostics = SlideEditDeck.Collect(presentation);
        PresentationHistory history = SlideEditDeck.History(presentation);
        long version = presentation.Version;

        IReadOnlyList<HyperlinkUse> reset = presentation.Slides.RemoveWithCascade(1);

        AssertRemoved();
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(link, reset.Single().Container);
        Assert.AreEqual("PS0703", diagnostics.Diagnostics.Single().Code.ToString());
        _ = history.Undo();
        Assert.IsFalse(history.CanUndo, "One undo step.");
        Assert.AreEqual("256 257 258", SlideEditDeck.Ids(presentation));
        Assert.AreEqual("1 1 1", $"{first.Slides.Count} {second.Slides.Count} {third.Slides.Count}");
        CollectionAssert.AreEqual(new[] { gone, slides[2], gone }, show.Slides.ToArray());
        Assert.IsTrue(presentation.ViewProperties.Outline.IsCollapsed(gone));
        Assert.AreSame(gone, link.ClickAction!.TargetSlide);
        Assert.HasCount(3, author.Comments);
        Assert.IsNotNull(gone.Notes);
        Assert.IsEmpty(presentation.ValidateModel().Where(static finding => finding.Invariant != "INV-DOM-4"));
        _ = history.Redo();
        AssertRemoved();

        void AssertRemoved()
        {
            Assert.AreEqual("256 258", SlideEditDeck.Ids(presentation));
            Assert.AreEqual("1 0 1", $"{first.Slides.Count} {second.Slides.Count} {third.Slides.Count}");
            CollectionAssert.AreEqual(new[] { slides[2] }, show.Slides.ToArray());
            Assert.IsEmpty(presentation.ViewProperties.Outline!.Entries);
            Assert.AreEqual(HyperlinkActionType.NoAction, link.ClickAction!.ActionType);
            Assert.AreSame(slides[0], other.ClickAction!.TargetSlide);
            CollectionAssert.AreEqual(new[] { kept }, author.Comments.ToArray());
            Assert.IsNull(presentation.FindById(gone.Id));
            Assert.IsEmpty(presentation.ValidateModel());
        }
    }

    [TestMethod]
    public void Remove_ByPositionAndOnTheSlide_AndWrongArguments()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide[] slides = SlideEditDeck.AddSlides(presentation, 3);

        presentation.Slides.RemoveAt(0);
        slides[2].Remove();

        Assert.AreEqual("257", SlideEditDeck.Ids(presentation));
        _ = Assert.ThrowsExactly<InvalidOperationException>(slides[2].Remove);
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Slides.Remove(slides[0]));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Slides.Remove(null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides.RemoveAt(1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides.RemoveAt(-1));
    }

    [TestMethod]
    public void Move_OfOneSlide_RenumbersAndIsOneUndoStep()
    {
        Presentation presentation = SlideEditDeck.New();
        Slide[] slides = SlideEditDeck.AddSlides(presentation, 4);
        slides[0].Hidden = true;
        PresentationHistory history = SlideEditDeck.History(presentation);
        long version = presentation.Version;

        presentation.Slides.Move(slides[0], 2);

        Assert.AreEqual("257 258 256 259", SlideEditDeck.Ids(presentation));
        Assert.AreEqual(3, slides[0].Number);
        Assert.AreEqual(version + 1, presentation.Version);
        presentation.Slides.Move(slides[0], 2);
        Assert.AreEqual(version + 1, presentation.Version, "Its own position changes nothing.");
        _ = history.Undo();
        Assert.AreEqual("256 257 258 259", SlideEditDeck.Ids(presentation));
        Assert.IsFalse(history.CanUndo);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides.Move(slides[0], 4));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Slides.Move([slides[0], slides[1]], 3));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Slides.Move([slides[0], slides[0]], 0));
        presentation.Slides.Move([], 0);
    }

    // Every group of five slides to every position, against a list that is rebuilt and a section rule applied by hand.
    [TestMethod]
    [Requirement("FR-DOM-141")]
    [Requirement("TR-DOM-004")]
    public void Move_OfEveryGroup_KeepsItsOrderAndJoinsTheSectionOfThePredecessor()
    {
        for (int mask = 1; mask < 32; mask++)
        {
            int size = int.PopCount(mask);
            for (int target = 0; target <= 5 - size; target++)
            {
                Presentation presentation = SlideEditDeck.New();
                Slide[] slides = SlideEditDeck.AddSlides(presentation, 5);
                Section a = presentation.Sections.Add("A", slides[0]);
                Section b = presentation.Sections.Add("B", slides[2]);
                PresentationHistory history = SlideEditDeck.History(presentation);
                Slide[] group = [.. slides.Where((_, i) => (mask & (1 << i)) != 0)];
                List<Slide> expected = [.. slides.Except(group)];
                bool changes = !slides.Skip(target).Take(size).SequenceEqual(group);
                Section joined = target == 0 ? a : Array.IndexOf(slides, expected[target - 1]) < 2 ? a : b;
                Section[] sections = [.. slides.Select((slide, i) => changes && group.Contains(slide) ? joined : i < 2 ? a : b)];
                expected.InsertRange(target, group);

                presentation.Slides.Move([.. group.Reverse()], target);

                string label = $"mask {mask} to {target}";
                CollectionAssert.AreEqual(expected, presentation.Slides.ToArray(), label);
                CollectionAssert.AreEqual(sections, slides.Select(static slide => slide.Section).ToArray(), label);
                Assert.IsEmpty(presentation.ValidateModel(), label);
                Assert.AreEqual(changes, history.CanUndo, label);
                if (changes)
                {
                    _ = history.Undo();
                    CollectionAssert.AreEqual(slides, presentation.Slides.ToArray(), label);
                    Assert.AreSame(a, slides[1].Section, label);
                    Assert.AreSame(b, slides[2].Section, label);
                    Assert.IsFalse(history.CanUndo, label);
                }
            }
        }
    }

    [TestMethod]
    public void Remove_FromALoadedDeck_LeavesNoPartBehind_AndUndoBringsThemBack()
    {
        using var presentation = Presentation.Load(new RepairDeck().Build().Build());
        PresentationHistory history = SlideEditDeck.History(presentation);
        string before = Names(SlideAddTests.Save(presentation));

        presentation.Slides.RemoveAt(0);

        byte[] removed = SlideAddTests.Save(presentation);
        string names = Names(removed);
        foreach (string part in new[] { RepairDeck.Slide1, RepairDeck.Notes1, RepairDeck.Comments1 })
        {
            StringAssert.Contains(before, part, StringComparison.Ordinal);
            Assert.IsFalse(names.Contains(part, StringComparison.Ordinal), part);
        }

        using var again = Presentation.Load(removed);
        Assert.AreEqual(0, again.LoadReport.Repairs.Count);
        _ = history.Undo();
        byte[] undone = SlideAddTests.Save(presentation);
        Assert.AreEqual(before, Names(undone));
        using var back = Presentation.Load(undone);
        Assert.AreEqual(0, back.LoadReport.Repairs.Count);
        Assert.AreEqual("256 257", SlideEditDeck.Ids(back));
        Assert.IsNotNull(back.Slides[0].Notes);
    }

    private static string Names(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package));
        return string.Join('\n', zip.Entries.Select(static entry => "/" + entry.FullName).Order(StringComparer.Ordinal));
    }
}
