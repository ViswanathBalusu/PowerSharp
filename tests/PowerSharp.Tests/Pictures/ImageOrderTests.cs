// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of the order of <see cref="Presentation.Images"/> and of the usages after every kind of edit (T14.10.01, FR-IMG-040, FR-IMG-047). An image is identified by its pixel
/// width, which the tests choose, so that the expected orders are written by hand from the document and do not depend on the digests the collection computes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-040")]
[Requirement("FR-IMG-047")]
[Requirement("SR-IMG-043")]
public sealed class ImageOrderTests
{
    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // ---- Fixtures ----

    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[8 + 25 + 12];
        s_pngSignature.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), width);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static PresentationImage Image(Presentation presentation, int width)
    {
        return presentation.Images.Add(Png(width));
    }

    private static PictureFill FillOf(PresentationImage image)
    {
        return new PictureFill(new Blip(image.Reference));
    }

    private static PictureFrame AddFrame(SlideBase page, PresentationImage image)
    {
        var frame = new PictureFrame { Fill = FillOf(image) };
        page.Shapes.Shapes.Add(frame);
        return frame;
    }

    private static GroupShape NewGroup(PresentationImage fill)
    {
        var group = new GroupShape();
        group.Format.Fill = FillOf(fill);
        return group;
    }

    private static int[] Widths(Presentation presentation)
    {
        return [.. presentation.Images.Select(static image => (int)image.Info.PixelWidth)];
    }

    private static ModelNode[] Nodes(PresentationImage image)
    {
        return [.. image.Usages.Select(static usage => usage.Node)];
    }

    private static void AssertOrder(Presentation presentation, params int[] widths)
    {
        CollectionAssert.AreEqual(widths, Widths(presentation));
        Assert.HasCount(widths.Length, presentation.Images);
    }

    // ---- Slides ----

    [TestMethod]
    public void Slides_ThatAreMovedDetachedAndAttached_ChangeTheOrderAndTheUsageLists()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage a = Image(presentation, 1);
        PresentationImage b = Image(presentation, 2);
        PresentationImage c = Image(presentation, 3);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        Slide third = AddSlide(presentation);
        PictureFrame onFirst = AddFrame(first, a);
        PictureFrame onSecond = AddFrame(second, b);
        PictureFrame cOnThird = AddFrame(third, c);
        PictureFrame aOnThird = AddFrame(third, a);

        AssertOrder(presentation, 1, 2, 3);
        CollectionAssert.AreEqual(new ModelNode[] { onFirst, aOnThird }, Nodes(a));

        // The third slide comes first: its frames come first, and the frame of the first slide is the second use of a.
        Assert.IsTrue(presentation.Slides.MoveItem(2, 0));
        AssertOrder(presentation, 3, 1, 2);
        CollectionAssert.AreEqual(new ModelNode[] { aOnThird, onFirst }, Nodes(a));
        CollectionAssert.AreEqual(new ModelNode[] { onSecond }, Nodes(b));

        Assert.IsTrue(presentation.Slides.MoveItem(0, 2));
        AssertOrder(presentation, 1, 2, 3);
        CollectionAssert.AreEqual(new ModelNode[] { onFirst, aOnThird }, Nodes(a));

        // A slide that leaves the deck takes its uses along: the image of its only frame is used by nothing, the others keep their order.
        Assert.AreSame(first, presentation.Slides.DetachAt(0));
        AssertOrder(presentation, 2, 3, 1);
        CollectionAssert.AreEqual(new ModelNode[] { aOnThird }, Nodes(a));

        presentation.Slides.AttachAt(1, first);
        AssertOrder(presentation, 2, 1, 3);
        CollectionAssert.AreEqual(new ModelNode[] { onFirst, aOnThird }, Nodes(a));
        CollectionAssert.AreEqual(new ModelNode[] { cOnThird }, Nodes(c));
    }

    // ---- Shapes ----

    [TestMethod]
    public void Shapes_ThatAreInsertedMovedAndDeleted_KeepTheUsagesInDrawingOrder_AtAnyDepth()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage[] images = [.. Enumerable.Range(1, 8).Select(width => Image(presentation, width))];
        PresentationImage a = images[0];
        Slide slide = AddSlide(presentation);
        Slide other = AddSlide(presentation);

        PictureFrame top = AddFrame(slide, a);
        GroupShape outer = NewGroup(images[1]);
        slide.Shapes.Shapes.Add(outer);
        outer.Shapes.Add(new PictureFrame { Fill = FillOf(images[2]) });
        GroupShape inner = NewGroup(images[3]);
        outer.Shapes.Add(inner);
        var nested = new PictureFrame { Fill = FillOf(a) };
        inner.Shapes.Add(nested);
        inner.Shapes.Add(new PictureFrame { Fill = FillOf(images[4]) });
        outer.Shapes.Add(new PictureFrame { Fill = FillOf(images[5]) });
        PictureFrame last = AddFrame(slide, images[6]);
        PictureFrame onOther = AddFrame(other, images[7]);

        // Depth first: a group before its content, each level in its own drawing order.
        AssertOrder(presentation, 1, 2, 3, 4, 5, 6, 7, 8);
        CollectionAssert.AreEqual(new ModelNode[] { top, nested }, Nodes(a));

        slide.Shapes.Shapes.Move(2, 0);
        AssertOrder(presentation, 7, 1, 2, 3, 4, 5, 6, 8);

        // The inner group leaves: its images are used by nothing and come after the used ones, in the order they were added.
        Assert.IsTrue(outer.Shapes.Remove(inner));
        AssertOrder(presentation, 7, 1, 2, 3, 6, 8, 4, 5);
        CollectionAssert.AreEqual(new ModelNode[] { top }, Nodes(a));
        Assert.IsEmpty(images[3].Usages);

        outer.Shapes.Insert(1, inner);
        AssertOrder(presentation, 7, 1, 2, 3, 4, 5, 6, 8);
        CollectionAssert.AreEqual(new ModelNode[] { top, nested }, Nodes(a));

        // A shape that moves to another slide is the same node, found at its new place.
        Assert.IsTrue(slide.Shapes.Shapes.Remove(top));
        other.Shapes.Shapes.Add(top);
        AssertOrder(presentation, 7, 2, 3, 4, 1, 5, 6, 8);
        CollectionAssert.AreEqual(new ModelNode[] { nested, top }, Nodes(a));

        // The whole outer group goes: everything that only it holds is unused now.
        Assert.IsTrue(slide.Shapes.Shapes.Remove(outer));
        AssertOrder(presentation, 7, 8, 1, 2, 3, 4, 5, 6);
        CollectionAssert.AreEqual(new ModelNode[] { top }, Nodes(a));
        CollectionAssert.AreEqual(new ModelNode[] { last }, Nodes(images[6]));
        CollectionAssert.AreEqual(new ModelNode[] { onOther }, Nodes(images[7]));
    }

    // ---- The order of the document ----

    [TestMethod]
    public void Order_IsTheDocumentOrder_WhateverTheOrderOfBuildingIt()
    {
        // The same document: slide one uses 3, slide two uses 1, the layout uses 2, the master background uses 4.
        using Presentation forward = NewPresentation();
        foreach (int width in new[] { 1, 2, 3, 4 })
        {
            _ = Image(forward, width);
        }

        (SlideMaster forwardMaster, SlideLayout forwardLayout) = AddMasterAndLayout(forward);
        Slide one = AddSlide(forward);
        Slide two = AddSlide(forward);
        _ = AddFrame(one, forward.Images.Add(Png(3)));
        _ = AddFrame(two, forward.Images.Add(Png(1)));
        _ = AddFrame(forwardLayout, forward.Images.Add(Png(2)));
        forwardMaster.Background.Properties = new BackgroundProperties(FillOf(forward.Images.Add(Png(4))));

        // Built backwards: images added in the opposite order, the slides created in the opposite order and moved into place, the master and the layout last.
        using Presentation backward = NewPresentation();
        foreach (int width in new[] { 4, 3, 2, 1 })
        {
            _ = Image(backward, width);
        }

        Slide late = AddSlide(backward);
        Slide early = AddSlide(backward);
        _ = AddFrame(late, backward.Images.Add(Png(1)));
        _ = AddFrame(early, backward.Images.Add(Png(3)));
        Assert.IsTrue(backward.Slides.MoveItem(1, 0));
        (SlideMaster backwardMaster, SlideLayout backwardLayout) = AddMasterAndLayout(backward);
        _ = AddFrame(backwardLayout, backward.Images.Add(Png(2)));
        backwardMaster.Background.Properties = new BackgroundProperties(FillOf(backward.Images.Add(Png(4))));

        AssertOrder(forward, 3, 1, 2, 4);
        AssertOrder(backward, 3, 1, 2, 4);
    }

    [TestMethod]
    public void Order_ListsSlidesThenLayoutsThenMastersThenTheNotesMasterAndTheHandoutMaster_AndAnImageFirstUsedInABackgroundBelongsToIt()
    {
        using Presentation presentation = NewPresentation();

        // The images are added in the opposite order of the document.
        PresentationImage[] images = [.. Enumerable.Range(1, 12).Reverse().Select(width => Image(presentation, width))];
        PresentationImage ForWidth(int width)
        {
            return images.Single(image => image.Info.PixelWidth == width);
        }

        (SlideMaster firstMaster, SlideLayout firstLayout) = AddMasterAndLayout(presentation);
        (SlideMaster secondMaster, SlideLayout secondLayout) = AddMasterAndLayout(presentation);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);
        Slide one = AddSlide(presentation);
        Slide two = AddSlide(presentation);

        _ = AddFrame(handoutMaster, ForWidth(12));
        PictureFrame onNotes = AddFrame(notesMaster, ForWidth(11));
        secondMaster.Background.Properties = new BackgroundProperties(FillOf(ForWidth(10)));
        firstMaster.Background.Properties = new BackgroundProperties(FillOf(ForWidth(9)));
        _ = AddFrame(secondLayout, ForWidth(8));
        PictureFrame onLayout = AddFrame(firstLayout, ForWidth(7));
        PictureFrame onTwo = AddFrame(two, ForWidth(1));
        _ = AddFrame(one, ForWidth(6));

        // Image 1 is first used by the background of the first slide, before the shape that uses image 6 on the same slide.
        one.Background.Properties = new BackgroundProperties(FillOf(ForWidth(1)));

        // Slides (a background first, then the shapes), the layouts of the first master and then those of the second, the masters, the notes master, the handout master, and
        // then the images that nothing uses, in the order they were added (here the reverse of their widths).
        AssertOrder(presentation, 1, 6, 7, 8, 9, 10, 11, 12, 5, 4, 3, 2);
        CollectionAssert.AreEqual(new ModelNode[] { one, onTwo }, Nodes(ForWidth(1)));
        Assert.AreEqual(ImageUsageKind.Background, ForWidth(1).Usages[0].Kind);
        CollectionAssert.AreEqual(new ModelNode[] { onLayout }, Nodes(ForWidth(7)));
        CollectionAssert.AreEqual(new ModelNode[] { onNotes }, Nodes(ForWidth(11)));
    }

    // ---- Tables ----

    [TestMethod]
    public void TableBackgroundsAndCellFills_FollowTheTableWhenItMovesAndIsDeleted()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage background = Image(presentation, 1);
        PresentationImage cellFill = Image(presentation, 2);
        PresentationImage frameImage = Image(presentation, 3);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        var table = new Table([new Length(1000), new Length(1000)], [new Length(500)]);
        table.Background = FillOf(background);
        table[0, 1].Format.Fill = FillOf(cellFill);
        _ = AddFrame(first, frameImage);
        first.Shapes.Shapes.Add(table);

        AssertOrder(presentation, 3, 1, 2);
        CollectionAssert.AreEqual(new ModelNode[] { table }, Nodes(background));
        CollectionAssert.AreEqual(new ModelNode[] { table[0, 1] }, Nodes(cellFill));

        // The table moves to the second slide, and that slide gets the picture too.
        Assert.IsTrue(first.Shapes.Shapes.Remove(table));
        second.Shapes.Shapes.Add(table);
        _ = AddFrame(second, frameImage);
        AssertOrder(presentation, 3, 1, 2);

        Assert.IsTrue(presentation.Slides.MoveItem(1, 0));
        AssertOrder(presentation, 1, 2, 3);

        Assert.IsTrue(second.Shapes.Shapes.Remove(table));
        AssertOrder(presentation, 3, 1, 2);
        Assert.IsEmpty(background.Usages);
        Assert.IsEmpty(cellFill.Usages);
    }

    // ---- Undo, rollback, batches and the state of the collection ----

    [TestMethod]
    public void Rollback_BringsTheUsagesBack_AlsoWhenTheyWereReadInsideTheTransaction()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage a = Image(presentation, 1);
        PresentationImage b = Image(presentation, 2);
        Slide slide = AddSlide(presentation);
        PictureFrame frame = AddFrame(slide, a);
        PictureFrame spare = AddFrame(slide, b);
        AssertOrder(presentation, 1, 2);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            frame.Fill = FillOf(b);
            Assert.IsEmpty(a.Usages);
            CollectionAssert.AreEqual(new ModelNode[] { frame, spare }, Nodes(b));
            AssertOrder(presentation, 2, 1);

            Assert.IsTrue(slide.Shapes.Shapes.Remove(spare));
            CollectionAssert.AreEqual(new ModelNode[] { frame }, Nodes(b));

            transaction.Rollback();
        }

        CollectionAssert.AreEqual(new ModelNode[] { frame }, Nodes(a));
        CollectionAssert.AreEqual(new ModelNode[] { spare }, Nodes(b));
        AssertOrder(presentation, 1, 2);

        // A transaction that is rolled back without a read inside it leaves the cached answer of the version it began at, which is still right.
        long version = presentation.Version;
        int walks = presentation.Images.UsageTracker.WalkCount;
        using (var transaction = DeckTransaction.Begin(presentation))
        {
            frame.Fill = FillOf(b);
            transaction.Rollback();
        }

        CollectionAssert.AreEqual(new ModelNode[] { frame }, Nodes(a));
        Assert.IsGreaterThanOrEqualTo(version, presentation.Version);
        Assert.IsLessThanOrEqualTo(walks + 1, presentation.Images.UsageTracker.WalkCount);
    }

    [TestMethod]
    public void UsagesAreCurrentInsideAChangeBatch()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage a = Image(presentation, 1);
        Slide slide = AddSlide(presentation);
        Assert.IsEmpty(a.Usages);

        PresentationVersion stamp = presentation.VersionStamp;
        stamp.BeginBatch();
        try
        {
            PictureFrame first = AddFrame(slide, a);
            CollectionAssert.AreEqual(new ModelNode[] { first }, Nodes(a));
            PictureFrame second = AddFrame(slide, a);
            CollectionAssert.AreEqual(new ModelNode[] { first, second }, Nodes(a));
            Assert.IsTrue(slide.Shapes.Shapes.Remove(first));
            CollectionAssert.AreEqual(new ModelNode[] { second }, Nodes(a));
        }
        finally
        {
            stamp.EndBatch(presentation, changed: false);
        }

        Assert.HasCount(1, a.Usages);
        int walks = presentation.Images.UsageTracker.WalkCount;
        Assert.HasCount(1, a.Usages);
        Assert.AreEqual(1, presentation.Images.Count);
        Assert.AreEqual(walks, presentation.Images.UsageTracker.WalkCount, "After the batch an unchanged deck is read from the kept walk.");
    }

    [TestMethod]
    public void AHandleThatWasStale_IsLiveWhenItsBytesAreAdded_AndMembershipFollowsAddAndRemove()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        byte[] bytes = Png(9);
        PictureFrame frame = new() { Fill = new PictureFill(new Blip(new ImageReference(BlobId.Compute(bytes)))) };
        slide.Shapes.Shapes.Add(frame);
        Assert.IsEmpty(presentation.Images);

        PresentationImage image = presentation.Images.Add(bytes);
        Assert.AreEqual(1, presentation.Images.Count);
        CollectionAssert.AreEqual(new ModelNode[] { frame }, Nodes(image));

        PresentationImage unused = Image(presentation, 10);
        AssertOrder(presentation, 9, 10);
        Assert.IsFalse(presentation.Images.Remove(image));
        Assert.IsTrue(presentation.Images.Remove(unused));
        AssertOrder(presentation, 9);

        _ = Image(presentation, 11);
        _ = Image(presentation, 12);
        AssertOrder(presentation, 9, 11, 12);
        Assert.AreEqual(2, presentation.Images.RemoveUnused());
        AssertOrder(presentation, 9);

        // Bytes that reach the blob store without the collection (a reader stores them before it registers them) also make a stale handle live.
        byte[] stored = Png(13);
        slide.Shapes.Shapes.Add(new PictureFrame { Fill = new PictureFill(new Blip(new ImageReference(BlobId.Compute(stored)))) });
        AssertOrder(presentation, 9);
        _ = presentation.Blobs.Add(stored);
        AssertOrder(presentation, 9, 13);
    }

    [TestMethod]
    public void ReadingTheUsagesOfAnUnchangedDeck_WalksTheDocumentOnce_WhateverTheNumberOfImages()
    {
        const int Slides = 500;
        using Presentation presentation = NewPresentation();
        for (int i = 1; i <= Slides; i++)
        {
            _ = AddFrame(AddSlide(presentation), Image(presentation, i));
        }

        ImageUsageTracker tracker = presentation.Images.UsageTracker;
        int before = tracker.WalkCount;
        int usages = 0;
        var refs = new HashSet<string>(StringComparer.Ordinal);
        foreach (PresentationImage image in presentation.Images)
        {
            usages += image.Usages.Count;
            _ = refs.Add(image.Ref);
        }

        Assert.AreEqual(Slides, usages);
        Assert.HasCount(Slides, refs);
        Assert.AreEqual(1, tracker.WalkCount - before, "One walk serves the enumeration, every list of usages and every reference.");

        // A change makes the next read walk once more, and only once.
        _ = AddFrame(presentation.Slides[Slides - 1], presentation.Images[0]);
        Assert.HasCount(2, presentation.Images[0].Usages);
        Assert.HasCount(Slides, presentation.Images);
        Assert.AreEqual(2, tracker.WalkCount - before);
    }

    // ---- Preserved payloads ----

    [TestMethod]
    public void PreservedUses_CountWhereTheirNodeStands_AndFollowItWhenItMoves()
    {
        using Presentation presentation = NewPresentation();
        ImageCollection images = presentation.Images;
        PresentationImage x = Image(presentation, 1);
        PresentationImage preserved = Image(presentation, 2);
        PresentationImage q = Image(presentation, 3);
        PresentationImage m = Image(presentation, 4);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        PictureFrame owner = AddFrame(first, x);
        _ = AddFrame(first, q);
        _ = AddFrame(second, m);
        images.AddPreservedUsage(preserved.Reference, owner, "rId2");

        // The preserved use stands at its frame, after the frame's own picture and before the next shape; it is not appended to the end.
        AssertOrder(presentation, 1, 2, 3, 4);
        Assert.AreEqual(new ImageUsage(owner, ImageUsageKind.Preserved, ImageUsageRole.Image, "rId2"), Assert.ContainsSingle(preserved.Usages));

        // The frame moves behind the picture of the second slide.
        Assert.IsTrue(first.Shapes.Shapes.Remove(owner));
        second.Shapes.Shapes.Add(owner);
        AssertOrder(presentation, 3, 4, 1, 2);
        CollectionAssert.AreEqual(new ModelNode[] { owner }, Nodes(preserved));

        // A deleted node keeps nobody in use, and an undo that puts it back brings the use back without a call.
        Assert.IsTrue(second.Shapes.Shapes.Remove(owner));
        Assert.IsEmpty(preserved.Usages);
        second.Shapes.Shapes.Insert(0, owner);
        AssertOrder(presentation, 3, 1, 2, 4);
        Assert.AreEqual(new ImageUsage(owner, ImageUsageKind.Preserved, ImageUsageRole.Image, "rId2"), Assert.ContainsSingle(preserved.Usages));
    }

    [TestMethod]
    public void PreservedUses_OfAClone_KeepTheImageInUse_WhenTheOriginalIsDeleted()
    {
        using Presentation presentation = NewPresentation();
        ImageCollection images = presentation.Images;
        PresentationImage preserved = Image(presentation, 1);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        PictureFrame original = AddFrame(first, Image(presentation, 2));
        Assert.IsEmpty(preserved.Usages);
        images.AddPreservedUsage(preserved.Reference, original, "rId5");
        Assert.HasCount(1, preserved.Usages);

        var clone = new PictureFrame { Fill = original.Fill };
        second.Shapes.Shapes.Add(clone);
        Assert.HasCount(1, preserved.Usages, "The clone is a node of the deck, but the uses of preserved content are not copied by themselves.");
        Assert.AreEqual(1, images.CopyPreservedUsages(original, clone));
        Assert.AreEqual(0, images.CopyPreservedUsages(original, clone), "Copying again changes nothing.");
        Assert.AreEqual(0, images.CopyPreservedUsages(first.Shapes.Shapes[0], first.Shapes.Shapes[0]));
        Assert.AreEqual(0, images.CopyPreservedUsages(second, clone), "A node without preserved uses copies none.");

        CollectionAssert.AreEqual(new ModelNode[] { original, clone }, Nodes(preserved));
        Assert.AreEqual(new ImageUsage(clone, ImageUsageKind.Preserved, ImageUsageRole.Image, "rId5"), preserved.Usages[1]);

        Assert.IsTrue(first.Shapes.Shapes.Remove(original));
        Assert.IsFalse(images.Remove(preserved), "The clone still refers to the image.");
        Assert.AreEqual(new ImageUsage(clone, ImageUsageKind.Preserved, ImageUsageRole.Image, "rId5"), Assert.ContainsSingle(preserved.Usages));

        // A replacement retargets the clone's use as well.
        PresentationImage next = Image(presentation, 3);
        images.ReplaceEverywhere(preserved, next);
        Assert.IsEmpty(preserved.Usages);
        Assert.AreEqual("rId5", Assert.ContainsSingle(next.Usages).RelationshipId);
        Assert.AreEqual(next.Reference, images.GetPreservedImage(clone, "rId5", preserved.Reference));
    }

    [TestMethod]
    public void PreservedUses_OfNodesTheWalkDoesNotReach_FollowTheOthers_InTheOrderTheyWereRecorded()
    {
        using Presentation presentation = NewPresentation();
        ImageCollection images = presentation.Images;
        PresentationImage onTheme = Image(presentation, 1);
        PresentationImage onBackground = Image(presentation, 2);
        PresentationImage onSlide = Image(presentation, 3);
        PresentationImage model = Image(presentation, 4);
        (SlideMaster master, _) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);
        _ = AddFrame(slide, model);

        images.AddPreservedUsage(onTheme.Reference, master.Theme, "rId1");
        images.AddPreservedUsage(onSlide.Reference, slide, "rId2");
        images.AddPreservedUsage(onBackground.Reference, slide.Background, "rId3");

        // The slide itself and its background are reached: the page comes first, then its background, then its shapes. The theme is not part of a page, so it comes last.
        Assert.AreEqual(4, presentation.Images.Count);
        AssertOrder(presentation, 3, 2, 4, 1);
        Assert.AreSame(master.Theme, Assert.ContainsSingle(onTheme.Usages).Node);

        // A node that is outside the presentation counts for nothing.
        var detached = new AutoShape();
        images.AddPreservedUsage(onTheme.Reference, detached, "rId9");
        Assert.HasCount(1, onTheme.Usages);
        slide.Shapes.Shapes.Add(detached);
        Assert.HasCount(2, onTheme.Usages);
        AssertOrder(presentation, 3, 2, 4, 1);
    }
}
