// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// Tests of <see cref="ImageGeometry"/> (T14.12.02, FR-IMG-583, TR-IMG-004): the eight Exif orientations against upright goldens,
/// the right-angle rotations and flips, and crops, for every pixel format. The stored images are derived from the definition of the
/// Exif <c>Orientation</c> tag (where the 0th row and the 0th column of the stored image lie visually), never from the mapping of the
/// code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-583")]
public sealed class OrientationTests
{
    private static readonly Dictionary<PixelFormat, int> s_bits = new()
    {
        [PixelFormat.Gray8] = 8,
        [PixelFormat.Gray16] = 16,
        [PixelFormat.GrayAlpha16] = 16,
        [PixelFormat.Rgb24] = 24,
        [PixelFormat.Rgb48] = 48,
        [PixelFormat.Rgba32] = 32,
        [PixelFormat.Rgba64] = 64,
        [PixelFormat.Rgba32Premultiplied] = 32,
        [PixelFormat.Bgra32Premultiplied] = 32,
        [PixelFormat.Cmyk32] = 32,
        [PixelFormat.Indexed1] = 1,
        [PixelFormat.Indexed2] = 2,
        [PixelFormat.Indexed4] = 4,
        [PixelFormat.Indexed8] = 8,
    };

    private static readonly ExifOrientation[] s_orientations =
    [
        ExifOrientation.Normal,
        ExifOrientation.FlipHorizontal,
        ExifOrientation.Rotate180,
        ExifOrientation.FlipVertical,
        ExifOrientation.Transpose,
        ExifOrientation.Rotate90,
        ExifOrientation.Transverse,
        ExifOrientation.Rotate270,
    ];

    private static readonly (int Width, int Height)[] s_sizes = [(1, 1), (1, 5), (5, 1), (3, 2), (7, 5), (13, 9), (4, 4), (33, 2)];

    // ---- Helpers that do not use the code under test ----

    private static ulong[,] RandomGrid(int width, int height, int bits, int seed)
    {
        var random = new Random(seed);
        ulong mask = bits >= 64 ? ulong.MaxValue : (1UL << bits) - 1;
        ulong[,] grid = new ulong[height, width];
        byte[] bytes = new byte[8];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                random.NextBytes(bytes);
                grid[y, x] = BitConverter.ToUInt64(bytes) & mask;
            }
        }

        return grid;
    }

    private static RasterImage Make(PixelFormat format, ulong[,] grid)
    {
        int height = grid.GetLength(0);
        int width = grid.GetLength(1);
        int bits = s_bits[format];
        var image = RasterImage.Create(width, height, format);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                ulong value = grid[y, x];
                if (bits < 8)
                {
                    int bit = x * bits;
                    row[bit / 8] |= (byte)(value << (8 - bits - (bit % 8)));
                }
                else
                {
                    for (int b = 0; b < bits / 8; b++)
                    {
                        row[(x * (bits / 8)) + b] = (byte)(value >> (8 * b));
                    }
                }
            }
        }

        return image;
    }

    private static ulong[,] Read(RasterImage image)
    {
        int bits = s_bits[image.PixelFormat];
        ulong[,] grid = new ulong[image.Height, image.Width];
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                ulong value = 0;
                if (bits < 8)
                {
                    int bit = x * bits;
                    value = (ulong)((row[bit / 8] >> (8 - bits - (bit % 8))) & ((1 << bits) - 1));
                }
                else
                {
                    for (int b = 0; b < bits / 8; b++)
                    {
                        value |= (ulong)row[(x * (bits / 8)) + b] << (8 * b);
                    }
                }

                grid[y, x] = value;
            }
        }

        return grid;
    }

    /// <summary>The stored grid [row, column] of an image whose upright grid is <paramref name="upright"/> [y, x], by the Exif definition.</summary>
    private static ulong[,] StoredFromUpright(ExifOrientation orientation, ulong[,] upright)
    {
        int h = upright.GetLength(0);
        int w = upright.GetLength(1);
        bool transposed = orientation >= ExifOrientation.Transpose;
        int rows = transposed ? w : h;
        int columns = transposed ? h : w;
        ulong[,] stored = new ulong[rows, columns];
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                stored[r, c] = orientation switch
                {
                    ExifOrientation.Normal => upright[r, c],
                    ExifOrientation.FlipHorizontal => upright[r, w - 1 - c],
                    ExifOrientation.Rotate180 => upright[h - 1 - r, w - 1 - c],
                    ExifOrientation.FlipVertical => upright[h - 1 - r, c],

                    // 5: the 0th row is the visual left side and the 0th column the visual top.
                    ExifOrientation.Transpose => upright[c, r],

                    // 6: the 0th row is the visual right side and the 0th column the visual top.
                    ExifOrientation.Rotate90 => upright[c, w - 1 - r],

                    // 7: the 0th row is the visual right side and the 0th column the visual bottom.
                    ExifOrientation.Transverse => upright[h - 1 - c, w - 1 - r],

                    // 8: the 0th row is the visual left side and the 0th column the visual bottom.
                    _ => upright[h - 1 - c, r],
                };
            }
        }

        return stored;
    }

    private static void AssertGrid(ulong[,] expected, RasterImage actual, string message)
    {
        Assert.AreEqual(expected.GetLength(1), actual.Width, message + " (width)");
        Assert.AreEqual(expected.GetLength(0), actual.Height, message + " (height)");
        ulong[,] pixels = Read(actual);
        for (int y = 0; y < actual.Height; y++)
        {
            for (int x = 0; x < actual.Width; x++)
            {
                if (expected[y, x] != pixels[y, x])
                {
                    Assert.Fail($"{message}: pixel ({x}, {y}) is {pixels[y, x]:X}, expected {expected[y, x]:X}.");
                }
            }
        }
    }

    private static void AssertPaddingIsZero(RasterImage image)
    {
        int rowBytes = (int)image.PixelFormat.GetRowBytes(image.Width);
        ReadOnlySpan<byte> buffer = image.GetBufferSpan();
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> padding = buffer.Slice((y * image.Stride) + rowBytes, image.Stride - rowBytes);
            Assert.IsTrue(padding.IndexOfAnyExcept((byte)0) < 0, $"The padding of row {y} of a {image.PixelFormat} image is not zero.");
        }
    }

    private static ulong[,] Letters(params string[] rows)
    {
        ulong[,] grid = new ulong[rows.Length, rows[0].Length];
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                grid[y, x] = rows[y][x];
            }
        }

        return grid;
    }

    // ---- Orient ----

    [TestMethod]
    [Requirement("TR-IMG-004")]
    public void Orient_LetterImage_EveryStoredOrientationBecomesUpright()
    {
        // Upright: ABC / DEF. The stored grids are written out by hand from the description of each Exif value.
        ulong[,] upright = Letters("ABC", "DEF");
        (ExifOrientation Orientation, string[] Stored)[] fixtures =
        [
            (ExifOrientation.Normal, ["ABC", "DEF"]),
            (ExifOrientation.FlipHorizontal, ["CBA", "FED"]),
            (ExifOrientation.Rotate180, ["FED", "CBA"]),
            (ExifOrientation.FlipVertical, ["DEF", "ABC"]),
            (ExifOrientation.Transpose, ["AD", "BE", "CF"]),
            (ExifOrientation.Rotate90, ["CF", "BE", "AD"]),
            (ExifOrientation.Transverse, ["FC", "EB", "DA"]),
            (ExifOrientation.Rotate270, ["DA", "EB", "FC"]),
        ];

        foreach ((ExifOrientation orientation, string[] stored) in fixtures)
        {
            using RasterImage source = Make(PixelFormat.Gray8, Letters(stored));
            using RasterImage result = ImageGeometry.Orient(source, orientation);
            AssertGrid(upright, result, orientation.ToString());
        }
    }

    [TestMethod]
    [Requirement("TR-IMG-004")]
    public void Orient_EveryOrientationFormatAndSize_ReturnsTheUprightImageAndLeavesTheSourceAlone()
    {
        int seed = 1;
        foreach (PixelFormat format in s_bits.Keys)
        {
            foreach ((int width, int height) in s_sizes)
            {
                ulong[,] upright = RandomGrid(width, height, s_bits[format], seed++);
                foreach (ExifOrientation orientation in s_orientations)
                {
                    ulong[,] stored = StoredFromUpright(orientation, upright);
                    using RasterImage source = Make(format, stored);
                    using RasterImage result = ImageGeometry.Orient(source, orientation);

                    string message = $"{format} {width}x{height} {orientation}";
                    AssertGrid(upright, result, message);
                    AssertGrid(stored, source, message + " (source)");
                    Assert.AreEqual(format, result.PixelFormat, message);
                    AssertPaddingIsZero(result);
                }
            }
        }
    }

    [TestMethod]
    public void Orient_UnspecifiedAndNormal_CopyTheImageIntoANewBuffer()
    {
        ulong[,] grid = RandomGrid(7, 5, 32, 99);
        using RasterImage source = Make(PixelFormat.Rgba32, grid);

        using RasterImage unspecified = ImageGeometry.Orient(source, ExifOrientation.Unspecified);
        using RasterImage normal = ImageGeometry.Orient(source, ExifOrientation.Normal);

        AssertGrid(grid, unspecified, "Unspecified");
        AssertGrid(grid, normal, "Normal");
        Assert.AreNotSame(source, unspecified);
        Assert.AreNotSame(source, normal);
        unspecified.GetRowSpan(0)[0] ^= 0xFF;
        Assert.AreEqual(grid[0, 0], Read(source)[0, 0], "Writing the copy changed the source.");
    }

    [TestMethod]
    public void Orient_FourQuarterTurnsAndTwoFlips_AreIdentities()
    {
        ulong[,] grid = RandomGrid(9, 4, 24, 5);
        using RasterImage source = Make(PixelFormat.Rgb24, grid);

        using RasterImage a = ImageGeometry.Rotate90(source);
        using RasterImage b = ImageGeometry.Rotate90(a);
        using RasterImage c = ImageGeometry.Rotate90(b);
        using RasterImage d = ImageGeometry.Rotate90(c);
        AssertGrid(grid, d, "four quarter turns");

        using RasterImage f1 = ImageGeometry.FlipHorizontal(source);
        using RasterImage f2 = ImageGeometry.FlipHorizontal(f1);
        AssertGrid(grid, f2, "two horizontal flips");

        using RasterImage v1 = ImageGeometry.FlipVertical(source);
        using RasterImage v2 = ImageGeometry.FlipVertical(v1);
        AssertGrid(grid, v2, "two vertical flips");
    }

    [TestMethod]
    public void RotationsAndFlips_OfTheLetterImage_GiveTheHandWrittenResults()
    {
        using RasterImage source = Make(PixelFormat.Gray8, Letters("ABC", "DEF"));

        using RasterImage r90 = ImageGeometry.Rotate90(source);
        using RasterImage r180 = ImageGeometry.Rotate180(source);
        using RasterImage r270 = ImageGeometry.Rotate270(source);
        using RasterImage flipH = ImageGeometry.FlipHorizontal(source);
        using RasterImage flipV = ImageGeometry.FlipVertical(source);

        // A clockwise quarter turn reads the first column from the bottom up as the new top row.
        AssertGrid(Letters("DA", "EB", "FC"), r90, "Rotate90");
        AssertGrid(Letters("FED", "CBA"), r180, "Rotate180");
        AssertGrid(Letters("CF", "BE", "AD"), r270, "Rotate270");
        AssertGrid(Letters("CBA", "FED"), flipH, "FlipHorizontal");
        AssertGrid(Letters("DEF", "ABC"), flipV, "FlipVertical");
    }

    [TestMethod]
    public void Orient_QuarterTurnAndTranspose_SwapTheResolutionAndKeepTheProfile()
    {
        using var source = RasterImage.Create(3, 2, PixelFormat.Gray8);
        byte[] profile = [1, 2, 3, 4];
        source.SetDpi(300, 150);
        source.SetProfile(profile);

        foreach (ExifOrientation orientation in s_orientations)
        {
            bool swaps = orientation >= ExifOrientation.Transpose;
            using RasterImage result = ImageGeometry.Orient(source, orientation);
            Assert.AreEqual(swaps ? 150.0 : 300.0, result.DpiX, orientation.ToString());
            Assert.AreEqual(swaps ? 300.0 : 150.0, result.DpiY, orientation.ToString());
            CollectionAssert.AreEqual(profile, result.Profile.ToArray(), orientation.ToString());
        }
    }

    [TestMethod]
    public void Orient_StatedOrientation_BecomesNormalAndOtherMetadataIsKept()
    {
        var metadata = new ImageMetadata
        {
            Orientation = ExifOrientation.Rotate90,
            IccProfile = new byte[] { 9, 8 },
            TextEntries = [new ImageTextEntry("Title", "T", "en")],
            FrameDelays = [TimeSpan.FromMilliseconds(40)],
            LoopCount = 3,
        };
        using var source = RasterImage.Create(3, 2, PixelFormat.Gray8);
        source.SetMetadata(metadata);

        using RasterImage oriented = ImageGeometry.Orient(source, ExifOrientation.Rotate90);
        using RasterImage rotated = ImageGeometry.Rotate180(source);
        using RasterImage copied = ImageGeometry.Orient(source, ExifOrientation.Normal);

        foreach (RasterImage result in new[] { oriented, rotated })
        {
            Assert.AreEqual(ExifOrientation.Normal, result.Metadata.Orientation);
            Assert.AreEqual(3, result.Metadata.LoopCount);
            Assert.AreEqual("T", result.Metadata.TextEntries[0].Text);
            Assert.AreEqual(TimeSpan.FromMilliseconds(40), result.Metadata.FrameDelays[0]);
            CollectionAssert.AreEqual(new byte[] { 9, 8 }, result.Metadata.IccProfile.ToArray());
        }

        Assert.AreEqual(ExifOrientation.Rotate90, source.Metadata.Orientation, "The source metadata changed.");
        Assert.AreSame(metadata, copied.Metadata, "A copy keeps the metadata as it is.");
    }

    [TestMethod]
    public void Orient_SourceWithoutOrientation_KeepsItUnspecified()
    {
        using var source = RasterImage.Create(2, 2, PixelFormat.Gray8);
        using RasterImage result = ImageGeometry.Orient(source, ExifOrientation.Rotate270);
        Assert.AreEqual(ExifOrientation.Unspecified, result.Metadata.Orientation);
    }

    [TestMethod]
    public void Orient_AllocatesOnlyTheResult()
    {
        const int Side = 1000;
        using var source = RasterImage.Create(Side, Side, PixelFormat.Rgba32);
        ImageGeometry.Orient(source, ExifOrientation.Rotate90).Dispose(); // warm up the code and the buffer pool bookkeeping

        long before = GC.GetAllocatedBytesForCurrentThread();
        using RasterImage result = ImageGeometry.Orient(source, ExifOrientation.Rotate90);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        long pixelBytes = (long)Side * Side * 4;
        Assert.IsLessThan(pixelBytes + (pixelBytes / 2), allocated, $"{allocated} bytes were allocated for a {pixelBytes} byte result.");
    }

    [TestMethod]
    public void Orient_InvalidArguments_Throw()
    {
        using var source = RasterImage.Create(2, 2, PixelFormat.Gray8);
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageGeometry.Orient(null!, ExifOrientation.Normal));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageGeometry.Orient(source, (ExifOrientation)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageGeometry.Orient(source, (ExifOrientation)(-1)));

        var disposed = RasterImage.Create(2, 2, PixelFormat.Gray8);
        disposed.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => ImageGeometry.Orient(disposed, ExifOrientation.Rotate90));
        Assert.ThrowsExactly<ObjectDisposedException>(() => ImageGeometry.Rotate180(disposed));
    }

    // ---- Crop ----

    [TestMethod]
    public void Crop_EveryFormatAndRectangleShape_CopiesTheRegionBitForBit()
    {
        int seed = 1000;
        foreach (PixelFormat format in s_bits.Keys)
        {
            ulong[,] grid = RandomGrid(19, 11, s_bits[format], seed++);
            using RasterImage source = Make(format, grid);
            PixelRect[] rects =
            [
                new(0, 0, 19, 11),
                new(0, 0, 1, 1),
                new(18, 10, 1, 1),
                new(1, 2, 7, 5),
                new(3, 0, 16, 11),
                new(8, 3, 8, 8),
                new(5, 1, 3, 9),
                new(7, 4, 12, 2),
                new(2, 9, 17, 2),
                new(0, 5, 9, 1),
            ];

            foreach (PixelRect rect in rects)
            {
                ulong[,] expected = new ulong[rect.Height, rect.Width];
                for (int y = 0; y < rect.Height; y++)
                {
                    for (int x = 0; x < rect.Width; x++)
                    {
                        expected[y, x] = grid[rect.Y + y, rect.X + x];
                    }
                }

                using RasterImage result = ImageGeometry.Crop(source, rect);
                string message = $"{format} {rect}";
                AssertGrid(expected, result, message);
                Assert.AreEqual(format, result.PixelFormat, message);
                AssertPaddingIsZero(result);
            }

            AssertGrid(grid, source, format + " source");
        }
    }

    [TestMethod]
    public void Crop_CarriesResolutionProfileAndMetadata_AndKeepsTheOrientation()
    {
        var metadata = new ImageMetadata { Orientation = ExifOrientation.Rotate90, LoopCount = 2 };
        using var source = RasterImage.Create(8, 6, PixelFormat.Rgb24);
        source.SetDpi(200, 100);
        source.SetProfile(new byte[] { 7 });
        source.SetMetadata(metadata);

        using RasterImage result = ImageGeometry.Crop(source, new PixelRect(2, 1, 3, 4));

        Assert.AreEqual(200.0, result.DpiX);
        Assert.AreEqual(100.0, result.DpiY);
        CollectionAssert.AreEqual(new byte[] { 7 }, result.Profile.ToArray());
        Assert.AreSame(metadata, result.Metadata);
        Assert.AreEqual(ExifOrientation.Rotate90, result.Metadata.Orientation);
    }

    [TestMethod]
    public void Crop_RectangleOutsideTheImageOrEmpty_Throws()
    {
        using var source = RasterImage.Create(10, 6, PixelFormat.Gray8);
        PixelRect[] invalid =
        [
            new(-1, 0, 2, 2),
            new(0, -1, 2, 2),
            new(0, 0, 0, 2),
            new(0, 0, 2, 0),
            new(0, 0, -3, 2),
            new(0, 0, 2, -3),
            new(0, 0, 11, 6),
            new(0, 0, 10, 7),
            new(9, 0, 2, 2),
            new(0, 5, 2, 2),
            new(10, 0, 1, 1),
            new(int.MaxValue, 0, int.MaxValue, 1),
            new(0, int.MaxValue, 1, int.MaxValue),
        ];

        foreach (PixelRect rect in invalid)
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageGeometry.Crop(source, rect), rect.ToString());
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => ImageGeometry.Crop(null!, new PixelRect(0, 0, 1, 1)));
        var disposed = RasterImage.Create(2, 2, PixelFormat.Gray8);
        disposed.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => ImageGeometry.Crop(disposed, new PixelRect(0, 0, 1, 1)));
    }

    [TestMethod]
    public void Crop_AllocatesOnlyTheResult()
    {
        using var source = RasterImage.Create(2000, 1000, PixelFormat.Rgba32);
        var rect = new PixelRect(100, 100, 1000, 800);
        ImageGeometry.Crop(source, rect).Dispose();

        long before = GC.GetAllocatedBytesForCurrentThread();
        using RasterImage result = ImageGeometry.Crop(source, rect);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        long pixelBytes = 1000L * 800 * 4;
        Assert.IsLessThan(pixelBytes + (pixelBytes / 2), allocated, $"{allocated} bytes were allocated for a {pixelBytes} byte result.");
    }
}
