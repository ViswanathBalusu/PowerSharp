// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Reflow;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Reflow;

/// <summary>Placeholders on another slide size (T40.18.01, FR-ENH-121): they stay at the edges that they are near.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-121")]
public sealed class LayoutReflowerTests
{
    private const long OldWidth = 9_144_000;
    private const long OldHeight = 6_858_000;
    private const long NewWidth = 12_192_000;

    private static readonly SlideSize s_wide = new(new Length(NewWidth), new Length(OldHeight), SlideSizePreset.Widescreen);

    /// <summary>The placeholders of the usual layouts of a 4:3 deck and their places on 16:9.</summary>
    [TestMethod]

    // The title of a title slide, between margins of 685800: the margins stay.
    [DataRow(685_800, 7_772_400, 685_800, 10_820_400)]

    // The title and the content between margins of 457200.
    [DataRow(457_200, 8_229_600, 457_200, 11_277_600)]

    // The two contents: 11277600 / 8229600 times as wide, the left one at its left edge and the right one at its right edge, so that they line up with the title.
    [DataRow(457_200, 4_038_600, 457_200, 5_534_378)]
    [DataRow(4_648_200, 4_038_600, 6_200_422, 5_534_378)]

    // A picture and its caption: (12192000 - 2 * 1792288) / (9144000 - 2 * 1792288) times as wide.
    [DataRow(1_792_288, 5_486_400, 1_792_288, 8_494_364)]

    // The date, the footer in the middle and the slide number.
    [DataRow(457_200, 2_133_600, 457_200, 2_923_822)]
    [DataRow(3_124_200, 2_895_600, 4_165_600, 3_860_800)]
    [DataRow(6_553_200, 2_133_600, 8_810_978, 2_923_822)]
    public void Span_KeepsItsDistanceToTheNearestEdge(long start, long extent, long expectedStart, long expectedExtent)
    {
        (long Start, long Extent) mapped = new ReflowAxis(OldWidth, NewWidth).Map(start, extent);

        Assert.AreEqual(expectedStart, mapped.Start, 1.0);
        Assert.AreEqual(expectedExtent, mapped.Extent, 1.0);
    }

    [TestMethod]
    public void Span_ComesBackWhenTheSizeDoes()
    {
        foreach ((long start, long extent) in new[] { (457_200L, 8_229_600L), (4_648_200L, 4_038_600L), (3_124_200L, 2_895_600L), (-100_000L, 9_344_000L), (0L, 9_144_000L) })
        {
            (long there, long wide) = new ReflowAxis(OldWidth, NewWidth).Map(start, extent);
            (long back, long narrow) = new ReflowAxis(NewWidth, OldWidth).Map(there, wide);

            Assert.AreEqual(start, back, 2.0);
            Assert.AreEqual(extent, narrow, 2.0);
        }
    }

    /// <summary>Two columns do not overlap on a narrower slide.</summary>
    [TestMethod]
    public void Columns_StayApartOnANarrowerSlide()
    {
        var axis = new ReflowAxis(NewWidth, OldWidth);
        (long left, long leftWidth) = axis.Map(838_200, 5_181_600);
        (long right, long rightWidth) = axis.Map(6_172_200, 5_181_600);

        Assert.AreEqual(838_200, left);
        Assert.AreEqual(OldWidth - 838_200, right + rightWidth);
        Assert.IsGreaterThan(left + leftWidth, right);
    }

    [TestMethod]
    public void Placeholders_OfLayoutAndSlide_AreMovedOnce()
    {
        using Presentation presentation = CreateDeck(out AutoShape onMaster, out AutoShape onLayout, out AutoShape inheriting, out AutoShape own, out AutoShape box);

        LayoutReflower.Reflow(presentation, s_wide);

        Assert.AreEqual(s_wide, presentation.SlideSize);
        AssertPlace(457_200, 11_277_600, onMaster);
        AssertPlace(457_200, 5_534_378, onLayout);
        Assert.IsNull(inheriting.DeclaredTransform);
        AssertPlace(457_200, 5_534_378, inheriting);
        AssertPlace(6_200_422, 5_534_378, own);

        // Heights do not change with the width, and other shapes are the task of the next step.
        Assert.AreEqual(1_600_200, own.GetEffectiveFrame().Value.Offset.Y.Emu);
        Assert.AreEqual(4_525_963, own.GetEffectiveFrame().Value.Extent.Height.Emu);
        AssertPlace(1_000_000, 2_000_000, box);
    }

    [TestMethod]
    public void OnlyWhatIsDeclared_IsWritten()
    {
        using Presentation presentation = CreateDeck(out _, out _, out _, out AutoShape own, out _);
        own.DeclaredTransform = new DeclaredTransform(new Point2D(new Length(4_648_200), new Length(1_600_200)), null, null, null, null);
        long width = own.GetEffectiveFrame().Value.Extent.Width.Emu;

        LayoutReflower.Reflow(presentation, s_wide);

        Assert.IsNull(own.DeclaredTransform!.Extent);
        Assert.AreEqual(4_038_600, width);
        AssertPlace(6_200_422, 5_534_378, own);
    }

    [TestMethod]
    public void Undo_TakesEverythingBack()
    {
        using Presentation presentation = CreateDeck(out AutoShape onMaster, out _, out _, out AutoShape own, out _);
        SlideSize before = presentation.SlideSize;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        LayoutReflower.Reflow(presentation, s_wide);
        Assert.HasCount(1, history.ChangeSets);
        _ = history.Undo();

        Assert.AreEqual(before, presentation.SlideSize);
        AssertPlace(457_200, 8_229_600, onMaster);
        AssertPlace(4_648_200, 4_038_600, own);
    }

    /// <summary>A placeholder that is turned by a quarter is wide where it says that it is high.</summary>
    [TestMethod]
    public void TurnedPlaceholder_GrowsAlongTheSlide()
    {
        using Presentation presentation = CreateDeck(out _, out _, out _, out AutoShape own, out _);

        // It covers 457200 to 8686800 of the width and 1000000 to 2000000 of the height.
        own.DeclaredTransform = new DeclaredTransform(new Point2D(new Length(4_072_000), new Length(-2_614_800)), new Size2D(new Length(1_000_000), new Length(8_229_600)), Angle.FromDegrees(90), null, null);

        LayoutReflower.Reflow(presentation, s_wide);

        ShapeFrame frame = own.GetEffectiveFrame().Value;
        Assert.AreEqual(1_000_000, frame.Extent.Width.Emu);
        Assert.AreEqual(11_277_600, frame.Extent.Height.Emu);
        Assert.AreEqual(NewWidth / 2, frame.Offset.X.Emu + 500_000);
        Assert.AreEqual(1_500_000, frame.Offset.Y.Emu + (11_277_600 / 2));
    }

    /// <summary>The image of a picture placeholder keeps its proportions: more of it shows, or less.</summary>
    [TestMethod]

    // Half of the width shows; the frame gets twice as wide, so all of it shows.
    [DataRow(0.25, 0, 2.0, 1.0, 0.0, 0.0)]

    // All of the width shows already, so half of the height is left.
    [DataRow(0, 0, 2.0, 1.0, 0.0, 0.25)]

    // From half of the width to three quarters of it and two thirds of the height.
    [DataRow(0.125, 0, 2.0, 1.0, 0.0, 0.16667)]
    [DataRow(0.1, 0.1, 1.5, 1.5, 0.1, 0.1)]
    public void Crop_KeepsTheProportionsOfTheImage(double side, double top, double width, double height, double expectedSide, double expectedTop)
    {
        var crop = new CropInsets(Ratio.FromFraction(side), Ratio.FromFraction(top), Ratio.FromFraction(side), Ratio.FromFraction(top));

        CropInsets kept = LayoutReflower.KeepAspect(crop, width, height);

        Assert.AreEqual(expectedSide, kept.Left.ToFraction(), 0.0001);
        Assert.AreEqual(expectedSide, kept.Right.ToFraction(), 0.0001);
        Assert.AreEqual(expectedTop, kept.Top.ToFraction(), 0.0001);
        Assert.AreEqual(expectedTop, kept.Bottom.ToFraction(), 0.0001);
    }

    private static void AssertPlace(long x, long width, Shape shape)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        Assert.AreEqual(x, frame.Offset.X.Emu, 1.0, shape.Name);
        Assert.AreEqual(width, frame.Extent.Width.Emu, 1.0, shape.Name);
    }

    // A 4:3 deck: a body on the master, one of two contents on its layout, and a slide with one placeholder that inherits, one with its own place and a text box.
    private static Presentation CreateDeck(out AutoShape onMaster, out AutoShape onLayout, out AutoShape inheriting, out AutoShape own, out AutoShape box)
    {
        var presentation = Presentation.Create();
        presentation.SetSlideSize(SlideSize.FromPreset(SlideSizePreset.Screen4x3));
        SlideLayout layout = presentation.Layouts.First(static one => one.Shapes.Shapes.OfType<AutoShape>().Any(IsBody) && one.Master!.Shapes.Shapes.OfType<AutoShape>().Any(IsBody));
        onMaster = layout.Master!.Shapes.Shapes.OfType<AutoShape>().First(IsBody);
        onLayout = layout.Shapes.Shapes.OfType<AutoShape>().First(IsBody);
        onMaster.Transform = Place(457_200, 8_229_600);
        onLayout.Transform = Place(457_200, 4_038_600);
        Slide slide = presentation.Slides.Add(layout);
        inheriting = slide.Shapes.Shapes.OfType<AutoShape>().First(IsBody);
        Slide other = presentation.Slides.Add(layout);
        own = other.Shapes.Shapes.OfType<AutoShape>().First(IsBody);
        own.Transform = Place(4_648_200, 4_038_600);
        box = slide.Shapes.Shapes.AddTextBox(new Rect2D(new Length(1_000_000), new Length(1_000_000), new Length(2_000_000), new Length(500_000)), "text");
        return presentation;
    }

    private static bool IsBody(AutoShape shape)
    {
        return shape.Placeholder is { Type: PlaceholderType.Body or PlaceholderType.Object };
    }

    private static DeclaredTransform Place(long x, long width)
    {
        return new DeclaredTransform(new Point2D(new Length(x), new Length(1_600_200)), new Size2D(new Length(width), new Length(4_525_963)), null, null, null);
    }
}
