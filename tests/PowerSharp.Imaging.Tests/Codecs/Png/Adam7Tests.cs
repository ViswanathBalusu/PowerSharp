// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the Adam7 layout and of the subsampling of passes for reduced decodes (T14.02.05, FR-IMG-215, W3C PNG Third Edition section
/// 8.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-215")]
public sealed class Adam7Tests
{
    // The pass of each pixel of the 8 x 8 pattern of section 8.2, written out as the specification shows it.
    private static readonly int[,] s_pattern =
    {
        { 1, 6, 4, 6, 2, 6, 4, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
        { 5, 6, 5, 6, 5, 6, 5, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
        { 3, 6, 4, 6, 3, 6, 4, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
        { 5, 6, 5, 6, 5, 6, 5, 6 },
        { 7, 7, 7, 7, 7, 7, 7, 7 },
    };

    private static PngHeader Header(int width, int height, bool interlaced)
    {
        return new PngHeader(width, height, 8, PngColorType.Grayscale, interlaced);
    }

    [TestMethod]
    public void Passes_CoverEveryPixelExactlyOnce_InThePatternOfSection82()
    {
        for (int width = 1; width <= 19; width++)
        {
            for (int height = 1; height <= 19; height++)
            {
                int[,] hits = new int[height, width];
                for (int pass = 0; pass < Adam7.PassCount; pass++)
                {
                    PngPass geometry = Adam7.GetPass(Header(width, height, interlaced: true), pass);
                    for (int row = 0; row < geometry.Height; row++)
                    {
                        for (int column = 0; column < geometry.Width; column++)
                        {
                            int x = geometry.StartX + (column * geometry.StepX);
                            int y = geometry.StartY + (row * geometry.StepY);
                            Assert.AreEqual(s_pattern[y % 8, x % 8], pass + 1, $"({x}, {y}) of {width} x {height}");
                            hits[y, x]++;
                        }
                    }
                }

                foreach (int count in hits)
                {
                    Assert.AreEqual(1, count, $"{width} x {height}");
                }
            }
        }
    }

    [TestMethod]
    public void SmallImages_HaveEmptyPasses()
    {
        PngHeader single = Header(1, 1, interlaced: true);

        Assert.IsFalse(Adam7.GetPass(single, 0).IsEmpty);
        for (int pass = 1; pass < Adam7.PassCount; pass++)
        {
            Assert.IsTrue(Adam7.GetPass(single, pass).IsEmpty, $"Pass {pass + 1}");
        }
    }

    [TestMethod]
    public void PlainImage_HasOnePassThatIsTheImage()
    {
        PngPass pass = Adam7.GetPass(Header(5, 3, interlaced: false), 0);

        Assert.AreEqual(new PngPass(0, 0, 1, 1, 5, 3), pass);
        Assert.IsTrue(PassSampling.Create(0, 1, 5, 0).IsIdentity);
    }

    [TestMethod]
    public void Sampling_KeepsEveryPixelWhoseCoordinatesAreMultiplesOfThePowerOfTwo_ExactlyOnce()
    {
        for (int shift = 0; shift <= 4; shift++)
        {
            int factor = 1 << shift;
            for (int width = 1; width <= 21; width += 2)
            {
                for (int height = 1; height <= 21; height += 3)
                {
                    int[,] hits = new int[(height + factor - 1) / factor, (width + factor - 1) / factor];
                    for (int pass = 0; pass < Adam7.PassCount; pass++)
                    {
                        PngPass geometry = Adam7.GetPass(Header(width, height, interlaced: true), pass);
                        var columns = PassSampling.Create(geometry.StartX, geometry.StepX, geometry.Width, shift);
                        var rows = PassSampling.Create(geometry.StartY, geometry.StepY, geometry.Height, shift);
                        for (int row = 0; row < geometry.Height; row++)
                        {
                            for (int column = 0; column < geometry.Width; column++)
                            {
                                int x = geometry.StartX + (column * geometry.StepX);
                                int y = geometry.StartY + (row * geometry.StepY);
                                bool lands = columns.TryMap(column, out int targetX) & rows.TryMap(row, out int targetY);
                                Assert.AreEqual(x % factor == 0 && y % factor == 0, lands, $"({x}, {y}) of {width} x {height}, shift {shift}");
                                if (lands)
                                {
                                    Assert.AreEqual(x / factor, targetX);
                                    Assert.AreEqual(y / factor, targetY);
                                    hits[targetY, targetX]++;
                                }
                            }
                        }
                    }

                    foreach (int count in hits)
                    {
                        Assert.AreEqual(1, count, $"{width} x {height}, shift {shift}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Sampling_LargeShiftKeepsOnlyPixelZero()
    {
        var sampling = PassSampling.Create(0, 1, int.MaxValue, 40);

        Assert.AreEqual(1, sampling.Count);
        Assert.IsTrue(sampling.TryMap(0, out int target));
        Assert.AreEqual(0, target);
        Assert.IsFalse(sampling.TryMap(1, out _));
        Assert.AreEqual(0, PassSampling.Create(4, 8, 1000, 40).Count);
    }
}
