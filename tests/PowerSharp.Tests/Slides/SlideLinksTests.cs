// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.AgentInterface.History;
using PowerSharp.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Inspection;
using PowerSharp.Inspection.Detectors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Slides;

/// <summary>T07.30.01: the links of a slide to its layout and its notes, and what uses them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-020")]
[Requirement("FR-DOM-102")]
[Requirement("FR-DOM-122")]
public sealed class SlideLinksTests
{
    [TestMethod]
    public void LayoutAndNotes_AreUndone()
    {
        (Presentation presentation, _, SlideLayout layout, Slide slide) = Deck();
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        var notes = new NotesSlide(presentation);

        slide.Layout = layout;
        slide.Notes = notes;
        _ = history.Undo();
        _ = history.Undo();

        Assert.IsNull(slide.Layout);
        Assert.IsNull(slide.Notes);
    }

    [TestMethod]
    public void Placeholders_OfASlide_ChainThroughTheLayoutToTheMaster()
    {
        (_, SlideMaster master, SlideLayout layout, Slide slide) = Deck();
        AutoShape onMaster = Add(master, PlaceholderType.Body);
        AutoShape onLayout = Add(layout, PlaceholderType.Body, 1);
        AutoShape onSlide = Add(slide, PlaceholderType.Body, 1);

        slide.Layout = layout;

        CollectionAssert.AreEqual(new Shape[] { onLayout, onMaster }, onSlide.GetPlaceholderChain().ToArray());
    }

    [TestMethod]
    public void Footer_AndThemeOverride_UseTheLayoutOfTheSlide()
    {
        (_, SlideMaster master, SlideLayout layout, Slide slide) = Deck();
        _ = Add(layout, PlaceholderType.Footer, 11);
        slide.Layout = layout;
        slide.ThemeOverride = new ThemeOverride();

        slide.HeaderFooter.SetFooterVisible(true);

        Assert.IsTrue(slide.HeaderFooter.IsFooterVisible);
        Assert.AreSame(master.Theme, PageThemeOverride.FindInherited(slide.ThemeOverride).Master);
    }

    [TestMethod]
    public void RemovingASlide_TakesItsNotesAndTheirImagesWithIt()
    {
        (Presentation presentation, _, _, Slide slide) = Deck();
        PresentationImage image = presentation.Images.Add(Png());
        var notes = new NotesSlide(presentation);
        notes.Shapes.Shapes.Add(new AutoShape());
        ((AutoShape)notes.Shapes.Shapes[0]).Format.Fill = new PictureFill(new Blip(image.Reference));
        slide.Notes = notes;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        Assert.HasCount(1, image.Usages);

        Assert.IsTrue(presentation.Slides.DetachItem(slide));

        Assert.IsEmpty(image.Usages);
        Assert.AreSame(notes, slide.Notes);
        _ = history.Undo();
        Assert.HasCount(1, image.Usages);
    }

    [TestMethod]
    public void UnusedParts_ReportTheLayoutsNoSlideIsBasedOn()
    {
        (Presentation presentation, SlideMaster master, _, Slide slide) = Deck();
        var second = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(second);
        master.Layouts.AttachLast(second);
        var third = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(third);
        master.Layouts.AttachLast(third);
        slide.Layout = second;

        IReadOnlyList<InspectionFinding> findings = UnusedPartsDetector.Detect(presentation, InspectionOptions.Default);

        Assert.AreEqual(PowerSharp.AgentInterface.ElementRef.Of(third), findings.Single().Refs.Single());
    }

    private static AutoShape Add(SlideBase page, PlaceholderType type, uint? index = null)
    {
        var shape = new AutoShape { Placeholder = new Placeholder(type, index) };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static byte[] Png()
    {
        byte[] bytes = new byte[8 + 25 + 12];
        ((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).CopyTo(bytes);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), 1);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), 1);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static (Presentation Presentation, SlideMaster Master, SlideLayout Layout, Slide Slide) Deck()
    {
        var presentation = Presentation.Create();
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        _ = presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var slide = new Slide(presentation);
        _ = presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return (presentation, master, layout, slide);
    }
}
