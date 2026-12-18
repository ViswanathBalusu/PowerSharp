// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Common;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Common;

/// <summary>
/// The exact squared Euclidean distance transform (T25.03.06, FR-RAS-134, spec 25 section 6.5): the Felzenszwalb–Huttenlocher lower envelope
/// of parabolas, row pass then column pass. Every expected value comes from a brute-force minimum over all seeds, computed in the test with
/// plain integer arithmetic.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-134")]
public sealed class EuclideanDistanceTransformTests
{
    private const long Infinity = EuclideanDistanceTransform.Infinity;

    private static ResourceBudget NewBudget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    // The squared distance from every pixel to the nearest seed, by trying every seed.
    private static long[] BruteForce(bool[] seeds, int width, int height)
    {
        long[] result = new long[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                long best = Infinity;
                for (int sy = 0; sy < height; sy++)
                {
                    for (int sx = 0; sx < width; sx++)
                    {
                        if (seeds[(sy * width) + sx])
                        {
                            long dx = x - sx;
                            long dy = y - sy;
                            best = Math.Min(best, (dx * dx) + (dy * dy));
                        }
                    }
                }

                result[(y * width) + x] = best;
            }
        }

        return result;
    }

    private static long[] Transformed(bool[] seeds, int width, int height, ResourceBudget budget)
    {
        long[] grid = new long[width * height];
        for (int i = 0; i < grid.Length; i++)
        {
            grid[i] = seeds[i] ? 0 : Infinity;
        }

        EuclideanDistanceTransform.Transform(grid, width, height, budget);
        return grid;
    }

    [TestMethod]
    public void HundredSeededRandomMasks_GiveTheExactSquaredDistancesOfABruteForceSearch()
    {
        using ResourceBudget budget = NewBudget();
        var random = new Random(25_03_06);
        for (int mask = 0; mask < 100; mask++)
        {
            int width = random.Next(1, 65);
            int height = random.Next(1, 65);

            // Densities from a single percent to nine in ten, so that both sparse seeds (long envelopes) and dense ones are covered.
            double density = mask % 4 == 0 ? 0.01 : random.NextDouble() * 0.9;
            bool[] seeds = new bool[width * height];
            bool any = false;
            for (int i = 0; i < seeds.Length; i++)
            {
                seeds[i] = random.NextDouble() < density;
                any |= seeds[i];
            }

            if (!any)
            {
                seeds[random.Next(seeds.Length)] = true;
            }

            long[] expected = BruteForce(seeds, width, height);
            long[] actual = Transformed(seeds, width, height, budget);

            CollectionAssert.AreEqual(expected, actual, $"mask {mask}: {width} x {height}, density {density}");
        }
    }

    [TestMethod]
    public void ASingleSeedPixel_GivesTheSquaredDistanceToItEverywhere()
    {
        using ResourceBudget budget = NewBudget();
        const int Width = 64;
        const int Height = 40;
        bool[] seeds = new bool[Width * Height];
        seeds[(17 * Width) + 5] = true;

        long[] actual = Transformed(seeds, Width, Height, budget);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                long expected = ((long)(x - 5) * (x - 5)) + ((long)(y - 17) * (y - 17));
                Assert.AreEqual(expected, actual[(y * Width) + x], $"{x},{y}");
            }
        }

        Assert.AreEqual(0L, actual[(17 * Width) + 5]);
        Assert.AreEqual((58L * 58) + (22L * 22), actual[(39 * Width) + 63]);
    }

    [TestMethod]
    public void AnAllInsideMask_WithoutAnySeed_IsInfiniteEverywhere()
    {
        using ResourceBudget budget = NewBudget();
        bool[] seeds = new bool[23 * 31];

        long[] actual = Transformed(seeds, 23, 31, budget);

        foreach (long value in actual)
        {
            Assert.AreEqual(Infinity, value);
        }
    }

    [TestMethod]
    public void AnAllInsideMask_FramedByOutsidePixels_GivesTheDistanceToTheFrame()
    {
        // The shape gradient rasterizes its boundary with a border of one outside pixel: a full rectangle of inside pixels is then measured
        // against the frame only, min(x, y, w − 1 − x, h − 1 − y) squared.
        using ResourceBudget budget = NewBudget();
        const int Width = 30;
        const int Height = 21;
        bool[] seeds = new bool[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                seeds[(y * Width) + x] = x == 0 || y == 0 || x == Width - 1 || y == Height - 1;
            }
        }

        long[] actual = Transformed(seeds, Width, Height, budget);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                long d = Math.Min(Math.Min(x, y), Math.Min(Width - 1 - x, Height - 1 - y));
                Assert.AreEqual(d * d, actual[(y * Width) + x], $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void AnAllSeedMask_IsZeroEverywhere()
    {
        using ResourceBudget budget = NewBudget();
        bool[] seeds = new bool[9 * 4];
        Array.Fill(seeds, true);

        long[] actual = Transformed(seeds, 9, 4, budget);

        foreach (long value in actual)
        {
            Assert.AreEqual(0L, value);
        }
    }

    [TestMethod]
    public void TheOneDimensionalTransformOfWeightedSamples_IsTheLowerEnvelopeOfTheirParabolas()
    {
        var random = new Random(1234);
        for (int line = 0; line < 200; line++)
        {
            int n = random.Next(1, 80);
            long[] f = new long[n];
            for (int i = 0; i < n; i++)
            {
                f[i] = random.Next(4) == 0 ? Infinity : random.Next(0, 2000);
            }

            long[] d = new long[n];
            EuclideanDistanceTransform.Transform1D(f, d, new int[n], new double[n + 1]);

            for (int q = 0; q < n; q++)
            {
                long expected = Infinity;
                for (int p = 0; p < n; p++)
                {
                    if (f[p] != Infinity)
                    {
                        expected = Math.Min(expected, ((long)(q - p) * (q - p)) + f[p]);
                    }
                }

                Assert.AreEqual(expected, d[q], $"line {line}, sample {q}");
            }
        }
    }

    [TestMethod]
    public void TheWorkBuffersAreRentedFromTheBudgetAndReturned()
    {
        using ResourceBudget budget = NewBudget();
        bool[] seeds = new bool[50 * 50];
        seeds[0] = true;
        int before = budget.Buffers.OutstandingCount;
        int calls = 0;

        long[] grid = new long[50 * 50];
        for (int i = 0; i < grid.Length; i++)
        {
            grid[i] = seeds[i] ? 0 : Infinity;
        }

        EuclideanDistanceTransform.Transform(grid, 50, 50, budget, () => calls++);

        Assert.AreEqual(before, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, calls, "fewer than 64 rows and columns");
        Assert.AreEqual((49L * 49) + (49L * 49), grid[^1]);

        long[] tall = new long[2 * 130];
        tall[0] = 0;
        Array.Fill(tall, Infinity, 1, tall.Length - 1);
        EuclideanDistanceTransform.Transform(tall, 2, 130, budget, () => calls++);
        Assert.AreEqual(2, calls, "two checkpoints for 130 rows, none for 2 columns");
    }

    [TestMethod]
    public void EmptyGridsAndInvalidArguments()
    {
        using ResourceBudget budget = NewBudget();
        EuclideanDistanceTransform.Transform(Span<long>.Empty, 0, 5, budget);
        EuclideanDistanceTransform.Transform(Span<long>.Empty, 5, 0, budget);

        Assert.ThrowsExactly<ArgumentException>(() => EuclideanDistanceTransform.Transform(new long[5], 3, 2, budget));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EuclideanDistanceTransform.Transform(new long[5], -1, 2, budget));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EuclideanDistanceTransform.Transform(new long[5], EuclideanDistanceTransform.MaxSide + 1, 0, budget));
        Assert.ThrowsExactly<ArgumentNullException>(() => EuclideanDistanceTransform.Transform(new long[4], 2, 2, null!));
        Assert.ThrowsExactly<ArgumentException>(() => EuclideanDistanceTransform.Transform1D(new long[4], new long[4], new int[4], new double[4]));
    }
}
