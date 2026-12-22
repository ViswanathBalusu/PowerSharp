// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Pictures;

/// <summary>T14.08.03: the empty picture placeholders of slides, layouts and masters with their prompts and inherited bounds (FR-IMG-154).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-154")]
public sealed class PicturePlaceholderTests
{
    [TestMethod]
    public void Find_SlideLayoutAndMaster_GivePromptsAndInheritedBounds()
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
        slide.Layout = layout;
        AutoShape onMaster = Add(master, "Master prompt");
        AutoShape onLayout = Add(layout, "Click the icon to add a picture");
        AutoShape onSlide = Add(slide, null);
        _ = Add(slide, "typed text");
        var frame = new ShapeFrame(new Length(100), new Length(200), new Length(300), new Length(400), default, false, false);
        onLayout.Transform = new DeclaredTransform(new Point2D(new Length(100), new Length(200)), new Size2D(new Length(300), new Length(400)), null, null, null);

        PicturePlaceholder found = PicturePlaceholders.Find(slide).Single();

        Assert.AreSame(onSlide, found.Shape);
        Assert.AreEqual("Click the icon to add a picture", found.PromptText);
        Assert.AreEqual(frame, found.Bounds);
        Assert.AreSame(onLayout, PicturePlaceholders.Find(layout).Single().Shape);
        PicturePlaceholder onTop = PicturePlaceholders.Find(master).Single();
        Assert.AreSame(onMaster, onTop.Shape);
        Assert.AreEqual("Master prompt", onTop.PromptText);
        Assert.IsNull(onTop.Bounds);
    }

    private static AutoShape Add(SlideBase page, string? text)
    {
        var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Picture, 1) };
        page.Shapes.Shapes.Add(shape);
        if (text is not null)
        {
            _ = shape.EnsureTextBody().Paragraphs[0].AppendRun(text);
        }

        return shape;
    }
}
