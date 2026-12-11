// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of the page kinds and their common base (T07.01.01, FR-DOM-005, IR-DOM-001, spec 07 section 3.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-005")]
[Requirement("IR-DOM-001")]
public sealed class PageKindTests
{
    private static readonly Type[] s_pageTypes =
    [
        typeof(Slide),
        typeof(SlideLayout),
        typeof(SlideMaster),
        typeof(NotesSlide),
        typeof(NotesMaster),
        typeof(HandoutMaster),
    ];

    // ---- Fixtures ----

    /// <summary>One page of every kind, created for <paramref name="presentation"/>, with the kind each must report.</summary>
    private static (SlideBase Page, PageKind Kind)[] NewPagesOfEveryKind(Presentation presentation)
    {
        return
        [
            (new Slide(presentation), PageKind.Slide),
            (new SlideLayout(presentation), PageKind.Layout),
            (new SlideMaster(presentation), PageKind.Master),
            (new NotesSlide(presentation), PageKind.NotesSlide),
            (new NotesMaster(presentation), PageKind.NotesMaster),
            (new HandoutMaster(presentation), PageKind.HandoutMaster),
        ];
    }

    private static (Presentation Presentation, TestPageCollection<SlideBase> Pages, Slide Slide) NewAttachedSlide()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        var slide = new Slide(presentation);
        pages.Add(slide);
        return (presentation, pages, slide);
    }

    // ---- Kinds and type shape ----

    [TestMethod]
    public void Kind_EveryPageType_ReportsItsOwnKind()
    {
        var presentation = new Presentation();

        foreach ((SlideBase page, PageKind kind) in NewPagesOfEveryKind(presentation))
        {
            Assert.AreEqual(kind, page.Kind, page.GetType().Name);
        }
    }

    [TestMethod]
    public void PageKind_HasTheSixKindsWithStableValues()
    {
        PageKind[] expected =
        [
            PageKind.Slide, PageKind.Layout, PageKind.Master, PageKind.NotesSlide, PageKind.NotesMaster, PageKind.HandoutMaster,
        ];

        CollectionAssert.AreEqual(expected, Enum.GetValues<PageKind>());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(i, (int)expected[i]);
        }
    }

    [TestMethod]
    public void SlideBase_IsAnAbstractModelNode()
    {
        Assert.IsTrue(typeof(SlideBase).IsAbstract);
        Assert.AreEqual(typeof(ModelNode), typeof(SlideBase).BaseType);
    }

    [TestMethod]
    public void PageTypes_AreSealedDirectSubclassesWithoutInterfaces()
    {
        foreach (Type type in s_pageTypes)
        {
            Assert.IsTrue(type.IsPublic, type.Name);
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.AreEqual(typeof(SlideBase), type.BaseType, type.Name);
            Assert.AreEqual(0, type.GetInterfaces().Length, type.Name + " implements an interface (ADR-0001).");
            Assert.AreEqual(
                0,
                type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length,
                type.Name + " has a public constructor; pages are created by the presentation.");
        }
    }

    [TestMethod]
    public void PageTypes_AreTheOnlySubclassesOfSlideBase()
    {
        Type[] subclasses = [.. typeof(SlideBase).Assembly.GetTypes().Where(static t => t.IsSubclassOf(typeof(SlideBase)))];

        CollectionAssert.AreEquivalent(s_pageTypes, subclasses);
    }

    // ---- Ownership ----

    [TestMethod]
    public void NewPage_NotAttached_HasNoOwner()
    {
        var presentation = new Presentation();

        foreach ((SlideBase page, _) in NewPagesOfEveryKind(presentation))
        {
            Assert.IsNull(page.Parent, page.GetType().Name);
            Assert.IsNull(page.Presentation, page.GetType().Name);
            Assert.AreSame(presentation, page.HomePresentation, page.GetType().Name);
        }
    }

    [TestMethod]
    public void Attach_ToPresentation_OwnedByPresentationWithoutParent()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);

        foreach ((SlideBase page, _) in NewPagesOfEveryKind(presentation))
        {
            pages.Add(page);

            Assert.IsNull(page.Parent, page.GetType().Name);
            Assert.AreSame(presentation, page.Presentation, page.GetType().Name);
            Assert.AreSame(presentation, page.Owner, page.GetType().Name);
        }

        Assert.AreEqual(6, pages.Count);
    }

    [TestMethod]
    public void Remove_FromPresentation_DetachesButKeepsHome()
    {
        (Presentation presentation, TestPageCollection<SlideBase> pages, Slide slide) = NewAttachedSlide();

        Assert.IsTrue(pages.Remove(slide));

        Assert.IsNull(slide.Presentation);
        Assert.AreSame(presentation, slide.HomePresentation);
    }

    [TestMethod]
    public void Attach_ToSecondPresentationWhileAttached_Throws()
    {
        (Presentation first, _, Slide slide) = NewAttachedSlide();
        var second = new Presentation();
        var otherPages = new TestPageCollection<SlideBase>(second);

        Assert.ThrowsExactly<InvalidOperationException>(() => otherPages.Add(slide));

        Assert.AreSame(first, slide.Presentation);
        Assert.AreEqual(0, otherPages.Count);
        Assert.AreEqual(0L, second.Version);
    }

    [TestMethod]
    public void Attach_ToSecondPresentationAfterRemoval_ThrowsNamingImporter()
    {
        (_, TestPageCollection<SlideBase> pages, Slide slide) = NewAttachedSlide();
        slide.Name = "Intro";
        pages.Remove(slide);
        var second = new Presentation();
        var otherPages = new TestPageCollection<SlideBase>(second);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => otherPages.Add(slide));

        StringAssert.Contains(error.Message, "Slide 'Intro'");
        StringAssert.Contains(error.Message, "Importer");
        Assert.IsNull(slide.Presentation);
        Assert.AreEqual(0, otherPages.Count);
        Assert.AreEqual(0L, second.Version);
    }

    [TestMethod]
    public void Attach_AfterRemovalToSamePresentation_Succeeds()
    {
        (Presentation presentation, TestPageCollection<SlideBase> pages, Slide slide) = NewAttachedSlide();
        pages.Remove(slide);

        pages.Add(slide);

        Assert.AreSame(presentation, slide.Presentation);
    }

    [TestMethod]
    public void ThrowIfFromAnotherPresentation_NullTarget_Throws()
    {
        var slide = new Slide(new Presentation());

        Assert.ThrowsExactly<ArgumentNullException>(() => slide.ThrowIfFromAnotherPresentation(null!));
    }

    [TestMethod]
    public void Constructor_NullPresentation_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new Slide(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SlideLayout(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SlideMaster(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new NotesSlide(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new NotesMaster(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HandoutMaster(null!));
    }

    // ---- Name ----

    [TestMethod]
    public void Name_New_IsNull()
    {
        var presentation = new Presentation();

        foreach ((SlideBase page, _) in NewPagesOfEveryKind(presentation))
        {
            Assert.IsNull(page.Name, page.GetType().Name);
        }
    }

    [TestMethod]
    public void Name_Set_IncrementsVersionOnceForEveryKind()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);

        foreach ((SlideBase page, _) in NewPagesOfEveryKind(presentation))
        {
            pages.Add(page);
            long before = presentation.Version;

            page.Name = "Renamed";

            Assert.AreEqual("Renamed", page.Name, page.GetType().Name);
            Assert.AreEqual(before + 1, presentation.Version, page.GetType().Name);
        }
    }

    [TestMethod]
    public void Name_SetToCurrentValue_DoesNotIncrementVersion()
    {
        (Presentation presentation, _, Slide slide) = NewAttachedSlide();
        slide.Name = "Intro";
        long before = presentation.Version;

        slide.Name = "Intro";

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Name_ComparesOrdinally()
    {
        (Presentation presentation, _, Slide slide) = NewAttachedSlide();
        slide.Name = "intro";
        long before = presentation.Version;

        slide.Name = "Intro";

        Assert.AreEqual("Intro", slide.Name);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Name_EmptyAndNull_AreDistinctValues()
    {
        (Presentation presentation, _, Slide slide) = NewAttachedSlide();
        long before = presentation.Version;

        slide.Name = string.Empty;
        Assert.AreEqual(string.Empty, slide.Name);
        slide.Name = null;

        Assert.IsNull(slide.Name);
        Assert.AreEqual(before + 2, presentation.Version);
    }

    [TestMethod]
    public void Name_SetWhileDetached_IsKeptWithoutVersion()
    {
        var presentation = new Presentation();
        var slide = new Slide(presentation);

        slide.Name = "Draft";

        Assert.AreEqual("Draft", slide.Name);
        Assert.AreEqual(0L, presentation.Version);
    }

    [TestMethod]
    public void Name_Changes_AreReportedToObserversAsPropertyChangesOfThePage()
    {
        (Presentation presentation, _, Slide slide) = NewAttachedSlide();
        var changes = new List<PresentationChange>();
        presentation.VersionStamp.Changed += changes.Add;

        slide.Name = "Intro";

        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(ChangeKind.Property, changes[0].Kind);
        Assert.AreSame(slide, changes[0].Node);
    }

    // ---- Creation ID ----

    [TestMethod]
    public void CreationId_New_IsNull()
    {
        var presentation = new Presentation();

        foreach ((SlideBase page, _) in NewPagesOfEveryKind(presentation))
        {
            Assert.IsNull(page.CreationId, page.GetType().Name);
        }
    }

    [TestMethod]
    public void CreationId_Set_IncrementsVersionOnce()
    {
        (Presentation presentation, _, Slide slide) = NewAttachedSlide();
        long before = presentation.Version;

        slide.CreationId = 1234567u;

        Assert.AreEqual(1234567u, slide.CreationId);
        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void CreationId_SetToCurrentValue_DoesNotIncrementVersion()
    {
        (Presentation presentation, _, Slide slide) = NewAttachedSlide();
        slide.CreationId = 42u;
        long before = presentation.Version;

        slide.CreationId = 42u;

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void CreationId_HasNoPublicSetter()
    {
        PropertyInfo property = typeof(SlideBase).GetProperty(nameof(SlideBase.CreationId))!;

        Assert.IsNull(property.GetSetMethod(nonPublic: false));
    }
}
