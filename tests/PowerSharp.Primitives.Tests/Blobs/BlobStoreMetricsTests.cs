// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Metrics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Blobs;

/// <summary>
/// Tests of <see cref="BlobStoreMetrics"/> (T01.07.04, NFR-ARC-002): the store counts the payload bytes that it hands out per backing,
/// registering a package range reads nothing, and the counts reach the <c>PowerSharp</c> meter.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlobStoreMetricsTests
{
    private static byte[] Bytes(int length, int seed = 1)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static Func<Stream> Package(byte[] package)
    {
        return () => new MemoryStream(package, writable: false);
    }

    private static byte[] ReadAll(IBlobSource source)
    {
        using Stream stream = source.OpenRead();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void NewStore_HasReadNothing()
    {
        using BlobStore store = new();

        Assert.AreEqual(0, store.Metrics.TotalBytesRead);
        Assert.AreEqual(0, store.Metrics.TotalReadOperations);
        foreach (BlobBackingKind kind in Enum.GetValues<BlobBackingKind>())
        {
            Assert.AreEqual(0, store.Metrics.GetBytesRead(kind));
            Assert.AreEqual(0, store.Metrics.GetReadOperations(kind));
        }
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void Metrics_IsTheSameObjectForTheLifeOfTheStore()
    {
        using BlobStore store = new();
        using BlobStore other = new();
        BlobStoreMetrics metrics = store.Metrics;

        Assert.AreSame(metrics, store.Metrics);
        Assert.AreNotSame(metrics, other.Metrics);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void ReadingAMemoryBlob_CountsItsBytesUnderMemory()
    {
        using BlobStore store = new();
        byte[] data = Bytes(1_234);
        BlobId id = store.Add(data);
        Assert.AreEqual(0, store.Metrics.TotalBytesRead, "Adding copies into the store; it does not read a blob.");

        byte[] read = ReadAll(store.Get(id));

        CollectionAssert.AreEqual(data, read);
        Assert.AreEqual(1_234, store.Metrics.GetBytesRead(BlobBackingKind.Memory));
        Assert.AreEqual(0, store.Metrics.GetBytesRead(BlobBackingKind.PackageRange));
        Assert.AreEqual(0, store.Metrics.GetBytesRead(BlobBackingKind.TemporaryFile));
        Assert.AreEqual(1_234, store.Metrics.TotalBytesRead);
        Assert.IsGreaterThanOrEqualTo(1, store.Metrics.GetReadOperations(BlobBackingKind.Memory));
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void RegisteringAPackageRangeWithAKnownId_ReadsNothing()
    {
        using BlobStore store = new();
        byte[] package = Bytes(100_000);
        var id = BlobId.Compute(package.AsSpan(10_000, 50_000));

        store.AddRange(id, Package(package), 10_000, 50_000);

        Assert.AreEqual(0, store.Metrics.TotalBytesRead);
        Assert.AreEqual(0, store.Metrics.TotalReadOperations);
        Assert.AreEqual(50_000, store.Get(id).Length);
        Assert.AreEqual(0, store.Metrics.TotalBytesRead, "Asking for the length is not a read.");
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void ReadingAPackageRange_CountsItsBytesUnderPackageRange()
    {
        using BlobStore store = new();
        byte[] package = Bytes(100_000);
        var id = BlobId.Compute(package.AsSpan(10_000, 50_000));
        store.AddRange(id, Package(package), 10_000, 50_000);

        byte[] first = ReadAll(store.Get(id));
        long afterFirst = store.Metrics.TotalBytesRead;
        byte[] second = ReadAll(store.Get(id));

        CollectionAssert.AreEqual(package[10_000..60_000], first);
        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual(50_000, afterFirst);
        Assert.AreEqual(100_000, store.Metrics.GetBytesRead(BlobBackingKind.PackageRange));
        Assert.AreEqual(0, store.Metrics.GetBytesRead(BlobBackingKind.Memory));
        Assert.AreEqual(0, store.Metrics.GetBytesRead(BlobBackingKind.TemporaryFile));
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void RegisteringAPackageRangeWithoutAnId_CountsTheReadThatComputesIt()
    {
        using BlobStore store = new();
        byte[] package = Bytes(100_000);

        store.AddRange(Package(package), 20_000, 30_000);

        Assert.AreEqual(30_000, store.Metrics.GetBytesRead(BlobBackingKind.PackageRange));
        Assert.AreEqual(30_000, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void ReadingASpilledBlob_CountsItsBytesUnderTemporaryFile()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 100, TemporaryDirectory = temp.Path });
        byte[] data = Bytes(5_000);
        BlobId id = store.Add(data);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.TemporaryFile, kind);

        byte[] read = ReadAll(store.Get(id));

        CollectionAssert.AreEqual(data, read);
        Assert.AreEqual(5_000, store.Metrics.GetBytesRead(BlobBackingKind.TemporaryFile));
        Assert.AreEqual(5_000, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void TryGetMemory_CountsTheWholeContentOnEachSuccessfulCall()
    {
        using BlobStore store = new();
        BlobId id = store.Add(Bytes(700));
        IBlobSource source = store.Get(id);

        Assert.IsTrue(source.TryGetMemory(out ReadOnlyMemory<byte> first));
        Assert.IsTrue(source.TryGetMemory(out _));

        Assert.AreEqual(700, first.Length);
        Assert.AreEqual(1_400, store.Metrics.GetBytesRead(BlobBackingKind.Memory));
        Assert.AreEqual(2, store.Metrics.GetReadOperations(BlobBackingKind.Memory));
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void TryGetMemory_WhenTheBlobIsNotInMemory_CountsNothing()
    {
        using BlobStore store = new();
        byte[] package = Bytes(1_000);
        BlobId id = store.AddRange(Package(package), 0, 1_000);
        long afterRegistering = store.Metrics.TotalBytesRead;

        Assert.IsFalse(store.Get(id).TryGetMemory(out _));

        Assert.AreEqual(afterRegistering, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void AllReadShapes_AreCounted()
    {
        using BlobStore store = new();
        byte[] data = Bytes(10_000);
        IBlobSource source = store.Get(store.Add(data));

        using (Stream stream = source.OpenRead())
        {
            Assert.AreEqual(data[0], (byte)stream.ReadByte());
            byte[] array = new byte[1_000];
            Assert.AreEqual(1_000, stream.Read(array, 0, array.Length));
            Assert.AreEqual(500, stream.Read(new byte[500].AsSpan()));
            Assert.AreEqual(250, stream.ReadAsync(new byte[250]).AsTask().GetAwaiter().GetResult());
            Assert.AreEqual(100, stream.ReadAsync(new byte[100], 0, 100, CancellationToken.None).GetAwaiter().GetResult());
            Assert.AreEqual(1 + 1_000 + 500 + 250 + 100, store.Metrics.TotalBytesRead);

            stream.CopyToAsync(Stream.Null).GetAwaiter().GetResult();
        }

        Assert.AreEqual(10_000, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void ReadsAtTheEndOfTheBlob_CountNothing()
    {
        using BlobStore store = new();
        IBlobSource source = store.Get(store.Add(Bytes(10)));
        using Stream stream = source.OpenRead();
        stream.ReadExactly(new byte[10]);
        long operations = store.Metrics.TotalReadOperations;

        Assert.AreEqual(0, stream.Read(new byte[10], 0, 10));
        Assert.AreEqual(-1, stream.ReadByte());

        Assert.AreEqual(10, store.Metrics.TotalBytesRead);
        Assert.AreEqual(operations, store.Metrics.TotalReadOperations);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void TheCountedStream_KeepsTheBehaviourOfTheBackingStream()
    {
        using BlobStore store = new();
        byte[] data = Bytes(2_000);
        using Stream stream = store.Get(store.Add(data)).OpenRead();

        Assert.IsTrue(stream.CanRead);
        Assert.IsTrue(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.AreEqual(2_000, stream.Length);
        stream.Position = 1_990;
        Assert.AreEqual(1_990, stream.Position);
        stream.Seek(-5, SeekOrigin.End);
        byte[] tail = new byte[10];
        Assert.AreEqual(5, stream.Read(tail, 0, tail.Length));
        CollectionAssert.AreEqual(data[1_995..], tail[..5]);
        Assert.Throws<NotSupportedException>(() => stream.Write([1], 0, 1));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
        stream.Dispose();
        Assert.IsFalse(stream.CanRead);
        Assert.Throws<ObjectDisposedException>(() => stream.ReadByte());
        Assert.AreEqual(5, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void ReadsFromSeveralThreads_AreAllCounted()
    {
        using BlobStore store = new();
        byte[] data = Bytes(20_000);
        IBlobSource source = store.Get(store.Add(data));

        Parallel.For(0, 8, _ =>
        {
            for (int round = 0; round < 25; round++)
            {
                CollectionAssert.AreEqual(data, ReadAll(source));
            }
        });

        Assert.AreEqual(8L * 25 * 20_000, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void Counters_StayReadableAfterTheStoreIsDisposed()
    {
        BlobStore store = new();
        ReadAll(store.Get(store.Add(Bytes(300))));

        store.Dispose();

        Assert.AreEqual(300, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void AddingFromAStream_IsNotARead()
    {
        using BlobStore store = new();

        store.Add(new MemoryStream(Bytes(4_000)));

        Assert.AreEqual(0, store.Metrics.TotalBytesRead);
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    public void UnknownBackingKind_Throws()
    {
        using BlobStore store = new();

        Assert.Throws<ArgumentOutOfRangeException>(() => store.Metrics.GetBytesRead((BlobBackingKind)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.Metrics.GetReadOperations((BlobBackingKind)(-1)));
    }

    [TestMethod]
    [Requirement("NFR-ARC-002")]
    [DoNotParallelize] // Resource: the process-wide Meter named "PowerSharp"; the counter is shared by all stores of the process.
    public void Reads_ReachTheMeterWithTheBackingTag()
    {
        using TestTempDirectory temp = new();
        List<(long Value, string? Backing)> measurements = [];
        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == "PowerSharp" && instrument.Name == BlobStoreMetrics.BytesReadInstrumentName)
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            string? backing = null;
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (tag.Key == BlobStoreMetrics.BackingTagName)
                {
                    backing = tag.Value as string;
                }
            }

            lock (measurements)
            {
                measurements.Add((value, backing));
            }
        });
        listener.Start();
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 1_000, TemporaryDirectory = temp.Path });
        byte[] package = Bytes(10_000);
        BlobId rangeId = store.AddRange(BlobId.Compute(package.AsSpan(0, 400)), Package(package), 0, 400);
        BlobId memoryId = store.Add(Bytes(300, 2));
        BlobId fileId = store.Add(Bytes(2_000, 3));

        ReadAll(store.Get(rangeId));
        ReadAll(store.Get(memoryId));
        ReadAll(store.Get(fileId));

        lock (measurements)
        {
            Assert.AreEqual(400, measurements.Where(m => m.Backing == "package_range").Sum(m => m.Value));
            Assert.AreEqual(300, measurements.Where(m => m.Backing == "memory").Sum(m => m.Value));
            Assert.AreEqual(2_000, measurements.Where(m => m.Backing == "temporary_file").Sum(m => m.Value));
            Assert.AreEqual(2_700, measurements.Sum(m => m.Value));
        }

        Assert.AreEqual(2_700, store.Metrics.TotalBytesRead);
    }
}
