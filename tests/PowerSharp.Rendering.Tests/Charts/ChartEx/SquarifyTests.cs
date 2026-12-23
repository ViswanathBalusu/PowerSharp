// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.ChartEx;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-120")]
[Requirement("TR-CHR-026")]
public sealed class SquarifyTests
{
    // The example of Bruls, Huizing and van Wijk (2000), figure 4: a column of two, a row of two, then one column after the other. The areas are the sizes.
    [TestMethod]
    public void Squarify_ExampleOfTheAuthors_HasTheirTiles()
    {
        var tiles = new RectD[7];
        ChartMath.Squarify([6, 6, 4, 3, 2, 2, 1], new RectD(0, 0, 6, 4), tiles);

        RectD[] expected =
        [
            new(0, 0, 3, 2), new(0, 2, 3, 2),
            new(3, 0, 12 / 7.0, 7 / 3.0), new(3 + (12 / 7.0), 0, 9 / 7.0, 7 / 3.0),
            new(3, 7 / 3.0, 1.2, 5 / 3.0), new(4.2, 7 / 3.0, 1.2, 5 / 3.0), new(5.4, 7 / 3.0, 0.6, 5 / 3.0),
        ];
        for (int i = 0; i < tiles.Length; i++)
        {
            Assert.AreEqual(expected[i].X, tiles[i].X, 1e-9);
            Assert.AreEqual(expected[i].Y, tiles[i].Y, 1e-9);
            Assert.AreEqual(expected[i].Width, tiles[i].Width, 1e-9);
            Assert.AreEqual(expected[i].Height, tiles[i].Height, 1e-9);
        }
    }

    [TestMethod]
    public void Squarify_RandomSizes_FillTheRectangleWithoutOverlap()
    {
        var random = new Random(17);
        for (int run = 0; run < 200; run++)
        {
            double[] sizes = [.. Enumerable.Range(0, random.Next(1, 60)).Select(_ => Math.Pow(random.NextDouble(), 4) * 1000).OrderDescending()];
            var bounds = new RectD(random.Next(-50, 50), random.Next(-50, 50), 1 + (random.NextDouble() * 500), 1 + (random.NextDouble() * 500));
            var tiles = new RectD[sizes.Length];
            var again = new RectD[sizes.Length];
            ChartMath.Squarify(sizes, bounds, tiles);
            ChartMath.Squarify(sizes, bounds, again);

            CollectionAssert.AreEqual(tiles, again);
            double area = bounds.Width * bounds.Height;
            for (int i = 0; i < tiles.Length; i++)
            {
                RectD tile = tiles[i];
                Assert.AreEqual(area * sizes[i] / sizes.Sum(), tile.Width * tile.Height, area * 1e-9);
                Assert.IsTrue(tile.X >= bounds.X && tile.Y >= bounds.Y && tile.X + tile.Width <= bounds.X + bounds.Width + 1e-9 && tile.Y + tile.Height <= bounds.Y + bounds.Height + 1e-9);
                for (int j = 0; j < i; j++)
                {
                    double width = Math.Min(tile.X + tile.Width, tiles[j].X + tiles[j].Width) - Math.Max(tile.X, tiles[j].X);
                    double height = Math.Min(tile.Y + tile.Height, tiles[j].Y + tiles[j].Height) - Math.Max(tile.Y, tiles[j].Y);
                    Assert.IsTrue(width <= 1e-9 || height <= 1e-9, $"{i} and {j} overlap.");
                }
            }
        }
    }

    [TestMethod]
    public void Squarify_SizesWithoutArea_HaveEmptyTiles()
    {
        var tiles = new RectD[4];
        ChartMath.Squarify([3, double.NaN, 0, -1], new RectD(1, 2, 10, 20), tiles);

        Assert.AreEqual(new RectD(1, 2, 10, 20), tiles[0]);
        Assert.IsTrue(tiles.Skip(1).All(static tile => tile.Width * tile.Height == 0));
    }

    [TestMethod]
    public void Squarify_HugeSizes_StayFinite()
    {
        var tiles = new RectD[2];
        ChartMath.Squarify([double.MaxValue, double.MaxValue], new RectD(0, 0, 10, 4), tiles);

        Assert.AreEqual(new RectD(0, 0, 5, 4), tiles[0]);
        Assert.AreEqual(new RectD(5, 0, 5, 4), tiles[1]);
    }

    [TestMethod]
    public void Squarify_ResultIsTooShort_Throws()
    {
        _ = Assert.Throws<ArgumentException>(static () => ChartMath.Squarify([1, 2], new RectD(0, 0, 1, 1), new RectD[1]));
    }
}
