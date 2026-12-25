// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of SetSlideSize with scaling of the shape transforms (T07.13.02, spec 07 section 6.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideSizeScalingTests
{
    private static readonly SlideSize s_screen = new(new Length(9_144_000), new Length(6_858_000), SlideSizePreset.Screen4x3);
    private static readonly SlideSize s_wide = new(new Length(12_192_000), new Length(6_858_000), SlideSizePreset.Widescreen);
    private static readonly SlideSize s_screen16x9 = new(new Length(9_144_000), new Length(5_143_500), SlideSizePreset.Screen16x9);

    // The shape is at (1000001, 2000000) with the size 3000000 x 1000000. 4:3 to widescreen: sx = 4/3, sy = 1. 4:3 from 16:9: sx = 1, sy = 4/3.
    // 16:9 (9144000 x 5143500) to 4:3: sx = 1, sy = 4/3; widescreen to 4:3: sx = 3/4, sy = 1.
    [TestMethod]
    [Requirement("FR-DOM-083")]
    [DataRow("4:3>wide", SlideSizeScaling.EnsureFit, 2_524_001L, 2_000_000L, 3_000_000L, 1_000_000L)]
    [DataRow("4:3>wide", SlideSizeScaling.Maximize, 1_333_335L, 1_523_667L, 4_000_000L, 1_333_333L)]
    [DataRow("wide>4:3", SlideSizeScaling.EnsureFit, 750_001L, 2_357_250L, 2_250_000L, 750_000L)]
    [DataRow("wide>4:3", SlideSizeScaling.Maximize, -523_999L, 2_000_000L, 3_000_000L, 1_000_000L)]
    [DataRow("16:9>4:3", SlideSizeScaling.EnsureFit, 1_000_001L, 2_857_250L, 3_000_000L, 1_000_000L)]
    [DataRow("16:9>4:3", SlideSizeScaling.Maximize, -190_665L, 2_666_667L, 4_000_000L, 1_333_333L)]
    public void SetSlideSize_Scaled_TransformsTopLevelShapesExactly(string change, SlideSizeScaling scaling, long x, long y, long cx, long cy)
    {
        (SlideSize from, SlideSize to) = change switch
        {
            "4:3>wide" => (s_screen, s_wide),
            "wide>4:3" => (s_wide, s_screen),
            _ => (s_screen16x9, s_screen),
        };
        using Presentation presentation = Deck(from, out Slide slide);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Rect(1_000_001, 2_000_000, 3_000_000, 1_000_000), "text");
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        AutoShape onLayout = layout.Shapes.Shapes.AddTextBox(Rect(1_000_001, 2_000_000, 3_000_000, 1_000_000), "layout");
        AutoShape onMaster = presentation.Masters[0].Shapes.Shapes.AddTextBox(Rect(1_000_001, 2_000_000, 3_000_000, 1_000_000), "master");

        presentation.SetSlideSize(to, scaling);

        Assert.AreEqual(to, presentation.SlideSize);
        foreach (Shape changed in new Shape[] { shape, onLayout, onMaster })
        {
            Assert.AreEqual(new Point2D(new Length(x), new Length(y)), changed.Transform!.Offset);
            Assert.AreEqual(new Size2D(new Length(cx), new Length(cy)), changed.Transform.Extent);
            Assert.IsNull(changed.Transform.Rotation);
        }
    }

    [TestMethod]
    [Requirement("FR-DOM-083")]
    [DataRow(SlideSizeScaling.EnsureFit, 2_524_000L, 1_000_000L, 1_000_000L, 1_000_000L)]
    [DataRow(SlideSizeScaling.Maximize, 1_333_333L, 190_333L, 1_333_333L, 1_333_333L)]
    public void SetSlideSize_Group_ScalesItsFrameAndKeepsItsChildren(SlideSizeScaling scaling, long x, long y, long cx, long cy)
    {
        using Presentation presentation = Deck(s_screen, out Slide slide);
        AutoShape first = slide.Shapes.Shapes.AddTextBox(Rect(1_000_000, 1_000_000, 400_000, 1_000_000), "a");
        AutoShape second = slide.Shapes.Shapes.AddTextBox(Rect(1_600_000, 1_000_000, 400_000, 1_000_000), "b");
        GroupShape group = slide.Shapes.Group([first, second]);
        DeclaredTransform? child = first.Transform;
        Rect2D before = first.GetSlideBounds();

        presentation.SetSlideSize(s_wide, scaling);

        Assert.AreEqual(new Point2D(new Length(x), new Length(y)), group.Transform!.Offset);
        Assert.AreEqual(new Size2D(new Length(cx), new Length(cy)), group.Transform.Extent);
        Assert.AreEqual(child, first.Transform);
        Assert.AreEqual(x, first.GetSlideBounds().X.Emu);
        long width = scaling == SlideSizeScaling.EnsureFit ? before.Width.Emu : 533_333L;
        Assert.AreEqual(width, first.GetSlideBounds().Width.Emu);
    }

    [TestMethod]
    [Requirement("FR-DOM-083")]
    public void SetSlideSize_Scaled_IsOneChangeAndLeavesUndeclaredAndNotesAndLineWidthsAlone()
    {
        using Presentation presentation = Deck(s_screen, out Slide slide);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Rect(100, 200, 300, 400), "text");
        Connector line = slide.Shapes.Shapes.AddLine(new Point2D(new Length(0), new Length(0)), new Point2D(new Length(900), new Length(900)));
        Shape[] placeholders = [.. slide.Shapes.Shapes.Where(candidate => candidate.Placeholder is not null && candidate.Transform is null)];
        long version = presentation.Version;

        presentation.SetSlideSize(s_wide, SlideSizeScaling.Maximize);

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(placeholders.All(candidate => candidate.Transform is null));
        Assert.AreEqual(new Size2D(new Length(1200), new Length(1200)), line.Transform!.Extent);
        Assert.AreEqual(new Size2D(new Length(400), new Length(533)), shape.Transform!.Extent);
    }

    [TestMethod]
    [Requirement("FR-DOM-083")]
    public void SetSlideSize_SameSizeAndScaled_LeavesShapes()
    {
        using Presentation presentation = Deck(s_screen, out Slide slide);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(Rect(100, 200, 300, 400), "text");
        DeclaredTransform? transform = shape.Transform;

        presentation.SetSlideSize(s_screen, SlideSizeScaling.Maximize);

        Assert.AreSame(transform, shape.Transform);
    }

    private static Presentation Deck(SlideSize size, out Slide slide)
    {
        var presentation = Presentation.Create();
        presentation.SetSlideSize(size);
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        return presentation;
    }

    private static Rect2D Rect(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }
}
