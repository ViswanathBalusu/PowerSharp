// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>
/// Tests of arc conversion (FR-DLS-023). The references are independent of the code under test: the true ellipse is
/// evaluated with <see cref="Math"/> and the cubic segments are sampled densely and compared with it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-023")]
[Requirement("FR-DLS-103")]
public sealed class ArcConverterTests
{
    private const double MaxRadialError = 0.0003;
    private const double HalfPi = Math.PI / 2.0;
    private const double TwoPi = 2.0 * Math.PI;

    private readonly record struct Cubic(Vector2 P0, Vector2 P1, Vector2 P2, Vector2 P3);

    private readonly record struct Ellipse(double Cx, double Cy, double Rx, double Ry, double Phi);

    private static Vector2 TruePoint(Ellipse e, double t)
    {
        double x = e.Rx * Math.Cos(t);
        double y = e.Ry * Math.Sin(t);
        return new Vector2(
            (float)(e.Cx + (Math.Cos(e.Phi) * x) - (Math.Sin(e.Phi) * y)),
            (float)(e.Cy + (Math.Sin(e.Phi) * x) + (Math.Cos(e.Phi) * y)));
    }

    // The image of a point under the map that takes the ellipse to the unit circle.
    private static (double X, double Y) ToUnitCircle(Ellipse e, Vector2 p)
    {
        double dx = p.X - e.Cx;
        double dy = p.Y - e.Cy;
        double x = ((Math.Cos(e.Phi) * dx) + (Math.Sin(e.Phi) * dy)) / e.Rx;
        double y = ((-Math.Sin(e.Phi) * dx) + (Math.Cos(e.Phi) * dy)) / e.Ry;
        return (x, y);
    }

    private static List<Cubic> Cubics(Path path)
    {
        var cubics = new List<Cubic>();
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        Vector2 current = default;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                case PathVerb.LineTo:
                    current = points[next++];
                    break;
                case PathVerb.QuadTo:
                    current = points[next + 1];
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    cubics.Add(new Cubic(current, points[next], points[next + 1], points[next + 2]));
                    current = points[next + 2];
                    next += 3;
                    break;
                default:
                    break;
            }
        }

        return cubics;
    }

    private static Vector2 At(Cubic c, double t)
    {
        double u = 1.0 - t;
        double x = (u * u * u * c.P0.X) + (3 * u * u * t * c.P1.X) + (3 * u * t * t * c.P2.X) + (t * t * t * c.P3.X);
        double y = (u * u * u * c.P0.Y) + (3 * u * u * t * c.P1.Y) + (3 * u * t * t * c.P2.Y) + (t * t * t * c.P3.Y);
        return new Vector2((float)x, (float)y);
    }

    // Largest | |q| - 1 | over 1000 samples of every cubic, where q is the image on the unit circle: the radial error as a
    // fraction of the radius.
    private static double MaxRadialErrorOf(Ellipse e, IReadOnlyList<Cubic> cubics)
    {
        double worst = 0;
        foreach (Cubic c in cubics)
        {
            for (int i = 0; i <= 1000; i++)
            {
                (double x, double y) = ToUnitCircle(e, At(c, i / 1000.0));
                worst = Math.Max(worst, Math.Abs(Math.Sqrt((x * x) + (y * y)) - 1.0));
            }
        }

        return worst;
    }

    private static double ParametricAngle(Ellipse e, Vector2 p)
    {
        (double x, double y) = ToUnitCircle(e, p);
        return Math.Atan2(y, x);
    }

    private static double Wrap(double angle)
    {
        while (angle > Math.PI)
        {
            angle -= TwoPi;
        }

        while (angle <= -Math.PI)
        {
            angle += TwoPi;
        }

        return angle;
    }

    // Walks the samples of all cubics and returns the total parametric angle they pass; every step must go in the direction of the sign.
    private static double SampledSweep(Ellipse e, IReadOnlyList<Cubic> cubics, int direction)
    {
        double total = 0;
        double previous = ParametricAngle(e, cubics[0].P0);
        foreach (Cubic c in cubics)
        {
            for (int i = 1; i <= 200; i++)
            {
                double angle = ParametricAngle(e, At(c, i / 200.0));
                double step = Wrap(angle - previous);
                Assert.IsTrue(direction * step >= -1e-4, $"The arc turns back by {step} rad.");
                total += step;
                previous = angle;
            }
        }

        return total;
    }

    [TestMethod]
    [DataRow(0f, 0f, 10f, 10f, 0.0, 0.0, 90.0)]
    [DataRow(0f, 0f, 10f, 10f, 0.0, 0.0, -90.0)]
    [DataRow(3f, -4f, 10f, 10f, 0.0, 30.0, 45.0)]
    [DataRow(3f, -4f, 10f, 10f, 0.0, 30.0, 91.0)]
    [DataRow(30f, 20f, 25f, 8f, 35.0, -70.0, 200.0)]
    [DataRow(30f, 20f, 25f, 8f, -35.0, 120.0, -250.0)]
    [DataRow(-20f, 5f, 60f, 5.5f, 135.0, 10.0, 360.0)]
    [DataRow(-20f, 5f, 60f, 5.5f, 135.0, 10.0, -360.0)]
    [DataRow(0f, 0f, 100f, 100f, 0.0, -180.0, 180.0)]
    [DataRow(0f, 0f, 100f, 100f, 0.0, 0.0, 5.0)]
    [DataRow(1f, 1f, 7f, 40f, 90.0, 300.0, 270.0)]
    public void CenterForm_StaysWithinRadialErrorAndEndsOnTheTrueEllipse(
        float cx, float cy, float rx, float ry, double rotationDegrees, double startDegrees, double sweepDegrees)
    {
        double phi = rotationDegrees * Math.PI / 180.0;
        double start = startDegrees * Math.PI / 180.0;
        double sweep = sweepDegrees * Math.PI / 180.0;
        var ellipse = new Ellipse(cx, cy, rx, ry, phi);

        var path = new PathBuilder()
            .ArcTo(new Vector2(cx, cy), new Vector2(rx, ry), (float)phi, (float)start, (float)sweep)
            .ToPath();
        List<Cubic> cubics = Cubics(path);

        int expectedSegments = (int)Math.Ceiling((Math.Abs(sweep) / HalfPi) - 1e-6);
        Assert.HasCount(expectedSegments, cubics);
        Assert.AreEqual(PathVerb.MoveTo, path.Verbs[0]);
        Assert.IsTrue(MaxRadialErrorOf(ellipse, cubics) <= MaxRadialError, "Radial error exceeds 0.03% of the radius.");

        // The arc starts and ends on the true ellipse, every segment boundary is on it, and the segments cover the sweep in steps of at most 90 degrees.
        double scale = Math.Max(Math.Abs(cx) + rx, Math.Abs(cy) + ry);
        double tolerance = 1e-5 * Math.Max(rx, ry) + (scale * 2e-7);
        Vector2 expectedStart = TruePoint(ellipse, start);
        Assert.IsTrue(Vector2.Distance(expectedStart, cubics[0].P0) <= tolerance, "Wrong start point.");
        double previousAngle = ParametricAngle(ellipse, cubics[0].P0);
        double covered = 0;
        int direction = Math.Sign(sweep);
        foreach (Cubic cubic in cubics)
        {
            double angle = ParametricAngle(ellipse, cubic.P3);
            double step = Wrap(angle - previousAngle);
            Assert.IsTrue(direction * step > 0, "Segments must advance in the direction of the sweep.");
            Assert.IsTrue(Math.Abs(step) <= HalfPi + 1e-4, $"A segment covers {Math.Abs(step) * 180 / Math.PI} degrees.");
            covered += step;
            previousAngle = angle;
        }

        Assert.AreEqual(Math.Sign(sweep) * Math.Min(Math.Abs(sweep), TwoPi), covered, 1e-3);
        Assert.IsTrue(Vector2.Distance(TruePoint(ellipse, start + Math.Clamp(sweep, -TwoPi, TwoPi)), cubics[^1].P3) <= tolerance, "Wrong end point.");
        Assert.AreEqual(Math.Sign(sweep) * Math.Min(Math.Abs(sweep), TwoPi), SampledSweep(ellipse, cubics, direction), 1e-3);
    }

    [TestMethod]
    public void QuarterCircle_HasTheClassicControlDistanceAndNearTheErrorBound()
    {
        var path = new PathBuilder()
            .ArcTo(Vector2.Zero, new Vector2(1f, 1f), 0f, 0f, (float)HalfPi)
            .ToPath();

        // k = 4/3 tan(pi/8) = 0.5522847498...; the float sweep is a hair above a quarter turn, so the end point is within 1e-6 of (0, 1).
        const float K = 0.5522847498f;
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.CubicTo }, path.Verbs.ToArray());
        Vector2[] expected = [new(1f, 0f), new(1f, K), new(K, 1f), new(0f, 1f)];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.IsTrue(Vector2.Distance(expected[i], path.Points[i]) < 1e-6f, $"Point {i} is {path.Points[i]}.");
        }

        // The bound is tight: the quadrant error of this construction is 0.027%, so a loose formula would not pass this check.
        double worst = MaxRadialErrorOf(new Ellipse(0, 0, 1, 1, 0), Cubics(path));
        Assert.IsTrue(worst > 2.0e-4 && worst <= MaxRadialError, $"Quadrant error {worst}.");
    }

    [TestMethod]
    [DataRow(2f)]
    [DataRow(3f)]
    [DataRow(7f)]
    [DataRow(1000f)]
    public void SweepsBeyondAFullTurnClampToTheFullTurn(float turns)
    {
        var full = new PathBuilder().ArcTo(new Vector2(5f, 5f), new Vector2(3f, 2f), 0.3f, 0.7f, (float)TwoPi).ToPath();
        var clampedPositive = new PathBuilder().ArcTo(new Vector2(5f, 5f), new Vector2(3f, 2f), 0.3f, 0.7f, turns * (float)TwoPi).ToPath();
        var fullNegative = new PathBuilder().ArcTo(new Vector2(5f, 5f), new Vector2(3f, 2f), 0.3f, 0.7f, -(float)TwoPi).ToPath();
        var clampedNegative = new PathBuilder().ArcTo(new Vector2(5f, 5f), new Vector2(3f, 2f), 0.3f, 0.7f, -turns * (float)TwoPi).ToPath();

        Assert.AreEqual(full, clampedPositive);
        Assert.AreEqual(fullNegative, clampedNegative);
        Assert.AreEqual(1 + 4, full.VerbCount);
        Assert.AreEqual(1 + 4, fullNegative.VerbCount);
    }

    [TestMethod]
    public void FullTurn_EndsExactlyWhereItStarted()
    {
        foreach (float sweep in new[] { (float)TwoPi, -(float)TwoPi, 100f })
        {
            var path = new PathBuilder().ArcTo(new Vector2(12.3f, -7.7f), new Vector2(9f, 4f), 0.9f, 1.1f, sweep).ToPath();
            Assert.AreEqual(path.Points[0], path.Points[^1]);
        }
    }

    [TestMethod]
    public void ConsecutiveSegments_ShareTheirBoundaryPointAndTangentDirection()
    {
        var path = new PathBuilder().ArcTo(new Vector2(0f, 0f), new Vector2(20f, 12f), 0.5f, 0f, (float)TwoPi).ToPath();
        List<Cubic> cubics = Cubics(path);
        for (int i = 1; i < cubics.Count; i++)
        {
            Assert.AreEqual(cubics[i - 1].P3, cubics[i].P0);
            Vector2 incoming = cubics[i - 1].P3 - cubics[i - 1].P2;
            Vector2 outgoing = cubics[i].P1 - cubics[i].P0;
            double cross = (incoming.X * outgoing.Y) - (incoming.Y * outgoing.X);
            double dot = Vector2.Dot(incoming, outgoing);
            Assert.IsTrue(dot > 0 && Math.Abs(cross) <= 1e-4 * dot, "The tangent is not continuous.");
        }
    }

    [TestMethod]
    [DataRow(0f, 5f)]
    [DataRow(5f, 0f)]
    [DataRow(0f, 0f)]
    public void ZeroRadius_GivesALineToTheEndAngle(float rx, float ry)
    {
        var center = new Vector2(10f, 20f);
        var path = new PathBuilder().ArcTo(center, new Vector2(rx, ry), 0f, 0.5f, 1.5f).ToPath();

        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo }, path.Verbs.ToArray());
        var ellipse = new Ellipse(10, 20, rx, ry, 0);
        Assert.IsTrue(Vector2.Distance(TruePoint(ellipse, 0.5), path.Points[0]) < 1e-5);
        Assert.IsTrue(Vector2.Distance(TruePoint(ellipse, 2.0), path.Points[1]) < 1e-5);
    }

    [TestMethod]
    public void ZeroSweep_OnlyConnectsToTheStartPoint()
    {
        Assert.AreEqual(Path.Empty, new PathBuilder().ArcTo(new Vector2(1f, 1f), new Vector2(5f, 5f), 0f, 0f, 0f).ToPath());

        var path = new PathBuilder().MoveTo(new Vector2(100f, 100f)).ArcTo(new Vector2(1f, 1f), new Vector2(5f, 5f), 0f, 0f, 0f).ToPath();
        Assert.AreEqual("M 100 100 L 6 1", path.ToString());
    }

    [TestMethod]
    public void NegativeRadii_CountAsTheirAbsoluteValue()
    {
        var expected = new PathBuilder().ArcTo(new Vector2(1f, 2f), new Vector2(4f, 3f), 0.4f, 0.2f, 2.5f).ToPath();
        var actual = new PathBuilder().ArcTo(new Vector2(1f, 2f), new Vector2(-4f, -3f), 0.4f, 0.2f, 2.5f).ToPath();
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void CenterForm_ConnectsFromTheCurrentPointOnlyWhenItIsNotTheStartPoint()
    {
        // The start point of this arc is (13, 0). A current point elsewhere gets a line to it.
        var away = new PathBuilder().MoveTo(new Vector2(0f, 0f)).ArcTo(new Vector2(10f, 0f), new Vector2(3f, 3f), 0f, 0f, (float)HalfPi).ToPath();
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.CubicTo }, away.Verbs.ToArray());
        Assert.AreEqual(new Vector2(13f, 0f), away.Points[1]);

        // At the start point (or within the tolerance of it) the arc continues the subpath without a line.
        var atStart = new PathBuilder().MoveTo(new Vector2(13f, 0f)).ArcTo(new Vector2(10f, 0f), new Vector2(3f, 3f), 0f, 0f, (float)HalfPi).ToPath();
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.CubicTo }, atStart.Verbs.ToArray());
        var near = new PathBuilder().MoveTo(new Vector2(13.00001f, 0f)).ArcTo(new Vector2(10f, 0f), new Vector2(3f, 3f), 0f, 0f, (float)HalfPi).ToPath();
        CollectionAssert.AreEqual(new[] { PathVerb.MoveTo, PathVerb.CubicTo }, near.Verbs.ToArray());

        // After Close no subpath is open, so the arc starts a new one at its start point.
        var afterClose = new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(1f, 0f)).Close().ArcTo(new Vector2(10f, 0f), new Vector2(3f, 3f), 0f, 0f, (float)HalfPi).ToPath();
        CollectionAssert.AreEqual(
            new[] { PathVerb.MoveTo, PathVerb.LineTo, PathVerb.Close, PathVerb.MoveTo, PathVerb.CubicTo },
            afterClose.Verbs.ToArray());
        Assert.AreEqual(new Vector2(13f, 0f), afterClose.Points[2]);
    }

    [TestMethod]
    public void ArcsChainedEndToStart_StayOneSubpathWithoutJoiningLines()
    {
        var builder = new PathBuilder();
        var center = new Vector2(30f, 40f);
        var radii = new Vector2(25f, 15f);
        for (int i = 0; i < 16; i++)
        {
            builder.ArcTo(center, radii, 0.6f, (float)(i * TwoPi / 16), (float)(TwoPi / 16));
        }

        var path = builder.ToPath();
        Assert.AreEqual(1, path.SubpathCount);
        foreach (PathVerb verb in path.Verbs[1..])
        {
            Assert.AreEqual(PathVerb.CubicTo, verb);
        }

        // The union of the sixteen sub-arcs is the ellipse, and a single 22.5 degree cubic is far more exact than a quadrant.
        Assert.IsTrue(MaxRadialErrorOf(new Ellipse(30, 40, 25, 15, 0.6f), Cubics(path)) < 1e-5);
    }

    [TestMethod]
    public void NonFiniteArguments_AreRejectedWithTheParameterName()
    {
        var ok = new Vector2(1f, 1f);
        var nan = new Vector2(float.NaN, 1f);
        var inf = new Vector2(1f, float.PositiveInfinity);

        Assert.AreEqual("center", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(nan, ok, 0f, 0f, 1f)).ParamName);
        Assert.AreEqual("radii", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(ok, inf, 0f, 0f, 1f)).ParamName);
        Assert.AreEqual("rotationRadians", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(ok, ok, float.NaN, 0f, 1f)).ParamName);
        Assert.AreEqual("startRadians", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(ok, ok, 0f, float.PositiveInfinity, 1f)).ParamName);
        Assert.AreEqual("sweepRadians", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(ok, ok, 0f, 0f, float.NegativeInfinity)).ParamName);
        Assert.AreEqual("radii", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(nan, 0f, false, true, ok)).ParamName);
        Assert.AreEqual("rotationRadians", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(ok, float.NaN, false, true, ok)).ParamName);
        Assert.AreEqual("end", Assert.ThrowsExactly<ArgumentException>(() => new PathBuilder().ArcTo(ok, 0f, false, true, inf)).ParamName);

        // A rejected call leaves the builder unchanged.
        PathBuilder builder = new PathBuilder().MoveTo(ok);
        Assert.ThrowsExactly<ArgumentException>(() => builder.ArcTo(ok, ok, 0f, 0f, float.NaN));
        Assert.AreEqual(Path.Empty, builder.ToPath());
        Assert.AreEqual(ok, builder.CurrentPoint);
    }

    [TestMethod]
    public void CenterForm_IsDeterministic()
    {
        string first = new PathBuilder().ArcTo(new Vector2(3f, 4f), new Vector2(11f, 6f), 0.77f, 0.1f, 4.2f).ToPath().ToString();
        string second = new PathBuilder().ArcTo(new Vector2(3f, 4f), new Vector2(11f, 6f), 0.77f, 0.1f, 4.2f).ToPath().ToString();
        Assert.AreEqual(first, second);
    }

    // ------------------------------------------------------------------ SVG endpoint form

    // Brute-force reference for a circle: tries both candidate centers and keeps the one whose arc has the requested flags.
    private static (Vector2 Center, double Sweep) ReferenceCircleArc(Vector2 from, Vector2 to, double radius, bool largeArc, bool clockwise)
    {
        double mx = (from.X + to.X) / 2.0;
        double my = (from.Y + to.Y) / 2.0;
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double d = Math.Sqrt((dx * dx) + (dy * dy));
        double h = Math.Sqrt((radius * radius) - (d * d / 4.0));
        foreach (double sign in new[] { 1.0, -1.0 })
        {
            var center = new Vector2((float)(mx + (sign * h * -dy / d)), (float)(my + (sign * h * dx / d)));
            double a1 = Math.Atan2(from.Y - center.Y, from.X - center.X);
            double a2 = Math.Atan2(to.Y - center.Y, to.X - center.X);
            double clockwiseSweep = ((a2 - a1) % TwoPi + TwoPi) % TwoPi;
            double sweep = clockwise ? clockwiseSweep : clockwiseSweep - TwoPi;
            if (Math.Abs(sweep) > Math.PI == largeArc)
            {
                return (center, sweep);
            }
        }

        throw new InvalidOperationException("No candidate matches the flags.");
    }

    [TestMethod]
    [DataRow(0f, 0f, 10f, 0f, 10f, false, false)]
    [DataRow(0f, 0f, 10f, 0f, 10f, false, true)]
    [DataRow(0f, 0f, 10f, 0f, 10f, true, false)]
    [DataRow(0f, 0f, 10f, 0f, 10f, true, true)]
    [DataRow(3f, 4f, 13f, 9f, 12f, false, false)]
    [DataRow(3f, 4f, 13f, 9f, 12f, false, true)]
    [DataRow(3f, 4f, 13f, 9f, 12f, true, false)]
    [DataRow(3f, 4f, 13f, 9f, 12f, true, true)]
    [DataRow(50f, -20f, -30f, 15f, 60f, true, true)]
    [DataRow(50f, -20f, -30f, 15f, 60f, false, false)]
    public void EndpointForm_CircleMatchesTheBruteForceReferenceForEveryFlagCombination(
        float x1, float y1, float x2, float y2, float radius, bool largeArc, bool clockwise)
    {
        var from = new Vector2(x1, y1);
        var to = new Vector2(x2, y2);
        (Vector2 center, double sweep) = ReferenceCircleArc(from, to, radius, largeArc, clockwise);
        var ellipse = new Ellipse(center.X, center.Y, radius, radius, 0);

        var path = new PathBuilder().MoveTo(from).ArcTo(new Vector2(radius, radius), 0f, largeArc, clockwise, to).ToPath();
        List<Cubic> cubics = Cubics(path);

        Assert.AreEqual(from, path.Points[0]);
        Assert.AreEqual(to, cubics[^1].P3, "The arc must end exactly at the end point.");
        Assert.IsTrue(MaxRadialErrorOf(ellipse, cubics) <= MaxRadialError + 2e-6, "Radial error exceeds 0.03% of the radius.");
        Assert.AreEqual(sweep, SampledSweep(ellipse, cubics, clockwise ? 1 : -1), 1e-3);
        Assert.HasCount((int)Math.Ceiling((Math.Abs(sweep) / HalfPi) - 1e-6), cubics);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void EndpointForm_TooSmallRadiiAreScaledUpToTheHalfChord(bool largeArc, bool clockwise)
    {
        var from = new Vector2(0f, 0f);
        var to = new Vector2(10f, 0f);
        var path = new PathBuilder().MoveTo(from).ArcTo(new Vector2(1f, 1f), 0f, largeArc, clockwise, to).ToPath();
        List<Cubic> cubics = Cubics(path);

        // The only ellipse that reaches both points is the circle with the chord as diameter, and both flags agree on it.
        var ellipse = new Ellipse(5, 0, 5, 5, 0);
        Assert.IsTrue(MaxRadialErrorOf(ellipse, cubics) <= MaxRadialError + 2e-6);
        Assert.AreEqual(clockwise ? Math.PI : -Math.PI, SampledSweep(ellipse, cubics, clockwise ? 1 : -1), 1e-3);
        Assert.AreEqual(to, cubics[^1].P3);
        Assert.HasCount(2, cubics);
    }

    [TestMethod]
    public void EndpointForm_TooSmallRotatedEllipseKeepsItsShapeAndScalesUniformly()
    {
        const double Phi = 30.0 * Math.PI / 180.0;
        var from = new Vector2(0f, 0f);
        var to = new Vector2(10f, 4f);

        // F.6.6 evaluated independently: lambda = (x1'/rx)^2 + (y1'/ry)^2 for the half chord in the ellipse frame.
        double hx = -5.0;
        double hy = -2.0;
        double x1p = (Math.Cos(Phi) * hx) + (Math.Sin(Phi) * hy);
        double y1p = (-Math.Sin(Phi) * hx) + (Math.Cos(Phi) * hy);
        double lambda = (x1p * x1p / 9.0) + (y1p * y1p / 1.0);
        Assert.IsTrue(lambda > 1.0);
        double scale = Math.Sqrt(lambda);

        var path = new PathBuilder().MoveTo(from).ArcTo(new Vector2(3f, 1f), (float)Phi, false, true, to).ToPath();
        var ellipse = new Ellipse(5, 2, 3 * scale, scale, Phi);
        List<Cubic> cubics = Cubics(path);
        Assert.IsTrue(MaxRadialErrorOf(ellipse, cubics) <= MaxRadialError + 2e-6);
        Assert.AreEqual(Math.PI, SampledSweep(ellipse, cubics, 1), 1e-3);
    }

    [TestMethod]
    public void EndpointForm_CoincidentEndpointsOmitTheArc()
    {
        var p = new Vector2(7f, 8f);
        Assert.AreEqual("M 7 8 L 9 9", new PathBuilder().MoveTo(p).ArcTo(new Vector2(5f, 5f), 0f, true, true, p).LineTo(new Vector2(9f, 9f)).ToPath().ToString());

        var path = new PathBuilder().MoveTo(p).ArcTo(new Vector2(5f, 5f), 0.3f, true, false, p).ToPath();
        Assert.AreEqual(Path.Empty, path);

        // With zero radii too the arc is omitted (F.6.2 checks the end points first).
        Assert.AreEqual(Path.Empty, new PathBuilder().MoveTo(p).ArcTo(Vector2.Zero, 0f, false, false, p).ToPath());
    }

    [TestMethod]
    [DataRow(0f, 5f)]
    [DataRow(5f, 0f)]
    [DataRow(0f, 0f)]
    public void EndpointForm_ZeroRadiusIsALine(float rx, float ry)
    {
        var path = new PathBuilder().MoveTo(new Vector2(1f, 2f)).ArcTo(new Vector2(rx, ry), 0.5f, true, true, new Vector2(30f, 40f)).ToPath();
        Assert.AreEqual("M 1 2 L 30 40", path.ToString());
    }

    [TestMethod]
    public void EndpointForm_NegativeRadiiCountAsTheirAbsoluteValue()
    {
        var from = new Vector2(2f, 3f);
        var to = new Vector2(20f, 9f);
        var expected = new PathBuilder().MoveTo(from).ArcTo(new Vector2(14f, 9f), 0.2f, false, true, to).ToPath();
        var actual = new PathBuilder().MoveTo(from).ArcTo(new Vector2(-14f, -9f), 0.2f, false, true, to).ToPath();
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void EndpointForm_StartsAtTheOriginWhenThePathIsEmpty()
    {
        var path = new PathBuilder().ArcTo(new Vector2(5f, 5f), 0f, false, true, new Vector2(10f, 0f)).ToPath();
        Assert.AreEqual(PathVerb.MoveTo, path.Verbs[0]);
        Assert.AreEqual(Vector2.Zero, path.Points[0]);
        Assert.AreEqual(new Vector2(10f, 0f), path.Points[^1]);
    }

    [TestMethod]
    public void EndpointForm_RoundTripsRandomCenterFormArcs()
    {
        Random random = TestRandom.Create();
        for (int n = 0; n < 400; n++)
        {
            double cx = (random.NextDouble() * 100) - 50;
            double cy = (random.NextDouble() * 100) - 50;
            double rx = 5 + (random.NextDouble() * 55);
            double ry = 5 + (random.NextDouble() * 55);
            double phi = (random.NextDouble() * TwoPi) - Math.PI;
            double start = (random.NextDouble() * TwoPi) - Math.PI;
            double magnitude;
            do
            {
                magnitude = 0.3 + (random.NextDouble() * (TwoPi - 0.6));
            }
            while (Math.Abs(magnitude - Math.PI) < 0.05);

            double sweep = random.Next(2) == 0 ? magnitude : -magnitude;
            var ellipse = new Ellipse(cx, cy, rx, ry, phi);
            Vector2 from = TruePoint(ellipse, start);
            Vector2 to = TruePoint(ellipse, start + sweep);

            var path = new PathBuilder()
                .MoveTo(from)
                .ArcTo(new Vector2((float)rx, (float)ry), (float)phi, Math.Abs(sweep) > Math.PI, sweep > 0, to)
                .ToPath();
            List<Cubic> cubics = Cubics(path);

            string label = $"case {n}: c=({cx},{cy}) r=({rx},{ry}) phi={phi} start={start} sweep={sweep}";
            Assert.IsTrue(MaxRadialErrorOf(ellipse, cubics) <= 1e-3, label);
            Assert.AreEqual(sweep, SampledSweep(ellipse, cubics, Math.Sign(sweep)), 2e-3, label);
            Assert.AreEqual(to, cubics[^1].P3, label);
            int low = (int)Math.Ceiling((Math.Abs(sweep) / HalfPi) - 1e-3);
            int high = (int)Math.Ceiling((Math.Abs(sweep) / HalfPi) + 1e-3);
            Assert.IsTrue(cubics.Count >= low && cubics.Count <= high && cubics.Count <= 4, label);
        }
    }

    [TestMethod]
    public void CenterForm_RandomArcsStayWithinTheErrorBound()
    {
        Random random = TestRandom.Create();
        for (int n = 0; n < 300; n++)
        {
            double cx = (random.NextDouble() * 200) - 100;
            double cy = (random.NextDouble() * 200) - 100;
            double rx = 0.5 + (random.NextDouble() * 80);
            double ry = 0.5 + (random.NextDouble() * 80);
            double phi = (random.NextDouble() * 4 * Math.PI) - (2 * Math.PI);
            double start = (random.NextDouble() * 8 * Math.PI) - (4 * Math.PI);
            double sweep = (random.NextDouble() * 2.4 * TwoPi) - (1.2 * TwoPi);

            var path = new PathBuilder()
                .ArcTo(new Vector2((float)cx, (float)cy), new Vector2((float)rx, (float)ry), (float)phi, (float)start, (float)sweep)
                .ToPath();

            // Judge against the ellipse with the float parameters that were actually passed.
            var ellipse = new Ellipse((float)cx, (float)cy, (float)rx, (float)ry, (float)phi);
            List<Cubic> cubics = Cubics(path);
            if (Math.Abs((float)sweep) > 0 && cubics.Count > 0)
            {
                double clamped = Math.Clamp((double)(float)sweep, -TwoPi, TwoPi);
                Assert.AreEqual((int)Math.Ceiling((Math.Abs(clamped) / HalfPi) - 1e-6), cubics.Count);
                double tolerance = MaxRadialError + (1.5e-7 * (Math.Max(Math.Abs(cx), Math.Abs(cy)) + Math.Max(rx, ry)) / Math.Min(rx, ry));
                Assert.IsTrue(MaxRadialErrorOf(ellipse, cubics) <= tolerance, $"case {n}");
            }
        }
    }
}
