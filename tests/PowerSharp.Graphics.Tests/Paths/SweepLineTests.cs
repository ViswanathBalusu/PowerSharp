// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paths;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-100")]
[Requirement("FR-DLS-103")]
[Requirement("TR-DLS-003")]
public sealed partial class SweepLineTests
{
    // ---- Hand-built cases (grid step 1, so grid units equal input units) -----------------------------------------------

    [TestMethod]
    public void CrossingRectangles_SplitAtTheCrossingsWithWindingTwoInTheOverlap()
    {
        // A = [0, 40] x [0, 20] and B = [20, 60] x [10, 30], both counterclockwise in a y-up system (positive winding).
        SweepEdge[] edges = Split(1f, Rect(0, 0, 40, 20), Rect(20, 10, 60, 30));

        SweepEdge[] expected =
        [
            E(0, 0, 0, 20, 0, 1),
            E(0, 0, 40, 0, 1, 0),
            E(0, 20, 20, 20, 0, 1),
            E(20, 10, 20, 20, 1, 2),
            E(20, 10, 40, 10, 2, 1),
            E(20, 20, 20, 30, 0, 1),
            E(20, 20, 40, 20, 1, 2),
            E(20, 30, 60, 30, 0, 1),
            E(40, 0, 40, 10, 1, 0),
            E(40, 10, 40, 20, 2, 1),
            E(40, 10, 60, 10, 1, 0),
            E(60, 10, 60, 30, 1, 0),
        ];
        AssertEdges(expected, edges);
        AssertValid(edges, Rect(0, 0, 40, 20), Rect(20, 10, 60, 30));
    }

    [TestMethod]
    public void CrossingOffTheGrid_IsRoundedHalfUpAndBothEdgesPassThroughIt()
    {
        // (0, 0)-(7, 2) and (0, 2)-(7, 0) cross at (3.5, 1), which rounds to (4, 1); the upper edges cross at (3.5, 3) -> (4, 3).
        Vector2[] first = Poly(0, 0, 7, 2, 0, 4);
        Vector2[] second = Poly(0, 2, 7, 0, 7, 4);
        SweepEdge[] edges = Split(1f, first, second);

        GridPoint[] vertices = edges.SelectMany(e => new[] { e.From, e.To }).Distinct().ToArray();
        CollectionAssert.Contains(vertices, new GridPoint(4, 1));
        CollectionAssert.Contains(vertices, new GridPoint(4, 3));
        Assert.IsFalse(vertices.Contains(new GridPoint(3, 1)));

        AssertHasEdge(edges, 0, 0, 4, 1);
        AssertHasEdge(edges, 4, 1, 7, 2);
        AssertHasEdge(edges, 0, 2, 4, 1);
        AssertHasEdge(edges, 4, 1, 7, 0);
        AssertHasEdge(edges, 4, 3, 7, 4);
        AssertValid(edges, first, second);
        AssertMatchesReference(1f, first, second);
    }

    [TestMethod]
    public void SharedEdge_OppositeDirectionsCancelAndTheOuterBoundaryRemains()
    {
        SweepEdge[] edges = Split(1f, Rect(0, 0, 20, 20), Rect(20, 0, 40, 20));

        SweepEdge[] expected =
        [
            E(0, 0, 0, 20, 0, 1),
            E(0, 0, 20, 0, 1, 0),
            E(0, 20, 20, 20, 0, 1),
            E(20, 0, 40, 0, 1, 0),
            E(20, 20, 40, 20, 0, 1),
            E(40, 0, 40, 20, 1, 0),
        ];
        AssertEdges(expected, edges);
    }

    [TestMethod]
    public void CoincidentOutlines_SumWhenAlignedAndCancelWhenOpposed()
    {
        SweepEdge[] twice = Split(1f, Rect(0, 0, 20, 10), Rect(0, 0, 20, 10));
        SweepEdge[] expected =
        [
            E(0, 0, 0, 10, 0, 2),
            E(0, 0, 20, 0, 2, 0),
            E(0, 10, 20, 10, 0, 2),
            E(20, 0, 20, 10, 2, 0),
        ];
        AssertEdges(expected, twice);
        Assert.IsTrue(twice.All(e => Math.Abs(e.Weight) == 2));

        Vector2[] reversed = Rect(0, 0, 20, 10).Reverse().ToArray();
        Assert.AreEqual(0, Split(1f, Rect(0, 0, 20, 10), reversed).Length);
    }

    [TestMethod]
    public void CollinearOverlap_IsSplitAtTheInnerEndPointsAndTheSharedPieceCountsTwice()
    {
        // A = [0, 40] x [0, 20] and B = [10, 30] x [0, 10] share part of their bottom edges.
        SweepEdge[] edges = Split(1f, Rect(0, 0, 40, 20), Rect(10, 0, 30, 10));

        SweepEdge[] expected =
        [
            E(0, 0, 0, 20, 0, 1),
            E(0, 0, 10, 0, 1, 0),
            E(0, 20, 40, 20, 0, 1),
            E(10, 0, 10, 10, 1, 2),
            E(10, 0, 30, 0, 2, 0),
            E(10, 10, 30, 10, 1, 2),
            E(30, 0, 30, 10, 2, 1),
            E(30, 0, 40, 0, 1, 0),
            E(40, 0, 40, 20, 1, 0),
        ];
        AssertEdges(expected, edges);
        AssertValid(edges, Rect(0, 0, 40, 20), Rect(10, 0, 30, 10));
    }

    [TestMethod]
    public void VertexOnEdge_SplitsTheEdgeAtTheVertex()
    {
        // The triangle's lowest vertex (20, 20) touches the interior of the rectangle's top edge.
        Vector2[] triangle = Poly(20, 20, 30, 30, 10, 30);
        SweepEdge[] edges = Split(1f, Rect(0, 0, 40, 20), triangle);

        SweepEdge[] expected =
        [
            E(0, 0, 0, 20, 0, 1),
            E(0, 0, 40, 0, 1, 0),
            E(0, 20, 20, 20, 0, 1),
            E(10, 30, 20, 20, 1, 0),
            E(10, 30, 30, 30, 0, 1),
            E(20, 20, 30, 30, 1, 0),
            E(20, 20, 40, 20, 0, 1),
            E(40, 0, 40, 20, 1, 0),
        ];
        AssertEdges(expected, edges);
        AssertValid(edges, Rect(0, 0, 40, 20), triangle);
    }

    [TestMethod]
    public void NestedRings_InnerRegionWindsTwiceOrIsAHole()
    {
        SweepEdge[] same = Split(1f, Rect(0, 0, 60, 60), Rect(20, 20, 40, 40));
        SweepEdge[] expectedSame =
        [
            E(0, 0, 0, 60, 0, 1),
            E(0, 0, 60, 0, 1, 0),
            E(0, 60, 60, 60, 0, 1),
            E(20, 20, 20, 40, 1, 2),
            E(20, 20, 40, 20, 2, 1),
            E(20, 40, 40, 40, 1, 2),
            E(40, 20, 40, 40, 2, 1),
            E(60, 0, 60, 60, 1, 0),
        ];
        AssertEdges(expectedSame, same);

        Vector2[] hole = Rect(20, 20, 40, 40).Reverse().ToArray();
        SweepEdge[] holed = Split(1f, Rect(0, 0, 60, 60), hole);
        SweepEdge[] expectedHole =
        [
            E(0, 0, 0, 60, 0, 1),
            E(0, 0, 60, 0, 1, 0),
            E(0, 60, 60, 60, 0, 1),
            E(20, 20, 20, 40, 1, 0),
            E(20, 20, 40, 20, 0, 1),
            E(20, 40, 40, 40, 1, 0),
            E(40, 20, 40, 40, 0, 1),
            E(60, 0, 60, 60, 1, 0),
        ];
        AssertEdges(expectedHole, holed);
    }

    [TestMethod]
    public void ManyEdgesThroughOnePoint_AllEndThereAndWindingsMatch()
    {
        // Six triangles, each with an edge from -d to d through the origin and its third vertex at d turned by 90 degrees.
        (int X, int Y)[] directions = [(30, 0), (0, 30), (30, 30), (30, -30), (30, 12), (12, 30)];
        Vector2[][] triangles = directions.Select(d => Poly(-d.X, -d.Y, d.X, d.Y, -d.Y, d.X)).ToArray();
        SweepEdge[] edges = Split(1f, triangles);

        var origin = new GridPoint(0, 0);
        Assert.IsTrue(edges.Count(e => e.From == origin || e.To == origin) >= 8);
        foreach (SweepEdge edge in edges)
        {
            // No edge passes through the origin without ending there.
            bool endsThere = edge.From == origin || edge.To == origin;
            Assert.IsTrue(endsThere || Orient(edge.From, edge.To, origin) != 0 || !ProjectsInside(edge, origin), $"{edge}");
        }

        AssertValid(edges, triangles);
        AssertMatchesReference(1f, triangles);
    }

    [TestMethod]
    public void VerticalEdges_OnOneLineAreMergedAndSplit()
    {
        // Three rectangles stacked on x = 10 with overlapping vertical edges and a column touching them from the right.
        Vector2[][] rects = [Rect(0, 0, 10, 30), Rect(0, 10, 10, 50), Rect(10, 20, 20, 40)];
        SweepEdge[] edges = Split(1f, rects);
        AssertHasEdge(edges, 10, 0, 10, 10);
        AssertHasEdge(edges, 10, 10, 10, 20);
        AssertHasEdge(edges, 10, 40, 10, 50);
        AssertValid(edges, rects);
        AssertMatchesReference(1f, rects);
    }

    [TestMethod]
    public void DegenerateSubpaths_FillNothing()
    {
        Assert.AreEqual(0, Split(1f).Length);
        Assert.AreEqual(0, Split(1f, Poly(5, 5)).Length);
        Assert.AreEqual(0, Split(1f, Poly(0, 0, 10, 0)).Length);
        Assert.AreEqual(0, Split(1f, Poly(0, 0, 10, 0, 20, 0)).Length);

        // Points closer than half a grid step collapse to one grid point.
        Assert.AreEqual(0, Split(1f, Poly(0, 0, 0.2f, 0.1f, 0.1f, 0.3f)).Length);
    }

    [TestMethod]
    public void OpenSubpaths_AreFilledAsClosed()
    {
        Vector2[] square = Rect(0, 0, 10, 10);
        FlatSubpath[] open = [new FlatSubpath(0, 4, IsClosed: false)];
        FlatSubpath[] closed = [new FlatSubpath(0, 4, IsClosed: true)];
        var a = new ArrayBufferWriter<SweepEdge>();
        var b = new ArrayBufferWriter<SweepEdge>();
        SweepLine.Split(square, open, 1f, a);
        SweepLine.Split(square, closed, 1f, b);
        CollectionAssert.AreEqual(b.WrittenSpan.ToArray(), a.WrittenSpan.ToArray());
        Assert.AreEqual(4, a.WrittenCount);
    }

    // ---- Snapping -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Snap_RoundsToTheNearestGridPointWithHalvesToEven()
    {
        Assert.AreEqual(new GridPoint(2, -2), SweepLine.Snap(new Vector2(2.5f, -2.5f), 1f));
        Assert.AreEqual(new GridPoint(4, -4), SweepLine.Snap(new Vector2(3.5f, -3.5f), 1f));
        Assert.AreEqual(new GridPoint(1, 3), SweepLine.Snap(new Vector2(0.3f, 0.7f), 0.25f));
        Assert.AreEqual(new Vector2(0.75f, -1.25f), SweepLine.ToPoint(new GridPoint(3, -5), 0.25f));
        Assert.AreEqual(new GridPoint(SweepLine.MaxGridCoordinate, -SweepLine.MaxGridCoordinate), SweepLine.Snap(new Vector2(SweepLine.MaxGridCoordinate, -SweepLine.MaxGridCoordinate), 1f));
    }

    [TestMethod]
    public void Arguments_AreValidated()
    {
        Vector2[] points = Rect(0, 0, 10, 10);
        FlatSubpath[] subpaths = [new FlatSubpath(0, 4, true)];
        var writer = new ArrayBufferWriter<SweepEdge>();

        Assert.ThrowsExactly<ArgumentNullException>(() => SweepLine.Split(points, subpaths, 1f, null!));
        foreach (float step in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Split(points, subpaths, step, writer), $"{step}");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Snap(Vector2.Zero, step), $"{step}");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.ToPoint(default, step), $"{step}");
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Split(points, [new FlatSubpath(2, 3, true)], 1f, writer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Split(points, [new FlatSubpath(-1, 2, true)], 1f, writer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Split(points, [new FlatSubpath(0, -1, true)], 1f, writer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Split([new Vector2(float.NaN, 0f), Vector2.One, Vector2.UnitX], [new FlatSubpath(0, 3, true)], 1f, writer));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Snap(new Vector2(0f, 1e9f), 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SweepLine.Snap(new Vector2(float.PositiveInfinity, 0f), 1f));
        Assert.AreEqual(0, writer.WrittenCount);
    }

    // ---- Determinism ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Output_DoesNotDependOnSubpathOrderOrStartPoints()
    {
        var random = new Random(4127);
        for (int trial = 0; trial < 40; trial++)
        {
            Vector2[][] polygons = RandomPolygons(random, integer: trial % 2 == 0);
            Vector2[][] shuffled = polygons
                .Select(p => p.Skip(1).Concat(p.Take(1)).ToArray())
                .Reverse()
                .ToArray();
            float step = trial % 2 == 0 ? 1f : 1f / 64f;
            CollectionAssert.AreEqual(Split(step, polygons), Split(step, shuffled), $"trial {trial}");
        }
    }

    [TestMethod]
    [Requirement("FR-DLS-103")]
    public void SeededScene_HashIsStable()
    {
        // The output is integer arithmetic after one correctly rounded division per coordinate, so it is bit-identical on every
        // platform; this hash was recorded on Windows x64 and fails on any platform or change that alters a single edge.
        var random = new Random(9001);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int total = 0;
        Span<byte> bytes = stackalloc byte[24];
        for (int trial = 0; trial < 60; trial++)
        {
            bool integer = trial % 3 == 0;
            SweepEdge[] edges = Split(integer ? 1f : 1f / 64f, RandomPolygons(random, integer));
            total += edges.Length;
            foreach (SweepEdge edge in edges)
            {
                BitConverter.TryWriteBytes(bytes[0..], edge.From.X);
                BitConverter.TryWriteBytes(bytes[4..], edge.From.Y);
                BitConverter.TryWriteBytes(bytes[8..], edge.To.X);
                BitConverter.TryWriteBytes(bytes[12..], edge.To.Y);
                BitConverter.TryWriteBytes(bytes[16..], edge.WindingLeft);
                BitConverter.TryWriteBytes(bytes[20..], edge.WindingRight);
                hash.AppendData(bytes);
            }
        }

        string actual = Convert.ToHexString(hash.GetHashAndReset());
        Assert.IsTrue(total > 1000);
        Assert.AreEqual(ExpectedSceneHash, actual, $"{total} edges");
    }

    private const string ExpectedSceneHash = "316B7C1A60585BC74FB4D89A9A29C395B95475D49B1692E7F2CBAD84C5299FE0";

    // ---- Property suites against the brute-force reference -------------------------------------------------------------

    [TestMethod]
    public void RandomIntegerPolygons_MatchTheReferenceAndTheInputWinding()
    {
        // Integer coordinates on a small grid give many collinear overlaps, shared vertices and vertices on edges.
        var random = new Random(1234);
        for (int trial = 0; trial < 150; trial++)
        {
            Vector2[][] polygons = RandomPolygons(random, integer: true);
            SweepEdge[] edges = AssertMatchesReference(1f, polygons);
            AssertValid(edges, polygons, $"trial {trial}");
        }
    }

    [TestMethod]
    public void RandomFloatPolygons_MatchTheReferenceAndTheInputWinding()
    {
        // Generic coordinates: almost every crossing is rounded to the grid.
        var random = new Random(5678);
        for (int trial = 0; trial < 150; trial++)
        {
            Vector2[][] polygons = RandomPolygons(random, integer: false);
            SweepEdge[] edges = AssertMatchesReference(1f / 64f, polygons);
            AssertValid(edges, polygons.Select(p => p.Select(v => v * 64f).ToArray()).ToArray(), $"trial {trial}");
        }
    }

    [TestMethod]
    public void FlattenedCircles_MatchTheReferenceAndTheInputWinding()
    {
        var random = new Random(77);
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        var builder = new PathBuilder();
        for (int i = 0; i < 14; i++)
        {
            var center = new Vector2((float)(random.NextDouble() * 60.0), (float)(random.NextDouble() * 60.0));
            float radius = (float)(5.0 + (random.NextDouble() * 20.0));
            float sweep = i % 3 == 0 ? -2f * MathF.PI : 2f * MathF.PI;
            builder.MoveTo(center + new Vector2(radius, 0f)).ArcTo(center, new Vector2(radius, radius), 0f, 0f, sweep).Close();
        }

        var path = builder.ToPath();
        Flattener.Flatten(path, 0.05f, points, subpaths);
        Vector2[] flat = points.WrittenSpan.ToArray();
        FlatSubpath[] runs = subpaths.WrittenSpan.ToArray();
        Vector2[][] polygons = runs.Select(r => flat.AsSpan(r.Start, r.Count).ToArray()).ToArray();

        const float Step = 1f / 128f;
        SweepEdge[] edges = AssertMatchesReference(Step, polygons);
        Assert.IsTrue(edges.Length > flat.Length);
        Assert.IsTrue(edges.Any(e => e.WindingLeft >= 3 || e.WindingRight >= 3));
        Assert.IsTrue(edges.Any(e => e.WindingLeft < 0 || e.WindingRight < 0));
        AssertValid(edges, polygons.Select(p => p.Select(v => v * 128f).ToArray()).ToArray(), "circles", checkPairs: false);
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------

    private static SweepEdge E(int x0, int y0, int x1, int y1, int left, int right)
    {
        return new SweepEdge(new GridPoint(x0, y0), new GridPoint(x1, y1), left, right);
    }

    private static Vector2[] Poly(params float[] xy)
    {
        var result = new Vector2[xy.Length / 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = new Vector2(xy[2 * i], xy[(2 * i) + 1]);
        }

        return result;
    }

    // A rectangle wound counterclockwise in a y-up system, which gives it winding +1.
    private static Vector2[] Rect(float x0, float y0, float x1, float y1)
    {
        return Poly(x0, y0, x1, y0, x1, y1, x0, y1);
    }

    private static (Vector2[] Points, FlatSubpath[] Subpaths) Pack(Vector2[][] polygons)
    {
        var points = new List<Vector2>();
        var subpaths = new List<FlatSubpath>();
        foreach (Vector2[] polygon in polygons)
        {
            subpaths.Add(new FlatSubpath(points.Count, polygon.Length, IsClosed: true));
            points.AddRange(polygon);
        }

        return (points.ToArray(), subpaths.ToArray());
    }

    private static SweepEdge[] Split(float gridStep, params Vector2[][] polygons)
    {
        (Vector2[] points, FlatSubpath[] subpaths) = Pack(polygons);
        var writer = new ArrayBufferWriter<SweepEdge>();
        SweepLine.Split(points, subpaths, gridStep, writer);
        return writer.WrittenSpan.ToArray();
    }

    private static Vector2[][] RandomPolygons(Random random, bool integer)
    {
        int count = random.Next(1, 5);
        var polygons = new Vector2[count][];
        for (int p = 0; p < count; p++)
        {
            int n = random.Next(3, 10);
            polygons[p] = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                polygons[p][i] = integer
                    ? new Vector2(random.Next(0, 25), random.Next(0, 25))
                    : new Vector2((float)(random.NextDouble() * 2.0), (float)(random.NextDouble() * 2.0));
            }
        }

        return polygons;
    }

    private static void AssertEdges(SweepEdge[] expected, SweepEdge[] actual)
    {
        Assert.AreEqual(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, actual));
    }

    private static void AssertHasEdge(SweepEdge[] edges, int x0, int y0, int x1, int y1)
    {
        var from = new GridPoint(x0, y0);
        var to = new GridPoint(x1, y1);
        Assert.IsTrue(edges.Any(e => e.From == from && e.To == to), $"missing edge {from} -> {to}");
    }

    private static long Orient(GridPoint a, GridPoint b, GridPoint c)
    {
        return (((long)b.X - a.X) * ((long)c.Y - a.Y)) - (((long)b.Y - a.Y) * ((long)c.X - a.X));
    }

    // True when c projects strictly between the end points of the edge.
    private static bool ProjectsInside(SweepEdge edge, GridPoint c)
    {
        long dx = (long)edge.To.X - edge.From.X;
        long dy = (long)edge.To.Y - edge.From.Y;
        long t = (((long)c.X - edge.From.X) * dx) + (((long)c.Y - edge.From.Y) * dy);
        return t > 0 && t < (dx * dx) + (dy * dy);
    }

    private static int CompareEnds(SweepEdge a, SweepEdge b)
    {
        int c = a.From.X.CompareTo(b.From.X);
        c = c != 0 ? c : a.From.Y.CompareTo(b.From.Y);
        c = c != 0 ? c : a.To.X.CompareTo(b.To.X);
        return c != 0 ? c : a.To.Y.CompareTo(b.To.Y);
    }

    // Checks that the output is a valid labelled planar subdivision of the input given in grid units:
    // canonical, sorted and unique edges; edges that meet only at shared end points; every vertex at least half a grid unit
    // (in each axis) away from the edges that do not end at it; balanced weights at every vertex; side labels that equal the
    // winding of the edge set just beside each edge; and the winding of the edge set equal to the input's winding at random
    // points well away from the input edges.
    private static void AssertValid(SweepEdge[] edges, params Vector2[][] inputInGridUnits)
    {
        AssertValid(edges, inputInGridUnits, string.Empty);
    }

    private static void AssertValid(SweepEdge[] edges, Vector2[][] inputInGridUnits, string context, bool checkPairs = true)
    {
        var balance = new Dictionary<GridPoint, int>();
        for (int i = 0; i < edges.Length; i++)
        {
            SweepEdge e = edges[i];
            Assert.IsTrue(e.From.X < e.To.X || (e.From.X == e.To.X && e.From.Y < e.To.Y), $"{context}: not canonical {e}");
            Assert.AreNotEqual(0, e.Weight, $"{context}: zero weight {e}");
            if (i > 0)
            {
                Assert.IsTrue(CompareEnds(edges[i - 1], e) < 0, $"{context}: not sorted or duplicate at {i}");
            }

            balance[e.From] = balance.GetValueOrDefault(e.From) - e.Weight;
            balance[e.To] = balance.GetValueOrDefault(e.To) + e.Weight;
        }

        foreach (KeyValuePair<GridPoint, int> vertex in balance)
        {
            Assert.AreEqual(0, vertex.Value, $"{context}: unbalanced vertex {vertex.Key}");
        }

        if (checkPairs)
        {
            GridPoint[] vertices = balance.Keys.ToArray();
            for (int i = 0; i < edges.Length; i++)
            {
                for (int j = i + 1; j < edges.Length; j++)
                {
                    Assert.IsFalse(MeetOutsideSharedEnds(edges[i], edges[j]), $"{context}: {edges[i]} meets {edges[j]}");
                }

                foreach (GridPoint v in vertices)
                {
                    if (v != edges[i].From && v != edges[i].To)
                    {
                        Assert.IsFalse(ReferenceSweep.TouchesCell(edges[i].From, edges[i].To, v), $"{context}: {edges[i]} passes by vertex {v}");
                    }
                }
            }
        }

        // Side labels against the geometric winding of the edge set a tiny step beside each midpoint.
        foreach (SweepEdge e in edges)
        {
            double mx = (e.From.X + (double)e.To.X) / 2.0;
            double my = (e.From.Y + (double)e.To.Y) / 2.0;
            double dx = e.To.X - (double)e.From.X;
            double dy = e.To.Y - (double)e.From.Y;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            double nx = -dy / length * 1e-7;
            double ny = dx / length * 1e-7;
            Assert.AreEqual(e.WindingLeft, WindingOfEdges(edges, mx + nx, my + ny), $"{context}: left of {e}");
            Assert.AreEqual(e.WindingRight, WindingOfEdges(edges, mx - nx, my - ny), $"{context}: right of {e}");
        }

        // The winding of the edge set equals the input's away from the input edges (snap rounding moves edges a little).
        var random = new Random(31 + edges.Length);
        float minX = inputInGridUnits.SelectMany(p => p).DefaultIfEmpty().Min(v => v.X) - 5f;
        float maxX = inputInGridUnits.SelectMany(p => p).DefaultIfEmpty().Max(v => v.X) + 5f;
        float minY = inputInGridUnits.SelectMany(p => p).DefaultIfEmpty().Min(v => v.Y) - 5f;
        float maxY = inputInGridUnits.SelectMany(p => p).DefaultIfEmpty().Max(v => v.Y) + 5f;
        int checkedPoints = 0;
        for (int k = 0; k < 400; k++)
        {
            double qx = minX + (random.NextDouble() * (maxX - minX));
            double qy = minY + (random.NextDouble() * (maxY - minY));
            if (DistanceToInput(inputInGridUnits, qx, qy) < 3.0)
            {
                continue;
            }

            Assert.AreEqual(WindingOfInput(inputInGridUnits, qx, qy), WindingOfEdges(edges, qx, qy), $"{context}: winding at ({qx}, {qy})");
            checkedPoints++;
        }

        Assert.IsTrue(checkedPoints > 0 || edges.Length == 0, $"{context}: no sample point checked");
    }

    // True when two edges share a point other than a common end point, or overlap along a common end point.
    private static bool MeetOutsideSharedEnds(SweepEdge a, SweepEdge b)
    {
        long d1 = Orient(a.From, a.To, b.From);
        long d2 = Orient(a.From, a.To, b.To);
        long d3 = Orient(b.From, b.To, a.From);
        long d4 = Orient(b.From, b.To, a.To);
        if (d1 == 0 && d2 == 0)
        {
            // Collinear: they overlap when their projections on the line share more than one point.
            bool useX = a.From.X != a.To.X;
            long a0 = useX ? a.From.X : a.From.Y;
            long a1 = useX ? a.To.X : a.To.Y;
            long b0 = useX ? b.From.X : b.From.Y;
            long b1 = useX ? b.To.X : b.To.Y;
            return Math.Min(a1, b1) > Math.Max(a0, b0);
        }

        bool shared = a.From == b.From || a.From == b.To || a.To == b.From || a.To == b.To;
        if (shared)
        {
            return false;
        }

        bool straddleA = (d1 <= 0 && d2 >= 0) || (d1 >= 0 && d2 <= 0);
        bool straddleB = (d3 <= 0 && d4 >= 0) || (d3 >= 0 && d4 <= 0);
        return straddleA && straddleB;
    }

    // The winding number of the edge set around a point not on an edge: the weights of the non-vertical edges below it.
    private static int WindingOfEdges(SweepEdge[] edges, double x, double y)
    {
        int winding = 0;
        foreach (SweepEdge e in edges)
        {
            if (e.From.X <= x && x < e.To.X)
            {
                double cross = ((e.To.X - (double)e.From.X) * (y - e.From.Y)) - ((e.To.Y - (double)e.From.Y) * (x - e.From.X));
                if (cross > 0)
                {
                    winding += e.Weight;
                }
            }
        }

        return winding;
    }

    // The winding number of closed input polygons around a point, by the crossing rule along a horizontal ray toward +x.
    private static int WindingOfInput(Vector2[][] polygons, double x, double y)
    {
        int winding = 0;
        foreach (Vector2[] polygon in polygons)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Length];
                double cross = ((b.X - (double)a.X) * (y - a.Y)) - ((x - a.X) * (b.Y - (double)a.Y));
                if (a.Y <= y)
                {
                    if (b.Y > y && cross > 0)
                    {
                        winding++;
                    }
                }
                else if (b.Y <= y && cross < 0)
                {
                    winding--;
                }
            }
        }

        return winding;
    }

    private static double DistanceToInput(Vector2[][] polygons, double x, double y)
    {
        double best = double.PositiveInfinity;
        foreach (Vector2[] polygon in polygons)
        {
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % polygon.Length];
                double dx = b.X - (double)a.X;
                double dy = b.Y - (double)a.Y;
                double lengthSquared = (dx * dx) + (dy * dy);
                double t = lengthSquared > 0 ? Math.Clamp((((x - a.X) * dx) + ((y - a.Y) * dy)) / lengthSquared, 0.0, 1.0) : 0.0;
                double fx = x - a.X - (dx * t);
                double fy = y - a.Y - (dy * t);
                best = Math.Min(best, Math.Sqrt((fx * fx) + (fy * fy)));
            }
        }

        return best;
    }

    private static SweepEdge[] AssertMatchesReference(float gridStep, params Vector2[][] polygons)
    {
        (Vector2[] points, FlatSubpath[] subpaths) = Pack(polygons);
        var writer = new ArrayBufferWriter<SweepEdge>();
        SweepLine.Split(points, subpaths, gridStep, writer);
        SweepEdge[] actual = writer.WrittenSpan.ToArray();
        (GridPoint From, GridPoint To, int Weight)[] expected = ReferenceSweep.Split(points, subpaths, gridStep);
        Assert.AreEqual(
            string.Join(" ", expected.Select(e => $"{e.From.X},{e.From.Y}>{e.To.X},{e.To.Y}:{e.Weight}")),
            string.Join(" ", actual.Select(e => $"{e.From.X},{e.From.Y}>{e.To.X},{e.To.Y}:{e.Weight}")));
        return actual;
    }

    /// <summary>
    /// A brute-force O(n²) iterated snap rounding with the same rules as <see cref="SweepLine"/>: snap the input, make every end
    /// point and every proper crossing (rounded half up) a hot pixel, route every segment through the centers of the closed cells
    /// it touches in the order of their projections, merge coincident pieces and repeat until nothing changes. Written
    /// independently of the implementation, with big integers for the crossings and four-corner tests for the cells.
    /// </summary>
    private static class ReferenceSweep
    {
        public static (GridPoint From, GridPoint To, int Weight)[] Split(Vector2[] points, FlatSubpath[] subpaths, float gridStep)
        {
            var pieces = new SortedDictionary<(int, int, int, int), int>();
            foreach (FlatSubpath subpath in subpaths)
            {
                GridPoint[] ring = points.Skip(subpath.Start).Take(subpath.Count)
                    .Select(p => new GridPoint(SnapOne(p.X, gridStep), SnapOne(p.Y, gridStep)))
                    .ToArray();
                for (int i = 0; ring.Length > 1 && i < ring.Length; i++)
                {
                    Add(pieces, ring[i], ring[(i + 1) % ring.Length], 1);
                }
            }

            for (int pass = 0; pass < 5000; pass++)
            {
                (GridPoint A, GridPoint B, int W)[] segments = pieces
                    .Where(p => p.Value != 0)
                    .Select(p => (new GridPoint(p.Key.Item1, p.Key.Item2), new GridPoint(p.Key.Item3, p.Key.Item4), p.Value))
                    .ToArray();
                var hot = new HashSet<GridPoint>();
                foreach ((GridPoint a, GridPoint b, int _) in segments)
                {
                    hot.Add(a);
                    hot.Add(b);
                }

                for (int i = 0; i < segments.Length; i++)
                {
                    for (int j = i + 1; j < segments.Length; j++)
                    {
                        if (TryProperCrossing(segments[i].A, segments[i].B, segments[j].A, segments[j].B, out GridPoint crossing))
                        {
                            hot.Add(crossing);
                        }
                    }
                }

                var next = new SortedDictionary<(int, int, int, int), int>();
                bool changed = false;
                foreach ((GridPoint a, GridPoint b, int w) in segments)
                {
                    long dx = (long)b.X - a.X;
                    long dy = (long)b.Y - a.Y;
                    GridPoint[] route = hot
                        .Where(h => h != a && h != b && TouchesCell(a, b, h))
                        .OrderBy(h => (((long)h.X - a.X) * dx) + (((long)h.Y - a.Y) * dy))
                        .ThenBy(h => h.X)
                        .ThenBy(h => h.Y)
                        .ToArray();
                    changed |= route.Length > 0;
                    GridPoint previous = a;
                    foreach (GridPoint h in route.Append(b))
                    {
                        Add(next, previous, h, w);
                        previous = h;
                    }
                }

                pieces = next;
                if (!changed)
                {
                    return pieces
                        .Where(p => p.Value != 0)
                        .Select(p => (new GridPoint(p.Key.Item1, p.Key.Item2), new GridPoint(p.Key.Item3, p.Key.Item4), p.Value))
                        .ToArray();
                }
            }

            throw new InvalidOperationException("The reference did not settle.");
        }

        // The half-open cell [c - 1/2, c + 1/2)² meets the segment a-b. In doubled coordinates the closed cell [2c - 1, 2c + 1]²
        // meets it when their bounding boxes overlap and the cell's corners are not all strictly on one side of the segment's line.
        // When exactly one corner is on the line and the other three are strictly on one side, the segment meets the closed cell at
        // that corner only, and the half-open cell contains it only if it is the corner (-1, -1).
        public static bool TouchesCell(GridPoint a, GridPoint b, GridPoint c)
        {
            long ax = 2L * a.X;
            long ay = 2L * a.Y;
            long bx = 2L * b.X;
            long by = 2L * b.Y;
            long cx = 2L * c.X;
            long cy = 2L * c.Y;
            if (Math.Max(ax, bx) < cx - 1 || Math.Min(ax, bx) > cx + 1 || Math.Max(ay, by) < cy - 1 || Math.Min(ay, by) > cy + 1)
            {
                return false;
            }

            int positive = 0;
            int negative = 0;
            (long X, long Y) zeroCorner = default;
            foreach ((long ox, long oy) in new[] { (-1L, -1L), (-1L, 1L), (1L, -1L), (1L, 1L) })
            {
                long side = ((bx - ax) * (cy + oy - ay)) - ((by - ay) * (cx + ox - ax));
                positive += side > 0 ? 1 : 0;
                negative += side < 0 ? 1 : 0;
                zeroCorner = side == 0 ? (ox, oy) : zeroCorner;
            }

            if (positive == 4 || negative == 4)
            {
                return false;
            }

            bool cornerOnly = (positive == 3 || negative == 3) && positive + negative == 3;
            return !cornerOnly || zeroCorner == (-1L, -1L);
        }

        private static int SnapOne(float value, float gridStep)
        {
            return (int)Math.Round(value / (double)gridStep, MidpointRounding.ToEven);
        }

        private static void Add(SortedDictionary<(int, int, int, int), int> pieces, GridPoint p, GridPoint q, int weight)
        {
            if (p == q)
            {
                return;
            }

            bool forward = p.X < q.X || (p.X == q.X && p.Y < q.Y);
            (int, int, int, int) key = forward ? (p.X, p.Y, q.X, q.Y) : (q.X, q.Y, p.X, p.Y);
            pieces[key] = pieces.GetValueOrDefault(key) + (forward ? weight : -weight);
        }

        private static bool TryProperCrossing(GridPoint a, GridPoint b, GridPoint c, GridPoint d, out GridPoint crossing)
        {
            crossing = default;
            long d1 = Orient(c, d, a);
            long d2 = Orient(c, d, b);
            long d3 = Orient(a, b, c);
            long d4 = Orient(a, b, d);
            if (!(Math.Sign(d1) * Math.Sign(d2) < 0 && Math.Sign(d3) * Math.Sign(d4) < 0))
            {
                return false;
            }

            // Solve a + s·(b − a) = c + t·(d − c) for s = num / den with big integers.
            BigInteger rx = (BigInteger)b.X - a.X;
            BigInteger ry = (BigInteger)b.Y - a.Y;
            BigInteger sx = (BigInteger)d.X - c.X;
            BigInteger sy = (BigInteger)d.Y - c.Y;
            BigInteger den = (rx * sy) - (ry * sx);
            BigInteger num = (((BigInteger)c.X - a.X) * sy) - (((BigInteger)c.Y - a.Y) * sx);
            crossing = new GridPoint(RoundHalfUp((a.X * den) + (rx * num), den), RoundHalfUp((a.Y * den) + (ry * num), den));
            return true;
        }

        private static int RoundHalfUp(BigInteger n, BigInteger d)
        {
            if (d < 0)
            {
                n = -n;
                d = -d;
            }

            // floor(n / d + 1/2) = floor((2n + d) / 2d).
            var q = BigInteger.DivRem((2 * n) + d, 2 * d, out BigInteger r);
            if (r < 0)
            {
                q -= 1;
            }

            return (int)q;
        }
    }
}
