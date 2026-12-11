// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-026")]
[Requirement("FR-DLS-021")]
[Requirement("NFR-DLS-003")]
[Requirement("TR-DLS-003")]
public sealed class StrokerTests
{
    private const float Tolerance = 0.1f;

    // ---- Golden outlines worked out by hand ---------------------------------------------------------------------------
    // The outline of an open polyline is its left side (n = (-dy, dx)) forward, the end cap, the right side backward and
    // the start cap.

    [TestMethod]
    public void FlatCap_Line_IsTheRectangle()
    {
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0)), new StrokeStyle(2f, StrokeCap.Flat), Tolerance);

        AssertContours(outline, [[(0, 1), (10, 1), (10, -1), (0, -1)]]);
    }

    [TestMethod]
    public void SquareCap_Line_ExtendsByHalfTheWidth()
    {
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0)), new StrokeStyle(2f, StrokeCap.Square), Tolerance);

        AssertContours(outline, [[(0, 1), (10, 1), (11, 1), (11, -1), (10, -1), (0, -1), (-1, -1), (-1, 1)]]);
    }

    [TestMethod]
    public void RoundCap_Line_IsAHalfCircleOfEightChords()
    {
        // At tolerance 0.1 the caps get 0.05. Bisecting 90 degrees: sagitta 1 - cos 45 = 0.29, 1 - cos 22.5 = 0.076,
        // 1 - cos 11.25 = 0.019, so each quarter circle has 4 chords of 22.5 degrees and each cap 7 points between its ends.
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0)), new StrokeStyle(2f, StrokeCap.Round), Tolerance);

        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);
        Assert.HasCount(1, contours);
        (double X, double Y)[] contour = contours[0];
        Assert.HasCount(18, contour);
        Assert.AreEqual((0.0, 1.0), contour[0]);
        Assert.AreEqual((10.0, 1.0), contour[1]);
        for (int i = 0; i <= 8; i++)
        {
            // End cap: from angle 90 degrees (the left side, +y) down to -90 degrees through 0 (the +x direction).
            double angle = (90.0 - (22.5 * i)) * Math.PI / 180.0;
            AssertClose(10 + Math.Cos(angle), contour[1 + i].X, 1e-6);
            AssertClose(Math.Sin(angle), contour[1 + i].Y, 1e-6);
        }

        Assert.AreEqual((0.0, -1.0), contour[10]);
        for (int i = 0; i < 8; i++)
        {
            double angle = (-90.0 - (22.5 * i)) * Math.PI / 180.0;
            AssertClose(Math.Cos(angle), contour[10 + i].X, 1e-6);
            AssertClose(Math.Sin(angle), contour[10 + i].Y, 1e-6);
        }
    }

    [TestMethod]
    public void MiterJoin_RightAngle_HasTheTipAndTheInnerIntersection()
    {
        // (0,0) -> (10,0) -> (10,10) turns towards +y, so the left side (+y) is inside: it passes through the intersection
        // (9,1) of the inner offsets. The right side gets the miter tip (11,-1).
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0), (10, 10)), new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Miter), Tolerance);

        AssertContours(outline, [[(0, 1), (9, 1), (9, 10), (11, 10), (11, 0), (11, -1), (10, -1), (0, -1)]]);
    }

    [TestMethod]
    public void BevelJoin_RightAngle_CutsTheCorner()
    {
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0), (10, 10)), new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Bevel), Tolerance);

        AssertContours(outline, [[(0, 1), (9, 1), (9, 10), (11, 10), (11, 0), (10, -1), (0, -1)]]);
    }

    [TestMethod]
    public void RoundJoin_RightAngle_IsAQuarterCircleOfRadiusHalfTheWidth()
    {
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0), (10, 10)), new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Round), Tolerance);

        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);
        Assert.HasCount(1, contours);
        (double X, double Y)[] contour = contours[0];

        // (0,1), the inner intersection (9,1), (9,10); then (11,10), (11,0), three arc points, (10,-1) and (0,-1).
        Assert.HasCount(10, contour);
        Assert.AreEqual((9.0, 1.0), contour[1]);
        Assert.AreEqual((11.0, 10.0), contour[3]);

        // The join: from (11,0) (angle 0) to (10,-1) (angle -90 degrees) in four chords of 22.5 degrees, radius 1.
        for (int i = 0; i <= 4; i++)
        {
            double angle = -22.5 * i * Math.PI / 180.0;
            AssertClose(10 + Math.Cos(angle), contour[4 + i].X, 1e-6);
            AssertClose(Math.Sin(angle), contour[4 + i].Y, 1e-6);
            AssertClose(1.0, Math.Sqrt(Math.Pow(contour[4 + i].X - 10, 2) + Math.Pow(contour[4 + i].Y, 2)), 1e-6);
        }

        Assert.AreEqual((0.0, -1.0), contour[9]);
    }

    [TestMethod]
    public void ClosedRectangle_HasTwoContoursAndNoCaps()
    {
        Path square = Polyline(true, (0, 0), (10, 0), (10, 10), (0, 10));

        Path outline = Stroker.Stroke(square, new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Miter), Tolerance);

        // The left side runs inside (every turn is towards +y then -x ...): the inner square through the intersections.
        // The right side, walked backwards, is the outer square with a miter tip at every corner, starting at (0,10).
        AssertContours(
            outline,
            [
                [(1, 1), (9, 1), (9, 9), (1, 9)],
                [(-1, 10), (-1, 11), (0, 11), (10, 11), (11, 11), (11, 10), (11, 0), (11, -1), (10, -1), (0, -1), (-1, -1), (-1, 0)],
            ]);
    }

    [TestMethod]
    public void ClosedRectangle_WindsOnceInTheBandAndZeroInTheHole()
    {
        Path outline = Stroker.Stroke(Polyline(true, (0, 0), (10, 0), (10, 10), (0, 10)), new StrokeStyle(2f), Tolerance);
        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);

        Assert.AreNotEqual(0, StrokeReference.Winding(contours, 0.5, 5));
        Assert.AreNotEqual(0, StrokeReference.Winding(contours, 10.9, 10.9));
        Assert.AreEqual(0, StrokeReference.Winding(contours, 5, 5));
        Assert.AreEqual(0, StrokeReference.Winding(contours, 11.1, 5));
    }

    // ---- Miter limit ------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(10f)]
    [DataRow(4f)]
    [DataRow(1.5f)]
    public void MiterLimit_SwitchesToBevelJustPastTheLimitAngle(float limit)
    {
        // The angle θ between the segments where 1/sin(θ/2) equals the limit.
        double limitAngle = 2 * Math.Asin(1 / limit);
        foreach ((double factor, bool miter) in new[] { (1.002, true), (0.998, false) })
        {
            double theta = limitAngle * factor;
            Path path = Wedge(theta, 50, out (double X, double Y) bisector);
            Path outline = Stroker.Stroke(path, new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Miter, limit), Tolerance);

            // The farthest reach of the outline beyond the vertex along the outer bisector.
            double reach = double.NegativeInfinity;
            foreach (Vector2 p in outline.Points)
            {
                reach = Math.Max(reach, (p.X * bisector.X) + (p.Y * bisector.Y));
            }

            if (miter)
            {
                AssertClose(1 / Math.Sin(theta / 2), reach, 1e-3);
            }
            else
            {
                Assert.IsTrue(reach <= 1.0 + 1e-6, $"θ = {theta}: reach {reach} beyond a bevel");
            }
        }
    }

    [TestMethod]
    public void MiterJoin_ReversalFallsBackToBevel()
    {
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0), (0, 0)), new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Miter), Tolerance);

        foreach (Vector2 p in outline.Points)
        {
            Assert.IsTrue(p.X <= 10f, $"point {p} beyond the reversal");
        }
    }

    // ---- Zero-length subpaths -----------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ZeroLength_SquareCap_IsAnAxisAlignedSquare(bool closed)
    {
        Path outline = Stroker.Stroke(Dot(closed), new StrokeStyle(2f, StrokeCap.Square), Tolerance);

        AssertContours(outline, [[(6, 6), (6, 4), (4, 4), (4, 6)]]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ZeroLength_RoundCap_IsACircle(bool closed)
    {
        Path outline = Stroker.Stroke(Dot(closed), new StrokeStyle(2f, StrokeCap.Round), Tolerance);

        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);
        Assert.HasCount(1, contours);
        Assert.HasCount(16, contours[0]);
        Assert.AreEqual((6.0, 5.0), contours[0][0]);
        foreach ((double x, double y) in contours[0])
        {
            AssertClose(1.0, Math.Sqrt(((x - 5) * (x - 5)) + ((y - 5) * (y - 5))), 1e-6);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ZeroLength_FlatCap_DrawsNothing(bool closed)
    {
        Path outline = Stroker.Stroke(Dot(closed), new StrokeStyle(2f, StrokeCap.Flat), Tolerance);

        Assert.AreSame(Path.Empty, outline);
    }

    [TestMethod]
    [DataRow(StrokeCap.Round)]
    [DataRow(StrokeCap.Square)]
    public void ZeroLength_OverlappingAnotherStroke_WindsTheSameWay(StrokeCap cap)
    {
        // A dot on a line, a dot on the outside of a closed square, and a dot on its inside: with a contour wound the other
        // way the overlap would cancel to winding 0 under the non-zero rule.
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0))
            .MoveTo(new Vector2(5, 0)).LineTo(new Vector2(5, 0))
            .MoveTo(new Vector2(20, 0)).LineTo(new Vector2(30, 0)).LineTo(new Vector2(30, 10)).LineTo(new Vector2(20, 10)).Close()
            .MoveTo(new Vector2(25, 0)).Close()
            .MoveTo(new Vector2(20, 5)).Close()
            .ToPath();

        List<(double X, double Y)[]> contours = StrokeReference.Contours(Stroker.Stroke(path, new StrokeStyle(2f, cap), Tolerance));

        Assert.AreNotEqual(0, StrokeReference.Winding(contours, 5.2, 0.3));
        Assert.AreNotEqual(0, StrokeReference.Winding(contours, 25.2, 0.3));
        Assert.AreNotEqual(0, StrokeReference.Winding(contours, 20.3, 5.2));
        Assert.AreNotEqual(0, StrokeReference.Winding(contours, 25.2, -0.3));
    }

    [TestMethod]
    public void RepeatedPoints_AreIgnored()
    {
        Path withRepeats = Polyline(false, (0, 0), (0, 0), (10, 0), (10, 0), (10, 10), (10, 10));
        Path plain = Polyline(false, (0, 0), (10, 0), (10, 10));
        var style = new StrokeStyle(2f, StrokeCap.Square, StrokeJoin.Miter);

        Assert.AreEqual(Stroker.Stroke(plain, style, Tolerance), Stroker.Stroke(withRepeats, style, Tolerance));
    }

    // ---- Curves -------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(StrokeJoin.Miter, 10f, 2f)]
    [DataRow(StrokeJoin.Bevel, 10f, 6f)]
    [DataRow(StrokeJoin.Miter, 5f, 30f)]
    [DataRow(StrokeJoin.Bevel, 5f, 30f)]
    public void Circle_OutlineIsTheOffsetCurveWithinTheTolerance(StrokeJoin join, float radius, float width)
    {
        // A circle of four cubic arcs has no corner: vertices inside the curves and the tangent-continuous boundaries get
        // round joins, so even a stroke much wider than the radius has no miter spikes or bevel facets.
        var circle = new PathBuilder().ArcTo(new Vector2(50, 50), new Vector2(radius, radius), 0f, 0f, 2f * MathF.PI).Close().ToPath();

        Path outline = Stroker.Stroke(circle, new StrokeStyle(width, StrokeCap.Flat, join), Tolerance);

        double outer = radius + (width / 2.0);
        double inner = radius - (width / 2.0);
        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);
        Assert.HasCount(2, contours);
        double slack = Tolerance + (radius * 3e-4);
        foreach ((double x, double y) in contours[1])
        {
            AssertClose(outer, Math.Sqrt(((x - 50) * (x - 50)) + ((y - 50) * (y - 50))), slack);
        }

        foreach ((double x, double y) in contours[0])
        {
            double r = Math.Sqrt(((x - 50) * (x - 50)) + ((y - 50) * (y - 50)));
            if (inner > 0)
            {
                AssertClose(inner, r, slack);
            }
            else
            {
                Assert.IsTrue(r <= outer + slack, $"inner contour point at radius {r}");
            }
        }

        CheckOutline(circle, Matrix3x2.Identity, new StrokeStyle(width, StrokeCap.Flat, join), Tolerance, samplesPerCurve: 512, randomSamples: 3000, seed: 3);
    }

    // ---- Transforms ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NonUniformScale_GivesTheEllipticalPen()
    {
        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0)), new StrokeStyle(2f), Matrix3x2.CreateScale(1f, 3f), Tolerance);

        AssertContours(outline, [[(0, 3), (10, 3), (10, -3), (0, -3)]]);
    }

    [TestMethod]
    public void Transform_MatchesTheTransformedUserSpaceOutline()
    {
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(10, 20), new Vector2(30, -10), new Vector2(40, 10)).LineTo(new Vector2(20, 30)).ToPath();
        var style = new StrokeStyle(3f, StrokeCap.Round, StrokeJoin.Round);
        Matrix3x2 rotation = Matrix3x2.CreateRotation(0.7f) * Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(5, 7);

        // Scale 2 with tolerance 0.2 is tolerance 0.1 in user space, so the user-space geometry is the same.
        Path transformed = Stroker.Stroke(path, style, rotation, 2 * Tolerance);
        Path user = Stroker.Stroke(path, style, Tolerance);

        Assert.AreEqual(user.PointCount, transformed.PointCount);
        for (int i = 0; i < user.PointCount; i++)
        {
            var expected = Vector2.Transform(user.Points[i], rotation);
            AssertClose(expected.X, transformed.Points[i].X, 1e-3);
            AssertClose(expected.Y, transformed.Points[i].Y, 1e-3);
        }
    }

    // ---- Dashes -------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(StrokeCap.Flat, true, new[] { 0.0, 6, 10, 16, 20, 26 })]
    [DataRow(StrokeCap.Square, true, new[] { -1.0, 7, 9, 17, 19, 27 })]
    [DataRow(StrokeCap.Square, false, new[] { -1.0, 6, 10, 16, 20, 26 })]
    public void Dashes_OnALine_HaveTheirLengthsAndCaps(StrokeCap cap, bool capsOnDashes, double[] extents)
    {
        var style = new StrokeStyle(2f, cap, dashArray: [6f, 4f], capsOnDashes: capsOnDashes);

        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (30, 0)), style, Tolerance);

        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);
        Assert.HasCount(3, contours);
        for (int i = 0; i < 3; i++)
        {
            double minX = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            foreach ((double x, double y) in contours[i])
            {
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                Assert.AreEqual(1.0, Math.Abs(y), 1e-6);
            }

            AssertClose(extents[2 * i], minX, 1e-5);
            AssertClose(extents[(2 * i) + 1], maxX, 1e-5);
        }
    }

    [TestMethod]
    public void Dash_SpanningACorner_IsJoined()
    {
        // The dash [8, 2] covers (6,0) -> (10,0) -> (10,4) around the corner at (10,0): its miter tip is (11,-1).
        var style = new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Miter, dashArray: [8f, 2f], dashOffset: -6f);

        Path outline = Stroker.Stroke(Polyline(false, (0, 0), (10, 0), (10, 10)), style, Tolerance);

        CollectionAssert.Contains(outline.Points.ToArray(), new Vector2(11, -1));
    }

    // ---- Property tests against the independent reference ---------------------------------------------------------------

    [TestMethod]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Square)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Round)]
    [DataRow(StrokeJoin.Round, StrokeCap.Flat)]
    [DataRow(StrokeJoin.Round, StrokeCap.Square)]
    [DataRow(StrokeJoin.Round, StrokeCap.Round)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Flat)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Square)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Round)]
    public void SeededRandomPaths_OutlineMatchesTheReference(StrokeJoin join, StrokeCap cap)
    {
        var random = new Random(7000 + (10 * (int)join) + (int)cap);
        for (int i = 0; i < 6; i++)
        {
            Path path = PathSampling.RandomPath(random, 40);
            float width = (float)(0.5 + (random.NextDouble() * 14));
            float limit = (float)(1 + (random.NextDouble() * 9));
            var style = new StrokeStyle(width, cap, join, limit);
            Matrix3x2 transform = i % 2 == 0 ? Matrix3x2.Identity : PathSampling.RandomMatrix(random);
            float tolerance = i % 3 == 0 ? 0.1f : 0.25f;

            CheckOutline(path, transform, style, tolerance, samplesPerCurve: 192, randomSamples: 1500, seed: random.Next());
        }
    }

    [TestMethod]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat, true)]
    [DataRow(StrokeJoin.Round, StrokeCap.Round, true)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Square, true)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Square, false)]
    [DataRow(StrokeJoin.Round, StrokeCap.Round, false)]
    public void SeededRandomDashedPaths_OutlineMatchesTheReference(StrokeJoin join, StrokeCap cap, bool capsOnDashes)
    {
        var random = new Random(8000 + (10 * (int)join) + (int)cap + (capsOnDashes ? 100 : 0));
        for (int i = 0; i < 5; i++)
        {
            Path path = PathSampling.RandomPath(random, 40);
            float width = (float)(0.5 + (random.NextDouble() * 6));
            // Dashes longer than the width, so that some sample points lie away from their ends.
            float dash = (float)((2 * width) + 1 + (random.NextDouble() * 15));
            float gap = (float)(1 + (random.NextDouble() * 10));
            var style = new StrokeStyle(width, cap, join, 4f, [dash, gap], (float)(random.NextDouble() * 20), capsOnDashes);
            Matrix3x2 transform = i % 2 == 0 ? Matrix3x2.Identity : PathSampling.RandomMatrix(random);

            CheckOutline(path, transform, style, 0.2f, samplesPerCurve: 0, randomSamples: 1500, seed: random.Next());
        }
    }

    [TestMethod]
    public void SelfOverlappingShapes_FillWithNonZero()
    {
        // A figure eight, a reversal, a spike much shorter than the width and a star crossing itself.
        Path[] paths =
        [
            new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(40, 40), new Vector2(40, -40), new Vector2(0, 0)).ToPath(),
            Polyline(false, (0, 0), (20, 0), (5, 0.5f)),
            Polyline(false, (0, 0), (20, 0), (20.5f, 1), (21, 0), (40, 0)),
            Polyline(true, (0, -20), (12, 16), (-19, -6), (19, -6), (-12, 16)),
        ];
        int seed = 11;
        foreach (Path path in paths)
        {
            foreach (StrokeJoin join in new[] { StrokeJoin.Miter, StrokeJoin.Round, StrokeJoin.Bevel })
            {
                CheckOutline(path, Matrix3x2.Identity, new StrokeStyle(6f, StrokeCap.Square, join), Tolerance, samplesPerCurve: 512, randomSamples: 2000, seed: seed++);
            }
        }
    }

    [TestMethod]
    public void ShortSegments_InnerSideGoesThroughTheVertex()
    {
        // Segments of 0.3 with half-width 1: the inner offsets cross beyond the segments, so the inner side pivots through
        // the vertex (0,0). Cutting straight from (0,1) to (-1,0) instead would add the triangle between them, which here
        // lies outside both segment rectangles: (-0.4, 0.4) is beyond the start (x < -0.3) and beyond the end (y > 0.3).
        Path corner = Polyline(false, (-0.3f, 0), (0, 0), (0, 0.3f));
        List<(double X, double Y)[]> flat = StrokeReference.Contours(Stroker.Stroke(corner, new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Bevel), Tolerance));

        Assert.AreEqual(0, StrokeReference.Winding(flat, -0.4, 0.4));
        Assert.AreNotEqual(0, StrokeReference.Winding(flat, -0.2, 0.2));
        Assert.AreNotEqual(0, StrokeReference.Winding(flat, -0.1, -0.9));

        // A staircase of unit steps under a stroke ten times wider, for every join with round caps.
        Path stairs = Polyline(false, (0, 0), (1, 0), (1, 1), (2, 1), (2, 2), (3, 2), (3, 3), (2.5f, 3.5f), (1, 3));
        int seed = 31;
        foreach (StrokeJoin join in new[] { StrokeJoin.Miter, StrokeJoin.Round, StrokeJoin.Bevel })
        {
            CheckOutline(stairs, Matrix3x2.Identity, new StrokeStyle(10f, StrokeCap.Round, join), Tolerance, samplesPerCurve: 1, randomSamples: 3000, seed: seed++);
        }
    }

    // ---- Polyline overloads, determinism, allocation and validation ----------------------------------------------------

    [TestMethod]
    public void StrokePolylines_OfALinePath_EqualsStroke()
    {
        Path path = Polyline(true, (0, 0), (10, 0), (12, 7), (3, 9));
        var style = new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Miter);
        var flat = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, Tolerance, flat, subpaths);
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();

        Stroker.StrokePolylines(flat.WrittenSpan, subpaths.WrittenSpan, style, Matrix3x2.Identity, Tolerance, points, contours);

        Path expected = Stroker.Stroke(path, style, Tolerance);
        CollectionAssert.AreEqual(expected.Points.ToArray(), points.WrittenSpan.ToArray());
        Assert.AreEqual(expected.SubpathCount, contours.WrittenCount);
        foreach (FlatSubpath contour in contours.WrittenSpan)
        {
            Assert.IsTrue(contour.IsClosed);
            Assert.IsGreaterThanOrEqualTo(3, contour.Count);
        }
    }

    [TestMethod]
    public void StrokeDashes_OfTheDasherOutput_EqualsStrokeOfADashedLinePath()
    {
        Path path = Polyline(false, (0, 0), (30, 0), (30, 20));
        var style = new StrokeStyle(2f, StrokeCap.Square, StrokeJoin.Bevel, dashArray: [7f, 3f], dashOffset: 2f, capsOnDashes: false);
        var flat = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, Tolerance / 2, flat, subpaths);
        var dashPoints = new ArrayBufferWriter<Vector2>();
        var dashes = new ArrayBufferWriter<DashRun>();
        Dasher.Dash(flat.WrittenSpan, subpaths.WrittenSpan, style.DashArray, style.DashOffset, dashPoints, dashes);
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();

        Stroker.StrokeDashes(dashPoints.WrittenSpan, dashes.WrittenSpan, style, Matrix3x2.Identity, Tolerance, points, contours);

        CollectionAssert.AreEqual(Stroker.Stroke(path, style, Tolerance).Points.ToArray(), points.WrittenSpan.ToArray());
    }

    [TestMethod]
    public void Stroke_IsDeterministic()
    {
        var random = new Random(99);
        for (int i = 0; i < 20; i++)
        {
            Path path = PathSampling.RandomPath(random, 100);
            var style = new StrokeStyle(4f, (StrokeCap)(i % 3), (StrokeJoin)(i % 3), 4f, i % 2 == 0 ? [5f, 3f] : default);
            Matrix3x2 transform = PathSampling.RandomMatrix(random);

            Assert.AreEqual(Stroker.Stroke(path, style, transform, Tolerance), Stroker.Stroke(path, style, transform, Tolerance));
        }
    }

    [TestMethod]
    public void Stroke_WithSuppliedBuffers_AllocatesNothingAfterWarmUp()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(20, 40), new Vector2(60, -20), new Vector2(80, 10)).LineTo(new Vector2(40, 60)).Close()
            .MoveTo(new Vector2(100, 100)).LineTo(new Vector2(100, 100))
            .ToPath();
        StrokeStyle[] styles =
        [
            new StrokeStyle(5f, StrokeCap.Round, StrokeJoin.Round),
            new StrokeStyle(5f, StrokeCap.Square, StrokeJoin.Miter, dashArray: [6f, 2f]),
        ];
        Matrix3x2 matrix = Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateScale(2f);
        var points = new ArrayBufferWriter<Vector2>(1 << 16);
        var contours = new ArrayBufferWriter<FlatSubpath>(256);

        for (int i = 0; i < 3; i++)
        {
            foreach (StrokeStyle style in styles)
            {
                points.ResetWrittenCount();
                contours.ResetWrittenCount();
                Stroker.Stroke(path, style, matrix, Tolerance, points, contours);
            }
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            foreach (StrokeStyle style in styles)
            {
                points.ResetWrittenCount();
                contours.ResetWrittenCount();
                Stroker.Stroke(path, style, matrix, Tolerance, points, contours);
            }
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void Hairline_IsRejected()
    {
        Path path = Polyline(false, (0, 0), (10, 0));

        Assert.ThrowsExactly<ArgumentException>(() => Stroker.Stroke(path, StrokeStyle.Hairline, Tolerance));
        Assert.ThrowsExactly<ArgumentException>(() => Stroker.Stroke(path, new StrokeStyle(0f, StrokeCap.Round), Tolerance));
    }

    [TestMethod]
    public void InvalidArguments_AreRejected()
    {
        Path path = Polyline(false, (0, 0), (10, 0));
        var style = new StrokeStyle(1f);
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();

        Assert.ThrowsExactly<ArgumentNullException>(() => Stroker.Stroke(null!, style, Tolerance));
        Assert.ThrowsExactly<ArgumentNullException>(() => Stroker.Stroke(path, null!, Tolerance));
        Assert.ThrowsExactly<ArgumentNullException>(() => Stroker.Stroke(path, style, Matrix3x2.Identity, Tolerance, null!, contours));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Stroker.Stroke(path, style, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Stroker.Stroke(path, style, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Stroker.Stroke(path, style, float.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentException>(() => Stroker.Stroke(path, style, new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), Tolerance));
        Assert.ThrowsExactly<ArgumentException>(
            () => Stroker.StrokePolylines(new Vector2[2], [new FlatSubpath(1, 2, false)], style, Matrix3x2.Identity, Tolerance, points, contours));
        Assert.ThrowsExactly<ArgumentException>(
            () => Stroker.StrokeDashes(new Vector2[2], [new DashRun(0, 0, false, true, true)], style, Matrix3x2.Identity, Tolerance, points, contours));
    }

    [TestMethod]
    public void EmptyPath_GivesTheEmptyOutline()
    {
        Assert.AreSame(Path.Empty, Stroker.Stroke(Path.Empty, new StrokeStyle(2f, StrokeCap.Round), Tolerance));
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------------

    // Strokes the path and checks the outline against the reference, in user space (the outline is mapped back through the
    // inverse transform): (a) every outline vertex lies within w/2 ± tol of the centerline, on it (an inner-join pivot) or
    // within the reach of a miter tip or square cap; (b) sample points deeper than w/2 - tol inside the stroke have a
    // non-zero winding number; (c) sample points farther than w/2 + tol, beyond miter and square-cap reach, have winding 0.
    private static void CheckOutline(Path path, Matrix3x2 transform, StrokeStyle style, float tolerance, int samplesPerCurve, int randomSamples, int seed)
    {
        Path outline = Stroker.Stroke(path, style, transform, tolerance);
        Assert.IsTrue(Matrix3x2.Invert(transform, out Matrix3x2 inverse));
        float userTolerance = Flattener.UserSpaceTolerance(transform, tolerance);
        StrokeReference reference = style.IsDashed
            ? StrokeReference.FromDashes(path, style, userTolerance)
            : StrokeReference.FromPath(path, style, samplesPerCurve);

        // The reference sampling error of the curves and the float rounding of the target-space outline mapped back.
        double check = userTolerance + 0.01;
        var contours = new List<(double X, double Y)[]>();
        foreach ((double X, double Y)[] contour in StrokeReference.Contours(outline))
        {
            var mapped = new (double X, double Y)[contour.Length];
            for (int i = 0; i < contour.Length; i++)
            {
                (double x, double y) = contour[i];
                mapped[i] = ((x * inverse.M11) + (y * inverse.M21) + inverse.M31, (x * inverse.M12) + (y * inverse.M22) + inverse.M32);
            }

            contours.Add(mapped);
        }

        string context = $"path {path}, style {style}, transform {transform}, tolerance {tolerance}";

        // (a) Outline vertices.
        foreach ((double X, double Y)[] contour in contours)
        {
            foreach ((double x, double y) in contour)
            {
                string? failure = reference.CheckVertex(x, y, check);
                Assert.IsNull(failure, $"{failure}; {context}");
            }
        }

        // (b) and (c) at random points around the centerline, at points just inside and outside the offset of every
        // segment, and around every corner and end.
        var random = new Random(seed);
        double h = reference.HalfWidth;
        double margin = (style.Join == StrokeJoin.Miter ? style.MiterLimit : 1.5) * h;
        (double minX, double minY, double maxX, double maxY) = reference.Extent();
        var samples = new List<(double X, double Y)>();
        for (int i = 0; i < randomSamples; i++)
        {
            samples.Add((minX - margin + (random.NextDouble() * (maxX - minX + (2 * margin))), minY - margin + (random.NextDouble() * (maxY - minY + (2 * margin)))));
        }

        foreach (StrokeReference.Line line in reference.Polylines)
        {
            int segments = line.Closed ? line.Points.Length : line.Points.Length - 1;
            int stride = Math.Max(1, segments / 200);
            for (int i = 0; i < segments; i += stride)
            {
                (double X, double Y) a = line.Points[i];
                (double X, double Y) b = line.Points[(i + 1) % line.Points.Length];
                double length = Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));
                double t = random.NextDouble();
                (double X, double Y) m = (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
                (double X, double Y) n = (-(b.Y - a.Y) / length, (b.X - a.X) / length);
                foreach (double offset in new[] { h - (2 * check), h + (2 * check), -(h - (2 * check)), -(h + (2 * check)), 0.0 })
                {
                    samples.Add((m.X + (n.X * offset), m.Y + (n.Y * offset)));
                }
            }
        }

        foreach ((double x, double y) in reference.Features())
        {
            for (int i = 0; i < 24; i++)
            {
                double r = random.NextDouble() * margin * 1.2;
                double angle = random.NextDouble() * 2 * Math.PI;
                samples.Add((x + (r * Math.Cos(angle)), y + (r * Math.Sin(angle))));
            }
        }

        int inside = 0;
        int outside = 0;
        foreach ((double x, double y) in samples)
        {
            if (reference.MustBeInside(x, y, check))
            {
                inside++;
                Assert.AreNotEqual(0, StrokeReference.Winding(contours, x, y), $"({x}, {y}) at {reference.Distance(x, y)} from the centerline is not filled; {context}");
            }
            else if (reference.MustBeOutside(x, y, check))
            {
                outside++;
                Assert.AreEqual(0, StrokeReference.Winding(contours, x, y), $"({x}, {y}) at {reference.Distance(x, y)} from the centerline is filled; {context}");
            }
        }

        if (reference.Polylines.Count != 0)
        {
            Assert.IsGreaterThan(0, inside, $"no inside sample; {context}");
            Assert.IsGreaterThan(0, outside, $"no outside sample; {context}");
        }
    }

    private static Path Polyline(bool closed, params (float X, float Y)[] points)
    {
        var builder = new PathBuilder();
        builder.MoveTo(new Vector2(points[0].X, points[0].Y));
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(new Vector2(points[i].X, points[i].Y));
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    private static Path Dot(bool closed)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(5, 5));
        return (closed ? builder.Close() : builder.LineTo(new Vector2(5, 5))).ToPath();
    }

    // Two segments of length `length` meeting at the origin with the angle theta between them, and the unit outer
    // bisector of the turn at the origin.
    private static Path Wedge(double theta, float length, out (double X, double Y) bisector)
    {
        // Incoming along +x into the origin, outgoing at the angle pi - theta from +x... measured so that the interior angle is theta.
        double outAngle = Math.PI - theta;
        var start = new Vector2(-length, 0);
        var end = new Vector2((float)(length * Math.Cos(outAngle)), (float)(length * Math.Sin(outAngle)));
        double d1x = end.X / (double)length;
        double d1y = end.Y / (double)length;
        double bx = 1 - d1x;
        double by = -d1y;
        double norm = Math.Sqrt((bx * bx) + (by * by));
        bisector = (bx / norm, by / norm);
        return new PathBuilder().MoveTo(start).LineTo(Vector2.Zero).LineTo(end).ToPath();
    }

    private static void AssertContours(Path outline, (double X, double Y)[][] expected)
    {
        List<(double X, double Y)[]> contours = StrokeReference.Contours(outline);
        Assert.HasCount(expected.Length, contours, outline.ToString());
        for (int c = 0; c < expected.Length; c++)
        {
            Assert.HasCount(expected[c].Length, contours[c], outline.ToString());
            for (int i = 0; i < expected[c].Length; i++)
            {
                Assert.AreEqual(expected[c][i], contours[c][i], $"contour {c} point {i}: {outline}");
            }
        }
    }

    private static void AssertClose(double expected, double actual, double tolerance)
    {
        Assert.IsTrue(Math.Abs(expected - actual) <= tolerance, $"expected {expected} ± {tolerance}, got {actual}");
    }
}
