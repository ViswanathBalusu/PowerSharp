// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of the picture bullets as uses of images (T14.10.06, FR-IMG-047, FR-IMG-049, FR-TXT-063): the bullets of paragraphs, fields and list levels of shapes, of shapes in groups, of
/// placeholders of layouts and masters, and of the text styles that a master and the presentation hold. An image is identified by its pixel width, which the tests choose.
/// </summary>
/// <remarks>
/// The slots for the text styles of masters and of the presentation are not on the model yet (T07.10.01), so those owners are tested through the helper that the walk will call for them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-047")]
[Requirement("FR-IMG-048")]
[Requirement("FR-IMG-049")]
[Requirement("FR-TXT-063")]
public sealed class BulletImageUsageTests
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

    private static AutoShape AddBox(SlideBase page)
    {
        var box = new AutoShape();
        page.Shapes.Shapes.Add(box);
        return box;
    }

    private static Paragraph AddBulleted(TextBody body, PresentationImage image, object? kept = null)
    {
        Paragraph paragraph = body.AddParagraph("item");
        paragraph.Properties.Bullet = new Bullet.Picture(image.Reference) { FormatState = kept };
        return paragraph;
    }

    private static ImageReference BulletOf(ParagraphProperties properties)
    {
        return ((Bullet.Picture)properties.Bullet!).Image;
    }

    private static ImageUsage Use(ModelNode node)
    {
        return new ImageUsage(node, ImageUsageKind.PictureBullet, ImageUsageRole.Image);
    }

    // ---- Shapes ----

    [TestMethod]
    public void AShape_ListsEachBulletOfItsText_InTextOrder_AndReplacementKeepsWhatTheFileKept()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage old = Image(presentation, 1);
        PresentationImage next = Image(presentation, 2);
        PresentationImage bystander = Image(presentation, 3);
        AutoShape box = AddBox(slide);
        TextBody body = box.EnsureTextBody();
        object kept = new();
        body.ListStyle.GetOrCreateLevel(1).Bullet = new Bullet.Picture(old.Reference);
        _ = AddBulleted(body, old, kept);
        body.AddParagraph("no picture").Properties.Bullet = new Bullet.Character("-");
        _ = AddBulleted(body, bystander);
        TextField field = body.AddParagraph().AppendField(FieldType.SlideNumber);
        field.SetParagraphProperties(new ParagraphProperties { Bullet = new Bullet.Picture(old.Reference) });

        CollectionAssert.AreEqual(new[] { Use(box), Use(box), Use(box) }, old.Usages.ToArray());
        CollectionAssert.AreEqual(new[] { Use(box), Use(box) }, bystander.Usages.ToArray(), "A new paragraph starts with the properties of the one before it, so the field's paragraph has that bullet too.");
        Assert.AreEqual("1,3,2", string.Join(",", presentation.Images.Select(static image => (int)image.Info.PixelWidth)), "The used images come in the order of their first use, the added one last.");
    }

    [TestMethod]
    public void AShape_Replacement_IsOneChange_KeepsWhatTheFileKept_AndIsUndoneAsOneStep()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage old = Image(presentation, 1);
        PresentationImage next = Image(presentation, 2);
        PresentationImage bystander = Image(presentation, 3);
        AutoShape box = AddBox(slide);
        TextBody body = box.EnsureTextBody();
        object kept = new();
        body.ListStyle.GetOrCreateLevel(1).Bullet = new Bullet.Picture(old.Reference);
        Paragraph first = AddBulleted(body, old, kept);
        Paragraph other = AddBulleted(body, bystander);
        TextField field = body.AddParagraph().AppendField(FieldType.SlideNumber);
        field.SetParagraphProperties(new ParagraphProperties { Bullet = new Bullet.Picture(old.Reference) });
        box.Format.Fill = new PictureFill(new Blip(old.Reference));

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            presentation.Images.ReplaceEverywhere(old, next);

            Assert.IsTrue(transaction.IsReversible);
            Assert.AreEqual(next.Reference, BulletOf(body.ListStyle.GetLevel(1)!));
            Assert.AreEqual(next.Reference, BulletOf(first.Properties));
            Assert.AreEqual(next.Reference, BulletOf(field.ParagraphProperties!));
            var replaced = (Bullet.Picture)first.Properties.Bullet!;
            Assert.AreSame(kept, replaced.FormatState, "What the file kept inside the bullet stays.");
            Assert.AreEqual(bystander.Reference, BulletOf(other.Properties));
            Assert.IsEmpty(old.Usages);
            Assert.HasCount(4, next.Usages, "Three bullets and the fill of the shape.");
            transaction.Rollback();
        }

        Assert.AreEqual(old.Reference, BulletOf(body.ListStyle.GetLevel(1)!));
        Assert.AreEqual(old.Reference, BulletOf(first.Properties));
        Assert.AreEqual(old.Reference, BulletOf(field.ParagraphProperties!));
        Assert.HasCount(4, old.Usages);
        Assert.IsEmpty(next.Usages);

        long version = presentation.Version;
        presentation.Images.ReplaceEverywhere(old, next);
        Assert.AreEqual(version + 1, presentation.Version, "All the bullets, and the fill, are one change.");
    }

    [TestMethod]
    public void AShapeInAGroup_IsWalkedLikeAnyOther()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage old = Image(presentation, 1);
        PresentationImage next = Image(presentation, 2);
        var outer = new GroupShape();
        slide.Shapes.Shapes.Add(outer);
        var inner = new GroupShape();
        outer.Shapes.Add(inner);
        var box = new AutoShape();
        inner.Shapes.Add(box);
        _ = AddBulleted(box.EnsureTextBody(), old);

        CollectionAssert.AreEqual(new[] { Use(box) }, old.Usages.ToArray());
        Assert.IsFalse(presentation.Images.Remove(old));

        presentation.Images.ReplaceEverywhere(old, next);

        Assert.AreEqual(next.Reference, BulletOf(box.TextBody!.Paragraphs[^1].Properties));
        CollectionAssert.AreEqual(new[] { Use(box) }, next.Usages.ToArray());
    }

    // ---- Placeholders of layouts and masters ----

    [TestMethod]
    public void PlaceholdersOfLayoutsAndMasters_AreWalked_InTheOrderOfTheirPages()
    {
        using Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);
        PresentationImage onSlide = Image(presentation, 1);
        PresentationImage onLayout = Image(presentation, 2);
        PresentationImage onMaster = Image(presentation, 3);
        PresentationImage replacement = Image(presentation, 4);
        AutoShape masterBox = AddBox(master);
        AutoShape layoutBox = AddBox(layout);
        AutoShape slideBox = AddBox(slide);
        masterBox.EnsureTextBody().ListStyle.GetOrCreateLevel(0).Bullet = new Bullet.Picture(onMaster.Reference);
        _ = AddBulleted(layoutBox.EnsureTextBody(), onLayout);
        _ = AddBulleted(slideBox.EnsureTextBody(), onSlide);

        // The slides come first, then the layouts, then the masters (FR-IMG-040).
        CollectionAssert.AreEqual(new[] { onSlide, onLayout, onMaster, replacement }, presentation.Images.ToArray());
        CollectionAssert.AreEqual(new[] { Use(masterBox) }, onMaster.Usages.ToArray());
        Assert.IsFalse(presentation.Images.Remove(onMaster));

        presentation.Images.ReplaceEverywhere(onMaster, replacement);
        presentation.Images.ReplaceEverywhere(onLayout, replacement);

        Assert.AreEqual(replacement.Reference, BulletOf(masterBox.TextBody!.ListStyle.GetLevel(0)!));
        Assert.AreEqual(replacement.Reference, BulletOf(layoutBox.TextBody!.Paragraphs[^1].Properties));
        CollectionAssert.AreEqual(new[] { Use(layoutBox), Use(masterBox) }, replacement.Usages.ToArray());
    }

    // ---- Table cells ----

    [TestMethod]
    public void TableCells_ContinuationCellsIncluded_AreWalkedReplacedAndKeptInUse()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage old = Image(presentation, 1);
        PresentationImage next = Image(presentation, 2);
        var table = new Table([new Length(1000), new Length(1000)], [new Length(500)]);
        slide.Shapes.Shapes.Add(table);
        Paragraph shown = AddBulleted(table[0, 0].EnsureTextBody(), old);
        Paragraph hidden = AddBulleted(table[0, 1].EnsureTextBody(), old);
        MergeMap.SetArea(table, new TableRange(0, 0, 1, 2));
        Assert.IsTrue(table[0, 1].MergeState.IsContinuation);

        CollectionAssert.AreEqual(new[] { Use(table[0, 0]), Use(table[0, 1]) }, old.Usages.ToArray());
        Assert.IsFalse(presentation.Images.Remove(old));

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            presentation.Images.ReplaceEverywhere(old, next);
            Assert.AreEqual(next.Reference, BulletOf(shown.Properties));
            Assert.AreEqual(next.Reference, BulletOf(hidden.Properties));
            Assert.IsEmpty(old.Usages);
            transaction.Rollback();
        }

        Assert.HasCount(2, old.Usages);
        Assert.AreEqual(1, presentation.Images.RemoveUnused(), "Only the image that no bullet draws goes.");
        CollectionAssert.AreEqual(new[] { old }, presentation.Images.ToArray());
    }

    // ---- Linked bullet pictures ----

    [TestMethod]
    public void ALinkedBulletPicture_IsListedInTheExternalResources_OfShapesAndCells()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage image = Image(presentation, 1);
        AutoShape box = AddBox(slide);
        var table = new Table([new Length(1000)], [new Length(500)]);
        slide.Shapes.Shapes.Add(table);
        _ = AddBulleted(box.EnsureTextBody(), image, Linked(image, "https://example.com/shape.png"));
        _ = AddBulleted(table[0, 0].EnsureTextBody(), image, Linked(image, "..\\cell.png"));

        IReadOnlyList<ExternalResourceInfo> items = presentation.GetExternalResources();

        Assert.AreEqual("https://example.com/shape.png|..\\cell.png", string.Join('|', items.Select(static item => item.Target)));
        Assert.IsTrue(items.All(static item => item.Kind == ResourceKind.Image && !item.IsHyperlink && item.OwnerRef is not null));
    }

    private static PictureBulletState Linked(PresentationImage image, string link)
    {
        return new PictureBulletState(
            "<a:buBlip/>",
            [new RawRelationship("rId1", image.Reference, null, false), new RawRelationship("rId2", null, new Uri(link, UriKind.RelativeOrAbsolute), false)],
            "rId1");
    }

    // ---- Text styles of masters and of the presentation ----

    [TestMethod]
    public void TheTextStylesOfAMasterAndOfThePresentation_AreFoundAndReplacedThroughTheirNodes()
    {
        // The three list styles of a master, the notes style of a notes master and the default text style of the presentation are ListStyle nodes or MasterTextStyles nodes; the
        // walk reports the node as the user and ReplaceEverywhere hands it to ReplaceAll.
        var styles = new MasterTextStyles();
        var notes = new ListStyle();
        var defaults = new ListStyle();
        ImageReference old = Image(1);
        ImageReference next = Image(2);
        styles.Title.GetOrCreateLevel(0).Bullet = new Bullet.Picture(old);
        styles.Body.GetOrCreateLevel(2).Bullet = new Bullet.Picture(old) { FormatState = new object() };
        styles.Other.GetOrCreateLevel(0).Bullet = new Bullet.Character("-");
        notes.GetOrCreateDefaultLevel().Bullet = new Bullet.Picture(old);
        defaults.GetOrCreateLevel(8).Bullet = new Bullet.Picture(old);

        Assert.HasCount(2, BulletImages.OfHost(styles).ToArray());
        Assert.HasCount(1, BulletImages.OfHost(notes).ToArray());
        Assert.HasCount(1, BulletImages.OfHost(defaults).ToArray());
        Assert.IsEmpty(BulletImages.OfHost(null).ToArray());
        Assert.IsEmpty(BulletImages.OfHost(new AutoShape()).ToArray(), "A shape without text has no bullets.");

        Assert.AreEqual(2, BulletImages.ReplaceAll(styles, old, next));
        Assert.AreEqual(1, BulletImages.ReplaceAll(notes, old, next));
        Assert.AreEqual(1, BulletImages.ReplaceAll(defaults, old, next));
        Assert.AreEqual(0, BulletImages.ReplaceAll(defaults, old, next), "Nothing refers to the old image any more.");

        Assert.AreEqual(next, BulletOf(styles.Title.GetLevel(0)!));
        Assert.AreEqual(next, BulletOf(styles.Body.GetLevel(2)!));
        Assert.IsInstanceOfType<Bullet.Character>(styles.Other.GetLevel(0)!.Bullet);
        Assert.AreEqual(next, BulletOf(notes.DefaultLevel!));
        Assert.AreEqual(next, BulletOf(defaults.GetLevel(8)!));
    }

    // ---- Removing, and undoing a removal ----

    [TestMethod]
    public void AnImageThatABulletUses_IsNeverRemoved_AndIsRemovableWhenTheBulletGoes()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage used = Image(presentation, 1);
        PresentationImage free = Image(presentation, 2);
        AutoShape box = AddBox(slide);
        Paragraph paragraph = AddBulleted(box.EnsureTextBody(), used);

        Assert.IsFalse(presentation.Images.Remove(used));
        Assert.AreEqual(1, presentation.Images.RemoveUnused(), "Only the image that nothing uses goes.");
        CollectionAssert.AreEqual(new[] { used }, presentation.Images.ToArray());
        Assert.IsFalse(free.Reference.TryResolve(presentation, out _));
        Assert.IsTrue(used.Reference.TryResolve(presentation, out _));

        paragraph.Properties.Bullet = new Bullet.Character("-");
        Assert.IsEmpty(used.Usages);
        Assert.IsTrue(presentation.Images.Remove(used));
    }

    [TestMethod]
    public void RemovingTheUnusedImage_AfterTheShapeWasDeleted_IsUndone_WithTheBytesStillThere()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        byte[] bytes = Png(7);
        PresentationImage image = presentation.Images.Add(bytes);
        AutoShape box = AddBox(slide);
        _ = AddBulleted(box.EnsureTextBody(), image);

        using (var transaction = DeckTransaction.Begin(presentation))
        {
            Assert.IsTrue(slide.Shapes.Shapes.Remove(box));
            Assert.IsEmpty(image.Usages);
            Assert.AreEqual(1, presentation.Images.RemoveUnused());
            Assert.IsEmpty(presentation.Images);
            Assert.IsFalse(image.Reference.TryResolve(presentation, out _));
            CollectionAssert.AreEqual(bytes, image.ReadAllBytes().ToArray(), "The bytes outlive the removal.");

            transaction.Rollback();
        }

        // The shape is back, and so is the use of its bullet, so the image is a member again and its handle resolves.
        Assert.AreSame(image, Assert.ContainsSingle(presentation.Images));
        CollectionAssert.AreEqual(new[] { Use(box) }, image.Usages.ToArray());
        Assert.AreSame(image, image.Reference.Resolve(presentation));
        CollectionAssert.AreEqual(bytes, image.ReadAllBytes().ToArray());
        Assert.IsFalse(presentation.Images.Remove(image));
    }

    // ---- Preserved content inside a bullet ----

    [TestMethod]
    public void AnImageThatOnlyThePreservedBlipOfABulletNames_StaysInUse_AndIsNotRetargeted()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PresentationImage bullet = Image(presentation, 1);
        PresentationImage inBlip = Image(presentation, 2);
        PresentationImage next = Image(presentation, 3);
        AutoShape box = AddBox(slide);
        Paragraph paragraph = AddBulleted(box.EnsureTextBody(), bullet);

        // The reader records an image that the blip of a bullet names besides the bullet image with the paragraph properties as the owner.
        presentation.Images.AddPreservedUsage(inBlip.Reference, paragraph.Properties, "rId9");

        CollectionAssert.AreEqual(new[] { Use(box), new ImageUsage(paragraph.Properties, ImageUsageKind.Preserved, ImageUsageRole.Image, "rId9") }, presentation.Images.SelectMany(static image => image.Usages).ToArray());
        CollectionAssert.AreEqual(new[] { bullet, inBlip, next }, presentation.Images.ToArray());

        presentation.Images.ReplaceEverywhere(inBlip, next);

        // The writer of a bullet writes the blip as it was read, so the use stays with the image that the file names; nothing is lost.
        Assert.AreEqual("rId9", Assert.ContainsSingle(inBlip.Usages).RelationshipId);
        Assert.IsEmpty(next.Usages);
        Assert.IsFalse(presentation.Images.Remove(inBlip));
        Assert.AreEqual(1, presentation.Images.RemoveUnused(), "Only the image that nothing refers to goes.");
        Assert.IsFalse(next.Reference.TryResolve(presentation, out _));
        Assert.IsTrue(inBlip.Reference.TryResolve(presentation, out _));

        Assert.AreSame(next, presentation.Images.Add(Png(3)), "The same bytes are the same image again.");
        presentation.Images.ReplaceEverywhere(bullet, next);
        Assert.AreEqual(next.Reference, BulletOf(paragraph.Properties));
        Assert.AreEqual("rId9", Assert.ContainsSingle(inBlip.Usages).RelationshipId);
    }

    private static ImageReference Image(int width)
    {
        return new ImageReference(PowerSharp.Primitives.Blobs.BlobId.Compute(Png(width)));
    }
}
