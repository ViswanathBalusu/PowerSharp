// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Blobs;

/// <summary>
/// Tests of <see cref="BlobStore"/> and <see cref="BlobStoreOptions"/> (T01.07.02, spec 01 section 6.5, FR-ARC-040, FR-ARC-041):
/// deduplication by content, the in-memory budget, spilling to temporary files, failure when spilling is not allowed, lazy package
/// ranges, thread safety, and the cleanup of temporary files on dispose and after exceptions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlobStoreTests
{
    private static byte[] Bytes(int length, int seed = 1)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static BlobStoreOptions Options(string directory, long maxInMemory, bool allowFiles = true)
    {
        return new BlobStoreOptions { MaxInMemoryBytes = maxInMemory, AllowTemporaryFiles = allowFiles, TemporaryDirectory = directory };
    }

    private static string[] FilesIn(string directory)
    {
        return Directory.GetFiles(directory);
    }

    private static byte[] ReadAll(IBlobSource source)
    {
        using Stream stream = source.OpenRead();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // ---- BlobStoreOptions ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Options_Default_AllowsFilesInTheSystemTemporaryDirectory()
    {
        BlobStoreOptions options = BlobStoreOptions.Default;

        Assert.AreEqual(BlobStoreOptions.DefaultMaxInMemoryBytes, options.MaxInMemoryBytes);
        Assert.IsTrue(options.AllowTemporaryFiles);
        Assert.IsNull(options.TemporaryDirectory);
        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Options_Validate_NamesTheInvalidProperty()
    {
        ArgumentException negative = Assert.Throws<ArgumentException>(new BlobStoreOptions { MaxInMemoryBytes = -1 }.Validate);
        ArgumentException blank = Assert.Throws<ArgumentException>(new BlobStoreOptions { TemporaryDirectory = " " }.Validate);
        ArgumentException invalid = Assert.Throws<ArgumentException>(new BlobStoreOptions { TemporaryDirectory = "bad\0dir" }.Validate);

        Assert.AreEqual("MaxInMemoryBytes", negative.ParamName);
        Assert.AreEqual("TemporaryDirectory", blank.ParamName);
        Assert.AreEqual("TemporaryDirectory", invalid.ParamName);
        new BlobStoreOptions { MaxInMemoryBytes = 0 }.Validate();
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Constructor_InvalidOptions_Throws()
    {
        Assert.Throws<ArgumentException>(() => new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = -5 }));
    }

    // ---- Add: memory, identity and deduplication ----

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Add_Span_StoresInMemoryUnderTheSha256Id()
    {
        using BlobStore store = new();
        byte[] data = Bytes(1000);

        BlobId id = store.Add(data);

        Assert.AreEqual(BlobId.Compute(data), id);
        Assert.AreEqual(1, store.Count);
        Assert.AreEqual(1000, store.MemoryBytes);
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
        IBlobSource source = store.Get(id);
        Assert.AreEqual(1000, source.Length);
        Assert.IsTrue(source.TryGetMemory(out ReadOnlyMemory<byte> memory));
        CollectionAssert.AreEqual(data, memory.ToArray());
        CollectionAssert.AreEqual(data, ReadAll(source));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Add_Span_CopiesTheInput()
    {
        using BlobStore store = new();
        byte[] data = Bytes(64);
        byte[] original = (byte[])data.Clone();

        BlobId id = store.Add(data);
        data[0] ^= 0xFF;

        CollectionAssert.AreEqual(original, ReadAll(store.Get(id)));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Add_EmptyContent_IsStoredWithTheEmptyDigestEvenWithAZeroBudget()
    {
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 0, AllowTemporaryFiles = false });

        BlobId fromSpan = store.Add([]);
        BlobId fromStream = store.Add(new MemoryStream());

        Assert.AreEqual(BlobId.Compute([]), fromSpan);
        Assert.AreEqual(fromSpan, fromStream);
        Assert.AreEqual(1, store.Count);
        Assert.AreEqual(0, store.Get(fromSpan).Length);
        Assert.AreEqual(0, ReadAll(store.Get(fromSpan)).Length);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Add_SameContentFromSpanAndStreams_IsDeduplicated()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 100));
        byte[] data = Bytes(500);

        BlobId first = store.Add(data);
        BlobId second = store.Add(new MemoryStream(data));
        BlobId third = store.Add(new NonSeekableStream(data));
        BlobId fourth = store.AddAsync(new MemoryStream(data)).AsTask().GetAwaiter().GetResult();

        Assert.AreEqual(first, second);
        Assert.AreEqual(first, third);
        Assert.AreEqual(first, fourth);
        Assert.AreEqual(1, store.Count);
        Assert.AreEqual(1, store.TemporaryFileCount);
        Assert.HasCount(1, FilesIn(temp.Path), "A duplicate must not leave a second file.");
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(500, store.TemporaryFileBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Add_DuplicateInMemory_DoesNotChargeTheBudgetTwice()
    {
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 300, AllowTemporaryFiles = false });
        byte[] data = Bytes(200);

        store.Add(data);
        store.Add(new MemoryStream(data));
        store.AddAsync(new MemoryStream(data)).AsTask().GetAwaiter().GetResult();

        Assert.AreEqual(200, store.MemoryBytes);
        Assert.AreEqual(1, store.Count);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Get_UnknownId_ThrowsAndTryGetReturnsFalse()
    {
        using BlobStore store = new();
        var id = BlobId.Compute(Bytes(8));

        Assert.IsFalse(store.Contains(id));
        Assert.IsFalse(store.TryGet(id, out IBlobSource? source));
        Assert.IsNull(source);
        Assert.IsFalse(store.TryGetBackingKind(id, out _));
        Assert.Throws<KeyNotFoundException>(() => store.Get(id));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void OpenRead_ReturnsIndependentReadOnlySeekableStreams()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 10));
        byte[] memoryData = Bytes(8, 2);
        byte[] fileData = Bytes(4000, 3);
        BlobId[] ids = [store.Add(memoryData), store.Add(fileData)];
        byte[][] contents = [memoryData, fileData];

        for (int i = 0; i < ids.Length; i++)
        {
            IBlobSource source = store.Get(ids[i]);
            using Stream first = source.OpenRead();
            using Stream second = source.OpenRead();
            Assert.IsTrue(first.CanRead);
            Assert.IsTrue(first.CanSeek);
            Assert.IsFalse(first.CanWrite);
            Assert.AreEqual(contents[i].Length, first.Length);
            Assert.AreEqual(0, first.Position);

            byte[] head = new byte[4];
            first.ReadExactly(head);
            second.Seek(2, SeekOrigin.Begin);
            byte[] other = new byte[4];
            second.ReadExactly(other);

            CollectionAssert.AreEqual(contents[i][..4], head);
            CollectionAssert.AreEqual(contents[i][2..6], other);
            Assert.AreEqual(4, first.Position);
            second.Seek(-1, SeekOrigin.End);
            Assert.AreEqual(contents[i][^1], (byte)second.ReadByte());
            Assert.AreEqual(-1, second.ReadByte());
            Assert.Throws<NotSupportedException>(() => first.WriteByte(1));
        }
    }

    // ---- Budget and spill ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_ExceedingTheBudget_SpillsToATemporaryFileInTheConfiguredDirectory()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000));
        byte[] small = Bytes(600, 1);
        byte[] second = Bytes(600, 2);
        byte[] big = Bytes(5000, 3);

        BlobId smallId = store.Add(small);
        BlobId secondId = store.Add(second);
        BlobId bigId = store.Add(big);

        Assert.IsTrue(store.TryGetBackingKind(smallId, out BlobBackingKind smallKind));
        Assert.IsTrue(store.TryGetBackingKind(secondId, out BlobBackingKind secondKind));
        Assert.IsTrue(store.TryGetBackingKind(bigId, out BlobBackingKind bigKind));
        Assert.AreEqual(BlobBackingKind.Memory, smallKind);
        Assert.AreEqual(BlobBackingKind.TemporaryFile, secondKind, "600 + 600 does not fit in 1000.");
        Assert.AreEqual(BlobBackingKind.TemporaryFile, bigKind);
        Assert.AreEqual(600, store.MemoryBytes);
        Assert.AreEqual(5600, store.TemporaryFileBytes);
        Assert.AreEqual(2, store.TemporaryFileCount);
        Assert.HasCount(2, FilesIn(temp.Path));
        Assert.IsTrue(FilesIn(temp.Path).All(static file => file.EndsWith(".tmp", StringComparison.Ordinal)));
        Assert.IsFalse(store.Get(bigId).TryGetMemory(out ReadOnlyMemory<byte> none));
        Assert.IsTrue(none.IsEmpty);
        Assert.AreEqual(5000, store.Get(bigId).Length);
        CollectionAssert.AreEqual(big, ReadAll(store.Get(bigId)));
        CollectionAssert.AreEqual(second, ReadAll(store.Get(secondId)));
        CollectionAssert.AreEqual(small, ReadAll(store.Get(smallId)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_ContentExactlyAtTheBudget_StaysInMemory()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 256));

        BlobId id = store.Add(Bytes(256));

        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
        Assert.AreEqual(256, store.MemoryBytes);
        Assert.IsEmpty(FilesIn(temp.Path));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_ZeroBudget_SendsEveryNonEmptyBlobToAFile()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 0));

        BlobId id = store.Add(Bytes(10));

        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.TemporaryFile, kind);
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_KnownLengthBeyondTheBudget_GoesStraightToAFile()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000));
        byte[] data = Bytes(300_000, 4);

        BlobId id = store.Add(new MemoryStream(data));

        Assert.AreEqual(BlobId.Compute(data), id);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.TemporaryFile, kind);
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(300_000, store.TemporaryFileBytes);
        CollectionAssert.AreEqual(data, ReadAll(store.Get(id)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_UnknownLength_SpillsInTheMiddleAndKeepsTheContent()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 150_000));
        byte[] data = Bytes(400_000, 5);

        BlobId id = store.Add(new NonSeekableStream(data));

        Assert.AreEqual(BlobId.Compute(data), id);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.TemporaryFile, kind);
        Assert.AreEqual(0, store.MemoryBytes, "The memory that was read before the spill is given back.");
        Assert.HasCount(1, FilesIn(temp.Path));
        CollectionAssert.AreEqual(data, ReadAll(store.Get(id)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_UnknownLengthWithinTheBudget_IsJoinedIntoOneArray()
    {
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 1_000_000, AllowTemporaryFiles = false });
        byte[] data = Bytes(250_000, 6);

        BlobId id = store.Add(new NonSeekableStream(data));

        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
        Assert.AreEqual(250_000, store.MemoryBytes);
        Assert.IsTrue(store.Get(id).TryGetMemory(out ReadOnlyMemory<byte> memory));
        CollectionAssert.AreEqual(data, memory.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_ThatIsLongerThanItsLength_KeepsAllBytes()
    {
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 10_000_000, AllowTemporaryFiles = false });
        byte[] data = Bytes(200_000, 7);

        BlobId id = store.Add(new MisreportingStream(data, reportedLength: 1000));

        Assert.AreEqual(BlobId.Compute(data), id);
        Assert.AreEqual(200_000, store.MemoryBytes);
        CollectionAssert.AreEqual(data, ReadAll(store.Get(id)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_ThatIsShorterThanItsLength_StoresWhatItDelivered()
    {
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 10_000_000, AllowTemporaryFiles = false });
        byte[] data = Bytes(1000, 8);

        BlobId id = store.Add(new MisreportingStream(data, reportedLength: 50_000));

        Assert.AreEqual(BlobId.Compute(data), id);
        Assert.AreEqual(1000, store.MemoryBytes, "The reservation for the reported length is trimmed to the content.");
        Assert.AreEqual(1000, store.Get(id).Length);
        CollectionAssert.AreEqual(data, ReadAll(store.Get(id)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public async Task AddAsync_MemoryAndSpill_StoreTheContent()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 100_000));
        byte[] small = Bytes(5000, 9);
        byte[] big = Bytes(300_000, 10);

        BlobId smallId = await store.AddAsync(new MemoryStream(small));
        BlobId bigId = await store.AddAsync(new NonSeekableStream(big));

        Assert.IsTrue(store.TryGetBackingKind(smallId, out BlobBackingKind smallKind));
        Assert.IsTrue(store.TryGetBackingKind(bigId, out BlobBackingKind bigKind));
        Assert.AreEqual(BlobBackingKind.Memory, smallKind);
        Assert.AreEqual(BlobBackingKind.TemporaryFile, bigKind);
        CollectionAssert.AreEqual(small, ReadAll(store.Get(smallId)));
        CollectionAssert.AreEqual(big, ReadAll(store.Get(bigId)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_ReadsFromTheCurrentPositionAndDoesNotCloseTheSource()
    {
        using BlobStore store = new();
        byte[] data = Bytes(100, 11);
        using MemoryStream source = new(data) { Position = 40 };

        BlobId id = store.Add(source);

        Assert.AreEqual(BlobId.Compute(data.AsSpan(40)), id);
        Assert.IsTrue(source.CanRead);
    }

    // ---- Failure when spilling is not allowed ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_BeyondTheBudgetWithoutTemporaryFiles_FailsWithAResourceLimitAndReportsPs0511()
    {
        using TestTempDirectory temp = new();
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000, allowFiles: false), reporter);
        store.Add(Bytes(800, 1));

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => store.Add(Bytes(500, 2)));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        Assert.AreEqual(1000, exception.ConfiguredValue);
        Assert.AreEqual(1300, exception.ObservedValue);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(1, store.Count);
        Assert.AreEqual(800, store.MemoryBytes);
        Assert.IsEmpty(FilesIn(temp.Path), "No file may be created when temporary files are not allowed.");
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_BeyondTheBudgetWithoutTemporaryFiles_FailsAndGivesTheMemoryBack()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 150_000, allowFiles: false));

        Assert.Throws<ResourceLimitExceededException>(() => store.Add(new NonSeekableStream(Bytes(400_000))));
        Assert.Throws<ResourceLimitExceededException>(() => store.Add(new MemoryStream(Bytes(400_000))));

        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(0, store.Count);
        Assert.IsEmpty(FilesIn(temp.Path));
        store.Add(Bytes(100_000));
        Assert.AreEqual(100_000, store.MemoryBytes, "The store is still usable after the failure.");
    }

    // ---- Cleanup after exceptions ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_ThatFailsWhileSpilling_LeavesNoFileAndNoReservation()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000));

        IOException failure = Assert.Throws<IOException>(() => store.Add(new FailingStream(Bytes(500_000), failAfter: 300_000)));

        Assert.AreEqual("boom", failure.Message);
        Assert.IsEmpty(FilesIn(temp.Path));
        Assert.AreEqual(0, store.Count);
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(0, store.TemporaryFileBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_ThatFailsWhileReadingIntoMemory_GivesTheReservationBack()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 10_000_000));

        Assert.Throws<IOException>(() => store.Add(new FailingStream(Bytes(500_000), failAfter: 200_000)));
        Assert.Throws<IOException>(() => store.Add(new FailingStream(Bytes(500_000), failAfter: 200_000, seekable: false)));

        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(0, store.Count);
        Assert.IsEmpty(FilesIn(temp.Path));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public async Task AddAsync_ThatFails_LeavesNoFile()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000));

        await Assert.ThrowsAsync<IOException>(async () => await store.AddAsync(new FailingStream(Bytes(500_000), failAfter: 300_000)));

        Assert.IsEmpty(FilesIn(temp.Path));
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_Stream_Canceled_LeavesNoFileAndNoReservation()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => store.Add(new MemoryStream(Bytes(500_000)), cancellation.Token));

        Assert.IsEmpty(FilesIn(temp.Path));
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(0, store.Count);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public async Task AddAsync_Canceled_LeavesNoFile()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 1000));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await store.AddAsync(new MemoryStream(Bytes(500_000)), cancellation.Token));

        Assert.IsEmpty(FilesIn(temp.Path));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_ToAMissingTemporaryDirectory_FailsWithoutLeavingState()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.GetPath("missing"), maxInMemory: 0));

        Assert.Throws<IOException>(() => store.Add(Bytes(100)), "A directory that does not exist is an I/O error, not a silent fallback.");
        Assert.AreEqual(0, store.Count);
        Assert.AreEqual(0, store.MemoryBytes);
    }

    // ---- Package ranges ----

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_WithKnownId_ReadsNothingUntilTheBlobIsOpened()
    {
        using BlobStore store = new(new BlobStoreOptions { MaxInMemoryBytes = 0, AllowTemporaryFiles = false });
        byte[] package = Bytes(10_000, 12);
        byte[] content = package[1000..4000];
        int opened = 0;
        Func<Stream> open = () =>
        {
            Interlocked.Increment(ref opened);
            return new MemoryStream(package);
        };

        BlobId id = store.AddRange(BlobId.Compute(content), open, 1000, 3000);

        Assert.AreEqual(BlobId.Compute(content), id);
        Assert.AreEqual(0, opened, "Registering a range must not touch the package.");
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        IBlobSource source = store.Get(id);
        Assert.AreEqual(3000, source.Length);
        Assert.IsFalse(source.TryGetMemory(out _));
        CollectionAssert.AreEqual(content, ReadAll(source));
        Assert.AreEqual(1, opened);
        CollectionAssert.AreEqual(content, ReadAll(source));
        Assert.AreEqual(2, opened);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_ComputesTheIdFromTheRange()
    {
        using BlobStore store = new();
        byte[] package = Bytes(5000, 13);

        BlobId id = store.AddRange(() => new MemoryStream(package), 100, 2000);

        Assert.AreEqual(BlobId.Compute(package.AsSpan(100, 2000)), id);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_StreamOfARange_SeeksWithinTheRangeOnly()
    {
        using BlobStore store = new();
        byte[] package = Bytes(1000, 14);
        BlobId id = store.AddRange(() => new MemoryStream(package), 100, 200);

        using Stream stream = store.Get(id).OpenRead();

        Assert.AreEqual(200, stream.Length);
        Assert.AreEqual(0, stream.Position);
        stream.Seek(-10, SeekOrigin.End);
        byte[] tail = new byte[50];
        int read = stream.Read(tail, 0, tail.Length);
        Assert.AreEqual(10, read);
        CollectionAssert.AreEqual(package[290..300], tail[..10]);
        Assert.AreEqual(0, stream.Read(tail, 0, tail.Length));
        Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_SameContentAsAnotherBacking_IsDeduplicatedAndKeepsTheFirstBacking()
    {
        using BlobStore store = new();
        byte[] package = Bytes(2000, 15);
        byte[] content = package[500..800];
        BlobId memoryId = store.Add(content);

        BlobId rangeId = store.AddRange(() => new MemoryStream(package), 500, 300);

        Assert.AreEqual(memoryId, rangeId);
        Assert.AreEqual(1, store.Count);
        Assert.IsTrue(store.TryGetBackingKind(rangeId, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.Memory, kind);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_SourceShorterThanTheRange_FailsWithAnIoException()
    {
        using BlobStore store = new();
        byte[] package = Bytes(100);

        Assert.ThrowsExactly<IOException>(() => store.AddRange(() => new MemoryStream(package), 50, 100));
        Assert.AreEqual(0, store.Count);

        BlobId lazy = store.AddRange(BlobId.Compute(Bytes(8)), () => new MemoryStream(package), 50, 100);
        Assert.ThrowsExactly<IOException>(() => store.Get(lazy).OpenRead());
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_NonSeekableSource_FailsAndDisposesTheStream()
    {
        using BlobStore store = new();
        NonSeekableStream source = new(Bytes(100));

        Assert.ThrowsExactly<IOException>(() => store.AddRange(() => source, 0, 10));

        Assert.IsFalse(source.CanRead, "The stream that the factory returned must be disposed.");
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_InvalidArguments_Throw()
    {
        using BlobStore store = new();
        var id = BlobId.Compute(Bytes(4));

        Assert.Throws<ArgumentNullException>(() => store.AddRange(null!, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.AddRange(() => new MemoryStream(), -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.AddRange(() => new MemoryStream(), 0, -1));
        Assert.Throws<ArgumentException>(() => store.AddRange(default, () => new MemoryStream(), 0, 1));
        Assert.Throws<ArgumentNullException>(() => store.AddRange(id, null!, 0, 1));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Add_InvalidArguments_Throw()
    {
        using BlobStore store = new();
        using WriteOnlyStream writeOnly = new();

        Assert.Throws<ArgumentNullException>(() => store.Add((Stream)null!));
        Assert.Throws<ArgumentException>(() => store.Add(writeOnly));
    }

    // ---- Dispose ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Dispose_DeletesEveryTemporaryFile()
    {
        using TestTempDirectory temp = new();
        BlobStore store = new(Options(temp.Path, maxInMemory: 100));
        store.Add(Bytes(1000, 1));
        store.Add(Bytes(2000, 2));
        store.Add(new NonSeekableStream(Bytes(300_000, 3)));
        Assert.HasCount(3, FilesIn(temp.Path));

        store.Dispose();

        Assert.IsEmpty(FilesIn(temp.Path));
        Assert.IsTrue(store.IsDisposed);
        Assert.IsEmpty(store.CleanupFailures);
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.AreEqual(0, store.Count);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Dispose_Twice_DoesNothing()
    {
        BlobStore store = new();
        store.Add(Bytes(10));

        store.Dispose();
        store.Dispose();

        Assert.IsTrue(store.IsDisposed);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void AfterDispose_StoreAndSourcesFail()
    {
        using TestTempDirectory temp = new();
        BlobStore store = new(Options(temp.Path, maxInMemory: 100));
        BlobId memoryId = store.Add(Bytes(50, 1));
        BlobId fileId = store.Add(Bytes(5000, 2));
        BlobId rangeId = store.AddRange(() => new MemoryStream(Bytes(500)), 0, 100);
        IBlobSource memory = store.Get(memoryId);
        IBlobSource file = store.Get(fileId);
        IBlobSource range = store.Get(rangeId);
        Stream openFile = file.OpenRead();
        store.Dispose();

        Assert.Throws<ObjectDisposedException>(() => store.Add(Bytes(1)));
        Assert.Throws<ObjectDisposedException>(() => store.Add(new MemoryStream()));
        Assert.Throws<ObjectDisposedException>(() => store.Contains(memoryId));
        Assert.Throws<ObjectDisposedException>(() => store.Get(memoryId));
        Assert.Throws<ObjectDisposedException>(() => store.GetIds());
        Assert.Throws<ObjectDisposedException>(() => store.AddRange(() => new MemoryStream(), 0, 0));
        Assert.Throws<ObjectDisposedException>(() => memory.OpenRead());
        Assert.Throws<ObjectDisposedException>(() => file.OpenRead());
        Assert.Throws<ObjectDisposedException>(() => range.OpenRead());
        Assert.IsFalse(memory.TryGetMemory(out _));
        Assert.Throws<ObjectDisposedException>(() => openFile.ReadByte());
        openFile.Dispose();
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Dispose_WhileACopyIsRunning_LeavesNoFileBehind()
    {
        using TestTempDirectory temp = new();
        BlobStore store = new(Options(temp.Path, maxInMemory: 100));
        using GateStream gate = new(Bytes(400_000, 4));
        Task<BlobId> add = Task.Run(() => store.Add(gate));
        gate.Reached.Wait();

        store.Dispose();
        gate.Release.Set();

        Assert.Throws<ObjectDisposedException>(() => add.GetAwaiter().GetResult());
        Assert.IsEmpty(FilesIn(temp.Path));
    }

    // ---- Concurrency ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Add_FromManyThreads_DeduplicatesStaysWithinTheBudgetAndKeepsOneFilePerBlob()
    {
        using TestTempDirectory temp = new();
        const long Budget = 40_000;
        using BlobStore store = new(Options(temp.Path, Budget));
        byte[][] contents = [.. Enumerable.Range(0, 8).Select(static i => Bytes(10_000 + (i * 3_000), 100 + i))];
        long peak = 0;

        Parallel.For(0, 96, i =>
        {
            byte[] data = contents[i % contents.Length];
            BlobId id = (i % 3) switch
            {
                0 => store.Add(data),
                1 => store.Add(new MemoryStream(data)),
                _ => store.Add(new NonSeekableStream(data)),
            };
            Assert.AreEqual(BlobId.Compute(data), id);
            long seen = store.MemoryBytes;
            long previous = Interlocked.Read(ref peak);
            while (seen > previous && Interlocked.CompareExchange(ref peak, seen, previous) != previous)
            {
                previous = Interlocked.Read(ref peak);
            }
        });

        Assert.IsLessThanOrEqualTo(Budget, peak, "The resident bytes must never exceed the budget.");
        Assert.AreEqual(contents.Length, store.Count);
        Assert.IsGreaterThan(0, store.TemporaryFileCount);
        Assert.HasCount(store.TemporaryFileCount, FilesIn(temp.Path), "Every duplicate that lost the race must have been deleted.");
        long expectedMemory = 0;
        foreach (byte[] data in contents)
        {
            var id = BlobId.Compute(data);
            Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
            expectedMemory += kind == BlobBackingKind.Memory ? data.Length : 0;
            CollectionAssert.AreEqual(data, ReadAll(store.Get(id)));
        }

        Assert.AreEqual(expectedMemory, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Read_FromManyThreads_OneSpilledBlob_ReturnsConsistentContent()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = new(Options(temp.Path, maxInMemory: 10));
        byte[] data = Bytes(200_000, 21);
        IBlobSource source = store.Get(store.Add(data));

        Parallel.For(0, 32, _ => CollectionAssert.AreEqual(data, ReadAll(source)));
    }

    // ---- Enumeration ----

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void GetIds_ReturnsTheIdsInDigestOrderWhateverTheInsertionOrder()
    {
        using BlobStore first = new();
        using BlobStore second = new();
        byte[][] contents = [.. Enumerable.Range(0, 10).Select(static i => Bytes(20 + i, 50 + i))];

        foreach (byte[] data in contents)
        {
            first.Add(data);
        }

        foreach (byte[] data in contents.Reverse())
        {
            second.Add(data);
        }

        IReadOnlyList<BlobId> firstIds = first.GetIds();
        CollectionAssert.AreEqual(firstIds.ToArray(), second.GetIds().ToArray());
        CollectionAssert.AreEqual(firstIds.Order().ToArray(), firstIds.ToArray());
        Assert.HasCount(10, firstIds);
    }

    // ---- Test streams ----

    private sealed class NonSeekableStream : Stream
    {
        private MemoryStream? _inner;

        public NonSeekableStream(byte[] data)
        {
            _inner = new MemoryStream(data);
        }

        public override bool CanRead => _inner is not null;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            // Hand out small pieces, as network and decompression streams do.
            return _inner!.Read(buffer, offset, Math.Min(count, 30_000));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner?.Dispose();
                _inner = null;
            }

            base.Dispose(disposing);
        }
    }

    private sealed class MisreportingStream : Stream
    {
        private readonly MemoryStream _inner;
        private readonly long _reportedLength;

        public MisreportingStream(byte[] data, long reportedLength)
        {
            _inner = new MemoryStream(data);
            _reportedLength = reportedLength;
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _reportedLength;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, count);
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FailingStream : Stream
    {
        private readonly MemoryStream _inner;
        private readonly int _failAfter;
        private readonly bool _seekable;
        private int _delivered;

        public FailingStream(byte[] data, int failAfter, bool seekable = true)
        {
            _inner = new MemoryStream(data);
            _failAfter = failAfter;
            _seekable = seekable;
        }

        public override bool CanRead => true;

        public override bool CanSeek => _seekable;

        public override bool CanWrite => false;

        public override long Length => _seekable ? _inner.Length : throw new NotSupportedException();

        public override long Position
        {
            get => _seekable ? _inner.Position : throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_delivered >= _failAfter)
            {
                throw new IOException("boom");
            }

            int read = _inner.Read(buffer, offset, Math.Min(count, 20_000));
            _delivered += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class WriteOnlyStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
        }
    }

    /// <summary>A non-seekable stream that stops after its first read until the test releases it.</summary>
    private sealed class GateStream : Stream
    {
        private readonly MemoryStream _inner;
        private int _reads;

        public GateStream(byte[] data)
        {
            _inner = new MemoryStream(data);
        }

        public ManualResetEventSlim Reached { get; } = new(false);

        public ManualResetEventSlim Release { get; } = new(false);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (++_reads == 3)
            {
                Reached.Set();
                Release.Wait();
            }

            return _inner.Read(buffer, offset, Math.Min(count, 20_000));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Reached.Dispose();
                Release.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
