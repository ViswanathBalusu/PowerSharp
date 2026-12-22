// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Imaging.Internal;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests;

/// <summary>
/// Tests of <see cref="RasterImage"/>, <see cref="PixelFormat"/>, <see cref="ImageMetadata"/> and the pixel buffer pool (T14.02.01,
/// FR-IMG-192, FR-IMG-195): sizes of the formats, stride alignment, row isolation, budget exhaustion and the return of buffers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-195")]
public sealed class RasterImageTests
{
    private const long MiB = 1024 * 1024;

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) CreateBudget(long memoryBudgetBytes = 64 * MiB)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = memoryBudgetBytes, MaxDuration = null };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None), sink);
    }

    // ---- Pixel formats ----

    [TestMethod]
    [Requirement("FR-IMG-192")]
    public void PixelFormat_EveryValueHasBitsAndBytesPerPixel()
    {
        var expectedBits = new Dictionary<PixelFormat, int>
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
        PixelFormat[] all = Enum.GetValues<PixelFormat>();

        Assert.HasCount(expectedBits.Count, all, "A PixelFormat value has no expected size in this test.");
        foreach (PixelFormat format in all)
        {
            Assert.AreEqual(expectedBits[format], format.GetBitsPerPixel(), format.ToString());
            Assert.AreEqual((expectedBits[format] + 7) / 8, format.GetBytesPerPixel(), format.ToString());
        }
    }

    [TestMethod]
    public void PixelFormat_UndefinedValue_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((PixelFormat)99).GetBitsPerPixel());
    }

    [TestMethod]
    public void RowBytes_SubByteFormatsRoundUpToWholeBytes()
    {
        Assert.AreEqual(2L, PixelFormat.Indexed1.GetRowBytes(9));
        Assert.AreEqual(1L, PixelFormat.Indexed1.GetRowBytes(8));
        Assert.AreEqual(3L, PixelFormat.Indexed2.GetRowBytes(10));
        Assert.AreEqual(2L, PixelFormat.Indexed4.GetRowBytes(3));
        Assert.AreEqual(0L, PixelFormat.Rgba32.GetRowBytes(0));
        Assert.AreEqual(3L * 100, PixelFormat.Rgb24.GetRowBytes(100));
    }

    [TestMethod]
    public void RowBytes_LargeWidthDoesNotOverflow()
    {
        Assert.AreEqual(8L * int.MaxValue, PixelFormat.Rgba64.GetRowBytes(int.MaxValue));
    }

    // ---- Stride ----

    [TestMethod]
    public void Stride_IsAMultipleOfTheAlignmentAndHoldsTheRow()
    {
        (ResourceBudget budget, _) = CreateBudget();
        foreach (PixelFormat format in Enum.GetValues<PixelFormat>())
        {
            foreach (int width in new[] { 1, 2, 3, 5, 7, 8, 9, 13, 64, 101 })
            {
                using var image = RasterImage.Create(width, 2, format, budget);

                Assert.AreEqual(0, image.Stride % PixelFormatExtensions.StrideAlignment, $"{format} {width}");
                Assert.IsGreaterThanOrEqualTo((int)format.GetRowBytes(width), image.Stride, $"{format} {width}");
                Assert.IsLessThan((int)format.GetRowBytes(width) + PixelFormatExtensions.StrideAlignment, image.Stride, $"{format} {width}");
                Assert.AreEqual((int)format.GetRowBytes(width), image.GetRowSpan(0).Length, $"{format} {width}");
            }
        }
    }

    [TestMethod]
    public void Stride_Rgb24OfWidthThree_PadsToTwelveBytes()
    {
        using var image = RasterImage.Create(3, 2, PixelFormat.Rgb24);

        Assert.AreEqual(12, image.Stride);
        Assert.AreEqual(9, image.GetRowSpan(1).Length);
        Assert.AreEqual(24, image.BufferLength);
    }

    // ---- Creation and rows ----

    [TestMethod]
    public void Create_ExposesGeometryFormatAndDefaults()
    {
        using var image = RasterImage.Create(10, 4, PixelFormat.Rgba32);

        Assert.AreEqual(10, image.Width);
        Assert.AreEqual(4, image.Height);
        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        Assert.AreEqual(40, image.Stride);
        Assert.AreEqual(96.0, image.DpiX);
        Assert.AreEqual(96.0, image.DpiY);
        Assert.IsTrue(image.Profile is null);
        Assert.AreSame(ImageMetadata.Empty, image.Metadata);
        Assert.IsFalse(image.IsDisposed);
    }

    [TestMethod]
    public void Create_RecycledBuffer_IsClearedIncludingPadding()
    {
        (ResourceBudget budget, _) = CreateBudget();
        using (var dirty = RasterImage.Create(5, 5, PixelFormat.Rgb24, budget))
        {
            for (int y = 0; y < dirty.Height; y++)
            {
                dirty.GetRowSpan(y).Fill(0xAB);
            }
        }

        using var clean = RasterImage.Create(5, 5, PixelFormat.Rgb24, budget);

        Assert.AreEqual(clean.Stride * clean.Height, clean.BufferLength);
        for (int y = 0; y < clean.Height; y++)
        {
            Assert.IsTrue(clean.GetRowSpan(y).IndexOfAnyExcept((byte)0) < 0, $"row {y}");
        }
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 0)]
    [DataRow(-1, 5)]
    [DataRow(5, -1)]
    public void Create_NonPositiveSize_Throws(int width, int height)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RasterImage.Create(width, height, PixelFormat.Gray8));
    }

    [TestMethod]
    public void Create_UndefinedFormatOrNullBudget_Throws()
    {
        (ResourceBudget budget, _) = CreateBudget();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RasterImage.Create(2, 2, (PixelFormat)99, budget));
        Assert.ThrowsExactly<ArgumentNullException>(() => RasterImage.Create(2, 2, PixelFormat.Gray8, null!));
    }

    [TestMethod]
    public void GetRowSpan_WritingOneRow_LeavesTheOthersAndThePaddingAlone()
    {
        using var image = RasterImage.Create(3, 4, PixelFormat.Rgb24);

        image.GetRowSpan(1).Fill(0xFF);
        image.GetRowSpan(2)[^1] = 7;

        Assert.IsTrue(image.GetRowSpan(0).IndexOfAnyExcept((byte)0) < 0);
        Assert.IsTrue(image.GetRowSpan(3).IndexOfAnyExcept((byte)0) < 0);
        Assert.IsTrue(image.GetRowSpan(1).IndexOfAnyExcept((byte)0xFF) < 0);
        Assert.AreEqual(7, image.GetRowSpan(2)[8]);
        Assert.AreEqual(0, image.GetRowSpan(2)[7]);
    }

    [TestMethod]
    public void GetRowSpan_RowsAreStrideApartAndDoNotOverlap()
    {
        using var image = RasterImage.Create(7, 3, PixelFormat.Gray16);

        ref byte row0 = ref image.GetRowSpan(0)[0];
        ref byte row1 = ref image.GetRowSpan(1)[0];
        ref byte row2 = ref image.GetRowSpan(2)[0];

        Assert.AreEqual(image.Stride, (int)Unsafe.ByteOffset(ref row0, ref row1));
        Assert.AreEqual(image.Stride, (int)Unsafe.ByteOffset(ref row1, ref row2));
        Assert.IsGreaterThanOrEqualTo(image.GetRowSpan(0).Length, image.Stride);
    }

    [TestMethod]
    public void GetRowSpan_OutsideTheImage_Throws()
    {
        using var image = RasterImage.Create(2, 3, PixelFormat.Gray8);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => image.GetRowSpan(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => image.GetRowSpan(3));
    }

    [TestMethod]
    public void GetRowSpan_AfterDispose_Throws()
    {
        var image = RasterImage.Create(2, 2, PixelFormat.Gray8);
        image.Dispose();

        Assert.IsTrue(image.IsDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(() => image.GetRowSpan(0));
        Assert.AreEqual(2, image.Width, "Geometry stays readable after Dispose.");
    }

    // ---- Budget and pool counters ----

    [TestMethod]
    public void Create_ChargesTheBudgetAndDisposeReleasesIt()
    {
        (ResourceBudget budget, _) = CreateBudget();

        var image = RasterImage.Create(100, 100, PixelFormat.Rgba32, budget);

        Assert.IsGreaterThanOrEqualTo(40_000L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);

        image.Dispose();

        Assert.AreEqual(0L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Dispose_ReturnsTheBufferOnceAndCountsIt()
    {
        (ResourceBudget budget, _) = CreateBudget();
        var pool = PixelBufferPool.For(budget);

        var first = RasterImage.Create(8, 8, PixelFormat.Rgba32, budget);
        var second = RasterImage.Create(4, 4, PixelFormat.Gray8, budget);

        Assert.AreEqual(2L, pool.RentedCount);
        Assert.AreEqual(0L, pool.ReturnedCount);
        Assert.AreEqual(2L, pool.OutstandingCount);
        Assert.AreEqual(256L + 16, pool.OutstandingBytes);

        first.Dispose();
        first.Dispose();

        Assert.AreEqual(1L, pool.ReturnedCount, "A second Dispose must not return the buffer again.");
        Assert.AreEqual(1L, pool.OutstandingCount);
        Assert.AreEqual(16L, pool.OutstandingBytes);

        second.Dispose();

        Assert.AreEqual(2L, pool.RentedCount);
        Assert.AreEqual(2L, pool.ReturnedCount);
        Assert.AreEqual(0L, pool.OutstandingCount);
        Assert.AreEqual(0L, pool.OutstandingBytes);
    }

    [TestMethod]
    public void For_SameBudget_ReturnsTheSamePool()
    {
        (ResourceBudget budget, _) = CreateBudget();
        (ResourceBudget other, _) = CreateBudget();

        Assert.AreSame(PixelBufferPool.For(budget), PixelBufferPool.For(budget));
        Assert.AreNotSame(PixelBufferPool.For(budget), PixelBufferPool.For(other));
    }

    [TestMethod]
    [Requirement("FR-IMG-195")]
    public void Create_BudgetExhausted_RaisesResourceLimitExceededAndReportsPs0511()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = CreateBudget(memoryBudgetBytes: 1 * MiB);
        using var held = RasterImage.Create(512, 512, PixelFormat.Gray8, budget); // 256 KiB (pool buckets may round up)
        var pool = PixelBufferPool.For(budget);
        long chargedBefore = budget.GetCharged(LimitIds.MemoryBudgetBytes);

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => RasterImage.Create(1024, 1024, PixelFormat.Rgba32, budget));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, error.LimitId);
        Assert.AreEqual(1 * MiB, error.ConfiguredValue);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0511"), "PS0511 must be reported before the throw.");
        Assert.AreEqual(chargedBefore, budget.GetCharged(LimitIds.MemoryBudgetBytes), "A failed Create must not stay charged.");
        Assert.AreEqual(1L, pool.OutstandingCount, "A failed Create must not count as rented.");
    }

    [TestMethod]
    public void Create_AfterBudgetExhaustion_SucceedsOnceAnImageWasDisposed()
    {
        (ResourceBudget budget, _) = CreateBudget(memoryBudgetBytes: 1 * MiB);
        var big = RasterImage.Create(800, 800, PixelFormat.Gray8, budget);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Create(800, 800, PixelFormat.Gray8, budget));

        big.Dispose();

        using var again = RasterImage.Create(800, 800, PixelFormat.Gray8, budget);
        Assert.AreEqual(800, again.Width);
    }

    [TestMethod]
    public void Create_TooLargeForOneArray_RaisesResourceLimitExceededWithoutRenting()
    {
        // 65,535 x 65,535 x 8 bytes is about 32 GiB: no array holds it, whatever the memory budget is.
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = long.MaxValue / 2, MaxDuration = null };
        var budget = new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None);

        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => RasterImage.Create(65_535, 65_535, PixelFormat.Rgba64, budget));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, error.LimitId);
        Assert.AreEqual((long)Array.MaxLength, error.ConfiguredValue);
        Assert.IsGreaterThan(error.ConfiguredValue, error.ObservedValue);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS0511"));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Create_HugeWidthAndHeight_DoesNotOverflowTheSizeComputation()
    {
        (ResourceBudget budget, _) = CreateBudget();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Create(int.MaxValue, int.MaxValue, PixelFormat.Rgba64, budget));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Create_WithoutBudget_RefusesAnImageBeyondTheServerMemoryLimit()
    {
        // About 3.6 GB of pixels is beyond the 2 GiB memory limit of the server preset and beyond one array, with no budget passed.
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RasterImage.Create(30_000, 30_000, PixelFormat.Rgba32));
    }

    // ---- Resolution, profile and metadata ----

    [TestMethod]
    public void SetDpi_SpecifiedValues_AreKept()
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Gray8);

        image.SetDpi(300, 150.5);

        Assert.AreEqual(300.0, image.DpiX);
        Assert.AreEqual(150.5, image.DpiY);
    }

    [TestMethod]
    [DataRow(0.0, 0.0, 96.0, 96.0)]
    [DataRow(0.5, 300.0, 300.0, 300.0)]
    [DataRow(300.0, 100_000.5, 300.0, 300.0)]
    [DataRow(double.NaN, double.PositiveInfinity, 96.0, 96.0)]
    [DataRow(1.0, 100_000.0, 1.0, 100_000.0)]
    public void SetDpi_UnspecifiedAxis_TakesTheOtherAxisOrNinetySix(double x, double y, double expectedX, double expectedY)
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Gray8);

        image.SetDpi(x, y);

        Assert.AreEqual(expectedX, image.DpiX);
        Assert.AreEqual(expectedY, image.DpiY);
    }

    [TestMethod]
    [Requirement("FR-IMG-194")]
    public void ProfileAndMetadata_AreCarriedWithoutBeingApplied()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Rgb24);
        byte[] profile = [1, 2, 3, 4];
        var metadata = new ImageMetadata
        {
            Orientation = ExifOrientation.Rotate90,
            IccProfile = profile,
            TextEntries = [new ImageTextEntry("Title", "Sunset", "en")],
            FrameDelays = [TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(80)],
            LoopCount = 3,
        };

        image.SetProfile(IccProfile.Srgb);
        image.SetMetadata(metadata);

        Assert.AreSame(IccProfile.Srgb, image.Profile);
        Assert.AreSame(metadata, image.Metadata);
        Assert.AreEqual(ExifOrientation.Rotate90, image.Metadata.Orientation);
        Assert.AreEqual("Title", image.Metadata.TextEntries[0].Keyword);
        Assert.AreEqual(TimeSpan.FromMilliseconds(80), image.Metadata.FrameDelays[1]);
        Assert.AreEqual(3, image.Metadata.LoopCount);
        Assert.AreEqual(2, image.Width, "Orientation is not applied to the pixels.");
    }

    [TestMethod]
    public void ImageMetadata_Empty_StatesNothing()
    {
        ImageMetadata empty = ImageMetadata.Empty;

        Assert.AreEqual(ExifOrientation.Unspecified, empty.Orientation);
        Assert.IsTrue(empty.IccProfile.IsEmpty);
        Assert.IsEmpty(empty.TextEntries);
        Assert.IsEmpty(empty.FrameDelays);
        Assert.AreEqual(0, empty.LoopCount);
    }

    [TestMethod]
    public void SetMetadata_Null_Throws()
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Gray8);

        Assert.ThrowsExactly<ArgumentNullException>(() => image.SetMetadata(null!));
    }
}
