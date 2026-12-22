// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Queries;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-106")]
public sealed class AlignmentShortcutTests
{
    [TestMethod]
    public void AlignShapes_GivesTheFramesOfTheDirectCall()
    {
        (Slide viaShortcut, Shape[] a) = ThreeShapes();
        (Slide direct, Shape[] b) = ThreeShapes();
        var options = new AlignOptions { RelativeTo = AlignReference.Slide };

        viaShortcut.AlignShapes(a, ShapeAlignment.Left, options);
        direct.Shapes.Align(b, ShapeAlignment.Left, options);

        CollectionAssert.AreEqual(Frames(b), Frames(a));
        Assert.AreEqual(0L, a[2].GetSlideBounds().X.Emu);
    }

    [TestMethod]
    public void DistributeShapes_GivesTheFramesOfTheDirectCall()
    {
        (Slide viaShortcut, Shape[] a) = ThreeShapes();
        (Slide direct, Shape[] b) = ThreeShapes();

        viaShortcut.DistributeShapes(a, DistributeDirection.Horizontal);
        direct.Shapes.Distribute(b, DistributeDirection.Horizontal);

        CollectionAssert.AreEqual(Frames(b), Frames(a));
    }

    private static Rect2D[] Frames(Shape[] shapes)
    {
        return [.. shapes.Select(s => s.GetSlideBounds())];
    }

    private static (Slide Slide, Shape[] Shapes) ThreeShapes()
    {
        (_, Slide slide) = QueryDeck.Blank();
        return (slide, [QueryDeck.Text(slide, "a", 100_000, 0), QueryDeck.Text(slide, "b", 1_500_000, 900_000), QueryDeck.Text(slide, "c", 7_000_000, 2_000_000)]);
    }
}
