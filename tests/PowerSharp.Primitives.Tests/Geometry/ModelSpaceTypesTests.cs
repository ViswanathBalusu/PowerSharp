// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Geometry;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-080")]
[Requirement("FR-CORE-088")]
public sealed class ModelSpaceTypesTests
{
    private static Length L(long emu)
    {
        return new Length(emu);
    }

    [TestMethod]
    public void Point2D_ValueEquality_UsesTheEmuComponents()
    {
        Point2D a = new(L(5), L(-7));

        Assert.AreEqual(new Point2D(L(5), L(-7)), a);
        Assert.AreEqual(new Point2D(L(5), L(-7)).GetHashCode(), a.GetHashCode());
        Assert.AreNotEqual(new Point2D(L(-7), L(5)), a);
        Assert.IsTrue(a == new Point2D(L(5), L(-7)));
        Assert.AreEqual(default, Point2D.Zero);
    }

    [TestMethod]
    public void Point2D_Offset_AddsWithCheckedArithmetic()
    {
        Assert.AreEqual(new Point2D(L(8), L(-9)), new Point2D(L(5), L(-7)).Offset(L(3), L(-2)));
        Assert.ThrowsExactly<OverflowException>(() => new Point2D(L(long.MaxValue), L(0)).Offset(L(1), L(0)));
        Assert.ThrowsExactly<OverflowException>(() => new Point2D(L(0), L(long.MinValue)).Offset(L(0), L(-1)));
    }

    [TestMethod]
    public void Point2D_ToPagePoint_AppliesToPagePointsToEachComponent()
    {
        Point2D point = new(L(12_700), L(-6_350));

        Assert.AreEqual(new PointF(1f, -0.5f), point.ToPagePoint());
        Assert.AreEqual(new PointF(1f, -0.5f), (PointF)point);
        Assert.AreEqual(L(1).ToPagePoints(), new Point2D(L(1), L(0)).ToPagePoint().X);
        Assert.AreEqual(new PointF(0f, 0f), Point2D.Zero.ToPagePoint());
    }

    [TestMethod]
    public void Point2D_ToString_IsInvariantEmuText()
    {
        // The formatting does not read the current culture (the test host runs in invariant-globalization mode).
        Assert.AreEqual("(914400, -12700)", new Point2D(L(914_400), L(-12_700)).ToString());
    }

    [TestMethod]
    public void Size2D_IsEmptyAndIsNonNegative_FollowTheExtents()
    {
        Assert.IsFalse(new Size2D(L(1), L(1)).IsEmpty);
        Assert.IsTrue(new Size2D(L(0), L(1)).IsEmpty);
        Assert.IsTrue(new Size2D(L(1), L(0)).IsEmpty);
        Assert.IsTrue(new Size2D(L(-1), L(5)).IsEmpty);
        Assert.IsTrue(Size2D.Zero.IsEmpty);

        Assert.IsTrue(new Size2D(L(0), L(5)).IsNonNegative);
        Assert.IsTrue(Size2D.Zero.IsNonNegative);
        Assert.IsFalse(new Size2D(L(-1), L(5)).IsNonNegative);
        Assert.IsFalse(new Size2D(L(5), L(-1)).IsNonNegative);
        Assert.AreEqual(default, Size2D.Zero);
    }

    [TestMethod]
    public void Size2D_ToPageSize_AppliesToPagePointsToEachExtent()
    {
        Size2D size = new(L(9_144_000), L(6_858_000));

        Assert.AreEqual(new SizeF(720f, 540f), size.ToPageSize());
        Assert.AreEqual(new SizeF(720f, 540f), (SizeF)size);
        Assert.AreEqual(new Size2D(L(3), L(4)), new Size2D(L(3), L(4)));
        Assert.AreEqual("9144000 x 6858000", size.ToString());
    }

    [TestMethod]
    public void Insets_Aggregates_SumOpposingEdges()
    {
        Insets insets = new(L(1), L(2), L(3), L(4));

        Assert.AreEqual(L(4), insets.Horizontal);
        Assert.AreEqual(L(6), insets.Vertical);
        Assert.IsFalse(insets.IsZero);
        Assert.IsTrue(Insets.Zero.IsZero);
        Assert.AreEqual(default, Insets.Zero);
        Assert.AreEqual(new Insets(L(7), L(7), L(7), L(7)), Insets.Uniform(L(7)));
        Assert.AreEqual("(1, 2, 3, 4)", insets.ToString());
    }

    [TestMethod]
    public void Insets_AggregateOverflow_ThrowsOverflowException()
    {
        Insets insets = new(L(long.MaxValue), L(long.MinValue), L(1), L(-1));

        Assert.ThrowsExactly<OverflowException>(() => insets.Horizontal);
        Assert.ThrowsExactly<OverflowException>(() => insets.Vertical);
    }
}
