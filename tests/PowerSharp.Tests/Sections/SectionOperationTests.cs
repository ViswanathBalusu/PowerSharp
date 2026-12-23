// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Sections;

/// <summary>
/// Tests of the section operations (T07.03.02, FR-DOM-142 to FR-DOM-147, FR-DOM-149, FR-DOM-150, INV-DOM-5): <c>Add</c> with the
/// split and the "Default Section", <c>AddEmpty</c>, <c>Append</c>, <c>Remove</c> in both modes, <c>Move</c>, <c>MoveSlides</c> and
/// <c>Clear</c>. Every expected value is written down by hand as the slide order ("0 2 1") and the sections ("A=[0,1] B=[2]") that a
/// reader of the spec would expect; the slides are numbered in the order they were created.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-142")]
[Requirement("FR-DOM-143")]
[Requirement("FR-DOM-144")]
[Requirement("FR-DOM-145")]
[Requirement("FR-DOM-146")]
[Requirement("FR-DOM-147")]
[Requirement("FR-DOM-149")]
[Requirement("FR-DOM-150")]
public sealed class SectionOperationTests
{
    // ---- Fixtures ----

    // A presentation with `count` slides and one section per start index: the sections are named "A", "B" and so on.
    private static (Presentation Presentation, Slide[] Slides, Dictionary<Slide, int> Labels) Build(int count, params int[] starts)
    {
        Presentation presentation = SectionTestSupport.NewPresentation();
        Slide[] slides = SectionTestSupport.AddSlides(presentation, count);
        for (int i = 0; i < starts.Length; i++)
        {
            _ = presentation.Sections.Add(((char)('A' + i)).ToString(), slides[starts[i]]);
        }

        return (presentation, slides, SectionTestSupport.Label(slides));
    }

    // The section of each slide in slide order, for example "A A B"; "-" for a slide without a section.
    private static string SectionNames(Presentation presentation)
    {
        var names = new List<string>();
        foreach (Slide slide in presentation.Slides)
        {
            names.Add(slide.Section?.Name ?? "-");
        }

        return string.Join(' ', names);
    }

    private static void AssertState(Presentation presentation, Dictionary<Slide, int> labels, string order, string sections)
    {
        Assert.AreEqual(order, SectionTestSupport.Order(presentation, labels), "slide order");
        Assert.AreEqual(sections, SectionTestSupport.Sections(presentation, labels), "sections");
        Assert.IsTrue(presentation.Sections.Index.IsConsistent(presentation.Slides.Count), "INV-DOM-5");
        if (presentation.Sections.Count == 0)
        {
            Assert.IsFalse(presentation.Slides.Any(slide => slide.Section is not null));
            return;
        }

        // Every slide is in the section whose list holds it.
        foreach (Section section in presentation.Sections)
        {
            foreach (Slide slide in section.Slides)
            {
                Assert.AreSame(section, slide.Section);
            }
        }
    }

    // ---- Add (FR-DOM-142) ----

    [TestMethod]
    public void Add_WithoutSections_InTheMiddle_CreatesTheDefaultSectionForTheSlidesBefore()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(5);
        using (presentation)
        {
            long version = presentation.Version;

            Section added = presentation.Sections.Add("B", slides[2]);

            AssertState(presentation, labels, "0 1 2 3 4", "Default Section=[0,1] B=[2,3,4]");
            Assert.AreSame(added, presentation.Sections[1]);
            Assert.AreEqual(1, presentation.Sections[0].RefNumber);
            Assert.AreEqual(2, added.RefNumber);
            Assert.AreEqual(version + 1, presentation.Version, "One call is one version bump.");
        }
    }

    [TestMethod]
    public void Add_WithoutSections_AtTheFirstSlide_CreatesOnlyTheNewSection()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4);
        using (presentation)
        {
            Section added = presentation.Sections.Add("A", slides[0]);

            AssertState(presentation, labels, "0 1 2 3", "A=[0,1,2,3]");
            Assert.AreEqual(1, presentation.Sections.Count);
            Assert.AreEqual(1, added.RefNumber);
        }
    }

    [TestMethod]
    public void Add_SplitsTheSectionThatContainsTheSlide()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(6, 0, 3);
        using (presentation)
        {
            AssertState(presentation, labels, "0 1 2 3 4 5", "A=[0,1,2] B=[3,4,5]");

            Section c = presentation.Sections.Add("C", slides[1]);
            AssertState(presentation, labels, "0 1 2 3 4 5", "A=[0] C=[1,2] B=[3,4,5]");
            Assert.AreEqual(1, presentation.Sections.IndexOf(c));

            Section d = presentation.Sections.Add("D", slides[5]);
            AssertState(presentation, labels, "0 1 2 3 4 5", "A=[0] C=[1,2] B=[3,4] D=[5]");
            Assert.AreEqual(3, presentation.Sections.IndexOf(d));
            Assert.AreEqual("A C C B B D", SectionNames(presentation));
        }
    }

    [TestMethod]
    public void Add_AtTheFirstSlideOfASection_LeavesTheOldSectionEmpty()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(5, 0, 3);
        using (presentation)
        {
            _ = presentation.Sections.Add("X", slides[3]);
            AssertState(presentation, labels, "0 1 2 3 4", "A=[0,1,2] B=[] X=[3,4]");

            _ = presentation.Sections.Add("Y", slides[0]);
            AssertState(presentation, labels, "0 1 2 3 4", "A=[] Y=[0,1,2] B=[] X=[3,4]");
        }
    }

    [TestMethod]
    public void Add_RejectsBadArgumentsAndChangesNothing()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(3, 0);
        using (presentation)
        using (Presentation other = SectionTestSupport.NewPresentation())
        {
            Slide foreign = SectionTestSupport.AddSlide(other);
            Slide detached = SectionTestSupport.NewSlide(presentation);
            long version = presentation.Version;

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.Add(null!, slides[1]));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.Add("B", null!));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.Add("B", foreign));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.Add("B", detached));

            AssertState(presentation, labels, "0 1 2", "A=[0,1,2]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Add_NamesMayBeEmptyAndDuplicated_AndIdsAreDeterministic()
    {
        Guid[] first = BuildIds();
        Guid[] second = BuildIds();

        CollectionAssert.AreEqual(first, second, "The same seed and the same calls give the same IDs.");
        Assert.AreEqual(3, first.Distinct().Count());
        Assert.IsFalse(first.Contains(Guid.Empty));

        static Guid[] BuildIds()
        {
            Presentation presentation = SectionTestSupport.NewPresentation();
            using (presentation)
            {
                Slide[] slides = SectionTestSupport.AddSlides(presentation, 3);
                Section a = presentation.Sections.Add(string.Empty, slides[0]);
                Section b = presentation.Sections.Add("Same", slides[1]);
                Section c = presentation.Sections.Add("Same", slides[2]);
                Assert.AreEqual(string.Empty, a.Name);
                Assert.AreEqual(b.Name, c.Name);
                return [a.Id, b.Id, c.Id];
            }
        }
    }

    // ---- AddEmpty and Append (FR-DOM-143) ----

    [TestMethod]
    public void AddEmpty_AtTheStartTheMiddleAndTheEnd()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4, 0, 2);
        using (presentation)
        {
            long version = presentation.Version;

            Section start = presentation.Sections.AddEmpty("S", 0);
            AssertState(presentation, labels, "0 1 2 3", "S=[] A=[0,1] B=[2,3]");
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.IsNull(start.FirstSlide);

            _ = presentation.Sections.AddEmpty("M", 2);
            AssertState(presentation, labels, "0 1 2 3", "S=[] A=[0,1] M=[] B=[2,3]");

            _ = presentation.Sections.AddEmpty("E", 4);
            AssertState(presentation, labels, "0 1 2 3", "S=[] A=[0,1] M=[] B=[2,3] E=[]");
            Assert.AreSame(presentation.Sections[1], slides[0].Section);
            Assert.AreSame(presentation.Sections[3], slides[2].Section);
        }
    }

    [TestMethod]
    public void AddEmpty_WithSlidesButNoSections_CreatesTheDefaultSectionFirst()
    {
        (Presentation before, _, Dictionary<Slide, int> beforeLabels) = Build(3);
        (Presentation after, _, Dictionary<Slide, int> afterLabels) = Build(3);
        using (before)
        using (after)
        {
            _ = before.Sections.AddEmpty("N", 0);
            _ = after.Sections.AddEmpty("N", 1);

            AssertState(before, beforeLabels, "0 1 2", "N=[] Default Section=[0,1,2]");
            AssertState(after, afterLabels, "0 1 2", "Default Section=[0,1,2] N=[]");
            Assert.AreEqual(1, before.Sections[1].RefNumber, "The default section is created first and takes the first ref number.");
            Assert.AreEqual(2, before.Sections[0].RefNumber);
        }
    }

    [TestMethod]
    public void AddEmpty_WithoutSlidesAndSections_CreatesTheOnlySection()
    {
        using Presentation presentation = SectionTestSupport.NewPresentation();

        Section added = presentation.Sections.AddEmpty("N", 0);

        Assert.AreEqual(1, presentation.Sections.Count);
        Assert.AreSame(added, presentation.Sections[0]);
        Assert.IsNull(added.FirstSlide);
        Assert.IsTrue(presentation.Sections.Index.IsConsistent(0));
    }

    [TestMethod]
    public void AddEmpty_BadArguments_ThrowAndChangeNothing()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(3, 0, 1);
        (Presentation bare, _, Dictionary<Slide, int> bareLabels) = Build(3);
        using (presentation)
        using (bare)
        {
            long version = presentation.Version;

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.AddEmpty(null!, 0));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.AddEmpty("N", -1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.AddEmpty("N", 3));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bare.Sections.AddEmpty("N", 2));

            AssertState(presentation, labels, "0 1 2", "A=[0] B=[1,2]");
            AssertState(bare, bareLabels, "0 1 2", "none");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Append_AddsAnEmptySectionAtTheEnd()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(3, 0, 2);
        (Presentation bare, _, Dictionary<Slide, int> bareLabels) = Build(2);
        using (presentation)
        using (bare)
        {
            Section added = presentation.Sections.Append("Z");
            _ = bare.Sections.Append("Z");

            AssertState(presentation, labels, "0 1 2", "A=[0,1] B=[2] Z=[]");
            Assert.AreSame(added, presentation.Sections[2]);
            AssertState(bare, bareLabels, "0 1", "Default Section=[0,1] Z=[]");
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.Append(null!));
        }
    }

    // ---- Remove, keeping the slides (FR-DOM-144) ----

    [TestMethod]
    public void Remove_KeepSlides_MovesTheSlidesIntoThePreviousSection()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(5, 0, 2, 3);
        using (presentation)
        {
            long version = presentation.Version;
            Section removed = presentation.Sections[1];

            presentation.Sections.Remove(removed);

            AssertState(presentation, labels, "0 1 2 3 4", "A=[0,1,2] C=[3,4]");
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.IsNull(removed.Presentation);
            Assert.IsEmpty(removed.Slides, "A removed section has no slides.");
        }
    }

    [TestMethod]
    public void Remove_KeepSlides_TheFirstSection_MovesTheSlidesIntoTheNextOne()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(5, 0, 2, 3);
        using (presentation)
        {
            presentation.Sections.Remove(presentation.Sections[0], SectionRemoval.KeepSlides);

            AssertState(presentation, labels, "0 1 2 3 4", "B=[0,1,2] C=[3,4]");
            Assert.AreEqual(0, presentation.Sections[0].Start);
        }
    }

    [TestMethod]
    public void Remove_KeepSlides_AnEmptyFirstSection_ChangesNoMembership()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(3, 0);
        using (presentation)
        {
            _ = presentation.Sections.AddEmpty("E", 0);
            AssertState(presentation, labels, "0 1 2", "E=[] A=[0,1,2]");

            presentation.Sections.Remove(presentation.Sections[0]);

            AssertState(presentation, labels, "0 1 2", "A=[0,1,2]");
            Assert.AreEqual("A", slides[0].Section!.Name);
        }
    }

    [TestMethod]
    public void Remove_KeepSlides_TheLastSection_MovesTheSlidesIntoThePreviousOne()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(5, 0, 2, 3);
        using (presentation)
        {
            presentation.Sections.Remove(presentation.Sections[2]);

            AssertState(presentation, labels, "0 1 2 3 4", "A=[0,1] B=[2,3,4]");
        }
    }

    [TestMethod]
    public void Remove_KeepSlides_TheLastRemainingSection_LeavesThePresentationWithoutSections()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(3, 0);
        using (presentation)
        {
            presentation.Sections.Remove(presentation.Sections[0]);

            AssertState(presentation, labels, "0 1 2", "none");
            Assert.AreEqual(3, presentation.Slides.Count);
            Assert.IsNull(slides[1].Section);
        }
    }

    [TestMethod]
    public void Remove_KeepSlides_AnEmptySectionInTheMiddle_LeavesTheOthersAlone()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(4, 0, 2);
        using (presentation)
        {
            Section empty = presentation.Sections.AddEmpty("E", 1);
            AssertState(presentation, labels, "0 1 2 3", "A=[0,1] E=[] B=[2,3]");

            presentation.Sections.Remove(empty);

            AssertState(presentation, labels, "0 1 2 3", "A=[0,1] B=[2,3]");
        }
    }

    [TestMethod]
    public void Remove_DoesNotReuseRefNumbers()
    {
        (Presentation presentation, _, _) = Build(3, 0, 1);
        using (presentation)
        {
            Section removed = presentation.Sections[1];
            int removedNumber = removed.RefNumber;

            presentation.Sections.Remove(removed);
            Section next = presentation.Sections.Append("N");

            Assert.AreNotEqual(removedNumber, next.RefNumber);
            Assert.AreEqual(3, next.RefNumber);
        }
    }

    [TestMethod]
    public void Remove_BadArguments_ThrowAndChangeNothing()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(3, 0, 1);
        (Presentation other, _, _) = Build(2, 0);
        using (presentation)
        using (other)
        {
            long version = presentation.Version;

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.Remove(null!));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.Remove(other.Sections[0]));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.Remove(presentation.Sections[0], (SectionRemoval)7));

            AssertState(presentation, labels, "0 1 2", "A=[0] B=[1,2]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    // ---- Remove, deleting the slides (FR-DOM-145) ----

    [TestMethod]
    public void Remove_DeleteSlides_DeletesTheSectionAndItsSlides()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(5, 0, 2, 4);
        using (presentation)
        {
            long version = presentation.Version;
            uint deletedId = slides[2].Id;

            presentation.Sections.Remove(presentation.Sections[1], SectionRemoval.DeleteSlides);

            AssertState(presentation, labels, "0 1 4", "A=[0,1] C=[4]");
            Assert.AreEqual(version + 1, presentation.Version, "One call is one version bump.");
            Assert.IsNull(presentation.Slides.FindById(deletedId));
            Assert.IsNull(slides[2].Presentation);
            Assert.IsNull(slides[3].Presentation);
            Assert.AreEqual(2, presentation.Sections.Count);
        }
    }

    [TestMethod]
    public void Remove_DeleteSlides_UsesTheSlideRemovalCascade()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(5, 0, 2, 4);
        using (presentation)
        {
            CustomShow show = presentation.CustomShows.Add("Show", [slides[0], slides[2], slides[3], slides[4]]);

            presentation.Sections.Remove(presentation.Sections[1], SectionRemoval.DeleteSlides);

            AssertState(presentation, labels, "0 1 4", "A=[0,1] C=[4]");
            CollectionAssert.AreEqual(new[] { slides[0], slides[4] }, show.Slides.ToArray(), "The deleted slides left the custom show.");
        }
    }

    [TestMethod]
    public void Remove_DeleteSlides_TheFirstAndTheLastSection()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(5, 0, 2, 4);
        using (presentation)
        {
            presentation.Sections.Remove(presentation.Sections[0], SectionRemoval.DeleteSlides);
            AssertState(presentation, labels, "2 3 4", "B=[2,3] C=[4]");

            presentation.Sections.Remove(presentation.Sections[1], SectionRemoval.DeleteSlides);
            AssertState(presentation, labels, "2 3", "B=[2,3]");
        }
    }

    [TestMethod]
    public void Remove_DeleteSlides_TheOnlySection_DeletesEverySlide()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(3, 0);
        using (presentation)
        {
            presentation.Sections.Remove(presentation.Sections[0], SectionRemoval.DeleteSlides);

            AssertState(presentation, labels, string.Empty, "none");
            Assert.AreEqual(0, presentation.Slides.Count);
        }
    }

    [TestMethod]
    public void Remove_DeleteSlides_AnEmptySection_DeletesNoSlide()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(3, 0);
        using (presentation)
        {
            Section empty = presentation.Sections.Append("E");

            presentation.Sections.Remove(empty, SectionRemoval.DeleteSlides);

            AssertState(presentation, labels, "0 1 2", "A=[0,1,2]");
        }
    }

    // ---- Move (FR-DOM-146) ----

    [TestMethod]
    public void Move_ForwardMovesTheSectionWithItsSlidesAsOneBlock()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(5, 0, 2, 3);
        using (presentation)
        {
            long version = presentation.Version;

            presentation.Sections.Move(presentation.Sections[0], 2);

            AssertState(presentation, labels, "2 3 4 0 1", "B=[2] C=[3,4] A=[0,1]");
            Assert.AreEqual(version + 1, presentation.Version, "One call is one version bump.");
        }
    }

    [TestMethod]
    public void Move_BackwardMovesTheSectionWithItsSlidesAsOneBlock()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(5, 0, 2, 3);
        using (presentation)
        {
            presentation.Sections.Move(presentation.Sections[2], 0);

            AssertState(presentation, labels, "3 4 0 1 2", "C=[3,4] A=[0,1] B=[2]");
        }
    }

    [TestMethod]
    public void Move_OverSeveralSectionsAndAnEmptyOne()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(7, 0, 1, 3, 4);
        using (presentation)
        {
            Section empty = presentation.Sections.AddEmpty("E", 2);
            AssertState(presentation, labels, "0 1 2 3 4 5 6", "A=[0] B=[1,2] E=[] C=[3] D=[4,5,6]");

            presentation.Sections.Move(presentation.Sections[1], 3);
            AssertState(presentation, labels, "0 3 1 2 4 5 6", "A=[0] E=[] C=[3] B=[1,2] D=[4,5,6]");

            presentation.Sections.Move(empty, 4);
            AssertState(presentation, labels, "0 3 1 2 4 5 6", "A=[0] C=[3] B=[1,2] D=[4,5,6] E=[]");

            presentation.Sections.Move(presentation.Sections[2], 0);
            AssertState(presentation, labels, "1 2 0 3 4 5 6", "B=[1,2] A=[0] C=[3] D=[4,5,6] E=[]");
        }
    }

    [TestMethod]
    public void Move_ToTheSamePosition_ChangesNothing()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(4, 0, 2);
        using (presentation)
        {
            long version = presentation.Version;

            presentation.Sections.Move(presentation.Sections[1], 1);

            AssertState(presentation, labels, "0 1 2 3", "A=[0,1] B=[2,3]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Move_BadArguments_ThrowAndChangeNothing()
    {
        (Presentation presentation, _, Dictionary<Slide, int> labels) = Build(3, 0, 1);
        (Presentation other, _, _) = Build(2, 0);
        using (presentation)
        using (other)
        {
            long version = presentation.Version;

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.Move(null!, 0));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.Move(other.Sections[0], 0));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.Move(presentation.Sections[0], -1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.Move(presentation.Sections[0], 2));

            AssertState(presentation, labels, "0 1 2", "A=[0] B=[1,2]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    // ---- MoveSlides (FR-DOM-147) ----

    [TestMethod]
    public void MoveSlides_ToTheEndOfTheTargetByDefault()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(6, 0, 3, 5);
        using (presentation)
        {
            long version = presentation.Version;

            presentation.Sections.MoveSlides([slides[0]], presentation.Sections[1]);

            AssertState(presentation, labels, "1 2 3 4 0 5", "A=[1,2] B=[3,4,0] C=[5]");
            Assert.AreEqual(version + 1, presentation.Version, "One call is one version bump.");
        }
    }

    [TestMethod]
    public void MoveSlides_ToTheStartOfTheTarget()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(6, 0, 3, 5);
        using (presentation)
        {
            presentation.Sections.MoveSlides([slides[5]], presentation.Sections[0], 0);

            AssertState(presentation, labels, "5 0 1 2 3 4", "A=[5,0,1,2] B=[3,4] C=[]");
        }
    }

    [TestMethod]
    public void MoveSlides_ToAnIndex_PutsTheFirstMovedSlideAtThatPositionAmongTheKeptSlides()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(6, 0, 3, 5);
        using (presentation)
        {
            presentation.Sections.MoveSlides([slides[0], slides[5]], presentation.Sections[1], 1);

            AssertState(presentation, labels, "1 2 3 0 5 4", "A=[1,2] B=[3,0,5,4] C=[]");
        }
    }

    [TestMethod]
    public void MoveSlides_TheListOrderDoesNotMatter_TheSlidesKeepTheirPresentationOrder()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(6, 0, 3, 5);
        using (presentation)
        {
            presentation.Sections.MoveSlides([slides[5], slides[0]], presentation.Sections[1], 1);

            AssertState(presentation, labels, "1 2 3 0 5 4", "A=[1,2] B=[3,0,5,4] C=[]");
        }
    }

    [TestMethod]
    public void MoveSlides_SlidesFromSeveralSectionsBehindAndBeforeTheTarget()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(8, 0, 2, 4, 6);
        using (presentation)
        {
            // Slides 1 and 3 are in front of the target, slides 5 and 7 behind it; slide 4 is in the target itself.
            presentation.Sections.MoveSlides([slides[1], slides[3], slides[4], slides[5], slides[7]], presentation.Sections[2], 0);

            AssertState(presentation, labels, "0 2 1 3 4 5 7 6", "A=[0] B=[2] C=[1,3,4,5,7] D=[6]");
        }
    }

    [TestMethod]
    public void MoveSlides_WithinTheSameSection_ReordersIt()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4, 0);
        using (presentation)
        {
            presentation.Sections.MoveSlides([slides[3]], presentation.Sections[0], 0);
            AssertState(presentation, labels, "3 0 1 2", "A=[3,0,1,2]");

            presentation.Sections.MoveSlides([slides[3], slides[0]], presentation.Sections[0], 2);
            AssertState(presentation, labels, "1 2 3 0", "A=[1,2,3,0]");
        }
    }

    [TestMethod]
    public void MoveSlides_IntoAnEmptySection_AndOutOfASectionThatBecomesEmpty()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(3, 0, 2);
        using (presentation)
        {
            Section empty = presentation.Sections.AddEmpty("E", 1);
            AssertState(presentation, labels, "0 1 2", "A=[0,1] E=[] B=[2]");

            presentation.Sections.MoveSlides([slides[0]], empty);
            AssertState(presentation, labels, "1 0 2", "A=[1] E=[0] B=[2]");

            presentation.Sections.MoveSlides([slides[1], slides[0]], presentation.Sections[2]);
            AssertState(presentation, labels, "2 1 0", "A=[] E=[] B=[2,1,0]");
        }
    }

    [TestMethod]
    public void MoveSlides_OnlyOverTheBorderOfTheSections_IsAChangeThatIsSaved()
    {
        byte[] package;
        using (var built = Presentation.Create())
        {
            for (int i = 0; i < 3; i++)
            {
                _ = built.Slides.Add(built.Layouts[0]);
            }

            _ = built.Sections.Add("A", built.Slides[0]);
            _ = built.Sections.Add("B", built.Slides[1]);
            package = Save(built);
        }

        using var presentation = Presentation.Load(package);
        long version = presentation.Version;
        presentation.Sections.MoveSlides([presentation.Slides[0]], presentation.Sections[1], 0);

        Assert.IsGreaterThan(version, presentation.Version);
        using var again = Presentation.Load(Save(presentation));
        Assert.IsEmpty(again.Sections[0].Slides);
        Assert.HasCount(again.Slides.Count, again.Sections[1].Slides);
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    [TestMethod]
    public void MoveSlides_ThatAreAlreadyThere_ChangeNothing()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4, 0, 3);
        using (presentation)
        {
            long version = presentation.Version;

            presentation.Sections.MoveSlides([slides[0], slides[1]], presentation.Sections[0], 0);
            presentation.Sections.MoveSlides([slides[1], slides[2]], presentation.Sections[0]);
            presentation.Sections.MoveSlides([], presentation.Sections[1]);

            AssertState(presentation, labels, "0 1 2 3", "A=[0,1,2] B=[3]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void MoveSlides_BadArguments_ThrowAndChangeNothing()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4, 0, 2);
        (Presentation other, Slide[] otherSlides, _) = Build(2, 0);
        using (presentation)
        using (other)
        {
            long version = presentation.Version;
            Section target = presentation.Sections[1];

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.MoveSlides(null!, target));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.MoveSlides([slides[0]], null!));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Sections.MoveSlides([slides[0], null!], target));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.MoveSlides([slides[0], slides[0]], target));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.MoveSlides([otherSlides[0]], target));
            _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Sections.MoveSlides([slides[0]], other.Sections[0]));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.MoveSlides([slides[0]], target, -1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.MoveSlides([slides[0]], target, 3));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Sections.MoveSlides([slides[2]], target, 2));

            AssertState(presentation, labels, "0 1 2 3", "A=[0,1] B=[2,3]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    // ---- Clear (FR-DOM-149) ----

    [TestMethod]
    public void Clear_RemovesEverySectionAndKeepsEverySlide()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(5, 0, 2, 3);
        using (presentation)
        {
            Section first = presentation.Sections[0];
            long version = presentation.Version;

            presentation.Sections.Clear();

            AssertState(presentation, labels, "0 1 2 3 4", "none");
            Assert.AreEqual(version + 1, presentation.Version);
            Assert.AreEqual(5, presentation.Slides.Count);
            Assert.IsNull(slides[0].Section);
            Assert.IsNull(first.Presentation);
        }
    }

    [TestMethod]
    public void Clear_WithoutSections_ChangesNothing()
    {
        (Presentation presentation, _, _) = Build(3);
        using (presentation)
        {
            long version = presentation.Version;

            presentation.Sections.Clear();

            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Clear_ThenAdd_StartsAgainWithTheDefaultSection()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4, 0, 2);
        using (presentation)
        {
            presentation.Sections.Clear();

            _ = presentation.Sections.Add("N", slides[2]);

            AssertState(presentation, labels, "0 1 2 3", "Default Section=[0,1] N=[2,3]");
            Assert.AreEqual(4, presentation.Sections[1].RefNumber, "Ref numbers are not reused after Clear.");
        }
    }

    // ---- Limits ----

    [TestMethod]
    public void Add_BeyondMaxSections_ThrowsAndChangesNothing()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4, 0);
        using (presentation)
        {
            presentation.Sections.Limits = new ResourceLimits { MaxSections = 2 };
            _ = presentation.Sections.Add("B", slides[1]);
            long version = presentation.Version;

            _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.Sections.Add("C", slides[2]));
            _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.Sections.AddEmpty("C", 0));
            _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.Sections.Append("C"));

            AssertState(presentation, labels, "0 1 2 3", "A=[0] B=[1,2,3]");
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Add_WithTheDefaultSection_NeedsRoomForBothSections()
    {
        (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(4);
        using (presentation)
        {
            presentation.Sections.Limits = new ResourceLimits { MaxSections = 1 };

            _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.Sections.Add("B", slides[2]));

            AssertState(presentation, labels, "0 1 2 3", "none");
            _ = presentation.Sections.Add("B", slides[0]);
            AssertState(presentation, labels, "0 1 2 3", "B=[0,1,2,3]");
        }
    }

    // ---- Transactions: every operation is one change that rolls back exactly ----

    [TestMethod]
    public void EveryOperation_RollsBackExactly()
    {
        var operations = new List<(string Name, Action<Presentation, Slide[]> Run)>
        {
            ("Add with default", (p, s) => p.Sections.Add("N", s[3])),
            ("Add split", (p, s) => p.Sections.Add("N", s[1])),
            ("Add at section start", (p, s) => p.Sections.Add("N", s[2])),
            ("AddEmpty", (p, s) => p.Sections.AddEmpty("N", 1)),
            ("Append", (p, s) => p.Sections.Append("N")),
            ("Remove keep first", (p, s) => p.Sections.Remove(p.Sections[0])),
            ("Remove keep middle", (p, s) => p.Sections.Remove(p.Sections[1])),
            ("Remove keep last", (p, s) => p.Sections.Remove(p.Sections[2])),
            ("Remove delete middle", (p, s) => p.Sections.Remove(p.Sections[1], SectionRemoval.DeleteSlides)),
            ("Move forward", (p, s) => p.Sections.Move(p.Sections[0], 2)),
            ("Move backward", (p, s) => p.Sections.Move(p.Sections[2], 0)),
            ("MoveSlides", (p, s) => p.Sections.MoveSlides([s[0], s[4]], p.Sections[1], 1)),
            ("MoveSlides to start", (p, s) => p.Sections.MoveSlides([s[5]], p.Sections[0], 0)),
            ("Clear", (p, s) => p.Sections.Clear()),
        };

        foreach ((string name, Action<Presentation, Slide[]> run) in operations)
        {
            (Presentation presentation, Slide[] slides, Dictionary<Slide, int> labels) = Build(6, 0, 2, 4);
            using (presentation)
            {
                // The first section is "A=[0,1]", then "B=[2,3]" and "C=[4,5]"; "Add with default" starts without sections.
                if (name == "Add with default")
                {
                    presentation.Sections.Clear();
                }

                string order = SectionTestSupport.Order(presentation, labels);
                string sections = SectionTestSupport.Sections(presentation, labels);
                int count = presentation.Sections.Count;
                long version = presentation.Version;

                using var transaction = DeckTransaction.Begin(presentation);
                run(presentation, slides);
                Assert.IsTrue(transaction.IsReversible, name);
                Assert.AreEqual(version + 1, presentation.Version, name + ": one call is one version bump.");
                transaction.Rollback();

                Assert.AreEqual(order, SectionTestSupport.Order(presentation, labels), name);
                Assert.AreEqual(sections, SectionTestSupport.Sections(presentation, labels), name);
                Assert.AreEqual(count, presentation.Sections.Count, name);
                Assert.IsTrue(presentation.Sections.Index.IsConsistent(presentation.Slides.Count), name);
                Assert.AreEqual(version + 2, presentation.Version, name + ": the rollback is one more recorded change.");
            }
        }
    }
}
