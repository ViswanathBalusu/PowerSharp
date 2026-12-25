// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of <see cref="Presentation.ResizeSlides"/> (T40.17.01, T40.17.02, FR-ENH-120).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-120")]
public sealed class SlideResizerTests
{
    // 4:3 to 16:9 at the same height: the width grows by 4/3, the height stays.
    private static readonly SlideSize s_from = new(new Length(9_144_000), new Length(6_858_000));
    private static readonly SlideSize s_to = new(new Length(12_192_000), new Length(6_858_000));

    [TestMethod]
    // Fit: s = 1 and only the centering shift (12192000 - 9144000) / 2 = 1524000 applies.
    [DataRow(SlideResizeMode.Fit, 76_000L, 1_600_000L, 200_000L, 3_000_000L, 600_000L)]
    // Scale: s = 4/3, y = 200000 * 4/3 + (6858000 - 6858000 * 4/3) / 2.
    [DataRow(SlideResizeMode.Scale, 100_000L, 133_333L, -876_333L, 4_000_000L, 800_000L)]
    // Stretch: sx = 4/3, sy = 1.
    [DataRow(SlideResizeMode.Stretch, 1_000_000L, 1_333_333L, 200_000L, 4_000_000L, 600_000L)]
    public void EachMode_PlacesAShapeAsSpecified(SlideResizeMode mode, long fromX, long x, long y, long width, long height)
    {
        using Presentation deck = Deck(out AutoShape shape);
        shape.Transform = new DeclaredTransform(new Point2D(new Length(fromX), new Length(200_000)), new Size2D(new Length(3_000_000), new Length(600_000)), null, null, null);
        deck.ResizeSlides(s_to, mode);

        Assert.AreEqual(s_to, deck.SlideSize);
        DeclaredTransform result = shape.Transform!;
        Assert.AreEqual(new Point2D(new Length(x), new Length(y)), result.Offset);
        Assert.AreEqual(new Size2D(new Length(width), new Length(height)), result.Extent);
    }

    [TestMethod]
    public void Stretch_ScalesLineWidthsAndEffectsByTheSmallerFactor()
    {
        using Presentation deck = Deck(out AutoShape shape);
        shape.Format.Line = new LineProperties { Width = new Length(12_700) };
        shape.Format.Effects = EffectList.Empty with { SoftEdge = new SoftEdge(new Length(63_500)) };

        // Half the width, the same height: the smaller factor is 1/2.
        deck.ResizeSlides(new SlideSize(new Length(4_572_000), new Length(6_858_000)), SlideResizeMode.Stretch);

        Assert.AreEqual(new Length(6_350), shape.Format.Line!.Width);
        Assert.AreEqual(new Length(31_750), ((EffectList)shape.Format.Effects!).SoftEdge!.Radius);
    }

    [TestMethod]
    public void ScaleAndFit_AreTheScalingsOfSetSlideSize_AndReflowIsNotSupported()
    {
        foreach ((SlideResizeMode mode, SlideSizeScaling scaling) in new[] { (SlideResizeMode.Scale, SlideSizeScaling.Maximize), (SlideResizeMode.Fit, SlideSizeScaling.EnsureFit) })
        {
            using Presentation resized = Deck(out AutoShape a);
            using Presentation set = Deck(out AutoShape b);
            resized.ResizeSlides(s_to, mode);
            set.SetSlideSize(s_to, scaling);
            Assert.AreEqual(b.Transform, a.Transform);
        }

        using Presentation deck = Deck(out _);
        Assert.ThrowsExactly<NotSupportedException>(() => deck.ResizeSlides(s_to, SlideResizeMode.Reflow));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.ResizeSlides(s_to, (SlideResizeMode)9));
    }

    private static Presentation Deck(out AutoShape shape)
    {
        var deck = Presentation.Create();
        deck.SlideSize = s_from;
        _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(100_000), new Length(200_000), new Length(3_000_000), new Length(600_000)));
        return deck;
    }
}
