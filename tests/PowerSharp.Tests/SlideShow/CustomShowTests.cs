// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.SlideShow;

/// <summary>
/// Tests of the custom shows: creation, IDs and names, renaming conflicts, slide lists, and what slide removal and show removal
/// reset (T07.08.04, FR-DOM-262, FR-DOM-263, FR-DOM-024, FR-DOM-261, SR-DOM-007).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-262")]
[Requirement("FR-DOM-263")]
public sealed class CustomShowTests
{
    // ---- Fixtures ----

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static Slide[] AddSlides(Presentation presentation, int count)
    {
        var slides = new Slide[count];
        for (int i = 0; i < count; i++)
        {
            slides[i] = AddSlide(presentation);
        }

        return slides;
    }

    private static CollectingDiagnosticsSink Collect(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        return sink;
    }

    // ---- Ownership ----

    [TestMethod]
    public void CustomShows_IsOwnedByThePresentationAndReadingItChangesNothing()
    {
        var presentation = new Presentation();

        CustomShowCollection shows = presentation.CustomShows;

        Assert.AreSame(shows, presentation.CustomShows);
        Assert.AreEqual(0, shows.Count);
        Assert.AreEqual(0L, presentation.Version);
        Assert.IsNull(typeof(Presentation).GetProperty(nameof(Presentation.CustomShows))!.GetSetMethod(nonPublic: false));
    }

    [TestMethod]
    public void Add_CreatesAShowOwnedByThePresentation()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 2);
        long before = presentation.Version;

        CustomShow show = presentation.CustomShows.Add("Intro", slides);

        Assert.AreEqual("Intro", show.Name);
        Assert.AreSame(presentation, show.Presentation);
        Assert.IsNull(show.Parent);
        Assert.AreEqual(1, presentation.CustomShows.Count);
        Assert.AreSame(show, presentation.CustomShows[0]);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    // ---- IDs ----

    [TestMethod]
    public void Add_AssignsIdsFromZeroUpwards()
    {
        var presentation = new Presentation();

        CustomShow first = presentation.CustomShows.Add("A", []);
        CustomShow second = presentation.CustomShows.Add("B", []);
        CustomShow third = presentation.CustomShows.Add("C", []);

        Assert.AreEqual(0u, first.Id);
        Assert.AreEqual(1u, second.Id);
        Assert.AreEqual(2u, third.Id);
    }

    [TestMethod]
    public void Add_NeverReusesTheIdOfARemovedShow()
    {
        var presentation = new Presentation();
        presentation.CustomShows.Add("A", []);
        CustomShow second = presentation.CustomShows.Add("B", []);

        Assert.IsTrue(presentation.CustomShows.Remove(second));
        CustomShow replacement = presentation.CustomShows.Add("B", []);

        Assert.AreEqual(2u, replacement.Id);
        Assert.IsTrue(presentation.CustomShows.IsIdUsed(1));
    }

    [TestMethod]
    public void Find_ByIdAndByName()
    {
        var presentation = new Presentation();
        CustomShow first = presentation.CustomShows.Add("Alpha", []);
        CustomShow second = presentation.CustomShows.Add("Beta", []);

        Assert.AreSame(second, presentation.CustomShows.FindById(1));
        Assert.IsNull(presentation.CustomShows.FindById(7));
        Assert.AreSame(first, presentation.CustomShows.FindByName("ALPHA"));
        Assert.IsNull(presentation.CustomShows.FindByName("Gamma"));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomShows.FindByName(null!));
    }

    // ---- Names ----

    [TestMethod]
    public void Add_RefusesANameThatIsUsedIgnoringCase()
    {
        var presentation = new Presentation();
        presentation.CustomShows.Add("Sales", []);
        long before = presentation.Version;

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.Add("SALES", []));

        Assert.AreEqual("name", ex.ParamName);
        Assert.AreEqual(1, presentation.CustomShows.Count);
        Assert.AreEqual(before, presentation.Version);
        Assert.AreEqual(1, presentation.CustomShows.Count);
    }

    [TestMethod]
    public void Add_ComparesNamesOrdinally()
    {
        var presentation = new Presentation();
        presentation.CustomShows.Add("Straße", []);

        // ß and "ss" are different ordinally: no culture-sensitive folding.
        CustomShow other = presentation.CustomShows.Add("STRASSE", []);

        Assert.AreEqual(2, presentation.CustomShows.Count);
        Assert.AreEqual("STRASSE", other.Name);
    }

    [TestMethod]
    public void Add_RefusesNullAndEmptyArguments()
    {
        var presentation = new Presentation();

        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomShows.Add(null!, []));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.Add(string.Empty, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomShows.Add("A", null!));
        Assert.AreEqual(0, presentation.CustomShows.Count);
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void Name_RenamesAndRecordsOneMutation()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("Old", []);
        long before = presentation.Version;

        show.Name = "New";

        Assert.AreEqual("New", show.Name);
        Assert.AreEqual(before + 1, presentation.Version);

        show.Name = "New";
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Name_AllowsChangingTheCaseOfTheShowsOwnName()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("intro", []);

        show.Name = "INTRO";

        Assert.AreEqual("INTRO", show.Name);
    }

    [TestMethod]
    public void Name_RefusesAnotherShowsNameAndKeepsTheOldOne()
    {
        var presentation = new Presentation();
        presentation.CustomShows.Add("Sales", []);
        CustomShow show = presentation.CustomShows.Add("Support", []);
        long before = presentation.Version;

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => show.Name = "sales");

        Assert.AreEqual("value", ex.ParamName);
        StringAssert.Contains(ex.Message, "Sales");
        Assert.AreEqual("Support", show.Name);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Name_RefusesNullAndEmpty()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("A", []);

        Assert.ThrowsExactly<ArgumentNullException>(() => show.Name = null!);
        Assert.ThrowsExactly<ArgumentException>(() => show.Name = string.Empty);
        Assert.AreEqual("A", show.Name);
    }

    [TestMethod]
    public void Name_ARemovedShowGivesUpItsNameToAnotherShow()
    {
        var presentation = new Presentation();
        CustomShow removed = presentation.CustomShows.Add("Same", []);
        presentation.CustomShows.Remove(removed);
        presentation.CustomShows.Add("Same", []);

        removed.Name = "same";

        Assert.AreEqual("same", removed.Name);
    }

    // ---- Slide lists ----

    [TestMethod]
    public void Add_KeepsTheOrderAndRepeatedSlides()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 3);

        CustomShow show = presentation.CustomShows.Add("Tour", [slides[2], slides[0], slides[2], slides[2]]);

        CollectionAssert.AreEqual(new[] { slides[2], slides[0], slides[2], slides[2] }, show.Slides.ToArray());
    }

    [TestMethod]
    public void Add_CopiesTheSlideList()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 2);
        var list = new List<Slide> { slides[0] };

        CustomShow show = presentation.CustomShows.Add("Copy", list);
        list.Add(slides[1]);

        Assert.AreEqual(1, show.Slides.Count);
    }

    [TestMethod]
    public void Add_AllowsAnEmptyShow()
    {
        var presentation = new Presentation();

        CustomShow show = presentation.CustomShows.Add("Empty", []);

        Assert.AreEqual(0, show.Slides.Count);
    }

    [TestMethod]
    public void Add_RefusesSlidesOfAnotherPresentationNullsAndDetachedSlides()
    {
        var presentation = new Presentation();
        var other = new Presentation();
        Slide own = AddSlide(presentation);
        Slide foreign = AddSlide(other);
        var detached = new Slide(presentation);
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.Add("A", [own, foreign]));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.Add("B", [detached]));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.Add("C", [own, null!]));

        Assert.AreEqual(0, presentation.CustomShows.Count);
        Assert.AreEqual(before, presentation.Version);
        Assert.IsFalse(presentation.CustomShows.IsIdUsed(0));
        Assert.AreEqual(0u, presentation.CustomShows.Add("D", []).Id);
    }

    [TestMethod]
    public void SetSlides_ReplacesTheListAsOneMutation()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 3);
        CustomShow show = presentation.CustomShows.Add("Show", [slides[0]]);
        long before = presentation.Version;

        show.SetSlides([slides[1], slides[1], slides[2]]);

        CollectionAssert.AreEqual(new[] { slides[1], slides[1], slides[2] }, show.Slides.ToArray());
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void SetSlides_TheSameListChangesNothing()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 2);
        CustomShow show = presentation.CustomShows.Add("Show", [slides[0], slides[1]]);
        long before = presentation.Version;

        show.SetSlides([slides[0], slides[1]]);

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void SetSlides_TheSlidesPropertyIsALiveReadOnlyView()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 2);
        CustomShow show = presentation.CustomShows.Add("Show", [slides[0]]);
        IReadOnlyList<Slide> view = show.Slides;

        show.SetSlides([slides[1], slides[0]]);

        Assert.AreEqual(2, view.Count);
        Assert.IsFalse(view is IList<Slide> { IsReadOnly: false });
    }

    [TestMethod]
    public void SetSlides_RefusesBadListsAndKeepsTheOldOne()
    {
        var presentation = new Presentation();
        var other = new Presentation();
        Slide[] slides = AddSlides(presentation, 2);
        Slide foreign = AddSlide(other);
        CustomShow show = presentation.CustomShows.Add("Show", [slides[0]]);
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => show.SetSlides(null!));
        Assert.ThrowsExactly<ArgumentException>(() => show.SetSlides([slides[1], foreign]));
        Assert.ThrowsExactly<ArgumentException>(() => show.SetSlides([null!]));

        CollectionAssert.AreEqual(new[] { slides[0] }, show.Slides.ToArray());
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void SetSlides_ARemovedShowCannotBeChanged()
    {
        var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        CustomShow show = presentation.CustomShows.Add("Gone", [slide]);
        presentation.CustomShows.Remove(show);

        Assert.ThrowsExactly<InvalidOperationException>(() => show.SetSlides([]));
        CollectionAssert.AreEqual(new[] { slide }, show.Slides.ToArray());
    }

    // ---- Slide deletion ----

    [TestMethod]
    public void RemovingASlide_RemovesEveryOccurrenceFromEveryShow()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 3);
        CustomShow first = presentation.CustomShows.Add("First", [slides[0], slides[1], slides[0], slides[2]]);
        CustomShow second = presentation.CustomShows.Add("Second", [slides[0]]);
        CustomShow untouched = presentation.CustomShows.Add("Untouched", [slides[1], slides[2]]);
        long before = presentation.Version;

        presentation.Slides.DetachItem(slides[0]);

        CollectionAssert.AreEqual(new[] { slides[1], slides[2] }, first.Slides.ToArray());
        Assert.AreEqual(0, second.Slides.Count);
        CollectionAssert.AreEqual(new[] { slides[1], slides[2] }, untouched.Slides.ToArray());
        Assert.AreEqual(3, presentation.CustomShows.Count, "An emptied show stays.");

        // The slide removal, and one change per show that listed the slide.
        Assert.AreEqual(before + 3, presentation.Version);
    }

    [TestMethod]
    public void RemovingASlide_NotInAnyShowRecordsOnlyTheRemoval()
    {
        var presentation = new Presentation();
        Slide[] slides = AddSlides(presentation, 2);
        presentation.CustomShows.Add("Only first", [slides[0]]);
        long before = presentation.Version;

        presentation.Slides.DetachItem(slides[1]);

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void RemovingASlide_NeverCreatesTheCollection()
    {
        var presentation = new Presentation();
        Slide slide = AddSlide(presentation);

        presentation.Slides.DetachItem(slide);

        Assert.IsNull(GetCustomShowsField(presentation));
    }

    private static object? GetCustomShowsField(Presentation presentation)
    {
        return typeof(Presentation)
            .GetField("_customShows", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(presentation);
    }

    // ---- Show deletion ----

    [TestMethod]
    public void Remove_DetachesTheShowAndRecordsOneMutation()
    {
        var presentation = new Presentation();
        Slide slide = AddSlide(presentation);
        CustomShow show = presentation.CustomShows.Add("Gone", [slide]);
        long before = presentation.Version;

        bool removed = presentation.CustomShows.Remove(show);

        Assert.IsTrue(removed);
        Assert.AreEqual(0, presentation.CustomShows.Count);
        Assert.IsNull(show.Presentation);
        Assert.AreEqual(before + 1, presentation.Version);
        Assert.IsFalse(presentation.CustomShows.Remove(show));
        Assert.AreEqual(before + 1, presentation.Version);
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomShows.Remove(null!));
    }

    [TestMethod]
    public void Remove_AShowOfAnotherPresentationIsNotRemoved()
    {
        var presentation = new Presentation();
        var other = new Presentation();
        CustomShow foreign = other.CustomShows.Add("Foreign", []);

        Assert.IsFalse(presentation.CustomShows.Remove(foreign));
        Assert.AreEqual(1, other.CustomShows.Count);
    }

    [TestMethod]
    public void Remove_ResetsARangeThatRunsTheShowAndReportsPS0706()
    {
        var presentation = new Presentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        CustomShow show = presentation.CustomShows.Add("Run", []);
        presentation.SlideShow.Range = SlideShowRange.FromCustomShow(show);

        presentation.CustomShows.Remove(show);

        Assert.AreEqual(SlideShowRange.All, presentation.SlideShow.Range);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("PS0706", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void Remove_LeavesARangeThatRunsAnotherShowOrSlides()
    {
        var presentation = new Presentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        CustomShow kept = presentation.CustomShows.Add("Kept", []);
        CustomShow removed = presentation.CustomShows.Add("Removed", []);
        presentation.SlideShow.Range = SlideShowRange.FromCustomShow(kept);

        presentation.CustomShows.Remove(removed);

        Assert.AreSame(kept, presentation.SlideShow.Range.Show);
        presentation.SlideShow.Range = SlideShowRange.FromSlides(1, 3);
        presentation.CustomShows.Remove(kept);
        Assert.AreEqual(SlideShowRange.FromSlides(1, 3), presentation.SlideShow.Range);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Remove_WorksWithoutAReporterAndWithoutSlideShowSettings()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("Quiet", []);

        Assert.IsTrue(presentation.CustomShows.Remove(show));
        Assert.IsNull(presentation.ExistingSlideShow, "Removing a show does not create the slide show settings.");
    }

    [TestMethod]
    public void Remove_ResetsTheRegisteredReferrersAndReportsPS0706Once()
    {
        var presentation = new Presentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        CustomShow show = presentation.CustomShows.Add("Linked", []);
        CustomShow other = presentation.CustomShows.Add("Other", []);
        var seen = new List<CustomShow>();
        presentation.CustomShows.AddReferrer(removed =>
        {
            seen.Add(removed);
            return removed == show ? 3 : 0;
        });

        presentation.CustomShows.Remove(other);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        presentation.CustomShows.Remove(show);

        CollectionAssert.AreEqual(new[] { other, show }, seen);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("PS0706", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void Remove_EachRemovedShowReportsItsOwnPS0706()
    {
        var presentation = new Presentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        presentation.CustomShows.AddReferrer(static _ => 1);
        CustomShow first = presentation.CustomShows.Add("One", []);
        CustomShow second = presentation.CustomShows.Add("Two", []);

        presentation.CustomShows.Remove(first);
        presentation.CustomShows.Remove(second);

        Assert.AreEqual(2, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Clear_RemovesEveryShowAndResetsTheRange()
    {
        var presentation = new Presentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        presentation.CustomShows.Add("One", []);
        CustomShow second = presentation.CustomShows.Add("Two", []);
        presentation.SlideShow.Range = SlideShowRange.FromCustomShow(second);

        presentation.CustomShows.Clear();

        Assert.AreEqual(0, presentation.CustomShows.Count);
        Assert.AreEqual(SlideShowRange.All, presentation.SlideShow.Range);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.IsNull(second.Presentation);

        long before = presentation.Version;
        presentation.CustomShows.Clear();
        Assert.AreEqual(before, presentation.Version);
    }

    // ---- The custom show range ----

    [TestMethod]
    public void Range_FromCustomShowHoldsTheShow()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("Run", []);

        var range = SlideShowRange.FromCustomShow(show);
        presentation.SlideShow.Range = range;

        Assert.AreEqual(SlideShowRangeKind.CustomShow, range.Kind);
        Assert.AreSame(show, range.Show);
        Assert.AreEqual(0, range.Start);
        Assert.AreEqual(0, range.End);
        Assert.AreEqual(range, presentation.SlideShow.Range);
        Assert.AreNotEqual(range, SlideShowRange.All);
        Assert.IsNull(SlideShowRange.All.Show);
        Assert.IsNull(SlideShowRange.FromSlides(1, 2).Show);
        Assert.ThrowsExactly<ArgumentNullException>(() => SlideShowRange.FromCustomShow(null!));
    }

    [TestMethod]
    public void Range_RefusesAShowOfAnotherPresentationOrARemovedShow()
    {
        var presentation = new Presentation();
        var other = new Presentation();
        CustomShow foreign = other.CustomShows.Add("Foreign", []);
        CustomShow removed = presentation.CustomShows.Add("Removed", []);
        presentation.CustomShows.Remove(removed);
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => presentation.SlideShow.Range = SlideShowRange.FromCustomShow(foreign));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.SlideShow.Range = SlideShowRange.FromCustomShow(removed));

        Assert.AreEqual(SlideShowRange.All, presentation.SlideShow.Range);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Range_SettingTheSameShowRangeChangesNothing()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("Run", []);
        presentation.SlideShow.Range = SlideShowRange.FromCustomShow(show);
        long before = presentation.Version;

        presentation.SlideShow.Range = SlideShowRange.FromCustomShow(show);

        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Hyperlinks ----

    [TestMethod]
    public void Hyperlink_ToCustomShowHoldsTheShowAndTheReturnFlag()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("Target", []);

        var returning = Hyperlink.ToCustomShow(show, returnAfter: true);
        var oneWay = Hyperlink.ToCustomShow(show, returnAfter: false);

        Assert.AreEqual(HyperlinkActionType.CustomShow, returning.ActionType);
        Assert.AreSame(show, returning.TargetCustomShow);
        Assert.IsTrue(returning.ReturnAfterCustomShow);
        Assert.IsFalse(oneWay.ReturnAfterCustomShow);
        Assert.IsNull(returning.TargetSlide);
        Assert.IsNull(Hyperlink.None.TargetCustomShow);
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.ToCustomShow((CustomShow)null!, returnAfter: true));
    }

    // ---- Loading ----

    [TestMethod]
    public void AddLoaded_KeepsTheIdAndReservesIt()
    {
        var presentation = new Presentation();
        Slide slide = AddSlide(presentation);

        CustomShow loaded = presentation.CustomShows.AddLoaded("Loaded", 40, [slide]);
        CustomShow next = presentation.CustomShows.Add("Next", []);

        Assert.AreEqual(40u, loaded.Id);
        Assert.AreEqual(41u, next.Id);
        Assert.IsTrue(presentation.CustomShows.IsIdUsed(40));
        Assert.IsTrue(presentation.CustomShows.IsNameInUse("LOADED"));
        CollectionAssert.AreEqual(new[] { slide }, loaded.Slides.ToArray());
    }

    [TestMethod]
    public void AddLoaded_WithoutAnIdAllocatesOne()
    {
        var presentation = new Presentation();

        CustomShow loaded = presentation.CustomShows.AddLoaded("Loaded", null, []);

        Assert.AreEqual(0u, loaded.Id);
    }

    [TestMethod]
    public void AddLoaded_RefusesAUsedIdOrNameAndReservesNothing()
    {
        var presentation = new Presentation();
        presentation.CustomShows.AddLoaded("A", 5, []);

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.AddLoaded("B", 5, []));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomShows.AddLoaded("a", 6, []));

        Assert.IsFalse(presentation.CustomShows.IsIdUsed(6));
        Assert.AreEqual(1, presentation.CustomShows.Count);
    }

    [TestMethod]
    public void AddLoaded_AcceptsTheLargestId()
    {
        var presentation = new Presentation();

        CustomShow loaded = presentation.CustomShows.AddLoaded("Max", uint.MaxValue, []);
        CustomShow next = presentation.CustomShows.Add("Next", []);

        Assert.AreEqual(uint.MaxValue, loaded.Id);
        Assert.AreEqual(0u, next.Id);
    }

    [TestMethod]
    public void DiagnosticName_NamesTheShowAndItsId()
    {
        var presentation = new Presentation();
        CustomShow show = presentation.CustomShows.Add("Tour", []);

        Assert.AreEqual("custom show 'Tour' (ID " + 0.ToString(CultureInfo.InvariantCulture) + ")", show.DiagnosticName);
    }
}
