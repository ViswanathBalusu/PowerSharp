// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects.Zoom;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-160")]
[Requirement("FR-MED-161")]
[Requirement("FR-MED-162")]
[Requirement("IR-MED-002")]
[Requirement("IR-MED-003")]
public sealed class ZoomModelTests
{
    private static readonly Rect2D s_bounds = new(new Point2D(new Length(10), new Length(20)), new Size2D(new Length(300), new Length(400)));

    private static (Presentation Presentation, Slide Home, Slide Target, Section First, Section Second) Deck()
    {
        var presentation = Presentation.Create();
        Slide home = presentation.Slides.Add(presentation.Layouts[0]);
        Slide target = presentation.Slides.Add(presentation.Layouts[0]);
        Section first = presentation.Sections.Add("A", home);
        Section second = presentation.Sections.Add("B", target);
        return (presentation, home, target, first, second);
    }

    [TestMethod]
    public void Factories_CreateZoomsWithTargets_AsOneChangeEach()
    {
        (Presentation presentation, Slide home, Slide target, Section first, Section second) = Deck();
        long version = presentation.Version;

        SlideZoomFrame slide = home.Shapes.Shapes.AddSlideZoom(target, s_bounds);
        SectionZoomFrame section = home.Shapes.Shapes.AddSectionZoom(second, s_bounds);
        SummaryZoomFrame summary = home.Shapes.Shapes.AddSummaryZoom([first, second], s_bounds);

        Assert.AreEqual(version + 3, presentation.Version);
        Assert.AreSame(target, slide.Target);
        Assert.AreSame(second, section.Target);
        Assert.AreEqual(ShapeKind.SlideZoom, slide.Kind);
        Assert.AreEqual(ShapeKind.SectionZoom, section.Kind);
        Assert.AreEqual(ShapeKind.SummaryZoom, summary.Kind);
        Assert.AreEqual("http://schemas.microsoft.com/office/powerpoint/2016/slidezoom", slide.GraphicDataUri);
        Assert.StartsWith("Slide Zoom ", slide.Name);
        CollectionAssert.AreEqual(new[] { first, second }, summary.Items.Select(i => i.Target).ToArray());
        Assert.AreSame(summary, summary.Items[0].Parent);
        Assert.AreEqual(ZoomImageKind.Preview, slide.ImageKind);
        Assert.IsTrue(slide.ShowBackground);
        Assert.IsNull(slide.FrameFormat.Fill);
    }

    [TestMethod]
    public void Factories_RefuseForeignAndMissingTargets()
    {
        (_, Slide home, _, Section first, _) = Deck();
        (_, _, Slide foreign, Section foreignSection, _) = Deck();
        int count = home.Shapes.Shapes.Count;

        _ = Assert.ThrowsExactly<ArgumentException>(() => home.Shapes.Shapes.AddSlideZoom(foreign, s_bounds));
        _ = Assert.ThrowsExactly<ArgumentException>(() => home.Shapes.Shapes.AddSectionZoom(foreignSection, s_bounds));
        _ = Assert.ThrowsExactly<ArgumentException>(() => home.Shapes.Shapes.AddSummaryZoom([], s_bounds));
        _ = Assert.ThrowsExactly<ArgumentException>(() => home.Shapes.Shapes.AddSummaryZoom([first, first], s_bounds));
        Assert.HasCount(count, home.Shapes.Shapes);
    }

    [TestMethod]
    public void SummaryItems_AreAddedFoundAndRemoved_ButNeverAllOfThem()
    {
        (_, Slide home, _, Section first, Section second) = Deck();
        SummaryZoomFrame summary = home.Shapes.Shapes.AddSummaryZoom([first], s_bounds);

        SummaryZoomItem added = summary.AddItem(second);

        Assert.AreSame(added, summary.Find(second));
        summary.RemoveItem(added);
        Assert.IsNull(summary.Find(second));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => summary.RemoveItem(summary.Items[0]));
    }

    [TestMethod]
    public void Copies_KeepOptionsTargetsAndItems()
    {
        (_, Slide home, Slide target, Section first, _) = Deck();
        SlideZoomFrame slide = home.Shapes.Shapes.AddSlideZoom(target, s_bounds);
        slide.ReturnToParent = true;
        slide.TransitionDuration = TimeSpan.FromMilliseconds(250);
        slide.Image = new PictureFill(new Blip());
        SummaryZoomFrame summary = home.Shapes.Shapes.AddSummaryZoom([first], s_bounds);
        summary.Layout = SummaryZoomLayout.Fixed;
        summary.Items[0].Title = "t";

        var slideCopy = (SlideZoomFrame)((IDetachedCopy)slide).CopyContent();
        var summaryCopy = (SummaryZoomFrame)((IDetachedCopy)summary).CopyContent();

        Assert.AreSame(target, slideCopy.Target);
        Assert.IsTrue(slideCopy.ReturnToParent);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), slideCopy.TransitionDuration);
        Assert.AreSame(slide.Image, slideCopy.Image);
        Assert.AreEqual(SummaryZoomLayout.Fixed, summaryCopy.Layout);
        Assert.AreEqual("t", summaryCopy.Items.Single().Title);
        Assert.AreNotSame(summary.Items[0], summaryCopy.Items[0]);
    }
}
