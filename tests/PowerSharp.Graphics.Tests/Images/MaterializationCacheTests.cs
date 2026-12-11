// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

/// <summary>
/// Tests of <see cref="MaterializationCache"/>, <see cref="IImageMaterializer"/> and <see cref="FakeImageMaterializer"/> (T03.06.03,
/// FR-DLS-053): the bucket computation, hits, least-recently-used eviction under a small budget, one decode for concurrent requests of a key,
/// cancellation, failure and the return of the pooled buffers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-053")]
public sealed class MaterializationCacheTests
{
    // A 16 x 16 RGBA8 image is 1,024 bytes, a size that the array pool hands out exactly, so budgets in these tests are exact.
    private const long Small = 1024;
    private static readonly Size2I s_small = new(16, 16);
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(8);

    private static ResourceBudget CreateBudget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    private static ImageResource Image(int id, Size2I? pixelSize = null, RectangleF? crop = null, ImageEffectChain? effects = null)
    {
        return ImageResource.CreateRaster(
            BlobId.Compute(BitConverter.GetBytes(id)), ImageFormat.Png, pixelSize ?? new Size2I(1000, 1000), crop: crop, effects: effects);
    }

    private static void AssertPixels(MaterializedImage image, ImageResource source)
    {
        (byte red, byte green, byte blue, byte alpha) = FakeImageMaterializer.PixelOf(source);
        ReadOnlySpan<byte> pixels = image.Pixels;
        for (int y = 0; y < image.Size.Height; y++)
        {
            ReadOnlySpan<byte> row = pixels.Slice(y * image.Stride, image.Size.Width * 4);
            for (int x = 0; x < image.Size.Width; x++)
            {
                if (row[x * 4] != red || row[(x * 4) + 1] != green || row[(x * 4) + 2] != blue || row[(x * 4) + 3] != alpha)
                {
                    Assert.Fail($"The pixel ({x}, {y}) does not have the color of the source.");
                }
            }
        }
    }

    // ---- Bucket computation ----

    [TestMethod]
    [DataRow(1, 1, 1000, 1000, 1, 1)]
    [DataRow(3, 5, 1000, 1000, 4, 8)]
    [DataRow(16, 16, 1000, 1000, 16, 16)]
    [DataRow(17, 16, 1000, 1000, 32, 16)]
    [DataRow(300, 200, 1000, 1000, 512, 256)]
    [DataRow(512, 257, 1000, 1000, 512, 512)]
    [DataRow(600, 600, 1000, 1000, 1000, 1000)]
    [DataRow(5000, 5000, 1000, 1000, 1000, 1000)]
    [DataRow(300, 200, 640, 480, 512, 256)]
    [DataRow(640, 480, 640, 480, 640, 480)]
    [DataRow(513, 100, 640, 480, 640, 128)]
    [DataRow(2000, 1, 640, 480, 640, 1)]
    public void GetBucket_RoundsEachAxisUpToAPowerOfTwo_CappedAtTheIntrinsicSize(int width, int height, int sourceWidth, int sourceHeight, int bucketWidth, int bucketHeight)
    {
        ImageResource image = Image(1, new Size2I(sourceWidth, sourceHeight));

        Size2I bucket = MaterializationCache.GetBucket(image, new Size2I(width, height));

        Assert.AreEqual(new Size2I(bucketWidth, bucketHeight), bucket);
    }

    [TestMethod]
    public void GetBucket_VectorImageWithoutPixelSize_IsNotCapped()
    {
        var vector = ImageResource.CreateVector(BlobId.Compute("v"u8), ImageFormat.Svg, new SubListId(0), new SizeF(100f, 50f));

        Assert.AreEqual(new Size2I(512, 256), MaterializationCache.GetBucket(vector, new Size2I(300, 200)));
        Assert.AreEqual(new Size2I(int.MaxValue, 1 << 30), MaterializationCache.GetBucket(vector, new Size2I(int.MaxValue, 1 << 30)));
    }

    [TestMethod]
    public void GetBucket_VectorImageWithPixelSize_IsCappedAtIt()
    {
        var vector = ImageResource.CreateVector(BlobId.Compute("v"u8), ImageFormat.Emf, new SubListId(0), new SizeF(100f, 50f), pixelSize: new Size2I(200, 100));

        Assert.AreEqual(new Size2I(200, 100), MaterializationCache.GetBucket(vector, new Size2I(300, 200)));
    }

    [TestMethod]
    public void GetBucket_TargetAbovePowerOfTwoLimit_DoesNotWrap()
    {
        ImageResource image = Image(1, new Size2I(int.MaxValue, int.MaxValue));

        Assert.AreEqual(new Size2I(int.MaxValue, int.MaxValue), MaterializationCache.GetBucket(image, new Size2I(int.MaxValue, (1 << 30) + 1)));
    }

    [TestMethod]
    public void GetBucket_RejectsAnEmptyTargetAndANullImage()
    {
        ImageResource image = Image(1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MaterializationCache.GetBucket(image, new Size2I(0, 5)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MaterializationCache.GetBucket(image, new Size2I(5, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MaterializationCache.GetBucket(image, new Size2I(-1, 5)));
        Assert.ThrowsExactly<ArgumentNullException>(() => MaterializationCache.GetBucket(null!, new Size2I(5, 5)));
    }

    // ---- Hits and keys ----

    [TestMethod]
    public void Materialize_AsksTheWrappedMaterializerForTheBucket_AndServesTheBucketFromTheCache()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource image = Image(1);

        using MaterializedImage first = cache.Materialize(image, new Size2I(300, 200));
        using MaterializedImage second = cache.Materialize(image, new Size2I(400, 250));
        using MaterializedImage third = cache.Materialize(image, new Size2I(512, 256));

        Assert.AreEqual(1, fake.CallCount);
        Assert.AreEqual(new MaterializeRequest(image, new Size2I(512, 256)), fake.Requests[0]);
        Assert.AreEqual(new Size2I(512, 256), first.Size);
        Assert.AreEqual(new Size2I(512, 256), second.Size);
        Assert.AreEqual(1L, cache.MissCount);
        Assert.AreEqual(2L, cache.HitCount);
        Assert.AreEqual(1, cache.Count);
        AssertPixels(first, image);
        AssertPixels(third, image);
    }

    [TestMethod]
    public void Materialize_OtherBucket_OtherImage_OtherCropOrOtherEffects_AreSeparateEntries()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource baseImage = Image(1);
        var request = new Size2I(16, 16);
        ImageResource[] variants =
        [
            baseImage,
            Image(2),
            Image(1, crop: new RectangleF(0.25f, 0f, 0.5f, 1f)),
            Image(1, effects: ImageEffectChain.Create(new GrayscaleEffect())),
            Image(1, effects: ImageEffectChain.Create(new GrayscaleEffect(), new BiLevelEffect(0.5f))),
            Image(1, effects: ImageEffectChain.Create(new BiLevelEffect(0.5f), new GrayscaleEffect())),
            Image(1, pixelSize: new Size2I(900, 1000)),
        ];

        foreach (ImageResource variant in variants)
        {
            cache.Materialize(variant, request).Dispose();
        }

        cache.Materialize(baseImage, new Size2I(17, 16)).Dispose();

        Assert.AreEqual(variants.Length + 1, fake.CallCount);
        Assert.AreEqual(variants.Length + 1, cache.Count);
        Assert.AreEqual(0L, cache.HitCount);

        foreach (ImageResource variant in variants)
        {
            cache.Materialize(variant, request).Dispose();
        }

        Assert.AreEqual(variants.Length + 1, fake.CallCount, "A structurally equal resource hits its entry.");
        Assert.AreEqual((long)variants.Length, cache.HitCount);
    }

    [TestMethod]
    public void Materialize_StructurallyEqualResourcesFromOtherInstances_ShareAnEntry()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);

        cache.Materialize(Image(1, effects: ImageEffectChain.Create(new BiLevelEffect(0.5f))), s_small).Dispose();
        cache.Materialize(Image(1, effects: ImageEffectChain.Create(new BiLevelEffect(0.5f))), s_small).Dispose();

        Assert.AreEqual(1, fake.CallCount);
    }

    [TestMethod]
    public void Materialize_BitExactResourceFields_AreKeyedApartButEqualEffectNumbersShare()
    {
        // ImageResource compares floating-point fields bit by bit, so a crop with -0 is another key; the effect records compare numbers
        // with ==, so an effect with -0 shares the entry of the one with 0 (the kernels give the same pixels for both).
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);

        cache.Materialize(Image(1, crop: new RectangleF(0f, 0f, 1f, 1f)), s_small).Dispose();
        cache.Materialize(Image(1, crop: new RectangleF(-0f, 0f, 1f, 1f)), s_small).Dispose();
        Assert.AreEqual(2, fake.CallCount);

        cache.Materialize(Image(2, effects: ImageEffectChain.Create(new LuminanceEffect(0f, 0f))), s_small).Dispose();
        cache.Materialize(Image(2, effects: ImageEffectChain.Create(new LuminanceEffect(-0f, 0f))), s_small).Dispose();
        Assert.AreEqual(3, fake.CallCount);
    }

    [TestMethod]
    public void Materialize_ReturnsIndependentImagesOverTheSamePixels()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource image = Image(1);

        MaterializedImage first = cache.Materialize(image, s_small);
        MaterializedImage second = cache.Materialize(image, s_small);

        Assert.AreNotSame(first, second);
        first.Dispose();
        Assert.IsTrue(first.IsDisposed);
        Assert.IsFalse(second.IsDisposed);
        AssertPixels(second, image);
        second.Dispose();
        Assert.AreEqual(1, budget.Buffers.OutstandingCount, "The cache still holds the buffer.");
    }

    // ---- Buffers go back ----

    [TestMethod]
    public void Buffers_GoBackWhenTheCacheIsDroppedAndTheLastImageIsDisposed()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        MaterializedImage first = cache.Materialize(Image(1), s_small);
        MaterializedImage second = cache.Materialize(Image(1), s_small);
        MaterializedImage other = cache.Materialize(Image(2), s_small);
        Assert.AreEqual(2, budget.Buffers.OutstandingCount);

        cache.Dispose();
        Assert.AreEqual(2, budget.Buffers.OutstandingCount, "Images that were handed out keep their buffers.");
        AssertPixels(first, Image(1));

        first.Dispose();
        Assert.AreEqual(2, budget.Buffers.OutstandingCount);
        second.Dispose();
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
        other.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0L, budget.Buffers.OutstandingBytes);
    }

    // ---- Bound and eviction ----

    [TestMethod]
    public void Eviction_DropsTheLeastRecentlyUsedEntryFirst()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 2 * Small);
        ImageResource a = Image(1);
        ImageResource b = Image(2);
        ImageResource c = Image(3);

        cache.Materialize(a, s_small).Dispose();
        cache.Materialize(b, s_small).Dispose();
        Assert.AreEqual(2 * Small, cache.ResidentBytes);
        cache.Materialize(a, s_small).Dispose(); // a is now the most recently used
        cache.Materialize(c, s_small).Dispose(); // evicts b

        Assert.AreEqual(2, cache.Count);
        Assert.AreEqual(2 * Small, cache.ResidentBytes);
        Assert.AreEqual(3, fake.CallCount);

        cache.Materialize(a, s_small).Dispose();
        cache.Materialize(c, s_small).Dispose();
        Assert.AreEqual(3, fake.CallCount, "a and c are resident.");

        cache.Materialize(b, s_small).Dispose(); // b was evicted: decoded again, evicting a (least recently used after c)
        Assert.AreEqual(4, fake.CallCount);
        Assert.AreEqual(b, fake.Requests[3].Image);
        cache.Materialize(c, s_small).Dispose();
        Assert.AreEqual(4, fake.CallCount);
        cache.Materialize(a, s_small).Dispose();
        Assert.AreEqual(5, fake.CallCount);
    }

    [TestMethod]
    public void Eviction_DoesNotInvalidateAnImageThatWasHandedOut()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        var cache = new MaterializationCache(fake, Small);
        ImageResource a = Image(1);
        MaterializedImage held = cache.Materialize(a, s_small);

        cache.Materialize(Image(2), s_small).Dispose(); // evicts a

        Assert.AreEqual(1, cache.Count);
        Assert.AreEqual(2, budget.Buffers.OutstandingCount, "The evicted buffer waits for its last reader.");
        AssertPixels(held, a);
        held.Dispose();
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
        cache.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Bound_ResidentBytesNeverExceedTheCapacity_WhateverTheRequests()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 5 * Small);
        uint state = 12345;

        for (int i = 0; i < 200; i++)
        {
            state = unchecked((state * 1664525) + 1013904223);
            cache.Materialize(Image((int)((state >> 16) % 12)), s_small).Dispose();

            Assert.IsLessThanOrEqualTo(5 * Small, cache.ResidentBytes);
            Assert.AreEqual(cache.Count * Small, cache.ResidentBytes);
            Assert.AreEqual(cache.Count, budget.Buffers.OutstandingCount);
        }

        Assert.AreEqual(5, cache.Count);
    }

    [TestMethod]
    public void Bound_AResultLargerThanTheCapacity_IsDeliveredButNotKept()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, Small / 2);
        ImageResource image = Image(1);

        MaterializedImage first = cache.Materialize(image, s_small);

        AssertPixels(first, image);
        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(0L, cache.ResidentBytes);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
        first.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);

        cache.Materialize(image, s_small).Dispose();
        Assert.AreEqual(2, fake.CallCount, "Nothing was kept, so the request decodes again.");
    }

    [TestMethod]
    public void Bound_ABigResult_EvictsEverythingElseToMakeRoom()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 4 * Small);
        cache.Materialize(Image(1), s_small).Dispose();
        cache.Materialize(Image(2), s_small).Dispose();

        cache.Materialize(Image(3), new Size2I(32, 32)).Dispose(); // 4,096 bytes: fills the cache by itself

        Assert.AreEqual(1, cache.Count);
        Assert.AreEqual(4 * Small, cache.ResidentBytes);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    // ---- Clear, dispose, arguments ----

    [TestMethod]
    public void Clear_DropsEveryEntry_AndTheCacheKeepsWorking()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        cache.Materialize(Image(1), s_small).Dispose();
        cache.Materialize(Image(2), s_small).Dispose();

        cache.Clear();

        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(0L, cache.ResidentBytes);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        cache.Materialize(Image(1), s_small).Dispose();
        Assert.AreEqual(3, fake.CallCount);
    }

    [TestMethod]
    public void Dispose_RefusesFurtherRequests_AndIsIdempotent()
    {
        using ResourceBudget budget = CreateBudget();
        var cache = new MaterializationCache(new FakeImageMaterializer(budget.Buffers), 64 * 1024 * 1024);

        cache.Dispose();
        cache.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => cache.Materialize(Image(1), s_small));
    }

    [TestMethod]
    public void Constructor_AndMaterialize_ValidateTheirArguments()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);

        Assert.ThrowsExactly<ArgumentNullException>(() => new MaterializationCache(null!, 1024));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializationCache(fake, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MaterializationCache(fake, -1));

        using var cache = new MaterializationCache(fake, 1024);
        Assert.AreEqual(1024L, cache.CapacityBytes);
        Assert.ThrowsExactly<ArgumentNullException>(() => cache.Materialize(null!, s_small));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cache.Materialize(Image(1), new Size2I(0, 16)));
        Assert.AreEqual(0, fake.CallCount);
    }

    [TestMethod]
    public void Materialize_AWrappedMaterializerThatReturnsNull_IsAnError_AndNothingIsCached()
    {
        using var cache = new MaterializationCache(new NullMaterializer(), 1024);

        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Materialize(Image(1), s_small));
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.Materialize(Image(1), s_small));
        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(2L, cache.MissCount);
    }

    [TestMethod]
    public void Materialize_ThroughTheInterface_BehavesLikeTheClass()
    {
        using ResourceBudget budget = CreateBudget();
        using var cache = new MaterializationCache(new FakeImageMaterializer(budget.Buffers), 64 * 1024 * 1024);

        using MaterializedImage image = ((IImageMaterializer)cache).Materialize(Image(1), new Size2I(3, 3));

        Assert.AreEqual(new Size2I(4, 4), image.Size);
    }

    // ---- Determinism ----

    [TestMethod]
    public void Eviction_TheSameRequestsGiveTheSameCallsAndContents()
    {
        List<MaterializeRequest> first = Run();
        List<MaterializeRequest> second = Run();

        CollectionAssert.AreEqual(first, second);
        Assert.IsGreaterThan(5, first.Count);

        static List<MaterializeRequest> Run()
        {
            using ResourceBudget budget = CreateBudget();
            var fake = new FakeImageMaterializer(budget.Buffers);
            using var cache = new MaterializationCache(fake, 3 * Small);
            uint state = 99;
            for (int i = 0; i < 60; i++)
            {
                state = unchecked((state * 1664525) + 1013904223);
                cache.Materialize(Image((int)((state >> 16) % 7)), s_small).Dispose();
            }

            return [.. fake.Requests];
        }
    }

    // ---- Concurrency ----

    [TestMethod]
    public void Concurrency_SixteenRequestsForOneKey_RunOneDecode()
    {
        const int Threads = 16;
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var release = new ManualResetEventSlim();
        using var started = new CountdownEvent(Threads);
        fake.OnMaterialize = (_, token) => release.Wait(s_wait, token);
        var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource image = Image(1);
        var images = new MaterializedImage[Threads];
        var tasks = new Task[Threads];
        for (int i = 0; i < Threads; i++)
        {
            int index = i;
            tasks[i] = Task.Factory.StartNew(
                () =>
                {
                    started.Signal();
                    images[index] = cache.Materialize(image, new Size2I(300, 200));
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        Assert.IsTrue(started.Wait(s_wait));
        Assert.IsTrue(SpinWait.SpinUntil(() => fake.CallCount >= 1, s_wait));
        release.Set();
        Assert.IsTrue(Task.WaitAll(tasks, s_wait));

        Assert.AreEqual(1, fake.CallCount);
        Assert.AreEqual(1L, cache.MissCount);
        Assert.AreEqual((long)(Threads - 1), cache.HitCount);
        foreach (MaterializedImage result in images)
        {
            AssertPixels(result, image);
            Assert.AreEqual(new Size2I(512, 256), result.Size);
        }

        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
        foreach (MaterializedImage result in images)
        {
            result.Dispose();
        }

        cache.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Concurrency_ManyThreadsAndKeys_StayWithinTheBoundAndLeakNothing()
    {
        const int Threads = 8;
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        var cache = new MaterializationCache(fake, 4 * Small);
        var tasks = new Task[Threads];
        int failures = 0;
        for (int t = 0; t < Threads; t++)
        {
            uint seed = (uint)(t + 1) * 7919;
            tasks[t] = Task.Factory.StartNew(
                () =>
                {
                    uint state = seed;
                    for (int i = 0; i < 300; i++)
                    {
                        state = unchecked((state * 1664525) + 1013904223);
                        ImageResource image = Image((int)((state >> 16) % 9));
                        using MaterializedImage result = cache.Materialize(image, s_small);
                        (byte red, _, _, _) = FakeImageMaterializer.PixelOf(image);
                        if (result.Pixels[0] != red || cache.ResidentBytes > 4 * Small)
                        {
                            _ = Interlocked.Increment(ref failures);
                        }
                    }
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        Assert.IsTrue(Task.WaitAll(tasks, s_wait));

        Assert.AreEqual(0, failures);
        Assert.IsLessThanOrEqualTo(4 * Small, cache.ResidentBytes);
        Assert.AreEqual(cache.Count, budget.Buffers.OutstandingCount);
        cache.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Concurrency_AnotherKeyIsNotBlockedByARunningDecode()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var release = new ManualResetEventSlim();
        ImageResource slow = Image(1);
        ImageResource quick = Image(2);
        fake.OnMaterialize = (request, token) =>
        {
            if (request.Image.Equals(slow))
            {
                release.Wait(s_wait, token);
            }
        };
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        Task<MaterializedImage> running = Task.Factory.StartNew(
            () => cache.Materialize(slow, s_small), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(SpinWait.SpinUntil(() => fake.CallCount >= 1, s_wait));

        using MaterializedImage other = cache.Materialize(quick, s_small);

        Assert.IsFalse(running.IsCompleted, "The slow decode is still running.");
        AssertPixels(other, quick);
        release.Set();
        Assert.IsTrue(running.Wait(s_wait));
        running.Result.Dispose();
    }

    // ---- Cancellation and failure ----

    [TestMethod]
    public void Cancellation_ACancelledTokenFailsBeforeAnyWork()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => cache.Materialize(Image(1), s_small, cancellation.Token));

        Assert.AreEqual(0, fake.CallCount);
        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    public void Cancellation_AWaiterThatCancels_LeavesTheDecodeAndItsResultAlone()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var release = new ManualResetEventSlim();
        fake.OnMaterialize = (_, token) => release.Wait(s_wait, token);
        var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource image = Image(1);
        Task<MaterializedImage> leader = Task.Factory.StartNew(
            () => cache.Materialize(image, s_small), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(SpinWait.SpinUntil(() => fake.CallCount >= 1, s_wait));
        using var cancellation = new CancellationTokenSource();
        using var waiterStarted = new ManualResetEventSlim();
        Task<MaterializedImage> waiter = Task.Factory.StartNew(
            () =>
            {
                waiterStarted.Set();
                return cache.Materialize(image, s_small, cancellation.Token);
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        Assert.IsTrue(waiterStarted.Wait(s_wait));

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => _ = waiter.GetAwaiter().GetResult());
        release.Set();
        MaterializedImage result = leader.GetAwaiter().GetResult();
        AssertPixels(result, image);
        Assert.AreEqual(1, fake.CallCount);
        Assert.AreEqual(1, cache.Count);
        result.Dispose();
        cache.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount, "The cancelled waiter did not keep the buffer.");
    }

    [TestMethod]
    public void Cancellation_WhenTheDecodingCallerCancels_AWaiterDecodesAgain()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var release = new ManualResetEventSlim();
        int calls = 0;
        fake.OnMaterialize = (_, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                release.Wait(s_wait, token);
                throw new OperationCanceledException();
            }
        };
        var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource image = Image(1);
        Task<MaterializedImage> leader = Task.Factory.StartNew(
            () => cache.Materialize(image, s_small), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.IsTrue(SpinWait.SpinUntil(() => fake.CallCount >= 1, s_wait));
        using var waiterStarted = new ManualResetEventSlim();
        Task<MaterializedImage> waiter = Task.Factory.StartNew(
            () =>
            {
                waiterStarted.Set();
                return cache.Materialize(image, s_small);
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        Assert.IsTrue(waiterStarted.Wait(s_wait));

        release.Set();

        Assert.Throws<OperationCanceledException>(() => _ = leader.GetAwaiter().GetResult());
        MaterializedImage result = waiter.GetAwaiter().GetResult();
        AssertPixels(result, image);
        Assert.AreEqual(2, fake.CallCount);
        result.Dispose();
        cache.Dispose();
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Failure_IsNotCached_AndTheNextRequestDecodesAgain()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        int calls = 0;
        fake.OnMaterialize = (_, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                throw new InvalidOperationException("decoder failed");
            }
        };
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => cache.Materialize(Image(1), s_small));

        Assert.AreEqual("decoder failed", error.Message);
        Assert.AreEqual(0, cache.Count);
        using MaterializedImage image = cache.Materialize(Image(1), s_small);
        AssertPixels(image, Image(1));
        Assert.AreEqual(2L, cache.MissCount);
        Assert.AreEqual(1, cache.Count);
    }

    [TestMethod]
    public void Failure_WaitersGetAnExceptionToo_AndNothingLeaks()
    {
        using ResourceBudget budget = CreateBudget();
        var fake = new FakeImageMaterializer(budget.Buffers);
        using var release = new ManualResetEventSlim();
        fake.OnMaterialize = (_, token) =>
        {
            release.Wait(s_wait, token);
            throw new InvalidOperationException("decoder failed");
        };
        using var cache = new MaterializationCache(fake, 64 * 1024 * 1024);
        ImageResource image = Image(1);
        var tasks = new Task<Exception?>[4];
        for (int i = 0; i < tasks.Length; i++)
        {
            tasks[i] = Task.Factory.StartNew<Exception?>(
                () =>
                {
                    try
                    {
                        cache.Materialize(image, s_small).Dispose();
                        return null;
                    }
                    catch (InvalidOperationException exception)
                    {
                        return exception;
                    }
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        Assert.IsTrue(SpinWait.SpinUntil(() => fake.CallCount >= 1, s_wait));
        release.Set();

        // A caller that arrived while the decode ran gets its exception; a late one decodes (and fails) itself. All fail the same way.
        Assert.IsTrue(Task.WaitAll(tasks, s_wait));
        foreach (Task<Exception?> task in tasks)
        {
            Assert.IsNotNull(task.Result);
            Assert.AreEqual("decoder failed", task.Result.Message);
        }

        Assert.AreEqual(0, cache.Count);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    private sealed class NullMaterializer : IImageMaterializer
    {
        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            return null!;
        }
    }
}
