// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="MotionPathGeometry"/> and <see cref="FlattenedMotionPath"/> (T20.07.03, chapter 20 section 6.8, FR-ANI-451 to
/// FR-ANI-454): lengths of known shapes, positions along them, the flattening tolerance, rotation and preset scaling.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-451")]
[Requirement("FR-ANI-452")]
[Requirement("FR-ANI-453")]
[Requirement("FR-ANI-454")]
public sealed class MotionPathGeometryTests
{
    private const double Tight = 1e-12;

    private static SlidePoint P(double x, double y)
    {
        return new SlidePoint(x, y);
    }

    private static void AssertPoint(double x, double y, SlidePoint actual, double delta = Tight, string? message = null)
    {
        Assert.AreEqual(x, actual.X, delta, message);
        Assert.AreEqual(y, actual.Y, delta, message);
    }

    private static SlidePoint At(string path, double fraction)
    {
        return MotionPathGeometry.PointAtFraction(MotionPath.Parse(path), fraction);
    }

    // ---- Length of known shapes ----

    [TestMethod]
    public void Length_OfLinesAndPolylines_IsExact()
    {
        Assert.AreEqual(0.25, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.25 0 E")), Tight);
        Assert.AreEqual(0.5, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.3 0.4 E")), Tight);
        Assert.AreEqual(0.5, MotionPathGeometry.Length(MotionPath.Parse("M 0.2 0.2 L 0.5 0.6 E")), Tight);
        Assert.AreEqual(1.0, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.5 0 L 0.5 0.5 E")), Tight);
        Assert.AreEqual(0.4, MotionPathGeometry.Length(MotionPath.Parse("m 0 0 l 0.1 0 l 0 0.1 l -0.1 0 l 0 -0.1 e")), Tight, "a relative square of 0.1");
        Assert.AreEqual(0.0, MotionPathGeometry.Length(MotionPath.Parse("M 0.2 0.2 E")));
        Assert.AreEqual(0.0, MotionPathGeometry.Length(MotionPath.Parse("E")));
        Assert.AreEqual(0.1, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.1 0 M 5 5 E")), Tight, "a move adds no length");
        Assert.AreEqual(0.2, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.1 0 M 5 5 L 5.1 5 E")), Tight);
    }

    [TestMethod]
    public void Length_OfAClosedPath_IncludesTheClosingLine()
    {
        double expected = 0.1 + 0.1 + Math.Sqrt(0.02);

        Assert.AreEqual(expected, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.1 0 L 0.1 0.1 Z E")), Tight);
        Assert.AreEqual(0.2, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.1 0 L 0 0 Z E")), Tight, "a close that is already at the start adds nothing");
        Assert.AreEqual(0.4, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.1 0 Z L 0.2 0 E")), Tight, "a line after a close starts at the start of the sub-path");
    }

    [TestMethod]
    public void Length_OfACircle_IsTheCircumferenceWithinTheTolerance()
    {
        foreach (double radius in new[] { 0.05, 0.25, 0.5 })
        {
            MotionPath circle = MotionPathBuilder.Circle(P(0.5, 0.5), radius, radius);
            double expected = 2.0 * Math.PI * radius;

            double length = MotionPathGeometry.Length(circle);

            Assert.AreEqual(expected, length, expected * 5e-4, "radius " + radius);
            Assert.IsLessThanOrEqualTo(expected * (1.0 + 3e-4), length, "the polyline is not longer than the curve");
        }

        // A finer tolerance gives a longer polyline that is closer to the curve.
        MotionPath unit = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25);
        double coarse = MotionPathGeometry.Length(unit, 1e-3);
        double fine = MotionPathGeometry.Length(unit, 1e-7);
        Assert.IsLessThan(fine + 1e-12, coarse);
        Assert.AreEqual(2.0 * Math.PI * 0.25, fine, 2.0 * Math.PI * 0.25 * 3e-4);
    }

    [TestMethod]
    public void Length_OfAnEllipse_IsCloseToRamanujansApproximation()
    {
        MotionPath ellipse = MotionPathBuilder.Circle(P(0.5, 0.5), 0.4, 0.1);
        double a = 0.4;
        double b = 0.1;
        double h = Math.Pow(a - b, 2) / Math.Pow(a + b, 2);
        double ramanujan = Math.PI * (a + b) * (1 + (3 * h / (10 + Math.Sqrt(4 - (3 * h)))));

        Assert.AreEqual(ramanujan, MotionPathGeometry.Length(ellipse), ramanujan * 1e-3);
    }

    [TestMethod]
    public void Length_OfAStraightCurve_IsTheChord()
    {
        // Equally spaced control points on a line: the curve is that line, whatever its parametrization.
        Assert.AreEqual(0.3, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 C 0.1 0 0.2 0 0.3 0 E")), Tight);
        Assert.AreEqual(0.3, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 C 0.05 0 0.3 0 0.3 0 E")), Tight, "the length does not depend on the speed along the curve");
    }

    [TestMethod]
    public void Length_OfASemicircleBezier_MatchesTheKnownArcLength()
    {
        MotionPath arc = MotionPathBuilder.Arc(P(0, 0), 0.3, 0.3, Angle.Zero, Angle.Half);

        Assert.AreEqual(Math.PI * 0.3, MotionPathGeometry.Length(arc), Math.PI * 0.3 * 5e-4);
    }

    // ---- Position at a fraction (FR-ANI-453) ----

    [TestMethod]
    public void PointAtFraction_OnALine_IsLinear()
    {
        AssertPoint(0, 0, At("M 0 0 L 0.4 0.2 E", 0));
        AssertPoint(0.1, 0.05, At("M 0 0 L 0.4 0.2 E", 0.25), Tight);
        AssertPoint(0.2, 0.1, At("M 0 0 L 0.4 0.2 E", 0.5), Tight);
        AssertPoint(0.4, 0.2, At("M 0 0 L 0.4 0.2 E", 1));
        AssertPoint(0.3, 0.3, At("M 0.2 0.2 L 0.4 0.4 E", 0.5), Tight);
    }

    [TestMethod]
    public void PointAtFraction_ClampsAndTreatsNotANumberAsTheStart()
    {
        AssertPoint(0, 0, At("M 0 0 L 0.4 0.2 E", -1));
        AssertPoint(0, 0, At("M 0 0 L 0.4 0.2 E", double.NaN));
        AssertPoint(0, 0, At("M 0 0 L 0.4 0.2 E", double.NegativeInfinity));
        AssertPoint(0.4, 0.2, At("M 0 0 L 0.4 0.2 E", 1.5));
        AssertPoint(0.4, 0.2, At("M 0 0 L 0.4 0.2 E", double.PositiveInfinity));
    }

    [TestMethod]
    public void PointAtFraction_IsPacedByLengthAcrossSegments()
    {
        // A long segment of 0.5 and a short one of 0.1: a fraction is of the total length of 0.6, not of the number of segments.
        const string Path = "M 0 0 L 0.5 0 L 0.5 0.1 E";

        AssertPoint(0.25, 0, At(Path, 0.25 / 0.6), Tight);
        AssertPoint(0.5, 0, At(Path, 0.5 / 0.6), Tight);
        AssertPoint(0.5, 0.05, At(Path, 0.55 / 0.6), Tight);
        AssertPoint(0.5, 0.1, At(Path, 1));
        AssertPoint(0.5, 0.25, At("M 0 0 L 0.5 0 L 0.5 0.5 E", 0.75), Tight);
    }

    [TestMethod]
    public void PointAtFraction_OnACircle_FollowsTheCircle()
    {
        MotionPath circle = MotionPathBuilder.Circle(P(0.5, 0.5), 0.25, 0.25);

        // Clockwise from the rightmost point: a quarter of the length is a quarter turn.
        AssertPoint(0.5, 0.75, MotionPathGeometry.PointAtFraction(circle, 0.25), 1e-5);
        AssertPoint(0.25, 0.5, MotionPathGeometry.PointAtFraction(circle, 0.5), 1e-5);
        AssertPoint(0.5, 0.25, MotionPathGeometry.PointAtFraction(circle, 0.75), 1e-5);
        AssertPoint(0.75, 0.5, MotionPathGeometry.PointAtFraction(circle, 1.0), Tight);
        for (int i = 0; i <= 100; i++)
        {
            SlidePoint p = MotionPathGeometry.PointAtFraction(circle, i / 100.0);
            double distance = Math.Sqrt(Math.Pow(p.X - 0.5, 2) + Math.Pow(p.Y - 0.5, 2));

            Assert.AreEqual(0.25, distance, 0.25 * 3.5e-4, "fraction " + i / 100.0);
        }

        // The angle grows at an even rate: position at 1/8 is at 45 degrees.
        SlidePoint eighth = MotionPathGeometry.PointAtFraction(circle, 0.125);
        AssertPoint(0.5 + (0.25 * Math.Cos(Math.PI / 4)), 0.5 + (0.25 * Math.Sin(Math.PI / 4)), eighth, 1e-4);
    }

    [TestMethod]
    public void PointAtFraction_PassesOverJumps()
    {
        const string Path = "M 0 0 L 0.1 0 M 0.5 0.5 L 0.6 0.5 E";

        AssertPoint(0.05, 0, At(Path, 0.25), Tight);
        AssertPoint(0.098, 0, At(Path, 0.49), Tight);
        AssertPoint(0.502, 0.5, At(Path, 0.51), Tight);
        AssertPoint(0.55, 0.5, At(Path, 0.75), Tight);
        AssertPoint(0.6, 0.5, At(Path, 1));

        // Exactly at the end of the first line the position is one of the two ends of the jump, never a point in between.
        SlidePoint half = At(Path, 0.5);
        Assert.IsTrue((Math.Abs(half.X - 0.1) < Tight && Math.Abs(half.Y) < Tight) || (Math.Abs(half.X - 0.5) < Tight && Math.Abs(half.Y - 0.5) < Tight), half.ToString());
    }

    [TestMethod]
    public void PointAtFraction_StartsAfterALeadingMoveAndAtTheOriginWithoutOne()
    {
        AssertPoint(0.2, 0.2, At("M 0.2 0.2 L 0.4 0.2 E", 0));
        AssertPoint(0.3, 0.2, At("M 0.2 0.2 L 0.4 0.2 E", 0.5), Tight);
        AssertPoint(0, 0, At("L 0.4 0 E", 0));
        AssertPoint(0.2, 0, At("L 0.4 0 E", 0.5), Tight);
        AssertPoint(0.5, 0.5, At("M 0 0 M 0.5 0.5 L 0.7 0.5 E", 0), Tight, "leading moves do not count as the start");
    }

    [TestMethod]
    public void PointAtFraction_OnAPathWithoutLength_IsItsPoint()
    {
        AssertPoint(0.3, 0.3, At("M 0.3 0.3 E", 0));
        AssertPoint(0.3, 0.3, At("M 0.3 0.3 E", 0.5));
        AssertPoint(0.3, 0.3, At("M 0.3 0.3 E", 1));
        AssertPoint(0, 0, At("E", 0.5));
        AssertPoint(0, 0, At("M 0 0 L 0 0 E", 0.5));
    }

    [TestMethod]
    public void PointAtFraction_OnAClosedPath_EndsAtTheStart()
    {
        AssertPoint(0, 0, At("M 0 0 L 0.1 0 L 0.1 0.1 Z E", 1));
        double total = 0.2 + Math.Sqrt(0.02);
        AssertPoint(0.1, 0, At("M 0 0 L 0.1 0 L 0.1 0.1 Z E", 0.1 / total), Tight);
        AssertPoint(0.05, 0.05, At("M 0 0 L 0.1 0 L 0.1 0.1 Z E", (0.2 + (Math.Sqrt(0.02) / 2)) / total), Tight);
    }

    [TestMethod]
    public void PointAtFraction_OnRelativeAndImplicitRepeatedCommands()
    {
        AssertPoint(0.1, 0.05, At("m 0 0 l 0.1 0 l 0 0.1 e", 0.75), Tight);
        AssertPoint(0.2, 0.2, At("M 0 0 L 0.1 0.1 0.2 0.2 E", 1));
        AssertPoint(0.1, 0.1, At("M 0 0 L 0.1 0.1 0.2 0.2 E", 0.5), Tight);
    }

    // ---- The table (FR-ANI-453) ----

    [TestMethod]
    public void Flatten_TableHasMonotoneLengthsAndMatchingPoints()
    {
        FlattenedMotionPath flat = MotionPathGeometry.Flatten(MotionPath.Parse("M 0 0 L 0.1 0 C 0.1 0.3 0.4 0.3 0.4 0 M 0.5 0.5 L 0.6 0.5 Z E"));

        Assert.AreEqual(flat.Points.Length, flat.Lengths.Length);
        Assert.AreEqual(0.0, flat.Lengths[0]);
        for (int i = 1; i < flat.Lengths.Length; i++)
        {
            Assert.IsGreaterThanOrEqualTo(flat.Lengths[i - 1], flat.Lengths[i]);
            double step = Math.Sqrt(Math.Pow(flat.Points[i].X - flat.Points[i - 1].X, 2) + Math.Pow(flat.Points[i].Y - flat.Points[i - 1].Y, 2));
            double increase = flat.Lengths[i] - flat.Lengths[i - 1];

            Assert.IsTrue(increase == 0.0 || Math.Abs(increase - step) < 1e-12, "a step either jumps or has the length of its chord");
        }

        Assert.AreEqual(flat.Lengths[^1], flat.TotalLength);
        Assert.AreEqual(MotionPathGeometry.DefaultTolerance, flat.Tolerance);
        Assert.AreEqual(P(0, 0), flat.Points[0]);
    }

    [TestMethod]
    public void Flatten_EveryPointOfACurveIsWithinTheToleranceOfThePolyline()
    {
        string[] curves =
        [
            "M 0 0 C 0 1 1 1 1 0 E",
            "M 0 0 C 1 0 -1 1 0 1 E",
            "M 0.1 0.2 C 0.9 0.1 0.1 0.9 0.8 0.7 E",
            "M 0 0 C 0.5 -0.5 0.5 0.5 1 0 E",
            "M 0 0 C 2 2 -1 2 1 0 E",
        ];
        foreach (string text in curves)
        {
            foreach (double tolerance in new[] { MotionPathGeometry.DefaultTolerance, 1e-3, 1e-5 })
            {
                var path = MotionPath.Parse(text);
                FlattenedMotionPath flat = MotionPathGeometry.Flatten(path, tolerance);
                SlidePoint[] p = [path.Segments[0].Points[0], path.Segments[1].Points[0], path.Segments[1].Points[1], path.Segments[1].Points[2]];
                double worst = 0.0;
                for (int i = 0; i <= 2000; i++)
                {
                    double t = i / 2000.0;
                    double u = 1 - t;
                    var q = new SlidePoint(
                        (u * u * u * p[0].X) + (3 * u * u * t * p[1].X) + (3 * u * t * t * p[2].X) + (t * t * t * p[3].X),
                        (u * u * u * p[0].Y) + (3 * u * u * t * p[1].Y) + (3 * u * t * t * p[2].Y) + (t * t * t * p[3].Y));
                    worst = Math.Max(worst, DistanceToPolyline(flat, q));
                }

                Assert.IsLessThanOrEqualTo(tolerance, worst, text + " with tolerance " + tolerance);
            }
        }
    }

    private static double DistanceToPolyline(FlattenedMotionPath flat, SlidePoint q)
    {
        double best = double.MaxValue;
        ReadOnlySpan<SlidePoint> points = flat.Points;
        for (int i = 1; i < points.Length; i++)
        {
            double ax = points[i - 1].X;
            double ay = points[i - 1].Y;
            double dx = points[i].X - ax;
            double dy = points[i].Y - ay;
            double lengthSquared = (dx * dx) + (dy * dy);
            double t = lengthSquared == 0.0 ? 0.0 : Math.Clamp((((q.X - ax) * dx) + ((q.Y - ay) * dy)) / lengthSquared, 0.0, 1.0);
            double ex = ax + (t * dx) - q.X;
            double ey = ay + (t * dy) - q.Y;
            best = Math.Min(best, Math.Sqrt((ex * ex) + (ey * ey)));
        }

        return best;
    }

    [TestMethod]
    public void Flatten_FinerToleranceGivesMorePoints_AndAStraightCurveGivesTwo()
    {
        var curve = MotionPath.Parse("M 0 0 C 0 1 1 1 1 0 E");
        int coarse = MotionPathGeometry.Flatten(curve, 1e-2).Points.Length;
        int normal = MotionPathGeometry.Flatten(curve).Points.Length;
        int fine = MotionPathGeometry.Flatten(curve, 1e-6).Points.Length;

        Assert.IsLessThan(normal, coarse);
        Assert.IsLessThan(fine, normal);
        Assert.AreEqual(2, MotionPathGeometry.Flatten(MotionPath.Parse("M 0 0 C 0.1 0 0.2 0 0.3 0 E")).Points.Length);
        Assert.AreEqual(2, MotionPathGeometry.Flatten(MotionPath.Parse("M 0 0 L 0.3 0 E")).Points.Length);
    }

    [TestMethod]
    public void Flatten_LimitsThePartsOfOneCurve()
    {
        FlattenedMotionPath huge = MotionPathGeometry.Flatten(MotionPath.Parse("M 0 0 C 1e6 1e6 -1e6 1e6 0 0 E"));

        Assert.AreEqual(MotionPathGeometry.MaxCurveParts + 1, huge.Points.Length);
        Assert.IsTrue(double.IsFinite(huge.TotalLength));

        FlattenedMotionPath absurd = MotionPathGeometry.Flatten(MotionPath.Parse("M 0 0 L 1e308 1e308 L -1e308 -1e308 E"));
        Assert.IsTrue(double.IsFinite(absurd.TotalLength), "coordinates are limited so that lengths cannot overflow");
    }

    [TestMethod]
    public void Flatten_IgnoresWhatFollowsTheEnd()
    {
        Assert.AreEqual(0.1, MotionPathGeometry.Length(MotionPath.Parse("M 0 0 L 0.1 0 E L 5 5")), Tight);
    }

    [TestMethod]
    public void Flatten_PathOfOnlyAClose_IsThePointAtTheOrigin()
    {
        FlattenedMotionPath flat = MotionPathGeometry.Flatten(MotionPath.Parse("Z"));

        Assert.AreEqual(1, flat.Points.Length);
        Assert.AreEqual(0.0, flat.TotalLength);
        AssertPoint(0, 0, flat.PointAtFraction(0.5));
    }

    [TestMethod]
    public void PointAtLength_UsesTheLengthDirectly()
    {
        FlattenedMotionPath flat = MotionPathGeometry.Flatten(MotionPath.Parse("M 0 0 L 0.5 0 L 0.5 0.5 E"));

        AssertPoint(0.25, 0, flat.PointAtLength(0.25), Tight);
        AssertPoint(0.5, 0, flat.PointAtLength(0.5), Tight);
        AssertPoint(0.5, 0.25, flat.PointAtLength(0.75), Tight);
        AssertPoint(0, 0, flat.PointAtLength(-5));
        AssertPoint(0, 0, flat.PointAtLength(double.NaN));
        AssertPoint(0.5, 0.5, flat.PointAtLength(5));
    }

    [TestMethod]
    public void Flatten_Rejects_BadArguments()
    {
        var path = MotionPath.Parse("M 0 0 L 1 1 E");

        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPathGeometry.Flatten(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Flatten(path, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Flatten(path, -1e-4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Flatten(path, double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Length(path, double.PositiveInfinity));
    }

    // ---- Rotation about a center (FR-ANI-452) ----

    [TestMethod]
    public void Rotate_QuarterTurnsAreExact()
    {
        var path = MotionPath.Parse("M 0 0 L 0.25 0 E");

        Assert.AreEqual("M 0 0 L 0 0.25 E", MotionPathGeometry.Rotate(path, P(0, 0), Angle.Quarter).ToString(), "clockwise on the slide: right becomes down");
        Assert.AreEqual("M 0 0 L -0.25 0 E", MotionPathGeometry.Rotate(path, P(0, 0), Angle.Half).ToString());
        Assert.AreEqual("M 0 0 L 0 -0.25 E", MotionPathGeometry.Rotate(path, P(0, 0), Angle.FromDegrees(-90)).ToString());
        Assert.AreEqual("M 0 0 L 0 -0.25 E", MotionPathGeometry.Rotate(path, P(0, 0), Angle.FromDegrees(270)).ToString());
        Assert.AreSame(path, MotionPathGeometry.Rotate(path, P(0.3, 0.3), Angle.Zero));
        Assert.AreSame(path, MotionPathGeometry.Rotate(path, P(0.3, 0.3), Angle.FromDegrees(360)));
    }

    [TestMethod]
    public void Rotate_AboutACenterKeepsTheCenterAndMovesTheRest()
    {
        var path = MotionPath.Parse("M 0 0 L 0.25 0 E");

        MotionPath turned = MotionPathGeometry.Rotate(path, P(0.125, 0), Angle.Quarter);

        Assert.AreEqual("M 0.125 -0.125 L 0.125 0.125 E", turned.ToString());
        AssertPoint(0.125, 0, MotionPathGeometry.PointAtFraction(turned, 0.5), Tight);

        MotionPath aroundStart = MotionPathGeometry.Rotate(MotionPath.Parse("M 0.5 0.5 L 0.75 0.5 E"), P(0.5, 0.5), Angle.Quarter);
        Assert.AreEqual("M 0.5 0.5 L 0.5 0.75 E", aroundStart.ToString());
    }

    [TestMethod]
    public void Rotate_AnyAngle_KeepsLengthsAndDistancesFromTheCenter()
    {
        MotionPath circle = MotionPathBuilder.Circle(P(0.4, 0.3), 0.2, 0.1);
        var polyline = MotionPath.Parse("M 0.1 0.1 L 0.6 0.2 L 0.3 0.8 E");
        SlidePoint center = P(0.3, 0.45);
        foreach (double degrees in new[] { 1.0, 30.0, 45.0, 123.456, -77.7, 200.0 })
        {
            var angle = Angle.FromDegrees(degrees);

            MotionPath turned = MotionPathGeometry.Rotate(polyline, center, angle);
            Assert.AreEqual(MotionPathGeometry.Length(polyline), MotionPathGeometry.Length(turned), 1e-12, "angle " + degrees);
            SlidePoint start = polyline.Segments[0].Points[0];
            SlidePoint turnedStart = turned.Segments[0].Points[0];
            double before = Math.Sqrt(Math.Pow(start.X - center.X, 2) + Math.Pow(start.Y - center.Y, 2));
            double after = Math.Sqrt(Math.Pow(turnedStart.X - center.X, 2) + Math.Pow(turnedStart.Y - center.Y, 2));
            Assert.AreEqual(before, after, 1e-12, "angle " + degrees);

            double radians = angle.Radians;
            double dx = start.X - center.X;
            double dy = start.Y - center.Y;
            AssertPoint(center.X + (dx * Math.Cos(radians)) - (dy * Math.Sin(radians)), center.Y + (dx * Math.Sin(radians)) + (dy * Math.Cos(radians)), turnedStart, 1e-9, "angle " + degrees);

            MotionPath turnedCircle = MotionPathGeometry.Rotate(circle, center, angle);
            Assert.AreEqual(MotionPathGeometry.Length(circle), MotionPathGeometry.Length(turnedCircle), 1e-9, "angle " + degrees);
        }
    }

    [TestMethod]
    public void Rotate_FollowedByTheOppositeRotation_GivesTheOriginalPoints()
    {
        var path = MotionPath.Parse("M 0.1 0.1 C 0.2 0.5 0.7 0.5 0.8 0.1 L 0.4 0.9 E");
        SlidePoint center = P(0.25, 0.75);

        MotionPath back = MotionPathGeometry.Rotate(MotionPathGeometry.Rotate(path, center, Angle.FromDegrees(37)), center, Angle.FromDegrees(-37));

        Assert.AreEqual(path.Segments.Count, back.Segments.Count);
        for (int s = 0; s < path.Segments.Count; s++)
        {
            for (int p = 0; p < path.Segments[s].Points.Count; p++)
            {
                AssertPoint(path.Segments[s].Points[p].X, path.Segments[s].Points[p].Y, back.Segments[s].Points[p], 1e-9);
            }
        }
    }

    [TestMethod]
    public void Rotate_RelativeSegmentsTurnTheirOffsets()
    {
        var path = MotionPath.Parse("m 0 0 l 0.25 0 e");

        Assert.AreEqual("m 0 0 l 0 0.25 e", MotionPathGeometry.Rotate(path, P(0, 0), Angle.Quarter).ToString());

        // With the center elsewhere the origin moves, so the first move becomes absolute and the line stays an offset.
        MotionPath turned = MotionPathGeometry.Rotate(path, P(0.125, 0), Angle.Quarter);
        Assert.AreEqual("M 0.125 -0.125 l 0 0.25 e", turned.ToString());
        AssertPoint(0.125, 0.125, MotionPathGeometry.PointAtFraction(turned, 1), Tight);
    }

    [TestMethod]
    public void Rotate_Rejects_BadArguments()
    {
        var path = MotionPath.Parse("M 0 0 L 1 1 E");

        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPathGeometry.Rotate(null!, P(0, 0), Angle.Quarter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Rotate(path, P(double.NaN, 0), Angle.Quarter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Rotate(path, P(0, double.PositiveInfinity), Angle.Quarter));
    }

    // ---- Scaling and presets (FR-ANI-454) ----

    [TestMethod]
    public void Scale_ScalesAbsoluteAndRelativeAlike()
    {
        Assert.AreEqual("M 0 0 L 0.5 0.75 E", MotionPathGeometry.Scale(MotionPath.Parse("M 0 0 L 0.25 0.25 E"), 2, 3).ToString());
        Assert.AreEqual("m 0 0 l 0.5 0.75 e", MotionPathGeometry.Scale(MotionPath.Parse("m 0 0 l 0.25 0.25 e"), 2, 3).ToString());
        Assert.AreEqual("M 0 0 L -0.25 0.25 E", MotionPathGeometry.Scale(MotionPath.Parse("M 0 0 L 0.25 0.25 E"), -1, 1).ToString(), "a negative factor mirrors");
        Assert.AreEqual("M 0 0 L 0 0 E", MotionPathGeometry.Scale(MotionPath.Parse("M 0 0 L 0.25 0.25 E"), 0, 0).ToString());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Scale(MotionPath.Parse("E"), double.NaN, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.Scale(MotionPath.Parse("E"), 1, double.PositiveInfinity));
    }

    [TestMethod]
    public void ScaleToTarget_UsesTheRatioOfTargetToReferenceInSlideFractions()
    {
        // The template is for a target of 10% x 20% of the slide; the target is 2 x 1 on a slide of 10 x 5, which is 20% x 20%.
        var template = MotionPath.Parse("M 0 0 L 0.1 0.2 E");

        MotionPath scaled = MotionPathGeometry.ScaleToTarget(template, 0.1, 0.2, 2, 1, 10, 5);

        Assert.AreEqual(P(0.2, 0.2), scaled.Segments[1].Points[0], "x by 2 / 10 / 0.1 = 2, y by 1 / 5 / 0.2 = 1");
        Assert.AreEqual(P(0.1, 0.2), MotionPathGeometry.ScaleToTarget(template, 0.2, 0.2, 2, 1, 10, 5).Segments[1].Points[0]);
        AssertPoint(0.05, 0.4, MotionPathGeometry.ScaleToTarget(template, 0.2, 0.1, 1, 1, 10, 5).Segments[1].Points[0], Tight);
    }

    [TestMethod]
    public void ScaleToTarget_KeepTemplateLengthReturnsTheTemplate()
    {
        var template = MotionPath.Parse("M 0 0 L 0.1 0.2 E");

        MotionPath kept = MotionPathGeometry.ScaleToTarget(template, 0.1, 0.2, 5, 3, 10, 5, keepTemplateLength: true);

        Assert.AreSame(template, kept);
    }

    [TestMethod]
    public void ScaleToTarget_ABiggerTargetLengthensTheMotionInProportion()
    {
        MotionPath template = MotionPathBuilder.Circle(P(0.1, 0), 0.1, 0.1);
        MotionPath doubled = MotionPathGeometry.ScaleToTarget(template, 0.1, 0.1, 2, 2, 10, 10);

        Assert.AreEqual(2.0 * MotionPathGeometry.Length(template), MotionPathGeometry.Length(doubled), 1e-3);
        Assert.AreEqual(0.4, doubled.Bounds.Width, Tight);
    }

    [TestMethod]
    public void ScaleToTarget_Rejects_BadArguments()
    {
        var template = MotionPath.Parse("M 0 0 L 0.1 0.2 E");

        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPathGeometry.ScaleToTarget(null!, 1, 1, 1, 1, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 0, 1, 1, 1, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 1, -1, 1, 1, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 1, 1, double.NaN, 1, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 1, 1, 1, 0, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 1, 1, 1, 1, 0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 1, 1, 1, 1, 1, double.PositiveInfinity)); Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathGeometry.ScaleToTarget(template, 0, 1, 1, 1, 1, 1, keepTemplateLength: true));
    }
}
