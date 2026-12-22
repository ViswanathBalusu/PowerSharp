// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>Clones of the graphic frames that hold an OLE object, a zoom or a SmartArt diagram (FR-SHP-253): the content is the one of the original, and what the frame owns is its own.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-253")]
public sealed class FrameCloneTests
{
    private static readonly Rect2D s_bounds = new(new Point2D(new Length(10), new Length(20)), new Size2D(new Length(300), new Length(400)));

    [TestMethod]
    public void AnOleObject_IsCloned()
    {
        using var presentation = Presentation.Create();
        Slide home = AddSlide(presentation);
        var link = new LinkedOle(new Uri("file:///c:/a.xlsx"), true);
        var preview = new PictureFill(new Blip());
        var original = new OleObjectFrame(link) { ProgId = "Excel.Sheet.12", ObjectName = "Object 1", DisplayAsIcon = true, Preview = preview, Name = "Ole" };
        home.Shapes.Shapes.Add(original);

        OleObjectFrame clone = Clone(home, original);

        Assert.AreSame(link, clone.Source);
        Assert.AreSame(preview, clone.Preview);
        Assert.AreEqual("Excel.Sheet.12", clone.ProgId);
        Assert.AreEqual("Object 1", clone.ObjectName);
        Assert.IsTrue(clone.DisplayAsIcon);
        clone.ProgId = "Package";
        Assert.AreEqual("Excel.Sheet.12", original.ProgId);
    }

    [TestMethod]
    public void ASlideZoom_IsCloned_WithTheFormatOfItsFrame()
    {
        using var presentation = Presentation.Create();
        Slide home = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        SlideZoomFrame original = home.Shapes.Shapes.AddSlideZoom(target, s_bounds);
        original.ReturnToParent = !original.ReturnToParent;
        original.FrameFormat.Fill = Fill.None;

        SlideZoomFrame clone = Clone(home, original);

        Assert.AreSame(target, clone.Target);
        Assert.AreEqual(original.ReturnToParent, clone.ReturnToParent);
        Assert.AreNotSame(original.FrameFormat, clone.FrameFormat);
        Assert.AreEqual(Fill.None, clone.FrameFormat.Fill);
        clone.FrameFormat.Fill = null;
        Assert.AreEqual(Fill.None, original.FrameFormat.Fill);
    }

    [TestMethod]
    public void ASectionZoom_IsCloned()
    {
        using var presentation = Presentation.Create();
        Slide home = AddSlide(presentation);
        Section section = presentation.Sections.Add("A", home);
        SectionZoomFrame original = home.Shapes.Shapes.AddSectionZoom(section, s_bounds);

        Assert.AreSame(section, Clone(home, original).Target);
    }

    [TestMethod]
    public void ASummaryZoom_IsCloned_WithItemsOfItsOwn()
    {
        using var presentation = Presentation.Create();
        Slide home = AddSlide(presentation);
        Slide other = AddSlide(presentation);
        Section first = presentation.Sections.Add("A", home);
        Section second = presentation.Sections.Add("B", other);
        SummaryZoomFrame original = home.Shapes.Shapes.AddSummaryZoom([first, second], s_bounds);

        SummaryZoomFrame clone = Clone(home, original);

        CollectionAssert.AreEqual(new[] { first, second }, clone.Items.Select(static item => item.Target).ToArray());
        Assert.AreSame(clone, clone.Items[0].Parent);
        clone.RemoveItem(clone.Items[0]);
        Assert.HasCount(2, original.Items);
    }

    [TestMethod]
    public void ASmartArtFrame_IsCloned_WithADiagramOfItsOwn()
    {
        using var presentation = Presentation.Create();
        Slide home = AddSlide(presentation);
        var original = new SmartArtFrame { Name = "Diagram" };
        original.Diagram.Load(Payload(), Payload(), Payload(), Payload(), Payload());
        home.Shapes.Shapes.Add(original);

        SmartArtFrame clone = Clone(home, original);

        Assert.AreNotSame(original.Diagram, clone.Diagram);
        Assert.AreSame(clone, clone.Diagram.Parent);
        clone.Diagram.MarkStale(SmartArtStaleReason.NodeTree);
        Assert.AreEqual(SmartArtDrawingState.Stale, clone.Diagram.DrawingState);
        Assert.AreEqual(SmartArtDrawingState.Fresh, original.Diagram.DrawingState);
    }

    private static T Clone<T>(Slide page, T original)
        where T : Shape
    {
        Shape clone = page.Shapes.Shapes.InsertClone(page.Shapes.Shapes.Count, original);
        Assert.AreNotSame(original, clone);
        Assert.AreNotEqual(original.Id, clone.Id);
        Assert.AreEqual(original.DeclaredTransform, clone.DeclaredTransform);
        return (T)clone;
    }

    private static Slide AddSlide(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Layouts[0]);
    }

    private static PreservedPayload Payload()
    {
        return PreservedPayload.CreateRecord(default, "x", "x"u8);
    }
}
