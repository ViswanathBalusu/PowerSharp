// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-080")]
[Requirement("FR-CORE-081")]
[Requirement("FR-CORE-082")]
[Requirement("FR-CORE-083")]
[Requirement("FR-CORE-084")]
[Requirement("FR-CORE-085")]
[Requirement("FR-CORE-088")]
public sealed class Rect2DTests
{
    private static Length L(long emu)
    {
        return new Length(emu);
    }

    private static Rect2D R(long x, long y, long width, long height)
    {
        return new Rect2D(L(x), L(y), L(width), L(height));
    }

    private static Point2D P(long x, long y)
    {
        return new Point2D(L(x), L(y));
    }

    [TestMethod]
    public void Constructor_Components_ExposeEdgesCornerSizeAndCenter()
    {
        Rect2D rect = R(10, 20, 300, 150);

        Assert.AreEqual(L(10), rect.Left);
        Assert.AreEqual(L(20), rect.Top);
        Assert.AreEqual(L(310), rect.Right);
        Assert.AreEqual(L(170), rect.Bottom);
        Assert.AreEqual(P(10, 20), rect.Location);
        Assert.AreEqual(new Size2D(L(300), L(150)), rect.Size);
        Assert.AreEqual(P(160, 95), rect.Center);
    }

    [TestMethod]
    public void Constructor_LocationAndSize_EqualsTheComponentForm()
    {
        Rect2D rect = new(P(1, 2), new Size2D(L(3), L(4)));

        Assert.AreEqual(R(1, 2, 3, 4), rect);
        Assert.AreEqual(R(1, 2, 3, 4).GetHashCode(), rect.GetHashCode());
    }

    [TestMethod]
    public void Default_IsTheEmptyRectangleAtTheOrigin()
    {
        Rect2D rect = default;

        Assert.AreEqual(R(0, 0, 0, 0), rect);
        Assert.IsTrue(rect.IsEmpty);
        Assert.AreEqual(Point2D.Zero, rect.Center);
    }

    [TestMethod]
    public void FromEdges_FourEdges_DerivesWidthAndHeight()
    {
        Assert.AreEqual(R(1, 2, 9, 18), Rect2D.FromEdges(L(1), L(2), L(10), L(20)));
        Assert.AreEqual(R(10, 20, -9, -18), Rect2D.FromEdges(L(10), L(20), L(1), L(2)));
    }

    [TestMethod]
    [DataRow(1L, 1L, false)]
    [DataRow(0L, 1L, true)]
    [DataRow(1L, 0L, true)]
    [DataRow(-1L, 1L, true)]
    [DataRow(1L, -1L, true)]
    [DataRow(-1L, -1L, true)]
    public void IsEmpty_Extents_IsTrueWhenWidthOrHeightIsZeroOrNegative(long width, long height, bool expected)
    {
        Assert.AreEqual(expected, R(3, 4, width, height).IsEmpty);
    }

    [TestMethod]
    [DataRow(0L, 0L, 0L, 0L, 0L, 0L)]
    [DataRow(0L, 0L, 4L, 6L, 2L, 3L)]
    [DataRow(0L, 0L, 3L, 3L, 2L, 2L)] // 1.5 rounds away from zero
    [DataRow(1L, 1L, 2L, 2L, 2L, 2L)]
    [DataRow(-4L, -4L, 1L, 1L, -4L, -4L)] // -3.5 rounds away from zero
    [DataRow(-4L, -4L, 2L, 2L, -3L, -3L)]
    [DataRow(0L, 0L, -3L, -3L, -2L, -2L)] // -1.5 rounds away from zero
    [DataRow(0L, 0L, -4L, -4L, -2L, -2L)]
    [DataRow(-1L, -1L, 1L, 1L, -1L, -1L)] // -0.5 rounds away from zero
    [DataRow(0L, 0L, 1L, 1L, 1L, 1L)] // 0.5 rounds away from zero
    public void Center_TiesAwayFromZero(long x, long y, long width, long height, long expectedX, long expectedY)
    {
        Assert.AreEqual(P(expectedX, expectedY), R(x, y, width, height).Center);
    }

    [TestMethod]
    public void Center_RectangleNearTheLimit_IsComputedExactlyEvenWhenRightOverflows()
    {
        Rect2D rect = R(long.MaxValue - 10, long.MinValue + 10, 20, -20);

        Assert.ThrowsExactly<OverflowException>(() => rect.Right);
        Assert.AreEqual(P(long.MaxValue, long.MinValue), rect.Center);
    }

    [TestMethod]
    public void Center_RoundedComponentBeyondLong_ThrowsOverflowException()
    {
        Assert.ThrowsExactly<OverflowException>(() => R(long.MaxValue, 0, 1, 0).Center);
        Assert.ThrowsExactly<OverflowException>(() => R(0, long.MinValue, 0, -1).Center);
    }

    [TestMethod]
    public void Edges_AtTheLimit_AreCheckedNotWrapped()
    {
        Assert.AreEqual(L(long.MaxValue), R(long.MaxValue - 1, 0, 1, 0).Right);
        Assert.ThrowsExactly<OverflowException>(() => R(long.MaxValue, 0, 1, 0).Right);
        Assert.ThrowsExactly<OverflowException>(() => R(0, long.MaxValue, 0, 1).Bottom);
        Assert.ThrowsExactly<OverflowException>(() => R(long.MinValue, 0, -1, 0).Right);
        Assert.AreEqual(Length.MaxCoordinate + Length.MaxCoordinate, new Rect2D(Length.MaxCoordinate, L(0), Length.MaxCoordinate, L(0)).Right);
    }

    [TestMethod]
    public void Contains_Point_LeftAndTopEdgesAreInsideRightAndBottomAreOutside()
    {
        Rect2D rect = R(10, 20, 100, 50);

        Assert.IsTrue(rect.Contains(P(10, 20)));
        Assert.IsTrue(rect.Contains(P(109, 69)));
        Assert.IsTrue(rect.Contains(P(109, 20)));
        Assert.IsTrue(rect.Contains(P(10, 69)));
        Assert.IsFalse(rect.Contains(P(110, 20)));
        Assert.IsFalse(rect.Contains(P(10, 70)));
        Assert.IsFalse(rect.Contains(P(110, 70)));
        Assert.IsFalse(rect.Contains(P(9, 20)));
        Assert.IsFalse(rect.Contains(P(10, 19)));
    }

    [TestMethod]
    public void Contains_Point_EmptyAndNegativeRectanglesContainNothing()
    {
        Assert.IsFalse(R(0, 0, 0, 10).Contains(P(0, 0)));
        Assert.IsFalse(R(0, 0, 10, 0).Contains(P(0, 0)));
        Assert.IsFalse(R(0, 0, -5, 10).Contains(P(0, 0)));
        Assert.IsFalse(R(0, 0, -5, 10).Contains(P(-1, 0)));
        Assert.IsFalse(R(0, 0, -5, -5).Contains(P(-2, -2)));
        Assert.IsFalse(default(Rect2D).Contains(P(0, 0)));
    }

    [TestMethod]
    public void Contains_Point_ExtremeRectangleThrowsOverflowException()
    {
        Assert.ThrowsExactly<OverflowException>(() => R(long.MaxValue, 0, 1, 1).Contains(P(long.MaxValue, 0)));
    }

    [TestMethod]
    public void Contains_Rectangle_RequiresAllEdgesInsideAndBothNonEmpty()
    {
        Rect2D outer = R(0, 0, 100, 100);

        Assert.IsTrue(outer.Contains(outer));
        Assert.IsTrue(outer.Contains(R(10, 10, 20, 20)));
        Assert.IsTrue(outer.Contains(R(80, 80, 20, 20)));
        Assert.IsFalse(outer.Contains(R(81, 80, 20, 20)));
        Assert.IsFalse(outer.Contains(R(80, 81, 20, 20)));
        Assert.IsFalse(outer.Contains(R(-1, 0, 10, 10)));
        Assert.IsFalse(outer.Contains(R(0, -1, 10, 10)));
        Assert.IsFalse(outer.Contains(R(10, 10, 0, 5)));
        Assert.IsFalse(R(0, 0, 0, 100).Contains(R(0, 0, 0, 0)));
        Assert.IsFalse(R(10, 10, 20, 20).Contains(outer));
    }

    [TestMethod]
    public void IntersectsWith_TouchingEdgesDoNotIntersect()
    {
        Rect2D a = R(0, 0, 10, 10);

        Assert.IsTrue(a.IntersectsWith(R(9, 9, 10, 10)));
        Assert.IsTrue(R(9, 9, 10, 10).IntersectsWith(a));
        Assert.IsFalse(a.IntersectsWith(R(10, 0, 10, 10)));
        Assert.IsFalse(a.IntersectsWith(R(0, 10, 10, 10)));
        Assert.IsFalse(a.IntersectsWith(R(-10, 0, 10, 10)));
        Assert.IsFalse(a.IntersectsWith(R(5, 5, 0, 0)));
        Assert.IsFalse(a.IntersectsWith(R(5, 5, -3, -3)));
        Assert.IsFalse(R(5, 5, 0, 0).IntersectsWith(a));
    }

    [TestMethod]
    public void Intersect_OverlappingRectangles_ReturnsTheSharedArea()
    {
        Assert.AreEqual(R(5, 6, 5, 4), Rect2D.Intersect(R(0, 0, 10, 10), R(5, 6, 20, 20)));
        Assert.AreEqual(R(5, 6, 5, 4), Rect2D.Intersect(R(5, 6, 20, 20), R(0, 0, 10, 10)));
        Assert.AreEqual(R(2, 2, 3, 3), Rect2D.Intersect(R(0, 0, 10, 10), R(2, 2, 3, 3)));
        Assert.AreEqual(R(0, 0, 10, 10), Rect2D.Intersect(R(0, 0, 10, 10), R(0, 0, 10, 10)));
    }

    [TestMethod]
    public void Intersect_EmptyResult_ReturnsNull()
    {
        Assert.IsNull(Rect2D.Intersect(R(0, 0, 10, 10), R(10, 0, 10, 10)));
        Assert.IsNull(Rect2D.Intersect(R(0, 0, 10, 10), R(20, 20, 10, 10)));
        Assert.IsNull(Rect2D.Intersect(R(0, 0, 10, 10), R(5, 5, 0, 5)));
        Assert.IsNull(Rect2D.Intersect(R(0, 0, 10, 10), R(8, 8, -5, -5)));
        Assert.IsNull(Rect2D.Intersect(default, default));
    }

    [TestMethod]
    public void Union_IgnoresEmptyOperandsAndReturnsTheOtherUnchanged()
    {
        Rect2D a = R(10, 20, 30, 40);
        Rect2D emptyElsewhere = R(-500, -500, 0, 100);
        Rect2D negative = R(0, 0, -10, -10);

        Assert.AreEqual(a, Rect2D.Union(a, emptyElsewhere));
        Assert.AreEqual(a, Rect2D.Union(emptyElsewhere, a));
        Assert.AreEqual(a, Rect2D.Union(a, negative));
        Assert.AreEqual(a, Rect2D.Union(default, a));
        Assert.AreEqual(negative, Rect2D.Union(emptyElsewhere, negative));
        Assert.AreEqual(emptyElsewhere, Rect2D.Union(negative, emptyElsewhere));
    }

    [TestMethod]
    public void Union_NonEmptyOperands_ReturnsTheBoundingRectangle()
    {
        Assert.AreEqual(R(0, 0, 25, 30), Rect2D.Union(R(0, 0, 10, 10), R(20, 25, 5, 5)));
        Assert.AreEqual(R(-5, -5, 20, 20), Rect2D.Union(R(-5, -5, 5, 5), R(0, 0, 15, 15)));
        Assert.AreEqual(R(0, 0, 10, 10), Rect2D.Union(R(0, 0, 10, 10), R(2, 2, 3, 3)));
    }

    [TestMethod]
    public void Normalize_NegativeExtents_MovesTheOriginAndFlipsTheSigns()
    {
        Assert.AreEqual(R(7, 15, 3, 5), R(10, 20, -3, -5).Normalize());
        Assert.AreEqual(R(7, 20, 3, 5), R(10, 20, -3, 5).Normalize());
        Assert.AreEqual(R(10, 15, 3, 5), R(10, 20, 3, -5).Normalize());
    }

    [TestMethod]
    public void Normalize_NormalizedRectangle_IsUnchangedAndIdempotent()
    {
        Rect2D rect = R(10, 20, 3, 5);
        Rect2D negative = R(10, 20, -3, -5);

        Assert.AreEqual(rect, rect.Normalize());
        Assert.AreEqual(default, default(Rect2D).Normalize());
        Assert.AreEqual(negative.Normalize(), negative.Normalize().Normalize());
        Assert.AreNotEqual(negative, negative.Normalize());
    }

    [TestMethod]
    public void Normalize_MinimumExtent_ThrowsOverflowException()
    {
        Assert.ThrowsExactly<OverflowException>(() => R(0, 0, long.MinValue, 1).Normalize());
    }

    [TestMethod]
    public void Offset_Distances_MoveTheOriginOnly()
    {
        Assert.AreEqual(R(13, 16, 30, 40), R(10, 20, 30, 40).Offset(L(3), L(-4)));
        Assert.ThrowsExactly<OverflowException>(() => R(long.MaxValue, 0, 1, 1).Offset(L(1), L(0)));
    }

    [TestMethod]
    public void Inflate_Insets_MovesEachEdgeOutwardOnItsOwnSide()
    {
        Insets insets = new(L(1), L(2), L(3), L(4));

        Rect2D result = R(10, 20, 100, 200).Inflate(insets);

        Assert.AreEqual(R(9, 18, 104, 206), result);
        Assert.AreEqual(L(9), result.Left);
        Assert.AreEqual(L(113), result.Right);
        Assert.AreEqual(L(18), result.Top);
        Assert.AreEqual(L(224), result.Bottom);
    }

    [TestMethod]
    public void Deflate_Insets_MovesEachEdgeInwardOnItsOwnSide()
    {
        Insets insets = new(L(1), L(2), L(3), L(4));

        Rect2D result = R(10, 20, 100, 200).Deflate(insets);

        Assert.AreEqual(R(11, 22, 96, 194), result);
        Assert.AreEqual(L(107), result.Right);
        Assert.AreEqual(L(216), result.Bottom);
    }

    [TestMethod]
    public void InflateAndDeflate_SameInsets_RoundTrip()
    {
        Insets insets = new(L(5), L(-6), L(7), L(-8));
        Rect2D rect = R(100, 200, 300, 400);

        Assert.AreEqual(rect, rect.Inflate(insets).Deflate(insets));
        Assert.AreEqual(rect, rect.Deflate(insets).Inflate(insets));
        Assert.AreEqual(rect.Inflate(insets), rect.Deflate(new Insets(L(-5), L(6), L(-7), L(8))));
    }

    [TestMethod]
    public void Deflate_PastZero_ProducesNegativeExtentsThatAreEmpty()
    {
        Rect2D result = R(0, 0, 10, 10).Deflate(Insets.Uniform(L(6)));

        Assert.AreEqual(R(6, 6, -2, -2), result);
        Assert.IsTrue(result.IsEmpty);
        Assert.AreEqual(R(4, 4, 2, 2), result.Normalize());
        Assert.IsTrue(R(0, 0, 10, 10).Deflate(Insets.Uniform(L(5))).IsEmpty);
        Assert.IsFalse(R(0, 0, 10, 10).Deflate(Insets.Uniform(L(4))).IsEmpty);
    }

    [TestMethod]
    public void Inflate_NegativeInsetsPastZero_ProducesNegativeExtents()
    {
        Rect2D result = R(0, 0, 4, 4).Inflate(Insets.Uniform(L(-3)));

        Assert.AreEqual(R(3, 3, -2, -2), result);
        Assert.IsTrue(result.IsEmpty);
    }

    [TestMethod]
    public void InflateAndDeflate_Overflow_ThrowsOverflowException()
    {
        Assert.ThrowsExactly<OverflowException>(() => R(long.MinValue, 0, 0, 0).Inflate(Insets.Uniform(L(1))));
        Assert.ThrowsExactly<OverflowException>(() => R(0, 0, long.MaxValue, 0).Inflate(Insets.Uniform(L(1))));
        Assert.ThrowsExactly<OverflowException>(() => R(long.MaxValue, 0, 0, 0).Deflate(Insets.Uniform(L(1))));
        Assert.ThrowsExactly<OverflowException>(() => R(0, 0, long.MinValue, 0).Deflate(Insets.Uniform(L(1))));
    }

    [TestMethod]
    public void ToPageRect_AppliesToPagePointsToEachComponent()
    {
        Assert.AreEqual(new RectangleF(1f, 2f, 10f, 5f), R(12_700, 25_400, 127_000, 63_500).ToPageRect());
        Assert.AreEqual(new RectangleF(0.5f, -0.5f, 0f, 1f), R(6_350, -6_350, 0, 12_700).ToPageRect());

        Rect2D rect = R(1, -7, 12_701, 3);
        RectangleF page = rect.ToPageRect();
        Assert.AreEqual(rect.X.ToPagePoints(), page.X);
        Assert.AreEqual(rect.Y.ToPagePoints(), page.Y);
        Assert.AreEqual(rect.Width.ToPagePoints(), page.Width);
        Assert.AreEqual(rect.Height.ToPagePoints(), page.Height);
    }

    [TestMethod]
    public void ToPageRect_IsComponentWise_NotDerivedFromEdges()
    {
        // The width is converted on its own, not as right - left in floats.
        Rect2D rect = R(Length.EmuPerPoint * 100_000 + 1, 0, 1, 1);

        Assert.AreEqual(1f / 12_700f, rect.ToPageRect().Width, 1e-12f);
        Assert.AreEqual(rect.Width.ToPagePoints(), rect.ToPageRect().Width);
    }

    [TestMethod]
    public void ToString_UsesInvariantEmuText()
    {
        Assert.AreEqual("(914400, -12700, 0, 5)", R(914_400, -12_700, 0, 5).ToString());
    }
}
