// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Geometry;

/// <summary>
/// The device transform and the Wang flattening of the rasterizer (T25.01.01, FR-RAS-040, RR-RAS-001, spec 25 section 6.2): step counts
/// computed by hand from the formula, the 1,024 clamp, the 0.1 pixel tolerance on seeded random cubics, the row-vector transform,
/// implicit closing, bounds, non-finite edges, the growth of the pooled edge list and the absence of allocations once it is warm.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-040")]
[Requirement("RR-RAS-001")]
public sealed class DeviceFlattenerTests
{
    private sealed class Harness : IDisposable
    {
        internal Harness(long memoryBudgetBytes = 256L * 1024 * 1024)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server with { MemoryBudgetBytes = memoryBudgetBytes }, new DiagnosticsReporter(Sink), default);
            Edges = new EdgeList(Budget);
            Flattener = new DeviceFlattener();
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal EdgeList Edges { get; }

        internal DeviceFlattener Flattener { get; }

        internal EdgeList Flatten(Path path, Matrix3x2? transform = null)
        {
            Edges.Clear();
            Matrix3x2 matrix = transform ?? Matrix3x2.Identity;
            Flattener.Flatten(path, in matrix, Edges);
            return Edges;
        }

        public void Dispose()
        {
            Edges.Dispose();
            Budget.Dispose();
        }
    }

    private static Vector2 V(float x, float y)
    {
        return new Vector2(x, y);
    }

    private static Path OpenCubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return new PathBuilder().MoveTo(p0).CubicTo(p1, p2, p3).ToPath();
    }

    private static Path OpenQuad(Vector2 p0, Vector2 p1, Vector2 p2)
    {
        return new PathBuilder().MoveTo(p0).QuadTo(p1, p2).ToPath();
    }

    // ------------------------------------------------------------------ step counts

    // The number of edges of an open curve without its closing edge back to the start.
    private static int CurveEdges(EdgeList edges)
    {
        return edges.Count - 1;
    }

    [TestMethod]
    public void Quadratic_StepCountsFollowWangsFormula()
    {
        // ‖P0 − 2·P1 + P2‖ = ‖(16, −32)‖ = √1280 = 35.78; 35.78 ÷ 0.4 = 89.44; √89.44 = 9.46; ⌈9.46⌉ = 10.
        Assert.AreEqual(10, DeviceFlattener.QuadraticSteps(V(0, 0), V(0, 16), V(16, 0)));

        // ‖(0, −0.2)‖ = 0.2; 0.2 ÷ 0.4 = 0.5; √0.5 = 0.71; ⌈0.71⌉ = 1.
        Assert.AreEqual(1, DeviceFlattener.QuadraticSteps(V(0, 0), V(5, 0.1f), V(10, 0)));

        // A degenerate quadratic on a line: P0 − 2·P1 + P2 = 0.
        Assert.AreEqual(1, DeviceFlattener.QuadraticSteps(V(0, 0), V(5, 5), V(10, 10)));

        // ‖(0, −419,000)‖ ÷ 0.4 = 1,047,500; √1,047,500 = 1,023.5; ⌈1,023.5⌉ = 1,024, which the clamp keeps.
        Assert.AreEqual(1024, DeviceFlattener.QuadraticSteps(V(0, 0), V(104_750, 209_500), V(209_500, 0)));
    }

    [TestMethod]
    public void Cubic_StepCountsFollowWangsFormula()
    {
        // Both second differences have length 30·√2 = 42.43; 3 × 42.43 ÷ 0.4 = 318.2; √318.2 = 17.84; ⌈17.84⌉ = 18.
        Assert.AreEqual(18, DeviceFlattener.CubicSteps(V(0, 0), V(0, 30), V(30, 30), V(30, 0)));

        // The first second difference is 0 and the second is (0, 40): the maximum of the two counts, 3 × 40 ÷ 0.4 = 300; √300 = 17.32; ⌈17.32⌉ = 18.
        Assert.AreEqual(18, DeviceFlattener.CubicSteps(V(0, 0), V(10, 0), V(20, 0), V(30, 40)));

        // Collinear, evenly spaced control points: both second differences are 0.
        Assert.AreEqual(1, DeviceFlattener.CubicSteps(V(0, 0), V(10, 10), V(20, 20), V(30, 30)));

        // A nearly flat curve: both second differences have length 0.05, so 3 × 0.05 ÷ 0.4 = 0.375, √0.375 = 0.61, and one step.
        Assert.AreEqual(1, DeviceFlattener.CubicSteps(V(0, 0), V(10, 0.05f), V(20, 0.05f), V(30, 0)));
    }

    [TestMethod]
    public void FlatCurves_AreOneEdge()
    {
        using var harness = new Harness();

        EdgeList quad = harness.Flatten(OpenQuad(V(0, 0), V(5, 0.1f), V(10, 0)));
        Assert.AreEqual(1, CurveEdges(quad));
        Assert.AreEqual(new DeviceEdge(0, 0, 10, 0), quad.Edges[0]);

        EdgeList cubic = harness.Flatten(OpenCubic(V(0, 0), V(10, 10), V(20, 20), V(30, 30)));
        Assert.AreEqual(1, CurveEdges(cubic));
        Assert.AreEqual(new DeviceEdge(0, 0, 30, 30), cubic.Edges[0]);
    }

    [TestMethod]
    public void Curves_ProduceTheComputedNumberOfEdges()
    {
        using var harness = new Harness();

        EdgeList quad = harness.Flatten(OpenQuad(V(0, 0), V(0, 16), V(16, 0)));
        Assert.AreEqual(10, CurveEdges(quad));
        Assert.AreEqual(V(16, 0), new Vector2(quad.Edges[9].X1, quad.Edges[9].Y1), "The last edge ends at the curve's end point.");

        EdgeList cubic = harness.Flatten(OpenCubic(V(0, 0), V(0, 30), V(30, 30), V(30, 0)));
        Assert.AreEqual(18, CurveEdges(cubic));
        Assert.AreEqual(V(30, 0), new Vector2(cubic.Edges[17].X1, cubic.Edges[17].Y1));

        // The curve point at t = 1/2 of the cubic is (15, 22.5): 18 steps put a vertex at t = 9/18.
        Assert.AreEqual(15f, cubic.Edges[8].X1, 1e-4f);
        Assert.AreEqual(22.5f, cubic.Edges[8].Y1, 1e-4f);
    }

    [TestMethod]
    public void HugeCurves_AreClampedTo1024Steps()
    {
        // 3 × 424,264 ÷ 0.4 = 3.18 million; √ = 1,783.8 → 1,784 before the clamp.
        Vector2 a = V(0, 0);
        Vector2 b = V(0, 300_000);
        Vector2 c = V(300_000, 300_000);
        Vector2 d = V(300_000, 0);
        Assert.AreEqual(1024, DeviceFlattener.CubicSteps(a, b, c, d));
        Assert.AreEqual(1784, Flattener.CubicSegmentCount(a, b, c, d, DeviceFlattener.Tolerance), "The S03.03 flattener alone would use more steps.");

        using var harness = new Harness();
        EdgeList cubic = harness.Flatten(OpenCubic(a, b, c, d));
        Assert.AreEqual(1024, CurveEdges(cubic));
        Assert.AreEqual(new Vector2(300_000, 0), new Vector2(cubic.Edges[1023].X1, cubic.Edges[1023].Y1));

        // The vertex at t = 512/1024 = 1/2 is the exact curve point (150,000, 225,000), up to the rounding of a float.
        Assert.AreEqual(150_000f, cubic.Edges[511].X1, 0.02f);
        Assert.AreEqual(225_000f, cubic.Edges[511].Y1, 0.02f);

        // A quadratic with ‖(1e6, −2e6)‖ = 2.236e6; 2.236e6 ÷ 0.4 = 5.59e6; √ = 2,364.4 → 2,365 steps before the clamp.
        Vector2 q1 = V(0, 1_000_000);
        Vector2 q2 = V(1_000_000, 0);
        Assert.AreEqual(1024, DeviceFlattener.QuadraticSteps(V(0, 0), q1, q2));
        EdgeList quad = harness.Flatten(OpenQuad(V(0, 0), q1, q2));
        Assert.AreEqual(1024, CurveEdges(quad));

        // The quadratic at t = 1/2 is 0.25·P0 + 0.5·P1 + 0.25·P2 = (0.25 × 1e6, 0.5 × 1e6).
        Assert.AreEqual(250_000f, quad.Edges[511].X1, 0.05f);
        Assert.AreEqual(500_000f, quad.Edges[511].Y1, 0.05f);
    }

    [TestMethod]
    public void BelowTheClamp_ThePointsAreTheOnesOfTheSharedFlattener()
    {
        // Spec 03 FR-DLS-024 and spec 25 section 6.2 give the same points while n stays within 1,024.
        var rng = new Random(20261211);
        var builder = new PathBuilder();
        builder.MoveTo(RandomPoint(rng, 400));
        for (int i = 0; i < 12; i++)
        {
            switch (i % 3)
            {
                case 0:
                    builder.LineTo(RandomPoint(rng, 400));
                    break;
                case 1:
                    builder.QuadTo(RandomPoint(rng, 400), RandomPoint(rng, 400));
                    break;
                default:
                    builder.CubicTo(RandomPoint(rng, 400), RandomPoint(rng, 400), RandomPoint(rng, 400));
                    break;
            }
        }

        var path = builder.Close().ToPath();
        Matrix3x2 matrix = new(1.7f, 0.4f, -0.3f, 2.2f, 31f, -17f);

        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, matrix, DeviceFlattener.Tolerance, points, subpaths);
        Assert.AreEqual(1, subpaths.WrittenCount);
        ReadOnlySpan<Vector2> expected = points.WrittenSpan;

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(path, matrix);

        // The edges are the polyline through the expected points plus the closing edge.
        Assert.AreEqual(expected.Length, edges.Count);
        for (int i = 0; i < expected.Length - 1; i++)
        {
            Assert.AreEqual(expected[i], new Vector2(edges.Edges[i].X0, edges.Edges[i].Y0), "Start of edge " + i);
            Assert.AreEqual(expected[i + 1], new Vector2(edges.Edges[i].X1, edges.Edges[i].Y1), "End of edge " + i);
        }

        DeviceEdge closing = edges.Edges[^1];
        Assert.AreEqual(expected[^1], new Vector2(closing.X0, closing.Y0));
        Assert.AreEqual(expected[0], new Vector2(closing.X1, closing.Y1));
    }

    private static Vector2 RandomPoint(Random rng, float extent)
    {
        return new Vector2((float)(((rng.NextDouble() * 2) - 1) * extent), (float)(((rng.NextDouble() * 2) - 1) * extent));
    }

    // ------------------------------------------------------------------ tolerance

    [TestMethod]
    public void RandomCubics_StayWithinTenthOfAPixelOfTheExactCurve()
    {
        const int Curves = 1000;
        const int SamplesPerCurve = 600;
        var rng = new Random(2503);
        using var harness = new Harness();

        double worst = 0;
        int maxSteps = 0;
        for (int index = 0; index < Curves; index++)
        {
            Vector2 p0 = RandomPoint(rng, 300);
            Vector2 p1 = RandomPoint(rng, 300);
            Vector2 p2 = RandomPoint(rng, 300);
            Vector2 p3 = RandomPoint(rng, 300);

            // Every fourth curve goes through a scale, rotation and skew, so that the tolerance is checked in device space.
            Matrix3x2 matrix = Matrix3x2.Identity;
            if (index % 4 == 3)
            {
                float scale = 0.25f + (float)(rng.NextDouble() * 3.5);
                float angle = (float)(rng.NextDouble() * 6.0);
                matrix = new Matrix3x2(
                    scale * MathF.Cos(angle),
                    scale * MathF.Sin(angle),
                    (-0.5f * scale * MathF.Sin(angle)) + 0.3f,
                    (0.5f * scale * MathF.Cos(angle)) + 0.2f,
                    40f,
                    -25f);
            }

            EdgeList edges = harness.Flatten(OpenCubic(p0, p1, p2, p3), matrix);
            int steps = CurveEdges(edges);
            maxSteps = Math.Max(maxSteps, steps);

            // The reference is the Bernstein form of the control points mapped to device space in double precision.
            (double X, double Y)[] control = [Map(p0, matrix), Map(p1, matrix), Map(p2, matrix), Map(p3, matrix)];
            for (int s = 0; s <= SamplesPerCurve; s++)
            {
                double t = s / (double)SamplesPerCurve;
                (double x, double y) = Bernstein(control, t);

                // The edge whose parameter interval holds t; the last interval also holds t = 1.
                int k = Math.Min((int)(t * steps), steps - 1);
                DeviceEdge e = edges.Edges[k];
                worst = Math.Max(worst, DistanceToSegment(x, y, e.X0, e.Y0, e.X1, e.Y1));
            }
        }

        // Float rounding of the device points is about 1e-4 at these magnitudes.
        Assert.IsLessThanOrEqualTo(0.1 + 1e-3, worst, "The flattened polyline deviates by " + worst + " px.");

        // The test is not vacuous: curves long enough to need many steps were checked, and the formula is tight to within a factor of a few.
        Assert.IsGreaterThan(20, maxSteps);
        Assert.IsGreaterThan(0.01, worst);
    }

    [TestMethod]
    public void RandomQuadratics_StayWithinTenthOfAPixelOfTheExactCurve()
    {
        var rng = new Random(81);
        using var harness = new Harness();

        double worst = 0;
        for (int index = 0; index < 500; index++)
        {
            Vector2 p0 = RandomPoint(rng, 300);
            Vector2 p1 = RandomPoint(rng, 300);
            Vector2 p2 = RandomPoint(rng, 300);
            EdgeList edges = harness.Flatten(OpenQuad(p0, p1, p2));
            int steps = CurveEdges(edges);
            for (int s = 0; s <= 400; s++)
            {
                double t = s / 400.0;
                double u = 1 - t;
                double x = (u * u * p0.X) + (2 * u * t * p1.X) + (t * t * p2.X);
                double y = (u * u * p0.Y) + (2 * u * t * p1.Y) + (t * t * p2.Y);
                DeviceEdge e = edges.Edges[Math.Min((int)(t * steps), steps - 1)];
                worst = Math.Max(worst, DistanceToSegment(x, y, e.X0, e.Y0, e.X1, e.Y1));
            }
        }

        Assert.IsLessThanOrEqualTo(0.1 + 1e-3, worst, "The flattened polyline deviates by " + worst + " px.");
    }

    private static (double X, double Y) Map(Vector2 p, Matrix3x2 m)
    {
        return (((double)p.X * m.M11) + ((double)p.Y * m.M21) + m.M31, ((double)p.X * m.M12) + ((double)p.Y * m.M22) + m.M32);
    }

    private static (double X, double Y) Bernstein((double X, double Y)[] c, double t)
    {
        double u = 1 - t;
        double b0 = u * u * u;
        double b1 = 3 * u * u * t;
        double b2 = 3 * u * t * t;
        double b3 = t * t * t;
        return ((b0 * c[0].X) + (b1 * c[1].X) + (b2 * c[2].X) + (b3 * c[3].X), (b0 * c[0].Y) + (b1 * c[1].Y) + (b2 * c[2].Y) + (b3 * c[3].Y));
    }

    private static double DistanceToSegment(double px, double py, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax;
        double dy = by - ay;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared == 0 ? 0 : Math.Clamp((((px - ax) * dx) + ((py - ay) * dy)) / lengthSquared, 0, 1);
        double qx = ax + (t * dx);
        double qy = ay + (t * dy);
        return Math.Sqrt(((px - qx) * (px - qx)) + ((py - qy) * (py - qy)));
    }

    // ------------------------------------------------------------------ transform

    [TestMethod]
    public void PointsAreTransformedWithTheRowVectorConvention()
    {
        // x' = x·M11 + y·M21 + M31 and y' = x·M12 + y·M22 + M32, worked out by hand for (4, 5) and (1, 2):
        // (4, 5) -> (4·2 + 5·(−1) + 10, 4·0.5 + 5·3 + 20) = (13, 37); (1, 2) -> (2 − 2 + 10, 0.5 + 6 + 20) = (10, 26.5).
        var matrix = new Matrix3x2(2f, 0.5f, -1f, 3f, 10f, 20f);
        var line = new PathBuilder().MoveTo(V(4, 5)).LineTo(V(1, 2)).ToPath();

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(line, matrix);

        // The line is one edge, followed by the closing edge back.
        Assert.AreEqual(2, edges.Count);
        Assert.AreEqual(new DeviceEdge(13f, 37f, 10f, 26.5f), edges.Edges[0]);
        Assert.AreEqual(new DeviceEdge(10f, 26.5f, 13f, 37f), edges.Edges[1]);
    }

    [TestMethod]
    public void Translation_AppliesAfterTheLinearPart()
    {
        // Scale(2) then translate(3, 4) in row-vector order: (1, 1) -> (2 + 3, 2 + 4) = (5, 6).
        Matrix3x2 matrix = Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(3f, 4f);
        var line = new PathBuilder().MoveTo(V(0, 0)).LineTo(V(1, 1)).ToPath();

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(line, matrix);
        Assert.AreEqual(new DeviceEdge(3f, 4f, 5f, 6f), edges.Edges[0]);
    }

    [TestMethod]
    public void LinesPassThroughUnchanged()
    {
        var path = new PathBuilder().MoveTo(V(1.25f, 2.5f)).LineTo(V(7.75f, 2.5f)).LineTo(V(7.75f, 9.125f)).Close().ToPath();

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(path);
        DeviceEdge[] expected =
        [
            new DeviceEdge(1.25f, 2.5f, 7.75f, 2.5f),
            new DeviceEdge(7.75f, 2.5f, 7.75f, 9.125f),
            new DeviceEdge(7.75f, 9.125f, 1.25f, 2.5f),
        ];
        CollectionAssert.AreEqual(expected, edges.Edges.ToArray());
    }

    // ------------------------------------------------------------------ closing

    [TestMethod]
    public void OpenSubpaths_AreClosedImplicitly_AndLikeAnExplicitClose()
    {
        var open = new PathBuilder().MoveTo(V(0, 0)).LineTo(V(10, 0)).LineTo(V(10, 10)).ToPath();
        var closed = new PathBuilder().MoveTo(V(0, 0)).LineTo(V(10, 0)).LineTo(V(10, 10)).Close().ToPath();
        DeviceEdge[] expected =
        [
            new DeviceEdge(0, 0, 10, 0),
            new DeviceEdge(10, 0, 10, 10),
            new DeviceEdge(10, 10, 0, 0),
        ];

        using var harness = new Harness();
        CollectionAssert.AreEqual(expected, harness.Flatten(open).Edges.ToArray());
        CollectionAssert.AreEqual(expected, harness.Flatten(closed).Edges.ToArray());
    }

    [TestMethod]
    public void ASubpathThatReturnsToItsStart_GetsNoZeroLengthClosingEdge()
    {
        var square = new PathBuilder()
            .MoveTo(V(0, 0)).LineTo(V(4, 0)).LineTo(V(4, 4)).LineTo(V(0, 4)).LineTo(V(0, 0)).Close()
            .ToPath();

        using var harness = new Harness();
        Assert.AreEqual(4, harness.Flatten(square).Count);
    }

    [TestMethod]
    public void EverySubpathIsClosedOnItsOwn()
    {
        var path = new PathBuilder()
            .MoveTo(V(0, 0)).LineTo(V(2, 0)).LineTo(V(2, 2))
            .MoveTo(V(10, 10)).LineTo(V(12, 10)).LineTo(V(12, 12)).Close()
            .ToPath();

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(path);
        Assert.AreEqual(6, edges.Count);
        Assert.AreEqual(new DeviceEdge(2, 2, 0, 0), edges.Edges[2], "The first subpath closes to its own start, not to the next subpath.");
        Assert.AreEqual(new DeviceEdge(10, 10, 12, 10), edges.Edges[3]);
        Assert.AreEqual(new DeviceEdge(12, 12, 10, 10), edges.Edges[5]);
    }

    [TestMethod]
    public void ACurveThatEndsAtItsStart_IsClosedByTheCurveItself()
    {
        // A loop that returns to the start has no closing edge: the last curve edge ends at the start point.
        Path loop = OpenCubic(V(0, 0), V(30, 30), V(-30, 30), V(0, 0));
        using var harness = new Harness();
        EdgeList edges = harness.Flatten(loop);
        DeviceEdge last = edges.Edges[^1];
        Assert.AreEqual(new Vector2(0, 0), new Vector2(last.X1, last.Y1));
        Assert.IsGreaterThan(1, edges.Count);
    }

    [TestMethod]
    public void SinglePointsAndEmptyPaths_HaveNoEdges()
    {
        using var harness = new Harness();
        Assert.AreEqual(0, harness.Flatten(Path.Empty).Count);
        Assert.IsFalse(harness.Edges.HasBounds);
        Assert.AreEqual(default(RectangleF), harness.Edges.Bounds);

        var point = new PathBuilder().MoveTo(V(3, 3)).ToPath();
        Assert.AreEqual(0, harness.Flatten(point).Count);
        Assert.IsFalse(harness.Edges.HasNonFinite);
    }

    // ------------------------------------------------------------------ bounds

    [TestMethod]
    public void Bounds_AreTheBoxOfTheEdges()
    {
        var path = new PathBuilder().MoveTo(V(2, 3)).LineTo(V(8, 3)).LineTo(V(8, 11)).LineTo(V(2, 11)).Close().ToPath();

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(path);
        Assert.IsTrue(edges.HasBounds);
        Assert.AreEqual(new RectangleF(2, 3, 6, 8), edges.Bounds);

        // Under a transform the bounds are the device box: x' = 2x + 1, y' = 3y − 1.
        edges = harness.Flatten(path, new Matrix3x2(2, 0, 0, 3, 1, -1));
        Assert.AreEqual(new RectangleF(5, 8, 12, 24), edges.Bounds);
    }

    [TestMethod]
    public void Bounds_OfACurveIncludeItsFlattenedBulge()
    {
        // The quadratic (0,0) (0,16) (16,0) has x(t) = 16·t² and y(t) = 32·t·(1 − t): it ends at x = 16 and peaks at y = 8 for t = 1/2.
        using var harness = new Harness();
        EdgeList edges = harness.Flatten(OpenQuad(V(0, 0), V(0, 16), V(16, 0)));
        Assert.AreEqual(0f, edges.Bounds.X);
        Assert.AreEqual(0f, edges.Bounds.Y);
        Assert.AreEqual(16f, edges.Bounds.Width);

        // n = 10 puts a polyline vertex at t = 1/2, so the bounds reach the peak.
        Assert.AreEqual(8f, edges.Bounds.Height, 1e-4f);
    }

    [TestMethod]
    public void Clear_ResetsTheBounds()
    {
        using var harness = new Harness();
        _ = harness.Flatten(new PathBuilder().MoveTo(V(0, 0)).LineTo(V(100, 100)).ToPath());
        Assert.AreEqual(new RectangleF(0, 0, 100, 100), harness.Edges.Bounds);

        EdgeList edges = harness.Flatten(new PathBuilder().MoveTo(V(5, 6)).LineTo(V(7, 9)).ToPath());
        Assert.AreEqual(new RectangleF(5, 6, 2, 3), edges.Bounds);
    }

    // ------------------------------------------------------------------ non-finite device coordinates

    [TestMethod]
    public void NonFiniteDeviceCoordinates_AreFlagged_AndKeptOutOfTheBounds()
    {
        // 1e30 × 3e38 overflows float: the device point is infinite although the path's points are finite.
        var path = new PathBuilder().MoveTo(V(1, 1)).LineTo(V(1e30f, 2)).LineTo(V(3, 4)).ToPath();
        var matrix = new Matrix3x2(3e38f, 0, 0, 1, 0, 0);

        using var harness = new Harness();
        EdgeList edges = harness.Flatten(path, matrix);
        Assert.IsTrue(edges.HasNonFinite);
        Assert.IsTrue(edges.Count >= 2);
        Assert.IsTrue(float.IsInfinity(edges.Edges[0].X1));

        // Every edge here has an infinite end point, so none widens the bounds, which stay empty instead of turning NaN.
        Assert.IsFalse(edges.HasBounds);
    }

    [TestMethod]
    public void NonFiniteFlag_IsClearedByClear()
    {
        var path = new PathBuilder().MoveTo(V(1, 1)).LineTo(V(1e30f, 2)).ToPath();
        using var harness = new Harness();
        Assert.IsTrue(harness.Flatten(path, new Matrix3x2(3e38f, 0, 0, 1, 0, 0)).HasNonFinite);
        Assert.IsFalse(harness.Flatten(path).HasNonFinite);
    }

    // ------------------------------------------------------------------ the edge list

    [TestMethod]
    public void TheEdgeList_GrowsAndKeepsTheOrder()
    {
        using var harness = new Harness();
        PathBuilder builder = new PathBuilder().MoveTo(V(0, 0));
        for (int i = 1; i <= 1000; i++)
        {
            builder.LineTo(V(i, (i % 2) * 5));
        }

        EdgeList edges = harness.Flatten(builder.ToPath());

        // 1,000 line edges plus the closing edge; the initial capacity is 256.
        Assert.AreEqual(1001, edges.Count);
        for (int i = 0; i < 1000; i++)
        {
            Assert.AreEqual(i == 0 ? 0f : i, edges.Edges[i].X0);
            Assert.AreEqual(i + 1, edges.Edges[i].X1);
        }

        Assert.AreEqual(new DeviceEdge(1000, 0, 0, 0), edges.Edges[1000]);
    }

    [TestMethod]
    public void TheEdgeList_ChargesTheBudget_AndReturnsItsBufferOnDispose()
    {
        using var harness = new Harness();
        Assert.AreEqual(0, harness.Budget.Buffers.OutstandingCount);

        _ = harness.Flatten(new PathBuilder().MoveTo(V(0, 0)).LineTo(V(1, 0)).ToPath());
        Assert.AreEqual(1, harness.Budget.Buffers.OutstandingCount);
        Assert.IsGreaterThanOrEqualTo(256L * 16, harness.Budget.Buffers.OutstandingBytes);

        harness.Edges.Dispose();
        Assert.AreEqual(0, harness.Budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, harness.Edges.Count);
    }

    [TestMethod]
    public void TheEdgeList_FailsWithTheMemoryBudgetCode_WhenTheBufferDoesNotFit()
    {
        using var harness = new Harness(memoryBudgetBytes: 1024);
        var path = new PathBuilder().MoveTo(V(0, 0)).LineTo(V(1, 0)).LineTo(V(1, 1)).ToPath();
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => harness.Flatten(path));
        Assert.AreEqual(0, harness.Budget.Buffers.OutstandingCount, "Nothing stays rented after the failure.");
        Assert.IsNotNull(exception);
        Assert.IsTrue(harness.Sink.Diagnostics.Any(static d => d.Code.Value == "PS0511"));
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        using var harness = new Harness();
        Matrix3x2 identity = Matrix3x2.Identity;
        EdgeList edges = harness.Edges;
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => harness.Flattener.Flatten(null!, in identity, edges));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => harness.Flattener.Flatten(Path.Empty, in identity, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new EdgeList(null!));
    }

    // ------------------------------------------------------------------ allocation

    [TestMethod]
    public void WithAWarmList_FlatteningAllocatesNothing()
    {
        var path = new PathBuilder()
            .MoveTo(V(0, 0))
            .LineTo(V(100, 0))
            .QuadTo(V(150, 50), V(100, 100))
            .CubicTo(V(80, 160), V(20, 160), V(0, 100))
            .Close()
            .MoveTo(V(300, 300))
            .CubicTo(V(300, 600), V(600, 600), V(600, 300))
            .ToPath();
        Matrix3x2 matrix = Matrix3x2.CreateScale(2.5f) * Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateTranslation(7f, 9f);

        using var harness = new Harness();
        for (int i = 0; i < 20; i++)
        {
            _ = harness.Flatten(path, matrix);
        }

        // The measured calls: Clear and Flatten directly, without the harness's lambda or boxing.
        EdgeList edges = harness.Edges;
        DeviceFlattener flattener = harness.Flattener;
        int count = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            edges.Clear();
            flattener.Flatten(path, in matrix, edges);
            count += edges.Count;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsGreaterThan(100, count);
        Assert.AreEqual(0L, allocated, "Flattening allocated " + allocated + " bytes after warm-up.");
    }

    [TestMethod]
    public void CurvesAtTheClamp_AlsoAllocateNothingWhenWarm()
    {
        Path huge = OpenCubic(V(0, 0), V(0, 300_000), V(300_000, 300_000), V(300_000, 0));
        using var harness = new Harness();
        for (int i = 0; i < 5; i++)
        {
            _ = harness.Flatten(huge);
        }

        EdgeList edges = harness.Edges;
        DeviceFlattener flattener = harness.Flattener;
        Matrix3x2 identity = Matrix3x2.Identity;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++)
        {
            edges.Clear();
            flattener.Flatten(huge, in identity, edges);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, allocated, "Flattening allocated " + allocated + " bytes after warm-up.");
    }
}
