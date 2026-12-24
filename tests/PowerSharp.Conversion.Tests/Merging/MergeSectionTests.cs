// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Merging;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MergeSectionTests
{
    [TestMethod]
    [Requirement("FR-LOW-043")]
    public void SectionPerSource_NamesTheSectionsAfterTheSources()
    {
        using var folder = new TestTempDirectory();
        string path = Path.Combine(folder.Path, "Results 2026.pptx");
        using Presentation a = Sectioned("A", 3, ("Old", 1));
        using (Presentation b = MergeDecks.Deck("B", 2))
        {
            b.Save(path);
        }

        using Presentation empty = MergeDecks.Deck("E", 0);

        using Presentation merged = PresentationMerger.MergeToPresentation(
            [new(Presentation: a, SectionName: "Intro"), new(Presentation: empty, SectionName: "Nothing"), new(path), new(Presentation: a)], new MergeOptions { SectionPerSource = true });

        Assert.AreEqual("Intro:3 Nothing:0 Results 2026:2 Source 4:3", Describe(merged));
    }

    [TestMethod]
    [Requirement("FR-LOW-043")]
    public void SectionsOfTheSources_AreMadeAgain()
    {
        using Presentation a = Sectioned("A", 3, ("Start", 1), ("Middle", 2));
        using Presentation b = MergeDecks.Deck("B", 1);
        using Presentation c = Sectioned("C", 3, ("One", 1), ("Two", 2), ("Three", 3));

        using Presentation merged = PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: b), new(Presentation: b), new(Presentation: c, Slides: SlideSelection.Parse("1,3"))]);

        Assert.AreEqual("Start:1 Middle:2 Default Section:2 One:1 Three:1", Describe(merged));
    }

    [TestMethod]
    [Requirement("FR-LOW-043")]
    public void ASectionOfALaterSource_GivesTheFirstOneADefaultSection()
    {
        using Presentation a = MergeDecks.Deck("A", 2);
        using Presentation b = Sectioned("B", 2, ("Only", 1));

        using Presentation merged = PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: b)]);

        Assert.AreEqual("Default Section:2 Only:2", Describe(merged));
    }

    [TestMethod]
    [Requirement("FR-LOW-043")]
    public void SourcesWithoutSections_GiveAResultWithoutSections()
    {
        using Presentation a = MergeDecks.Deck("A", 1);

        using Presentation merged = PresentationMerger.MergeToPresentation([new(Presentation: a), new(Presentation: a)]);

        Assert.HasCount(0, merged.Sections);
    }

    private static Presentation Sectioned(string name, int slides, params (string Name, int First)[] sections)
    {
        Presentation deck = MergeDecks.Deck(name, slides);
        foreach ((string section, int first) in sections)
        {
            _ = deck.Sections.Add(section, deck.Slides[first - 1]);
        }

        return deck;
    }

    private static string Describe(Presentation presentation)
    {
        return string.Join(' ', presentation.Sections.Select(static section => FormattableString.Invariant($"{section.Name}:{section.Slides.Count}")));
    }
}
