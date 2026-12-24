// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Merging;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MergerImportTests
{
    [TestMethod]
    [Requirement("FR-LOW-041")]
    public void KeepSourceFormatting_BringsTheMastersThatTheResultDoesNotHave()
    {
        using Presentation a = MergeDecks.Deck("A", 1).WithOwnMaster("red");
        using Presentation b = MergeDecks.Deck("B", 1).WithOwnMaster("blue");
        using Presentation c = MergeDecks.Deck("C", 1).WithOwnMaster("blue");

        using Presentation merged = PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: b), new(Presentation: c)]);

        Assert.HasCount(2, merged.Masters, "The equal masters of the second and the third source are one.");
        Assert.AreSame(merged.Slides[1].Layout!.Master, merged.Slides[2].Layout!.Master);
        Assert.AreNotSame(merged.Slides[0].Layout!.Master, merged.Slides[1].Layout!.Master);
    }

    [TestMethod]
    [Requirement("FR-LOW-041")]
    public void UseFirstDesign_KeepsTheMastersOfTheFirstSource()
    {
        using Presentation a = MergeDecks.Deck("A", 1).WithOwnMaster("red");
        using Presentation b = MergeDecks.Deck("B", 1).WithOwnMaster("blue");

        using Presentation merged = PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: b)], new MergeOptions { Formatting = MergeFormatting.UseFirstDesign });

        Assert.HasCount(1, merged.Masters);
        Assert.AreSequenceEqual(["A 1", "B 1"], MergeDecks.Texts(merged));
    }

    [TestMethod]
    [Requirement("FR-LOW-041")]
    public void UseTemplate_StartsFromTheTemplateWithoutItsSlides()
    {
        using var folder = new TestTempDirectory();
        string template = Path.Combine(folder.Path, "house.potx");
        using (Presentation deck = MergeDecks.Deck("Template", 2, SlideSizePreset.Screen4x3).WithOwnMaster("house"))
        {
            deck.Save(template);
        }

        using Presentation a = MergeDecks.Deck("A", 1).WithOwnMaster("red");
        using Presentation b = MergeDecks.Deck("B", 1).WithOwnMaster("blue");
        var options = new MergeOptions { Formatting = MergeFormatting.UseTemplate, TemplatePath = template };

        using Presentation merged = PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: b)], options);

        Assert.HasCount(1, merged.Masters);
        Assert.AreEqual("house", merged.Masters[0].Shapes.Shapes.OfType<Shapes.AutoShape>().Last().TextBody!.GetPlainText());
        Assert.AreSequenceEqual(["A 1", "B 1"], MergeDecks.Texts(merged));
        Assert.AreEqual(SlideSize.FromPreset(SlideSizePreset.Screen4x3).Width, merged.SlideSize.Width);
    }

    [TestMethod]
    [Requirement("FR-LOW-044")]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void NotesAndComments_FollowTheOptionsInEverySource(bool notes, bool comments)
    {
        using Presentation a = Annotated("A");
        using Presentation b = Annotated("B");

        using Presentation merged = PresentationMerger.MergeToPresentation(
            [new(Presentation: a), new(Presentation: b)], new MergeOptions { IncludeNotes = notes, IncludeComments = comments });

        foreach (Slide slide in merged.Slides)
        {
            Assert.AreEqual(notes, slide.Notes is not null);
            Assert.HasCount(comments ? 1 : 0, slide.Comments);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-040")]
    [DataRow(MergeFormatting.KeepSourceFormatting)]
    [DataRow(MergeFormatting.UseFirstDesign)]
    public void TheSources_AreNotChanged(MergeFormatting formatting)
    {
        using Presentation a = MergeDecks.Deck("A", 2);
        using Presentation b = MergeDecks.Deck("B", 2, SlideSizePreset.Screen4x3).WithOwnMaster("blue");
        (long, long) versions = (a.Version, b.Version);
        byte[] first = MergeDecks.Save(a);
        byte[] second = MergeDecks.Save(b);

        using Presentation merged = PresentationMerger.MergeToPresentation(
            [new(Presentation: a, Slides: SlideSelection.Numbers(1)), new(Presentation: b)], new MergeOptions { Formatting = formatting, SectionPerSource = true });

        Assert.AreEqual(versions, (a.Version, b.Version));
        CollectionAssert.AreEqual(first, MergeDecks.Save(a));
        CollectionAssert.AreEqual(second, MergeDecks.Save(b));
        Assert.HasCount(3, merged.Slides);
    }

    [TestMethod]
    [Requirement("FR-LOW-040")]
    public void ACancelledMerge_Ends()
    {
        using Presentation a = MergeDecks.Deck("A", 1);
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: a)], null, source.Token));
    }

    private static Presentation Annotated(string name)
    {
        Presentation deck = MergeDecks.Deck(name, 1);
        Slide slide = deck.Slides[0];
        _ = slide.EnsureNotes();
        _ = slide.Comments.Add(deck.CommentAuthors.Add("Reviewer", "R"), "Look at this", new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });
        return deck;
    }
}
