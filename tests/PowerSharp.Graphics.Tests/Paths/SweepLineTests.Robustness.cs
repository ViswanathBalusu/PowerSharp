// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>Inputs that take many passes of snap rounding, many edges side by side, many edges through one point, and the ends of the grid.</summary>
public sealed partial class SweepLineTests
{
    // The reference compares all pairs of edges in each of the 200 passes.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void EdgeDraggedFromVertexToVertex_Settles()
    {
        // The tips of needles lie so that a long edge meets one of them only after it was bent to the one before: every pass bends it once more.
        const int Tips = 200;
        Vector2[][] polygons = DraggingNeedles(Tips);
        SweepEdge[] edges = AssertMatchesReference(1f, polygons);

        GridPoint[] tips = polygons.Skip(1).Select(static p => SweepLine.Snap(p[0], 1f)).ToArray();
        for (int i = 1; i < tips.Length; i++)
        {
            Assert.IsTrue(edges.Any(e => e.From == tips[i - 1] && e.To == tips[i]), $"The edge does not go from tip {i - 1} to tip {i}.");
        }

        AssertLabels(edges, "needles");
    }

    [TestMethod]
    public void CrowdedGrid_MatchesTheReference()
    {
        // Nearly every edge is collinear with another, ends on another or passes through a vertex.
        var random = new Random(20261);
        for (int trial = 0; trial < 200; trial++)
        {
            int size = random.Next(2, 12);
            Vector2[][] polygons = [.. Enumerable.Range(0, random.Next(1, 8)).Select(_ =>
                Enumerable.Range(0, random.Next(3, 16)).Select(_ => new Vector2(random.Next(0, size), random.Next(0, size))).ToArray())];
            SweepEdge[] edges = AssertMatchesReference(1f, polygons);
            AssertLabels(edges, $"trial {trial}");
        }
    }

    [TestMethod]
    public void LongThinPolygons_MatchTheReference()
    {
        // Edges that lie next to each other over their whole length, some of them upright or level.
        var random = new Random(811);
        for (int trial = 0; trial < 100; trial++)
        {
            Vector2[][] polygons = [.. Enumerable.Range(0, random.Next(2, 9)).Select(_ =>
            {
                float x = random.Next(0, 4);
                float y = random.Next(0, 4);
                (float dx, float dy) = random.Next(4) switch
                {
                    0 => (0f, 300f),
                    1 => (300f, 0f),
                    2 => (300f, -(float)random.Next(290, 310)),
                    _ => (300f, (float)random.Next(0, 12)),
                };
                return Poly(x, y, x + dx, y + dy, x + dx + random.Next(-2, 3), y + dy + random.Next(-2, 3), x + random.Next(0, 3), y + random.Next(0, 3));
            })];
            SweepEdge[] edges = AssertMatchesReference(1f, polygons);
            AssertLabels(edges, $"trial {trial}");
        }
    }

    [TestMethod]
    public void WideCoordinates_MatchTheReference()
    {
        // 2^28 grid units are as far as the reference counts without overflow; the products of the crossings need 128 bits there.
        const int Far = 1 << 28;
        var random = new Random(99);
        for (int trial = 0; trial < 60; trial++)
        {
            Vector2[][] polygons = [.. Enumerable.Range(0, 4).Select(_ => Enumerable.Range(0, 7).Select(_ => new Vector2(random.Next(-Far, Far), random.Next(-Far, Far))).ToArray())];
            _ = AssertMatchesReference(1f, polygons);
        }
    }

    [TestMethod]
    public void ManyLongEdgesSideBySide_TakeAboutLinearTime()
    {
        // 100,000 slanted stripes: every edge overlaps every other one in x and in y, and none of them cross. Work that grows with the square of their number
        // takes minutes.
        const int Stripes = 100_000;
        var stripes = new Vector2[Stripes][];
        for (int i = 0; i < Stripes; i++)
        {
            float x = 8 * i;
            stripes[i] = Poly(x, 0, x + 4, 0, x + 1_000_004, 1_000_000, x + 1_000_000, 1_000_000);
        }

        SweepEdge[] edges = Split(1f, stripes);

        Assert.AreEqual(4 * Stripes, edges.Length);
        Assert.IsTrue(edges.All(static e => Math.Abs(e.WindingLeft + e.WindingRight) == 1));
    }

    [TestMethod]
    public void FanOfTriangles_MeetsInOnePointOnly()
    {
        const int Blades = 2000;
        var blades = new Vector2[Blades][];
        for (int i = 0; i < Blades; i++)
        {
            (double sin, double cos) = Math.SinCos(Math.PI * i / Blades);
            (double sin2, double cos2) = Math.SinCos(Math.PI * (i + 0.5) / Blades);
            const double Radius = 1e6;
            blades[i] = Poly((float)Math.Round(Radius * cos), (float)Math.Round(Radius * sin), 0, 0, (float)Math.Round(Radius * cos2), (float)Math.Round(Radius * sin2));
        }

        Path union = PathGeometry.Union([.. blades.Select(static b => new PathBuilder().MoveTo(b[0]).LineTo(b[1]).LineTo(b[2]).Close().ToPath())], 16f);
        Assert.IsTrue(union.SubpathCount > Blades / 2);
    }

    [TestMethod]
    public void Split_Cancelled_Throws()
    {
        // 6,000 upright bars across 6,000 level ones have 144 million crossings.
        const int Bars = 6000;
        var bars = new List<Vector2[]>();
        for (int i = 0; i < Bars; i++)
        {
            bars.Add(Rect(4 * i, -10, (4 * i) + 2, (4 * Bars) + 10));
            bars.Add(Rect(-10, 4 * i, (4 * Bars) + 10, (4 * i) + 2));
        }

        (Vector2[] points, FlatSubpath[] subpaths) = Pack([.. bars]);
        var writer = new ArrayBufferWriter<SweepEdge>();
        using var cancellation = new CancellationTokenSource();
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(20));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => SweepLine.Split(points, subpaths, 1f, writer, cancellation.Token));
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => PathGeometry.Union([Path.Empty], 0.1f, cancellation.Token));
        Assert.AreEqual(0, writer.WrittenCount);

        // The next call on the thread does not see what the stopped one left behind.
        Assert.AreEqual(4, Split(1f, Rect(0, 0, 10, 10)).Length);
    }

    // A long edge and needles, whose tips drag it upward one after the other.
    private static Vector2[][] DraggingNeedles(int count)
    {
        var end = new GridPoint(9000, 8000);
        var tips = new List<GridPoint> { new(0, 0) };
        var before = new GridPoint(0, 0);
        for (GridPoint at = tips[0]; tips.Count <= count;)
        {
            var next = default(GridPoint);
            for (int x = at.X + 8; next == default; x++)
            {
                for (int y = at.Y; y < at.Y + (2 * (x - at.X)) && next == default; y++)
                {
                    var candidate = new GridPoint(x, y);
                    if (ReferenceSweep.TouchesCell(at, end, candidate) && Orient(at, end, candidate) > 0 && (tips.Count == 1 || !ReferenceSweep.TouchesCell(before, end, candidate)))
                    {
                        next = candidate;
                    }
                }
            }

            tips.Add(next);
            (before, at) = (at, next);
        }

        // The long edge closes far below; the needles stand across it on the other side.
        return [Poly(0, 0, 9000, -9000, end.X, end.Y), .. tips.Skip(1).Select(static t => Poly(t.X, t.Y, t.X - 3000, t.Y + 3002, t.X - 3002, t.Y + 3000))];
    }

    private static void AssertLabels(SweepEdge[] edges, string context)
    {
        foreach (SweepEdge e in edges)
        {
            double mx = (e.From.X + (double)e.To.X) / 2.0;
            double my = (e.From.Y + (double)e.To.Y) / 2.0;
            var normal = Vector2.Normalize(new Vector2(e.From.Y - e.To.Y, e.To.X - e.From.X));
            Assert.AreEqual(e.WindingLeft, WindingOfEdges(edges, mx + (normal.X * 1e-6), my + (normal.Y * 1e-6)), $"{context}: left of {e}");
            Assert.AreEqual(e.WindingRight, WindingOfEdges(edges, mx - (normal.X * 1e-6), my - (normal.Y * 1e-6)), $"{context}: right of {e}");
        }
    }
}
