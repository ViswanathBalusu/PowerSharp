// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using static PowerSharp.Tests.Shapes.ShapeEdits;

namespace PowerSharp.Tests.Shapes;

/// <summary>Tests of <see cref="GroupShape.RecalculateBounds"/> (T09.09.04, FR-SHP-205): the new frame and child space, and that no shape moves on the slide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-205")]
public sealed class RecalculateBoundsTests
{
    [TestMethod]
    [DataRow(0, false, false)]
    [DataRow(30, false, false)]
    [DataRow(30, true, false)]
    [DataRow(250, false, true)]
    [DataRow(135, true, true)]
    public void AShapeThatLeftTheFrame_IsInsideAgain_AndNothingMovesOnTheSlide(int degrees, bool flipH, bool flipV)
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        GroupShape group = AddGroup(deck.Slide.Shapes.Shapes, new DeclaredGroupTransform(
            At(1_000_000, 1_000_000), Sized(2_000_000, 500_000), At(0, 0), Sized(1_000_000, 1_000_000), Degrees(degrees), flipH, flipV));
        AutoShape a = AddBox(group.Shapes, "a", Full(0, 0, 400_000, 1_000_000));
        AutoShape b = AddBox(group.Shapes, "b", Full(600_000, 0, 400_000, 200_000, degrees: 90));
        b.Transform = new DeclaredTransform(At(1_500_000, -700_000), null, null, null, null);
        (double X, double Y)[] cornersOfA = Corners(a);
        (double X, double Y)[] cornersOfB = Corners(b);

        AssertOneReversibleStep(deck, group.RecalculateBounds, () =>
        {
            AssertSamePlace(cornersOfA, a, 2, "a");
            AssertSamePlace(cornersOfB, b, 2, "b");
            DeclaredGroupTransform transform = group.Transform!;

            // b is turned about (1700000, -600000) and covers 1600000..1800000 by -800000..-400000; a covers 0..400000 by 0..1000000. The scales are 2 and 0.5.
            Assert.AreEqual(At(0, -800_000), transform.ChildOffset);
            Assert.AreEqual(Sized(1_800_000, 1_800_000), transform.ChildExtent);
            Assert.AreEqual(Sized(3_600_000, 900_000), transform.Extent);
            Assert.AreEqual(Degrees(degrees), transform.Rotation);
            Assert.AreEqual(flipH, transform.FlipHorizontal);
            Assert.AreEqual(flipV, transform.FlipVertical);
        });

        long version = deck.Presentation.Version;
        group.RecalculateBounds();
        Assert.AreEqual(version, deck.Presentation.Version, "A group that fits stays as it is.");
    }

    [TestMethod]
    public void AGroupInATurnedGroupThatScalesItsAxesDifferently_KeepsTheShapesInPlace()
    {
        var deck = new ShapeDeck();
        GroupShape outer = AddGroup(deck.Slide.Shapes.Shapes, new DeclaredGroupTransform(At(0, 0), Sized(3_000_000, 1_000_000), At(0, 0), Sized(1_000_000, 1_000_000), Degrees(15), true, false));
        GroupShape inner = AddGroup(outer.Shapes, new DeclaredGroupTransform(At(100_000, 100_000), Sized(200_000, 200_000), At(0, 0), Sized(100_000, 200_000), Degrees(50), false, true));
        AutoShape shape = AddBox(inner.Shapes, "s", Full(300_000, 10_000, 50_000, 40_000, degrees: 10));
        (double X, double Y)[] corners = Corners(shape);

        inner.RecalculateBounds();

        AssertSamePlace(corners, shape, 4, "s");
    }

    [TestMethod]
    public void AGroupWithoutShapes_StaysAsItIs()
    {
        var group = new GroupShape { DeclaredGroupTransform = new DeclaredGroupTransform(At(1, 2), Sized(3, 4), null, null, null, null, null) };

        group.RecalculateBounds();

        Assert.AreEqual(At(1, 2), group.Transform!.Offset);
        Assert.IsNull(group.Transform.ChildExtent);
    }
}
