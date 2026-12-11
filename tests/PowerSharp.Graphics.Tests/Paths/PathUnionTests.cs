// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-100")]
[Requirement("FR-DLS-021")]
[Requirement("FR-DLS-103")]
[Requirement("TR-DLS-003")]
public sealed class PathUnionTests
{
    // With this tolerance the grid step is 2^-8, so whole-number coordinates come out unchanged.
    private const float Tolerance = 0.1f;

    // ---- Hand-worked outlines -------------------------------------------------------------------------------------------
    // Expected contours have the area on their left (positive signed area for outer contours in the coordinates as given),
    // start at their smallest vertex (x, then y) and are ordered by that vertex.

    [TestMethod]
    public void OverlappingRectangles_GiveOneOutlineAroundBoth()
    {
        Path union = PathGeometry.Union([Rect(0, 0, 40, 20), Rect(20, 10, 60, 30)], Tolerance);

        AssertContours(union, [[(0, 0), (40, 0), (40, 10), (60, 10), (60, 30), (20, 30), (20, 20), (0, 20)]]);
        Assert.AreEqual(1400.0, Contours(union).Sum(SignedArea));
    }

    [TestMethod]
    public void OverlappingRectangles_OfOppositeDirectionsStillUnite()
    {
        // Each path is filled on its own, so a clockwise rectangle does not cancel the overlap of a counterclockwise one.
        Path expected = PathGeometry.Union([Rect(0, 0, 40, 20), Rect(20, 10, 60, 30)], Tolerance);

        Assert.AreEqual(expected, PathGeometry.Union([Rect(0, 0, 40, 20), Reversed(Rect(20, 10, 60, 30))], Tolerance));
        Assert.AreEqual(expected, PathGeometry.Union([Reversed(Rect(20, 10, 60, 30)), Reversed(Rect(0, 0, 40, 20))], Tolerance));
    }

    [TestMethod]
    public void SharedEdge_MergesIntoOneRectangle()
    {
        Path union = PathGeometry.Union([Rect(0, 0, 20, 20), Rect(20, 0, 40, 20), Rect(40, 0, 60, 20)], Tolerance);

        AssertContours(union, [[(0, 0), (60, 0), (60, 20), (0, 20)]]);
    }

    [TestMethod]
    public void PartlySharedEdge_KeepsTheStep()
    {
        Path union = PathGeometry.Union([Rect(0, 0, 20, 20), Reversed(Rect(20, 5, 30, 15))], Tolerance);

        AssertContours(union, [[(0, 0), (20, 0), (20, 5), (30, 5), (30, 15), (20, 15), (20, 20), (0, 20)]]);
    }

    [TestMethod]
    public void TouchingCorners_KeepOneContourPerPiece()
    {
        Path union = PathGeometry.Union([Rect(0, 0, 10, 10), Rect(10, 10, 20, 20)], Tolerance);

        AssertContours(
            union,
            [
                [(0, 0), (10, 0), (10, 10), (0, 10)],
                [(10, 10), (20, 10), (20, 20), (10, 20)],
            ]);
    }

    [TestMethod]
    public void NestedRings_HoleIsClockwiseAndSameDirectionFillsIt()
    {
        Path ring = Combine(Rect(0, 0, 60, 60), Reversed(Rect(20, 20, 40, 40)));
        Path union = PathGeometry.Union([ring], Tolerance);
        AssertContours(
            union,
            [
                [(0, 0), (60, 0), (60, 60), (0, 60)],
                [(20, 20), (20, 40), (40, 40), (40, 20)],
            ]);
        double[] areas = Contours(union).Select(SignedArea).ToArray();
        CollectionAssert.AreEqual(new[] { 3600.0, -400.0 }, areas);

        // An inner ring of the same direction winds twice, which the nonzero rule fills.
        Path doubled = Combine(Rect(0, 0, 60, 60), Rect(20, 20, 40, 40));
        AssertContours(PathGeometry.Union([doubled], Tolerance), [[(0, 0), (60, 0), (60, 60), (0, 60)]]);
    }

    [TestMethod]
    public void NestedRings_IslandInTheHoleAndAPatchOverTheHole()
    {
        Path ring = Combine(Rect(0, 0, 60, 60), Reversed(Rect(20, 20, 40, 40)));

        AssertContours(
            PathGeometry.Union([Rect(25, 25, 35, 35), ring], Tolerance),
            [
                [(0, 0), (60, 0), (60, 60), (0, 60)],
                [(20, 20), (20, 40), (40, 40), (40, 20)],
                [(25, 25), (35, 25), (35, 35), (25, 35)],
            ]);

        // A square over one corner of the hole leaves an L-shaped hole.
        AssertContours(
            PathGeometry.Union([ring, Rect(10, 10, 30, 30)], Tolerance),
            [
                [(0, 0), (60, 0), (60, 60), (0, 60)],
                [(20, 30), (20, 40), (40, 40), (40, 20), (30, 20), (30, 30)],
            ]);

        // A square over the whole hole fills it.
        AssertContours(PathGeometry.Union([ring, Rect(15, 15, 45, 45)], Tolerance), [[(0, 0), (60, 0), (60, 60), (0, 60)]]);
    }

    [TestMethod]
    public void HoleTouchingTheOutline_GivesOneContourThatPassesTheTouchPointTwice()
    {
        // The triangular hole's apex lies on the square's bottom edge; the area around it stays one piece.
        Path square = Combine(Rect(0, 0, 30, 30), Polygon(true, (15, 0), (10, 10), (20, 10)));
        Path union = PathGeometry.Union([square], Tolerance);

        AssertContours(union, [[(0, 0), (15, 0), (10, 10), (20, 10), (15, 0), (30, 0), (30, 30), (0, 30)]]);
        Assert.AreEqual(850.0, SignedArea(Contours(union)[0]));
    }

    [TestMethod]
    public void SelfIntersectingBowTie_BecomesTwoTriangles()
    {
        // The crossing (5, 5) is on the grid; the two lobes wind in opposite directions and both are filled.
        Path bowTie = Polygon(true, (0, 0), (10, 10), (10, 0), (0, 10));
        Path union = PathGeometry.Union([bowTie], Tolerance);

        AssertContours(
            union,
            [
                [(0, 0), (5, 5), (0, 10)],
                [(5, 5), (10, 0), (10, 10)],
            ]);
    }

    [TestMethod]
    public void OpenSubpaths_AreClosedAsAFillClosesThem()
    {
        Path open = Polygon(false, (0, 0), (10, 0), (10, 10), (0, 10));
        AssertContours(PathGeometry.Union([open], Tolerance), [[(0, 0), (10, 0), (10, 10), (0, 10)]]);
    }

    [TestMethod]
    public void StrokedCompoundLine_MatchesTheNonzeroFillOfItsStrokes()
    {
        // A compound line: three parallel strokes of a zigzag with miter joins (each outline overlaps itself at the joins), the
        // middle one overlapping both outer ones, and a separate stroked closed frame that crosses them.
        Path zigzag = Polygon(false, (0, 0), (10, 8), (20, 0), (30, 8), (40, 0));
        var thick = new StrokeStyle(3f, StrokeCap.Flat, StrokeJoin.Miter);
        var thin = new StrokeStyle(1f, StrokeCap.Square, StrokeJoin.Round);
        Path[] strokes =
        [
            Stroker.Stroke(PathTransform.Transform(zigzag, Matrix3x2.CreateTranslation(0f, -1.5f)), thick, Tolerance),
            Stroker.Stroke(zigzag, thin, Tolerance),
            Stroker.Stroke(PathTransform.Transform(zigzag, Matrix3x2.CreateTranslation(0f, 1.5f)), thick, Tolerance),
            Stroker.Stroke(Polygon(true, (5, -5), (35, -5), (35, 12), (5, 12)), new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Round), Tolerance),
        ];

        Path union = PathGeometry.Union(strokes, Tolerance);

        Assert.IsFalse(union.IsEmpty);
        int checkedPoints = AssertMatchesReference(strokes, union, new Random(2024), samples: 4000, margin: 0.05, context: "compound line");
        Assert.IsTrue(checkedPoints > 3000, $"{checkedPoints}");

        // The frame's inner side is a hole of the union where the zigzag bands do not reach.
        Assert.IsTrue(Contours(union).Any(c => SignedArea(c) < 0));
        Assert.AreEqual(union, PathGeometry.Union(strokes.Reverse().ToArray(), Tolerance));
    }

    // ---- Grid, range and arguments --------------------------------------------------------------------------------------

    [TestMethod]
    public void GridStep_IsAPowerOfTwoBelowTheToleranceAndCoversTheRange()
    {
        Assert.AreEqual(1f / 256f, PathUnion.GridStep(0.1f, 60f));
        Assert.AreEqual(1f / 16f, PathUnion.GridStep(1f, 0f));
        Assert.AreEqual(1f / 32f, PathUnion.GridStep(0.99f, 10f));

        // 1e6 < 2^20, so the step becomes 2^(20 - 24): the float spacing of the largest coordinate.
        Assert.AreEqual(1f / 16f, PathUnion.GridStep(0.1f, 1e6f));
        Assert.AreEqual(MathF.ScaleB(1f, 104), PathUnion.GridStep(0.1f, float.MaxValue));
        Assert.AreEqual(float.Epsilon, PathUnion.GridStep(float.Epsilon, 0f));
    }

    [TestMethod]
    public void FarCoordinates_UseACoarserGridAndStayExact()
    {
        const float Offset = 1_000_000f;
        Path union = PathGeometry.Union([Rect(Offset, Offset, Offset + 40, Offset + 20), Rect(Offset + 20, Offset + 10, Offset + 60, Offset + 30)], Tolerance);
        Vector2[] points = union.Points.ToArray();
        Assert.AreEqual(8, points.Length);
        Assert.AreEqual(new Vector2(Offset, Offset), points[0]);
        Assert.AreEqual(new Vector2(Offset + 60, Offset + 30), points[4]);
    }

    [TestMethod]
    public void EmptyAndDegenerateInputs_GiveTheEmptyPath()
    {
        Assert.AreSame(Path.Empty, PathGeometry.Union([], Tolerance));
        Assert.AreSame(Path.Empty, PathGeometry.Union([Path.Empty, Path.Empty], Tolerance));
        Assert.AreSame(Path.Empty, PathGeometry.Union([Polygon(true, (0, 0), (10, 0)), Polygon(false, (3, 3))], Tolerance));
        Assert.AreSame(Path.Empty, PathGeometry.Union([Polygon(true, (0, 0), (10, 0), (20, 0))], Tolerance));
        Assert.AreSame(Path.Empty, PathGeometry.Union([Combine(Rect(0, 0, 10, 10), Reversed(Rect(0, 0, 10, 10)))], Tolerance));

        // Smaller than half a grid step.
        Assert.AreSame(Path.Empty, PathGeometry.Union([Rect(0, 0, 0.001f, 0.001f)], Tolerance));
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PathGeometry.Union(null!, Tolerance));
        Assert.ThrowsExactly<ArgumentException>(() => PathGeometry.Union([Rect(0, 0, 1, 1), null!], Tolerance));
        foreach (float tolerance in new[] { 0f, -0.1f, float.NaN, float.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PathGeometry.Union([Rect(0, 0, 1, 1)], tolerance), $"{tolerance}");
        }
    }

    // ---- Canonical form and determinism ---------------------------------------------------------------------------------

    [TestMethod]
    public void Result_DoesNotDependOnOrderStartPointsOrDirections()
    {
        var random = new Random(8086);
        for (int trial = 0; trial < 60; trial++)
        {
            Path[] paths = RandomPolygonPaths(random, out Vector2[][][] polygons);
            Path union = PathGeometry.Union(paths, Tolerance);

            // Reverse the order of the paths and of their subpaths, rotate every contour's start point and, on even trials, reverse
            // the direction of single-subpath paths (which leaves the nonzero fill of such a path unchanged).
            bool flip = trial % 2 == 0;
            Path[] shuffled = Enumerable.Reverse(polygons)
                .Select(p => Combine(Enumerable.Reverse(p).Select(c => Polygon(true, Rotate(c, flip && p.Length == 1))).ToArray()))
                .ToArray();
            Assert.AreEqual(union, PathGeometry.Union(shuffled, Tolerance), $"trial {trial}");

            // Union is idempotent: the canonical result unions to itself, alone or with itself.
            Assert.AreEqual(union, PathGeometry.Union([union], Tolerance), $"trial {trial}: idempotent");
            Assert.AreEqual(union, PathGeometry.Union([union, union], Tolerance), $"trial {trial}: twice");
            AssertCanonical(union, $"trial {trial}");
        }
    }

    [TestMethod]
    public void SeededUnions_HashIsStable()
    {
        // Flattening, snapping and assembly are exact or correctly rounded, so the points are bit-identical on every platform;
        // this hash was recorded on Windows x64 and fails on any platform or change that alters a single point.
        var random = new Random(31337);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int total = 0;
        Span<byte> bytes = stackalloc byte[8];
        for (int trial = 0; trial < 40; trial++)
        {
            Path[] paths = trial % 2 == 0
                ? RandomPolygonPaths(random, out _)
                : [PathSampling.RandomPath(random, 30), PathSampling.RandomPath(random, 30)];
            Path union = PathGeometry.Union(paths, Tolerance);
            total += union.PointCount;
            foreach (PathVerb verb in union.Verbs)
            {
                bytes[0] = (byte)verb;
                hash.AppendData(bytes[..1]);
            }

            foreach (Vector2 point in union.Points)
            {
                BitConverter.TryWriteBytes(bytes[0..], point.X);
                BitConverter.TryWriteBytes(bytes[4..], point.Y);
                hash.AppendData(bytes);
            }
        }

        string actual = Convert.ToHexString(hash.GetHashAndReset());
        Assert.IsTrue(total > 500, $"{total}");
        Assert.AreEqual(ExpectedHash, actual, $"{total} points");
    }

    private const string ExpectedHash = "E8DD60BFF1C9B31FAFF0AACDD21957BFC223F07212CEC828D8BBF193C8509EC5";

    // ---- Seeded property suites against a point-sampling reference ------------------------------------------------------

    [TestMethod]
    public void RandomPolygons_MatchTheNonzeroFillOfTheInputs()
    {
        var random = new Random(1709);
        var probe = new Random(17);
        int checkedPoints = 0;
        for (int trial = 0; trial < 300; trial++)
        {
            Path[] paths = RandomPolygonPaths(random, out _);
            Path union = PathGeometry.Union(paths, Tolerance);
            checkedPoints += AssertMatchesReference(paths, union, probe, samples: 150, margin: 0.02, context: $"trial {trial}");
            AssertCanonical(union, $"trial {trial}");
        }

        Assert.IsTrue(checkedPoints > 30000, $"{checkedPoints}");
    }

    [TestMethod]
    public void RandomIntegerPolygons_WithSharedEdgesMatchTheNonzeroFillOfTheInputs()
    {
        // Whole-number vertices on a small grid give many shared edges, collinear overlaps and vertices on edges.
        var random = new Random(4242);
        var probe = new Random(42);
        for (int trial = 0; trial < 200; trial++)
        {
            Path[] paths = RandomPolygonPaths(random, out _, integer: true);
            Path union = PathGeometry.Union(paths, Tolerance);
            AssertMatchesReference(paths, union, probe, samples: 150, margin: 0.02, context: $"trial {trial}");
            AssertCanonical(union, $"trial {trial}");
            foreach (Vector2 point in union.Points)
            {
                // Every output coordinate is a multiple of the grid step 2^-8.
                Assert.AreEqual(Math.Round(point.X * 256.0), point.X * 256.0, $"trial {trial}");
                Assert.AreEqual(Math.Round(point.Y * 256.0), point.Y * 256.0, $"trial {trial}");
            }
        }
    }

    [TestMethod]
    public void RandomCurvedPaths_MatchTheNonzeroFillOfTheInputs()
    {
        var random = new Random(65537);
        var probe = new Random(99);
        int checkedPoints = 0;
        for (int trial = 0; trial < 120; trial++)
        {
            Path[] paths = Enumerable.Range(0, random.Next(1, 4)).Select(_ => PathSampling.RandomPath(random, 30)).ToArray();
            Path union = PathGeometry.Union(paths, Tolerance);

            // The reference samples the true curves; the union follows them within the flattening tolerance plus snapping drift.
            checkedPoints += AssertMatchesReference(paths, union, probe, samples: 150, margin: Tolerance + 0.05, context: $"trial {trial}");
            AssertCanonical(union, $"trial {trial}");
        }

        Assert.IsTrue(checkedPoints > 10000, $"{checkedPoints}");
    }

    [TestMethod]
    public void OverlappingCirclesOfBothDirections_MatchTheNonzeroFillOfTheInputs()
    {
        // Separate paths of one circle each, some clockwise, plus one path holding several circles whose overlaps wind 2 or 0.
        var random = new Random(77);
        var paths = new List<Path>();
        var several = new PathBuilder();
        for (int i = 0; i < 16; i++)
        {
            var center = new Vector2((float)(random.NextDouble() * 60.0), (float)(random.NextDouble() * 60.0));
            float radius = (float)(5.0 + (random.NextDouble() * 20.0));
            float sweep = i % 3 == 0 ? -2f * MathF.PI : 2f * MathF.PI;
            PathBuilder builder = i < 12 ? new PathBuilder() : several;
            builder.MoveTo(center + new Vector2(radius, 0f)).ArcTo(center, new Vector2(radius, radius), 0f, 0f, sweep).Close();
            if (i < 12)
            {
                paths.Add(builder.ToPath());
            }
        }

        paths.Add(several.ToPath());
        Path union = PathGeometry.Union(paths, Tolerance);

        int checkedPoints = AssertMatchesReference(paths.ToArray(), union, new Random(5), samples: 3000, margin: Tolerance + 0.05, context: "circles");
        Assert.IsTrue(checkedPoints > 2500, $"{checkedPoints}");
        AssertCanonical(union, "circles");
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------

    // A rectangle wound counterclockwise in a y-up system (positive signed area).
    private static Path Rect(float x0, float y0, float x1, float y1)
    {
        return Polygon(true, (x0, y0), (x1, y0), (x1, y1), (x0, y1));
    }

    private static Path Polygon(bool closed, params (float X, float Y)[] points)
    {
        return Polygon(closed, points.Select(p => new Vector2(p.X, p.Y)).ToArray());
    }

    private static Path Polygon(bool closed, Vector2[] points)
    {
        var builder = new PathBuilder();
        builder.MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(points[i]);
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    // The contour started at its second point, optionally traversed backward.
    private static Vector2[] Rotate(Vector2[] contour, bool reverse)
    {
        Vector2[] rotated = contour.Skip(1).Concat(contour.Take(1)).ToArray();
        return reverse ? Enumerable.Reverse(rotated).ToArray() : rotated;
    }

    // The same polygons in reverse order of their points.
    private static Path Reversed(Path path)
    {
        return Combine(Contours(path).Select(c => Polygon(true, c.Reverse().ToArray())).ToArray());
    }

    private static Path Combine(params Path[] paths)
    {
        var builder = new PathBuilder();
        foreach (Path path in paths)
        {
            foreach (Vector2[] contour in Contours(path))
            {
                builder.MoveTo(contour[0]);
                foreach (Vector2 point in contour.Skip(1))
                {
                    builder.LineTo(point);
                }

                builder.Close();
            }
        }

        return builder.ToPath();
    }

    // The polygons of a path made of straight segments only, one per subpath, without the repeated start point.
    private static List<Vector2[]> Contours(Path path)
    {
        var result = new List<Vector2[]>();
        var current = new List<Vector2>();
        int next = 0;
        ReadOnlySpan<Vector2> points = path.Points;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    if (current.Count > 0)
                    {
                        result.Add(current.ToArray());
                    }

                    current.Clear();
                    current.Add(points[next++]);
                    break;
                case PathVerb.LineTo:
                    current.Add(points[next++]);
                    break;
                case PathVerb.Close:
                    break;
                default:
                    throw new AssertFailedException($"Unexpected verb {verb} in a polygon path.");
            }
        }

        if (current.Count > 0)
        {
            result.Add(current.ToArray());
        }

        return result;
    }

    // The polygons that a fill of the path draws: every subpath sampled densely along its true curves, closed implicitly.
    private static List<(double X, double Y)[]> SampledPolygons(Path path)
    {
        const int Samples = 64;
        var result = new List<(double X, double Y)[]>();
        var current = new List<(double X, double Y)>();
        Vector2[] points = path.Points.ToArray();
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            (double X, double Y) last = current.Count > 0 ? current[^1] : default;
            switch (verb)
            {
                case PathVerb.MoveTo:
                    if (current.Count > 0)
                    {
                        result.Add(current.ToArray());
                    }

                    current.Clear();
                    current.Add((points[next].X, points[next].Y));
                    next++;
                    break;
                case PathVerb.LineTo:
                    current.Add((points[next].X, points[next].Y));
                    next++;
                    break;
                case PathVerb.QuadTo:
                    {
                        Vector2 c = points[next];
                        Vector2 e = points[next + 1];
                        next += 2;
                        for (int i = 1; i <= Samples; i++)
                        {
                            double t = i / (double)Samples;
                            double u = 1 - t;
                            current.Add((
                                (u * u * last.X) + (2 * u * t * c.X) + (t * t * e.X),
                                (u * u * last.Y) + (2 * u * t * c.Y) + (t * t * e.Y)));
                        }

                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        Vector2 c1 = points[next];
                        Vector2 c2 = points[next + 1];
                        Vector2 e = points[next + 2];
                        next += 3;
                        for (int i = 1; i <= Samples; i++)
                        {
                            double t = i / (double)Samples;
                            double u = 1 - t;
                            current.Add((
                                (u * u * u * last.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * e.X),
                                (u * u * u * last.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * e.Y)));
                        }

                        break;
                    }

                default:
                    break;
            }
        }

        if (current.Count > 0)
        {
            result.Add(current.ToArray());
        }

        return result;
    }

    // One to four paths of one to three random polygons each (self-intersecting, of either direction).
    private static Path[] RandomPolygonPaths(Random random, out Vector2[][][] polygons, bool integer = false)
    {
        int count = random.Next(1, 5);
        polygons = new Vector2[count][][];
        var paths = new Path[count];
        for (int p = 0; p < count; p++)
        {
            int subpaths = random.Next(1, 4);
            polygons[p] = new Vector2[subpaths][];
            for (int s = 0; s < subpaths; s++)
            {
                int n = random.Next(3, 9);
                polygons[p][s] = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    polygons[p][s][i] = integer
                        ? new Vector2(random.Next(0, 16), random.Next(0, 16))
                        : new Vector2((float)(random.NextDouble() * 20.0), (float)(random.NextDouble() * 20.0));
                }
            }

            paths[p] = Combine(polygons[p].Select(c => Polygon(true, c)).ToArray());
        }

        return paths;
    }

    private static double SignedArea(Vector2[] contour)
    {
        double twice = 0;
        for (int i = 0; i < contour.Length; i++)
        {
            Vector2 a = contour[i];
            Vector2 b = contour[(i + 1) % contour.Length];
            twice += ((double)a.X * b.Y) - ((double)b.X * a.Y);
        }

        return twice / 2;
    }

    // The winding number of closed polygons around a point, by the crossing rule along a horizontal ray toward +x.
    private static int Winding(IEnumerable<(double X, double Y)[]> polygons, double x, double y)
    {
        int winding = 0;
        foreach ((double X, double Y)[] polygon in polygons)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                (double ax, double ay) = polygon[i];
                (double bx, double by) = polygon[(i + 1) % polygon.Length];
                double cross = ((bx - ax) * (y - ay)) - ((x - ax) * (by - ay));
                if (ay <= y)
                {
                    if (by > y && cross > 0)
                    {
                        winding++;
                    }
                }
                else if (by <= y && cross < 0)
                {
                    winding--;
                }
            }
        }

        return winding;
    }

    private static double Distance(IEnumerable<(double X, double Y)[]> polygons, double x, double y)
    {
        double best = double.PositiveInfinity;
        foreach ((double X, double Y)[] polygon in polygons)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                (double ax, double ay) = polygon[i];
                (double bx, double by) = polygon[(i + 1) % polygon.Length];
                double dx = bx - ax;
                double dy = by - ay;
                double lengthSquared = (dx * dx) + (dy * dy);
                double t = lengthSquared > 0 ? Math.Clamp((((x - ax) * dx) + ((y - ay) * dy)) / lengthSquared, 0.0, 1.0) : 0.0;
                double fx = x - ax - (dx * t);
                double fy = y - ay - (dy * t);
                best = Math.Min(best, Math.Sqrt((fx * fx) + (fy * fy)));
            }
        }

        return best;
    }

    // Samples random points around the inputs, skips those within the margin of an input edge and checks that the union's winding
    // is 1 where some input path has nonzero winding and 0 elsewhere. Returns the number of points checked.
    private static int AssertMatchesReference(Path[] inputs, Path union, Random probe, int samples, double margin, string context)
    {
        List<(double X, double Y)[]>[] reference = inputs.Select(SampledPolygons).ToArray();
        (double X, double Y)[][] all = reference.SelectMany(r => r).ToArray();
        (double X, double Y)[][] result = Contours(union).Select(c => c.Select(v => ((double)v.X, (double)v.Y)).ToArray()).ToArray();
        if (all.Length == 0)
        {
            Assert.IsTrue(union.IsEmpty, context);
            return 0;
        }

        double minX = all.SelectMany(p => p).Min(v => v.X) - 1;
        double maxX = all.SelectMany(p => p).Max(v => v.X) + 1;
        double minY = all.SelectMany(p => p).Min(v => v.Y) - 1;
        double maxY = all.SelectMany(p => p).Max(v => v.Y) + 1;
        int checkedPoints = 0;
        for (int k = 0; k < samples; k++)
        {
            double x = minX + (probe.NextDouble() * (maxX - minX));
            double y = minY + (probe.NextDouble() * (maxY - minY));
            if (Distance(all, x, y) < margin)
            {
                continue;
            }

            bool inside = reference.Any(polygons => Winding(polygons, x, y) != 0);
            Assert.AreEqual(inside ? 1 : 0, Winding(result, x, y), $"{context}: winding at ({x}, {y})");
            checkedPoints++;
        }

        return checkedPoints;
    }

    // Checks the canonical form: no consecutive collinear vertices, every contour starts at its smallest vertex (x, then y) and
    // the contours are sorted by their first two vertices.
    private static void AssertCanonical(Path union, string context)
    {
        List<Vector2[]> contours = Contours(union);
        for (int c = 0; c < contours.Count; c++)
        {
            Vector2[] contour = contours[c];
            Assert.IsTrue(contour.Length >= 3, $"{context}: contour {c} has {contour.Length} points");
            for (int i = 0; i < contour.Length; i++)
            {
                Vector2 a = contour[(i + contour.Length - 1) % contour.Length];
                Vector2 b = contour[i];
                Vector2 n = contour[(i + 1) % contour.Length];
                double cross = (((double)b.X - a.X) * ((double)n.Y - b.Y)) - (((double)b.Y - a.Y) * ((double)n.X - b.X));
                double dot = (((double)b.X - a.X) * ((double)n.X - b.X)) + (((double)b.Y - a.Y) * ((double)n.Y - b.Y));
                Assert.IsFalse(cross == 0 && dot > 0, $"{context}: contour {c} goes straight on at {b}");
                Assert.IsTrue(ComparePoints(contour[0], b) <= 0, $"{context}: contour {c} does not start at its smallest vertex");
            }

            if (c > 0)
            {
                Vector2[] previous = contours[c - 1];
                int order = ComparePoints(previous[0], contour[0]);
                Assert.IsTrue(order < 0 || (order == 0 && ComparePoints(previous[1], contour[1]) < 0), $"{context}: contours {c - 1} and {c} out of order");
            }
        }
    }

    private static int ComparePoints(Vector2 a, Vector2 b)
    {
        return a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
    }

    private static void AssertContours(Path union, (float X, float Y)[][] expected)
    {
        string Format(IEnumerable<IEnumerable<(float X, float Y)>> contours)
        {
            return string.Join(" | ", contours.Select(c => string.Join(" ", c.Select(p => FormattableString.Invariant($"({p.X}, {p.Y})")))));
        }

        Assert.AreEqual(Format(expected), Format(Contours(union).Select(c => c.Select(v => (v.X, v.Y)))));
        Assert.AreEqual(expected.Length, union.SubpathCount);
    }
}
