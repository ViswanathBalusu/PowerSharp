// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-029")]
[Requirement("FR-DLS-028")]
[Requirement("NFR-DLS-003")]
public sealed class HitTesterTests
{
    private const float Tolerance = 0.1f;

    // ---- Fill ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Star_CenterIsInsideForNonZeroAndOutsideForEvenOdd()
    {
        Path star = Star(100f);

        // The inner pentagon is wound twice; the five tips once.
        Assert.IsTrue(HitTester.ContainsPoint(star, Vector2.Zero, FillRule.NonZero, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(star, Vector2.Zero, FillRule.EvenOdd, Tolerance));

        for (int k = 0; k < 5; k++)
        {
            double angle = 2.0 * Math.PI * k / 5.0;
            var tip = new Vector2((float)(90.0 * Math.Sin(angle)), (float)(-90.0 * Math.Cos(angle)));
            Assert.IsTrue(HitTester.ContainsPoint(star, tip, FillRule.NonZero, Tolerance), $"tip {k}");
            Assert.IsTrue(HitTester.ContainsPoint(star, tip, FillRule.EvenOdd, Tolerance), $"tip {k}");

            // Between two tips, outside the star at radius 60 (the star's concave vertices are at radius about 38).
            double between = angle + (Math.PI / 5.0);
            var notch = new Vector2((float)(60.0 * Math.Sin(between)), (float)(-60.0 * Math.Cos(between)));
            Assert.IsFalse(HitTester.ContainsPoint(star, notch, FillRule.NonZero, Tolerance), $"notch {k}");
            Assert.IsFalse(HitTester.ContainsPoint(star, notch, FillRule.EvenOdd, Tolerance), $"notch {k}");
        }
    }

    [TestMethod]
    public void Star_RandomPointsMatchABruteForceWindingCount()
    {
        Path star = Star(100f);
        Vector2[] vertices = StarVertices(100f);
        var random = new Random(2907);
        int inside = 0;
        int insideNonZeroOnly = 0;
        int checkedPoints = 0;
        for (int i = 0; i < 6000; i++)
        {
            var point = new Vector2((float)((random.NextDouble() * 260.0) - 130.0), (float)((random.NextDouble() * 260.0) - 130.0));
            if (DistanceToPolygon(vertices, point) < 0.5)
            {
                continue;
            }

            int winding = WindingByAngles(vertices, point);
            bool nonZero = winding != 0;
            bool evenOdd = (winding & 1) != 0;

            Assert.AreEqual(nonZero, HitTester.ContainsPoint(star, point, FillRule.NonZero, Tolerance), $"{point} nonzero");
            Assert.AreEqual(evenOdd, HitTester.ContainsPoint(star, point, FillRule.EvenOdd, Tolerance), $"{point} evenodd");
            checkedPoints++;
            inside += nonZero ? 1 : 0;
            insideNonZeroOnly += nonZero && !evenOdd ? 1 : 0;
        }

        // The sample covers both rules' differing region and both outcomes.
        Assert.IsTrue(checkedPoints > 5000);
        Assert.IsTrue(inside > 300);
        Assert.IsTrue(insideNonZeroOnly > 30);
    }

    [TestMethod]
    public void NestedRectangles_FollowTheirDirectionUnderNonZero()
    {
        var sameDirection = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 100)).LineTo(new Vector2(0, 100)).Close()
            .MoveTo(new Vector2(25, 25)).LineTo(new Vector2(75, 25)).LineTo(new Vector2(75, 75)).LineTo(new Vector2(25, 75)).Close()
            .ToPath();
        var opposite = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 100)).LineTo(new Vector2(0, 100)).Close()
            .MoveTo(new Vector2(25, 25)).LineTo(new Vector2(25, 75)).LineTo(new Vector2(75, 75)).LineTo(new Vector2(75, 25)).Close()
            .ToPath();
        var hole = new Vector2(50, 50);
        var ring = new Vector2(10, 50);

        Assert.IsTrue(HitTester.ContainsPoint(sameDirection, hole, FillRule.NonZero, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(sameDirection, hole, FillRule.EvenOdd, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(opposite, hole, FillRule.NonZero, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(opposite, hole, FillRule.EvenOdd, Tolerance));
        foreach (Path path in new[] { sameDirection, opposite })
        {
            Assert.IsTrue(HitTester.ContainsPoint(path, ring, FillRule.NonZero, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(path, ring, FillRule.EvenOdd, Tolerance));
            Assert.IsFalse(HitTester.ContainsPoint(path, new Vector2(150, 50), FillRule.NonZero, Tolerance));
        }
    }

    [TestMethod]
    public void PointsOnEdges_HitWithinTheTolerance()
    {
        var rectangle = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 50)).LineTo(new Vector2(0, 50)).Close().ToPath();

        // Exactly on the edges and the corners, for both rules and both winding directions of the edge test.
        foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
        {
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(50, 0), rule, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(100, 25), rule, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(50, 50), rule, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(0, 25), rule, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(0, 0), rule, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(100, 50), rule, Tolerance));

            // Just outside, within the tolerance: a hit; beyond it: a miss.
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(100.09f, 25), rule, Tolerance));
            Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(50, -0.09f), rule, Tolerance));
            Assert.IsFalse(HitTester.ContainsPoint(rectangle, new Vector2(100.2f, 25), rule, Tolerance));
            Assert.IsFalse(HitTester.ContainsPoint(rectangle, new Vector2(50, -0.2f), rule, Tolerance));
            Assert.IsFalse(HitTester.ContainsPoint(rectangle, new Vector2(-0.2f, -0.2f), rule, Tolerance));
        }

        // A larger tolerance is a larger pick radius.
        Assert.IsTrue(HitTester.ContainsPoint(rectangle, new Vector2(103, 25), FillRule.NonZero, 4f));
    }

    [TestMethod]
    public void OpenSubpaths_AreFilledAsIfClosed()
    {
        var open = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 100)).ToPath();

        // The implied closing edge runs from (100,100) back to (0,0): the triangle below the diagonal.
        Assert.IsTrue(HitTester.ContainsPoint(open, new Vector2(80, 20), FillRule.NonZero, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(open, new Vector2(20, 80), FillRule.NonZero, Tolerance));
        Assert.IsTrue(HitTester.ContainsPoint(open, new Vector2(50, 50), FillRule.NonZero, Tolerance));
    }

    [TestMethod]
    public void Curves_AreTestedOnTheirFlattenedOutline()
    {
        Path circle = Circle(50f);

        // The cubic approximation of the circle is within 0.03% of the radius, far below the tolerance.
        Assert.IsTrue(HitTester.ContainsPoint(circle, Vector2.Zero, FillRule.NonZero, Tolerance));
        Assert.IsTrue(HitTester.ContainsPoint(circle, new Vector2(49.5f, 0), FillRule.EvenOdd, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(circle, new Vector2(50.5f, 0), FillRule.EvenOdd, Tolerance));
        double diagonal = 50.0 / Math.Sqrt(2.0);
        Assert.IsTrue(HitTester.ContainsPoint(circle, new Vector2((float)diagonal - 0.5f, (float)diagonal - 0.5f), FillRule.NonZero, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(circle, new Vector2((float)diagonal + 0.5f, (float)diagonal + 0.5f), FillRule.NonZero, Tolerance));

        // A point against a dense reference polygon of the same circle.
        var random = new Random(2908);
        for (int i = 0; i < 2000; i++)
        {
            var point = new Vector2((float)((random.NextDouble() * 140.0) - 70.0), (float)((random.NextDouble() * 140.0) - 70.0));
            double radius = Math.Sqrt((point.X * (double)point.X) + (point.Y * (double)point.Y));
            if (Math.Abs(radius - 50.0) < 0.3)
            {
                continue;
            }

            Assert.AreEqual(radius < 50.0, HitTester.ContainsPoint(circle, point, FillRule.NonZero, Tolerance), $"{point}");
        }
    }

    [TestMethod]
    public void DegenerateInputs_AreHandled()
    {
        Assert.IsFalse(HitTester.ContainsPoint(Path.Empty, Vector2.Zero, FillRule.NonZero, Tolerance));
        var rectangle = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).LineTo(new Vector2(0, 10)).Close().ToPath();
        Assert.IsFalse(HitTester.ContainsPoint(rectangle, new Vector2(float.NaN, 5), FillRule.NonZero, Tolerance));
        Assert.IsFalse(HitTester.ContainsPoint(rectangle, new Vector2(5, float.PositiveInfinity), FillRule.NonZero, Tolerance));

        // A zero-length subpath fills nothing.
        var dot = new PathBuilder().MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 5)).ToPath();
        Assert.IsFalse(HitTester.ContainsPoint(dot, new Vector2(5, 5), FillRule.NonZero, Tolerance));
    }

    [TestMethod]
    public void InvalidArguments_AreRejected()
    {
        var rectangle = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).LineTo(new Vector2(10, 10)).Close().ToPath();
        var style = new StrokeStyle(2f);

        Assert.ThrowsExactly<ArgumentNullException>(() => HitTester.ContainsPoint(null!, Vector2.Zero, FillRule.NonZero, Tolerance));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HitTester.ContainsPoint(rectangle, Vector2.Zero, (FillRule)7, Tolerance));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HitTester.ContainsPoint(rectangle, Vector2.Zero, FillRule.NonZero, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HitTester.ContainsPoint(rectangle, Vector2.Zero, FillRule.NonZero, float.NaN));
        Assert.ThrowsExactly<ArgumentNullException>(() => HitTester.IsOnStroke(null!, style, Vector2.Zero, Tolerance));
        Assert.ThrowsExactly<ArgumentNullException>(() => HitTester.IsOnStroke(rectangle, null!, Vector2.Zero, Tolerance));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HitTester.IsOnStroke(rectangle, style, Vector2.Zero, -1f));
        Assert.ThrowsExactly<ArgumentNullException>(() => Hairline.IsHairline(null!));
    }

    // ---- Stroke -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void IsOnStroke_MeasuresDistanceToTheCenterline()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).ToPath();
        var style = new StrokeStyle(10f);

        Assert.IsTrue(HitTester.IsOnStroke(line, style, new Vector2(50, 0), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(line, style, new Vector2(50, 5), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(line, style, new Vector2(50, -5), Tolerance));

        // Half the width plus the tolerance is the limit.
        Assert.IsTrue(HitTester.IsOnStroke(line, style, new Vector2(50, 5.09f), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(line, style, new Vector2(50, -5.09f), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(line, style, new Vector2(50, 5.2f), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(line, style, new Vector2(50, -5.2f), Tolerance));

        // The ends are measured as round: 5 beyond the end hits, 5.2 does not.
        Assert.IsTrue(HitTester.IsOnStroke(line, style, new Vector2(105, 0), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(line, style, new Vector2(105.2f, 0), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(line, style, new Vector2(-6, 0), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(line, style, new Vector2(float.NaN, 0), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(Path.Empty, style, new Vector2(0, 0), Tolerance));
    }

    [TestMethod]
    public void IsOnStroke_NearAMiterJoin()
    {
        var corner = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(50, 0)).LineTo(new Vector2(50, 50)).ToPath();
        var style = new StrokeStyle(10f, join: StrokeJoin.Miter);

        // Inside the outer corner and on both arms.
        Assert.IsTrue(HitTester.IsOnStroke(corner, style, new Vector2(53, -3), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(corner, style, new Vector2(54.5f, 20), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(corner, style, new Vector2(20, -4.5f), Tolerance));

        // The inner side of the join.
        Assert.IsTrue(HitTester.IsOnStroke(corner, style, new Vector2(46, 4), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(corner, style, new Vector2(40, 10), Tolerance));

        // The test treats the join as round, so the tip of the miter at (55, -5), 7.07 from the vertex, is not hit.
        Assert.IsFalse(HitTester.IsOnStroke(corner, style, new Vector2(55, -5), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(corner, style, new Vector2(54.9f, -4.9f), Tolerance));
    }

    [TestMethod]
    public void IsOnStroke_ClosedSubpathsIncludeTheClosingSegment()
    {
        var triangle = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 100)).Close().ToPath();
        var open = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).LineTo(new Vector2(100, 100)).ToPath();
        var style = new StrokeStyle(2f);
        var onClosing = new Vector2(50, 50);

        Assert.IsTrue(HitTester.IsOnStroke(triangle, style, onClosing, Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(open, style, onClosing, Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(triangle, style, new Vector2(50.7f, 50), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(triangle, style, new Vector2(52, 50), Tolerance));

        // The interior is not on the stroke.
        Assert.IsFalse(HitTester.IsOnStroke(triangle, style, new Vector2(80, 20), Tolerance));
    }

    [TestMethod]
    public void IsOnStroke_Curves_AreMeasuredOnTheFlattenedCenterline()
    {
        Path circle = Circle(50f);
        var style = new StrokeStyle(4f);

        Assert.IsTrue(HitTester.IsOnStroke(circle, style, new Vector2(50, 0), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(circle, style, new Vector2(51.9f, 0), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(circle, style, new Vector2(0, -48.1f), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(circle, style, new Vector2(52.5f, 0), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(circle, style, Vector2.Zero, Tolerance));
    }

    [TestMethod]
    public void IsOnStroke_IgnoresTheDashPattern()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).ToPath();
        var dashed = new StrokeStyle(2f, dashArray: [5f, 20f]);

        // x = 15 lies in the first gap [5, 25], and still hits.
        Assert.IsTrue(HitTester.IsOnStroke(line, dashed, new Vector2(15, 0.5f), Tolerance));
    }

    [TestMethod]
    public void IsOnStroke_ZeroLengthSubpathsHitOnlyWithCaps()
    {
        var dot = new PathBuilder().MoveTo(new Vector2(10, 10)).LineTo(new Vector2(10, 10)).ToPath();

        Assert.IsTrue(HitTester.IsOnStroke(dot, new StrokeStyle(10f, StrokeCap.Round), new Vector2(13, 10), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(dot, new StrokeStyle(10f, StrokeCap.Round), new Vector2(16, 10), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(dot, new StrokeStyle(10f, StrokeCap.Square), new Vector2(13, 10), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(dot, new StrokeStyle(10f, StrokeCap.Flat), new Vector2(10, 10), Tolerance));
    }

    // ---- Hairlines ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Hairline_HitUsesTheToleranceAlone()
    {
        var line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(100, 0)).ToPath();
        StrokeStyle hairline = StrokeStyle.Hairline;

        Assert.IsTrue(HitTester.IsOnStroke(line, hairline, new Vector2(50, 0), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(line, hairline, new Vector2(50, 0.09f), Tolerance));
        Assert.IsTrue(HitTester.IsOnStroke(line, hairline, new Vector2(50, -0.09f), Tolerance));
        Assert.IsFalse(HitTester.IsOnStroke(line, hairline, new Vector2(50, 0.2f), Tolerance));

        // A larger tolerance, for example one device pixel converted to user space, widens the pick area.
        Assert.IsTrue(HitTester.IsOnStroke(line, hairline, new Vector2(50, 0.9f), 1f));
    }

    [TestMethod]
    public void Hairline_PolicyHelpers()
    {
        Assert.IsTrue(Hairline.IsHairline(StrokeStyle.Hairline));
        Assert.IsTrue(Hairline.IsHairline(new StrokeStyle(0f, StrokeCap.Round, dashArray: [3f, 3f])));
        Assert.IsFalse(Hairline.IsHairline(new StrokeStyle(0.001f)));
        Assert.AreEqual(1f, Hairline.DeviceWidth);

        // One device pixel in user space is 1 / scale, whatever the rotation.
        Assert.AreEqual(1f, Hairline.UserSpaceWidth(Matrix3x2.Identity), 1e-6f);
        Assert.AreEqual(0.25f, Hairline.UserSpaceWidth(Matrix3x2.CreateScale(4f)), 1e-6f);
        Assert.AreEqual(0.25f, Hairline.UserSpaceWidth(Matrix3x2.CreateScale(4f) * Matrix3x2.CreateRotation(0.7f) * Matrix3x2.CreateTranslation(30, -4)), 1e-6f);
        Assert.AreEqual(0.5f, Hairline.UserSpaceWidth(Matrix3x2.CreateScale(2f, -2f)), 1e-6f);

        // Singular and non-finite matrices fall back to one unit.
        Assert.AreEqual(1f, Hairline.UserSpaceWidth(Matrix3x2.CreateScale(0f, 3f)));
        Assert.AreEqual(1f, Hairline.UserSpaceWidth(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0)));
    }

    // ---- Allocation ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Calls_AllocateNothingAfterWarmUp()
    {
        Path star = Star(100f);
        Path circle = Circle(50f);
        var style = new StrokeStyle(3f);

        for (int i = 0; i < 5; i++)
        {
            HitTester.ContainsPoint(star, new Vector2(3, 4), FillRule.NonZero, Tolerance);
            HitTester.IsOnStroke(circle, style, new Vector2(50, 0), Tolerance);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;
        for (int i = 0; i < 200; i++)
        {
            hits += HitTester.ContainsPoint(star, new Vector2(3, 4), FillRule.NonZero, Tolerance) ? 1 : 0;
            hits += HitTester.IsOnStroke(circle, style, new Vector2(50, 0), Tolerance) ? 1 : 0;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(400, hits);
        Assert.AreEqual(0L, allocated);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    private static Vector2[] StarVertices(float radius)
    {
        var vertices = new Vector2[5];
        for (int k = 0; k < 5; k++)
        {
            double angle = 2.0 * Math.PI * ((2 * k) % 5) / 5.0;
            vertices[k] = new Vector2((float)(radius * Math.Sin(angle)), (float)(-radius * Math.Cos(angle)));
        }

        return vertices;
    }

    private static Path Star(float radius)
    {
        Vector2[] vertices = StarVertices(radius);
        PathBuilder builder = new PathBuilder().MoveTo(vertices[0]);
        for (int k = 1; k < 5; k++)
        {
            builder.LineTo(vertices[k]);
        }

        return builder.Close().ToPath();
    }

    private static Path Circle(float radius)
    {
        float k = radius * 0.5522847498f;
        return new PathBuilder()
            .MoveTo(new Vector2(radius, 0))
            .CubicTo(new Vector2(radius, k), new Vector2(k, radius), new Vector2(0, radius))
            .CubicTo(new Vector2(-k, radius), new Vector2(-radius, k), new Vector2(-radius, 0))
            .CubicTo(new Vector2(-radius, -k), new Vector2(-k, -radius), new Vector2(0, -radius))
            .CubicTo(new Vector2(k, -radius), new Vector2(radius, -k), new Vector2(radius, 0))
            .Close()
            .ToPath();
    }

    // The winding number as the sum of the signed angles the edges subtend at the point, divided by 2 pi.
    private static int WindingByAngles(Vector2[] polygon, Vector2 point)
    {
        double sum = 0;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[(i + 1) % polygon.Length];
            double ax = a.X - (double)point.X;
            double ay = a.Y - (double)point.Y;
            double bx = b.X - (double)point.X;
            double by = b.Y - (double)point.Y;
            sum += Math.Atan2((ax * by) - (ay * bx), (ax * bx) + (ay * by));
        }

        return (int)Math.Round(sum / (2.0 * Math.PI));
    }

    private static double DistanceToPolygon(Vector2[] polygon, Vector2 point)
    {
        double best = double.MaxValue;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[(i + 1) % polygon.Length];
            double dx = (double)b.X - a.X;
            double dy = (double)b.Y - a.Y;
            double t = Math.Clamp((((point.X - (double)a.X) * dx) + ((point.Y - (double)a.Y) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
            double ex = point.X - (a.X + (t * dx));
            double ey = point.Y - (a.Y + (t * dy));
            best = Math.Min(best, Math.Sqrt((ex * ex) + (ey * ey)));
        }

        return best;
    }
}
