// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Testing;
using CellRow = (int Column, int Row, int Cover, int Area);

namespace PowerSharp.Rendering.Tests.Raster.Coverage;

/// <summary>
/// The cell walk of the rasterizer (T25.01.03, FR-RAS-041, RR-RAS-002, spec 25 section 6.3 step 3): every fixed-point edge is split at
/// the cell boundaries it crosses and each piece adds its signed height dy to the cell's cover and dy × (x_entry + x_exit) to its area.
/// The expected cells are computed by hand in the comments; the coverage checks compare against the exact area of a polygon clipped to
/// each pixel square in double precision.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-041")]
[Requirement("RR-RAS-002")]
public sealed class CellAccumulatorTests
{
    private static readonly HandlerGuards.PixelBox s_box = new(0, 0, 64, 64);

    private sealed class Harness : IDisposable
    {
        internal Harness()
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Cells = new CellBuffer(Budget);
        }

        internal ResourceBudget Budget { get; }

        internal CellBuffer Cells { get; }

        // Accumulates the edges and returns every cell as (column, row, cover, area), rows top to bottom, columns left to right.
        internal (int Column, int Row, int Cover, int Area)[] Accumulate(HandlerGuards.PixelBox clip, params FixedEdge[] edges)
        {
            CellAccumulator.Accumulate(edges, in clip, Cells);
            return AllCells(Cells);
        }

        public void Dispose()
        {
            Cells.Dispose();
            Budget.Dispose();
        }
    }

    private static (int Column, int Row, int Cover, int Area)[] AllCells(CellBuffer cells)
    {
        var result = new List<(int, int, int, int)>();
        for (int row = cells.Top; row < cells.Bottom; row++)
        {
            foreach (Cell cell in cells.GetRow(row))
            {
                result.Add((cell.Column, row, cell.Cover, cell.Area));
            }
        }

        return [.. result];
    }

    // The fixed-point edges of a closed polygon whose vertices are given in 1/256 pixel units; horizontal edges are left out, as the
    // clipper leaves them out.
    private static FixedEdge[] Closed(params (int X, int Y)[] points)
    {
        var edges = new List<FixedEdge>();
        for (int i = 0; i < points.Length; i++)
        {
            (int x0, int y0) = points[i];
            (int x1, int y1) = points[(i + 1) % points.Length];
            if (y0 != y1)
            {
                edges.Add(new FixedEdge(x0, y0, x1, y1));
            }
        }

        return [.. edges];
    }

    // ------------------------------------------------------------------ hand-computed cells (spec 25 section 6.3 step 3)

    [TestMethod]
    public void VerticalEdge_AddsOnePiecePerRowAtItsX()
    {
        // x = 300 is column 1 at 44 units. Row 0 holds y 100..256 (dy 156), row 1 256..512 (256), row 2 512..700 (188); the area of each
        // piece is dy × (44 + 44).
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(300, 100, 300, 700));

        CollectionAssert.AreEqual(
            new[] { (1, 0, 156, 156 * 88), (1, 1, 256, 256 * 88), (1, 2, 188, 188 * 88) },
            cells);
    }

    [TestMethod]
    public void UpwardEdge_HasTheNegatedCoverAndArea()
    {
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(300, 700, 300, 100));

        CollectionAssert.AreEqual(
            new[] { (1, 0, -156, -156 * 88), (1, 1, -256, -256 * 88), (1, 2, -188, -188 * 88) },
            cells);
    }

    [TestMethod]
    public void VerticalEdgeOnAColumnBoundary_BelongsToTheColumnRightOfIt()
    {
        // x = 512 is the left side of column 2 (x = 0 there, the whole height covers that pixel), not the right side of column 1.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(512, 0, 512, 512));

        CollectionAssert.AreEqual(new[] { (2, 0, 256, 0), (2, 1, 256, 0) }, cells);
    }

    [TestMethod]
    public void FortyFiveDegreeEdge_IsSplitAtEveryCellBoundary()
    {
        // (128, 0) → (640, 512): x = 128 + y. Row 0 runs x 128..384 and crosses x = 256 at y = 128; row 1 runs 384..640 and crosses 512 at
        // y = 384. Each piece is 128 high: from 128 to 256 in its cell gives area 128 × 384, from 0 to 128 gives 128 × 128.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(128, 0, 640, 512));

        CollectionAssert.AreEqual(
            new[] { (0, 0, 128, 49_152), (1, 0, 128, 16_384), (1, 1, 128, 49_152), (2, 1, 128, 16_384) },
            cells);
    }

    [TestMethod]
    public void FortyFiveDegreeEdgeGoingLeft_IsSplitTheSameWay()
    {
        // (640, 0) → (128, 512): x = 640 − y. Row 0 runs 640..384 and crosses 512 at y = 128; row 1 runs 384..128 and crosses 256 at
        // y = 384. Entering a cell on its right side means x_entry = 256.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(640, 0, 128, 512));

        CollectionAssert.AreEqual(
            new[] { (1, 0, 128, 128 * (256 + 128)), (2, 0, 128, 128 * (128 + 0)), (0, 1, 128, 128 * (256 + 128)), (1, 1, 128, 128 * (128 + 0)) },
            cells);
    }

    [TestMethod]
    public void EdgeThroughACellCorner_TouchesOnlyTheCellsItCrosses()
    {
        // (128, 0) → (384, 512): x = 128 + y / 2 reaches (256, 256), the corner of four cells. Row 0 is all in column 0 (x 128..256,
        // area 256 × 384); row 1 is all in column 1 (x 0..128 within it, area 256 × 128). Neither (1, 0) nor (0, 1) gets a cell.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(128, 0, 384, 512));

        CollectionAssert.AreEqual(new[] { (0, 0, 256, 98_304), (1, 1, 256, 32_768) }, cells);
    }

    [TestMethod]
    public void DiagonalThroughCorners_GivesOneCellPerRow()
    {
        // (0, 0) → (768, 768) runs from corner to corner: three cells, each crossed from x 0 to 256 over the full height.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(0, 0, 768, 768));

        CollectionAssert.AreEqual(new[] { (0, 0, 256, 65_536), (1, 1, 256, 65_536), (2, 2, 256, 65_536) }, cells);
    }

    [TestMethod]
    public void EdgeShorterThanACell_IsOnePiece()
    {
        // (64, 64) → (192, 128) inside cell (0, 0): dy = 64, area = 64 × (64 + 192); reversed it is negated.
        using var harness = new Harness();

        CollectionAssert.AreEqual(new[] { (0, 0, 64, 16_384) }, harness.Accumulate(s_box, new FixedEdge(64, 64, 192, 128)));
        CollectionAssert.AreEqual(new[] { (0, 0, -64, -16_384) }, harness.Accumulate(s_box, new FixedEdge(192, 128, 64, 64)));
    }

    [TestMethod]
    public void EdgeCrossingAThousandCells_HasTheExpectedCoverAndAreaInEveryCell()
    {
        // (0, 0) → (500 px, 1,000 px): y = 2x, so each column spans two rows. In row 2c the edge runs x 0..128 of column c, in row 2c + 1
        // x 128..256, each 256 high: areas 256 × 128 and 256 × 384. Every crossing is exact: y = 256k gives x = 128k.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(new HandlerGuards.PixelBox(0, 0, 600, 1100), new FixedEdge(0, 0, 500 * 256, 1000 * 256));

        Assert.AreEqual(1000, cells.Length);
        for (int c = 0; c < 500; c++)
        {
            Assert.AreEqual((c, 2 * c, 256, 32_768), cells[2 * c]);
            Assert.AreEqual((c, (2 * c) + 1, 256, 98_304), cells[(2 * c) + 1]);
        }
    }

    [TestMethod]
    public void ShallowEdgeAcrossManyColumns_SplitsItsHeightExactly()
    {
        // (0, 0) → (1,000 px, 256): one row, 1,000 cells; the column boundaries are at y = 256k / 1,000 rounded, so the cover of the
        // cells adds up to exactly 256 and each cell gets ⌊…⌉ differences of 0 or 1 unit.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(new HandlerGuards.PixelBox(0, 0, 1024, 4), new FixedEdge(0, 0, 1000 * 256, 256));

        Assert.AreEqual(256, cells.Sum(static c => c.Cover));
        int previousY = 0;
        for (int k = 0; k < cells.Length; k++)
        {
            int nextY = (int)Math.Round((k + 1) * 256.0 / 1000.0, MidpointRounding.AwayFromZero);
            int dy = nextY - previousY;
            if (dy != 0)
            {
                Assert.AreEqual(dy, cells.Single(c => c.Column == k).Cover, $"column {k}");
            }

            previousY = nextY;
        }

        Assert.IsTrue(cells.All(static c => c.Row == 0 && c.Area == c.Cover * 256), "A piece crosses its whole cell: x 0 → 256.");
    }

    [TestMethod]
    public void HorizontalEdges_ContributeNothing()
    {
        using var harness = new Harness();

        Assert.AreEqual(0, harness.Accumulate(s_box, new FixedEdge(0, 300, 2000, 300)).Length);
        Assert.AreEqual(0, harness.Cells.Count);
    }

    [TestMethod]
    public void EdgesThroughTheSameCell_AreSummedIntoOneCell()
    {
        // Two vertical edges in cell (0, 0) at x = 64 (down) and x = 192 (up): cover 256 − 256 = 0, area 256 × 128 − 256 × 384.
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(64, 0, 64, 256), new FixedEdge(192, 256, 192, 0));

        CollectionAssert.AreEqual(new[] { (0, 0, 0, (256 * 128) - (256 * 384)) }, cells);
    }

    [TestMethod]
    public void CellsOfARow_AreInIncreasingColumnOrder_WhateverTheOrderOfTheEdges()
    {
        // Vertical edges at columns 9, 2, 5, 2, 7, 0 in this order; column 2 is hit twice.
        using var harness = new Harness();
        int[] columns = [9, 2, 5, 2, 7, 0];
        int[] expected = [0, 2, 5, 7, 9];
        FixedEdge[] edges = [.. columns.Select(static c => new FixedEdge((c * 256) + 10, 0, (c * 256) + 10, 256))];

        CellRow[] cells = harness.Accumulate(s_box, edges);

        CollectionAssert.AreEqual(expected, cells.Select(static c => c.Column).ToArray());
        Assert.AreEqual(512, cells.Single(static c => c.Column == 2).Cover);

        CellRow[] reversed = harness.Accumulate(s_box, [.. Enumerable.Reverse(edges)]);
        CollectionAssert.AreEqual(cells, reversed, "The cells do not depend on the order of the edges.");
    }

    // ------------------------------------------------------------------ the box: rows, column Right and the left side

    [TestMethod]
    public void BufferRows_AreTheRowsOfTheEdgesInsideTheClip()
    {
        // Edges from y = 3.5 px to y = 12 px (exactly on a row boundary) give rows 3..11; against a clip of rows 5..9 they give 5..8.
        using var harness = new Harness();
        FixedEdge[] square = Closed((256, 896), (1024, 896), (1024, 3072), (256, 3072));

        _ = harness.Accumulate(s_box, square);
        Assert.AreEqual((3, 12), (harness.Cells.Top, harness.Cells.Bottom));

        CellRow[] cells = harness.Accumulate(new HandlerGuards.PixelBox(0, 5, 64, 9), square);
        Assert.AreEqual((5, 9), (harness.Cells.Top, harness.Cells.Bottom));
        Assert.IsTrue(cells.All(static c => c.Row is >= 5 and < 9));
        Assert.AreEqual(8, cells.Length, "Two cells per row.");
    }

    [TestMethod]
    public void ColumnRight_IsOutsideTheClip()
    {
        // The rectangle x ∈ [2, 8] px with the clip's right side at 8: its right edge lies on x = Right × 256, which is column Right, and
        // is dropped, so only the left edge's cells are left; their cover then fills every pixel of the row up to the right side.
        using var harness = new Harness();
        var clip = new HandlerGuards.PixelBox(0, 0, 8, 8);

        CellRow[] cells = harness.Accumulate(clip, Closed((512, 0), (2048, 0), (2048, 512), (512, 512)));

        CollectionAssert.AreEqual(new[] { (2, 0, -256, 0), (2, 1, -256, 0) }, cells);
        Assert.IsTrue(harness.Cells.GetRow(0).MoveNext());
        Assert.IsFalse(harness.Cells.GetRow(2).MoveNext(), "Row 2 is outside the buffer.");
    }

    [TestMethod]
    public void SlantedPieceEndingOnTheRightSide_KeepsItsCellsLeftOfColumnRight()
    {
        // (1,792, 0) → (2,048, 256) with Right = 8: the piece runs x 0..256 in column 7 and ends on column 8's left side; nothing is in
        // column 8. A second edge entirely right of the box adds nothing.
        using var harness = new Harness();
        var clip = new HandlerGuards.PixelBox(0, 0, 8, 8);

        CellRow[] cells = harness.Accumulate(clip, new FixedEdge(1792, 0, 2048, 256), new FixedEdge(2100, 0, 2600, 256));

        CollectionAssert.AreEqual(new[] { (7, 0, 256, 65_536) }, cells);
    }

    [TestMethod]
    public void EdgeCrossingTheRightSide_KeepsOnlyItsInnerPart()
    {
        // (1,536, 0) → (2,560, 512) with Right = 8: x = 1,536 + 2y. Row 0 runs 1,536..2,048: column 6 (y 0..128) and column 7 (y
        // 128..256); row 1 is right of x = 2,048 and dropped. Going left the walk starts at the right side.
        using var harness = new Harness();
        var clip = new HandlerGuards.PixelBox(0, 0, 8, 8);

        CellRow[] down = harness.Accumulate(clip, new FixedEdge(1536, 0, 2560, 512));
        CollectionAssert.AreEqual(new[] { (6, 0, 128, 128 * 256), (7, 0, 128, 128 * 256) }, down);

        // (2,560, 0) → (1,536, 512): row 0 is right of the box; row 1 enters at x = 2,048, y = 256 and crosses x = 1,792 at y = 384.
        CellRow[] left = harness.Accumulate(clip, new FixedEdge(2560, 0, 1536, 512));
        CollectionAssert.AreEqual(new[] { (6, 1, 128, 128 * 256), (7, 1, 128, 128 * 256) }, left);
    }

    [TestMethod]
    public void PiecesLeftOfTheBox_AddTheirHeightToColumnLeftWithNoArea()
    {
        // (−512, 0) → (512, 512) against Left = 0: x = −512 + 2y. Row 0 (x −512..0) is left of the box: cover 256, area 0 in column 0.
        // Row 1 (x 0..512) crosses x = 256 at y = 384: two pieces 128 high, each crossing its whole cell (area 128 × 256).
        using var harness = new Harness();

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(-512, 0, 512, 512));

        CollectionAssert.AreEqual(new[] { (0, 0, 256, 0), (0, 1, 128, 32_768), (1, 1, 128, 32_768) }, cells);

        // The same edge reversed, and a vertical edge far left of a box that starts at column 3.
        CellRow[] reversed = harness.Accumulate(s_box, new FixedEdge(512, 512, -512, 0));
        CollectionAssert.AreEqual(new[] { (0, 0, -256, 0), (0, 1, -128, -32_768), (1, 1, -128, -32_768) }, reversed);
        CellRow[] vertical = harness.Accumulate(new HandlerGuards.PixelBox(3, 0, 8, 8), new FixedEdge(-100_000, 0, -100_000, 300));
        CollectionAssert.AreEqual(new[] { (3, 0, 256, 0), (3, 1, 44, 0) }, vertical);
    }

    [TestMethod]
    public void EdgesAtTheEndsOfTheFixedPointRange_DoNotOverflow()
    {
        // The diagonal from (int.MinValue, int.MinValue) to (int.MaxValue, int.MaxValue) passes through the origin (dx = dy, so x = y
        // exactly) and needs 128-bit products; against [0, 4]² it is the corner-to-corner diagonal of four cells. A vertical edge at
        // int.MinValue (the left side of the huge clip box of the clipper tests) adds cover only.
        using var harness = new Harness();
        var clip = new HandlerGuards.PixelBox(0, 0, 4, 4);

        CellRow[] diagonal = harness.Accumulate(clip, new FixedEdge(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue));
        CollectionAssert.AreEqual(new[] { (0, 0, 256, 65_536), (1, 1, 256, 65_536), (2, 2, 256, 65_536), (3, 3, 256, 65_536) }, diagonal);

        CellRow[] vertical = harness.Accumulate(clip, new FixedEdge(int.MinValue, int.MaxValue, int.MinValue, int.MinValue));
        CollectionAssert.AreEqual(new[] { (0, 0, -256, 0), (0, 1, -256, 0), (0, 2, -256, 0), (0, 3, -256, 0) }, vertical);

        CellRow[] rightSide = harness.Accumulate(clip, new FixedEdge(int.MaxValue, int.MinValue, int.MaxValue, int.MaxValue));
        Assert.AreEqual(0, rightSide.Length);
    }

    [TestMethod]
    public void EmptyClipOrNoEdges_GiveNoCells()
    {
        using var harness = new Harness();
        FixedEdge[] square = Closed((256, 256), (1024, 256), (1024, 1024), (256, 1024));

        Assert.AreEqual(0, harness.Accumulate(new HandlerGuards.PixelBox(4, 4, 4, 9), square).Length);
        Assert.AreEqual(0, harness.Accumulate(new HandlerGuards.PixelBox(4, 9, 8, 4), square).Length);
        Assert.AreEqual(0, harness.Accumulate(new HandlerGuards.PixelBox(0, 10, 64, 20), square).Length);
        Assert.AreEqual(0, harness.Accumulate(s_box).Length);
        Assert.IsFalse(harness.Cells.GetRow(0).MoveNext());
    }

    // ------------------------------------------------------------------ closed paths and exact coverage (RR-RAS-002)

    private static Dictionary<int, int> CoverPerRow(CellBuffer cells)
    {
        var sums = new Dictionary<int, int>();
        for (int row = cells.Top; row < cells.Bottom; row++)
        {
            int sum = 0;
            foreach (Cell cell in cells.GetRow(row))
            {
                sum += cell.Cover;
            }

            sums[row] = sum;
        }

        return sums;
    }

    [TestMethod]
    public void CoverOfEveryRowOfAClosedPath_SumsToZero()
    {
        // 200 seeded random polygons of 3 to 40 vertices inside the box, self-intersecting ones included, in any direction.
        using var harness = new Harness();
        var random = new Random(25_01_03);
        var clip = new HandlerGuards.PixelBox(0, 0, 48, 48);
        int rows = 0;
        for (int p = 0; p < 200; p++)
        {
            var points = new (int X, int Y)[random.Next(3, 41)];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = (random.Next(0, (48 * 256) + 1), random.Next(0, (48 * 256) + 1));
            }

            CellAccumulator.Accumulate(Closed(points), in clip, harness.Cells);

            foreach ((int row, int sum) in CoverPerRow(harness.Cells))
            {
                Assert.AreEqual(0, sum, $"polygon {p}, row {row}");
                rows++;
            }
        }

        Assert.IsTrue(rows > 5000, $"{rows} rows checked.");
    }

    // The signed coverage of every pixel of the box by spec 25 section 6.3 step 4 (n = C × 512 − area in the cell, C × 512 after it),
    // folded by NonZero (step 5) to [0, 1].
    private static double[,] NonZeroCoverage(CellBuffer cells, HandlerGuards.PixelBox box)
    {
        double[,] coverage = new double[box.Right - box.Left, box.Bottom - box.Top];
        for (int row = cells.Top; row < cells.Bottom; row++)
        {
            var byColumn = new Dictionary<int, Cell>();
            foreach (Cell cell in cells.GetRow(row))
            {
                byColumn.Add(cell.Column, cell);
            }

            long running = 0;
            for (int column = box.Left; column < box.Right; column++)
            {
                long n = running * 512;
                if (byColumn.TryGetValue(column, out Cell cell))
                {
                    running += cell.Cover;
                    n = (running * 512) - cell.Area;
                }

                coverage[column - box.Left, row - box.Top] = Math.Min(1.0, Math.Abs(n) / 131_072.0);
            }
        }

        return coverage;
    }

    // The exact area of the pixel [i, i + 1] × [j, j + 1] inside a convex polygon, by Sutherland–Hodgman clipping and the shoelace formula.
    private static double ExactArea(IReadOnlyList<(double X, double Y)> polygon, int i, int j)
    {
        List<(double X, double Y)> current = [.. polygon];
        current = ClipHalfPlane(current, static p => p.X - 0, static (a, b) => Lerp(a, b, (0 - a.X) / (b.X - a.X)), i, j);
        current = ClipHalfPlane(current, static p => 1 - p.X, static (a, b) => Lerp(a, b, (1 - a.X) / (b.X - a.X)), i, j);
        current = ClipHalfPlane(current, static p => p.Y - 0, static (a, b) => Lerp(a, b, (0 - a.Y) / (b.Y - a.Y)), i, j);
        current = ClipHalfPlane(current, static p => 1 - p.Y, static (a, b) => Lerp(a, b, (1 - a.Y) / (b.Y - a.Y)), i, j);
        double twice = 0;
        for (int k = 0; k < current.Count; k++)
        {
            (double x0, double y0) = current[k];
            (double x1, double y1) = current[(k + 1) % current.Count];
            twice += (x0 * y1) - (x1 * y0);
        }

        return Math.Abs(twice) / 2;
    }

    // Clips a polygon, translated so that the pixel is the unit square, to the half plane inside(p) ≥ 0.
    private static List<(double X, double Y)> ClipHalfPlane(
        List<(double X, double Y)> polygon,
        Func<(double X, double Y), double> inside,
        Func<(double X, double Y), (double X, double Y), (double X, double Y)> cut,
        int i,
        int j)
    {
        var result = new List<(double X, double Y)>();
        for (int k = 0; k < polygon.Count; k++)
        {
            (double X, double Y) a = (polygon[k].X - i, polygon[k].Y - j);
            (double X, double Y) b = (polygon[(k + 1) % polygon.Count].X - i, polygon[(k + 1) % polygon.Count].Y - j);
            bool aIn = inside(a) >= 0;
            bool bIn = inside(b) >= 0;
            if (aIn)
            {
                result.Add((a.X + i, a.Y + j));
            }

            if (aIn != bIn)
            {
                (double X, double Y) c = cut(a, b);
                result.Add((c.X + i, c.Y + j));
            }
        }

        return result;
    }

    private static (double X, double Y) Lerp((double X, double Y) a, (double X, double Y) b, double t)
    {
        return (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }

    // A random convex polygon: points on a circle at sorted random angles, rounded to the 1/256 grid, in pixels.
    private static (double X, double Y)[] RandomConvex(Random random, double centreX, double centreY, double radius)
    {
        int count = random.Next(3, 12);
        double[] angles = [.. Enumerable.Range(0, count).Select(_ => random.NextDouble() * 2 * Math.PI).Order()];
        bool clockwise = random.Next(2) == 0;
        return [.. (clockwise ? Enumerable.Reverse(angles) : angles).Select(a =>
            (Math.Round((centreX + (radius * Math.Cos(a))) * 256) / 256, Math.Round((centreY + (radius * Math.Sin(a))) * 256) / 256))];
    }

    private static FixedEdge[] ToFixedEdges((double X, double Y)[] polygon)
    {
        return Closed([.. polygon.Select(static p => ((int)(p.X * 256), (int)(p.Y * 256)))]);
    }

    [TestMethod]
    public void CoverageFromTheCells_EqualsTheExactAreaWithinOneEightBitStep()
    {
        // 300 seeded convex polygons (both orientations) on the 1/256 grid, partly outside the box [4, 28) × [4, 28) on every side, so
        // the left-of-box cover and the dropped column Right are exercised too. Every pixel of the box is compared.
        using var harness = new Harness();
        var random = new Random(2503);
        var box = new HandlerGuards.PixelBox(4, 4, 28, 28);
        double worst = 0;
        for (int p = 0; p < 300; p++)
        {
            (double X, double Y)[] polygon = RandomConvex(random, 2 + (random.NextDouble() * 28), 2 + (random.NextDouble() * 28), 0.3 + (random.NextDouble() * 14));

            CellAccumulator.Accumulate(ToFixedEdges(polygon), in box, harness.Cells);
            double[,] coverage = NonZeroCoverage(harness.Cells, box);

            for (int j = box.Top; j < box.Bottom; j++)
            {
                for (int i = box.Left; i < box.Right; i++)
                {
                    double error = Math.Abs(coverage[i - box.Left, j - box.Top] - ExactArea(polygon, i, j));
                    worst = Math.Max(worst, error);
                    Assert.IsTrue(error <= 1.0 / 255, $"polygon {p}, pixel ({i}, {j}): error {error}");
                }
            }
        }

        Assert.IsTrue(worst <= 1.0 / 255, $"worst error {worst}");
    }

    [TestMethod]
    public void SquaresAtSubpixelOffsets_HaveExactCoverage()
    {
        // A 3 × 3 px square shifted by k/8 px in x and y: an edge pixel is covered by (1 − k/8) or k/8 of its width or height; these
        // values are exact in the cell arithmetic.
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 8, 8);
        for (int k = 0; k < 8; k++)
        {
            int o = 256 + (k * 32);
            CellAccumulator.Accumulate(Closed((o, o), (o + 768, o), (o + 768, o + 768), (o, o + 768)), in box, harness.Cells);
            double[,] coverage = NonZeroCoverage(harness.Cells, box);
            double f = k / 8.0;
            double[] perColumn = [0, 1 - f, 1, 1, f, 0, 0, 0];
            for (int j = 0; j < 8; j++)
            {
                for (int i = 0; i < 8; i++)
                {
                    Assert.AreEqual(perColumn[i] * perColumn[j], coverage[i, j], 0, $"offset {k}/8, pixel ({i}, {j})");
                }
            }
        }
    }

    [TestMethod]
    public void FlattenedClippedAndAccumulatedPolygon_HasTheExactCoverage()
    {
        // The whole front of the pipeline: a convex polygon far beyond the clip on the left and right is flattened, clipped (the parts
        // left of the clip become vertical edges at its left side) and accumulated; every pixel of the clip has the exact area.
        using var harness = new Harness();
        using var edges = new EdgeList(harness.Budget);
        using var clipped = new FixedEdgeList(harness.Budget);
        var clip = new HandlerGuards.PixelBox(0, 0, 32, 32);
        (double X, double Y)[] polygon = [(-40.5, 3.25), (20.75, -5.5), (70.125, 18.375), (10.5, 30.0)];
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2((float)polygon[0].X, (float)polygon[0].Y));
        foreach ((double x, double y) in polygon.Skip(1))
        {
            _ = builder.LineTo(new Vector2((float)x, (float)y));
        }

        var path = builder.Close().ToPath();
        Matrix3x2 identity = Matrix3x2.Identity;
        new DeviceFlattener().Flatten(path, in identity, edges);
        Assert.IsTrue(EdgeClipper.Clip(edges, in clip, clipped));

        CellAccumulator.Accumulate(clipped.Edges, in clip, harness.Cells);
        double[,] coverage = NonZeroCoverage(harness.Cells, clip);

        int full = 0;
        for (int j = 0; j < 32; j++)
        {
            for (int i = 0; i < 32; i++)
            {
                double exact = ExactArea(polygon, i, j);
                Assert.AreEqual(exact, coverage[i, j], 1.0 / 255, $"pixel ({i}, {j})");
                full += exact == 1 ? 1 : 0;
            }
        }

        Assert.IsTrue(full > 400, $"{full} pixels fully covered.");
    }

    // ------------------------------------------------------------------ pooling and arguments

    [TestMethod]
    public void BufferGrowsBeyondItsFirstArrayAndKeepsEveryCell()
    {
        // A diamond with corners near the middles of a 400 px square: its four edges cross 400 rows each, two of them at slightly
        // more than 45°, about 1,500 cells in all, well past the 1,024 of the first array, and the rows still sum to zero.
        using var harness = new Harness();
        FixedEdge[] diamond = Closed((200 * 256, 3), (400 * 256, (200 * 256) + 7), (200 * 256, 400 * 256), (5, 200 * 256));

        CellRow[] cells = harness.Accumulate(new HandlerGuards.PixelBox(0, 0, 512, 512), diamond);

        Assert.IsTrue(cells.Length > 1024, $"{cells.Length} cells");
        Assert.AreEqual(cells.Length, harness.Cells.Count);
        Assert.IsTrue(CoverPerRow(harness.Cells).Values.All(static s => s == 0));
    }

    // Found by the pdf-export fuzz target: every edge that starts left of the last cell was searched for from the head of the row. One dashed line, in a row of 32,768 columns, took 18 seconds.
    [TestMethod]
    [DataRow(32_768, 1, 1 << 21)]
    [DataRow(32_768, 3, 1 << 17)]
    [DataRow(700, 2_000, 1 << 17)]
    [Timeout(TestTimeouts.Slow)]
    public void EdgesInAnyOrderInWideRows_GiveTheSumOfEveryCell(int columns, int rows, int count)
    {
        // Vertical edges of one row each, at places that a linear congruential generator gives, so that most are left of the one before.
        const int Left = -5;
        const int Top = 7;
        var edges = new FixedEdge[count];
        int[,] cover = new int[rows, columns];
        int[,] area = new int[rows, columns];
        uint random = 1;
        for (int i = 0; i < count; i++)
        {
            random = unchecked((random * 1_664_525) + 1_013_904_223);
            int column = (int)((random >> 8) % (uint)columns);
            int row = (int)((random >> 3) % (uint)rows);
            int x = ((column + Left) * 256) + 64;
            int y = (row + Top) * 256;
            edges[i] = new FixedEdge(x, y, x, y + 128);
            cover[row, column] += 128;
            area[row, column] += 128 * 128;
        }

        using var harness = new Harness();
        CellAccumulator.Accumulate(edges, new HandlerGuards.PixelBox(Left, Top, Left + columns, Top + rows), harness.Cells);

        int cells = 0;
        for (int row = harness.Cells.Top; row < harness.Cells.Bottom; row++)
        {
            int last = Left - 1;
            foreach (Cell cell in harness.Cells.GetRow(row))
            {
                Assert.IsGreaterThan(last, cell.Column, "The columns of a row go up.");
                last = cell.Column;
                if (cell.Cover != cover[row - Top, cell.Column - Left] || cell.Area != area[row - Top, cell.Column - Left])
                {
                    Assert.Fail($"Row {row}, column {cell.Column}: {cell}.");
                }

                cells++;
            }
        }

        Assert.AreEqual(cover.Cast<int>().Count(static value => value != 0), cells);
    }

    [TestMethod]
    public void AccumulatingWithWarmBuffers_AllocatesNothing()
    {
        using var harness = new Harness();
        FixedEdge[] polygon = Closed((100, 200), (5000, 900), (3000, 6000), (-400, 3000));

        // The first round warms up all that the others do: the runtime allocates once, when code runs for the first time.
        AccumulateAndRead();
        int count = harness.Cells.Count;

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            AccumulateAndRead();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsTrue(count > 20);
        Assert.AreEqual(count, harness.Cells.Count);
        Assert.AreEqual(0, allocated);

        void AccumulateAndRead()
        {
            CellAccumulator.Accumulate(polygon, in s_box, harness.Cells);
            for (int row = harness.Cells.Top; row < harness.Cells.Bottom; row++)
            {
                foreach (Cell cell in harness.Cells.GetRow(row))
                {
                    _ = cell;
                }
            }
        }
    }

    [TestMethod]
    public void DisposedBuffer_CanBeResetAndUsedAgain()
    {
        using var harness = new Harness();
        _ = harness.Accumulate(s_box, new FixedEdge(300, 100, 300, 700));
        harness.Cells.Dispose();
        Assert.AreEqual(0, harness.Cells.Count);

        CellRow[] cells = harness.Accumulate(s_box, new FixedEdge(300, 100, 300, 700));

        Assert.AreEqual(3, cells.Length);
    }

    [TestMethod]
    public void InvalidArguments_AreRefused()
    {
        using var harness = new Harness();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CellAccumulator.Accumulate([], in s_box, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CellAccumulator.AddEdge(new FixedEdge(0, 0, 0, 256), null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CellBuffer(null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => harness.Cells.Reset(5, 0, 4, 8));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => harness.Cells.Reset(0, 5, 4, 4));
    }
}
