// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Export;

/// <summary>
/// The wedge decomposition of the rectangle gradient (T27.02.05, FR-PDF-117, RR-PDF-003). The expected vertices are worked out by hand
/// from the corner lines of spec 27 section 6.6 plus the overlap of 0.05 pt measured perpendicular to a diagonal; the raster
/// comparison evaluates the max-norm formula of spec 25 section 6.5 directly and does not use the decomposition for the expected value.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RectGradientDecompositionTests
{
    private const float Tolerance = 0.0001f;

    private static readonly double s_overlapOnDiagonal = 0.05 * Math.Sqrt(2d);

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_CenteredFocus_GivesFourWedgesInOrder()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(40f, 40f, 20f, 20f);

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        CollectionAssert.AreEqual(
            new[] { RectGradientWedgeSide.Left, RectGradientWedgeSide.Right, RectGradientWedgeSide.Top, RectGradientWedgeSide.Bottom },
            wedges.Select(static wedge => wedge.Side).ToArray());
        AssertAxis(wedges[0], 40f, 50f, 0f, 50f);
        AssertAxis(wedges[1], 60f, 50f, 100f, 50f);
        AssertAxis(wedges[2], 50f, 40f, 50f, 0f);
        AssertAxis(wedges[3], 50f, 60f, 50f, 100f);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("RR-PDF-003")]
    public void Decompose_CenteredFocus_WidensEachWedgeByTheOverlapOnItsDiagonals()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        float d = (float)s_overlapOnDiagonal;

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        // The corner line from (40, 40) to (0, 0) has slope 1, so a perpendicular shift of 0.05 moves its crossing with a
        // vertical or horizontal edge by 0.05 * sqrt(2).
        AssertPolygon(wedges[0], (0f, -d), (40f, 40f - d), (40f, 60f + d), (0f, 100f + d));
        AssertPolygon(wedges[1], (60f, 40f - d), (100f, -d), (100f, 100f + d), (60f, 60f + d));
        AssertPolygon(wedges[2], (-d, 0f), (100f + d, 0f), (60f + d, 40f), (40f - d, 40f));
        AssertPolygon(wedges[3], (40f - d, 60f), (60f + d, 60f), (100f + d, 100f), (-d, 100f));
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("RR-PDF-003")]
    public void Decompose_OffCenterFocus_UsesTheCornerLinesOfEachSide()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 80f);
        var focus = new RectangleF(20f, 10f, 30f, 60f);

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        Assert.AreEqual(4, wedges.Count);
        AssertAxis(wedges[0], 20f, 40f, 0f, 40f);
        AssertAxis(wedges[1], 50f, 40f, 100f, 40f);
        AssertAxis(wedges[2], 35f, 10f, 35f, 0f);
        AssertAxis(wedges[3], 35f, 70f, 35f, 80f);

        // Shifts: 0.05 * |direction| / |direction component across the edge line|, with directions (-20, -10), (50, -10) and
        // (-20, 10), (50, 10) for the corner lines.
        float left = 0.05f * MathF.Sqrt(500f) / 20f;
        float right = 0.05f * MathF.Sqrt(2600f) / 50f;
        float topLeft = 0.05f * MathF.Sqrt(500f) / 10f;
        float topRight = 0.05f * MathF.Sqrt(2600f) / 10f;
        AssertPolygon(wedges[0], (0f, -left), (20f, 10f - left), (20f, 70f + left), (0f, 80f + left));
        AssertPolygon(wedges[1], (50f, 10f - right), (100f, -right), (100f, 80f + right), (50f, 70f + right));
        AssertPolygon(wedges[2], (-topLeft, 0f), (100f + topRight, 0f), (50f + topRight, 10f), (20f - topLeft, 10f));
        AssertPolygon(wedges[3], (20f - topLeft, 70f), (50f + topRight, 70f), (100f + topRight, 80f), (-topLeft, 80f));
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_PointFocus_GivesFourWedgesFromTheCenter()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(50f, 50f, 0f, 0f);
        float d = (float)s_overlapOnDiagonal;

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        Assert.AreEqual(4, wedges.Count);
        AssertAxis(wedges[0], 50f, 50f, 0f, 50f);
        AssertAxis(wedges[1], 50f, 50f, 100f, 50f);
        AssertAxis(wedges[2], 50f, 50f, 50f, 0f);
        AssertAxis(wedges[3], 50f, 50f, 50f, 100f);

        // The inner edge of a wedge is a point; the overlap turns it into a short segment through the point.
        AssertPolygon(wedges[0], (0f, -d), (50f, 50f - d), (50f, 50f + d), (0f, 100f + d));
        AssertPolygon(wedges[2], (-d, 0f), (100f + d, 0f), (50f + d, 50f), (50f - d, 50f));
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_LineFocus_KeepsTheWedgesOfBothMargins()
    {
        var bounds = new RectangleF(0f, 0f, 300f, 200f);
        var focus = new RectangleF(100f, 100f, 100f, 0f);

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        Assert.AreEqual(4, wedges.Count);
        AssertAxis(wedges[0], 100f, 100f, 0f, 100f);
        AssertAxis(wedges[1], 200f, 100f, 300f, 100f);
        AssertAxis(wedges[2], 150f, 100f, 150f, 0f);
        AssertAxis(wedges[3], 150f, 100f, 150f, 200f);

        // The inner edge of the top wedge is the whole focus line.
        float d = (float)s_overlapOnDiagonal;
        AssertPolygon(wedges[2], (-d, 0f), (300f + d, 0f), (200f + d, 100f), (100f - d, 100f));
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_FocusFillingTheBounds_GivesNoWedges()
    {
        var bounds = new RectangleF(10f, 20f, 100f, 50f);

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(bounds, bounds, bounds);

        Assert.AreEqual(0, wedges.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_ZeroMargin_DropsTheWedgeAndItsOverlap()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(0f, 20f, 60f, 60f);

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        CollectionAssert.AreEqual(
            new[] { RectGradientWedgeSide.Right, RectGradientWedgeSide.Top, RectGradientWedgeSide.Bottom },
            wedges.Select(static wedge => wedge.Side).ToArray());

        // The top wedge has no left neighbour, so its left side stays on the vertical line x = 0 (zero left margin).
        RectGradientWedge top = wedges[1];
        Assert.AreEqual(0f, top.Polygon[0].X, Tolerance);
        Assert.AreEqual(0f, top.Polygon[3].X, Tolerance);
        Assert.AreEqual(20f, top.Polygon[3].Y, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_FocusInCorner_KeepsOnlyTheWedgesWithAMargin()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(0f, 0f, 0f, 0f);
        float d = (float)s_overlapOnDiagonal;

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        CollectionAssert.AreEqual(
            new[] { RectGradientWedgeSide.Right, RectGradientWedgeSide.Bottom },
            wedges.Select(static wedge => wedge.Side).ToArray());
        AssertAxis(wedges[0], 0f, 0f, 100f, 0f);
        AssertAxis(wedges[1], 0f, 0f, 0f, 100f);
        AssertPolygon(wedges[0], (0f, 0f), (100f, 0f), (100f, 100f + d), (0f, d));
        AssertPolygon(wedges[1], (0f, 0f), (d, 0f), (100f + d, 100f), (0f, 100f));
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_CoverBeyondBounds_ExtendsTheWedgesAlongTheCornerLines()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var cover = new RectangleF(-100f, -100f, 300f, 300f);
        float d = (float)s_overlapOnDiagonal;

        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, cover);

        // The corner lines have slope 1 through the corners of F, so the left wedge reaches x = -100 at y = -100 and y = 200.
        AssertPolygon(wedges[0], (-100f, -100f - d), (40f, 40f - d), (40f, 60f + d), (-100f, 200f + d));
        AssertPolygon(wedges[2], (-100f - d, -100f), (200f + d, -100f), (60f + d, 40f), (40f - d, 40f));
        // The axis stays between F and B.
        AssertAxis(wedges[0], 40f, 50f, 0f, 50f);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_CoverInsideBounds_DoesNotShrinkTheWedges()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        var cover = new RectangleF(30f, 30f, 10f, 10f);

        IReadOnlyList<RectGradientWedge> small = RectGradientDecomposition.Decompose(focus, bounds, cover);
        IReadOnlyList<RectGradientWedge> full = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        for (int i = 0; i < full.Count; i++)
        {
            CollectionAssert.AreEqual(full[i].Polygon.ToArray(), small[i].Polygon.ToArray());
        }
    }

    [TestMethod]
    [Requirement("RR-PDF-003")]
    public void Decompose_Overlap_ReachesFiftyThousandthsPastTheDiagonalOnly()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var focus = new RectangleF(40f, 40f, 20f, 20f);
        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, bounds);
        RectGradientWedge left = wedges[0];
        RectGradientWedge top = wedges[2];

        // The diagonal is y = x above the left wedge. Points at a perpendicular distance of 0.04 and 0.06 beyond it, at x = 20.
        double along = 0.04 / Math.Sqrt(2d);
        double beyond = 0.06 / Math.Sqrt(2d);

        Assert.IsTrue(Contains(left, 20d + along, 20d - along));
        Assert.IsFalse(Contains(left, 20d + beyond, 20d - beyond));
        Assert.IsTrue(Contains(top, 20d - along, 20d + along));
        Assert.IsFalse(Contains(top, 20d - beyond, 20d + beyond));
        Assert.AreEqual(0.05f, RectGradientDecomposition.OverlapPoints);
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_FocusOutsideBounds_IsClampedToTheBounds()
    {
        var bounds = new RectangleF(0f, 0f, 100f, 100f);
        var outside = new RectangleF(-50f, 40f, 90f, 20f);
        var clamped = new RectangleF(0f, 40f, 40f, 20f);

        IReadOnlyList<RectGradientWedge> a = RectGradientDecomposition.Decompose(outside, bounds, bounds);
        IReadOnlyList<RectGradientWedge> b = RectGradientDecomposition.Decompose(clamped, bounds, bounds);

        Assert.AreEqual(b.Count, a.Count);
        for (int i = 0; i < a.Count; i++)
        {
            Assert.AreEqual(b[i].Side, a[i].Side);
            CollectionAssert.AreEqual(b[i].Polygon.ToArray(), a[i].Polygon.ToArray());
            Assert.AreEqual(b[i].AxisStart, a[i].AxisStart);
            Assert.AreEqual(b[i].AxisEnd, a[i].AxisEnd);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_InvalidRectangles_Throw()
    {
        var good = new RectangleF(0f, 0f, 10f, 10f);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradientDecomposition.Decompose(new RectangleF(float.NaN, 0f, 1f, 1f), good, good));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradientDecomposition.Decompose(good, new RectangleF(0f, 0f, -1f, 1f), good));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RectGradientDecomposition.Decompose(good, good, new RectangleF(0f, 0f, float.PositiveInfinity, 1f)));
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    public void Decompose_RepeatedCall_GivesTheSameResult()
    {
        var bounds = new RectangleF(5f, 6f, 300f, 200f);
        var focus = new RectangleF(65f, 56f, 100f, 70f);

        IReadOnlyList<RectGradientWedge> first = RectGradientDecomposition.Decompose(focus, bounds, bounds);
        IReadOnlyList<RectGradientWedge> second = RectGradientDecomposition.Decompose(focus, bounds, bounds);

        Assert.AreEqual(first.Count, second.Count);
        for (int i = 0; i < first.Count; i++)
        {
            CollectionAssert.AreEqual(first[i].Polygon.ToArray(), second[i].Polygon.ToArray());
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-117")]
    [Requirement("RR-PDF-003")]
    [DataRow(0f, 0f, 300f, 200f, 60f, 50f, 100f, 70f, 0f, 0f, 300f, 200f, DisplayName = "off-centre focus")]
    [DataRow(0f, 0f, 300f, 200f, 100f, 80f, 100f, 40f, 0f, 0f, 300f, 200f, DisplayName = "centred focus")]
    [DataRow(0f, 0f, 300f, 200f, 150f, 100f, 0f, 0f, 0f, 0f, 300f, 200f, DisplayName = "point focus")]
    [DataRow(0f, 0f, 300f, 200f, 100f, 100f, 100f, 0f, 0f, 0f, 300f, 200f, DisplayName = "line focus")]
    [DataRow(0f, 0f, 300f, 200f, 100f, 70f, 100f, 60f, -150f, -100f, 600f, 400f, DisplayName = "cover larger than bounds")]
    [DataRow(10f, 20f, 300f, 200f, 110f, 90f, 90f, 60f, 10f, 20f, 300f, 200f, DisplayName = "bounds off the origin")]
    public void FourAxialFills_MatchTheDirectMaxNormEvaluation(
        float boundsX,
        float boundsY,
        float boundsWidth,
        float boundsHeight,
        float focusX,
        float focusY,
        float focusWidth,
        float focusHeight,
        float coverX,
        float coverY,
        float coverWidth,
        float coverHeight)
    {
        var bounds = new RectangleF(boundsX, boundsY, boundsWidth, boundsHeight);
        var focus = new RectangleF(focusX, focusY, focusWidth, focusHeight);
        var cover = new RectangleF(coverX, coverY, coverWidth, coverHeight);
        IReadOnlyList<RectGradientWedge> wedges = RectGradientDecomposition.Decompose(focus, bounds, cover);

        int checkedPixels = 0;
        double worst = 0d;
        for (double y = cover.Top + 0.5d; y < cover.Bottom; y += 1d)
        {
            for (double x = cover.Left + 0.5d; x < cover.Right; x += 1d)
            {
                double expected = MaxNorm(focus, bounds, x, y);
                double? actual = Painted(wedges, focus, x, y);
                Assert.IsNotNull(actual, $"No wedge covers ({x}, {y}).");
                double difference = Math.Abs(expected - actual.Value) * 255d;
                worst = Math.Max(worst, difference);
                checkedPixels++;
            }
        }

        Assert.IsGreaterThan(10_000, checkedPixels);
        Assert.IsLessThanOrEqualTo(1d, worst, $"Largest deviation {worst}/255.");
    }

    // The direct evaluation of spec 25 section 6.5: per-axis normalized distances, a zero denominator gives 1, clamped.
    private static double MaxNorm(RectangleF focus, RectangleF bounds, double x, double y)
    {
        double tx = Axis(x, focus.Left, focus.Right, bounds.Left, bounds.Right);
        double ty = Axis(y, focus.Top, focus.Bottom, bounds.Top, bounds.Bottom);
        return Math.Clamp(Math.Max(tx, ty), 0d, 1d);
    }

    private static double Axis(double value, double focusLow, double focusHigh, double boundsLow, double boundsHigh)
    {
        if (value < focusLow)
        {
            double denominator = focusLow - boundsLow;
            return denominator == 0d ? 1d : (focusLow - value) / denominator;
        }

        if (value > focusHigh)
        {
            double denominator = boundsHigh - focusHigh;
            return denominator == 0d ? 1d : (value - focusHigh) / denominator;
        }

        return 0d;
    }

    // Paints like a vector backend: the focus rectangle with t = 0, then each wedge in order with a padded axial shading;
    // the later wedge wins where wedges overlap.
    private static double? Painted(IReadOnlyList<RectGradientWedge> wedges, RectangleF focus, double x, double y)
    {
        double? result = null;
        if (x >= focus.Left && x <= focus.Right && y >= focus.Top && y <= focus.Bottom)
        {
            result = 0d;
        }

        foreach (RectGradientWedge wedge in wedges)
        {
            if (!Contains(wedge, x, y))
            {
                continue;
            }

            double ax = wedge.AxisEnd.X - wedge.AxisStart.X;
            double ay = wedge.AxisEnd.Y - wedge.AxisStart.Y;
            double t = (((x - wedge.AxisStart.X) * ax) + ((y - wedge.AxisStart.Y) * ay)) / ((ax * ax) + (ay * ay));
            result = Math.Clamp(t, 0d, 1d);
        }

        return result;
    }

    // Even-odd ray test, independent of the decomposition.
    private static bool Contains(RectGradientWedge wedge, double x, double y)
    {
        IReadOnlyList<PointF> polygon = wedge.Polygon;
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            double xi = polygon[i].X;
            double yi = polygon[i].Y;
            double xj = polygon[j].X;
            double yj = polygon[j].Y;
            if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi) / (yj - yi)) + xi)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static void AssertAxis(RectGradientWedge wedge, float startX, float startY, float endX, float endY)
    {
        Assert.AreEqual(startX, wedge.AxisStart.X, Tolerance, $"{wedge.Side} axis start x");
        Assert.AreEqual(startY, wedge.AxisStart.Y, Tolerance, $"{wedge.Side} axis start y");
        Assert.AreEqual(endX, wedge.AxisEnd.X, Tolerance, $"{wedge.Side} axis end x");
        Assert.AreEqual(endY, wedge.AxisEnd.Y, Tolerance, $"{wedge.Side} axis end y");
    }

    private static void AssertPolygon(RectGradientWedge wedge, params (float X, float Y)[] expected)
    {
        Assert.AreEqual(expected.Length, wedge.Polygon.Count, $"{wedge.Side} vertex count");
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].X, wedge.Polygon[i].X, Tolerance, $"{wedge.Side} vertex {i} x");
            Assert.AreEqual(expected[i].Y, wedge.Polygon[i].Y, Tolerance, $"{wedge.Side} vertex {i} y");
        }
    }
}
