// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>Tests of tight path bounds (FR-DLS-021, FR-DLS-025, TR-DLS-003) against dense sampling and analytic ellipse bounds.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-021")]
[Requirement("FR-DLS-025")]
[Requirement("TR-DLS-003")]
public sealed class PathBoundsTests
{
    private const double TwoPi = 2.0 * Math.PI;

    private static void AssertTightAgainstSampling(Path path, RectangleF bounds, double tolerance, string label)
    {
        (double minX, double minY, double maxX, double maxY) = PathSampling.Extent(PathSampling.Samples(path, 20000));

        // Contains every sample (the bounds are rounded outward, so there is no float slack to allow for) ...
        Assert.IsTrue(bounds.Left <= minX + 1e-9 && bounds.Top <= minY + 1e-9 && bounds.Right >= maxX - 1e-9 && bounds.Bottom >= maxY - 1e-9, $"{label}: bounds {bounds} do not contain the samples [{minX}, {minY}, {maxX}, {maxY}].");

        // ... and is not larger than the sampled extent by more than the sampling resolution.
        Assert.AreEqual(minX, bounds.Left, tolerance, label + " left");
        Assert.AreEqual(minY, bounds.Top, tolerance, label + " top");
        Assert.AreEqual(maxX, bounds.Right, tolerance, label + " right");
        Assert.AreEqual(maxY, bounds.Bottom, tolerance, label + " bottom");
    }

    [TestMethod]
    public void EmptyPath_HasTheDefaultRectangle()
    {
        Assert.AreEqual(default(RectangleF), Path.Empty.Bounds);
        Assert.AreEqual(default(RectangleF), PathBounds.Compute(Path.Empty));
        Assert.AreEqual(default(RectangleF), PathBounds.Compute(Path.Empty, Matrix3x2.CreateRotation(1f)));
    }

    [TestMethod]
    public void Rectangle_HasExactBounds()
    {
        var rect = new PathBuilder()
            .MoveTo(new Vector2(1f, 2f)).LineTo(new Vector2(10f, 2f)).LineTo(new Vector2(10f, 12f)).LineTo(new Vector2(1f, 12f)).Close()
            .ToPath();
        Assert.AreEqual(new RectangleF(1f, 2f, 9f, 10f), rect.Bounds);
    }

    [TestMethod]
    public void NegativeAndFractionalCoordinates_AreNotWidenedWhenExact()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(-3.5f, -0.25f)).LineTo(new Vector2(4.5f, 0.75f))
            .ToPath();
        Assert.AreEqual(new RectangleF(-3.5f, -0.25f, 8f, 1f), path.Bounds);
    }

    [TestMethod]
    public void ZeroLengthSubpath_ContributesItsPoint()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(1f, 1f))
            .MoveTo(new Vector2(5f, 6f)).Close()
            .ToPath();
        Assert.AreEqual(new RectangleF(0f, 0f, 5f, 6f), path.Bounds);

        var point = new PathBuilder().MoveTo(new Vector2(3f, 4f)).LineTo(new Vector2(3f, 4f)).ToPath();
        Assert.AreEqual(new RectangleF(3f, 4f, 0f, 0f), point.Bounds);
    }

    [TestMethod]
    public void CubicWithControlPointsFarOutside_IsTighterThanTheControlHull()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .CubicTo(new Vector2(100f, -300f), new Vector2(-50f, 400f), new Vector2(10f, 20f))
            .ToPath();

        RectangleF bounds = path.Bounds;
        Assert.IsTrue(bounds.Right < 100f && bounds.Left > -50f && bounds.Top > -300f && bounds.Bottom < 400f, "The bounds must not use the control points.");
        AssertTightAgainstSampling(path, bounds, 1e-3, "far cubic");
    }

    [TestMethod]
    public void QuadraticWithAFarControlPoint_UsesTheCurveExtremum()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .QuadTo(new Vector2(200f, -100f), new Vector2(10f, 30f))
            .ToPath();
        RectangleF bounds = path.Bounds;

        // Analytic: x extremum at t = (p0 - p1) / (p0 - 2 p1 + p2) = -200 / -390; its value is 2 t (1 - t) 200 + t^2 10.
        double t = 200.0 / 390.0;
        double maxX = (2 * t * (1 - t) * 200.0) + (t * t * 10.0);
        Assert.AreEqual(maxX, bounds.Right, 1e-4);
        AssertTightAgainstSampling(path, bounds, 1e-3, "far quad");
    }

    [TestMethod]
    public void DegenerateCubics_AreHandled()
    {
        // Control points equally spaced on a line: the derivative is constant, there is no interior extremum.
        var line = new PathBuilder().MoveTo(new Vector2(0f, 0f)).CubicTo(new Vector2(1f, 2f), new Vector2(2f, 4f), new Vector2(3f, 6f)).ToPath();
        Assert.AreEqual(new RectangleF(0f, 0f, 3f, 6f), line.Bounds);

        // A cubic that is a degree-raised quadratic (the cubic coefficient is zero) with an interior extremum.
        var q0 = new Vector2(0f, 0f);
        var q1 = new Vector2(30f, 60f);
        var q2 = new Vector2(0f, 6f);
        var raised = new PathBuilder().MoveTo(q0).CubicTo(q0 + ((2f / 3f) * (q1 - q0)), q2 + ((2f / 3f) * (q1 - q2)), q2).ToPath();
        var quad = new PathBuilder().MoveTo(q0).QuadTo(q1, q2).ToPath();
        Assert.IsTrue(Tolerance.NearlyEqual(raised.Bounds, quad.Bounds, 1e-4f), $"{raised.Bounds} vs {quad.Bounds}");
        AssertTightAgainstSampling(raised, raised.Bounds, 1e-3, "raised quad");

        // A zero of the derivative at an end point (first control point equals the start) must not add anything beyond the end point.
        var cusp = new PathBuilder().MoveTo(new Vector2(0f, 0f)).CubicTo(new Vector2(0f, 0f), new Vector2(5f, 5f), new Vector2(10f, 0f)).ToPath();
        AssertTightAgainstSampling(cusp, cusp.Bounds, 1e-3, "start tangent zero");

        // A loop and an S shape.
        var loop = new PathBuilder().MoveTo(new Vector2(0f, 0f)).CubicTo(new Vector2(100f, 100f), new Vector2(-100f, 100f), new Vector2(0f, 0f)).ToPath();
        AssertTightAgainstSampling(loop, loop.Bounds, 1e-3, "loop");
        var s = new PathBuilder().MoveTo(new Vector2(0f, 0f)).CubicTo(new Vector2(50f, 0f), new Vector2(-50f, 40f), new Vector2(0f, 40f)).ToPath();
        AssertTightAgainstSampling(s, s.Bounds, 1e-3, "S");
    }

    [TestMethod]
    public void NearlyDegenerateCubicCoefficient_StaysAccurate()
    {
        // The cubic coefficient is about 1e-5 of the others; the naive formula divides by it and loses the small root.
        var path = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .CubicTo(new Vector2(30f, 40f), new Vector2(60f, -40.0001f), new Vector2(90f, 0.0003f))
            .ToPath();
        AssertTightAgainstSampling(path, path.Bounds, 1e-3, "tiny a");
    }

    [TestMethod]
    [DataRow(10f, 10f, 0.0, 0f, 0f)]
    [DataRow(40f, 10f, 0.0, 0f, 0f)]
    [DataRow(40f, 10f, 30.0, 12f, -7f)]
    [DataRow(40f, 10f, 45.0, -50f, 20f)]
    [DataRow(100f, 3f, 80.0, 0f, 0f)]
    [DataRow(25f, 60f, -125.0, 100f, 100f)]
    public void RotatedEllipse_MatchesTheAnalyticBounds(float rx, float ry, double rotationDegrees, float cx, float cy)
    {
        double phi = rotationDegrees * Math.PI / 180.0;
        var builder = new PathBuilder();

        // Sixteen arcs of 22.5 degrees: each has a radial error of about 7e-8 of the radius, so the cubic ellipse
        // is within float rounding of the true one.
        for (int i = 0; i < 16; i++)
        {
            builder.ArcTo(new Vector2(cx, cy), new Vector2(rx, ry), (float)phi, (float)(i * TwoPi / 16), (float)(TwoPi / 16));
        }

        var path = builder.Close().ToPath();
        double halfWidth = Math.Sqrt((rx * rx * Math.Cos((float)phi) * Math.Cos((float)phi)) + (ry * ry * Math.Sin((float)phi) * Math.Sin((float)phi)));
        double halfHeight = Math.Sqrt((rx * rx * Math.Sin((float)phi) * Math.Sin((float)phi)) + (ry * ry * Math.Cos((float)phi) * Math.Cos((float)phi)));

        RectangleF bounds = path.Bounds;
        Assert.AreEqual(cx - halfWidth, bounds.Left, 1e-4);
        Assert.AreEqual(cx + halfWidth, bounds.Right, 1e-4);
        Assert.AreEqual(cy - halfHeight, bounds.Top, 1e-4);
        Assert.AreEqual(cy + halfHeight, bounds.Bottom, 1e-4);
    }

    [TestMethod]
    public void SingleArcEllipse_IsWithinTheArcErrorOfTheAnalyticBounds()
    {
        // One full-turn call gives four 90 degree cubics, whose extrema are off by at most 0.03% of the radius.
        var path = new PathBuilder().ArcTo(new Vector2(5f, 5f), new Vector2(30f, 8f), 0.6f, 0f, (float)TwoPi).ToPath();
        double phi = (float)0.6f;
        double halfWidth = Math.Sqrt((900 * Math.Cos(phi) * Math.Cos(phi)) + (64 * Math.Sin(phi) * Math.Sin(phi)));
        double halfHeight = Math.Sqrt((900 * Math.Sin(phi) * Math.Sin(phi)) + (64 * Math.Cos(phi) * Math.Cos(phi)));
        Assert.AreEqual(5 + halfWidth, path.Bounds.Right, 0.0003 * 30);
        Assert.AreEqual(5 - halfHeight, path.Bounds.Top, 0.0003 * 30);
    }

    [TestMethod]
    public void RandomPaths_BoundsContainEverySampleAndAreTight()
    {
        Random random = TestRandom.Create();
        for (int n = 0; n < 300; n++)
        {
            Path path = PathSampling.RandomPath(random, 100);
            AssertTightAgainstSamplingFast(path, path.Bounds, $"path {n}: {path}");
        }
    }

    private static void AssertTightAgainstSamplingFast(Path path, RectangleF bounds, string label)
    {
        (double minX, double minY, double maxX, double maxY) = PathSampling.Extent(PathSampling.Samples(path, 4000));
        Assert.IsTrue(bounds.Left <= minX + 1e-9 && bounds.Top <= minY + 1e-9 && bounds.Right >= maxX - 1e-9 && bounds.Bottom >= maxY - 1e-9, $"{label}: bounds {bounds} do not contain the samples.");
        const double Tolerance = 2e-3;
        Assert.IsTrue(
            Math.Abs(minX - bounds.Left) <= Tolerance && Math.Abs(minY - bounds.Top) <= Tolerance && Math.Abs(maxX - bounds.Right) <= Tolerance && Math.Abs(maxY - bounds.Bottom) <= Tolerance,
            $"{label}: bounds {bounds} are not tight against [{minX}, {minY}, {maxX}, {maxY}].");
    }

    [TestMethod]
    public void RandomPathsUnderRandomTransforms_BoundsComeFromTheTransformedGeometry()
    {
        Random random = TestRandom.Create();
        for (int n = 0; n < 200; n++)
        {
            Path path = PathSampling.RandomPath(random, 100);
            Matrix3x2 matrix = PathSampling.RandomMatrix(random);

            RectangleF direct = PathBounds.Compute(path, matrix);
            Path transformed = PathTransform.Transform(path, matrix);
            Assert.AreEqual(transformed.Bounds, direct, $"path {n}: bounds of the transformed path differ from the direct computation.");

            // Independent reference: transform the dense samples of the original curves (an affine map commutes with Bézier evaluation).
            var mapped = new List<(double X, double Y)>();
            foreach ((double x, double y) in PathSampling.Samples(path, 4000))
            {
                mapped.Add(((x * matrix.M11) + (y * matrix.M21) + matrix.M31, (x * matrix.M12) + (y * matrix.M22) + matrix.M32));
            }

            (double minX, double minY, double maxX, double maxY) = PathSampling.Extent(mapped);
            const double Slack = 3e-3;
            Assert.IsTrue(
                direct.Left <= minX + Slack && direct.Top <= minY + Slack && direct.Right >= maxX - Slack && direct.Bottom >= maxY - Slack,
                $"path {n}: bounds {direct} do not contain the transformed samples [{minX}, {minY}, {maxX}, {maxY}].");
            Assert.IsTrue(
                Math.Abs(minX - direct.Left) <= Slack * 10 && Math.Abs(minY - direct.Top) <= Slack * 10 && Math.Abs(maxX - direct.Right) <= Slack * 10 && Math.Abs(maxY - direct.Bottom) <= Slack * 10,
                $"path {n}: bounds {direct} are not tight against the transformed samples [{minX}, {minY}, {maxX}, {maxY}].");
        }
    }

    [TestMethod]
    public void TransformedBounds_AreTighterThanTheTransformedSourceBounds()
    {
        var ellipse = new PathBuilder().ArcTo(new Vector2(0f, 0f), new Vector2(40f, 10f), 0f, 0f, (float)TwoPi).ToPath();
        var rotate = Matrix3x2.CreateRotation((float)(Math.PI / 4));

        RectangleF fromGeometry = PathBounds.Compute(ellipse, rotate);
        RectangleF fromBox = Affine.TransformBounds(ellipse.Bounds, rotate);

        // A 45 degree rotation of the box of a 40 x 10 ellipse is a square of half side 35.36; the ellipse itself reaches only sqrt((1600 + 100) / 2) = 29.15.
        Assert.AreEqual(Math.Sqrt((1600.0 + 100.0) / 2.0), fromGeometry.Right, 0.02);
        Assert.AreEqual(35.355, fromBox.Right, 0.02);
        Assert.IsTrue(fromGeometry.Width < fromBox.Width - 10f);
    }

    [TestMethod]
    public void IdentityMatrix_GivesTheSameBoundsAsThePathAlone()
    {
        Path path = PathSampling.RandomPath(new Random(7), 50);
        Assert.AreEqual(PathBounds.Compute(path), PathBounds.Compute(path, Matrix3x2.Identity));
    }

    [TestMethod]
    public void Bounds_AreCachedPerPath()
    {
        var path = new PathBuilder().MoveTo(new Vector2(0f, 0f)).CubicTo(new Vector2(10f, 30f), new Vector2(20f, -30f), new Vector2(30f, 0f)).ToPath();
        int calls = 0;
        Func<Path, RectangleF> counting = p =>
        {
            calls++;
            return PathBounds.Compute(p);
        };

        RectangleF first = path.GetOrComputeBounds(counting);
        RectangleF second = path.GetOrComputeBounds(counting);
        Assert.AreEqual(1, calls);
        Assert.AreEqual(first, second);

        // The public property fills and reads the same slot, and equals the uncached computation.
        Assert.AreEqual(first, path.Bounds);
        Assert.AreEqual(PathBounds.Compute(path), path.Bounds);
    }

    [TestMethod]
    [DoNotParallelize] // Its threads must get processors: with the other tests of the assembly they wait longer for one than the limit allows.
    public void Bounds_AreIdenticalWhenAskedConcurrently()
    {
        // The same threads read every path: a thread per reader and round takes most of the time limit on a busy computer.
        const int Readers = 16;
        Path[] paths = [.. Enumerable.Range(0, 50).Select(static round => PathSampling.RandomPath(new Random(round), 100))];
        RectangleF[] expected = [.. paths.Select(static path => PathBounds.Compute(path))];
        var results = new RectangleF[paths.Length, Readers];
        using var start = new Barrier(Readers);

        // Threads of their own: Parallel.For waits for the pool of a busy process to give it a thread for each reader.
        Thread[] readers = [.. Enumerable.Range(0, Readers).Select(i => new Thread(() =>
        {
            for (int round = 0; round < paths.Length; round++)
            {
                start.SignalAndWait();
                results[round, i] = paths[round].Bounds;
            }
        }))];
        Array.ForEach(readers, static reader => reader.Start());
        Array.ForEach(readers, static reader => reader.Join());

        for (int round = 0; round < paths.Length; round++)
        {
            for (int i = 0; i < Readers; i++)
            {
                Assert.AreEqual(expected[round], results[round, i]);
            }
        }
    }

    [TestMethod]
    public void InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PathBounds.Compute(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PathBounds.Compute(null!, Matrix3x2.Identity));
        Assert.AreEqual("matrix", Assert.ThrowsExactly<ArgumentException>(() => PathBounds.Compute(Path.Empty, new Matrix3x2(1f, 0f, 0f, float.NaN, 0f, 0f))).ParamName);

        var path = new PathBuilder().MoveTo(new Vector2(1e30f, 0f)).LineTo(new Vector2(0f, 0f)).ToPath();
        Assert.AreEqual("matrix", Assert.ThrowsExactly<ArgumentException>(() => PathBounds.Compute(path, Matrix3x2.CreateScale(1e30f))).ParamName);
    }
}
