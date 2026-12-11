// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using CustomDataNode = PowerSharp.CustomData;

namespace PowerSharp.Tests.CustomData;

/// <summary>
/// Tests of the customer data of the presentation and of every page kind: existence, ownership, the ordered references to custom XML
/// parts, shared references, and the release of references when a part is removed (T07.05.07, FR-DOM-203, FR-DOM-204, FR-DOM-206,
/// INV-DOM-8, SR-DOM-072).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-203")]
[Requirement("FR-DOM-204")]
[Requirement("FR-DOM-206")]
public sealed class CustomDataTests
{
    private static readonly Guid s_seed = new("2d9f6b31-84c0-4e57-a713-5b08c4e1d9a2");

    private static readonly PageKind[] s_allKinds =
        [PageKind.Slide, PageKind.Layout, PageKind.Master, PageKind.NotesSlide, PageKind.NotesMaster, PageKind.HandoutMaster];

    private const string PartA = "<a xmlns=\"urn:test:a\"/>";
    private const string PartB = "<b xmlns=\"urn:test:b\"/>";
    private const string PartC = "<c xmlns=\"urn:test:c\"/>";

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // One page of each of the six kinds, created for the presentation as its readers and collections create them.
    private static SlideBase[] AllPageKinds(Presentation presentation)
    {
        return
        [
            new Slide(presentation),
            new SlideLayout(presentation),
            new SlideMaster(presentation),
            new NotesSlide(presentation),
            new NotesMaster(presentation),
            new HandoutMaster(presentation),
        ];
    }

    private static string[] XmlOf(CustomDataNode data)
    {
        return [.. data.Parts.Select(static p => p.GetXml())];
    }

    private static void AssertXml(CustomDataNode data, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, XmlOf(data));
    }

    // ---- Existence and ownership ----

    [TestMethod]
    public void Presentation_HasCustomDataThatIsTheSameInstanceAndStartsEmpty()
    {
        Presentation presentation = NewPresentation();

        CustomDataNode data = presentation.CustomData;

        Assert.IsNotNull(data);
        Assert.AreSame(data, presentation.CustomData);
        Assert.IsEmpty(data.Parts);
        Assert.IsEmpty(data.Tags);
        Assert.IsTrue(data.IsEmpty);
        Assert.IsNull(data.Parent);
        Assert.AreSame(presentation, data.Presentation);
        Assert.AreSame(data, presentation.ExistingCustomData);
    }

    [TestMethod]
    public void Presentation_CustomData_IsNotCreatedUntilRead_AndCreatingItIsNotAMutation()
    {
        Presentation presentation = NewPresentation();
        long version = presentation.Version;

        Assert.IsNull(presentation.ExistingCustomData);
        CustomDataNode data = presentation.CustomData;

        Assert.AreEqual(version, presentation.Version);
        Assert.AreSame(data, presentation.ExistingCustomData);
    }

    [TestMethod]
    public void EveryPageKind_HasItsOwnCustomDataOwnedByThePageAndCreatedOnFirstUse()
    {
        Presentation presentation = NewPresentation();

        SlideBase[] pages = AllPageKinds(presentation);

        Assert.HasCount(6, pages);
        var seen = new HashSet<CustomDataNode>();
        foreach (SlideBase page in pages)
        {
            Assert.IsNull(page.ExistingCustomData, page.Kind.ToString());
            CustomDataNode data = page.CustomData;

            Assert.IsNotNull(data, page.Kind.ToString());
            Assert.AreSame(data, page.CustomData, page.Kind.ToString());
            Assert.AreSame(data, page.ExistingCustomData, page.Kind.ToString());
            Assert.AreSame(page, data.Parent, page.Kind.ToString());
            Assert.AreSame(data, data.Tags.Parent, page.Kind.ToString());
            Assert.IsTrue(seen.Add(data), page.Kind.ToString());
            Assert.AreNotSame(presentation.CustomData, data, page.Kind.ToString());
        }

        CollectionAssert.AreEquivalent(
            s_allKinds,
            pages.Select(static p => p.Kind).ToArray());
    }

    [TestMethod]
    public void PageCustomData_OfAnAttachedSlide_BelongsToThePresentationAndRecordsChanges()
    {
        Presentation presentation = NewPresentation();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        long version = presentation.Version;

        slide.CustomData.Tags["Review"] = "done";

        Assert.AreSame(presentation, slide.CustomData.Presentation);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void PageCustomData_OfADetachedPage_StillWorksAndDoesNotChangeThePresentation()
    {
        Presentation presentation = NewPresentation();
        var slide = new Slide(presentation);
        long version = presentation.Version;

        slide.CustomData.Tags["Review"] = "done";
        CustomXmlPart part = presentation.CustomXmlParts.Add(PartA);
        slide.CustomData.AddPart(part);

        Assert.AreEqual("done", slide.CustomData.Tags["review"]);
        Assert.AreSame(part, slide.CustomData.Parts[0]);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void TagsOfDifferentOwners_AreIndependent()
    {
        Presentation presentation = NewPresentation();
        var slide = new Slide(presentation);

        presentation.CustomData.Tags["Shared"] = "deck";
        slide.CustomData.Tags["Shared"] = "slide";
        slide.CustomData.Tags["OnlySlide"] = "1";

        Assert.AreEqual("deck", presentation.CustomData.Tags["Shared"]);
        Assert.AreEqual("slide", slide.CustomData.Tags["Shared"]);
        Assert.HasCount(1, presentation.CustomData.Tags);
        Assert.HasCount(2, slide.CustomData.Tags);
    }

    // ---- Part references ----

    [TestMethod]
    public void AddPart_KeepsTheOrderOfReferencesNotTheOrderOfThePartsInThePresentation()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add(PartA);
        CustomXmlPart b = presentation.CustomXmlParts.Add(PartB);
        CustomXmlPart c = presentation.CustomXmlParts.Add(PartC);
        CustomDataNode data = presentation.CustomData;

        data.AddPart(c);
        data.AddPart(a);

        Assert.HasCount(2, data.Parts);
        Assert.AreSame(c, data.Parts[0]);
        Assert.AreSame(a, data.Parts[1]);
        Assert.IsFalse(data.IsEmpty);
        Assert.AreEqual(1, a.ReferenceCount);
        Assert.AreEqual(0, b.ReferenceCount);
        Assert.HasCount(3, presentation.CustomXmlParts);
    }

    [TestMethod]
    public void AddPart_OfAPartTheListAlreadyReferencesChangesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add(PartA);
        presentation.CustomData.AddPart(a);
        long version = presentation.Version;

        presentation.CustomData.AddPart(a);

        Assert.HasCount(1, presentation.CustomData.Parts);
        Assert.AreEqual(1, a.ReferenceCount);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void AddPart_RecordsOneMutation_AndRemovePartRecordsOne()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add(PartA);
        long version = presentation.Version;

        presentation.CustomData.AddPart(a);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(presentation.CustomData.RemovePart(a));
        Assert.AreEqual(version + 2, presentation.Version);
        Assert.IsFalse(presentation.CustomData.RemovePart(a));
        Assert.AreEqual(version + 2, presentation.Version);
    }

    [TestMethod]
    public void AddPart_RejectsNullAPartThatWasRemovedAndAPartOfAnotherPresentation()
    {
        Presentation presentation = NewPresentation();
        Presentation other = NewPresentation();
        CustomXmlPart removed = presentation.CustomXmlParts.Add(PartA);
        removed.Remove();
        CustomXmlPart foreign = other.CustomXmlParts.Add(PartB);
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomData.AddPart(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomData.AddPart(removed));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomData.AddPart(foreign));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new Slide(presentation).CustomData.AddPart(foreign));

        Assert.IsEmpty(presentation.CustomData.Parts);
        Assert.AreEqual(0, foreign.ReferenceCount);
        Assert.AreEqual(0, removed.ReferenceCount);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void RemovePart_DropsOnlyThisReferenceAndTheSharedPartStaysForTheOthers()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart shared = presentation.CustomXmlParts.Add(PartA);
        var first = new Slide(presentation);
        var second = new Slide(presentation);
        presentation.CustomData.AddPart(shared);
        first.CustomData.AddPart(shared);
        second.CustomData.AddPart(shared);
        Assert.AreEqual(3, shared.ReferenceCount);

        Assert.IsTrue(first.CustomData.RemovePart(shared));

        Assert.AreEqual(2, shared.ReferenceCount);
        Assert.IsEmpty(first.CustomData.Parts);
        Assert.AreSame(shared, second.CustomData.Parts[0]);
        Assert.AreSame(shared, presentation.CustomData.Parts[0]);
        Assert.HasCount(1, presentation.CustomXmlParts);
        Assert.AreSame(shared, presentation.CustomXmlParts[0]);
    }

    [TestMethod]
    public void RemovePart_OfTheLastReference_LeavesThePartInThePresentation()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(PartA);
        presentation.CustomData.AddPart(part);

        Assert.IsTrue(presentation.CustomData.RemovePart(part));

        Assert.AreEqual(0, part.ReferenceCount);
        Assert.IsEmpty(presentation.CustomData.Parts);
        Assert.HasCount(1, presentation.CustomXmlParts);
        Assert.AreSame(presentation, part.Presentation);
    }

    [TestMethod]
    public void RemovePart_KeepsTheOrderOfTheOtherReferences()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add(PartA);
        CustomXmlPart b = presentation.CustomXmlParts.Add(PartB);
        CustomXmlPart c = presentation.CustomXmlParts.Add(PartC);
        presentation.CustomData.AddPart(a);
        presentation.CustomData.AddPart(b);
        presentation.CustomData.AddPart(c);

        _ = presentation.CustomData.RemovePart(b);
        presentation.CustomData.AddPart(b);

        AssertXml(presentation.CustomData, PartA, PartC, PartB);
    }

    [TestMethod]
    public void RemovePart_OfAPartTheListNeverReferencedReturnsFalseAndNullThrows()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(PartA);

        Assert.IsFalse(presentation.CustomData.RemovePart(part));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomData.RemovePart(null!));
        Assert.HasCount(1, presentation.CustomXmlParts);
    }

    // ---- Removing a part releases every reference ----

    [TestMethod]
    public void RemovingAPart_DropsItFromTheCustomDataOfThePresentationAndEveryPageKind()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart doomed = presentation.CustomXmlParts.Add(PartA);
        CustomXmlPart kept = presentation.CustomXmlParts.Add(PartB);
        SlideBase[] pages = AllPageKinds(presentation);
        presentation.CustomData.AddPart(doomed);
        presentation.CustomData.AddPart(kept);
        foreach (SlideBase page in pages)
        {
            page.CustomData.AddPart(kept);
            page.CustomData.AddPart(doomed);
        }

        Assert.AreEqual(7, doomed.ReferenceCount);

        doomed.Remove();

        Assert.AreEqual(0, doomed.ReferenceCount);
        Assert.HasCount(1, presentation.CustomXmlParts);
        AssertXml(presentation.CustomData, PartB);
        foreach (SlideBase page in pages)
        {
            AssertXml(page.CustomData, PartB);
        }

        Assert.AreEqual(7, kept.ReferenceCount);
    }

    [TestMethod]
    public void RemovingAPartThroughTheCollection_AndClearingTheCollection_ReleaseTheReferencesToo()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add(PartA);
        CustomXmlPart b = presentation.CustomXmlParts.Add(PartB);
        var slide = new Slide(presentation);
        slide.CustomData.AddPart(a);
        slide.CustomData.AddPart(b);
        presentation.CustomData.AddPart(b);

        Assert.IsTrue(presentation.CustomXmlParts.Remove(a));
        AssertXml(slide.CustomData, PartB);

        presentation.CustomXmlParts.Clear();

        Assert.IsEmpty(slide.CustomData.Parts);
        Assert.IsEmpty(presentation.CustomData.Parts);
        Assert.AreEqual(0, a.ReferenceCount);
        Assert.AreEqual(0, b.ReferenceCount);
    }

    [TestMethod]
    public void ARemovedPart_CannotBeReferencedAgainButANewPartCan()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(PartA);
        presentation.CustomData.AddPart(part);
        part.Remove();

        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomData.AddPart(part));
        CustomXmlPart replacement = presentation.CustomXmlParts.Add(PartA);
        presentation.CustomData.AddPart(replacement);

        Assert.AreSame(replacement, presentation.CustomData.Parts[0]);
        Assert.HasCount(1, presentation.CustomData.Parts);
    }

    // ---- Empty customer data ----

    [TestMethod]
    public void IsEmpty_IsTrueOnlyWithoutPartsAndWithoutTags()
    {
        Presentation presentation = NewPresentation();
        CustomDataNode data = presentation.CustomData;
        CustomXmlPart part = presentation.CustomXmlParts.Add(PartA);

        Assert.IsTrue(data.IsEmpty);
        data.Tags["t"] = "v";
        Assert.IsFalse(data.IsEmpty);
        data.Tags.Clear();
        Assert.IsTrue(data.IsEmpty);
        data.AddPart(part);
        Assert.IsFalse(data.IsEmpty);
        _ = data.RemovePart(part);
        Assert.IsTrue(data.IsEmpty);
    }

    [TestMethod]
    public void Parts_IsALiveViewThatShowsLaterChanges()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(PartA);
        IReadOnlyList<CustomXmlPart> view = presentation.CustomData.Parts;

        presentation.CustomData.AddPart(part);

        Assert.HasCount(1, view);
        Assert.AreSame(part, view[0]);
    }
}
