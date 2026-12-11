// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Surfaces;

/// <summary>
/// The pooled premultiplied surfaces and the 16-bit intermediates (T25.08.04, FR-RAS-020, FR-RAS-021, FR-RAS-024): stride and
/// alignment, the 8-to-16-to-8-bit conversions, the budget, and the return of every buffer after success, failure and cancellation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-020")]
[Requirement("FR-RAS-021")]
[Requirement("FR-RAS-024")]
public sealed class SurfacePoolTests
{
    private const long MiB = 1024 * 1024;

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(long memoryBudgetBytes = 64 * MiB, CancellationToken cancellation = default)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = memoryBudgetBytes };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), cancellation), sink);
    }

    private static void AssertNothingOutstanding(ResourceBudget budget)
    {
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // ---- Stride and alignment ----

    // Row bytes are width x 4 (8-bit) and width x 8 (16-bit), rounded up to the next multiple of 64, written out by hand.
    [TestMethod]
    [DataRow(1, 64, 64)]
    [DataRow(15, 64, 128)]
    [DataRow(16, 64, 128)]
    [DataRow(17, 128, 192)]
    [DataRow(1000, 4032, 8000)]
    public void Rent_StridesAreMultiplesOf64Bytes(int width, int stride8, int stride16)
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        using Surface surface = pool.Rent(width, 3);
        using Surface16 surface16 = pool.Rent16(width, 3);

        Assert.AreEqual(stride8, surface.StrideBytes);
        Assert.AreEqual(0, surface.StrideBytes % 64);
        Assert.AreEqual(stride8 * 3, surface.Length);
        Assert.AreEqual(stride8 * 3, surface.Bytes.Length);
        Assert.AreEqual(width, surface.Width);
        Assert.AreEqual(3, surface.Height);

        Assert.AreEqual(stride16, surface16.StrideBytes);
        Assert.AreEqual(0, surface16.StrideBytes % 64);
        Assert.AreEqual(stride16 / 2, surface16.StrideSamples);
        Assert.AreEqual(stride16 / 2 * 3, surface16.Samples.Length);
    }

    [TestMethod]
    public void GetRow_StartsEachRowOneStrideApartAndCoversOnlyThePixels()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);
        using Surface surface = pool.Rent(15, 4);

        for (int y = 0; y < 4; y++)
        {
            Assert.AreEqual(60, surface.GetRow(y).Length);
            surface.GetRow(y).Fill((byte)(y + 1));
        }

        for (int y = 0; y < 4; y++)
        {
            Assert.AreEqual(y + 1, surface.Bytes[y * 64]);
            Assert.AreEqual(y + 1, surface.Bytes[(y * 64) + 59]);
            Assert.AreEqual(0, surface.Bytes[(y * 64) + 60], "The padding of a row is not written through GetRow.");
            Assert.AreEqual(0, surface.Bytes[(y * 64) + 63]);
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.GetRow(4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.GetRow(-1));
    }

    [TestMethod]
    public void RentedSurface_IsTransparentEvenWhenThePooledArrayWasDirty()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        for (int round = 0; round < 3; round++)
        {
            using Surface surface = pool.Rent(33, 5);
            using Surface16 surface16 = pool.Rent16(33, 5);
            Assert.IsTrue(surface.Bytes.IndexOfAnyExcept((byte)0) < 0);
            Assert.IsTrue(surface16.Samples.IndexOfAnyExcept((ushort)0) < 0);
            surface.Bytes.Fill(0xFF);
            surface16.Samples.Fill(0xFFFF);
        }
    }

    [TestMethod]
    public void Fill_SetsEveryPixelAndRefusesAColourAboveAlpha()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);
        using Surface surface = pool.Rent(3, 2);

        surface.Fill(10, 20, 30, 40);

        for (int y = 0; y < 2; y++)
        {
            byte[] expected = [10, 20, 30, 40, 10, 20, 30, 40, 10, 20, 30, 40];
            CollectionAssert.AreEqual(expected, surface.GetRow(y).ToArray());
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.Fill(41, 0, 0, 40));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.Fill(0, 0, 255, 254));

        surface.Clear();
        Assert.IsTrue(surface.Bytes.IndexOfAnyExcept((byte)0) < 0);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 0)]
    [DataRow(-1, 5)]
    [DataRow(5, int.MinValue)]
    public void Rent_RefusesAnEmptySurface(int width, int height)
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pool.Rent(width, height));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pool.Rent16(width, height));
        Assert.AreEqual(0, pool.RentedCount);
    }

    // ---- 8 to 16 to 8 bits ----

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 257)]
    [DataRow(2, 514)]
    [DataRow(128, 32896)]
    [DataRow(254, 65278)]
    [DataRow(255, 65535)]
    public void Widen_MultipliesBy257(int value, int expected)
    {
        Assert.AreEqual(expected, Surface16.Widen((byte)value));
    }

    [TestMethod]
    public void Narrow_RoundsHalfUpForEvery16BitValue()
    {
        // (w x 255 + 32,767) / 65,535 with integer division equals w x 255 / 65,535 rounded to nearest; a tie would need
        // w x 510 to be an odd multiple of 65,535, which is impossible, so Math.Round's tie rule does not matter.
        for (int w = 0; w <= 65535; w++)
        {
            byte expected = (byte)Math.Round(w * 255.0 / 65535.0);
            Assert.AreEqual(expected, Surface16.Narrow((ushort)w), $"w = {w}");
        }

        Assert.AreEqual(0, Surface16.Narrow(0));
        Assert.AreEqual(255, Surface16.Narrow(65535));
        Assert.AreEqual(1, Surface16.Narrow(129), "129 x 255 + 32,767 = 65,662 is the first value that reaches 1.");
        Assert.AreEqual(0, Surface16.Narrow(128));
    }

    [TestMethod]
    public void WidenThenNarrow_GivesBackAll256Values()
    {
        for (int v = 0; v <= 255; v++)
        {
            Assert.AreEqual(v, Surface16.Narrow(Surface16.Widen((byte)v)), $"v = {v}");
        }
    }

    [TestMethod]
    public void CopyFromAndCopyTo_RoundTripAllValuesAndKeepPixelsPremultiplied()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        // 256 x 1 pixel surface with all 256 values in every channel position; alpha 255 keeps any colour valid.
        using Surface source = pool.Rent(256, 1);
        Span<byte> row = source.GetRow(0);
        for (int x = 0; x < 256; x++)
        {
            row[x * 4] = (byte)x;
            row[(x * 4) + 1] = (byte)(255 - x);
            row[(x * 4) + 2] = (byte)((x * 7) & 0xFF);
            row[(x * 4) + 3] = 255;
        }

        using Surface16 wide = pool.Rent16(256, 1);
        wide.CopyFrom(source);
        Assert.AreEqual(257 * 3, wide.GetRow(0)[(3 * 4)]);
        Assert.AreEqual(65535, wide.GetRow(0)[3]);

        using Surface back = pool.Rent(256, 1);
        wide.CopyTo(back);

        CollectionAssert.AreEqual(source.GetRow(0).ToArray(), back.GetRow(0).ToArray());

        // A pixel with colour <= alpha stays so after widening and narrowing, whatever the values are.
        using Surface pixels = pool.Rent(256, 1);
        Span<byte> p = pixels.GetRow(0);
        for (int a = 0; a < 256; a++)
        {
            p[a * 4] = (byte)a;
            p[(a * 4) + 1] = (byte)(a / 2);
            p[(a * 4) + 2] = 0;
            p[(a * 4) + 3] = (byte)a;
        }

        wide.CopyFrom(pixels);
        wide.CopyTo(back);
        for (int a = 0; a < 256; a++)
        {
            Span<byte> q = back.GetRow(0).Slice(a * 4, 4);
            Assert.IsTrue(q[0] <= q[3] && q[1] <= q[3] && q[2] <= q[3], $"alpha {a}");
            Assert.AreEqual(a, q[3]);
        }
    }

    [TestMethod]
    public void CopyFromAndCopyTo_RefuseASurfaceOfAnotherSizeAndNull()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);
        using Surface surface = pool.Rent(4, 4);
        using Surface16 wide = pool.Rent16(4, 5);

        Assert.ThrowsExactly<ArgumentException>(() => wide.CopyFrom(surface));
        Assert.ThrowsExactly<ArgumentException>(() => wide.CopyTo(surface));
        Assert.ThrowsExactly<ArgumentNullException>(() => wide.CopyFrom(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => wide.CopyTo(null!));
    }

    // ---- Budget ----

    [TestMethod]
    public void Rent_ChargesTheBudgetAndDisposeReleasesIt()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        Surface surface = pool.Rent(100, 100);

        Assert.IsGreaterThanOrEqualTo(44_800L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
        Assert.AreEqual(1, pool.OutstandingCount);
        Assert.AreEqual(44_800L, pool.OutstandingBytes, "100 pixels x 4 bytes = 400 rounded up to 448 per row; 100 rows.");

        surface.Dispose();
        surface.Dispose();

        AssertNothingOutstanding(budget);
        Assert.AreEqual(0, pool.OutstandingCount);
        Assert.AreEqual(0L, pool.OutstandingBytes);
        Assert.AreEqual(1L, pool.RentedCount);
        Assert.AreEqual(1L, pool.ReturnedCount);
        Assert.IsTrue(surface.IsDisposed);
    }

    [TestMethod]
    public void Rent16_ChargesTwiceTheBytesOfThe8BitSurface()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        using Surface16 surface = pool.Rent16(100, 10);

        // 100 pixels x 8 bytes = 800 bytes, rounded up to 832 per row; 10 rows.
        Assert.AreEqual(8320L, pool.OutstandingBytes);
        Assert.IsGreaterThanOrEqualTo(8320L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Rent_BeyondTheMemoryBudget_ThrowsPS0511AndLeavesNothingRented()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(memoryBudgetBytes: MiB);
        using var pool = new SurfacePool(budget);

        ResourceLimitExceededException ex = Assert.ThrowsExactly<ResourceLimitExceededException>(() => pool.Rent(1000, 1000));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, ex.LimitId);
        Assert.AreEqual(MiB, ex.ConfiguredValue);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.ToString() == "PS0511"));
        Assert.AreEqual(0, pool.OutstandingCount);
        AssertNothingOutstanding(budget);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => pool.Rent16(1000, 1000));
        AssertNothingOutstanding(budget);
    }

    [TestMethod]
    public void Rent_OfASurfaceNoArrayCanHold_ThrowsWithoutOverflowWhateverTheBudget()
    {
        (ResourceBudget budget, _) = Create(memoryBudgetBytes: long.MaxValue);
        using var pool = new SurfacePool(budget);

        foreach ((int w, int h) in new[] { (int.MaxValue, int.MaxValue), (int.MaxValue, 1), (1, int.MaxValue), (40_000, 40_000) })
        {
            ResourceLimitExceededException ex = Assert.ThrowsExactly<ResourceLimitExceededException>(() => pool.Rent(w, h));
            Assert.AreEqual(LimitIds.MemoryBudgetBytes, ex.LimitId);
            Assert.IsGreaterThan(ex.ConfiguredValue, ex.ObservedValue, $"{w} x {h}");
            _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => pool.Rent16(w, h));
        }

        AssertNothingOutstanding(budget);
        Assert.AreEqual(0L, pool.RentedCount);
    }

    [TestMethod]
    public void ComputeLayout_SaturatesInsteadOfOverflowing()
    {
        (long stride, long length) = SurfacePool.ComputeLayout(int.MaxValue, int.MaxValue, 8);

        Assert.AreEqual(17_179_869_184L, stride, "int.MaxValue x 8 = 17,179,869,176 rounded up to a multiple of 64.");
        Assert.AreEqual(long.MaxValue, length);
        Assert.AreEqual((64L, 64L), SurfacePool.ComputeLayout(1, 1, 4));
    }

    // ---- Returning everything ----

    [TestMethod]
    public void Dispose_ReturnsEverySurfaceThatIsStillRented()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new SurfacePool(budget);
        Surface a = pool.Rent(64, 64);
        Surface16 b = pool.Rent16(64, 64);
        using Surface c = pool.Rent(8, 8);
        c.Dispose();

        pool.Dispose();
        pool.Dispose();

        AssertNothingOutstanding(budget);
        Assert.IsTrue(a.IsDisposed);
        Assert.IsTrue(b.IsDisposed);
        Assert.AreEqual(3L, pool.ReturnedCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = a.Bytes);
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = b.Samples);
        Assert.ThrowsExactly<ObjectDisposedException>(() => pool.Rent(1, 1));
        Assert.ThrowsExactly<ObjectDisposedException>(() => pool.Rent16(1, 1));
    }

    [TestMethod]
    public void RenderThatThrows_LeavesNoBufferOutstanding()
    {
        (ResourceBudget budget, _) = Create();

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            using var pool = new SurfacePool(budget);
            Surface page = pool.Rent(200, 100);
            Surface16 effect = pool.Rent16(200, 100);
            page.Fill(1, 2, 3, 4);
            effect.Clear();
            Assert.AreEqual(2, budget.Buffers.OutstandingCount);
            throw new InvalidOperationException("handler failed");
        });

        Assert.AreEqual("handler failed", ex.Message);
        AssertNothingOutstanding(budget);
    }

    [TestMethod]
    public void RenderThatIsCancelled_LeavesNoBufferOutstanding()
    {
        using var cts = new CancellationTokenSource();
        (ResourceBudget budget, _) = Create(cancellation: cts.Token);
        Surface? layer = null;

        _ = Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            using var pool = new SurfacePool(budget);
            Surface page = pool.Rent(300, 200);
            layer = pool.Rent(100, 100);
            page.Fill(0, 0, 0, 255);
            cts.Cancel();
            budget.Cancellation.ThrowIfCancellationRequested();
        });

        AssertNothingOutstanding(budget);
        Assert.IsTrue(layer!.IsDisposed);
    }

    [TestMethod]
    public void RenderThatSucceeds_CompleteReturnsZeroLeaks()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new SurfacePool(budget);
        using (Surface layer = pool.Rent(10, 10))
        {
            layer.Clear();
        }

        Surface16 temporary = pool.Rent16(10, 10);
        temporary.Dispose();

        Assert.AreEqual(0, pool.Complete());
        AssertNothingOutstanding(budget);
        Assert.AreEqual(2L, pool.RentedCount);
        Assert.AreEqual(2L, pool.ReturnedCount);
    }

#if !DEBUG
    // Debug builds assert in Complete, which would end the test host; the count is what a release build reports.
    [TestMethod]
    public void RenderThatLeaks_CompleteCountsAndReturnsTheLeakedSurfaces()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new SurfacePool(budget);
        Surface leaked = pool.Rent(10, 10);
        Surface16 leaked16 = pool.Rent16(10, 10);

        int count = pool.Complete();

        Assert.AreEqual(2, count);
        Assert.IsTrue(leaked.IsDisposed);
        Assert.IsTrue(leaked16.IsDisposed);
        AssertNothingOutstanding(budget);
    }
#endif

    [TestMethod]
    public void RentAndDispose_FromManyThreads_KeepTheCountsConsistent()
    {
        (ResourceBudget budget, _) = Create();
        using var pool = new SurfacePool(budget);

        _ = Parallel.For(0, 64, i =>
        {
            for (int n = 0; n < 10; n++)
            {
                using Surface s = pool.Rent(1 + ((i + n) % 40), 3);
                using Surface16 t = pool.Rent16(2 + ((i + n) % 17), 2);
                s.Fill(1, 1, 1, 1);
                t.Clear();
            }
        });

        Assert.AreEqual(0, pool.OutstandingCount);
        Assert.AreEqual(0L, pool.OutstandingBytes);
        Assert.AreEqual(1280L, pool.RentedCount);
        Assert.AreEqual(1280L, pool.ReturnedCount);
        AssertNothingOutstanding(budget);
    }

    [TestMethod]
    public void Constructor_RefusesNullBudget()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SurfacePool(null!));
    }
}
