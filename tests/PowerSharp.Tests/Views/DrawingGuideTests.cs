// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Views;

/// <summary>
/// Tests of the drawing guides: the collections on masters, layouts, the notes and handout masters and the slide and notes views,
/// adding and removing, the validation against the slide size and the values read from files that are kept
/// (T07.08.02, FR-DOM-245, FR-DOM-246).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-245")]
[Requirement("FR-DOM-246")]
public sealed class DrawingGuideTests
{
    // The default slide is 12,192,000 x 6,858,000 EMU.
    private const long Width = 12_192_000;
    private const long Height = 6_858_000;

    // ---- Fixtures ----

    private static (Presentation Presentation, SlideMaster Master, SlideLayout Layout) NewDeck()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation) { PageId = 0x8000_0000 };
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation) { PageId = 0x8000_0001 };
        master.Layouts.AttachLast(layout);
        return (presentation, master, layout);
    }

    private static Length Emu(long emu)
    {
        return new Length(emu);
    }

    // ---- The collections exist ----

    [TestMethod]
    public void EveryPageKindWithGuides_HasAnEmptyCollectionOwnedForItsWholeLife()
    {
        (Presentation presentation, SlideMaster master, SlideLayout layout) = NewDeck();
        var notesMaster = new NotesMaster(presentation);
        var handoutMaster = new HandoutMaster(presentation);
        presentation.SetNotesMaster(notesMaster);
        presentation.SetHandoutMaster(handoutMaster);

        foreach (DrawingGuideCollection guides in new[] { master.Guides, layout.Guides, notesMaster.Guides, handoutMaster.Guides })
        {
            Assert.IsNotNull(guides);
            Assert.AreEqual(0, guides.Count);
        }

        DrawingGuideCollection masterGuides = master.Guides;
        Assert.AreSame(masterGuides, master.Guides);
        Assert.AreNotSame(master.Guides, layout.Guides);
        Assert.IsNull(typeof(SlideMaster).GetProperty(nameof(SlideMaster.Guides))!.GetSetMethod(nonPublic: true));
        Assert.IsNull(typeof(SlideLayout).GetProperty(nameof(SlideLayout.Guides))!.GetSetMethod(nonPublic: true));
        Assert.IsNull(typeof(NotesMaster).GetProperty(nameof(NotesMaster.Guides))!.GetSetMethod(nonPublic: true));
        Assert.IsNull(typeof(HandoutMaster).GetProperty(nameof(HandoutMaster.Guides))!.GetSetMethod(nonPublic: true));
    }

    [TestMethod]
    public void TheSlideAndNotesViewsOfThePresentation_HaveAGuideCollection()
    {
        var presentation = new Presentation();
        var slideView = new CommonSlideViewProperties();
        var notesView = new CommonSlideViewProperties();
        presentation.ViewProperties.Slide = slideView;
        presentation.ViewProperties.Notes = notesView;

        slideView.Guides.Add(DrawingGuideOrientation.Vertical, Emu(100));
        notesView.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(200));

        Assert.AreEqual(1, slideView.Guides.Count);
        Assert.AreEqual(1, notesView.Guides.Count);
        Assert.AreSame(slideView, slideView.Guides[0].Parent);
        Assert.AreSame(presentation, slideView.Guides[0].Presentation);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, notesView.Guides[0].Orientation);
    }

    [TestMethod]
    public void PagesWithoutGuides_AreNotGivenAny()
    {
        Assert.IsNull(typeof(Slide).GetProperty("Guides"));
        Assert.IsNull(typeof(NotesSlide).GetProperty("Guides"));
    }

    // ---- Add ----

    [TestMethod]
    public void Add_CreatesAGuideWithTheSchemaDefaultsForTheDeclaredValues()
    {
        (_, SlideMaster master, _) = NewDeck();

        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(1_587_500));

        Assert.AreEqual(1, master.Guides.Count);
        Assert.AreSame(guide, master.Guides[0]);
        Assert.AreEqual(DrawingGuideOrientation.Horizontal, guide.Orientation);
        Assert.AreEqual(Emu(1_587_500), guide.Position);
        Assert.IsNull(guide.Color);
        Assert.IsNull(guide.Id);
        Assert.IsNull(guide.Name);
        Assert.IsFalse(guide.UserDrawn);
        Assert.AreSame(master, guide.Parent);
        Assert.AreEqual(0, master.Guides.IndexOf(guide));
        Assert.IsTrue(master.Guides.Contains(guide));
    }

    [TestMethod]
    public void Add_KeepsTheOrderOfInsertion_AndRecordsOneMutationEach()
    {
        (Presentation presentation, _, SlideLayout layout) = NewDeck();
        long before = presentation.Version;

        DrawingGuide first = layout.Guides.Add(DrawingGuideOrientation.Vertical, Emu(5));
        DrawingGuide second = layout.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(6));
        DrawingGuide third = layout.Guides.Add(DrawingGuideOrientation.Vertical, Emu(5));

        Assert.AreEqual(before + 3, presentation.Version);
        CollectionAssert.AreEqual(new[] { first, second, third }, layout.Guides.ToArray());
        Assert.AreEqual(Emu(5), third.Position);
    }

    [TestMethod]
    public void Add_TheLimitsOfTheSlide_AreIncluded()
    {
        (_, SlideMaster master, _) = NewDeck();

        master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(0));
        master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width));
        master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(0));
        master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(Height));

        Assert.AreEqual(4, master.Guides.Count);
    }

    [TestMethod]
    public void Add_OutsideTheSlide_ThrowsAndChangesNothing()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width + 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(Height + 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add((DrawingGuideOrientation)5, Emu(10)));

        Assert.AreEqual(0, master.Guides.Count);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Add_TheSideThatCountsFollowsTheOrientation()
    {
        (_, SlideMaster master, _) = NewDeck();

        // 10,000,000 EMU is within the width but beyond the height of the default slide.
        master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(10_000_000));
        ArgumentOutOfRangeException error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(10_000_000)));

        StringAssert.Contains(error.Message, "horizontal");
        StringAssert.Contains(error.Message, "6858000");
        Assert.AreEqual("position", error.ParamName);
    }

    [TestMethod]
    public void Add_IsCheckedAgainstTheSlideSizeOfThePresentation()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        presentation.SlideSize = SlideSize.FromPreset(SlideSizePreset.Screen4x3);

        master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(9_144_000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(9_144_001)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(6_858_001)));
    }

    [TestMethod]
    public void Add_OnTheNotesAndHandoutMasters_IsCheckedAgainstTheSlideSize()
    {
        var presentation = new Presentation();
        var notesMaster = new NotesMaster(presentation);
        var handoutMaster = new HandoutMaster(presentation);
        presentation.SetNotesMaster(notesMaster);
        presentation.SetHandoutMaster(handoutMaster);

        notesMaster.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width));
        handoutMaster.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(Height));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => notesMaster.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width + 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => handoutMaster.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(Height + 1)));
    }

    [TestMethod]
    public void Add_ToViewPropertiesThatBelongToNoPresentation_OnlyRefusesANegativePosition()
    {
        var view = new CommonSlideViewProperties();

        view.Guides.Add(DrawingGuideOrientation.Vertical, Emu(10_000_000_000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => view.Guides.Add(DrawingGuideOrientation.Vertical, Emu(-1)));
        Assert.AreEqual(1, view.Guides.Count);

        // Once the view belongs to a presentation, the guides added from then on are checked against its slide.
        var presentation = new Presentation();
        presentation.ViewProperties.Slide = view;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => view.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width + 1)));
        view.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width));
        Assert.AreEqual(2, view.Guides.Count);
        Assert.AreEqual(Emu(10_000_000_000), view.Guides[0].Position);
    }

    // ---- Guide properties ----

    [TestMethod]
    public void DeclaredValues_AreSettableAndEachChangeIsOneMutation()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(100));
        long before = presentation.Version;

        guide.Color = new Rgb24(0x12, 0x34, 0x56);
        guide.Id = 7;
        guide.Name = "Left margin";
        guide.UserDrawn = true;

        Assert.AreEqual(new Rgb24(0x12, 0x34, 0x56), guide.Color);
        Assert.AreEqual(7u, guide.Id);
        Assert.AreEqual("Left margin", guide.Name);
        Assert.IsTrue(guide.UserDrawn);
        Assert.AreEqual(before + 4, presentation.Version);

        // Assigning what is held changes nothing.
        guide.Color = new Rgb24(0x12, 0x34, 0x56);
        guide.Id = 7;
        guide.Name = "Left margin";
        guide.UserDrawn = true;
        Assert.AreEqual(before + 4, presentation.Version);

        guide.Color = null;
        guide.Id = null;
        guide.Name = null;
        Assert.IsNull(guide.Color);
        Assert.IsNull(guide.Id);
        Assert.IsNull(guide.Name);
    }

    [TestMethod]
    public void Position_OfAGuideInACollection_IsCheckedAgainstTheSlide()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(100));
        long before = presentation.Version;

        guide.Position = Emu(Width);
        Assert.AreEqual(Emu(Width), guide.Position);
        Assert.AreEqual(before + 1, presentation.Version);

        guide.Position = Emu(Width);
        Assert.AreEqual(before + 1, presentation.Version);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guide.Position = Emu(Width + 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guide.Position = Emu(-1));
        Assert.AreEqual(Emu(Width), guide.Position);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Orientation_ChangeChecksThePositionAgainstTheOtherSide()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(10_000_000));
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guide.Orientation = DrawingGuideOrientation.Horizontal);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guide.Orientation = (DrawingGuideOrientation)3);
        Assert.AreEqual(DrawingGuideOrientation.Vertical, guide.Orientation);
        Assert.AreEqual(before, presentation.Version);

        guide.Position = Emu(1_000);
        guide.Orientation = DrawingGuideOrientation.Horizontal;
        guide.Orientation = DrawingGuideOrientation.Horizontal;

        Assert.AreEqual(DrawingGuideOrientation.Horizontal, guide.Orientation);
        Assert.AreEqual(before + 2, presentation.Version);
    }

    [TestMethod]
    public void AGuideThatWasRemoved_HasNoSlideToCheckAgainst()
    {
        (_, SlideMaster master, _) = NewDeck();
        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(100));
        master.Guides.Remove(guide);

        guide.Position = Emu(Width * 10);

        Assert.AreEqual(Emu(Width * 10), guide.Position);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guide.Position = Emu(-1));
    }

    // ---- Remove ----

    [TestMethod]
    public void Remove_DetachesTheGuide_AndAGuideOfAnotherCollectionIsNotRemoved()
    {
        (Presentation presentation, SlideMaster master, SlideLayout layout) = NewDeck();
        DrawingGuide first = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(1));
        DrawingGuide second = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(2));
        DrawingGuide foreign = layout.Guides.Add(DrawingGuideOrientation.Vertical, Emu(3));
        long before = presentation.Version;

        Assert.IsTrue(master.Guides.Remove(first));
        Assert.IsFalse(master.Guides.Remove(first));
        Assert.IsFalse(master.Guides.Remove(foreign));

        Assert.AreEqual(before + 1, presentation.Version);
        CollectionAssert.AreEqual(new[] { second }, master.Guides.ToArray());
        Assert.IsNull(first.Parent);
        Assert.IsNull(first.Presentation);
        Assert.AreEqual(1, layout.Guides.Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => master.Guides.Remove(null!));
    }

    [TestMethod]
    public void RemoveAt_RemovesTheGuideAtThePosition()
    {
        (_, SlideMaster master, _) = NewDeck();
        DrawingGuide first = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(1));
        DrawingGuide second = master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(2));

        master.Guides.RemoveAt(0);

        CollectionAssert.AreEqual(new[] { second }, master.Guides.ToArray());
        Assert.IsNull(first.Parent);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.RemoveAt(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => master.Guides.RemoveAt(-1));
    }

    [TestMethod]
    public void Clear_RemovesEveryGuide_AndClearingAnEmptyCollectionChangesNothing()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        long before = presentation.Version;
        master.Guides.Clear();
        Assert.AreEqual(before, presentation.Version);

        DrawingGuide first = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(1));
        DrawingGuide second = master.Guides.Add(DrawingGuideOrientation.Horizontal, Emu(2));
        long afterAdds = presentation.Version;

        master.Guides.Clear();

        Assert.AreEqual(0, master.Guides.Count);
        Assert.AreEqual(afterAdds + 1, presentation.Version);
        Assert.IsNull(first.Parent);
        Assert.IsNull(second.Parent);
    }

    // ---- Values read from files ----

    [TestMethod]
    public void LoadedGuides_KeepTheirValues_AlsoOutsideTheSlide()
    {
        (_, SlideMaster master, _) = NewDeck();

        DrawingGuide beyond = master.Guides.AddLoaded(
            DrawingGuideOrientation.Vertical, Emu(Width * 3), new Rgb24(1, 2, 3), 9u, "Far right", userDrawn: true);
        DrawingGuide negative = master.Guides.AddLoaded(DrawingGuideOrientation.Horizontal, Emu(-1_587_500), null, null, null, userDrawn: false);

        Assert.AreEqual(Emu(Width * 3), beyond.Position);
        Assert.AreEqual(new Rgb24(1, 2, 3), beyond.Color);
        Assert.AreEqual(9u, beyond.Id);
        Assert.AreEqual("Far right", beyond.Name);
        Assert.IsTrue(beyond.UserDrawn);
        Assert.AreEqual(Emu(-1_587_500), negative.Position);
        Assert.AreSame(master, beyond.Parent);
        CollectionAssert.AreEqual(new[] { beyond, negative }, master.Guides.ToArray());
    }

    [TestMethod]
    public void LoadedGuides_ThatAreOutOfRange_StayWhenTheSameValueIsAssigned_AndOtherValuesAreChecked()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        DrawingGuide guide = master.Guides.AddLoaded(DrawingGuideOrientation.Vertical, Emu(Width * 3), null, null, null, userDrawn: false);
        long before = presentation.Version;

        guide.Position = Emu(Width * 3);
        guide.Name = "kept";

        Assert.AreEqual(Emu(Width * 3), guide.Position);
        Assert.AreEqual(before + 1, presentation.Version);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => guide.Position = Emu(Width * 2));
        guide.Position = Emu(Width / 2);
        Assert.AreEqual(Emu(Width / 2), guide.Position);
    }

    [TestMethod]
    public void LoadedGuides_RejectAnUndefinedOrientation()
    {
        (_, SlideMaster master, _) = NewDeck();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => master.Guides.AddLoaded((DrawingGuideOrientation)2, Emu(1), null, null, null, userDrawn: false));
        Assert.AreEqual(0, master.Guides.Count);
    }

    [TestMethod]
    public void GuidesAreKept_WhenTheSlideSizeShrinks()
    {
        (Presentation presentation, SlideMaster master, _) = NewDeck();
        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(Width));

        presentation.SlideSize = SlideSize.FromPreset(SlideSizePreset.Screen4x3);

        Assert.AreEqual(1, master.Guides.Count);
        Assert.AreEqual(Emu(Width), guide.Position);
    }

    // ---- Ownership ----

    [TestMethod]
    public void AGuide_CannotBeInsertedIntoTwoCollections()
    {
        (_, SlideMaster master, SlideLayout layout) = NewDeck();
        DrawingGuide guide = master.Guides.Add(DrawingGuideOrientation.Vertical, Emu(1));

        Assert.ThrowsExactly<InvalidOperationException>(() => layout.Guides.AttachLast(guide));
        Assert.AreEqual(0, layout.Guides.Count);
        Assert.AreSame(master, guide.Parent);
    }

    [TestMethod]
    public void TheGuidesOfAPage_DoNotTakePartInTheAnchorsOfItsPreservedContent()
    {
        (Presentation presentation, SlideMaster master, SlideLayout layout) = NewDeck();
        var notesMaster = new NotesMaster(presentation);
        var handoutMaster = new HandoutMaster(presentation);

        Assert.AreEqual(-1, master.PreservedChildBase(master.Guides));
        Assert.AreEqual(-1, layout.PreservedChildBase(layout.Guides));
        Assert.AreEqual(-1, notesMaster.PreservedChildBase(notesMaster.Guides));
        Assert.AreEqual(-1, handoutMaster.PreservedChildBase(handoutMaster.Guides));
    }
}
