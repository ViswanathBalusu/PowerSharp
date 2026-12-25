// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Samples.RasterOutput;

namespace PowerSharp.Samples.Tests;

/// <summary>The checks of the raster output sample reject files that are not what was asked for (T25.19.02).</summary>
[TestClass]
public sealed class RasterOutputSampleTests
{
    // A little-endian TIFF with two pages, each with BitsPerSample 1 and the given compression.
    private static byte[] TwoPageTiff(byte compression)
    {
        static byte[] Page(byte compression, byte next)
        {
            return
            [
                2, 0,
                2, 1, 3, 0, 1, 0, 0, 0, 1, 0, 0, 0,
                3, 1, 3, 0, 1, 0, 0, 0, compression, 0, 0, 0,
                next, 0, 0, 0,
            ];
        }

        return [.. "II*\0"u8, 8, 0, 0, 0, .. Page(compression, 38), .. Page(compression, 0)];
    }

    [TestMethod]
    public void CountGroup4Pages_Group4File_CountsThePages()
    {
        Assert.AreEqual(2, FileChecks.CountGroup4Pages(TwoPageTiff(4)));
    }

    [TestMethod]
    public void TheChecks_PlantedBadFiles_AreRejected()
    {
        Assert.ThrowsExactly<InvalidDataException>(() => FileChecks.CountGroup4Pages(TwoPageTiff(5)));
        Assert.ThrowsExactly<InvalidDataException>(() => FileChecks.CountGroup4Pages("not a TIFF file"u8));
        Assert.ThrowsExactly<InvalidDataException>(() => FileChecks.CountGroup4Pages(TwoPageTiff(4).AsSpan(0, 20)));
        Assert.ThrowsExactly<InvalidDataException>(() => FileChecks.Png("GIF89a.."u8));
        Assert.ThrowsExactly<InvalidDataException>(() => FileChecks.Gif("BM"u8));
        byte[] eightBit = new byte[54];
        "BM"u8.CopyTo(eightBit);
        eightBit[28] = 8;
        Assert.ThrowsExactly<InvalidDataException>(() => FileChecks.OneBitBmp(eightBit));
    }
}
