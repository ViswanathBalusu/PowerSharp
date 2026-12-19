// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Sections;

/// <summary>
/// Tests of the section model and the partition index (T07.03.01, FR-DOM-140, FR-DOM-141, FR-DOM-150, INV-DOM-5, spec 07 section 6.5):
/// the runs of the sections, the lookup from a slide to its section, empty sections at every position, the deterministic IDs and
/// ref numbers, and the exact undo of run changes by a transaction. The expected sections of a slide are computed here with a
/// plain scan over the counts, not with the index.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-140")]
[Requirement("FR-DOM-141")]
[Requirement("FR-DOM-150")]
public sealed class SectionIndexTests
{
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");

    // ---- Fixtures ----

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // Slides and sections as a reader would build them: the sections are named "S0", "S1" and so on and hold the given numbers of slides.
    private static (Presentation Presentation, Slide[] Slides, Section[] Sections) Build(params int[] counts)
    {
        Presentation presentation = NewPresentation();
        var slides = new Slide[counts.Sum()];
        for (int i = 0; i < slides.Length; i++)
        {
            slides[i] = AddSlide(presentation);
        }

        var sections = new Section[counts.Length];
        for (int i = 0; i < counts.Length; i++)
        {
            Section section = presentation.Sections.CreateSection("S" + i);
            section.SetRun(0, counts[i]);
            presentation.Sections.AttachLast(section);
            sections[i] = section;
        }

        return (presentation, slides, sections);
    }

    // The section number of every slide, by walking the counts.
    private static int[] ExpectedSectionOfEachSlide(int[] counts)
    {
        var result = new List<int>();
        for (int section = 0; section < counts.Length; section++)
        {
            for (int k = 0; k < counts[section]; k++)
            {
                result.Add(section);
            }
        }

        return [.. result];
    }

    private static void AssertLookups(Presentation presentation, Slide[] slides, Section[] sections, int[] counts)
    {
        int[] expected = ExpectedSectionOfEachSlide(counts);
        Assert.HasCount(expected.Length, slides);
        for (int i = 0; i < slides.Length; i++)
        {
            Assert.AreSame(sections[expected[i]], slides[i].Section, "Slide " + i);
            Assert.AreSame(sections[expected[i]], presentation.Sections.Index.SectionAt(i), "Index " + i);
            Assert.AreEqual(expected[i], presentation.Sections.Index.FindSectionIndex(i), "Position " + i);
        }

        int next = 0;
        for (int s = 0; s < sections.Length; s++)
        {
            Assert.HasCount(counts[s], sections[s].Slides, "Section " + s);
            for (int k = 0; k < counts[s]; k++)
            {
                Assert.AreSame(slides[next + k], sections[s].Slides[k], "Section " + s + " slide " + k);
            }

            Assert.AreSame(counts[s] == 0 ? null : slides[next], sections[s].FirstSlide, "First slide of section " + s);
            next += counts[s];
        }

        Assert.IsTrue(presentation.Sections.Index.IsConsistent(slides.Length));
    }

    private static void AssertStarts(Section[] sections, ReadOnlySpan<int> expected)
    {
        Assert.HasCount(expected.Length, sections);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], sections[i].Start, "Start of section " + i);
        }
    }

    private static void AssertCounts(Section[] sections, ReadOnlySpan<int> expected)
    {
        Assert.HasCount(expected.Length, sections);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], sections[i].Count, "Count of section " + i);
        }
    }

    private static void AssertRefNumbers(Section[] sections, ReadOnlySpan<int> expected)
    {
        Assert.HasCount(expected.Length, sections);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], sections[i].RefNumber, "Ref number of section " + i);
        }
    }
    // ---- Empty sections at the start, in the middle and at the end ----

    [TestMethod]
    [DataRow(new[] { 0, 2, 3 })]
    [DataRow(new[] { 2, 0, 3 })]
    [DataRow(new[] { 2, 3, 0 })]
    [DataRow(new[] { 0, 0, 2, 0, 0, 3, 0, 0 })]
    [DataRow(new[] { 1 })]
    [DataRow(new[] { 4, 1, 1, 2 })]
    public void Lookup_WithEmptySections_FindsTheSectionOfEverySlide(int[] counts)
    {
        (Presentation presentation, Slide[] slides, Section[] sections) = Build(counts);
        using (presentation)
        {
            AssertLookups(presentation, slides, sections, counts);
        }
    }

    [TestMethod]
    public void Lookup_OnlyEmptySectionsAndNoSlides_HasNoSlideToFind()
    {
        (Presentation presentation, _, Section[] sections) = Build(0, 0, 0);
        using (presentation)
        {
            Assert.IsNull(sections[1].FirstSlide);
            Assert.IsEmpty(sections[1].Slides);
            Assert.AreEqual(-1, presentation.Sections.Index.FindSectionIndex(0));
            Assert.IsNull(presentation.Sections.Index.SectionAt(0));
            Assert.IsTrue(presentation.Sections.Index.IsConsistent(0));
        }
    }

    [TestMethod]
    public void Starts_AreThePrefixSumsOfTheCounts()
    {
        (Presentation presentation, _, Section[] sections) = Build(0, 2, 0, 3, 1);
        using (presentation)
        {
            AssertStarts(sections, [0, 0, 2, 2, 5]);
            AssertCounts(sections, [0, 2, 0, 3, 1]);
            Assert.AreEqual(6, presentation.Sections.Index.Total);
        }
    }

    [TestMethod]
    public void Lookup_ManySectionsWithRandomCounts_MatchesAScanOfTheCounts()
    {
        var random = new Random(20261218);
        int[] counts = new int[1500];
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = random.Next(0, 4);
        }

        (Presentation presentation, Slide[] slides, Section[] sections) = Build(counts);
        using (presentation)
        {
            int[] expected = ExpectedSectionOfEachSlide(counts);
            for (int i = 0; i < slides.Length; i++)
            {
                Assert.AreEqual(expected[i], presentation.Sections.Index.FindSectionIndex(i), "Position " + i);
            }

            Assert.AreSame(sections[expected[^1]], slides[^1].Section);
            Assert.IsTrue(presentation.Sections.Index.IsConsistent(slides.Length));
        }
    }

    [TestMethod]
    public void FindSectionIndex_OutsideTheRuns_ReturnsMinusOne()
    {
        (Presentation presentation, _, _) = Build(2, 1);
        using (presentation)
        {
            Assert.AreEqual(-1, presentation.Sections.Index.FindSectionIndex(-1));
            Assert.AreEqual(-1, presentation.Sections.Index.FindSectionIndex(3));
        }
    }

    // ---- Slide.Section ----

    [TestMethod]
    public void SlideSection_WithoutSections_IsNull()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);

        Assert.IsNull(slide.Section);
        Assert.IsEmpty(presentation.Sections);
        Assert.IsTrue(presentation.Sections.Index.IsConsistent(1));
    }

    [TestMethod]
    public void SlideSection_ForASlideThatIsNotInTheSlides_IsNull()
    {
        (Presentation presentation, _, _) = Build(2);
        using (presentation)
        {
            var detached = new Slide(presentation);

            Assert.IsNull(detached.Section);
        }
    }

    [TestMethod]
    public void SlideSection_ReadingIt_DoesNotChangeTheVersion()
    {
        (Presentation presentation, Slide[] slides, _) = Build(1, 1);
        using (presentation)
        {
            long before = presentation.Version;

            _ = slides[1].Section;
            _ = presentation.Sections[0].Slides;
            _ = presentation.Sections[0].FirstSlide;

            Assert.AreEqual(before, presentation.Version);
        }
    }

    // ---- The view of the slides of a section ----

    [TestMethod]
    public void Slides_IsALiveViewOfTheRun()
    {
        (Presentation presentation, Slide[] slides, Section[] sections) = Build(2, 1);
        using (presentation)
        {
            IReadOnlyList<Slide> view = sections[0].Slides;

            presentation.Sections.Index.AdjustCount(0, -1);
            presentation.Sections.Index.AdjustCount(1, 1);

            Assert.HasCount(1, view);
            Assert.AreSame(slides[0], view[0]);
            Assert.AreSame(slides[1], sections[1].Slides[0]);
            Assert.AreSame(slides[2], sections[1].Slides[1]);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = view[1]);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = view[-1]);
        }
    }

    [TestMethod]
    public void Slides_OfADetachedSection_IsEmpty()
    {
        (Presentation presentation, _, Section[] sections) = Build(2, 1);
        using (presentation)
        {
            Section removed = presentation.Sections.DetachAt(0);

            Assert.IsEmpty(removed.Slides);
            Assert.IsNull(removed.FirstSlide);
            Assert.IsNull(removed.Presentation);
        }
    }

    // ---- AdjustCount ----

    [TestMethod]
    public void AdjustCount_ShiftsTheStartsOfTheLaterSections()
    {
        (Presentation presentation, Slide[] slides, Section[] sections) = Build(1, 2, 0, 1);
        using (presentation)
        {
            presentation.Sections.Index.AdjustCount(0, 2);
            presentation.Sections.Index.AdjustCount(1, -2);

            AssertStarts(sections, [0, 3, 3, 3]);
            AssertCounts(sections, [3, 0, 0, 1]);
            AssertLookups(presentation, slides, sections, [3, 0, 0, 1]);
        }
    }

    [TestMethod]
    public void AdjustCount_ToANegativeCountOrAnUnknownSection_ThrowsAndChangesNothing()
    {
        (Presentation presentation, _, Section[] sections) = Build(1, 2);
        using (presentation)
        {
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.Index.AdjustCount(0, -2));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.Index.AdjustCount(2, 1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.Index.AdjustCount(-1, 1));

            AssertStarts(sections, [0, 1]);
            AssertCounts(sections, [1, 2]);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void IsConsistent_DetectsAGapAnOverlapAndAWrongTotal()
    {
        (Presentation presentation, _, Section[] sections) = Build(2, 1);
        using (presentation)
        {
            Assert.IsTrue(presentation.Sections.Index.IsConsistent(3));
            Assert.IsFalse(presentation.Sections.Index.IsConsistent(4), "A slide is in no section.");
            Assert.IsFalse(presentation.Sections.Index.IsConsistent(2), "The runs cover a slide that does not exist.");

            sections[1].SetRun(3, 1);
            Assert.IsFalse(presentation.Sections.Index.IsConsistent(4), "A gap between two runs.");
            sections[1].SetRun(1, 1);
            Assert.IsFalse(presentation.Sections.Index.IsConsistent(2), "Two runs overlap.");
            sections[1].SetRun(2, 1);
            Assert.IsTrue(presentation.Sections.Index.IsConsistent(3));
        }
    }

    // ---- Names ----

    [TestMethod]
    public void Name_Set_RecordsOneMutationAndAcceptsEmptyAndDuplicateNames()
    {
        (Presentation presentation, _, Section[] sections) = Build(1, 1);
        using (presentation)
        {
            long version = presentation.Version;

            sections[0].Name = "Intro";
            Assert.AreEqual(version + 1, presentation.Version);
            sections[0].Name = "Intro";
            Assert.AreEqual(version + 1, presentation.Version, "Assigning the same name changes nothing.");
            sections[1].Name = "Intro";
            sections[1].Name = string.Empty;

            Assert.AreEqual("Intro", sections[0].Name);
            Assert.AreEqual(string.Empty, sections[1].Name);
            Assert.ThrowsExactly<ArgumentNullException>(() => sections[0].Name = null!);
        }
    }

    // ---- IDs and ref numbers ----

    [TestMethod]
    public void CreateSection_TakesTheDeterministicIdsAndTheNextRefNumbers()
    {
        using Presentation presentation = NewPresentation();

        Section first = presentation.Sections.CreateSection("A");
        Section second = presentation.Sections.CreateSection("B");

        // The golden GUIDs of DeterministicIdsTests: UUID version 5 over the seed and "section:1" and "section:2".
        Assert.AreEqual(new Guid("2cf8d326-48af-5eeb-a67d-86c644de9fd0"), first.Id);
        Assert.AreEqual(new Guid("96d6158b-a5cf-5b87-9b98-7d7d1ac395f3"), second.Id);
        Assert.AreEqual(1, first.RefNumber);
        Assert.AreEqual(2, second.RefNumber);
        Assert.AreEqual("A", first.Name);
        Assert.IsNull(first.Presentation, "A new section is detached.");
        Assert.IsEmpty(first.Slides);
    }

    [TestMethod]
    public void CreateSection_TwoPresentationsWithTheSameSeed_GiveTheSameIds()
    {
        using Presentation a = NewPresentation();
        using Presentation b = NewPresentation();

        Assert.AreEqual(a.Sections.CreateSection("x").Id, b.Sections.CreateSection("y").Id);
        Assert.AreEqual(a.Sections.CreateSection("x").Id, b.Sections.CreateSection("y").Id);
    }

    [TestMethod]
    public void RefNumbers_AreNeverReusedAfterARemoval()
    {
        (Presentation presentation, _, Section[] sections) = Build(1, 1, 1);
        using (presentation)
        {
            AssertRefNumbers(sections, [1, 2, 3]);

            _ = presentation.Sections.DetachAt(2);
            Section next = presentation.Sections.CreateSection("again");

            Assert.AreEqual(4, next.RefNumber);
        }
    }

    [TestMethod]
    public void CreateSection_FromAFile_KeepsAUsableIdAndReplacesAnEmptyOrDuplicateOne()
    {
        using Presentation presentation = NewPresentation();
        var fileId = new Guid("11111111-2222-3333-4444-555555555555");

        Section kept = presentation.Sections.CreateSection(fileId, "A", out bool keptFirst);
        Section duplicate = presentation.Sections.CreateSection(fileId, "B", out bool keptDuplicate);
        Section empty = presentation.Sections.CreateSection(Guid.Empty, "C", out bool keptEmpty);

        Assert.IsTrue(keptFirst);
        Assert.AreEqual(fileId, kept.Id);
        Assert.IsFalse(keptDuplicate);
        Assert.IsFalse(keptEmpty);
        Assert.AreNotEqual(fileId, duplicate.Id);
        Assert.AreNotEqual(Guid.Empty, empty.Id);
        Assert.AreNotEqual(duplicate.Id, empty.Id);
        AssertRefNumbers([kept, duplicate, empty], [1, 2, 3]);
    }

    [TestMethod]
    public void CreateSection_FromAFile_AGeneratedIdIsNotTheOneAFileLaterUses()
    {
        using Presentation presentation = NewPresentation();
        var first = new Guid("2cf8d326-48af-5eeb-a67d-86c644de9fd0");

        // A file that carries the GUID the generator would produce first: the generator skips it.
        Section fromFile = presentation.Sections.CreateSection(first, "A", out bool kept);
        Section generated = presentation.Sections.CreateSection("B");

        Assert.IsTrue(kept);
        Assert.AreNotEqual(fromFile.Id, generated.Id);
    }

    // ---- Ownership ----

    [TestMethod]
    public void Attach_ASectionOfAnotherPresentation_Throws()
    {
        using Presentation first = NewPresentation();
        using Presentation second = NewPresentation();
        Section foreign = second.Sections.CreateSection("x");

        Assert.ThrowsExactly<InvalidOperationException>(() => first.Sections.AttachLast(foreign));
        Assert.IsEmpty(first.Sections);
    }

    [TestMethod]
    public void Attach_ASection_MakesThePresentationItsOwner()
    {
        (Presentation presentation, _, Section[] sections) = Build(1);
        using (presentation)
        {
            Assert.AreSame(presentation, sections[0].Presentation);
            Assert.IsNull(sections[0].Parent);
            Assert.AreEqual(0, presentation.Sections.IndexOf(sections[0]));
        }
    }

    // ---- Transactions ----

    [TestMethod]
    public void Rollback_OfRunChanges_RestoresEveryStartAndCount()
    {
        (Presentation presentation, Slide[] slides, Section[] sections) = Build(2, 0, 3);
        using (presentation)
        {
            using var transaction = DeckTransaction.Begin(presentation);
            presentation.Sections.Index.AdjustCount(0, 3);
            presentation.Sections.Index.AdjustCount(2, -3);
            presentation.Sections.Index.AdjustCount(1, 2);
            Assert.AreEqual(5, sections[1].Start);
            Assert.IsTrue(transaction.IsReversible);

            transaction.Rollback();

            AssertStarts(sections, [0, 2, 2]);
            AssertCounts(sections, [2, 0, 3]);
            AssertLookups(presentation, slides, sections, [2, 0, 3]);
        }
    }

    [TestMethod]
    public void Rollback_OfARemovedSection_PutsItBackWithItsRunAndMovesTheLaterStartsBack()
    {
        (Presentation presentation, Slide[] slides, Section[] sections) = Build(2, 1, 3);
        using (presentation)
        {
            using var transaction = DeckTransaction.Begin(presentation);
            _ = presentation.Sections.DetachAt(0);
            Assert.AreEqual(2, presentation.Sections.Count);
            Assert.AreEqual(0, sections[1].Start, "The later runs moved up.");

            transaction.Rollback();

            Assert.AreEqual(3, presentation.Sections.Count);
            Assert.AreSame(sections[0], presentation.Sections[0]);
            AssertStarts(sections, [0, 2, 3]);
            AssertCounts(sections, [2, 1, 3]);
            AssertLookups(presentation, slides, sections, [2, 1, 3]);
        }
    }

    [TestMethod]
    public void Rollback_OfANewSection_RemovesItAndRestoresTheCounters()
    {
        (Presentation presentation, _, _) = Build(1);
        using (presentation)
        {
            using var transaction = DeckTransaction.Begin(presentation);
            Section added = presentation.Sections.CreateSection("new");
            presentation.Sections.AttachLast(added);
            Assert.AreEqual(2, presentation.Sections.Count);

            transaction.Rollback();

            Assert.AreEqual(1, presentation.Sections.Count);
            Assert.IsNull(added.Presentation);
            Section next = presentation.Sections.CreateSection("again");
            Assert.AreEqual(2, next.RefNumber, "The rolled back section cannot come back, so the next one gets its ref number (FR-AIX-034).");
            Assert.AreEqual(added.Id, next.Id);
        }
    }

    [TestMethod]
    public void Rollback_OfARename_RestoresTheName()
    {
        (Presentation presentation, _, Section[] sections) = Build(1);
        using (presentation)
        {
            using var transaction = DeckTransaction.Begin(presentation);
            sections[0].Name = "Renamed";

            transaction.Rollback();

            Assert.AreEqual("S0", sections[0].Name);
        }
    }
}
