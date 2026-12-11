// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Blobs;

/// <summary>
/// Tests of <see cref="SourceAccess"/> and <see cref="PackageSource"/> (T01.07.03, spec 01 section 6.5, spec 05 section 3.6, FR-ARC-041,
/// FR-DIA-290 to FR-DIA-292, FR-DIA-294): keeping the original open, copying it to a temporary file or into memory and releasing it,
/// spooling of non-seekable streams, the memory budget, and the cleanup of temporary files.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PackageSourceTests
{
    private static byte[] Bytes(int length, int seed = 1)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static BlobStoreOptions Options(string directory, long maxInMemory = 1_000_000, bool allowFiles = true)
    {
        return new BlobStoreOptions { MaxInMemoryBytes = maxInMemory, AllowTemporaryFiles = allowFiles, TemporaryDirectory = directory };
    }

    private static BlobStore NewStore(BlobStoreOptions options, out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new BlobStore(options, (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter());
    }

    private static byte[] ReadAll(Stream stream)
    {
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, sink.Diagnostics.Select(diagnostic => diagnostic.Code.Value).ToArray());
    }

    // ---- The enumeration ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void SourceAccess_Default_IsKeepOpen()
    {
        Assert.AreEqual(SourceAccess.KeepOpen, Enum.GetValues<SourceAccess>()[0]);
        Assert.AreEqual(3, Enum.GetValues<SourceAccess>().Length);
        Assert.AreEqual(1, (int)SourceAccess.CopyToTemp);
        Assert.AreEqual(2, (int)SourceAccess.LoadIntoMemory);
    }

    // ---- CopyToTemp ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    [Requirement("FR-DIA-294")]
    public void CopyToTemp_File_CanBeDeletedWhileTheSourceIsStillUsable()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("blobs");
        Directory.CreateDirectory(temporaryDirectory);
        byte[] content = Bytes(200_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temporaryDirectory), out CollectingDiagnosticsSink sink);

        using var source = PackageSource.Open(path, SourceAccess.CopyToTemp, store);
        File.Delete(path);

        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        Assert.AreEqual(content.Length, source.Length);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        BlobId id = store.AddRange(source.OpenRead, 1_000, 5_000);
        using (Stream blob = store.Get(id).OpenRead())
        {
            CollectionAssert.AreEqual(content[1_000..6_000], ReadAll(blob));
        }

        Assert.HasCount(1, Directory.GetFiles(temporaryDirectory));
        AssertCodes(sink, "PS0550");
        Assert.Contains("200000", sink.Diagnostics[0].Message);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void CopyToTemp_Dispose_DeletesTheTemporaryCopy()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("blobs");
        Directory.CreateDirectory(temporaryDirectory);
        string path = temp.WriteAllBytes("deck.pptx", Bytes(10_000));
        using BlobStore store = NewStore(Options(temporaryDirectory), out _);
        var source = PackageSource.Open(path, SourceAccess.CopyToTemp, store);
        Assert.HasCount(1, Directory.GetFiles(temporaryDirectory));

        source.Dispose();
        source.Dispose();

        Assert.IsTrue(source.IsDisposed);
        Assert.IsEmpty(Directory.GetFiles(temporaryDirectory));
        Assert.IsTrue(File.Exists(path), "The original is not the library's to delete.");
        Assert.Throws<ObjectDisposedException>(source.OpenRead);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void CopyToTemp_StoreDispose_DeletesTheTemporaryCopyToo()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("blobs");
        Directory.CreateDirectory(temporaryDirectory);
        BlobStore store = NewStore(Options(temporaryDirectory), out _);
        var source = PackageSource.Open(new MemoryStream(Bytes(10_000)), SourceAccess.CopyToTemp, store);

        store.Dispose();
        source.Dispose();

        Assert.IsEmpty(Directory.GetFiles(temporaryDirectory));
    }

    [TestMethod]
    [Requirement("FR-DIA-292")]
    [Requirement("FR-DIA-294")]
    public void CopyToTemp_Stream_ReleasesTheOriginalAndDoesNotDisposeIt()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(70_000);
        using BlobStore store = NewStore(Options(temp.Path), out CollectingDiagnosticsSink sink);
        using MemoryStream original = new(content);

        using var source = PackageSource.Open(original, SourceAccess.CopyToTemp, store);
        original.SetLength(0);
        original.Position = 0;

        Assert.IsTrue(original.CanRead, "The caller's stream is the caller's to dispose.");
        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        AssertCodes(sink, "PS0550");
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void CopyToTemp_WhenTemporaryFilesAreNotAllowed_FailsWithPs0552AndLeavesNothing()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path, maxInMemory: 1_000, allowFiles: false), out CollectingDiagnosticsSink sink);

        PowerSharpException exception = Assert.Throws<PowerSharpException>(
            () => PackageSource.Open(new MemoryStream(Bytes(500)), SourceAccess.CopyToTemp, store));

        Assert.AreEqual("PS0552", exception.Code.Value);
        AssertCodes(sink, "PS0552");
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void CopyToTemp_WhenTheStreamFails_DeletesThePartialCopy()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path), out CollectingDiagnosticsSink sink);

        Assert.Throws<IOException>(() => PackageSource.Open(new FailingStream(Bytes(200_000), failAfter: 100_000), SourceAccess.CopyToTemp, store));

        Assert.IsEmpty(Directory.GetFiles(temp.Path));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void CopyToTemp_WhenCanceled_DeletesThePartialCopy()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path), out _);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => PackageSource.Open(new MemoryStream(Bytes(1_000)), SourceAccess.CopyToTemp, store, cancellation.Token));

        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    // ---- KeepOpen ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    [Requirement("FR-DIA-290")]
    public void KeepOpen_File_StaysOpenUntilDisposeAndReadsOnDemand()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(50_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.Path), out CollectingDiagnosticsSink sink);

        var source = PackageSource.Open(path, SourceAccess.KeepOpen, store);
        try
        {
            Assert.AreEqual(SourceAccess.KeepOpen, source.Access);
            Assert.AreEqual(content.Length, source.Length);
            CollectionAssert.AreEqual(content, File.ReadAllBytes(path), "FileShare.Read lets others read.");
            if (OperatingSystem.IsWindows())
            {
                Assert.Throws<IOException>(() => File.Delete(path));
                Assert.Throws<IOException>(() => File.OpenWrite(path).Dispose());
            }

            BlobId id = store.AddRange(source.OpenRead, 100, 2_000);
            using Stream blob = store.Get(id).OpenRead();
            CollectionAssert.AreEqual(content[100..2_100], ReadAll(blob));
        }
        finally
        {
            source.Dispose();
        }

        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void KeepOpen_File_ThatDoesNotExist_Throws()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path), out _);

        Assert.Throws<FileNotFoundException>(() => PackageSource.Open(temp.GetPath("none.pptx"), SourceAccess.KeepOpen, store));
        Assert.Throws<FileNotFoundException>(() => PackageSource.Open(temp.GetPath("none.pptx"), SourceAccess.CopyToTemp, store));
        Assert.Throws<FileNotFoundException>(() => PackageSource.Open(temp.GetPath("none.pptx"), SourceAccess.LoadIntoMemory, store));
    }

    [TestMethod]
    [Requirement("FR-DIA-292")]
    public void KeepOpen_SeekableStream_ReadsFromTheCallersStreamAndNeverDisposesIt()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(30_000);
        using BlobStore store = NewStore(Options(temp.Path), out CollectingDiagnosticsSink sink);
        using MemoryStream original = new(content);

        var source = PackageSource.Open(original, SourceAccess.KeepOpen, store);
        using (Stream view = source.OpenRead())
        {
            Assert.AreEqual(content.Length, view.Length);
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        Assert.AreEqual(SourceAccess.KeepOpen, source.Access);
        source.Dispose();
        Assert.IsTrue(original.CanRead, "KeepOpen leaves the stream to its owner.");
        Assert.IsEmpty(sink.Diagnostics);
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void KeepOpen_SeekableStream_TakesTheCurrentPositionAsOffsetZero()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(1_000);
        using BlobStore store = NewStore(Options(temp.Path), out _);
        using MemoryStream original = new(content) { Position = 400 };

        using var kept = PackageSource.Open(original, SourceAccess.KeepOpen, store);
        original.Position = 400;
        using var copied = PackageSource.Open(original, SourceAccess.CopyToTemp, store);
        original.Position = 400;
        using var loaded = PackageSource.Open(original, SourceAccess.LoadIntoMemory, store);

        foreach (PackageSource source in new[] { kept, copied, loaded })
        {
            Assert.AreEqual(600, source.Length);
            using Stream view = source.OpenRead();
            CollectionAssert.AreEqual(content[400..], ReadAll(view));
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void KeepOpen_NonSeekableStream_IsSpooledToATemporaryFile()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("blobs");
        Directory.CreateDirectory(temporaryDirectory);
        byte[] content = Bytes(250_000);
        using BlobStore store = NewStore(Options(temporaryDirectory), out CollectingDiagnosticsSink sink);

        using var source = PackageSource.Open(new NonSeekableStream(content), SourceAccess.KeepOpen, store);

        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        Assert.AreEqual(content.Length, source.Length);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        Assert.HasCount(1, Directory.GetFiles(temporaryDirectory));
        AssertCodes(sink, "PS0551");
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void KeepOpen_NonSeekableStream_WithoutTemporaryFilesIsSpooledIntoMemoryWithinTheBudget()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(5_000);
        using BlobStore store = NewStore(Options(temp.Path, maxInMemory: 8_000, allowFiles: false), out CollectingDiagnosticsSink sink);

        var source = PackageSource.Open(new NonSeekableStream(content), SourceAccess.KeepOpen, store);

        Assert.AreEqual(SourceAccess.LoadIntoMemory, source.Access);
        Assert.AreEqual(5_000, store.MemoryBytes);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        AssertCodes(sink, "PS0551");
        source.Dispose();
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void KeepOpen_NonSeekableStream_WhenNeitherFileNorMemoryIsPossible_FailsWithPs0552()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path, maxInMemory: 100_000, allowFiles: false), out CollectingDiagnosticsSink sink);

        PowerSharpException exception = Assert.Throws<PowerSharpException>(
            () => PackageSource.Open(new NonSeekableStream(Bytes(250_000)), SourceAccess.KeepOpen, store));

        Assert.AreEqual("PS0552", exception.Code.Value);
        AssertCodes(sink, "PS0552");
        Assert.AreEqual(0, store.MemoryBytes, "The reservation of the failed spool is given back.");
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    // ---- LoadIntoMemory ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void LoadIntoMemory_File_ReleasesTheOriginalAndChargesTheBudgetUntilDispose()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(40_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.Path, maxInMemory: 100_000), out CollectingDiagnosticsSink sink);

        var source = PackageSource.Open(path, SourceAccess.LoadIntoMemory, store);
        File.Delete(path);

        Assert.AreEqual(SourceAccess.LoadIntoMemory, source.Access);
        Assert.AreEqual(40_000, store.MemoryBytes);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        Assert.IsEmpty(sink.Diagnostics);
        source.Dispose();
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.IsEmpty(Directory.GetFiles(temp.Path));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void LoadIntoMemory_BeyondTheBudget_FailsWithAResourceLimitAndKeepsNothing()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(40_000));
        using BlobStore store = NewStore(Options(temp.Path, maxInMemory: 10_000), out CollectingDiagnosticsSink sink);

        ResourceLimitExceededException fromFile = Assert.Throws<ResourceLimitExceededException>(
            () => PackageSource.Open(path, SourceAccess.LoadIntoMemory, store));
        ResourceLimitExceededException fromStream = Assert.Throws<ResourceLimitExceededException>(
            () => PackageSource.Open(new NonSeekableStream(Bytes(40_000)), SourceAccess.LoadIntoMemory, store));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, fromFile.LimitId);
        Assert.AreEqual(10_000, fromFile.ConfiguredValue);
        Assert.AreEqual(40_000, fromFile.ObservedValue);
        Assert.AreEqual(LimitIds.MemoryBudgetBytes, fromStream.LimitId);
        AssertCodes(sink, "PS0511", "PS0511");
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.IsEmpty(Directory.GetFiles(temp.Path).Where(file => !file.EndsWith("deck.pptx", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void LoadIntoMemory_ChargesTheSameBudgetAsTheBlobs()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path, maxInMemory: 10_000), out _);
        using var source = PackageSource.Open(new MemoryStream(Bytes(9_000)), SourceAccess.LoadIntoMemory, store);

        BlobId id = store.Add(Bytes(2_000, seed: 2));

        Assert.AreEqual(BlobBackingKind.TemporaryFile, GetKind(store, id), "Only 1000 bytes of the budget are left.");
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void LoadIntoMemory_NonSeekableStream_ReadsInPieces()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(300_000);
        using BlobStore store = NewStore(Options(temp.Path), out CollectingDiagnosticsSink sink);

        using var source = PackageSource.Open(new NonSeekableStream(content), SourceAccess.LoadIntoMemory, store);

        Assert.AreEqual(300_000, source.Length);
        Assert.AreEqual(300_000, store.MemoryBytes);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        Assert.IsEmpty(sink.Diagnostics, "Reading into memory on request is not a spool.");
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void LoadIntoMemory_EmptyStream_IsAnEmptySource()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path), out _);

        using var fromSeekable = PackageSource.Open(new MemoryStream(), SourceAccess.LoadIntoMemory, store);
        using var fromSequence = PackageSource.Open(new NonSeekableStream([]), SourceAccess.LoadIntoMemory, store);
        using var copied = PackageSource.Open(new MemoryStream(), SourceAccess.CopyToTemp, store);

        foreach (PackageSource source in new[] { fromSeekable, fromSequence, copied })
        {
            Assert.AreEqual(0, source.Length);
            using Stream view = source.OpenRead();
            Assert.AreEqual(0, view.Read(new byte[10]));
        }
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void LoadIntoMemory_WhenTheStreamFails_GivesTheMemoryBack()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path), out _);

        Assert.Throws<IOException>(() => PackageSource.Open(new FailingStream(Bytes(200_000), failAfter: 50_000, seekable: false), SourceAccess.LoadIntoMemory, store));
        Assert.Throws<IOException>(() => PackageSource.Open(new FailingStream(Bytes(200_000), failAfter: 50_000, seekable: true), SourceAccess.LoadIntoMemory, store));

        Assert.AreEqual(0, store.MemoryBytes);
    }

    // ---- The views ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void OpenRead_GivesIndependentSeekableViewsAndDisposingOneLeavesTheSourceOpen()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(10_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.Path), out _);
        using var source = PackageSource.Open(path, SourceAccess.KeepOpen, store);

        Stream first = source.OpenRead();
        using Stream second = source.OpenRead();
        first.Position = 9_990;
        byte[] tail = new byte[100];
        int tailRead = first.Read(tail, 0, tail.Length);
        second.Seek(-5, SeekOrigin.End);
        byte[] end = new byte[5];
        second.ReadExactly(end);
        first.Dispose();

        Assert.IsFalse(first.CanRead);
        Assert.Throws<ObjectDisposedException>(() => first.Read(tail, 0, 1));
        Assert.AreEqual(10, tailRead);
        CollectionAssert.AreEqual(content[9_990..], tail[..10]);
        CollectionAssert.AreEqual(content[^5..], end);
        Assert.IsFalse(source.IsDisposed);
        using Stream third = source.OpenRead();
        Assert.AreEqual(0, third.Position);
        Assert.IsTrue(third.CanSeek);
        Assert.IsFalse(third.CanWrite);
        Assert.Throws<NotSupportedException>(() => third.Write([1], 0, 1));
        Assert.Throws<IOException>(() => third.Seek(-1, SeekOrigin.Begin));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Read_AfterDispose_Throws()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(1_000));
        using BlobStore store = NewStore(Options(temp.Path), out _);
        var source = PackageSource.Open(path, SourceAccess.KeepOpen, store);
        Stream view = source.OpenRead();

        source.Dispose();

        Assert.Throws<ObjectDisposedException>(() => view.Read(new byte[10], 0, 10));
        Assert.Throws<ObjectDisposedException>(source.OpenRead);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Read_FromSeveralThreads_ReturnsConsistentData()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(400_000);
        using BlobStore store = NewStore(Options(temp.Path), out _);
        using MemoryStream original = new(content);
        using var source = PackageSource.Open(original, SourceAccess.KeepOpen, store);

        Parallel.For(0, 8, thread =>
        {
            for (int round = 0; round < 20; round++)
            {
                int offset = ((thread * 37_000) + (round * 1_013)) % 300_000;
                using Stream view = source.OpenRead();
                view.Position = offset;
                byte[] chunk = new byte[10_000];
                view.ReadExactly(chunk);
                CollectionAssert.AreEqual(content[offset..(offset + 10_000)], chunk);
            }
        });
    }

    // ---- Arguments ----

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Open_InvalidArguments_Throw()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.Path), out _);
        using MemoryStream stream = new();

        Assert.Throws<ArgumentNullException>(() => PackageSource.Open((string)null!, SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentException>(() => PackageSource.Open(" ", SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentNullException>(() => PackageSource.Open((Stream)null!, SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentNullException>(() => PackageSource.Open(stream, SourceAccess.KeepOpen, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => PackageSource.Open(stream, (SourceAccess)7, store));
        Assert.Throws<ArgumentException>(() => PackageSource.Open(new WriteOnlyStream(), SourceAccess.KeepOpen, store));
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Open_OnADisposedStore_Throws()
    {
        using TestTempDirectory temp = new();
        BlobStore store = NewStore(Options(temp.Path), out _);
        store.Dispose();

        Assert.Throws<ObjectDisposedException>(() => PackageSource.Open(new MemoryStream(Bytes(10)), SourceAccess.LoadIntoMemory, store));
        Assert.Throws<ObjectDisposedException>(() => PackageSource.Open(new MemoryStream(Bytes(10)), SourceAccess.CopyToTemp, store));
    }

    private static BlobBackingKind GetKind(BlobStore store, BlobId id)
    {
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        return kind;
    }

    private sealed class NonSeekableStream : Stream
    {
        private readonly MemoryStream _inner;

        public NonSeekableStream(byte[] data)
        {
            _inner = new MemoryStream(data);
        }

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
            // Hand out small pieces, as network and decompression streams do.
            return _inner.Read(buffer, offset, Math.Min(count, 30_000));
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

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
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
}
