// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>
/// Tests of the slide ID space and the master and layout ID space of a presentation (T07.01.03, FR-DOM-021, FR-DOM-042,
/// FR-DOM-020, INV-DOM-2, spec 07 section 8.1 PS0701 and PS0702).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-020")]
[Requirement("FR-DOM-021")]
[Requirement("FR-DOM-042")]
public sealed class PageIdSpaceTests
{
    private const uint MinSlideId = 256u;
    private const uint MaxSlideId = 2147483647u;
    private const uint MinMasterLayoutId = 2147483648u;

    private static readonly uint[] s_fileIds = [900u, 256u, 400u];
    private static readonly uint[] s_repairedIds = [302u, 303u, 304u];

    // ---- Fixtures ----

    private static Slide NewSlide(Presentation presentation, uint id = 0)
    {
        var slide = new Slide(presentation);
        if (id != 0)
        {
            slide.PageId = id;
        }

        return slide;
    }

    private static Slide AddNewSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // ---- Range bounds ----

    [TestMethod]
    public void Allocate_Slides_StartAt256AndIncrease()
    {
        var space = new PageIdSpace();

        Assert.AreEqual(MinSlideId, space.Allocate(PageKind.Slide));
        Assert.AreEqual(257u, space.Allocate(PageKind.Slide));
        Assert.AreEqual(258u, space.Allocate(PageKind.Slide));
        Assert.AreEqual(258u, space.HighestSlideId);
    }

    [TestMethod]
    public void Allocate_MastersAndLayouts_StartAt2147483648()
    {
        var space = new PageIdSpace();

        Assert.AreEqual(MinMasterLayoutId, space.Allocate(PageKind.Master));
        Assert.AreEqual(MinMasterLayoutId + 1, space.Allocate(PageKind.Layout));
    }

    [TestMethod]
    [DataRow(0u, false)]
    [DataRow(1u, false)]
    [DataRow(255u, false)]
    [DataRow(256u, true)]
    [DataRow(2147483647u, true)]
    [DataRow(2147483648u, false)]
    [DataRow(4294967295u, false)]
    public void TryReserve_Slide_AcceptsOnly256To2147483647(uint id, bool expected)
    {
        var space = new PageIdSpace();

        Assert.AreEqual(expected, space.TryReserve(PageKind.Slide, id));
        Assert.AreEqual(expected, space.IsUsed(PageKind.Slide, id));
    }

    [TestMethod]
    [DataRow(PageKind.Master, 0u, false)]
    [DataRow(PageKind.Master, 256u, false)]
    [DataRow(PageKind.Master, 2147483647u, false)]
    [DataRow(PageKind.Master, 2147483648u, true)]
    [DataRow(PageKind.Master, 4294967295u, true)]
    [DataRow(PageKind.Layout, 2147483647u, false)]
    [DataRow(PageKind.Layout, 2147483648u, true)]
    [DataRow(PageKind.Layout, 4294967295u, true)]
    public void TryReserve_MasterOrLayout_AcceptsOnly2147483648AndAbove(PageKind kind, uint id, bool expected)
    {
        var space = new PageIdSpace();

        Assert.AreEqual(expected, space.TryReserve(kind, id));
    }

    [TestMethod]
    public void Spaces_SlideAndMasterLayout_AreIndependent()
    {
        var space = new PageIdSpace();
        space.TryReserve(PageKind.Slide, 5000);

        Assert.AreEqual(MinMasterLayoutId, space.Allocate(PageKind.Master));
        Assert.AreEqual(5001u, space.Allocate(PageKind.Slide));
        Assert.IsFalse(space.IsUsed(PageKind.Master, 5000));
    }

    [TestMethod]
    [DataRow(PageKind.NotesSlide)]
    [DataRow(PageKind.NotesMaster)]
    [DataRow(PageKind.HandoutMaster)]
    [DataRow((PageKind)99)]
    public void Allocate_KindWithoutFileId_Throws(PageKind kind)
    {
        var space = new PageIdSpace();

        Assert.ThrowsExactly<ArgumentException>(() => space.Allocate(kind));
        Assert.ThrowsExactly<ArgumentException>(() => space.TryReserve(kind, 300));
        Assert.ThrowsExactly<ArgumentException>(() => space.IsUsed(kind, 300));
    }

    [TestMethod]
    public void Constructor_MaximumOutsideItsSpace_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PageIdSpace(255, uint.MaxValue));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PageIdSpace(MinMasterLayoutId, uint.MaxValue));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PageIdSpace(MaxSlideId, MaxSlideId));
    }

    // ---- Shared master and layout space ----

    [TestMethod]
    public void Allocate_MastersAndLayouts_ShareOneSequence()
    {
        var space = new PageIdSpace();

        uint master1 = space.Allocate(PageKind.Master);
        uint layout1 = space.Allocate(PageKind.Layout);
        uint layout2 = space.Allocate(PageKind.Layout);
        uint master2 = space.Allocate(PageKind.Master);

        CollectionAssert.AreEqual(
            new[] { MinMasterLayoutId, MinMasterLayoutId + 1, MinMasterLayoutId + 2, MinMasterLayoutId + 3 },
            new[] { master1, layout1, layout2, master2 });
    }

    [TestMethod]
    public void TryReserve_LayoutIdTakenByMaster_IsRefused()
    {
        var space = new PageIdSpace();
        Assert.IsTrue(space.TryReserve(PageKind.Master, MinMasterLayoutId + 7));

        Assert.IsFalse(space.TryReserve(PageKind.Layout, MinMasterLayoutId + 7));
        Assert.IsTrue(space.IsUsed(PageKind.Layout, MinMasterLayoutId + 7));
        Assert.AreEqual(MinMasterLayoutId + 8, space.Allocate(PageKind.Layout));
    }

    [TestMethod]
    public void AssignNewId_MasterWithLayouts_GivesDistinctIdsFromOneSpace()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        for (int i = 0; i < 3; i++)
        {
            var layout = new SlideLayout(presentation);
            presentation.PageIds.AssignNewId(layout);
            master.Layouts.AttachLast(layout);
        }

        presentation.Masters.AttachLast(master);

        Assert.AreEqual(MinMasterLayoutId, master.Id);
        CollectionAssert.AreEqual(
            new[] { MinMasterLayoutId + 1, MinMasterLayoutId + 2, MinMasterLayoutId + 3 },
            presentation.Layouts.Select(layout => layout.Id).ToArray());
        Assert.AreSame(master, presentation.FindById(MinMasterLayoutId));
        Assert.AreSame(presentation.Layouts[2], presentation.FindById(MinMasterLayoutId + 3));
    }

    // ---- The next-ID rule ----

    [TestMethod]
    public void Allocate_AfterReservedIds_IsLargestEverUsedPlusOne()
    {
        var space = new PageIdSpace();
        space.TryReserve(PageKind.Slide, 1000);
        space.TryReserve(PageKind.Slide, 300);

        Assert.AreEqual(1001u, space.Allocate(PageKind.Slide));
    }

    [TestMethod]
    public void AssignNewId_AfterLastSlideRemoved_DoesNotReuseItsId()
    {
        var presentation = new Presentation();
        AddNewSlide(presentation);
        AddNewSlide(presentation);
        Slide last = AddNewSlide(presentation);
        Assert.AreEqual(258u, last.Id);

        presentation.Slides.DetachItem(last);
        Slide next = AddNewSlide(presentation);

        Assert.AreEqual(259u, next.Id);
        Assert.AreEqual(258u, last.Id, "A removed slide keeps its ID.");
        Assert.IsNull(presentation.FindById(258u));
    }

    [TestMethod]
    public void AssignNewId_AfterAllSlidesRemoved_ContinuesAfterLargestEverUsed()
    {
        var presentation = new Presentation();
        for (int i = 0; i < 5; i++)
        {
            AddNewSlide(presentation);
        }

        presentation.Slides.DetachAll();

        Assert.AreEqual(261u, AddNewSlide(presentation).Id);
    }

    [TestMethod]
    public void Attach_PageWithIdFromFile_ReservesTheId()
    {
        var presentation = new Presentation();
        Slide slide = NewSlide(presentation, 4000);
        presentation.Slides.AttachLast(slide);

        Assert.IsTrue(presentation.PageIds.IsUsed(PageKind.Slide, 4000));
        presentation.Slides.DetachItem(slide);

        Assert.IsTrue(presentation.PageIds.IsUsed(PageKind.Slide, 4000), "Removing a page does not release its ID.");
        Assert.AreEqual(4001u, AddNewSlide(presentation).Id);
    }

    [TestMethod]
    public void Attach_MasterWithLayouts_ReservesEveryId()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation) { PageId = MinMasterLayoutId + 10 };
        master.Layouts.AttachLast(new SlideLayout(presentation) { PageId = MinMasterLayoutId + 20 });
        presentation.Masters.AttachLast(master);

        Assert.IsTrue(presentation.PageIds.IsUsed(PageKind.Master, MinMasterLayoutId + 10));
        Assert.IsTrue(presentation.PageIds.IsUsed(PageKind.Layout, MinMasterLayoutId + 20));
        Assert.AreEqual(MinMasterLayoutId + 21, presentation.PageIds.Allocate(PageKind.Master));
    }

    [TestMethod]
    public void Attach_RemovedSlideAgain_KeepsItsId()
    {
        var presentation = new Presentation();
        Slide slide = AddNewSlide(presentation);
        presentation.Slides.DetachItem(slide);

        presentation.Slides.AttachLast(slide);

        Assert.AreEqual(MinSlideId, slide.Id);
        Assert.AreSame(slide, presentation.FindById(MinSlideId));
    }

    [TestMethod]
    public void Allocate_SameOperations_GiveSameIds()
    {
        static uint[] Run()
        {
            var space = new PageIdSpace();
            space.TryReserve(PageKind.Slide, 700);
            space.TryReserve(PageKind.Layout, MinMasterLayoutId + 3);
            return [space.Allocate(PageKind.Slide), space.Allocate(PageKind.Master), space.Allocate(PageKind.Slide)];
        }

        CollectionAssert.AreEqual(Run(), Run());
    }

    // ---- The fallback at the maximum ----

    [TestMethod]
    public void Allocate_SlideMaximumUsed_TakesLowestNeverUsed()
    {
        var space = new PageIdSpace();
        space.TryReserve(PageKind.Slide, MinSlideId);
        space.TryReserve(PageKind.Slide, 258);
        space.TryReserve(PageKind.Slide, MaxSlideId);

        Assert.AreEqual(257u, space.Allocate(PageKind.Slide));
        Assert.AreEqual(259u, space.Allocate(PageKind.Slide));
        Assert.AreEqual(MaxSlideId, space.HighestSlideId);
    }

    [TestMethod]
    public void Allocate_MasterLayoutMaximumUsed_TakesLowestNeverUsed()
    {
        var space = new PageIdSpace();
        space.TryReserve(PageKind.Master, uint.MaxValue);

        Assert.AreEqual(MinMasterLayoutId, space.Allocate(PageKind.Layout));
        Assert.AreEqual(MinMasterLayoutId + 1, space.Allocate(PageKind.Master));
    }

    [TestMethod]
    public void AssignNewId_SlideMaximumUsedByRemovedSlide_NeverReusesIt()
    {
        var presentation = new Presentation();
        Slide top = NewSlide(presentation, MaxSlideId);
        presentation.Slides.AttachLast(top);
        presentation.Slides.DetachItem(top);

        Slide next = AddNewSlide(presentation);

        Assert.AreEqual(MinSlideId, next.Id);
    }

    // ---- Exhaustion ----

    [TestMethod]
    public void Allocate_SlideSpaceExhausted_ThrowsResourceLimitExceeded()
    {
        var space = new PageIdSpace(258, uint.MaxValue);
        space.Allocate(PageKind.Slide);
        space.TryReserve(PageKind.Slide, 258);
        Assert.AreEqual(257u, space.Allocate(PageKind.Slide));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => space.Allocate(PageKind.Slide));

        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        Assert.AreEqual(MinMasterLayoutId, space.Allocate(PageKind.Master), "The other space is not affected.");
    }

    [TestMethod]
    public void Allocate_MasterLayoutSpaceExhausted_ThrowsResourceLimitExceeded()
    {
        var space = new PageIdSpace(MaxSlideId, MinMasterLayoutId + 1);
        space.Allocate(PageKind.Master);
        space.Allocate(PageKind.Layout);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => space.Allocate(PageKind.Layout));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => space.Allocate(PageKind.Master));
    }

    [TestMethod]
    public void AssignNewId_SpaceExhausted_LeavesPageWithoutId()
    {
        var presentation = new Presentation();
        var space = new PageIdSpace(MinSlideId, uint.MaxValue);
        space.Allocate(PageKind.Slide);
        Slide slide = NewSlide(presentation);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => space.AssignNewId(slide));

        Assert.AreEqual(0u, slide.PageId);
    }

    // ---- AssignNewId ----

    [TestMethod]
    public void AssignNewId_AttachedPage_ThrowsAndAllocatesNothing()
    {
        var presentation = new Presentation();
        Slide slide = AddNewSlide(presentation);

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.PageIds.AssignNewId(slide));

        Assert.AreEqual(MinSlideId, slide.Id);
        Assert.AreEqual(MinSlideId, presentation.PageIds.HighestSlideId);
    }

    [TestMethod]
    public void AssignNewId_PageWithoutFileId_Throws()
    {
        var presentation = new Presentation();

        Assert.ThrowsExactly<ArgumentException>(() => presentation.PageIds.AssignNewId(new NotesSlide(presentation)));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.PageIds.AssignNewId(new NotesMaster(presentation)));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.PageIds.AssignNewId(new HandoutMaster(presentation)));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.PageIds.AssignNewId(null!));
    }

    // ---- IDs read from files ----

    [TestMethod]
    public void ReserveFileIds_ValidIds_KeepTheirValues()
    {
        var presentation = new Presentation();
        Slide[] slides = [NewSlide(presentation, 900), NewSlide(presentation, 256), NewSlide(presentation, 400)];

        IReadOnlyList<PageIdRepair> repairs = presentation.PageIds.ReserveFileIds(slides);

        Assert.IsEmpty(repairs);
        CollectionAssert.AreEqual(s_fileIds, slides.Select(slide => slide.Id).ToArray());
        Assert.AreEqual(901u, presentation.PageIds.Allocate(PageKind.Slide));
    }

    [TestMethod]
    public void ReserveFileIds_DuplicateAndOutOfRangeSlideIds_LaterOnesGetNewIds()
    {
        var presentation = new Presentation();
        Slide first = NewSlide(presentation, 300);
        Slide duplicate = NewSlide(presentation, 300);
        Slide tooLow = NewSlide(presentation, 100);
        Slide missing = NewSlide(presentation);
        Slide last = NewSlide(presentation, 301);

        IReadOnlyList<PageIdRepair> repairs = presentation.PageIds.ReserveFileIds([first, duplicate, tooLow, missing, last]);

        Assert.AreEqual(300u, first.Id);
        Assert.AreEqual(301u, last.Id, "A valid ID later in the list is kept; repairs never take it.");
        CollectionAssert.AreEqual(s_repairedIds, new[] { duplicate.Id, tooLow.Id, missing.Id });
        Assert.HasCount(3, repairs);
        Assert.AreSame(duplicate, repairs[0].Page);
        Assert.AreEqual(300u, repairs[0].FileId);
        Assert.AreEqual(100u, repairs[1].FileId);
        Assert.AreEqual(0u, repairs[2].FileId);

        foreach (Slide slide in new[] { first, duplicate, tooLow, missing, last })
        {
            presentation.Slides.AttachLast(slide);
        }

        Assert.AreEqual(5, presentation.Slides.Count);
    }

    [TestMethod]
    public void ReserveFileIds_MasterAndLayoutCollide_LayoutGetsNewIdInSharedSpace()
    {
        var presentation = new Presentation();
        var master = new SlideMaster(presentation) { PageId = MinMasterLayoutId };
        var clash = new SlideLayout(presentation) { PageId = MinMasterLayoutId };
        var belowRange = new SlideLayout(presentation) { PageId = 256 };
        var valid = new SlideLayout(presentation) { PageId = MinMasterLayoutId + 1 };

        IReadOnlyList<PageIdRepair> repairs = presentation.PageIds.ReserveFileIds([master, clash, belowRange, valid]);

        Assert.HasCount(2, repairs);
        Assert.AreEqual(MinMasterLayoutId, master.Id);
        Assert.AreEqual(MinMasterLayoutId + 1, valid.Id);
        Assert.AreEqual(MinMasterLayoutId + 2, clash.Id);
        Assert.AreEqual(MinMasterLayoutId + 3, belowRange.Id);
        Assert.IsFalse(presentation.PageIds.IsUsed(PageKind.Slide, 256), "The slide space is not touched.");
    }

    [TestMethod]
    public void ReserveFileIds_IdAlreadyUsedByAttachedPage_IsRepaired()
    {
        var presentation = new Presentation();
        AddNewSlide(presentation);
        Slide clash = NewSlide(presentation, MinSlideId);

        IReadOnlyList<PageIdRepair> repairs = presentation.PageIds.ReserveFileIds([clash]);

        Assert.HasCount(1, repairs);
        Assert.AreEqual(257u, clash.Id);
    }

    [TestMethod]
    public void ReserveFileIds_InvalidPages_ThrowBeforeReservingAnything()
    {
        var presentation = new Presentation();
        Slide attached = AddNewSlide(presentation);
        Slide detached = NewSlide(presentation, 500);

        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.PageIds.ReserveFileIds([detached, attached]));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.PageIds.ReserveFileIds([detached, new NotesSlide(presentation)]));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.PageIds.ReserveFileIds([detached, null!]));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.PageIds.ReserveFileIds(null!));

        Assert.IsFalse(presentation.PageIds.IsUsed(PageKind.Slide, 500));
    }
}
