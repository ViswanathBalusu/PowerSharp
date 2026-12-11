// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-087")]
public sealed class RectangleFTests
{
    [TestMethod]
    public void Constructor_Components_ExposeEdgesCornerSizeAndCenter()
    {
        RectangleF rect = new(10f, 20f, 300f, 150f);

        Assert.AreEqual(10f, rect.Left);
        Assert.AreEqual(20f, rect.Top);
        Assert.AreEqual(310f, rect.Right);
        Assert.AreEqual(170f, rect.Bottom);
        Assert.AreEqual(new PointF(10f, 20f), rect.Location);
        Assert.AreEqual(new SizeF(300f, 150f), rect.Size);
        Assert.AreEqual(new PointF(160f, 95f), rect.Center);
    }

    [TestMethod]
    public void Constructor_LocationAndSize_EqualsTheComponentForm()
    {
        RectangleF rect = new(new PointF(1f, 2f), new SizeF(3f, 4f));

        Assert.AreEqual(new RectangleF(1f, 2f, 3f, 4f), rect);
    }

    [TestMethod]
    public void FromEdges_FourEdges_DerivesWidthAndHeight()
    {
        Assert.AreEqual(new RectangleF(1f, 2f, 9f, 18f), RectangleF.FromEdges(1f, 2f, 10f, 20f));
        Assert.AreEqual(new RectangleF(10f, 20f, -9f, -18f), RectangleF.FromEdges(10f, 20f, 1f, 2f));
    }

    [TestMethod]
    [DataRow(1f, 1f, false)]
    [DataRow(0f, 1f, true)]
    [DataRow(1f, 0f, true)]
    [DataRow(-1f, 1f, true)]
    [DataRow(1f, -1f, true)]
    [DataRow(float.NaN, 1f, true)]
    [DataRow(1f, float.NaN, true)]
    public void IsEmpty_Extent_IsTrueWhenWidthOrHeightIsNotPositive(float width, float height, bool expected)
    {
        Assert.AreEqual(expected, new RectangleF(3f, 4f, width, height).IsEmpty);
    }

    [TestMethod]
    public void Normalize_NegativeExtents_MovesTheOriginAndFlipsTheSigns()
    {
        Assert.AreEqual(new RectangleF(7f, 15f, 3f, 5f), new RectangleF(10f, 20f, -3f, -5f).Normalize());
        Assert.AreEqual(new RectangleF(7f, 20f, 3f, 5f), new RectangleF(10f, 20f, -3f, 5f).Normalize());
        Assert.AreEqual(new RectangleF(10f, 15f, 3f, 5f), new RectangleF(10f, 20f, 3f, -5f).Normalize());
    }

    [TestMethod]
    public void Normalize_NormalizedRectangle_IsReturnedUnchanged()
    {
        RectangleF rect = new(10f, 20f, 3f, 5f);

        Assert.AreEqual(rect, rect.Normalize());
        Assert.AreEqual(rect.Normalize(), rect.Normalize().Normalize());
        Assert.AreEqual(default, default(RectangleF).Normalize());
    }

    [TestMethod]
    public void Normalize_NaNExtent_IsLeftAlone()
    {
        RectangleF normalized = new RectangleF(1f, 2f, float.NaN, -4f).Normalize();

        Assert.IsTrue(float.IsNaN(normalized.Width));
        Assert.AreEqual(-2f, normalized.Y);
        Assert.AreEqual(4f, normalized.Height);
    }

    [TestMethod]
    public void Equals_NegativeExtentAndItsNormalizedForm_AreDifferent()
    {
        Assert.AreNotEqual(new RectangleF(10f, 20f, -3f, 5f), new RectangleF(7f, 20f, 3f, 5f));
    }

    [TestMethod]
    [DataRow(0f, 0f, true)]
    [DataRow(9.999f, 4.999f, true)]
    [DataRow(10f, 0f, false)]
    [DataRow(0f, 5f, false)]
    [DataRow(10f, 5f, false)]
    [DataRow(-0.001f, 0f, false)]
    [DataRow(0f, -0.001f, false)]
    [DataRow(float.NaN, 1f, false)]
    [DataRow(1f, float.NaN, false)]
    public void ContainsPoint_Position_TreatsLeftAndTopAsInsideAndRightAndBottomAsOutside(float x, float y, bool expected)
    {
        RectangleF rect = new(0f, 0f, 10f, 5f);

        Assert.AreEqual(expected, rect.Contains(new PointF(x, y)));
    }

    [TestMethod]
    public void ContainsPoint_EmptyRectangle_ContainsNothing()
    {
        Assert.IsFalse(new RectangleF(0f, 0f, 0f, 5f).Contains(new PointF(0f, 1f)));
        Assert.IsFalse(new RectangleF(10f, 0f, -10f, 5f).Contains(new PointF(5f, 1f)));
    }

    [TestMethod]
    public void ContainsRectangle_InsideEqualAndOutside_FollowsTheEdges()
    {
        RectangleF outer = new(0f, 0f, 10f, 10f);

        Assert.IsTrue(outer.Contains(new RectangleF(2f, 2f, 3f, 3f)));
        Assert.IsTrue(outer.Contains(outer));
        Assert.IsFalse(outer.Contains(new RectangleF(5f, 5f, 6f, 1f)));
        Assert.IsFalse(outer.Contains(new RectangleF(-1f, 0f, 2f, 2f)));
        Assert.IsFalse(new RectangleF(2f, 2f, 3f, 3f).Contains(outer));
    }

    [TestMethod]
    public void ContainsRectangle_EmptyOperand_IsFalse()
    {
        RectangleF outer = new(0f, 0f, 10f, 10f);

        Assert.IsFalse(outer.Contains(new RectangleF(2f, 2f, 0f, 3f)));
        Assert.IsFalse(new RectangleF(2f, 2f, 0f, 0f).Contains(new RectangleF(2f, 2f, 0f, 0f)));
        Assert.IsFalse(outer.Contains(new RectangleF(float.NaN, 0f, 1f, 1f)));
    }

    [TestMethod]
    public void IntersectsWith_OverlapTouchingAndApart_OnlyOverlapIntersects()
    {
        RectangleF a = new(0f, 0f, 10f, 10f);

        Assert.IsTrue(a.IntersectsWith(new RectangleF(9f, 9f, 5f, 5f)));
        Assert.IsTrue(new RectangleF(9f, 9f, 5f, 5f).IntersectsWith(a));
        Assert.IsFalse(a.IntersectsWith(new RectangleF(10f, 0f, 5f, 5f)));
        Assert.IsFalse(a.IntersectsWith(new RectangleF(0f, 10f, 5f, 5f)));
        Assert.IsFalse(a.IntersectsWith(new RectangleF(20f, 20f, 5f, 5f)));
        Assert.IsFalse(a.IntersectsWith(new RectangleF(2f, 2f, 0f, 5f)));
    }

    [TestMethod]
    public void Intersect_Overlap_ReturnsTheSharedArea()
    {
        RectangleF? result = RectangleF.Intersect(new RectangleF(0f, 0f, 10f, 10f), new RectangleF(5f, 6f, 10f, 10f));

        Assert.AreEqual(new RectangleF(5f, 6f, 5f, 4f), result);
    }

    [TestMethod]
    public void Intersect_ContainedRectangle_ReturnsTheInnerRectangle()
    {
        RectangleF inner = new(2f, 3f, 4f, 5f);

        Assert.AreEqual(inner, RectangleF.Intersect(new RectangleF(0f, 0f, 10f, 10f), inner));
    }

    [TestMethod]
    public void Intersect_TouchingApartEmptyOrNaN_ReturnsNull()
    {
        RectangleF a = new(0f, 0f, 10f, 10f);

        Assert.IsNull(RectangleF.Intersect(a, new RectangleF(10f, 0f, 5f, 5f)));
        Assert.IsNull(RectangleF.Intersect(a, new RectangleF(50f, 50f, 5f, 5f)));
        Assert.IsNull(RectangleF.Intersect(a, new RectangleF(2f, 2f, 0f, 0f)));
        Assert.IsNull(RectangleF.Intersect(a, new RectangleF(float.NaN, 0f, 5f, 5f)));
    }

    [TestMethod]
    public void Union_TwoRectangles_ReturnsTheBoundingRectangle()
    {
        var result = RectangleF.Union(new RectangleF(0f, 0f, 2f, 2f), new RectangleF(5f, 6f, 1f, 1f));

        Assert.AreEqual(new RectangleF(0f, 0f, 6f, 7f), result);
    }

    [TestMethod]
    public void Union_EmptyOperand_ReturnsTheOtherOperandUnchanged()
    {
        RectangleF a = new(3f, 4f, 5f, 6f);
        RectangleF empty = new(100f, 100f, 0f, 10f);
        RectangleF negative = new(100f, 100f, -5f, 10f);

        Assert.AreEqual(a, RectangleF.Union(a, empty));
        Assert.AreEqual(a, RectangleF.Union(empty, a));
        Assert.AreEqual(a, RectangleF.Union(a, negative));
        Assert.AreEqual(a, RectangleF.Union(new RectangleF(0f, 0f, float.NaN, 1f), a));
    }

    [TestMethod]
    public void Union_NaNPosition_PropagatesNaNBecauseOnlyTheExtentsDecideEmptiness()
    {
        var result = RectangleF.Union(new RectangleF(float.NaN, 0f, 1f, 1f), new RectangleF(3f, 4f, 5f, 6f));

        Assert.IsFalse(result.IsFinite);
    }

    [TestMethod]
    public void Union_BothEmpty_ReturnsTheSecondOperand()
    {
        RectangleF first = new(1f, 1f, 0f, 0f);
        RectangleF second = new(2f, 2f, 0f, 0f);

        Assert.AreEqual(second, RectangleF.Union(first, second));
    }

    [TestMethod]
    public void Offset_Distances_MoveTheRectangleKeepingItsSize()
    {
        Assert.AreEqual(new RectangleF(11f, 18f, 3f, 4f), new RectangleF(10f, 20f, 3f, 4f).Offset(1f, -2f));
    }

    [TestMethod]
    public void Inflate_PerEdgeAmounts_MovesEachEdgeOutward()
    {
        RectangleF result = new RectangleF(10f, 20f, 100f, 50f).Inflate(1f, 2f, 3f, 4f);

        Assert.AreEqual(new RectangleF(9f, 18f, 104f, 56f), result);
    }

    [TestMethod]
    public void Inflate_HorizontalAndVertical_AppliesTheAmountToBothEdgesOfAnAxis()
    {
        Assert.AreEqual(new RectangleF(8f, 17f, 104f, 56f), new RectangleF(10f, 20f, 100f, 50f).Inflate(2f, 3f));
    }

    [TestMethod]
    public void Deflate_PerEdgeAmounts_MovesEachEdgeInward()
    {
        RectangleF result = new RectangleF(10f, 20f, 100f, 50f).Deflate(1f, 2f, 3f, 4f);

        Assert.AreEqual(new RectangleF(11f, 22f, 96f, 44f), result);
        Assert.AreEqual(new RectangleF(12f, 23f, 96f, 44f), new RectangleF(10f, 20f, 100f, 50f).Deflate(2f, 3f));
    }

    [TestMethod]
    public void Deflate_PastZero_ProducesNegativeExtentsThatAreEmpty()
    {
        RectangleF result = new RectangleF(0f, 0f, 10f, 10f).Deflate(6f, 6f);

        Assert.AreEqual(new RectangleF(6f, 6f, -2f, -2f), result);
        Assert.IsTrue(result.IsEmpty);
    }

    [TestMethod]
    public void Inflate_ThenDeflateBySameAmounts_RestoresTheRectangle()
    {
        RectangleF rect = new(10f, 20f, 100f, 50f);

        Assert.AreEqual(rect, rect.Inflate(3f, 4f, 5f, 6f).Deflate(3f, 4f, 5f, 6f));
    }

    [TestMethod]
    public void IsFinite_NaNOrInfinityInAnyComponent_IsFalse()
    {
        Assert.IsTrue(new RectangleF(1f, 2f, 3f, 4f).IsFinite);
        Assert.IsFalse(new RectangleF(float.NaN, 2f, 3f, 4f).IsFinite);
        Assert.IsFalse(new RectangleF(1f, float.PositiveInfinity, 3f, 4f).IsFinite);
        Assert.IsFalse(new RectangleF(1f, 2f, float.NegativeInfinity, 4f).IsFinite);
        Assert.IsFalse(new RectangleF(1f, 2f, 3f, float.NaN).IsFinite);
    }

    [TestMethod]
    public void Right_Overflow_BecomesInfinityInsteadOfThrowing()
    {
        RectangleF rect = new(float.MaxValue, 0f, float.MaxValue, 1f);

        Assert.IsTrue(float.IsPositiveInfinity(rect.Right));
        Assert.IsTrue(float.IsFinite(rect.X));
    }

    [TestMethod]
    public void Center_OddExtent_IsExactInFloatArithmetic()
    {
        Assert.AreEqual(new PointF(0.25f, -0.5f), new RectangleF(0f, -1f, 0.5f, 1f).Center);
    }
}
