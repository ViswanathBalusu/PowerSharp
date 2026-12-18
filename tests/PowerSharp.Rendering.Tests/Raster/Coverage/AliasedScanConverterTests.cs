// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Coverage;

/// <summary>
/// The non-antialiased coverage of the rasterizer (T25.01.05, FR-RAS-043, RR-RAS-011, RR-RAS-001, spec 25 section 6.3): a pixel is 255
/// or 0 by the winding number at its centre, a centre on a left or top edge is inside and one on a right or bottom edge is outside, and
/// shapes that share an edge never share or miss a pixel. Expected values come from reference code that works differently from the
/// converter: closed-form rectangle tests on exact multiples of 1/256, and a winding number by the classic ray algorithm in exact
/// integer arithmetic.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-043")]
[Requirement("RR-RAS-011")]
[Requirement("RR-RAS-001")]
public sealed class AliasedScanConverterTests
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

        // Converts the edges and sweeps every row of the box into a dense image of 8-bit coverage, indexed [row - Top, column - Left].
        internal byte[,] Render(HandlerGuards.PixelBox box, FillRule rule, params FixedEdge[] edges)
        {
            AliasedScanConverter.Accumulate(edges, in box, Cells);
            byte[,] image = new byte[box.Height, box.Width];
            for (int row = box.Top; row < box.Bottom; row++)
            {
                AliasedScanConverter.SweepRow(Cells, row, rule, Spans);
                int end = 0;
                foreach (CoverageSpan span in Spans.Spans)
                {
                    Assert.AreEqual(255, span.Coverage, "A span has a coverage other than 255.");
                    Assert.IsTrue(span.X >= box.Left && span.X + span.Length <= box.Right, "A span lies outside the box.");
                    Assert.IsTrue(span.X >= end, "Spans overlap or are out of order.");
                    end = span.X + span.Length;
                    for (int x = span.X; x < end; x++)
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

    private static HandlerGuards.PixelBox Box(int width, int height)
    {
        return new HandlerGuards.PixelBox(0, 0, width, height);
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

    // The rectangle [x0, x1] × [y0, y1] in 1/256 pixel units, clockwise on screen, or the other way round when reversed.
    private static FixedEdge[] Rectangle(int x0, int y0, int x1, int y1, bool reversed = false)
    {
        return reversed
            ? Closed((x0, y0), (x0, y1), (x1, y1), (x1, y0))
            : Closed((x0, y0), (x1, y0), (x1, y1), (x0, y1));
    }

    // The coverage of pixel (px, py) by a rectangle, computed from the definition: the centre is inside when x0 <= cx < x1 and y0 <= cy < y1.
    private static byte ExpectedRectangle(int px, int py, int x0, int y0, int x1, int y1)
    {
        int cx = (px * 256) + 128;
        int cy = (py * 256) + 128;
        return x0 <= cx && cx < x1 && y0 <= cy && cy < y1 ? (byte)255 : (byte)0;
    }

    private static void AssertRectangle(byte[,] image, int x0, int y0, int x1, int y1)
    {
        for (int y = 0; y < image.GetLength(0); y++)
        {
            for (int x = 0; x < image.GetLength(1); x++)
            {
                Assert.AreEqual(ExpectedRectangle(x, y, x0, y0, x1, y1), image[y, x], $"Pixel ({x}, {y}) of the rectangle ({x0}, {y0})-({x1}, {y1}).");
            }
        }
    }

    private static int FixedOf(double pixels)
    {
        return (int)Math.Round(pixels * 256, MidpointRounding.ToEven);
    }

    // ------------------------------------------------------------------ rectangles on pixel centres: the top-left rule

    [TestMethod]
    public void RectangleWithEdgesOnPixelCentres_IncludesLeftAndTopAndExcludesRightAndBottom()
    {
        using var harness = new Harness();

        // [0.5, 3.5] × [0.5, 2.5]: the centres 0.5 (left, top) are inside, the centres 3.5 (right) and 2.5 (bottom) are outside.
        byte[,] image = harness.Render(Box(6, 6), FillRule.NonZero, Rectangle(128, 128, 896, 640));

        for (int y = 0; y < 6; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                byte expected = x is >= 0 and <= 2 && y is 0 or 1 ? (byte)255 : (byte)0;
                Assert.AreEqual(expected, image[y, x], $"Pixel ({x}, {y}).");
            }
        }
    }

    [TestMethod]
    public void RectangleWithEdgesOnPixelCentres_IsTheSameInEitherOrientationAndBothRules()
    {
        using var harness = new Harness();
        foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
        {
            foreach (bool reversed in new[] { false, true })
            {
                byte[,] image = harness.Render(Box(8, 8), rule, Rectangle(384, 128, 1664, 1920, reversed));
                AssertRectangle(image, 384, 128, 1664, 1920);
            }
        }
    }

    [TestMethod]
    [DataRow(0, 0, 256, 256)] // exactly one pixel: its centre is inside, no other
    [DataRow(129, 129, 384, 384)] // one step right of the centre: the pixel (0, 0) is outside
    [DataRow(127, 127, 129, 129)] // a rectangle only 2/256 wide around the centre of pixel (0, 0)
    [DataRow(128, 128, 129, 129)] // the smallest rectangle that has the centre as its top-left corner
    [DataRow(127, 127, 128, 128)] // ends exactly at the centre: nothing inside
    [DataRow(100, 300, 1900, 1700)]
    [DataRow(-300, -300, 700, 700)] // starts left of and above the box
    [DataRow(1500, 1500, 5000, 5000)] // ends right of and below the box
    public void Rectangle_FollowsThePixelCentreDefinition(int x0, int y0, int x1, int y1)
    {
        using var harness = new Harness();

        byte[,] image = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(x0, y0, x1, y1));

        AssertRectangle(image, x0, y0, x1, y1);
    }

    [TestMethod]
    public void RandomRectangles_FollowThePixelCentreDefinition()
    {
        var random = new Random(25_01_05);
        using var harness = new Harness();
        for (int i = 0; i < 300; i++)
        {
            int x0 = random.Next(-300, 2300);
            int y0 = random.Next(-300, 2300);
            int x1 = x0 + random.Next(1, 2000);
            int y1 = y0 + random.Next(1, 2000);

            // Every few rectangles, put the edges exactly on pixel centres (128 mod 256).
            if (i % 3 == 0)
            {
                x0 = (x0 & ~255) + 128;
                y0 = (y0 & ~255) + 128;
                x1 = (x1 & ~255) + 128;
                y1 = (y1 & ~255) + 128;
            }

            byte[,] image = harness.Render(Box(8, 8), i % 2 == 0 ? FillRule.NonZero : FillRule.EvenOdd, Rectangle(x0, y0, x1, y1, i % 5 == 0));
            AssertRectangle(image, x0, y0, x1, y1);
        }
    }

    // ------------------------------------------------------------------ abutting shapes cover every pixel exactly once

    [TestMethod]
    public void TwoAbuttingRectangles_CoverEveryPixelExactlyOnce()
    {
        using var harness = new Harness();
        foreach (int split in new[] { 384, 640, 700, 1000, 1152, 1664 })
        {
            // A vertical shared edge, and the same split along y.
            byte[,] left = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(100, 150, split, 1900));
            byte[,] right = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(split, 150, 1800, 1900));
            AssertCoveredOnce(left, right, 100, 150, 1800, 1900);

            byte[,] top = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(100, 150, 1800, split));
            byte[,] bottom = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(100, split, 1800, 1900));
            AssertCoveredOnce(top, bottom, 100, 150, 1800, 1900);
        }
    }

    [TestMethod]
    public void RandomSplitRectangles_CoverEveryPixelExactlyOnce()
    {
        var random = new Random(1_000_025);
        using var harness = new Harness();
        for (int i = 0; i < 300; i++)
        {
            int x0 = random.Next(0, 1000);
            int y0 = random.Next(0, 1000);
            int x1 = x0 + random.Next(300, 1000);
            int y1 = y0 + random.Next(300, 1000);
            bool vertical = i % 2 == 0;
            int low = vertical ? x0 : y0;
            int high = vertical ? x1 : y1;

            // Half of the splits are exactly on a pixel centre, the others anywhere on the 1/256 grid.
            int split = random.Next(low + 1, high);
            if (i % 4 >= 2)
            {
                split = Math.Clamp((split & ~255) | 128, low + 1, high - 1);
            }

            byte[,] first = vertical
                ? harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(x0, y0, split, y1))
                : harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(x0, y0, x1, split));
            byte[,] second = vertical
                ? harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(split, y0, x1, y1, reversed: true))
                : harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(x0, split, x1, y1, reversed: true));
            AssertCoveredOnce(first, second, x0, y0, x1, y1);
        }
    }

    [TestMethod]
    public void FourRectanglesAroundACommonCorner_CoverEveryPixelExactlyOnce()
    {
        using var harness = new Harness();
        foreach ((int cx, int cy) in new[] { (640, 640), (700, 650), (128, 128), (1024, 384) })
        {
            byte[,] a = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(100, 100, cx, cy));
            byte[,] b = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(cx, 100, 1900, cy));
            byte[,] c = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(100, cy, cx, 1900));
            byte[,] d = harness.Render(Box(8, 8), FillRule.NonZero, Rectangle(cx, cy, 1900, 1900));
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    int sum = a[y, x] + b[y, x] + c[y, x] + d[y, x];
                    Assert.AreEqual(ExpectedRectangle(x, y, 100, 100, 1900, 1900), (byte)sum, $"Pixel ({x}, {y}) with the corner at ({cx}, {cy}).");
                }
            }
        }
    }

    [TestMethod]
    public void TwoTrianglesSharingADiagonal_CoverEveryPixelExactlyOnce()
    {
        using var harness = new Harness();

        // The second and third rectangles have the diagonal through pixel centres; the others do not. Both diagonals of each are tried.
        (int X0, int Y0, int X1, int Y1)[] rectangles =
        [
            (128, 128, 1664, 1664),
            (50, 90, 1900, 1750),
            (300, 200, 1777, 1802),
            (128, 640, 1664, 1280),
            (5, 7, 2043, 2041),
        ];
        foreach ((int x0, int y0, int x1, int y1) in rectangles)
        {
            // The diagonal from the top-left to the bottom-right corner.
            byte[,] upper = harness.Render(Box(8, 8), FillRule.NonZero, Closed((x0, y0), (x1, y0), (x1, y1)));
            byte[,] lower = harness.Render(Box(8, 8), FillRule.NonZero, Closed((x0, y0), (x1, y1), (x0, y1)));
            AssertCoveredOnce(upper, lower, x0, y0, x1, y1);

            // The diagonal from the top-right to the bottom-left corner.
            byte[,] first = harness.Render(Box(8, 8), FillRule.NonZero, Closed((x0, y0), (x1, y0), (x0, y1)));
            byte[,] second = harness.Render(Box(8, 8), FillRule.NonZero, Closed((x1, y0), (x1, y1), (x0, y1)));
            AssertCoveredOnce(first, second, x0, y0, x1, y1);
        }
    }

    // The two images do not overlap and together are exactly the rectangle.
    private static void AssertCoveredOnce(byte[,] first, byte[,] second, int x0, int y0, int x1, int y1)
    {
        for (int y = 0; y < first.GetLength(0); y++)
        {
            for (int x = 0; x < first.GetLength(1); x++)
            {
                int sum = first[y, x] + second[y, x];
                Assert.IsTrue(sum is 0 or 255, $"Pixel ({x}, {y}) is covered twice by shapes that abut.");
                Assert.AreEqual(ExpectedRectangle(x, y, x0, y0, x1, y1), (byte)sum, $"Pixel ({x}, {y}) of the union ({x0}, {y0})-({x1}, {y1}).");
            }
        }
    }

    // ------------------------------------------------------------------ self-intersecting star under both fill rules

    // The winding number of a closed polygon at (px, py), by the classic ray algorithm in exact 128-bit arithmetic; throws when the
    // point lies on an edge, where the rule of the converter and the ray algorithm are not meant to agree.
    private static int ReferenceWinding(FixedEdge[] edges, long px, long py)
    {
        int winding = 0;
        foreach (FixedEdge e in edges)
        {
            Int128 side = ((Int128)((long)e.X1 - e.X0) * (py - e.Y0)) - ((Int128)(px - e.X0) * ((long)e.Y1 - e.Y0));
            bool upward = e.Y0 <= py && e.Y1 > py;
            bool downward = e.Y0 > py && e.Y1 <= py;
            if (side == 0 && (upward || downward) && px >= Math.Min(e.X0, e.X1) && px <= Math.Max(e.X0, e.X1))
            {
                throw new InvalidOperationException("The test shape has a pixel centre on an edge.");
            }

            if (upward && side > 0)
            {
                winding++;
            }
            else if (downward && side < 0)
            {
                winding--;
            }
        }

        return winding;
    }

    private static FixedEdge[] Pentagram(double centreX, double centreY, double radius)
    {
        var vertices = new (int X, int Y)[5];
        for (int k = 0; k < 5; k++)
        {
            double angle = (-Math.PI / 2) + (k * 2 * Math.PI / 5);
            vertices[k] = (FixedOf(centreX + (radius * Math.Cos(angle))), FixedOf(centreY + (radius * Math.Sin(angle))));
        }

        // Every second vertex: the five lines cross each other and the middle pentagon has winding number 2.
        return Closed(vertices[0], vertices[2], vertices[4], vertices[1], vertices[3]);
    }

    [TestMethod]
    public void SelfIntersectingStar_MatchesTheReferenceWindingUnderBothFillRules()
    {
        using var harness = new Harness();
        FixedEdge[] star = Pentagram(12.3, 12.7, 10.0);
        HandlerGuards.PixelBox box = Box(25, 26);

        byte[,] nonZero = harness.Render(box, FillRule.NonZero, star);
        byte[,] evenOdd = harness.Render(box, FillRule.EvenOdd, star);

        int nonZeroCount = 0;
        int evenOddCount = 0;
        for (int y = 0; y < 26; y++)
        {
            for (int x = 0; x < 25; x++)
            {
                int winding = ReferenceWinding(star, (x * 256L) + 128, (y * 256L) + 128);
                Assert.AreEqual(winding != 0 ? 255 : 0, nonZero[y, x], $"NonZero pixel ({x}, {y}), winding {winding}.");
                Assert.AreEqual(winding % 2 != 0 ? 255 : 0, evenOdd[y, x], $"EvenOdd pixel ({x}, {y}), winding {winding}.");
                nonZeroCount += nonZero[y, x] != 0 ? 1 : 0;
                evenOddCount += evenOdd[y, x] != 0 ? 1 : 0;
            }
        }

        // The middle pentagon is inside with NonZero (winding 2) and a hole with EvenOdd.
        Assert.AreEqual(255, nonZero[12, 12], "The centre of the star with NonZero.");
        Assert.AreEqual(0, evenOdd[12, 12], "The centre of the star with EvenOdd.");
        Assert.IsTrue(nonZeroCount > evenOddCount + 10, "NonZero should cover the middle pentagon that EvenOdd leaves out.");
        Assert.IsTrue(evenOddCount > 40, "The arms of the star should be covered.");
    }

    [TestMethod]
    public void NestedRingsOfEqualAndOppositeWinding_FollowTheFillRule()
    {
        using var harness = new Harness();
        HandlerGuards.PixelBox box = Box(12, 12);

        // Outer 1..11 and inner 3.5..8.5 in the same direction: winding 2 inside.
        FixedEdge[] same = [.. Rectangle(256, 256, 2816, 2816), .. Rectangle(896, 896, 2176, 2176)];
        // The inner ring in the opposite direction: winding 0 inside.
        FixedEdge[] opposite = [.. Rectangle(256, 256, 2816, 2816), .. Rectangle(896, 896, 2176, 2176, reversed: true)];

        byte[,] sameNonZero = harness.Render(box, FillRule.NonZero, same);
        byte[,] sameEvenOdd = harness.Render(box, FillRule.EvenOdd, same);
        byte[,] oppositeNonZero = harness.Render(box, FillRule.NonZero, opposite);
        byte[,] oppositeEvenOdd = harness.Render(box, FillRule.EvenOdd, opposite);

        for (int y = 0; y < 12; y++)
        {
            for (int x = 0; x < 12; x++)
            {
                bool inOuter = ExpectedRectangle(x, y, 256, 256, 2816, 2816) != 0;
                bool inInner = ExpectedRectangle(x, y, 896, 896, 2176, 2176) != 0;
                Assert.AreEqual(inOuter ? 255 : 0, sameNonZero[y, x], $"Same direction, NonZero, ({x}, {y}).");
                Assert.AreEqual(inOuter && !inInner ? 255 : 0, sameEvenOdd[y, x], $"Same direction, EvenOdd, ({x}, {y}).");
                Assert.AreEqual(inOuter && !inInner ? 255 : 0, oppositeEvenOdd[y, x], $"Opposite, EvenOdd, ({x}, {y}).");
                Assert.AreEqual(inOuter && !inInner ? 255 : 0, oppositeNonZero[y, x], $"Opposite, NonZero hole, ({x}, {y}).");
            }
        }
    }

    // ------------------------------------------------------------------ a one-pixel-wide diagonal sliver

    [TestMethod]
    public void OnePixelWideDiagonalSliver_HasExactlyOnePixelPerRowWithoutGaps()
    {
        using var harness = new Harness();

        // A parallelogram with horizontal width exactly 1 pixel along the 45 degree diagonal from (2, 2) to (11, 10), whose left edge
        // passes through the pixel centres (2.5, 2.5), (3.5, 3.5) and so on. Row j has its centre at y = j + 0.5, where the sliver spans
        // x in [j + 0.5, j + 1.5): the left centre is on the left edge (inside), the next centre is on the right edge (outside).
        byte[,] image = harness.Render(Box(14, 12), FillRule.NonZero, Closed((512, 512), (768, 512), (2816, 2560), (2560, 2560)));

        for (int y = 0; y < 12; y++)
        {
            for (int x = 0; x < 14; x++)
            {
                bool expected = y is >= 2 and <= 9 && x == y;
                Assert.AreEqual(expected ? 255 : 0, image[y, x], $"Pixel ({x}, {y}).");
            }
        }
    }

    [TestMethod]
    public void VerticalSliverBetweenTwoPixelCentres_CoversNothing()
    {
        using var harness = new Harness();

        // A vertical sliver from x = 1.1 to x = 1.6 contains the centre 1.5, so it covers pixel 1; one from 1.6 to 2.4 contains no centre.
        byte[,] inside = harness.Render(Box(4, 4), FillRule.NonZero, Rectangle(282, 0, 410, 1024));
        byte[,] between = harness.Render(Box(4, 4), FillRule.NonZero, Rectangle(410, 0, 614, 1024));

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                Assert.AreEqual(x == 1 ? 255 : 0, inside[y, x], $"Sliver on a centre, ({x}, {y}).");
                Assert.AreEqual(0, between[y, x], $"Sliver between centres, ({x}, {y}).");
            }
        }
    }

    // ------------------------------------------------------------------ non-antialiased clips leave only 0 or 255

    [TestMethod]
    public void NonAntialiasedCircle_HasOnlyCoverage0Or255AndTheAntialiasedSweepWouldNot()
    {
        using var harness = new Harness();
        var points = new (int X, int Y)[48];
        for (int k = 0; k < points.Length; k++)
        {
            double angle = k * 2 * Math.PI / points.Length;
            points[k] = (FixedOf(8.4 + (7.3 * Math.Cos(angle))), FixedOf(8.1 + (7.3 * Math.Sin(angle))));
        }

        FixedEdge[] circle = Closed(points);
        HandlerGuards.PixelBox box = Box(17, 17);

        // Render asserts that every span has coverage 255.
        byte[,] image = harness.Render(box, FillRule.NonZero, circle);

        int covered = 0;
        foreach (byte value in image)
        {
            Assert.IsTrue(value is 0 or 255, "A coverage other than 0 or 255.");
            covered += value == 255 ? 1 : 0;
        }

        // The area of the circle is about 167.4 pixels; centre sampling lands within a few pixels of it.
        Assert.IsTrue(Math.Abs(covered - (Math.PI * 7.3 * 7.3)) < 8, $"{covered} pixels covered.");

        // The antialiased sweep of the same edges has partial coverage on the rim.
        CellAccumulator.Accumulate(circle, in box, harness.Cells);
        bool partial = false;
        for (int row = 0; row < 17; row++)
        {
            RowSweeper.SweepRow(harness.Cells, row, FillRule.NonZero, harness.Spans);
            foreach (CoverageSpan span in harness.Spans.Spans)
            {
                partial |= span.Coverage is > 0 and < 255;
            }
        }

        Assert.IsTrue(partial, "The antialiased sweep of the circle should have partial coverage.");
    }

    [TestMethod]
    [DataRow(true, true, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(false, false, true)]
    public void IsAliased_IsTrueWhenTheRenderOrTheClipIsNotAntialiased(bool renderAntialias, bool clipAntialias, bool expected)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(8, 8);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, antialias: renderAntialias);

        Assert.AreEqual(expected, AliasedScanConverter.IsAliased(context, clipAntialias));
    }

    // ------------------------------------------------------------------ the box, big coordinates and degenerate input

    [TestMethod]
    public void RectangleBeyondTheBoxOnTheLeftAndRight_CoversWholeRows()
    {
        using var harness = new Harness();
        var box = new HandlerGuards.PixelBox(2, 1, 7, 5);

        // The rectangle spans x from −3 to 20 and y from 1.5 to 3.5, so its row centres are in rows 1 and 2; the box is columns 2 to 6.
        byte[,] image = harness.Render(box, FillRule.NonZero, Rectangle(-768, 384, 5120, 896));

        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                int row = y + 1;
                Assert.AreEqual(row is 1 or 2 ? 255 : 0, image[y, x], $"Pixel ({x + 2}, {row}).");
            }
        }
    }

    [TestMethod]
    public void TriangleWithVerticesFarOutsideTheSurface_MatchesTheReferenceWinding()
    {
        using var harness = new Harness();

        // Vertices near ±2^23 pixels; the edge from A to B passes through the 32 × 32 box, so the 128-bit path decides its pixels.
        FixedEdge[] triangle = Closed((FixedOf(-8_000_000), FixedOf(-2_999_983)), (FixedOf(8_000_000), FixedOf(3_000_017)), (FixedOf(0), FixedOf(-8_000_000)));
        HandlerGuards.PixelBox box = Box(32, 32);

        byte[,] image = harness.Render(box, FillRule.NonZero, triangle);

        int covered = 0;
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                int winding = ReferenceWinding(triangle, (x * 256L) + 128, (y * 256L) + 128);
                Assert.AreEqual(winding != 0 ? 255 : 0, image[y, x], $"Pixel ({x}, {y}), winding {winding}.");
                covered += image[y, x] != 0 ? 1 : 0;
            }
        }

        // The line is y = 17 + 0.375 x, so the box is cut: some pixels inside (above the line), some outside.
        Assert.IsTrue(covered > 100 && covered < 32 * 32 - 100, $"{covered} pixels covered.");
    }

    [TestMethod]
    public void PathOfZeroAreaAndEmptyInput_DrawNothing()
    {
        using var harness = new Harness();

        // A line walked forth and back: its crossings cancel in every row.
        byte[,] line = harness.Render(Box(8, 8), FillRule.NonZero, new FixedEdge(100, 100, 1900, 1700), new FixedEdge(1900, 1700, 100, 100));
        byte[,] none = harness.Render(Box(8, 8), FillRule.NonZero);
        byte[,] outside = harness.Render(Box(8, 8), FillRule.EvenOdd, Rectangle(4000, 4000, 5000, 5000));

        foreach (byte[,] image in new[] { line, none, outside })
        {
            foreach (byte value in image)
            {
                Assert.AreEqual(0, value);
            }
        }
    }

    [TestMethod]
    public void RowOutsideTheBoxAndAnInvalidFillRule_AreHandled()
    {
        using var harness = new Harness();
        HandlerGuards.PixelBox box = Box(8, 8);
        AliasedScanConverter.Accumulate(Rectangle(256, 256, 1024, 1024), in box, harness.Cells);

        AliasedScanConverter.SweepRow(harness.Cells, 100, FillRule.NonZero, harness.Spans);
        Assert.AreEqual(0, harness.Spans.Count);

        AliasedScanConverter.SweepRow(harness.Cells, 2, FillRule.NonZero, harness.Spans);
        Assert.AreEqual(1, harness.Spans.Count);
        Assert.AreEqual(new CoverageSpan(1, 3, 255), harness.Spans.Spans[0]);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AliasedScanConverter.SweepRow(harness.Cells, 2, (FillRule)7, harness.Spans));
    }
}
