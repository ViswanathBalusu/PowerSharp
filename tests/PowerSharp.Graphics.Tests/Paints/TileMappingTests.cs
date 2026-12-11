// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Paints;

// Expected values are written out from the definition in the remarks of TileMapping: the alignment tables are literal numbers, the
// parity of an index is taken with a remainder of its absolute value (the mapping uses a bit test), and the position within a
// mirrored tile is the tile size minus the position within an unmirrored one.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-033")]
[Requirement("FR-DLS-036")]
public sealed class TileMappingTests
{
    private const double Tolerance = 1e-9;

    private static readonly ImageTileMode[] s_repeatingModes = [ImageTileMode.Tile, ImageTileMode.FlipX, ImageTileMode.FlipY, ImageTileMode.FlipXY];

    // ---- Alignment ----

    [TestMethod]
    public void Alignment_PlacesTheTileAtTheMatchingPointOfTheFillBox()
    {
        // Box (10, 20) 100 x 60 and a tile of 30 x 20: the free room is 70 x 40, so the origin moves by 0, 35 or 70 and by 0, 20 or 40.
        var box = new RectangleF(10f, 20f, 100f, 60f);
        var natural = new SizeF(30f, 20f);
        (ImageAlignment Alignment, double X, double Y)[] expected =
        [
            (ImageAlignment.TopLeft, 10.0, 20.0),
            (ImageAlignment.Top, 45.0, 20.0),
            (ImageAlignment.TopRight, 80.0, 20.0),
            (ImageAlignment.Left, 10.0, 40.0),
            (ImageAlignment.Center, 45.0, 40.0),
            (ImageAlignment.Right, 80.0, 40.0),
            (ImageAlignment.BottomLeft, 10.0, 60.0),
            (ImageAlignment.Bottom, 45.0, 60.0),
            (ImageAlignment.BottomRight, 80.0, 60.0),
        ];

        foreach ((ImageAlignment alignment, double x, double y) in expected)
        {
            var mapping = new TileMapping(ImageTileMode.None, alignment, box, natural, 1f, 1f);

            Assert.AreEqual(x, mapping.OriginX, Tolerance, alignment.ToString());
            Assert.AreEqual(y, mapping.OriginY, Tolerance, alignment.ToString());
            Assert.AreEqual(30.0, mapping.TileWidth, Tolerance);
            Assert.AreEqual(20.0, mapping.TileHeight, Tolerance);

            // The tile covers its own rectangle and nothing beside it.
            TileSample inside = mapping.Map(x + 4.0, y + 6.0);
            Assert.IsTrue(inside.IsCovered, alignment.ToString());
            Assert.AreEqual(4.0, inside.X, Tolerance, alignment.ToString());
            Assert.AreEqual(6.0, inside.Y, Tolerance, alignment.ToString());
            Assert.IsFalse(mapping.Map(x - 0.5, y + 6.0).IsCovered, alignment.ToString());
            Assert.IsFalse(mapping.Map(x + 4.0, y - 0.5).IsCovered, alignment.ToString());
            Assert.IsFalse(mapping.Map(x + 30.5, y + 6.0).IsCovered, alignment.ToString());
            Assert.IsFalse(mapping.Map(x + 4.0, y + 20.5).IsCovered, alignment.ToString());
        }
    }

    [TestMethod]
    public void Alignment_FixesThePhaseOfARepeatingGrid()
    {
        var box = new RectangleF(0f, 0f, 100f, 100f);
        var natural = new SizeF(30f, 30f);

        // Top left: tiles start at 0, 30, 60, 90. Center: the origin is 35, so tiles start at 5, 35, 65, 95 (and -25).
        // Moving the origin by the alignment shifts the grid but keeps the tile size.
        var topLeft = new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, box, natural, 1f, 1f);
        var center = new TileMapping(ImageTileMode.Tile, ImageAlignment.Center, box, natural, 1f, 1f);
        var bottomRight = new TileMapping(ImageTileMode.Tile, ImageAlignment.BottomRight, box, natural, 1f, 1f);

        AssertSample(topLeft.Map(5.0, 5.0), 0, 0, 5.0, 5.0);
        AssertSample(topLeft.Map(95.0, 95.0), 3, 3, 5.0, 5.0);
        AssertSample(center.Map(5.0, 5.0), -1, -1, 0.0, 0.0);
        AssertSample(center.Map(50.0, 50.0), 0, 0, 15.0, 15.0);
        AssertSample(center.Map(99.0, 99.0), 2, 2, 4.0, 4.0);

        // Bottom right: the origin is 70, so tiles start at 70, 40, 10, -20 (and 100).
        AssertSample(bottomRight.Map(0.0, 0.0), -3, -3, 20.0, 20.0);
        AssertSample(bottomRight.Map(99.0, 99.0), 0, 0, 29.0, 29.0);
        AssertSample(bottomRight.Map(100.0, 100.0), 1, 1, 0.0, 0.0);
    }

    [TestMethod]
    public void Alignment_CentersATileThatIsLargerThanTheBox()
    {
        // 100 wide box, 150 wide tile: the origin is 25 to the left of the box.
        var mapping = new TileMapping(ImageTileMode.None, ImageAlignment.Center, new RectangleF(0f, 0f, 100f, 100f), new SizeF(150f, 50f), 1f, 1f);

        Assert.AreEqual(-25.0, mapping.OriginX, Tolerance);
        Assert.AreEqual(25.0, mapping.OriginY, Tolerance);
        AssertSample(mapping.Map(50.0, 50.0), 0, 0, 75.0, 25.0);
        Assert.IsTrue(mapping.Map(-24.0, 26.0).IsCovered);
        Assert.IsFalse(mapping.Map(-26.0, 26.0).IsCovered);
    }

    [TestMethod]
    public void Alignment_OfAnEmptyBoxUsesItsPositionAndTheTileHangsOverIt()
    {
        var mapping = new TileMapping(ImageTileMode.None, ImageAlignment.BottomRight, new RectangleF(50f, 40f, 0f, 0f), new SizeF(10f, 8f), 1f, 1f);

        Assert.AreEqual(40.0, mapping.OriginX, Tolerance);
        Assert.AreEqual(32.0, mapping.OriginY, Tolerance);
    }

    // ---- Scale ----

    [TestMethod]
    public void Scale_MultipliesTheNaturalSizePerAxis()
    {
        var mapping = new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 100f, 100f), new SizeF(30f, 20f), 2f, 0.5f);

        Assert.AreEqual(60.0, mapping.TileWidth, Tolerance);
        Assert.AreEqual(10.0, mapping.TileHeight, Tolerance);
        AssertSample(mapping.Map(70.0, 25.0), 1, 2, 10.0, 5.0);
    }

    [TestMethod]
    public void Scale_MovesTheAlignedOriginBecauseTheTileChangesSize()
    {
        // Natural 40 x 40 at scale 0.5 is 20 x 20; centered in a 100 x 100 box the origin is 40.
        var mapping = new TileMapping(ImageTileMode.None, ImageAlignment.Center, new RectangleF(0f, 0f, 100f, 100f), new SizeF(40f, 40f), 0.5f, 0.5f);

        Assert.AreEqual(40.0, mapping.OriginX, Tolerance);
        Assert.AreEqual(40.0, mapping.OriginY, Tolerance);
    }

    // ---- Flips at tile indexes -1, 0, 1, 2 ----

    [TestMethod]
    public void FlipModes_MirrorOddIndexesPerAxis_AtIndexesMinusOneToTwo()
    {
        // Tile 10 x 10 from the origin; the probe is 2.5 from the left and 7.5 from the top of every tile.
        var box = new RectangleF(0f, 0f, 10f, 10f);
        var natural = new SizeF(10f, 10f);
        foreach (ImageTileMode mode in s_repeatingModes)
        {
            var mapping = new TileMapping(mode, ImageAlignment.TopLeft, box, natural, 1f, 1f);
            for (int column = -1; column <= 2; column++)
            {
                for (int row = -1; row <= 2; row++)
                {
                    bool mirrorX = (mode is ImageTileMode.FlipX or ImageTileMode.FlipXY) && Math.Abs(column) % 2 == 1;
                    bool mirrorY = (mode is ImageTileMode.FlipY or ImageTileMode.FlipXY) && Math.Abs(row) % 2 == 1;
                    TileSample sample = mapping.Map((column * 10.0) + 2.5, (row * 10.0) + 7.5);

                    string label = $"{mode}, column {column}, row {row}";
                    Assert.IsTrue(sample.IsCovered, label);
                    Assert.AreEqual(column, sample.IndexX, label);
                    Assert.AreEqual(row, sample.IndexY, label);
                    Assert.AreEqual(mirrorX ? 7.5 : 2.5, sample.X, Tolerance, label);
                    Assert.AreEqual(mirrorY ? 2.5 : 7.5, sample.Y, Tolerance, label);
                }
            }
        }
    }

    [TestMethod]
    public void FlipX_NamesTheMirroredTilesExplicitly()
    {
        var mapping = new TileMapping(ImageTileMode.FlipX, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

        AssertSample(mapping.Map(-7.5, 1.0), -1, 0, 7.5, 1.0);
        AssertSample(mapping.Map(2.5, 1.0), 0, 0, 2.5, 1.0);
        AssertSample(mapping.Map(12.5, 1.0), 1, 0, 7.5, 1.0);
        AssertSample(mapping.Map(22.5, 1.0), 2, 0, 2.5, 1.0);

        // A row of the same column is not flipped by FlipX.
        AssertSample(mapping.Map(12.5, 11.0), 1, 1, 7.5, 1.0);
    }

    [TestMethod]
    public void FlipXY_MirrorsEachAxisByItsOwnIndex()
    {
        var mapping = new TileMapping(ImageTileMode.FlipXY, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

        AssertSample(mapping.Map(12.5, 3.0), 1, 0, 7.5, 3.0);
        AssertSample(mapping.Map(2.5, 13.0), 0, 1, 2.5, 7.0);
        AssertSample(mapping.Map(12.5, 13.0), 1, 1, 7.5, 7.0);
        AssertSample(mapping.Map(-7.5, -3.0), -1, -1, 7.5, 3.0);
    }

    [TestMethod]
    public void TileMode_DoesNotMirror()
    {
        var mapping = new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

        AssertSample(mapping.Map(12.5, 13.0), 1, 1, 2.5, 3.0);
        AssertSample(mapping.Map(-7.5, -3.0), -1, -1, 2.5, 7.0);
    }

    [TestMethod]
    public void FlipModes_MeetContinuouslyAtTheSeam()
    {
        var mapping = new TileMapping(ImageTileMode.FlipXY, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

        // Just left and right of the seam at x = 10, the content position is the same distance from the shared edge.
        TileSample left = mapping.Map(10.0 - 1e-6, 4.0);
        TileSample right = mapping.Map(10.0 + 1e-6, 4.0);

        Assert.AreEqual(10.0, left.X, 1e-5);
        Assert.AreEqual(10.0, right.X, 1e-5);
        Assert.AreEqual(0L, left.IndexX);
        Assert.AreEqual(1L, right.IndexX);
    }

    [TestMethod]
    public void TileEdges_BelongToTheTileThatTheyStart()
    {
        var mapping = new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

        AssertSample(mapping.Map(0.0, 0.0), 0, 0, 0.0, 0.0);
        AssertSample(mapping.Map(10.0, 10.0), 1, 1, 0.0, 0.0);
        AssertSample(mapping.Map(-10.0, -10.0), -1, -1, 0.0, 0.0);
    }

    // ---- Mode none ----

    [TestMethod]
    public void ModeNone_CoversOnlyTheHalfOpenTile()
    {
        var mapping = new TileMapping(ImageTileMode.None, ImageAlignment.TopLeft, new RectangleF(5f, 5f, 40f, 40f), new SizeF(10f, 20f), 1f, 1f);

        AssertSample(mapping.Map(5.0, 5.0), 0, 0, 0.0, 0.0);
        AssertSample(mapping.Map(14.5, 24.5), 0, 0, 9.5, 19.5);

        // Outside: the cell is named, the position is not meaningful, and nothing repeats.
        TileSample right = mapping.Map(15.0, 10.0);
        Assert.IsFalse(right.IsCovered);
        Assert.AreEqual(1L, right.IndexX);
        Assert.AreEqual(0L, right.IndexY);
        Assert.IsFalse(mapping.Map(25.0, 10.0).IsCovered);
        Assert.IsFalse(mapping.Map(4.999, 10.0).IsCovered);
        Assert.IsFalse(mapping.Map(10.0, 4.999).IsCovered);
        Assert.IsFalse(mapping.Map(10.0, 25.0).IsCovered);
        Assert.IsFalse(mapping.Map(-1000.0, -1000.0).IsCovered);
        Assert.IsFalse(mapping.Map(1e9, 10.0).IsCovered);
        Assert.AreEqual(-1L, mapping.Map(-3.0, 10.0).IndexX);
    }

    [TestMethod]
    public void ModeNone_NeverMirrors()
    {
        var mapping = new TileMapping(ImageTileMode.None, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

        AssertSample(mapping.Map(2.5, 7.5), 0, 0, 2.5, 7.5);
        Assert.AreEqual(TileAddressing.Clamp, mapping.XAddressing);
        Assert.AreEqual(TileAddressing.Clamp, mapping.YAddressing);
    }

    // ---- Points that have no tile ----

    [TestMethod]
    public void Map_NaNInfiniteAndUnrepresentablePoints_AreNotCovered()
    {
        foreach (ImageTileMode mode in s_repeatingModes)
        {
            var mapping = new TileMapping(mode, ImageAlignment.TopLeft, new RectangleF(0f, 0f, 10f, 10f), new SizeF(10f, 10f), 1f, 1f);

            Assert.IsFalse(mapping.Map(double.NaN, 0.0).IsCovered, mode.ToString());
            Assert.IsFalse(mapping.Map(0.0, double.NaN).IsCovered, mode.ToString());
            Assert.IsFalse(mapping.Map(double.PositiveInfinity, 0.0).IsCovered, mode.ToString());
            Assert.IsFalse(mapping.Map(0.0, double.NegativeInfinity).IsCovered, mode.ToString());
            Assert.IsFalse(mapping.Map(1e300, 0.0).IsCovered, mode.ToString());
            Assert.IsFalse(mapping.Map(0.0, -1e17).IsCovered, mode.ToString());
            Assert.IsTrue(mapping.Map(1e12, -1e12).IsCovered, mode.ToString());
        }
    }

    [TestMethod]
    public void DefaultValue_CoversNothing()
    {
        TileMapping mapping = default;

        Assert.IsFalse(mapping.Map(0.0, 0.0).IsCovered);
        Assert.IsFalse(mapping.TryLocate(0.0, 0.0, out _, out _));
    }

    [TestMethod]
    public void TryLocate_AgreesWithMapAndGivesTheLatticePosition()
    {
        foreach (ImageTileMode mode in new[] { ImageTileMode.None, ImageTileMode.Tile, ImageTileMode.FlipXY })
        {
            var mapping = new TileMapping(mode, ImageAlignment.Center, new RectangleF(0f, 0f, 100f, 80f), new SizeF(30f, 20f), 1f, 1f);
            for (int i = -10; i <= 130; i += 3)
            {
                for (int j = -10; j <= 100; j += 4)
                {
                    bool located = mapping.TryLocate(i, j, out double latticeX, out double latticeY);

                    TileSample sample = mapping.Map(i, j);
                    Assert.AreEqual(sample.IsCovered, located, $"{mode} at ({i}, {j})");
                    if (located)
                    {
                        Assert.AreEqual((i - mapping.OriginX) / 30.0, latticeX, Tolerance);
                        Assert.AreEqual((j - mapping.OriginY) / 20.0, latticeY, Tolerance);
                        Assert.AreEqual(sample.IndexX, (long)Math.Floor(latticeX));
                        Assert.AreEqual(sample.IndexY, (long)Math.Floor(latticeY));
                    }
                }
            }
        }
    }

    // ---- Addressing of the neighbours ----

    [TestMethod]
    public void Addressing_FollowsTheModeAndAxis()
    {
        var box = new RectangleF(0f, 0f, 10f, 10f);
        var natural = new SizeF(10f, 10f);
        (ImageTileMode Mode, TileAddressing X, TileAddressing Y)[] expected =
        [
            (ImageTileMode.None, TileAddressing.Clamp, TileAddressing.Clamp),
            (ImageTileMode.Tile, TileAddressing.Wrap, TileAddressing.Wrap),
            (ImageTileMode.FlipX, TileAddressing.Mirror, TileAddressing.Wrap),
            (ImageTileMode.FlipY, TileAddressing.Wrap, TileAddressing.Mirror),
            (ImageTileMode.FlipXY, TileAddressing.Mirror, TileAddressing.Mirror),
        ];

        foreach ((ImageTileMode mode, TileAddressing x, TileAddressing y) in expected)
        {
            var mapping = new TileMapping(mode, ImageAlignment.TopLeft, box, natural, 1f, 1f);

            Assert.AreEqual(x, mapping.XAddressing, mode.ToString());
            Assert.AreEqual(y, mapping.YAddressing, mode.ToString());
        }
    }

    // ---- Patterns ----

    [TestMethod]
    public void ForPattern_RepeatsTheTileRectangleFromItsOriginWithoutMirroring()
    {
        var mapping = TileMapping.ForPattern(new RectangleF(5f, -3f, 8f, 4f));

        Assert.AreEqual(ImageTileMode.Tile, mapping.Mode);
        AssertSample(mapping.Map(5.0, -3.0), 0, 0, 0.0, 0.0);
        AssertSample(mapping.Map(13.0, 1.0), 1, 1, 0.0, 0.0);
        AssertSample(mapping.Map(21.5, 5.25), 2, 2, 0.5, 0.25);
        AssertSample(mapping.Map(4.0, -4.0), -1, -1, 7.0, 3.0);
        AssertSample(mapping.Map(-2.5, 0.0), -1, 0, 0.5, 3.0);
    }

    // ---- Validation ----

    [TestMethod]
    public void Constructor_RejectsInvalidArguments()
    {
        var box = new RectangleF(0f, 0f, 10f, 10f);
        var natural = new SizeF(10f, 10f);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping((ImageTileMode)9, ImageAlignment.TopLeft, box, natural, 1f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, (ImageAlignment)(-1), box, natural, 1f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, new RectangleF(float.NaN, 0f, 10f, 10f), natural, 1f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, new RectangleF(0f, 0f, -1f, 10f), natural, 1f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, box, new SizeF(0f, 10f), 1f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, box, new SizeF(10f, float.PositiveInfinity), 1f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, box, natural, 0f, 1f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileMapping(ImageTileMode.Tile, ImageAlignment.TopLeft, box, natural, 1f, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TileMapping.ForPattern(new RectangleF(0f, 0f, 0f, 4f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TileMapping.ForPattern(new RectangleF(float.NaN, 0f, 4f, 4f)));
    }

    // ---- Helpers ----

    private static void AssertSample(TileSample sample, long indexX, long indexY, double x, double y)
    {
        Assert.IsTrue(sample.IsCovered, sample.ToString());
        Assert.AreEqual(indexX, sample.IndexX, sample.ToString());
        Assert.AreEqual(indexY, sample.IndexY, sample.ToString());
        Assert.AreEqual(x, sample.X, Tolerance, sample.ToString());
        Assert.AreEqual(y, sample.Y, Tolerance, sample.ToString());
    }
}
