// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Coverage;

/// <summary>
/// The row sweep of the rasterizer (T25.01.04, FR-RAS-042, FR-RAS-045, RR-RAS-002, spec 25 section 6.3 steps 4 to 6): the running cover
/// of a row's cells gives each pixel its signed numerator n = C × 512 − area, the fill rule folds it, and equal neighbouring runs merge.
/// Expected values are computed by hand or from the exact area of the shapes in double precision, never from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-042")]
[Requirement("FR-RAS-045")]
[Requirement("RR-RAS-002")]
public sealed class RowSweeperTests
{
    private sealed class Harness : IDisposable
    {
        internal Harness()
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Cells = new CellBuffer(Budget);
            Spans = new SpanList(Budget);
        }

        internal ResourceBudget Budget { get; }

        internal CellBuffer Cells { get; }

        internal SpanList Spans { get; }

        // The spans of one row of the buffer's current cells.
        internal CoverageSpan[] Sweep(int row, FillRule rule = FillRule.NonZero)
        {
            RowSweeper.SweepRow(Cells, row, rule, Spans);
            return Spans.Spans.ToArray();
        }

        // Accumulates the edges and sweeps every row of the box into a dense image of 8-bit coverage, indexed [row - Top, column - Left].
        internal byte[,] Render(HandlerGuards.PixelBox box, FillRule rule, params FixedEdge[] edges)
        {
            CellAccumulator.Accumulate(edges, in box, Cells);
            byte[,] image = new byte[box.Height, box.Width];
            for (int row = box.Top; row < box.Bottom; row++)
            {
                RowSweeper.SweepRow(Cells, row, rule, Spans);
                foreach (CoverageSpan span in Spans.Spans)
                {
                    Assert.IsTrue(span.X >= box.Left && span.X + span.Length <= box.Right, "A span lies outside the box.");
                    for (int x = span.X; x < span.X + span.Length; x++)
                    {
                        image[row - box.Top, x - box.Left] = span.Coverage;
                    }
                }
            }

            return image;
        }

        public void Dispose()
        {
            Spans.Dispose();
            Cells.Dispose();
            Budget.Dispose();
        }
    }

    // The fixed-point edges of a closed polygon given in 1/256 pixel units; horizontal edges are left out, as the clipper leaves them out.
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

    // A rectangle [x0, x1] × [y0, y1] in pixels (multiples of 1/256), clockwise on screen (y down), or the other way round when
    // reversed, so that its winding number is +1 or −1.
    private static FixedEdge[] Rectangle(double x0, double y0, double x1, double y1, bool reversed = false)
    {
        int ax = (int)(x0 * 256);
        int ay = (int)(y0 * 256);
        int bx = (int)(x1 * 256);
        int by = (int)(y1 * 256);
        return reversed
            ? Closed((ax, ay), (ax, by), (bx, by), (bx, ay))
            : Closed((ax, ay), (bx, ay), (bx, by), (ax, by));
    }

    // The exact coverage of the pixel (px, py) by the rectangle [x0, x1] × [y0, y1], as an 8-bit value rounded half up. All values are
    // multiples of 1/64, so the products are exact in a double.
    private static byte ExactRectangleCoverage(int px, int py, double x0, double y0, double x1, double y1)
    {
        double width = Math.Max(0, Math.Min(px + 1, x1) - Math.Max(px, x0));
        double height = Math.Max(0, Math.Min(py + 1, y1) - Math.Max(py, y0));
        return (byte)Math.Floor(width * height * 255 + 0.5);
    }

    // ------------------------------------------------------------------ exact values for squares at subpixel offsets

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void SquareAtSubpixelOffsets_HasTheExactAreaInEveryPixel(int eighths)
    {
        // Offsets k/8 in x and (7 − k)/8 in y, so that every combination of fractions appears over the eight rows of the data.
        double ox = 2 + eighths / 8.0;
        double oy = 3 + (7 - eighths) / 8.0;
        const double Size = 4.375;
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 12, 12);

        foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
        {
            byte[,] image = harness.Render(box, rule, Rectangle(ox, oy, ox + Size, oy + Size));

            for (int y = 0; y < 12; y++)
            {
                for (int x = 0; x < 12; x++)
                {
                    Assert.AreEqual(ExactRectangleCoverage(x, y, ox, oy, ox + Size, oy + Size), image[y, x], $"{rule} pixel ({x}, {y}) at offset {eighths}/8");
                }
            }
        }
    }

    [TestMethod]
    public void SquareInsideAndOutside_Is255And0()
    {
        using var harness = new Harness();

        byte[,] image = harness.Render(new HandlerGuards.PixelBox(0, 0, 8, 8), FillRule.NonZero, Rectangle(2, 2, 6, 6));

        Assert.AreEqual(255, image[3, 3]);
        Assert.AreEqual(255, image[2, 2]);
        Assert.AreEqual(255, image[5, 5]);
        Assert.AreEqual(0, image[1, 3]);
        Assert.AreEqual(0, image[3, 6]);
        Assert.AreEqual(0, image[6, 3]);
        Assert.AreEqual(0, image[0, 0]);
    }

    [TestMethod]
    public void QuarterAndHalfCoveredPixels_Are64And128()
    {
        // The square [0.5, 1.5]² covers a quarter of each of the pixels (0, 0), (1, 0), (0, 1) and (1, 1): 0.25 × 255 = 63.75 → 64. The
        // rectangle [0.5, 1.5] × [0, 2] covers half of the pixels (0, 0) to (1, 1): 0.5 × 255 = 127.5 → 128.
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 4, 4);

        byte[,] quarter = harness.Render(box, FillRule.NonZero, Rectangle(0.5, 0.5, 1.5, 1.5));
        byte[,] half = harness.Render(box, FillRule.NonZero, Rectangle(0.5, 0, 1.5, 2));

        foreach ((int x, int y) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
        {
            Assert.AreEqual(64, quarter[y, x], $"quarter ({x}, {y})");
            Assert.AreEqual(128, half[y, x], $"half ({x}, {y})");
        }

        Assert.AreEqual(0, quarter[2, 2]);
        Assert.AreEqual(0, half[0, 2]);
    }

    [TestMethod]
    public void DiagonalEdgeThroughAPixel_HasTheExactTriangleArea()
    {
        // The right triangle (0,0) (4,0) (0,4) has the hypotenuse x + y = 4, which cuts the pixels (3,0), (2,1), (1,2) and (0,3) exactly in
        // half (128); the pixels left of and above them are full, those right of and below them are empty.
        using var harness = new Harness();

        byte[,] image = harness.Render(new HandlerGuards.PixelBox(0, 0, 6, 6), FillRule.NonZero, Closed((0, 0), (1024, 0), (0, 1024)));

        Assert.AreEqual(255, image[0, 0]);
        Assert.AreEqual(255, image[0, 2]);
        Assert.AreEqual(128, image[0, 3]);
        Assert.AreEqual(128, image[1, 2]);
        Assert.AreEqual(128, image[2, 1]);
        Assert.AreEqual(128, image[3, 0]);
        Assert.AreEqual(0, image[0, 4]);
        Assert.AreEqual(0, image[3, 1]);
        Assert.AreEqual(0, image[4, 0]);
    }

    // ------------------------------------------------------------------ fill rules

    [TestMethod]
    public void OverlappingSquares_SumTheirCoverageAndFoldItByTheRule()
    {
        // Two squares of the same direction: x 4..12 and x 4.5..12 over y 2..6. Pixel column 4 has coverage 1 + 0.5 = 1.5 in the sum.
        // NonZero clamps to 1 (255); EvenOdd folds 1.5 to 0.5 (128). Column 5 and beyond have a sum of 2: 255 and 0.
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 16, 8);
        FixedEdge[] edges = [.. Rectangle(4, 2, 12, 6), .. Rectangle(4.5, 2, 12, 6)];

        byte[,] nonZero = harness.Render(box, FillRule.NonZero, edges);
        byte[,] evenOdd = harness.Render(box, FillRule.EvenOdd, edges);

        Assert.AreEqual(255, nonZero[3, 4]);
        Assert.AreEqual(255, nonZero[3, 5]);
        Assert.AreEqual(128, evenOdd[3, 4]);
        Assert.AreEqual(0, evenOdd[3, 5]);
        Assert.AreEqual(0, evenOdd[3, 11]);
        Assert.AreEqual(0, nonZero[3, 12]);
    }

    [TestMethod]
    public void SelfIntersectingStar_IsFilledAtTheCentreByNonZeroAndEmptyByEvenOdd()
    {
        FixedEdge[] star = Pentagram(32, 32, 24);
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 64, 64);

        byte[,] nonZero = harness.Render(box, FillRule.NonZero, star);
        byte[,] evenOdd = harness.Render(box, FillRule.EvenOdd, star);

        // The centre is inside the inner pentagon, which the star's winding covers twice.
        Assert.AreEqual(255, nonZero[31, 31]);
        Assert.AreEqual(255, nonZero[32, 32]);
        Assert.AreEqual(0, evenOdd[31, 31]);
        Assert.AreEqual(0, evenOdd[32, 32]);

        // The top arm (one winding) is filled under both rules, and the corners of the box are empty.
        Assert.AreEqual(255, nonZero[12, 31]);
        Assert.AreEqual(255, nonZero[12, 32]);
        Assert.AreEqual(255, evenOdd[12, 31]);
        Assert.AreEqual(255, evenOdd[12, 32]);
        Assert.AreEqual(0, nonZero[0, 0]);
        Assert.AreEqual(0, evenOdd[63, 63]);
    }

    [TestMethod]
    public void SelfIntersectingStar_AgreesWithAPointInPolygonTestAwayFromTheEdges()
    {
        // The oracle is the winding number of the pentagram at each pixel centre, in doubles; pixels whose centre is within 1.5 pixels of an
        // edge are left out because their coverage is partial.
        (double X, double Y)[] vertices = PentagramVertices(32, 32, 24);
        FixedEdge[] star = Pentagram(32, 32, 24);
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 64, 64);
        byte[,] nonZero = harness.Render(box, FillRule.NonZero, star);
        byte[,] evenOdd = harness.Render(box, FillRule.EvenOdd, star);

        int checkedPixels = 0;
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                if (DistanceToPolygon(vertices, x + 0.5, y + 0.5) <= 1.5)
                {
                    continue;
                }

                int winding = Winding(vertices, x + 0.5, y + 0.5);
                Assert.AreEqual(winding != 0 ? 255 : 0, nonZero[y, x], $"NonZero ({x}, {y}) winding {winding}");
                Assert.AreEqual((winding & 1) != 0 ? 255 : 0, evenOdd[y, x], $"EvenOdd ({x}, {y}) winding {winding}");
                checkedPixels++;
            }
        }

        Assert.IsTrue(checkedPixels > 3000, $"Only {checkedPixels} pixels were compared.");
    }

    [TestMethod]
    public void NestedRingsWithEqualWinding_AreAHoleOnlyUnderEvenOdd()
    {
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 64, 64);
        FixedEdge[] rings = [.. Rectangle(8, 8, 56, 56), .. Rectangle(20, 20, 44, 44)];

        byte[,] nonZero = harness.Render(box, FillRule.NonZero, rings);
        byte[,] evenOdd = harness.Render(box, FillRule.EvenOdd, rings);

        Assert.AreEqual(255, nonZero[10, 10]);
        Assert.AreEqual(255, evenOdd[10, 10]);
        Assert.AreEqual(255, nonZero[30, 30]);
        Assert.AreEqual(0, evenOdd[30, 30]);
        Assert.AreEqual(0, nonZero[2, 2]);
        Assert.AreEqual(0, evenOdd[2, 2]);
    }

    [TestMethod]
    public void NestedRingsWithOppositeWinding_AreAHoleUnderBothRules()
    {
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 64, 64);
        FixedEdge[] rings = [.. Rectangle(8, 8, 56, 56), .. Rectangle(20, 20, 44, 44, reversed: true)];

        byte[,] nonZero = harness.Render(box, FillRule.NonZero, rings);
        byte[,] evenOdd = harness.Render(box, FillRule.EvenOdd, rings);

        Assert.AreEqual(255, nonZero[10, 10]);
        Assert.AreEqual(255, evenOdd[10, 10]);
        Assert.AreEqual(0, nonZero[30, 30]);
        Assert.AreEqual(0, evenOdd[30, 30]);
        Assert.AreEqual(0, nonZero[2, 2]);
    }

    [TestMethod]
    public void NegativeWinding_FillsLikePositiveWinding()
    {
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 12, 12);

        byte[,] forward = harness.Render(box, FillRule.NonZero, Rectangle(2.25, 2.5, 9.5, 8.75));
        byte[,] backward = harness.Render(box, FillRule.NonZero, Rectangle(2.25, 2.5, 9.5, 8.75, reversed: true));

        CollectionAssert.AreEqual(forward, backward);
    }

    [TestMethod]
    public void HighWindingNumber_IsExactUpToTheLimitOfTheArithmetic()
    {
        // A winding number w is a cover of w × 256, so C × 512 reaches w × 131,072; 16,383 is the largest odd w that fits in an int.
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 4, 1);
        harness.Cells.Add(1, 0, 16_383 * 256, 0);
        harness.Cells.Add(2, 0, -16_383 * 256, 0);

        // The sum is 16,383 (odd) at column 1: filled under both rules; at column 2 it is back to 0.
        CollectionAssert.AreEqual(new[] { new CoverageSpan(1, 1, 255) }, harness.Sweep(0, FillRule.NonZero));
        CollectionAssert.AreEqual(new[] { new CoverageSpan(1, 1, 255) }, harness.Sweep(0, FillRule.EvenOdd));

        harness.Cells.Reset(0, 0, 4, 1);
        harness.Cells.Add(1, 0, 16_382 * 256, 0);
        harness.Cells.Add(2, 0, -16_382 * 256, 0);

        CollectionAssert.AreEqual(new[] { new CoverageSpan(1, 1, 255) }, harness.Sweep(0, FillRule.NonZero));
        Assert.AreEqual(0, harness.Sweep(0, FillRule.EvenOdd).Length);
    }

    // ------------------------------------------------------------------ the sweep over hand-made cells

    [TestMethod]
    public void RunAfterTheLastCell_ContinuesWithTheRunningCoverToTheRightOfTheBox()
    {
        // A left edge at column 3 and no closing edge (the right part was dropped): the pixels from column 3 to Right − 1 are inside.
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 10, 1);
        harness.Cells.Add(3, 0, 256, 0);

        CollectionAssert.AreEqual(new[] { new CoverageSpan(3, 7, 255) }, harness.Sweep(0));
    }

    [TestMethod]
    public void PathWhoseRightPartIsDropped_FillsToTheEndOfTheBox()
    {
        // The rectangle x 2..20 over y 0..4 in a box of 8 columns: its right edge at x = 20 is dropped by the cell walk.
        using var harness = new Harness();

        byte[,] image = harness.Render(new HandlerGuards.PixelBox(0, 0, 8, 6), FillRule.NonZero, Rectangle(2, 0, 20, 4));

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                Assert.AreEqual(x >= 2 ? 255 : 0, image[y, x], $"({x}, {y})");
            }
        }

        for (int x = 0; x < 8; x++)
        {
            Assert.AreEqual(0, image[4, x]);
        }
    }

    [TestMethod]
    public void RunBetweenCells_HasTheRunningCoverOfTheCellsBeforeIt()
    {
        // Cover 256 at column 2, cover −256 at column 6: columns 2 to 5 are inside, column 6 is back to 0 and no run is stored for it.
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 10, 1);
        harness.Cells.Add(2, 0, 256, 0);
        harness.Cells.Add(6, 0, -256, 0);

        CollectionAssert.AreEqual(new[] { new CoverageSpan(2, 4, 255) }, harness.Sweep(0));
    }

    [TestMethod]
    public void PartialCell_UsesCoverTimes512MinusArea()
    {
        // An edge at x = 128 of the cell: cover 256, area 256 × (128 + 128) = 65,536; n = 131,072 − 65,536 = 65,536 → half → 128. The
        // pixels right of the cell have n = 256 × 512 = 131,072 → 255. Column 0 before the cell stays empty.
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 5, 1);
        harness.Cells.Add(2, 0, 256, 65_536);

        CollectionAssert.AreEqual(new[] { new CoverageSpan(2, 1, 128), new CoverageSpan(3, 2, 255) }, harness.Sweep(0));
    }

    [TestMethod]
    public void EqualNeighbouringRuns_AreMerged()
    {
        // The cell at column 4 has no cover and no area, but its running cover (128) continues: columns 1 to 9 all have n = 65,536 → 128.
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 10, 1);
        harness.Cells.Add(1, 0, 128, 0);
        harness.Cells.Add(4, 0, 0, 0);

        CollectionAssert.AreEqual(new[] { new CoverageSpan(1, 9, 128) }, harness.Sweep(0));
    }

    [TestMethod]
    public void RectangleWithAPartialLeftColumn_IsTwoSpansAndAFullRectangleOne()
    {
        // x 10.5 .. 20: column 10 has half coverage, columns 11 to 19 are full, column 20 is empty.
        using var harness = new Harness();
        harness.Render(new HandlerGuards.PixelBox(0, 0, 32, 12), FillRule.NonZero, Rectangle(10.5, 5, 20, 8));

        for (int row = 5; row < 8; row++)
        {
            CollectionAssert.AreEqual(new[] { new CoverageSpan(10, 1, 128), new CoverageSpan(11, 9, 255) }, harness.Sweep(row));
        }

        harness.Render(new HandlerGuards.PixelBox(0, 0, 32, 12), FillRule.NonZero, Rectangle(10, 5, 20, 8));

        for (int row = 5; row < 8; row++)
        {
            CollectionAssert.AreEqual(new[] { new CoverageSpan(10, 10, 255) }, harness.Sweep(row));
        }
    }

    [TestMethod]
    public void RowsWithoutCellsAndRowsOutsideTheBox_HaveNoSpans()
    {
        using var harness = new Harness();
        harness.Cells.Reset(0, 2, 10, 6);
        harness.Cells.Add(1, 3, 256, 0);

        Assert.AreEqual(0, harness.Sweep(2).Length);
        Assert.AreEqual(1, harness.Sweep(3).Length);
        Assert.AreEqual(0, harness.Sweep(4).Length);
        Assert.AreEqual(0, harness.Sweep(1).Length);
        Assert.AreEqual(0, harness.Sweep(6).Length);
        Assert.AreEqual(0, harness.Sweep(-1).Length);
    }

    [TestMethod]
    public void Sweep_ReplacesThePreviousContentsOfTheSpanList()
    {
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 6, 2);
        harness.Cells.Add(1, 0, 256, 0);
        harness.Cells.Add(2, 1, 256, 0);

        Assert.AreEqual(new CoverageSpan(1, 5, 255), harness.Sweep(0)[0]);
        CollectionAssert.AreEqual(new[] { new CoverageSpan(2, 4, 255) }, harness.Sweep(1));
    }

    [TestMethod]
    public void EmptyAndDegeneratePaths_ProduceNoSpans()
    {
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(0, 0, 16, 16);

        // A collinear path (a sliver of zero width: up and down the same line) has no net cover anywhere.
        byte[,] image = harness.Render(box, FillRule.NonZero, new FixedEdge(512, 256, 512, 2048), new FixedEdge(512, 2048, 512, 256));

        foreach (byte value in image)
        {
            Assert.AreEqual(0, value);
        }

        image = harness.Render(box, FillRule.EvenOdd);
        foreach (byte value in image)
        {
            Assert.AreEqual(0, value);
        }
    }

    [TestMethod]
    public void InvalidFillRule_Throws()
    {
        using var harness = new Harness();
        harness.Cells.Reset(0, 0, 4, 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RowSweeper.SweepRow(harness.Cells, 0, (FillRule)7, harness.Spans));
        Assert.ThrowsExactly<ArgumentNullException>(() => RowSweeper.SweepRow(null!, 0, FillRule.NonZero, harness.Spans));
        Assert.ThrowsExactly<ArgumentNullException>(() => RowSweeper.SweepRow(harness.Cells, 0, FillRule.NonZero, null!));
    }

    [TestMethod]
    public void SpanList_KeepsRunsCanonical()
    {
        using var harness = new Harness();
        SpanList spans = harness.Spans;

        spans.Add(0, 3, 0);
        spans.Add(0, 0, 9);
        Assert.AreEqual(0, spans.Count);

        spans.Add(2, 3, 9);
        spans.Add(5, 2, 9);
        spans.Add(7, 1, 10);
        spans.Add(9, 1, 10);

        CollectionAssert.AreEqual(
            new[] { new CoverageSpan(2, 5, 9), new CoverageSpan(7, 1, 10), new CoverageSpan(9, 1, 10) },
            spans.Spans.ToArray());

        spans.Clear();
        Assert.AreEqual(0, spans.Count);
    }

    [TestMethod]
    public void SpanList_GrowsBeyondItsFirstBuffer()
    {
        using var harness = new Harness();

        for (int i = 0; i < 1000; i++)
        {
            harness.Spans.Add(2 * i, 1, 7);
        }

        Assert.AreEqual(1000, harness.Spans.Count);
        Assert.AreEqual(new CoverageSpan(1998, 1, 7), harness.Spans.Spans[999]);
        Assert.AreEqual(new CoverageSpan(0, 1, 7), harness.Spans.Spans[0]);
    }

    // ------------------------------------------------------------------ pentagram oracle

    // The vertices of a {5/2} star in the order that the path visits them, rounded to the 1/256 grid: every second vertex of a regular
    // pentagon whose first vertex points up.
    private static (double X, double Y)[] PentagramVertices(double cx, double cy, double radius)
    {
        var points = new (double X, double Y)[5];
        for (int k = 0; k < 5; k++)
        {
            int vertex = 2 * k % 5;
            double angle = (-90 + 72 * vertex) * Math.PI / 180;
            points[k] = (Math.Round((cx + radius * Math.Cos(angle)) * 256) / 256, Math.Round((cy + radius * Math.Sin(angle)) * 256) / 256);
        }

        return points;
    }

    private static FixedEdge[] Pentagram(double cx, double cy, double radius)
    {
        (double X, double Y)[] vertices = PentagramVertices(cx, cy, radius);
        var points = new (int, int)[5];
        for (int i = 0; i < 5; i++)
        {
            points[i] = ((int)Math.Round(vertices[i].X * 256), (int)Math.Round(vertices[i].Y * 256));
        }

        return Closed(points);
    }

    // The winding number of a closed polygon around a point (the sign convention does not matter; the magnitude is used).
    private static int Winding((double X, double Y)[] polygon, double px, double py)
    {
        int winding = 0;
        for (int i = 0; i < polygon.Length; i++)
        {
            (double x0, double y0) = polygon[i];
            (double x1, double y1) = polygon[(i + 1) % polygon.Length];
            double side = (x1 - x0) * (py - y0) - (px - x0) * (y1 - y0);
            if (y0 <= py && y1 > py && side > 0)
            {
                winding++;
            }
            else if (y0 > py && y1 <= py && side < 0)
            {
                winding--;
            }
        }

        return Math.Abs(winding);
    }

    private static double DistanceToPolygon((double X, double Y)[] polygon, double px, double py)
    {
        double best = double.MaxValue;
        for (int i = 0; i < polygon.Length; i++)
        {
            (double x0, double y0) = polygon[i];
            (double x1, double y1) = polygon[(i + 1) % polygon.Length];
            double dx = x1 - x0;
            double dy = y1 - y0;
            double t = Math.Clamp(((px - x0) * dx + (py - y0) * dy) / (dx * dx + dy * dy), 0, 1);
            best = Math.Min(best, Math.Sqrt(Math.Pow(px - (x0 + t * dx), 2) + Math.Pow(py - (y0 + t * dy), 2)));
        }

        return best;
    }
}
