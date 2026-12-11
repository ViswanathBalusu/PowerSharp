// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// Tests of the presentation root: the page collections, the notes and handout master slots, <c>SourceFormat</c> and the
/// ID lookup (T07.01.02, FR-DOM-001, FR-DOM-002, FR-DOM-004, IR-DOM-002, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-001")]
[Requirement("FR-DOM-002")]
[Requirement("FR-DOM-004")]
[Requirement("IR-DOM-002")]
public sealed class PresentationRootTests
{
    private const uint FirstMasterId = 2147483648u;

    // ---- Fixtures ----

    private static Slide NewSlide(Presentation presentation, uint id)
    {
        return new Slide(presentation) { PageId = id };
    }

    private static SlideLayout NewLayout(Presentation presentation, uint id, string? name = null)
    {
        return new SlideLayout(presentation) { PageId = id, Name = name };
    }

    private static SlideMaster NewMaster(Presentation presentation, uint id, params SlideLayout[] layouts)
    {
        var master = new SlideMaster(presentation) { PageId = id };
        foreach (SlideLayout layout in layouts)
        {
            master.Layouts.AttachLast(layout);
        }

        return master;
    }

    /// <summary>A presentation with two masters of two and one layouts and three slides, attached as a reader would.</summary>
    private static (Presentation Presentation, SlideMaster[] Masters, SlideLayout[] Layouts, Slide[] Slides) NewDeck()
    {
        var presentation = new Presentation();
        SlideLayout[] layouts =
        [
            NewLayout(presentation, FirstMasterId + 1, "A1"),
            NewLayout(presentation, FirstMasterId + 2, "A2"),
            NewLayout(presentation, FirstMasterId + 4, "B1"),
        ];
        SlideMaster[] masters =
        [
            NewMaster(presentation, FirstMasterId, layouts[0], layouts[1]),
            NewMaster(presentation, FirstMasterId + 3, layouts[2]),
        ];
        foreach (SlideMaster master in masters)
        {
            presentation.Masters.AttachLast(master);
        }

        Slide[] slides = [NewSlide(presentation, 256), NewSlide(presentation, 257), NewSlide(presentation, 300)];
        foreach (Slide slide in slides)
        {
            presentation.Slides.AttachLast(slide);
        }

        return (presentation, masters, layouts, slides);
    }

    // ---- Empty root ----

    [TestMethod]
    public void Create_CollectionsAreEmptyAndNeverNull()
    {
        using var presentation = Presentation.Create();

        Assert.IsNotNull(presentation.Slides);
        Assert.IsNotNull(presentation.Masters);
        Assert.IsNotNull(presentation.Layouts);
        Assert.AreEqual(0, presentation.Slides.Count);
        Assert.AreEqual(0, presentation.Masters.Count);
        Assert.AreEqual(0, presentation.Layouts.Count);
        Assert.IsNull(presentation.NotesMaster);
        Assert.IsNull(presentation.HandoutMaster);
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void Collections_AreTheSameInstanceOnEveryRead()
    {
        var presentation = new Presentation();

        SlideCollection slides = presentation.Slides;
        MasterCollection masters = presentation.Masters;
        PresentationLayouts layouts = presentation.Layouts;
        PresentationSettings settings = presentation.Settings;

        Assert.AreSame(slides, presentation.Slides);
        Assert.AreSame(masters, presentation.Masters);
        Assert.AreSame(layouts, presentation.Layouts);
        Assert.AreSame(settings, presentation.Settings);
    }

    [TestMethod]
    public void Collections_ImplementIReadOnlyListOfTheirPageKind()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);

        Assert.IsInstanceOfType<IReadOnlyList<Slide>>(presentation.Slides);
        Assert.IsInstanceOfType<IReadOnlyList<SlideMaster>>(presentation.Masters);
        Assert.IsInstanceOfType<IReadOnlyList<SlideLayout>>(presentation.Layouts);
        Assert.IsInstanceOfType<IReadOnlyList<SlideLayout>>(master.Layouts);
        Assert.IsNotNull(master.Layouts);
        Assert.AreEqual(0, master.Layouts.Count);
    }

    [TestMethod]
    public void Collections_HaveNoPublicSetterOrConstructor()
    {
        foreach (string name in new[] { "Slides", "Masters", "Layouts", "Settings", "NotesMaster", "HandoutMaster", "SourceFormat" })
        {
            Assert.IsNull(typeof(Presentation).GetProperty(name)!.GetSetMethod(nonPublic: false), name);
        }

        foreach (Type type in new[] { typeof(SlideCollection), typeof(MasterCollection), typeof(LayoutCollection), typeof(PresentationLayouts) })
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.AreEqual(0, type.GetConstructors().Length, type.Name);
        }
    }

    [TestMethod]
    public void Settings_AreOwnedByThePresentationAndVersioned()
    {
        var presentation = new Presentation();

        presentation.Settings.RightToLeft = true;

        Assert.AreSame(presentation, presentation.Settings.Presentation);
        Assert.IsNull(presentation.Settings.Parent);
        Assert.AreEqual(1L, presentation.Version);
    }

    // ---- SourceFormat ----

    [TestMethod]
    public void SourceFormat_AfterCreate_IsNull()
    {
        using var presentation = Presentation.Create();

        Assert.IsNull(presentation.SourceFormat);
    }

    [TestMethod]
    public void SourceFormat_SetByReader_IsReportedWithItsVariant()
    {
        var presentation = new Presentation { SourceFormat = DocumentFormat.PptxFlatXml };

        Assert.AreEqual(DocumentFormat.PptxFlatXml, presentation.SourceFormat);
        Assert.AreEqual(0L, presentation.Version);
    }

    // ---- Slides ----

    [TestMethod]
    public void Slides_Attach_OwnedByPresentationWithIndexAndOneVersion()
    {
        var presentation = new Presentation();
        Slide first = NewSlide(presentation, 256);
        Slide second = NewSlide(presentation, 260);

        presentation.Slides.AttachLast(first);
        presentation.Slides.AttachLast(second);

        Assert.AreEqual(2L, presentation.Version);
        Assert.AreSame(presentation, second.Presentation);
        Assert.IsNull(second.Parent);
        Assert.AreEqual(256u, first.Id);
        Assert.AreEqual(1, second.Index);
        Assert.AreEqual(2, second.Number);
        CollectionAssert.AreEqual(new[] { first, second }, presentation.Slides.ToArray());
    }

    [TestMethod]
    public void Slides_Detach_ClearsIndexAndPosition()
    {
        (Presentation presentation, _, _, Slide[] slides) = NewDeck();
        long before = presentation.Version;

        Assert.IsTrue(presentation.Slides.DetachItem(slides[1]));

        Assert.AreEqual(before + 1, presentation.Version);
        Assert.AreEqual(-1, slides[1].Index);
        Assert.AreEqual(-1, slides[1].Number);
        Assert.AreEqual(1, slides[2].Index);
        Assert.AreEqual(257u, slides[1].Id);
        Assert.IsNull(presentation.FindById(257));
        Assert.IsNull(presentation.Slides.FindById(257));
    }

    [TestMethod]
    public void Slides_ReattachAfterRemoval_IsFoundAgain()
    {
        (Presentation presentation, _, _, Slide[] slides) = NewDeck();
        presentation.Slides.DetachItem(slides[0]);

        presentation.Slides.AttachAt(0, slides[0]);

        Assert.AreSame(slides[0], presentation.FindById(256));
        Assert.AreEqual(0, slides[0].Index);
    }

    [TestMethod]
    public void Slides_FromAnotherPresentation_ThrowsAndChangesNothing()
    {
        var presentation = new Presentation();
        Slide foreign = NewSlide(new Presentation(), 256);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Slides.AttachLast(foreign));

        StringAssert.Contains(error.Message, "Importer");
        Assert.AreEqual(0, presentation.Slides.Count);
        Assert.IsNull(presentation.FindById(256));
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void Slides_AlreadyAttached_ThrowsAndKeepsIndex()
    {
        (Presentation presentation, _, _, Slide[] slides) = NewDeck();
        long before = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Slides.AttachLast(slides[0]));

        Assert.AreEqual(3, presentation.Slides.Count);
        Assert.AreSame(slides[0], presentation.FindById(256));
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Slides_DuplicateId_ThrowsAndChangesNothing()
    {
        (Presentation presentation, _, _, Slide[] slides) = NewDeck();
        Slide duplicate = NewSlide(presentation, 257);
        long before = presentation.Version;

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Slides.AttachLast(duplicate));

        StringAssert.Contains(error.Message, "257");
        Assert.AreEqual(3, presentation.Slides.Count);
        Assert.IsNull(duplicate.Presentation);
        Assert.AreSame(slides[1], presentation.FindById(257));
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(255u)]
    [DataRow(2147483648u)]
    [DataRow(uint.MaxValue)]
    [Requirement("FR-DOM-042")]
    public void Slides_IdOutOfSlideRange_Throws(uint id)
    {
        var presentation = new Presentation();
        Slide slide = NewSlide(presentation, id);

        Assert.ThrowsExactly<ArgumentException>(() => presentation.Slides.AttachLast(slide));

        Assert.AreEqual(0, presentation.Slides.Count);
        Assert.IsNull(slide.Presentation);
    }

    [TestMethod]
    [DataRow(256u)]
    [DataRow(2147483647u)]
    public void Slides_IdAtRangeBounds_IsAccepted(uint id)
    {
        var presentation = new Presentation();

        presentation.Slides.AttachLast(NewSlide(presentation, id));

        Assert.AreEqual(id, presentation.Slides[0].Id);
        Assert.AreSame(presentation.Slides[0], presentation.FindById(id));
    }

    [TestMethod]
    public void Slides_DetachAll_EmptiesIndex()
    {
        (Presentation presentation, _, _, Slide[] slides) = NewDeck();

        presentation.Slides.DetachAll();

        Assert.AreEqual(0, presentation.Slides.Count);
        Assert.IsNull(presentation.FindById(256));
        Assert.IsNull(presentation.FindById(300));
        Assert.AreEqual(-1, slides[2].Index);
        Assert.IsNotNull(presentation.FindById(FirstMasterId));
    }

    [TestMethod]
    public void Slides_FindById_IgnoresLayoutsAndMasters()
    {
        (Presentation presentation, SlideMaster[] masters, _, Slide[] slides) = NewDeck();

        Assert.AreSame(slides[2], presentation.Slides.FindById(300));
        Assert.IsNull(presentation.Slides.FindById(masters[0].Id));
        Assert.IsNull(presentation.Slides.FindById(999));
    }

    // ---- Masters and layouts ----

    [TestMethod]
    public void Masters_Attach_OwnedByPresentationAndLayoutsByMaster()
    {
        (Presentation presentation, SlideMaster[] masters, SlideLayout[] layouts, _) = NewDeck();

        CollectionAssert.AreEqual(masters, presentation.Masters.ToArray());
        Assert.AreSame(presentation, masters[0].Presentation);
        Assert.IsNull(masters[0].Parent);
        Assert.AreSame(masters[0], layouts[1].Parent);
        Assert.AreSame(masters[0], layouts[1].Master);
        Assert.AreSame(masters[1], layouts[2].Master);
        Assert.AreSame(presentation, layouts[2].Presentation);
    }

    [TestMethod]
    public void Layouts_ListMasterThenLayoutOrder()
    {
        (Presentation presentation, _, SlideLayout[] layouts, _) = NewDeck();
        PresentationLayouts all = presentation.Layouts;

        Assert.AreEqual(3, all.Count);
        CollectionAssert.AreEqual(layouts, all.ToArray());
        for (int i = 0; i < layouts.Length; i++)
        {
            Assert.AreSame(layouts[i], all[i]);
            Assert.AreEqual(i, all.IndexOf(layouts[i]));
        }
    }

    [TestMethod]
    public void Layouts_IsALiveView()
    {
        (Presentation presentation, SlideMaster[] masters, SlideLayout[] layouts, _) = NewDeck();
        SlideLayout added = NewLayout(presentation, FirstMasterId + 10, "A3");

        masters[0].Layouts.AttachLast(added);

        Assert.AreEqual(4, presentation.Layouts.Count);
        Assert.AreSame(added, presentation.Layouts[2]);
        Assert.AreSame(layouts[2], presentation.Layouts[3]);

        masters[0].Layouts.MoveItem(2, 0);

        Assert.AreSame(added, presentation.Layouts[0]);
        Assert.AreSame(layouts[0], presentation.Layouts[1]);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    public void Layouts_IndexOutOfRange_Throws(int index)
    {
        (Presentation presentation, _, _, _) = NewDeck();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Layouts[index]);
    }

    [TestMethod]
    public void Layouts_IndexOf_LayoutOutsideThePresentationMasters_IsMinusOne()
    {
        (Presentation presentation, _, _, _) = NewDeck();
        SlideLayout loose = NewLayout(presentation, FirstMasterId + 20);
        SlideMaster detachedMaster = NewMaster(presentation, FirstMasterId + 21, NewLayout(presentation, FirstMasterId + 22));

        Assert.AreEqual(-1, presentation.Layouts.IndexOf(loose));
        Assert.AreEqual(-1, presentation.Layouts.IndexOf(detachedMaster.Layouts[0]));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Layouts.IndexOf(null!));
    }

    [TestMethod]
    public void Masters_Detach_RemovesMasterAndItsLayoutsFromLookupAndView()
    {
        (Presentation presentation, SlideMaster[] masters, SlideLayout[] layouts, _) = NewDeck();
        long before = presentation.Version;

        Assert.IsTrue(presentation.Masters.DetachItem(masters[0]));

        Assert.AreEqual(before + 1, presentation.Version);
        Assert.IsNull(presentation.FindById(masters[0].Id));
        Assert.IsNull(presentation.FindById(layouts[0].Id));
        Assert.IsNull(presentation.FindById(layouts[1].Id));
        Assert.AreSame(layouts[2], presentation.FindById(layouts[2].Id));
        CollectionAssert.AreEqual(new[] { layouts[2] }, presentation.Layouts.ToArray());
        Assert.AreSame(masters[0], layouts[0].Master);
        Assert.IsNull(layouts[0].Presentation);
    }

    [TestMethod]
    public void Masters_ReattachAfterRemoval_IndexesItsLayoutsAgain()
    {
        (Presentation presentation, SlideMaster[] masters, SlideLayout[] layouts, _) = NewDeck();
        presentation.Masters.DetachItem(masters[0]);

        presentation.Masters.AttachLast(masters[0]);

        Assert.AreSame(masters[0], presentation.FindById(masters[0].Id));
        Assert.AreSame(layouts[1], presentation.FindById(layouts[1].Id));
        CollectionAssert.AreEqual(new[] { layouts[2], layouts[0], layouts[1] }, presentation.Layouts.ToArray());
    }

    [TestMethod]
    public void Layouts_AttachToAttachedMaster_IsFoundAndDetachRemovesIt()
    {
        (Presentation presentation, SlideMaster[] masters, _, _) = NewDeck();
        SlideLayout layout = NewLayout(presentation, FirstMasterId + 30);
        long before = presentation.Version;

        masters[1].Layouts.AttachLast(layout);

        Assert.AreEqual(before + 1, presentation.Version);
        Assert.AreSame(layout, presentation.FindById(FirstMasterId + 30));

        masters[1].Layouts.DetachItem(layout);

        Assert.IsNull(presentation.FindById(FirstMasterId + 30));
        Assert.IsNull(layout.Master);
        Assert.AreEqual(FirstMasterId + 30, layout.Id);
    }

    [TestMethod]
    public void Layouts_DetachAllOfAnAttachedMaster_RemovesThemFromLookup()
    {
        (Presentation presentation, SlideMaster[] masters, SlideLayout[] layouts, _) = NewDeck();

        masters[0].Layouts.DetachAll();

        Assert.IsNull(presentation.FindById(layouts[0].Id));
        Assert.IsNull(presentation.FindById(layouts[1].Id));
        Assert.AreSame(masters[0], presentation.FindById(masters[0].Id));
        Assert.AreEqual(1, presentation.Layouts.Count);
    }

    [TestMethod]
    public void Layouts_OfADetachedMaster_AreNotFoundUntilTheMasterIsAttached()
    {
        var presentation = new Presentation();
        SlideLayout layout = NewLayout(presentation, FirstMasterId + 1);
        SlideMaster master = NewMaster(presentation, FirstMasterId, layout);

        Assert.IsNull(presentation.FindById(layout.Id));
        Assert.AreEqual(0L, presentation.Version);

        presentation.Masters.AttachLast(master);

        Assert.AreSame(layout, presentation.FindById(layout.Id));
        Assert.AreSame(master, presentation.FindById(master.Id));
        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    [Requirement("FR-DOM-042")]
    public void Layouts_IdOfAnotherMaster_ThrowsBecauseMastersAndLayoutsShareOneSpace()
    {
        (Presentation presentation, SlideMaster[] masters, _, _) = NewDeck();
        SlideLayout clash = NewLayout(presentation, masters[1].Id);
        long before = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => masters[0].Layouts.AttachLast(clash));

        Assert.AreEqual(2, masters[0].Layouts.Count);
        Assert.IsNull(clash.Master);
        Assert.AreSame(masters[1], presentation.FindById(masters[1].Id));
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Masters_WithLayoutIdTakenInThePresentation_ThrowsAndChangesNothing()
    {
        (Presentation presentation, _, SlideLayout[] layouts, _) = NewDeck();
        SlideMaster master = NewMaster(presentation, FirstMasterId + 40, NewLayout(presentation, layouts[0].Id));
        long before = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Masters.AttachLast(master));

        Assert.AreEqual(2, presentation.Masters.Count);
        Assert.IsNull(master.Presentation);
        Assert.IsNull(presentation.FindById(FirstMasterId + 40));
        Assert.AreSame(layouts[0], presentation.FindById(layouts[0].Id));
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Masters_WithDuplicateIdsInside_ThrowsOnAttach()
    {
        var presentation = new Presentation();
        SlideMaster sameAsMaster = NewMaster(presentation, FirstMasterId, NewLayout(presentation, FirstMasterId));
        SlideMaster twoLayoutsOneId = NewMaster(
            presentation,
            FirstMasterId + 5,
            NewLayout(presentation, FirstMasterId + 6, "first"),
            NewLayout(presentation, FirstMasterId + 6, "second"));

        InvalidOperationException first = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Masters.AttachLast(sameAsMaster));
        InvalidOperationException second = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Masters.AttachLast(twoLayoutsOneId));

        StringAssert.Contains(first.Message, "SlideMaster");
        StringAssert.Contains(second.Message, "'first'");
        Assert.AreEqual(0, presentation.Masters.Count);
        Assert.AreEqual(0, presentation.PageIndex.Count);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(256u)]
    [DataRow(2147483647u)]
    [Requirement("FR-DOM-042")]
    public void MastersAndLayouts_IdOutOfMasterRange_Throws(uint id)
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation) { PageId = id };
        var layout = new SlideLayout(presentation) { PageId = id };
        var validMaster = new SlideMaster(presentation) { PageId = FirstMasterId };

        Assert.ThrowsExactly<ArgumentException>(() => presentation.Masters.AttachLast(master));
        Assert.ThrowsExactly<ArgumentException>(() => validMaster.Layouts.AttachLast(layout));

        Assert.AreEqual(0, presentation.Masters.Count);
        Assert.AreEqual(0, validMaster.Layouts.Count);
    }

    [TestMethod]
    public void Layouts_FromAnotherPresentation_Throws()
    {
        (Presentation presentation, SlideMaster[] masters, _, _) = NewDeck();
        SlideLayout foreign = NewLayout(new Presentation(), FirstMasterId + 50);

        Assert.ThrowsExactly<InvalidOperationException>(() => masters[0].Layouts.AttachLast(foreign));

        Assert.IsNull(presentation.FindById(FirstMasterId + 50));
    }

    [TestMethod]
    public void Masters_FromAnotherPresentation_Throws()
    {
        var presentation = new Presentation();
        SlideMaster foreign = NewMaster(new Presentation(), FirstMasterId);

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Masters.AttachLast(foreign));

        Assert.AreEqual(0, presentation.Masters.Count);
    }

    [TestMethod]
    public void Master_LayoutChanges_DoNotShiftThePreservedAnchorsOfTheMaster()
    {
        var presentation = new Presentation();
        SlideMaster master = NewMaster(presentation, FirstMasterId);

        Assert.AreEqual(-1, master.PreservedChildBase(master.Layouts));
    }

    // ---- FindById ----

    [TestMethod]
    public void FindById_EveryPageKindWithAnId_ReturnsThePage()
    {
        (Presentation presentation, SlideMaster[] masters, SlideLayout[] layouts, Slide[] slides) = NewDeck();

        SlideBase[] pages = [.. slides, .. masters, .. layouts];
        foreach (SlideBase page in pages)
        {
            Assert.AreSame(page, presentation.FindById(page.PageId), page.DiagnosticName);
        }

        Assert.AreEqual(PageKind.Slide, presentation.FindById(256)!.Kind);
        Assert.AreEqual(PageKind.Master, presentation.FindById(FirstMasterId)!.Kind);
        Assert.AreEqual(PageKind.Layout, presentation.FindById(FirstMasterId + 1)!.Kind);
    }

    [TestMethod]
    [DataRow(0u)]
    [DataRow(1u)]
    [DataRow(258u)]
    [DataRow(2147483647u)]
    [DataRow(uint.MaxValue)]
    public void FindById_UnknownId_ReturnsNull(uint id)
    {
        (Presentation presentation, _, _, _) = NewDeck();

        Assert.IsNull(presentation.FindById(id));
    }

    [TestMethod]
    public void FindById_EmptyPresentation_ReturnsNull()
    {
        using var presentation = Presentation.Create();

        Assert.IsNull(presentation.FindById(256));
        Assert.IsNull(presentation.Slides.FindById(256));
    }

    [TestMethod]
    public void FindById_PagesAttachedOutsideTheCollections_AreNotIndexed()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        Slide slide = NewSlide(presentation, 256);

        pages.Add(slide);

        Assert.IsNull(presentation.FindById(256));
    }

    [TestMethod]
    public void FindById_AfterManyAttachesAndRemovals_MatchesTheCollections()
    {
        var presentation = new Presentation();
        var slides = new List<Slide>();
        for (uint id = 256; id < 356; id++)
        {
            Slide slide = NewSlide(presentation, id);
            presentation.Slides.AttachLast(slide);
            slides.Add(slide);
        }

        for (int i = slides.Count - 1; i >= 0; i -= 3)
        {
            presentation.Slides.DetachItem(slides[i]);
        }

        foreach (Slide slide in slides)
        {
            Slide? expected = presentation.Slides.Contains(slide) ? slide : null;
            Assert.AreSame(expected, presentation.FindById(slide.Id), slide.DiagnosticName);
        }

        Assert.AreEqual(presentation.Slides.Count, presentation.PageIndex.Count);
    }

    // ---- Page IDs ----

    [TestMethod]
    public void PageId_ChangeWhileAttached_Throws()
    {
        (_, _, SlideLayout[] layouts, Slide[] slides) = NewDeck();

        Assert.ThrowsExactly<InvalidOperationException>(() => slides[0].PageId = 999);
        Assert.ThrowsExactly<InvalidOperationException>(() => layouts[0].PageId = FirstMasterId + 99);
        Assert.AreEqual(256u, slides[0].Id);
    }

    [TestMethod]
    public void PageId_ChangeAfterRemoval_IsAllowed()
    {
        (Presentation presentation, _, _, Slide[] slides) = NewDeck();
        presentation.Slides.DetachItem(slides[0]);

        slides[0].PageId = 999;
        presentation.Slides.AttachLast(slides[0]);

        Assert.AreSame(slides[0], presentation.FindById(999));
        Assert.IsNull(presentation.FindById(256));
    }

    [TestMethod]
    public void PageId_OnPagesWithoutFileId_Throws()
    {
        var presentation = new Presentation();

        Assert.ThrowsExactly<InvalidOperationException>(() => new NotesSlide(presentation).PageId = 256);
        Assert.ThrowsExactly<InvalidOperationException>(() => new NotesMaster(presentation).PageId = 256);
        Assert.ThrowsExactly<InvalidOperationException>(() => new HandoutMaster(presentation).PageId = 256);
    }

    [TestMethod]
    public void Id_HasNoPublicSetter()
    {
        foreach (Type type in new[] { typeof(Slide), typeof(SlideLayout), typeof(SlideMaster) })
        {
            Assert.IsNull(type.GetProperty("Id")!.GetSetMethod(nonPublic: false), type.Name);
        }
    }

    // ---- Notes and handout master slots ----

    [TestMethod]
    public void NotesMaster_Set_OwnedByPresentationAndVersionedOnce()
    {
        var presentation = new Presentation();
        var notesMaster = new NotesMaster(presentation);
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;

        Assert.IsTrue(presentation.SetNotesMaster(notesMaster));

        Assert.AreSame(notesMaster, presentation.NotesMaster);
        Assert.AreSame(presentation, notesMaster.Presentation);
        Assert.IsNull(notesMaster.Parent);
        Assert.AreEqual(1L, presentation.Version);
        Assert.AreEqual(ChangeKind.Insert, changes.Single().Kind);
        Assert.AreSame(notesMaster, changes[0].Node);
    }

    [TestMethod]
    public void NotesMaster_SetSameValue_ChangesNothing()
    {
        var presentation = new Presentation();
        var notesMaster = new NotesMaster(presentation);
        presentation.SetNotesMaster(notesMaster);

        Assert.IsFalse(presentation.SetNotesMaster(notesMaster));
        Assert.IsFalse(new Presentation().SetNotesMaster(null));

        Assert.AreEqual(1L, presentation.Version);
    }

    [TestMethod]
    public void NotesMaster_ReplaceAndClear_DetachTheOldOne()
    {
        var presentation = new Presentation();
        var first = new NotesMaster(presentation);
        var second = new NotesMaster(presentation);
        var changes = new List<PresentationChange>();
        presentation.SetNotesMaster(first);
        presentation.VersionStamp.Changed += changes.Add;

        presentation.SetNotesMaster(second);

        Assert.AreSame(second, presentation.NotesMaster);
        Assert.IsNull(first.Presentation);
        Assert.AreEqual(ChangeKind.Replace, changes[0].Kind);
        Assert.AreSame(first, changes[0].Previous);

        presentation.SetNotesMaster(null);

        Assert.IsNull(presentation.NotesMaster);
        Assert.IsNull(second.Presentation);
        Assert.AreEqual(ChangeKind.Remove, changes[1].Kind);
        Assert.AreEqual(3L, presentation.Version);
    }

    [TestMethod]
    public void NotesMaster_FromAnotherPresentationOrAttached_ThrowsAndKeepsTheSlot()
    {
        var presentation = new Presentation();
        var current = new NotesMaster(presentation);
        presentation.SetNotesMaster(current);
        var foreign = new NotesMaster(new Presentation());
        var attachedElsewhere = new NotesMaster(presentation);
        new TestPageCollection<SlideBase>(presentation).Add(attachedElsewhere);
        long before = presentation.Version;

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.SetNotesMaster(foreign));
        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.SetNotesMaster(attachedElsewhere));

        Assert.AreSame(current, presentation.NotesMaster);
        Assert.AreSame(presentation, current.Presentation);
        Assert.IsNull(foreign.Presentation);
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void HandoutMaster_SetReplaceAndClear()
    {
        var presentation = new Presentation();
        var first = new HandoutMaster(presentation);
        var second = new HandoutMaster(presentation);

        presentation.SetHandoutMaster(first);
        presentation.SetHandoutMaster(second);

        Assert.AreSame(second, presentation.HandoutMaster);
        Assert.IsNull(first.Presentation);
        Assert.AreSame(presentation, second.Presentation);

        presentation.SetHandoutMaster(null);

        Assert.IsNull(presentation.HandoutMaster);
        Assert.AreEqual(3L, presentation.Version);
        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.SetHandoutMaster(new HandoutMaster(new Presentation())));
    }

    [TestMethod]
    public void NotesAndHandoutMasters_AreNotFoundById()
    {
        var presentation = new Presentation();
        presentation.SetNotesMaster(new NotesMaster(presentation));
        presentation.SetHandoutMaster(new HandoutMaster(presentation));

        Assert.AreEqual(0, presentation.PageIndex.Count);
        Assert.IsNull(presentation.FindById(0));
    }
}
