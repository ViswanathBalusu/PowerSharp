// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Coverage;

/// <summary>
/// The coordinate guards and the edge clipping of the rasterizer (T25.01.02, FR-RAS-044, FR-RAS-045, FR-RAS-041, spec 25 section 6.3
/// steps 1 and 2): non-finite paths skipped with PS2503, segments beyond ±2^23 pixels clipped in double precision, edges clipped
/// vertically, the parts left of the clip kept as vertical edges on its left side, the parts right of it dropped, and paths of zero area
/// that produce no edges.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-041")]
[Requirement("FR-RAS-044")]
[Requirement("FR-RAS-045")]
public sealed class EdgeClipperTests
{
    private sealed class Harness : IDisposable
    {
        internal Harness()
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(64, 64);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default);
            Edges = new EdgeList(Budget);
            Output = new FixedEdgeList(Budget);
            Flattener = new DeviceFlattener();
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal EdgeList Edges { get; }

        internal FixedEdgeList Output { get; }

        internal DeviceFlattener Flattener { get; }

        // Flattens a closed polygon and clips it; returns the clipped edges.
        internal FixedEdge[] Clip(Vector2[] polygon, HandlerGuards.PixelBox clip)
        {
            Edges.Clear();
            Matrix3x2 identity = Matrix3x2.Identity;
            Flattener.Flatten(Polygon(polygon), in identity, Edges);
            Assert.IsTrue(EdgeClipper.Clip(Edges, in clip, Output));
            return Output.Edges.ToArray();
        }

        public void Dispose()
        {
            Output.Dispose();
            Edges.Dispose();
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    private static Vector2 V(float x, float y)
    {
        return new Vector2(x, y);
    }

    private static Path Polygon(Vector2[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _ = builder.LineTo(points[i]);
        }

        return builder.Close().ToPath();
    }

    private static Dictionary<string, string> ArgumentsOf(Diagnostic diagnostic)
    {
        return diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
    }

    // ------------------------------------------------------------------ non-finite coordinates (FR-RAS-044)

    [TestMethod]
    [DataRow(float.NaN, 5f)]
    [DataRow(5f, float.NaN)]
    [DataRow(float.PositiveInfinity, 5f)]
    [DataRow(5f, float.NegativeInfinity)]
    public void PathWithANonFiniteCoordinate_IsSkippedWithOnePS2503CarryingPageAndCommand(float x, float y)
    {
        using var harness = new Harness();
        DisplayList page = new DisplayListBuilder(new SizeF(100f, 100f)).Build();
        harness.Edges.Add(0f, 0f, 10f, 0f);
        harness.Edges.Add(10f, 0f, x, y);
        harness.Edges.Add(x, y, 0f, 0f);
        harness.Output.Add(new FixedEdge(1, 2, 3, 4));

        harness.Context.BeginPage(page);
        harness.Context.SetPosition(-1, 7);
        bool drawn;
        try
        {
            drawn = EdgeClipper.TryClip(harness.Context, Opcode.FillPath, harness.Edges, new HandlerGuards.PixelBox(0, 0, 64, 64), harness.Output);
        }
        finally
        {
            harness.Context.EndPage();
        }

        Assert.IsFalse(drawn);
        Assert.AreEqual(0, harness.Output.Count, "Nothing of the path reaches the walk, and the output of the previous path is gone.");
        Diagnostic diagnostic = harness.Sink.Diagnostics.Single(static d => d.Code.Value == "PS2503");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(page.Info.Index, diagnostic.Location!.PageIndex);
        Dictionary<string, string> arguments = ArgumentsOf(diagnostic);
        Assert.AreEqual("7", arguments["command"]);
        Assert.AreEqual("FillPath", arguments["opcode"]);
    }

    [TestMethod]
    public void FinitePath_ReportsNothing()
    {
        using var harness = new Harness();
        harness.Edges.Add(0f, 0f, 10f, 0f);
        harness.Edges.Add(10f, 0f, 5f, 8f);
        harness.Edges.Add(5f, 8f, 0f, 0f);
        harness.Context.BeginPage(new DisplayListBuilder(new SizeF(100f, 100f)).Build());
        try
        {
            Assert.IsTrue(EdgeClipper.TryClip(harness.Context, Opcode.FillPath, harness.Edges, new HandlerGuards.PixelBox(0, 0, 64, 64), harness.Output));
        }
        finally
        {
            harness.Context.EndPage();
        }

        Assert.AreEqual(0, harness.Sink.Diagnostics.Count);
        Assert.AreEqual(2, harness.Output.Count, "The horizontal edge has no coverage.");
    }

    // ------------------------------------------------------------------ segments beyond ±2^23 (FR-RAS-044)

    // The winding number of a polygon at a point by the crossings of the ray that runs to the left of it (the side that the clipper keeps),
    // and the smallest horizontal distance of the point to an edge that spans its row.
    private static int Winding(IEnumerable<(double X0, double Y0, double X1, double Y1)> edges, double sx, double sy, ref double gap)
    {
        int winding = 0;
        foreach ((double x0, double y0, double x1, double y1) in edges)
        {
            if ((y0 <= sy) == (y1 <= sy))
            {
                continue;
            }

            double x = x0 + ((sy - y0) * (x1 - x0) / (y1 - y0));
            gap = Math.Min(gap, Math.Abs(x - sx));
            if (x < sx)
            {
                winding += y1 > y0 ? 1 : -1;
            }
        }

        return winding;
    }

    // Compares the winding of the clipped fixed-point edges with the winding of the original polygon at a grid of points of the clip. The
    // points that are within 0.02 pixel of an edge are not compared: the cut points are rounded to 1/256 pixel.
    private static void AssertClippedWindingEqualsOriginal(Vector2[] polygon, HandlerGuards.PixelBox clip, out int inside, out int outside)
    {
        using var harness = new Harness();
        FixedEdge[] clipped = harness.Clip(polygon, clip);

        var original = new List<(double, double, double, double)>();
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[(i + 1) % polygon.Length];
            original.Add((a.X, a.Y, b.X, b.Y));
        }

        var fixedEdges = clipped
            .Select(static e => (FixedPoint.ToPixels(e.X0), FixedPoint.ToPixels(e.Y0), FixedPoint.ToPixels(e.X1), FixedPoint.ToPixels(e.Y1)))
            .ToList();
        foreach ((double x0, double y0, double x1, double y1) in fixedEdges)
        {
            Assert.IsTrue(Math.Abs(x0) <= FixedPoint.MaxCoordinate && Math.Abs(x1) <= FixedPoint.MaxCoordinate, "x inside ±2^23");
            Assert.IsTrue(Math.Abs(y0) <= FixedPoint.MaxCoordinate && Math.Abs(y1) <= FixedPoint.MaxCoordinate, "y inside ±2^23");
        }

        inside = 0;
        outside = 0;
        int compared = 0;
        int total = 0;
        int width = clip.Right - clip.Left;
        int height = clip.Bottom - clip.Top;
        for (int j = 0; j < height * 2; j++)
        {
            for (int i = 0; i < width * 2; i++)
            {
                double sx = clip.Left + ((i + 0.37) * 0.5);
                double sy = clip.Top + ((j + 0.61) * 0.5);
                double gapOriginal = double.PositiveInfinity;
                double gapClipped = double.PositiveInfinity;
                int expected = Winding(original, sx, sy, ref gapOriginal);
                int actual = Winding(fixedEdges, sx, sy, ref gapClipped);
                total++;
                if (Math.Min(gapOriginal, gapClipped) < 0.02)
                {
                    continue;
                }

                compared++;
                Assert.AreEqual(expected, actual, $"winding at ({sx}, {sy})");
                if (expected != 0)
                {
                    inside++;
                }
                else
                {
                    outside++;
                }
            }
        }

        Assert.IsTrue(compared > total * 95 / 100, $"Most samples are compared ({compared} of {total}).");
    }

    [TestMethod]
    public void TriangleWithAnEdgeThroughTheClipAndVerticesAtAThousandMillionPixels_RendersLikeItsPreClippedEquivalent()
    {
        // The rounded float vertices decide where the long edge runs, so the clip rows are placed around where it crosses x = 0.
        Vector2 a = V(-1e9f, -9.9e8f);
        Vector2 b = V(1e9f, 9.9e8f);
        Vector2 c = V(1e9f, -1e9f);
        double yAtZero = a.Y + ((0.0 - a.X) * ((double)b.Y - a.Y) / ((double)b.X - a.X));
        int top = (int)Math.Floor(yAtZero) - 8;
        var clip = new HandlerGuards.PixelBox(0, top, 48, top + 64);

        AssertClippedWindingEqualsOriginal([a, b, c], clip, out int inside, out int outside);

        Assert.IsTrue(inside > 500 && outside > 500, $"The edge splits the clip into both sides ({inside} inside, {outside} outside).");
    }

    [TestMethod]
    public void TriangleWhoseWedgeEntersFromTheLeft_KeepsItsWindingInsideTheClip()
    {
        // The apex is inside the clip and the other two vertices are at ±10^9; both long edges leave through the left side, one of
        // them above the top of the clip, so the cut at the left side and the vertical cut happen on the same edge.
        Vector2[] triangle = [V(30.5f, 17.25f), V(-1e9f, 1e9f), V(-1e9f, -1e9f)];

        AssertClippedWindingEqualsOriginal(triangle, new HandlerGuards.PixelBox(0, 0, 48, 48), out int inside, out int outside);

        Assert.IsTrue(inside > 300 && outside > 300, $"{inside} inside, {outside} outside");
    }

    [TestMethod]
    public void TriangleThatEnclosesTheWholeClip_KeepsWindingOneEverywhere()
    {
        // The edges that cross the clip's rows are 5·10^8 pixels to its left and right: the left one is kept as a vertical edge on the
        // left side, the right one is dropped, and the winding of every sample is still 1.
        Vector2[] triangle = [V(-1e9f, -1e9f), V(1e9f, -1e9f), V(0f, 1e9f)];

        AssertClippedWindingEqualsOriginal(triangle, new HandlerGuards.PixelBox(0, 0, 40, 40), out int inside, out int outside);

        Assert.AreEqual(0, outside);
        Assert.IsTrue(inside > 1000);
    }

    [TestMethod]
    public void ClipBoxBeyondTheCoordinateRange_IsIntersectedWithTheBox()
    {
        // A square from −10^9 to 10^9 against a clip box of ±2^30: the box is cut to ±2^23. The edges on the top and bottom are
        // horizontal, the right edge is right of the box and dropped, and the left edge is left of it: it stays as a vertical edge on the
        // left side of the box, from its bottom to its top. The y of the bottom, 2^23 × 256 = 2^31, saturates to int.MaxValue.
        using var harness = new Harness();
        const int Huge = 1 << 30;

        FixedEdge[] edges = harness.Clip([V(-1e9f, -1e9f), V(1e9f, -1e9f), V(1e9f, 1e9f), V(-1e9f, 1e9f)], new HandlerGuards.PixelBox(-Huge, -Huge, Huge, Huge));

        Assert.AreEqual(1, edges.Length);
        Assert.AreEqual(new FixedEdge(int.MinValue, int.MaxValue, int.MinValue, int.MinValue), edges[0]);
    }

    [TestMethod]
    public void Coordinates_AreInsideTheBoxAfterClipping_AlsoForAHugeClipBox()
    {
        using var harness = new Harness();
        const int Huge = 1 << 30;

        // A triangle whose three vertices are far beyond the range, and whose edges cross the box.
        FixedEdge[] edges = harness.Clip([V(-3e9f, -1e9f), V(2e9f, 3e9f), V(1e9f, -2e9f)], new HandlerGuards.PixelBox(-Huge, -Huge, Huge, Huge));

        Assert.IsTrue(edges.Length > 0);
        foreach (FixedEdge e in edges)
        {
            foreach (int v in new[] { e.X0, e.Y0, e.X1, e.Y1 })
            {
                Assert.IsTrue(Math.Abs(FixedPoint.ToPixels(v)) <= FixedPoint.MaxCoordinate);
            }

            Assert.AreNotEqual(e.Y0, e.Y1);
        }
    }

    // ------------------------------------------------------------------ clipping (spec 25 section 6.3 step 2)

    [TestMethod]
    public void EdgesInsideTheClip_AreConvertedHalfToEven()
    {
        // 3/512 px × 256 = 1.5 → 2; 5 + 3/512 px × 256 = 1,281.5 → 1,282 (the even neighbour); the horizontal edge has no coverage.
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(3f / 512, 1f), V(10f, 1f), V(10f, 5f + (3f / 512))], new HandlerGuards.PixelBox(0, 0, 16, 16));

        CollectionAssert.AreEqual(
            new[] { new FixedEdge(2560, 256, 2560, 1282), new FixedEdge(2560, 1282, 2, 256) },
            edges);
    }

    [TestMethod]
    public void EdgesLeftOfTheClip_AddTheirVerticalExtentToTheFirstColumn()
    {
        // The rectangle x ∈ [−50, 8], y ∈ [2, 7]: the right edge is inside; the left edge (7 → 2, upward) is entirely left of the clip
        // and becomes a vertical edge at x = 0 with the same extent and direction, so column 0 receives its cover; the horizontal edges
        // are dropped.
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(-50f, 2f), V(8f, 2f), V(8f, 7f), V(-50f, 7f)], new HandlerGuards.PixelBox(0, 0, 16, 16));

        CollectionAssert.AreEqual(
            new[] { new FixedEdge(2048, 512, 2048, 1792), new FixedEdge(0, 1792, 0, 512) },
            edges);
        Assert.AreEqual(0, edges.Sum(static e => e.Y1 - e.Y0), "The cover of the rows of a closed path adds up to zero.");
    }

    [TestMethod]
    public void EdgeThatCrossesTheLeftSide_IsSplitIntoAVerticalPartAndAnInnerPart()
    {
        // The triangle (−8, 0), (8, 8), (−8, 16) against [0, 16]². The first edge crosses x = 0 at y = 4, the second at y = 12 (both by
        // hand: the edges have slope ±1/2); the third edge is left of the clip. Directions are kept.
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(-8f, 0f), V(8f, 8f), V(-8f, 16f)], new HandlerGuards.PixelBox(0, 0, 16, 16));

        CollectionAssert.AreEqual(
            new[]
            {
                new FixedEdge(0, 0, 0, 1024),
                new FixedEdge(0, 1024, 2048, 2048),
                new FixedEdge(2048, 2048, 0, 3072),
                new FixedEdge(0, 3072, 0, 4096),
                new FixedEdge(0, 4096, 0, 0),
            },
            edges);
        Assert.AreEqual(0, edges.Sum(static e => e.Y1 - e.Y0));
    }

    [TestMethod]
    public void EdgesRightOfTheClip_AreDropped()
    {
        // The triangle (8, 0), (40, 8), (8, 16) against [0, 16]². The first edge reaches x = 16 at y = 2 (slope 1/4) and its rest is
        // dropped; the second edge comes back through x = 16 at y = 14 and only its end is kept; the third is inside.
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(8f, 0f), V(40f, 8f), V(8f, 16f)], new HandlerGuards.PixelBox(0, 0, 16, 16));

        CollectionAssert.AreEqual(
            new[]
            {
                new FixedEdge(2048, 0, 4096, 512),
                new FixedEdge(4096, 3584, 2048, 4096),
                new FixedEdge(2048, 4096, 2048, 0),
            },
            edges);
    }

    [TestMethod]
    public void EdgesAboveAndBelowTheClip_AreClippedVerticallyToItsBounds()
    {
        // The rectangle x ∈ [2, 6], y ∈ [−100, 100] against [0, 16]²: the vertical edges are cut to y ∈ [0, 16].
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(2f, -100f), V(6f, -100f), V(6f, 100f), V(2f, 100f)], new HandlerGuards.PixelBox(0, 0, 16, 16));

        CollectionAssert.AreEqual(
            new[] { new FixedEdge(1536, 0, 1536, 4096), new FixedEdge(512, 4096, 512, 0) },
            edges);
    }

    [TestMethod]
    public void SlantedEdgeCutAtTheTop_KeepsItsSlope()
    {
        // The triangle (0, −8), (16, 8), (0, 8) against [0, 16]²: the first edge has slope 1 and enters the clip at (8, 0).
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(0f, -8f), V(16f, 8f), V(0f, 8f)], new HandlerGuards.PixelBox(0, 0, 16, 16));

        CollectionAssert.AreEqual(
            new[]
            {
                new FixedEdge(2048, 0, 4096, 2048),
                new FixedEdge(0, 2048, 0, 0),
            },
            edges);
    }

    [TestMethod]
    [DataRow(20f, 0f, "right")]
    [DataRow(-30f, 0f, "left")]
    [DataRow(0f, 20f, "below")]
    [DataRow(0f, -30f, "above")]
    public void PathCompletelyOutsideTheClip_ProducesNoEdges(float dx, float dy, string side)
    {
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(dx, dy), V(dx + 10f, dy), V(dx + 5f, dy + 10f)], new HandlerGuards.PixelBox(0, 0, 16, 16));

        Assert.AreEqual(0, edges.Length, side);
    }

    [TestMethod]
    public void EmptyClip_ProducesNoEdges()
    {
        using var harness = new Harness();

        Assert.AreEqual(0, harness.Clip([V(0f, 0f), V(10f, 0f), V(5f, 10f)], new HandlerGuards.PixelBox(4, 4, 4, 9)).Length);
        Assert.AreEqual(0, harness.Clip([V(0f, 0f), V(10f, 0f), V(5f, 10f)], new HandlerGuards.PixelBox(4, 9, 8, 4)).Length);
    }

    // ------------------------------------------------------------------ zero area (FR-RAS-045)

    [TestMethod]
    public void CollinearPaths_ProduceNoEdges()
    {
        using var harness = new Harness();
        var clip = new HandlerGuards.PixelBox(0, 0, 64, 64);

        // A line walked forth and back; three collinear points closed; a horizontal and a vertical line; a diagonal line away from the
        // origin; one point twice.
        Assert.AreEqual(0, harness.Clip([V(0f, 0f), V(10f, 10f), V(0f, 0f)], clip).Length);
        Assert.AreEqual(0, harness.Clip([V(0f, 0f), V(5f, 5f), V(10f, 10f)], clip).Length);
        Assert.AreEqual(0, harness.Clip([V(2f, 3f), V(30f, 3f)], clip).Length);
        Assert.AreEqual(0, harness.Clip([V(5f, 1f), V(5f, 40f), V(5f, 20f)], clip).Length);
        Assert.AreEqual(0, harness.Clip([V(3f, 7f), V(13f, 22f), V(7f, 13f), V(23f, 37f)], clip).Length);
        Assert.AreEqual(0, harness.Clip([V(4f, 4f), V(4f, 4f)], clip).Length);
    }

    [TestMethod]
    public void NearlyCollinearPath_IsNotZeroArea()
    {
        // (0,0), (10,10), (5,5.01): the cross product is 10 × 5.01 − 10 × 5 = 0.1.
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(0f, 0f), V(10f, 10f), V(5f, 5.01f)], new HandlerGuards.PixelBox(0, 0, 64, 64));

        Assert.AreEqual(3, edges.Length);
    }

    [TestMethod]
    public void PathThatIsFlatInFixedPoint_ProducesNoEdges()
    {
        // Not collinear, but every y rounds to 0 (0.0015 px × 256 = 0.38): no edge has a vertical extent, so no cell gets any cover.
        using var harness = new Harness();

        FixedEdge[] edges = harness.Clip([V(0f, 0f), V(10f, 0.001f), V(5f, 0.0015f)], new HandlerGuards.PixelBox(0, 0, 64, 64));

        Assert.AreEqual(0, edges.Length);
    }

    [TestMethod]
    public void EmptyEdgeList_ProducesNoEdges()
    {
        using var harness = new Harness();

        Assert.IsTrue(EdgeClipper.Clip(harness.Edges, new HandlerGuards.PixelBox(0, 0, 64, 64), harness.Output));
        Assert.AreEqual(0, harness.Output.Count);
    }

    // ------------------------------------------------------------------ pooling and arguments

    [TestMethod]
    public void OutputGrowsBeyondItsFirstBufferAndKeepsEveryEdge()
    {
        // 1,000 zigzag vertices: far more than the 256 edges of the first buffer.
        using var harness = new Harness();
        var points = new Vector2[1000];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = V((i % 2 == 0) ? 1f : 20f, 1f + (i * 0.03f));
        }

        FixedEdge[] edges = harness.Clip(points, new HandlerGuards.PixelBox(0, 0, 64, 64));

        // 999 edges between the vertices plus the closing edge, none of them horizontal.
        Assert.AreEqual(1000, edges.Length);
        Assert.AreEqual(256, FixedPoint.ToFixed(1.0), "First vertex.");
        Assert.AreEqual(new FixedEdge(FixedPoint.ToFixed(1f), FixedPoint.ToFixed(1f), FixedPoint.ToFixed(20f), FixedPoint.ToFixed(1.03f)), edges[0]);
    }

    [TestMethod]
    public void ClippingWithAWarmBuffer_AllocatesNothing()
    {
        using var harness = new Harness();
        Vector2[] triangle = [V(-8f, 0f), V(8f, 8f), V(-8f, 16f)];
        var clip = new HandlerGuards.PixelBox(0, 0, 16, 16);
        Matrix3x2 identity = Matrix3x2.Identity;
        harness.Edges.Clear();
        harness.Flattener.Flatten(Polygon(triangle), in identity, harness.Edges);
        Assert.IsTrue(EdgeClipper.Clip(harness.Edges, in clip, harness.Output));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Assert.IsTrue(EdgeClipper.Clip(harness.Edges, in clip, harness.Output));
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(5, harness.Output.Count);
        Assert.AreEqual(0, allocated);
    }

    [TestMethod]
    public void NullArguments_AreRefused()
    {
        using var harness = new Harness();
        var clip = new HandlerGuards.PixelBox(0, 0, 16, 16);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => EdgeClipper.Clip(null!, in clip, harness.Output));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => EdgeClipper.Clip(harness.Edges, in clip, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => EdgeClipper.TryClip(null!, Opcode.FillPath, harness.Edges, in clip, harness.Output));
    }
}
