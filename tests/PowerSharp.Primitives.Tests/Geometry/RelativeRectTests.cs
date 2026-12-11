// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-086")]
public sealed class RelativeRectTests
{
    private static Length L(long emu)
    {
        return new Length(emu);
    }

    private static Rect2D R(long x, long y, long width, long height)
    {
        return new Rect2D(L(x), L(y), L(width), L(height));
    }

    private static Ratio Pct(double percent)
    {
        return Ratio.FromPercent(percent);
    }

    private static RelativeRect Rel(double left, double top, double right, double bottom)
    {
        return new RelativeRect(Pct(left), Pct(top), Pct(right), Pct(bottom));
    }

    [TestMethod]
    public void None_AppliedToAnyRectangle_ReturnsItUnchanged()
    {
        Assert.AreEqual(R(1000, 2000, 10_000, 4000), RelativeRect.None.ApplyTo(R(1000, 2000, 10_000, 4000)));
        Assert.AreEqual(R(-5, -7, 0, 0), RelativeRect.None.ApplyTo(R(-5, -7, 0, 0)));
        Assert.AreEqual(R(3, 4, -10, -20), RelativeRect.None.ApplyTo(R(3, 4, -10, -20)));
        Assert.AreEqual(default, RelativeRect.None.ApplyTo(default));
    }

    [TestMethod]
    public void None_IsTheDefaultValueAndReportsIsNone()
    {
        Assert.AreEqual(default, RelativeRect.None);
        Assert.IsTrue(RelativeRect.None.IsNone);
        Assert.IsTrue(default(RelativeRect).IsNone);
        Assert.IsFalse(Rel(0, 0, 0, 0.001).IsNone);
        Assert.IsFalse(Rel(-1, 0, 0, 0).IsNone);
        Assert.AreEqual(Ratio.Zero, RelativeRect.None.Left);
        Assert.AreEqual(Ratio.Zero, RelativeRect.None.Bottom);
    }

    [TestMethod]
    public void ApplyTo_CropStyleInsets_MoveEachEdgeInwardByItsRatioOfTheMatchingExtent()
    {
        // Width 10,000 and height 4,000: left 10% = 1,000, top 25% = 1,000, right 20% = 2,000, bottom 50% = 2,000.
        Rect2D result = Rel(10, 25, 20, 50).ApplyTo(R(1000, 2000, 10_000, 4000));

        Assert.AreEqual(L(2000), result.Left);
        Assert.AreEqual(L(3000), result.Top);
        Assert.AreEqual(L(9000), result.Right);
        Assert.AreEqual(L(4000), result.Bottom);
        Assert.AreEqual(R(2000, 3000, 7000, 1000), result);
    }

    [TestMethod]
    public void ApplyTo_HorizontalRatiosUseTheWidthAndVerticalRatiosTheHeight()
    {
        Rect2D bounds = R(0, 0, 8000, 2000);

        Assert.AreEqual(R(4000, 0, 4000, 2000), Rel(50, 0, 0, 0).ApplyTo(bounds));
        Assert.AreEqual(R(0, 0, 4000, 2000), Rel(0, 0, 50, 0).ApplyTo(bounds));
        Assert.AreEqual(R(0, 1000, 8000, 1000), Rel(0, 50, 0, 0).ApplyTo(bounds));
        Assert.AreEqual(R(0, 0, 8000, 1000), Rel(0, 0, 0, 50).ApplyTo(bounds));
    }

    [TestMethod]
    public void ApplyTo_NegativeInsets_MoveTheEdgesOutward()
    {
        // Padding of 10% of the width on the left, 25% of the height above, 20% on the right and 50% below.
        Rect2D result = Rel(-10, -25, -20, -50).ApplyTo(R(1000, 2000, 10_000, 4000));

        Assert.AreEqual(R(0, 1000, 13_000, 7000), result);
        Assert.AreEqual(L(0), result.Left);
        Assert.AreEqual(L(13_000), result.Right);
        Assert.AreEqual(L(1000), result.Top);
        Assert.AreEqual(L(8000), result.Bottom);
    }

    [TestMethod]
    public void ApplyTo_MixedSigns_CropOneEdgeAndPadAnother()
    {
        Rect2D result = Rel(30, 0, -30, 0).ApplyTo(R(0, 0, 1000, 500));

        // The rectangle keeps its width and shifts right by 30% of the width.
        Assert.AreEqual(R(300, 0, 1000, 500), result);
    }

    [TestMethod]
    public void ApplyTo_RatiosAboveOneHundredPercentOutward_ExtendBeyondTheBounds()
    {
        Rect2D result = Rel(-100, 0, -150, 0).ApplyTo(R(0, 0, 1000, 500));

        Assert.AreEqual(R(-1000, 0, 3500, 500), result);
    }

    [TestMethod]
    public void ApplyTo_InsetsSummingToOneHundredPercent_GiveAnEmptyRectangleAtTheSamePosition()
    {
        Rect2D result = Rel(40, 25, 60, 75).ApplyTo(R(100, 200, 1000, 400));

        Assert.AreEqual(R(500, 300, 0, 0), result);
        Assert.IsTrue(result.IsEmpty);
    }

    [TestMethod]
    public void ApplyTo_InsetsSummingPastOneHundredPercent_GiveNegativeExtents()
    {
        Rect2D result = Rel(60, 80, 60, 40).ApplyTo(R(0, 0, 1000, 500));

        // Left edge 600 and right edge 400; top edge 400 and bottom edge 300.
        Assert.AreEqual(L(600), result.Left);
        Assert.AreEqual(L(-200), result.Width);
        Assert.AreEqual(L(400), result.Top);
        Assert.AreEqual(L(-100), result.Height);
        Assert.IsTrue(result.IsEmpty);
        Assert.AreEqual(L(400), result.Right);
        Assert.AreEqual(L(300), result.Bottom);
        Assert.AreEqual(R(400, 300, 200, 100), result.Normalize());
    }

    [TestMethod]
    public void ApplyTo_CropOfAHundredPercentOnOneSide_CollapsesThatAxis()
    {
        Rect2D result = Rel(100, 0, 0, 0).ApplyTo(R(10, 20, 1000, 400));

        Assert.AreEqual(R(1010, 20, 0, 400), result);
        Assert.IsTrue(result.IsEmpty);
    }

    [TestMethod]
    public void ApplyTo_EmptyBounds_StayEmptyAtTheirOrigin()
    {
        Assert.AreEqual(R(7, 9, 0, 0), Rel(10, 20, -30, 40).ApplyTo(R(7, 9, 0, 0)));
    }

    [TestMethod]
    public void ApplyTo_OffsetsAreRoundedToTheNearestEmuWithTiesAwayFromZeroOneEdgeAtATime()
    {
        // 50% of 3 EMU is 1.5: rounded away from zero to 2 on both the left and the right edge, so the edges cross.
        Rect2D tie = Rel(50, 0, 50, 0).ApplyTo(R(0, 0, 3, 3));
        Assert.AreEqual(L(2), tie.Left);
        Assert.AreEqual(L(1), tie.Right);
        Assert.AreEqual(L(-1), tie.Width);

        // -50% of 3 EMU is -1.5, rounded to -2: the left edge moves outward by 2, the right edge outward by 2.
        Rect2D outward = Rel(-50, 0, -50, 0).ApplyTo(R(0, 0, 3, 3));
        Assert.AreEqual(L(-2), outward.Left);
        Assert.AreEqual(L(5), outward.Right);

        // One third (33.333%) of 100 EMU is 33.333, rounded down to 33; 66.667% of 100 is 66.667, rounded up to 67.
        Rect2D third = new RelativeRect(new Ratio(33_333), Ratio.Zero, new Ratio(66_667), Ratio.Zero).ApplyTo(R(0, 0, 100, 100));
        Assert.AreEqual(L(33), third.Left);
        Assert.AreEqual(L(33), third.Right);
    }

    [TestMethod]
    public void ApplyTo_ResultMatchesTheBigIntegerReference_ForLargeBoundsAndAwkwardRatios()
    {
        var random = new Random(20_261_211);
        for (int i = 0; i < 2000; i++)
        {
            long width = random.NextInt64(-9_000_000_000_000_000L, 9_000_000_000_000_000L);
            long height = random.NextInt64(-9_000_000_000_000_000L, 9_000_000_000_000_000L);
            long x = random.NextInt64(-1_000_000_000_000L, 1_000_000_000_000L);
            long y = random.NextInt64(-1_000_000_000_000L, 1_000_000_000_000L);
            var relative = new RelativeRect(
                new Ratio(random.Next(-100_000, 100_001)),
                new Ratio(random.Next(-100_000, 100_001)),
                new Ratio(random.Next(-100_000, 100_001)),
                new Ratio(random.Next(-100_000, 100_001)));

            Rect2D result = relative.ApplyTo(R(x, y, width, height));

            long expectedLeft = x + Offset(width, relative.Left.Units);
            long expectedTop = y + Offset(height, relative.Top.Units);
            long expectedRight = x + width - Offset(width, relative.Right.Units);
            long expectedBottom = y + height - Offset(height, relative.Bottom.Units);
            Assert.AreEqual(expectedLeft, result.Left.Emu, $"Left, iteration {i}");
            Assert.AreEqual(expectedTop, result.Top.Emu, $"Top, iteration {i}");
            Assert.AreEqual(expectedRight, result.Right.Emu, $"Right, iteration {i}");
            Assert.AreEqual(expectedBottom, result.Bottom.Emu, $"Bottom, iteration {i}");
        }
    }

    [TestMethod]
    public void ApplyTo_BoundsWithNegativeExtents_AreUsedAsGivenAndMirrorTheNormalizedResult()
    {
        // Normalized: (0, 0, 1000, 400). Stored with negative extents: origin at the far corner.
        Rect2D mirrored = Rel(10, 25, 20, 50).ApplyTo(R(1000, 400, -1000, -400));

        // left = 1000 + 10% of -1000 = 900; right = 0 - 20% of -1000 = 200.
        Assert.AreEqual(L(900), mirrored.Left);
        Assert.AreEqual(L(200), mirrored.Right);

        // top = 400 + 25% of -400 = 300; bottom = 0 - 50% of -400 = 200.
        Assert.AreEqual(L(300), mirrored.Top);
        Assert.AreEqual(L(200), mirrored.Bottom);
    }

    [TestMethod]
    public void ApplyTo_ResultNotFittingIn64Bits_ThrowsOverflowException()
    {
        Rect2D wide = R(long.MaxValue / 2, 0, long.MaxValue / 2, 1000);

        Assert.ThrowsExactly<OverflowException>(() => Rel(-200, 0, 0, 0).ApplyTo(wide));
        Assert.ThrowsExactly<OverflowException>(() => Rel(0, 0, -400, 0).ApplyTo(wide));
    }

    [TestMethod]
    public void Equality_ComparesTheFourUnitValues()
    {
        Assert.AreEqual(Rel(10, 20, 30, 40), Rel(10, 20, 30, 40));
        Assert.AreEqual(Rel(10, 20, 30, 40).GetHashCode(), Rel(10, 20, 30, 40).GetHashCode());
        Assert.AreNotEqual(Rel(10, 20, 30, 40), Rel(10, 20, 30, 41));
        Assert.AreNotEqual(Rel(10, 20, 30, 40), Rel(20, 10, 30, 40));
        Assert.IsTrue(Rel(1, 2, 3, 4) == new RelativeRect(new Ratio(1000), new Ratio(2000), new Ratio(3000), new Ratio(4000)));
    }

    [TestMethod]
    public void Deconstruct_ReturnsTheFourRatios()
    {
        (Ratio left, Ratio top, Ratio right, Ratio bottom) = Rel(10, -20, 30.5, 0);

        Assert.AreEqual(10_000, left.Units);
        Assert.AreEqual(-20_000, top.Units);
        Assert.AreEqual(30_500, right.Units);
        Assert.AreEqual(0, bottom.Units);
    }

    [TestMethod]
    public void ToString_FormatsEachRatioAsPercentWithTheInvariantCulture()
    {
        Assert.AreEqual("(10%, 0%, -25%, 12.5%)", Rel(10, 0, -25, 12.5).ToString());
        Assert.AreEqual("(0%, 0%, 0%, 0%)", RelativeRect.None.ToString());
    }

    private static long Offset(long extent, int units)
    {
        BigInteger product = (BigInteger)extent * units;
        var quotient = BigInteger.DivRem(product, 100_000, out BigInteger remainder);
        if (BigInteger.Abs(remainder) * 2 >= 100_000)
        {
            quotient += product.Sign;
        }

        return (long)quotient;
    }
}
