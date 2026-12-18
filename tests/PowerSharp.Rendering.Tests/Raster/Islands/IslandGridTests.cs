// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Islands;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>
/// The island grid (T25.06.02, FR-RAS-263, spec 25 sections 4.11 and 6.1). The expected cells are written down from the arithmetic of
/// the requirement (<c>x × dpi ÷ 72</c>, floored for the near edges and ceiled for the far ones) with float64 values, and the edges of
/// the placement are checked in integers: a float edge <c>e</c> lies on the inner side of the grid line <c>n</c> exactly when
/// <c>e × dpi</c> against <c>72 × n</c>, both exact in a double, says so.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-263")]
public sealed class IslandGridTests
{
    private static readonly float[] s_dpis = [72f, 96f, 144f, 150f, 300f, 450.5f, 599.99f, 1200f];

    // ------------------------------------------------------------------ snapping

    [TestMethod]
    public void Snap_FractionalBoundsAt300Dpi_FloorsTheNearEdgesAndCeilsTheFarOnes()
    {
        var bounds = new RectangleF(10.1f, 20.3f, 50.2f, 30.4f);

        var grid = IslandGrid.Snap(bounds, 300f);

        // float64: 10.1f × 300 ÷ 72 = 42.08 → 42; 20.3f → 84.58 → 84; right 60.3f → 251.25 → 252; bottom 50.7f → 211.25 → 212.
        Assert.AreEqual(42L, grid.Left);
        Assert.AreEqual(84L, grid.Top);
        Assert.AreEqual(252L, grid.Right);
        Assert.AreEqual(212L, grid.Bottom);
        Assert.AreEqual(210, grid.Width);
        Assert.AreEqual(128, grid.Height);
        Assert.AreEqual(210L * 128L, grid.PixelCount);
        Assert.AreEqual(300f, grid.Dpi);
    }

    [TestMethod]
    public void Snap_NegativeBounds_FloorTowardMinusInfinity()
    {
        // -0.5 pt × 300 ÷ 72 = -2.083 → -3; the far edge 0.5 pt is 2.083 → 3.
        var grid = IslandGrid.Snap(new RectangleF(-0.5f, -0.5f, 1f, 1f), 300f);

        Assert.AreEqual(-3L, grid.Left);
        Assert.AreEqual(-3L, grid.Top);
        Assert.AreEqual(3L, grid.Right);
        Assert.AreEqual(3L, grid.Bottom);
    }

    [TestMethod]
    [DataRow(300f, 0L, 150L, 300L)]
    [DataRow(150f, 0L, 75L, 150L)]
    [DataRow(72f, 0L, 36L, 72L)]
    public void Snap_EdgesOnTheGrid_DoNotGrow(float dpi, long left, long middle, long right)
    {
        // 0, 36 and 72 pt are on the grid of every resolution above: 36 pt × 300 ÷ 72 is exactly pixel 150.
        var grid = IslandGrid.Snap(new RectangleF(36f, 36f, 36f, 36f), dpi);

        Assert.AreEqual(middle, grid.Left);
        Assert.AreEqual(middle, grid.Top);
        Assert.AreEqual(right, grid.Right);
        Assert.AreEqual(right, grid.Bottom);
        Assert.AreEqual(left, IslandGrid.Snap(new RectangleF(0f, 0f, 36f, 36f), dpi).Left);
    }

    [TestMethod]
    public void Snap_BoundsThatLieInsideOneCell_CoverThatCell()
    {
        // 0.01 pt wide at 72 dpi lies inside pixel 10.
        var grid = IslandGrid.Snap(new RectangleF(10.25f, 10.25f, 0.01f, 0.01f), 72f);

        Assert.AreEqual(10L, grid.Left);
        Assert.AreEqual(11L, grid.Right);
        Assert.AreEqual(1, grid.Width);
        Assert.AreEqual(1, grid.Height);
    }

    [TestMethod]
    public void Snap_CoversTheBounds_AtEveryResolution()
    {
        var bounds = new RectangleF(13.37f, 4.91f, 61.02f, 27.77f);
        foreach (float dpi in s_dpis)
        {
            var grid = IslandGrid.Snap(bounds, dpi);

            // The cells contain the bounds (exact in float64: both sides are products of a float and a float).
            Assert.IsTrue((double)grid.Left * 72.0 <= (double)bounds.Left * dpi, $"Left at {dpi} dpi.");
            Assert.IsTrue((double)grid.Top * 72.0 <= (double)bounds.Top * dpi, $"Top at {dpi} dpi.");
            Assert.IsTrue((double)grid.Right * 72.0 >= (double)bounds.Right * dpi, $"Right at {dpi} dpi.");
            Assert.IsTrue((double)grid.Bottom * 72.0 >= (double)bounds.Bottom * dpi, $"Bottom at {dpi} dpi.");

            // And they are the smallest cells that do: one cell less on any side no longer does.
            Assert.IsTrue((double)(grid.Left + 1) * 72.0 > (double)bounds.Left * dpi, $"Left is the nearest line at {dpi} dpi.");
            Assert.IsTrue((double)(grid.Top + 1) * 72.0 > (double)bounds.Top * dpi, $"Top is the nearest line at {dpi} dpi.");
            Assert.IsTrue((double)(grid.Right - 1) * 72.0 < (double)bounds.Right * dpi, $"Right is the nearest line at {dpi} dpi.");
            Assert.IsTrue((double)(grid.Bottom - 1) * 72.0 < (double)bounds.Bottom * dpi, $"Bottom is the nearest line at {dpi} dpi.");
        }
    }

    // ------------------------------------------------------------------ the placement rectangle

    [TestMethod]
    public void Placement_IsTheGridAlignedBounds_AndSnapsBackToTheSameCells()
    {
        var bounds = new RectangleF(10.1f, 20.3f, 50.2f, 30.4f);
        foreach (float dpi in s_dpis)
        {
            var grid = IslandGrid.Snap(bounds, dpi);
            RectangleF placement = grid.Placement;

            Assert.AreEqual(grid, IslandGrid.Snap(placement, dpi), $"Snapping the placement again at {dpi} dpi.");
            Assert.IsTrue(placement.Left <= bounds.Left && placement.Top <= bounds.Top && placement.Right >= bounds.Right && placement.Bottom >= bounds.Bottom, $"The placement contains the bounds at {dpi} dpi.");
        }
    }

    [TestMethod]
    public void Placement_At300Dpi_IsWithinOneUlpOfTheGridLines()
    {
        var grid = IslandGrid.Snap(new RectangleF(10.1f, 20.3f, 50.2f, 30.4f), 300f);

        RectangleF placement = grid.Placement;

        // The lines are 42 × 72 ÷ 300 = 10.08 pt and 252 × 72 ÷ 300 = 60.48 pt; the float on the inner side is within one ulp of them.
        Assert.AreEqual(10.08, placement.Left, 2e-6);
        Assert.AreEqual(60.48, placement.Right, 4e-6);
        Assert.AreEqual(20.16, placement.Top, 2e-6);
        Assert.AreEqual(50.88, placement.Bottom, 4e-6);
        Assert.IsTrue((double)placement.Left * 300.0 >= 72.0 * 42, "The left edge is not left of its line.");
        Assert.IsTrue((double)placement.Right * 300.0 <= 72.0 * 252, "The right edge is not right of its line.");
    }

    [TestMethod]
    public void InnerEdge_IsTheFirstFloatOnTheInnerSideOfTheLine()
    {
        long[] lines = [0, 1, 2, 7, 150, 299, 300, 301, 1234, 54321, 1_000_003, 16_777_215, 16_777_216, -1, -300, -1234];
        foreach (float dpi in s_dpis)
        {
            foreach (long line in lines)
            {
                // e × dpi against 72 × line is exact in a double: 24 + 24 bits of product, and the line is an integer below 2^31.
                double target = 72.0 * line;
                float lower = IslandGrid.InnerEdge(line, dpi, isLowerEdge: true);
                Assert.IsTrue((double)lower * dpi >= target, $"Lower edge of line {line} at {dpi} dpi is not left of the line.");
                Assert.IsTrue((double)MathF.BitDecrement(lower) * dpi < target, $"The float before the lower edge of line {line} at {dpi} dpi is left of the line.");

                float upper = IslandGrid.InnerEdge(line, dpi, isLowerEdge: false);
                Assert.IsTrue((double)upper * dpi <= target, $"Upper edge of line {line} at {dpi} dpi is not right of the line.");
                Assert.IsTrue((double)MathF.BitIncrement(upper) * dpi > target, $"The float after the upper edge of line {line} at {dpi} dpi is right of the line.");
            }
        }
    }

    [TestMethod]
    public void Placement_AgreesWithTheGridThatThePlannerFinds()
    {
        // IslandBounds sizes the island before it is rendered with its own copy of the arithmetic (Graphics cannot reference this
        // project); the two must give the same cells and the same placement.
        foreach ((float x, float y, float w, float h) in new (float, float, float, float)[] { (61.37f, 40.91f, 40.2f, 30.6f), (0.01f, 0.02f, 3.3f, 7.77f), (100.5f, 200.25f, 13.13f, 5.5f) })
        {
            var builder = new DisplayListBuilder(new SizeF(300f, 300f));
            builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(x, y, w, h)));
            builder.FillPath(builder.AddPath(Rectangle(x, y, x + w, y + h)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
            builder.PopLayer();
            DisplayList page = builder.Build();

            foreach (float dpi in new[] { 72f, 150f, 300f })
            {
                var planned = IslandBounds.ForCommand(page, 0, includeBackdrop: false, dpi, 1L << 26);
                var grid = IslandGrid.Snap(planned.ConfinedBounds, planned.Dpi);

                Assert.AreEqual(planned.PixelX, grid.Left, $"({x}, {y}) at {dpi} dpi.");
                Assert.AreEqual(planned.PixelY, grid.Top);
                Assert.AreEqual(planned.PixelSize, new Size2I(grid.Width, grid.Height));
                Assert.AreEqual(planned.Bounds, grid.Placement);
            }
        }
    }

    // ------------------------------------------------------------------ the device transform

    [TestMethod]
    public void DeviceTransform_ScalesByDpiOver72AndPutsTheNearCellAtTheOrigin()
    {
        var grid = IslandGrid.Snap(new RectangleF(10.1f, 20.3f, 50.2f, 30.4f), 300f);

        Matrix3x2 transform = grid.DeviceTransform;

        Assert.AreEqual((float)(300.0 / 72.0), grid.Scale);
        Assert.AreEqual(grid.Scale, transform.M11);
        Assert.AreEqual(grid.Scale, transform.M22);
        Assert.AreEqual(0f, transform.M12);
        Assert.AreEqual(0f, transform.M21);
        Assert.AreEqual(-42f, transform.M31);
        Assert.AreEqual(-84f, transform.M32);

        // The placement edges land on 0 and on the far cell line, within a ten-thousandth of a pixel.
        var near = Vector2.Transform(new Vector2(grid.Placement.Left, grid.Placement.Top), transform);
        var far = Vector2.Transform(new Vector2(grid.Placement.Right, grid.Placement.Bottom), transform);
        Assert.AreEqual(0.0, near.X, 1e-4);
        Assert.AreEqual(0.0, near.Y, 1e-4);
        Assert.AreEqual(210.0, far.X, 1e-3);
        Assert.AreEqual(128.0, far.Y, 1e-3);
    }

    // ------------------------------------------------------------------ abutting islands

    [TestMethod]
    public void IslandsThatAbutOnAGridLine_TileTheGridWithoutGapOrOverlap()
    {
        // 36 pt is on the grid at 300 dpi (pixel 150) and at 150 dpi (pixel 75).
        foreach (float dpi in new[] { 150f, 300f })
        {
            var left = IslandGrid.Snap(new RectangleF(10.1f, 5.3f, 36f - 10.1f, 20f), dpi);
            var right = IslandGrid.Snap(new RectangleF(36f, 5.3f, 20.6f, 20f), dpi);

            Assert.AreEqual(left.Right, right.Left, $"No gap and no overlap between the columns at {dpi} dpi.");
            Assert.AreEqual(IslandGrid.Snap(new RectangleF(10.1f, 5.3f, 56.6f - 10.1f, 20f), dpi).Width, left.Width + right.Width, $"The columns of the two islands are those of the island of the union at {dpi} dpi.");
            Assert.IsTrue(left.Placement.Right <= right.Placement.Left, $"The placements do not overlap at {dpi} dpi.");
            Assert.AreEqual(left.Top, right.Top);
            Assert.AreEqual(left.Bottom, right.Bottom);
        }
    }

    [TestMethod]
    public void IslandsThatAbutBetweenTwoGridLines_ShareExactlyThatCell()
    {
        // 10.1 pt at 300 dpi is pixel 42.08: the left island ends at pixel 43 and the right one starts at pixel 42.
        var left = IslandGrid.Snap(new RectangleF(0f, 0f, 10.1f, 5f), 300f);
        var right = IslandGrid.Snap(new RectangleF(10.1f, 0f, 5f, 5f), 300f);

        Assert.AreEqual(43L, left.Right);
        Assert.AreEqual(42L, right.Left);
        Assert.AreEqual(1L, left.Right - right.Left, "One shared column: the cell that the shared edge cuts.");
    }

    // ------------------------------------------------------------------ invalid arguments

    [TestMethod]
    public void Snap_NotFiniteOrEmptyBounds_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(default, 300f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(new RectangleF(0f, 0f, float.NaN, 5f), 300f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(new RectangleF(0f, 0f, float.PositiveInfinity, 5f), 300f));
    }

    [TestMethod]
    public void Snap_ResolutionThatIsNotPositiveAndFinite_Throws()
    {
        var bounds = new RectangleF(0f, 0f, 5f, 5f);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(bounds, 0f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(bounds, -72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(bounds, float.NaN));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandGrid.Snap(bounds, float.PositiveInfinity));
    }

    [TestMethod]
    public void Snap_BoundsFurtherThan2To24PixelsFromTheOrigin_Throw()
    {
        // 1e9 pt at 72 dpi is 1e9 pixels; 2^24 pixels is the limit at which the offsets of the device transform stay exact floats.
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => IslandGrid.Snap(new RectangleF(1e9f, 0f, 5f, 5f), 72f));

        Assert.AreEqual("bounds", exception.ParamName);
        _ = IslandGrid.Snap(new RectangleF(16_777_000f, 0f, 5f, 5f), 72f);
    }

    // ------------------------------------------------------------------ rendered islands that meet

    [TestMethod]
    public void AdjacentIslandsOfASplitGradientRectangle_ReassembleByteIdenticallyIntoTheIslandOfTheUnion()
    {
        DisplayList page = GradientPage();
        var union = new RectangleF(20f, 10f, 40f, 30f);

        // The split is at 36 pt, a grid line at 300 and at 150 dpi; the placement of an island is where its columns lie.
        foreach (float dpi in new[] { 150f, 300f })
        {
            using var rig = new Rig();
            using RasterIsland whole = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, union, dpi));
            using RasterIsland left = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(20f, 10f, 16f, 30f), dpi));
            using RasterIsland right = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(36f, 10f, 24f, 30f), dpi));

            var wholeGrid = IslandGrid.Snap(whole.Placement, dpi);
            var leftGrid = IslandGrid.Snap(left.Placement, dpi);
            var rightGrid = IslandGrid.Snap(right.Placement, dpi);
            Assert.AreEqual(wholeGrid.Left, leftGrid.Left);
            Assert.AreEqual(leftGrid.Right, rightGrid.Left, "The two islands tile the columns.");
            Assert.AreEqual(wholeGrid.Right, rightGrid.Right);
            Assert.AreEqual(whole.PixelSize.Width, left.PixelSize.Width + right.PixelSize.Width);

            byte[] pasted = Paste(wholeGrid, (leftGrid, left), (rightGrid, right));
            CollectionAssert.AreEqual(Pixels(whole), pasted, $"The reassembled islands at {dpi} dpi.");
            Assert.IsTrue(Array.Exists(pasted, static b => b != 0), "The islands hold the gradient.");
        }
    }

    [TestMethod]
    public void IslandsThatShareACell_HoldTheSameBytesInIt()
    {
        DisplayList page = GradientPage();
        var union = new RectangleF(20f, 10f, 40f, 30f);
        const float Dpi = 300f;

        // The split at 36.3 pt is pixel 151.25: both islands have column 151.
        using var rig = new Rig();
        using RasterIsland whole = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, union, Dpi));
        using RasterIsland left = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(20f, 10f, 16.3f, 30f), Dpi));
        using RasterIsland right = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(36.3f, 10f, 23.7f, 30f), Dpi));

        var wholeGrid = IslandGrid.Snap(whole.Placement, Dpi);
        var leftGrid = IslandGrid.Snap(left.Placement, Dpi);
        var rightGrid = IslandGrid.Snap(right.Placement, Dpi);
        Assert.AreEqual(1L, leftGrid.Right - rightGrid.Left, "One shared column.");

        // Pasting in either order gives the island of the union, so the shared column is the same in both.
        byte[] first = Paste(wholeGrid, (leftGrid, left), (rightGrid, right));
        byte[] second = Paste(wholeGrid, (rightGrid, right), (leftGrid, left));
        CollectionAssert.AreEqual(Pixels(whole), first);
        CollectionAssert.AreEqual(Pixels(whole), second);
    }

    // ------------------------------------------------------------------ helpers

    private sealed class Rig : IDisposable
    {
        private readonly ResourceBudget _budget;

        internal Rig()
        {
            _budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Backend = new ManagedRasterBackend(new RasterBackendOptions { Budget = _budget });
        }

        internal ManagedRasterBackend Backend { get; }

        internal RasterIsland Render(IslandRequest request)
        {
            return ((IRasterIslandRenderer)Backend).Render(request, CancellationToken.None);
        }

        public void Dispose()
        {
            _budget.Dispose();
        }
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    // One rectangle, (20, 10)-(60, 40), with a diagonal three-stop gradient: the pixels of the halves differ from one another everywhere.
    private static DisplayList GradientPage()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 60f));
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)),
            new GradientStop(0.4f, new ColorF(0.2f, 0.8f, 0.1f, 1f)),
            new GradientStop(1f, new ColorF(0f, 0.1f, 1f, 0.8f)),
        ]);
        var paint = new LinearGradientPaint(new PointF(20f, 10f), new PointF(60f, 40f), stops);
        builder.FillPath(builder.AddPath(Rectangle(20f, 10f, 60f, 40f)), builder.AddPaint(paint));
        return builder.Build();
    }

    private static byte[] Pixels(RasterIsland island)
    {
        int width = island.PixelSize.Width;
        int height = island.PixelSize.Height;
        byte[] bytes = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, width * 4).CopyTo(bytes.AsSpan(y * width * 4));
        }

        return bytes;
    }

    // Places islands on the cells of a canvas and requires that cells that two islands share hold the same bytes.
    private static byte[] Paste(IslandGrid canvas, params (IslandGrid Grid, RasterIsland Island)[] islands)
    {
        int width = canvas.Width;
        byte[] bytes = new byte[width * canvas.Height * 4];
        var written = new HashSet<(int X, int Y)>();
        foreach ((IslandGrid grid, RasterIsland island) in islands)
        {
            for (int y = 0; y < grid.Height; y++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    int cx = (int)(grid.Left - canvas.Left) + x;
                    int cy = (int)(grid.Top - canvas.Top) + y;
                    ReadOnlySpan<byte> source = island.Image.Pixels.Slice((y * island.Image.Stride) + (4 * x), 4);
                    Span<byte> target = bytes.AsSpan(((cy * width) + cx) * 4, 4);
                    if (!written.Add((cx, cy)))
                    {
                        Assert.IsTrue(source.SequenceEqual(target), $"The shared cell ({cx}, {cy}) has different bytes in the two islands.");
                    }

                    source.CopyTo(target);
                }
            }
        }

        return bytes;
    }
}
