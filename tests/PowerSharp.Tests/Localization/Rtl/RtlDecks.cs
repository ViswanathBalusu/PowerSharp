// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Localization.Rtl;

/// <summary>What the tests of mirroring share: an empty slide that is 960 points wide, and places in points.</summary>
internal static class RtlDecks
{
    public static Slide NewSlide()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        Assert.AreEqual(960, deck.SlideSize.Width.ToPoints(), 1e-9);
        return slide;
    }

    public static Rect2D Points(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    /// <summary>The left edge of the frame of a shape in the space of its parent, in points.</summary>
    public static double X(Shape shape)
    {
        return shape.GetEffectiveFrame().Value.X.ToPoints();
    }
}
