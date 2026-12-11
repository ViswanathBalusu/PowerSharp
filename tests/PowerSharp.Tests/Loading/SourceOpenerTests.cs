// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of <see cref="SourceOpener"/> and <see cref="DocumentSource"/> (T05.05.01, spec 05 section 3.6, FR-DIA-290, FR-DIA-292,
/// FR-DIA-294): what each <see cref="SourceAccess"/> mode holds for a path, a seekable stream and a non-seekable stream, when the
/// original is released, that a stream of the caller is never disposed, and that a failed open leaves nothing behind.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SourceOpenerTests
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

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink));
    }

    private static string[] TemporaryFiles(string directory)
    {
        return Directory.GetFiles(directory);
    }

    // ---- KeepOpen, path ----

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void KeepOpen_Path_HoldsTheFileOpenForSharedReadingAndReadsItOnDemand()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(120_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out CollectingDiagnosticsSink sink);

        using DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store);

        Assert.AreEqual(SourceAccess.KeepOpen, source.Access);
        Assert.AreEqual(SourceAccess.KeepOpen, source.RequestedAccess);
        Assert.IsFalse(source.IsOriginalReleased);
        Assert.IsTrue(source.IsFile);
        Assert.AreEqual(content.Length, source.Length);
        using (Stream first = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(first));
        }

        // Other readers are welcome: the share mode is FileShare.Read.
        using (FileStream other = new(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.AreEqual(content.Length, other.Length);
        }

        Assert.IsEmpty(Codes(sink));
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void KeepOpen_Path_OnWindows_RefusesAWriteAndADeleteByAnotherHandle()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Mandatory sharing modes exist on Windows only; the file is opened with FileShare.Read everywhere, but other systems enforce it only advisorily.");
        }

        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(1000));
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);

        using (DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store))
        {
            Assert.Throws<IOException>(() => File.OpenWrite(path).Dispose());
            Assert.Throws<IOException>(() => File.Delete(path));
            Assert.Throws<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite).Dispose());
            Assert.IsFalse(source.IsDisposed);
        }

        // Disposing the source releases the file.
        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void KeepOpen_Path_AfterDispose_ReleasesTheFileAndFailsReads()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(1000));
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store);
        Stream view = source.OpenRead();

        source.Dispose();
        source.Dispose();

        Assert.IsTrue(source.IsDisposed);
        File.Delete(path);
        Assert.Throws<ObjectDisposedException>(() => source.OpenRead());
        Assert.Throws<ObjectDisposedException>(() => view.ReadByte());
        view.Dispose();
    }

    // ---- CopyToTemp, path ----

    [TestMethod]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-294")]
    public void CopyToTemp_Path_ReleasesTheOriginalBeforeReturningAndReportsPs0550()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        byte[] content = Bytes(150_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temporaryDirectory), out CollectingDiagnosticsSink sink);

        DocumentSource source = SourceOpener.Open(path, SourceAccess.CopyToTemp, store);

        // The original is free at once: it can be changed and deleted while the source is in use.
        File.WriteAllBytes(path, [1, 2, 3]);
        File.Delete(path);
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        Assert.IsTrue(source.IsOriginalReleased);
        Assert.AreEqual(content.Length, source.Length);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        Assert.HasCount(1, TemporaryFiles(temporaryDirectory));
        Assert.AreEqual(0, store.MemoryBytes);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0550", diagnostic.Code.Value);
        Assert.AreEqual("150000", diagnostic.Arguments.Single(static argument => argument.Key == "bytes").Value);

        source.Dispose();
        Assert.IsEmpty(TemporaryFiles(temporaryDirectory), "The temporary copy is deleted with the source.");
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void CopyToTemp_Path_WithoutTemporaryFiles_FailsWithPs0552AndReleasesTheOriginal()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(5000));
        using BlobStore store = NewStore(Options(temp.GetPath("tmp"), allowFiles: false), out CollectingDiagnosticsSink sink);

        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => SourceOpener.Open(path, SourceAccess.CopyToTemp, store));

        Assert.AreEqual("PS0552", exception.Code.Value);
        AssertCodes(sink, "PS0552");
        File.Delete(path);
    }

    // ---- LoadIntoMemory, path ----

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void LoadIntoMemory_Path_ReadsTheFileWithinTheBudgetAndReleasesIt()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(60_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out CollectingDiagnosticsSink sink);

        DocumentSource source = SourceOpener.Open(path, SourceAccess.LoadIntoMemory, store);
        File.Delete(path);

        Assert.AreEqual(SourceAccess.LoadIntoMemory, source.Access);
        Assert.IsTrue(source.IsOriginalReleased);
        Assert.AreEqual(content.Length, store.MemoryBytes, "The bytes count against the memory budget.");
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        Assert.IsEmpty(Codes(sink));
        source.Dispose();
        Assert.AreEqual(0, store.MemoryBytes, "The reservation is given back.");
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void LoadIntoMemory_Path_OverTheBudget_FailsWithPs0511AndReleasesTheFile()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(50_000));
        using BlobStore store = NewStore(Options(temp.GetPath("tmp"), maxInMemory: 10_000), out CollectingDiagnosticsSink sink);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => SourceOpener.Open(path, SourceAccess.LoadIntoMemory, store));

        Assert.AreEqual("PS0511", exception.Code.Value);
        AssertCodes(sink, "PS0511");
        Assert.AreEqual(0, store.MemoryBytes);
        File.Delete(path);
    }

    // ---- Streams: the caller keeps ownership ----

    [TestMethod]
    [Requirement("FR-DIA-292")]
    public void KeepOpen_SeekableStream_IsReadWhereItIsAndStaysOpenAfterDispose()
    {
        byte[] content = Bytes(80_000);
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out CollectingDiagnosticsSink sink);
        using MemoryStream caller = new(content);

        DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store);

        Assert.AreEqual(SourceAccess.KeepOpen, source.Access);
        Assert.IsFalse(source.IsOriginalReleased);
        Assert.IsFalse(source.IsFile);
        Assert.IsNull(source.FileName);
        Assert.AreEqual(content.Length, source.Length);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        source.Dispose();

        Assert.IsTrue(caller.CanRead, "A stream of the caller is never disposed.");
        caller.Position = 0;
        Assert.AreEqual(content[0], caller.ReadByte());
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-DIA-292")]
    public void KeepOpen_SeekableStream_StartsAtTheCurrentPosition()
    {
        byte[] content = Bytes(1000);
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        using MemoryStream caller = new(content) { Position = 100 };

        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store);

        Assert.AreEqual(900, source.Length);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content[100..], ReadAll(view));
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-292")]
    [Requirement("FR-DIA-294")]
    public void CopyToTemp_SeekableStream_LetsTheCallerDisposeItAtOnce()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        byte[] content = Bytes(90_000);
        using BlobStore store = NewStore(Options(temporaryDirectory), out CollectingDiagnosticsSink sink);
        MemoryStream caller = new(content);

        DocumentSource source = SourceOpener.Open(caller, SourceAccess.CopyToTemp, store);
        Assert.IsTrue(caller.CanRead, "The source never disposes the stream, even when it has copied it.");
        caller.Dispose();

        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        Assert.IsTrue(source.IsOriginalReleased);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        AssertCodes(sink, "PS0550");
        source.Dispose();
        Assert.IsEmpty(TemporaryFiles(temporaryDirectory));
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-292")]
    public void LoadIntoMemory_SeekableStream_LetsTheCallerDisposeItAtOnce()
    {
        byte[] content = Bytes(30_000);
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        MemoryStream caller = new(content);

        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.LoadIntoMemory, store);
        Assert.IsTrue(caller.CanRead);
        caller.Dispose();

        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        Assert.AreEqual(content.Length, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-291")]
    public void KeepOpen_NonSeekableStream_IsSpooledToATemporaryFileAndReportsPs0551()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        byte[] content = Bytes(70_000);
        using BlobStore store = NewStore(Options(temporaryDirectory), out CollectingDiagnosticsSink sink);
        using Stream caller = TestStreams.NonSeekable(new MemoryStream(content));

        DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store);

        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access, "A non-seekable stream cannot be read on demand.");
        Assert.AreEqual(SourceAccess.KeepOpen, source.RequestedAccess);
        Assert.IsTrue(source.IsOriginalReleased);
        Assert.IsTrue(caller.CanRead);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        AssertCodes(sink, "PS0551");
        source.Dispose();
        Assert.IsEmpty(TemporaryFiles(temporaryDirectory));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void KeepOpen_NonSeekableStream_WithoutTemporaryFiles_IsSpooledIntoMemory()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(40_000);
        using BlobStore store = NewStore(Options(temp.GetPath("tmp"), allowFiles: false), out CollectingDiagnosticsSink sink);
        using Stream caller = TestStreams.NonSeekable(new MemoryStream(content));

        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store);

        Assert.AreEqual(SourceAccess.LoadIntoMemory, source.Access);
        Assert.AreEqual(content.Length, store.MemoryBytes);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        AssertCodes(sink, "PS0551");
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-292")]
    public void KeepOpen_NonSeekableStream_WhenNothingFits_FailsWithPs0552AndKeepsTheCallersStream()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.GetPath("tmp"), maxInMemory: 1000, allowFiles: false), out CollectingDiagnosticsSink sink);
        using Stream caller = TestStreams.NonSeekable(new MemoryStream(Bytes(50_000)));

        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => SourceOpener.Open(caller, SourceAccess.KeepOpen, store));

        Assert.AreEqual("PS0552", exception.Code.Value);
        AssertCodes(sink, "PS0552");
        Assert.IsTrue(caller.CanRead, "The failed open does not dispose the caller's stream.");
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void LoadIntoMemory_NonSeekableStream_ReadsItWithinTheBudget()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(45_000);
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out CollectingDiagnosticsSink sink);
        using Stream caller = TestStreams.NonSeekable(new MemoryStream(content));

        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.LoadIntoMemory, store);

        Assert.AreEqual(SourceAccess.LoadIntoMemory, source.Access);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        Assert.IsEmpty(Codes(sink), "Reading a stream that was asked to be loaded into memory is not spooling.");
    }

    [TestMethod]
    [Requirement("FR-DIA-292")]
    public void FailedOpens_LeaveNoTemporaryFileAndKeepTheCallersStream()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        using BlobStore store = NewStore(Options(temporaryDirectory), out _);
        using Stream caller = TestStreams.FailAfter(new MemoryStream(Bytes(200_000)), 100_000);

        Assert.Throws<IOException>(() => SourceOpener.Open(caller, SourceAccess.CopyToTemp, store));

        Assert.IsTrue(caller.CanRead);
        Assert.IsEmpty(TemporaryFiles(temporaryDirectory));
    }

    // ---- LoadOptions, cancellation and arguments ----

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void Open_WithLoadOptions_UsesTheSourceAccessOfTheOptions()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        string path = temp.WriteAllBytes("deck.pptx", Bytes(2000));
        using BlobStore store = NewStore(Options(temporaryDirectory), out _);

        using (DocumentSource copied = SourceOpener.Open(path, new LoadOptions { SourceAccess = SourceAccess.CopyToTemp }, store))
        {
            Assert.AreEqual(SourceAccess.CopyToTemp, copied.Access);
        }

        using DocumentSource kept = SourceOpener.Open(path, new LoadOptions(), store);
        Assert.AreEqual(SourceAccess.KeepOpen, kept.Access, "KeepOpen is the default.");

        using MemoryStream stream = new(Bytes(10));
        using DocumentSource inMemory = SourceOpener.Open(stream, new LoadOptions { SourceAccess = SourceAccess.LoadIntoMemory }, store);
        Assert.AreEqual(SourceAccess.LoadIntoMemory, inMemory.Access);
    }

    [TestMethod]
    [Requirement("FR-DIA-294")]
    public void Open_Canceled_LeavesNothingBehindAndKeepsTheOriginalFree()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        string path = temp.WriteAllBytes("deck.pptx", Bytes(300_000));
        using BlobStore store = NewStore(Options(temporaryDirectory), out _);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => SourceOpener.Open(path, SourceAccess.KeepOpen, store, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => SourceOpener.Open(path, SourceAccess.CopyToTemp, store, cancellation.Token));
        using MemoryStream stream = new(Bytes(10));
        Assert.Throws<OperationCanceledException>(() => SourceOpener.Open(stream, SourceAccess.LoadIntoMemory, store, cancellation.Token));

        File.Delete(path);
        Assert.IsEmpty(TemporaryFiles(temporaryDirectory));
    }

    [TestMethod]
    [Requirement("FR-DIA-294")]
    public void Open_CanceledWhileCopying_DeletesThePartialCopy()
    {
        using TestTempDirectory temp = new();
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        using BlobStore store = NewStore(Options(temporaryDirectory), out _);
        using CancellationTokenSource cancellation = new();
        using Stream caller = new CancelingStream(new MemoryStream(Bytes(500_000)), cancellation, afterReads: 2);

        Assert.Throws<OperationCanceledException>(() => SourceOpener.Open(caller, SourceAccess.CopyToTemp, store, cancellation.Token));

        Assert.IsTrue(caller.CanRead);
        Assert.IsEmpty(TemporaryFiles(temporaryDirectory));
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void Open_WithInvalidArguments_Throws()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        using MemoryStream stream = new(Bytes(10));
        using WriteOnlyStream writeOnly = new();

        Assert.Throws<ArgumentNullException>(() => SourceOpener.Open((string)null!, SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentException>(() => SourceOpener.Open(string.Empty, SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentException>(() => SourceOpener.Open("  ", SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentNullException>(() => SourceOpener.Open((Stream)null!, SourceAccess.KeepOpen, store));
        Assert.Throws<ArgumentNullException>(() => SourceOpener.Open(stream, SourceAccess.KeepOpen, null!));
        Assert.Throws<ArgumentNullException>(() => SourceOpener.Open("deck.pptx", SourceAccess.KeepOpen, null!));
        Assert.Throws<ArgumentNullException>(() => SourceOpener.Open(stream, (LoadOptions)null!, store));
        Assert.Throws<ArgumentNullException>(() => SourceOpener.Open("deck.pptx", (LoadOptions)null!, store));
        Assert.Throws<ArgumentOutOfRangeException>(() => SourceOpener.Open(stream, (SourceAccess)7, store));
        Assert.Throws<ArgumentOutOfRangeException>(() => SourceOpener.Open("deck.pptx", (SourceAccess)7, store));
        Assert.Throws<ArgumentException>(() => SourceOpener.Open(writeOnly, SourceAccess.KeepOpen, store));
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void Open_OnADisposedStore_ThrowsForEveryMode()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(100));
        BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        store.Dispose();

        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            Assert.Throws<ObjectDisposedException>(() => SourceOpener.Open(path, access, store));
            Assert.Throws<ObjectDisposedException>(() => SourceOpener.Open(new MemoryStream(Bytes(10)), access, store));
        }

        File.Delete(path);
    }

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void Open_MissingFile_ThrowsFileNotFoundForEveryMode()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        string missing = temp.GetPath("none.pptx");

        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            Assert.Throws<FileNotFoundException>(() => SourceOpener.Open(missing, access, store));
        }
    }

    // ---- DocumentSource ----

    [TestMethod]
    [Requirement("FR-DIA-290")]
    public void FileName_IsTheNameWithoutTheDirectory()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes(Path.Combine("secret-folder", "Quarterly Deck.pptx"), Bytes(10));
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);

        using DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store);

        Assert.AreEqual("Quarterly Deck.pptx", source.FileName);
        Assert.AreSame(store, source.Blobs);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_RegistersARangeThatIsReadOnDemandFromTheSource()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(100_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        using DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store);

        BlobId id = source.AddRange(1000, 5000);

        Assert.AreEqual(BlobId.Compute(content.AsSpan(1000, 5000)), id);
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual(0, store.MemoryBytes, "A range takes no memory.");
        using Stream blob = store.Get(id).OpenRead();
        CollectionAssert.AreEqual(content[1000..6000], ReadAll(blob));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_WithAKnownId_ReadsNothingNow()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(20_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        string temporaryDirectory = temp.GetPath("tmp");
        Directory.CreateDirectory(temporaryDirectory);
        using BlobStore store = NewStore(Options(temporaryDirectory), out _);
        using DocumentSource source = SourceOpener.Open(path, SourceAccess.CopyToTemp, store);
        var id = BlobId.Compute(content.AsSpan(100, 200));

        Assert.AreEqual(id, source.AddRange(id, 100, 200));

        using Stream blob = store.Get(id).OpenRead();
        CollectionAssert.AreEqual(content[100..300], ReadAll(blob));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void AddRange_OutsideTheDocumentOrOnADisposedSource_Throws()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(1000));
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store);

        Assert.Throws<ArgumentOutOfRangeException>(() => source.AddRange(-1, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.AddRange(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.AddRange(995, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => source.AddRange(1001, 0));
        Assert.AreEqual(0, store.Count);
        _ = source.AddRange(1000, 0);

        source.Dispose();
        Assert.Throws<ObjectDisposedException>(() => source.AddRange(0, 10));
    }

    [TestMethod]
    [Requirement("FR-DIA-292")]
    public void OpenRead_GivesIndependentViewsAndDisposingOneLeavesTheSourceOpen()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(5000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using BlobStore store = NewStore(Options(temp.GetPath("tmp")), out _);
        using DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store);

        Stream first = source.OpenRead();
        using Stream second = source.OpenRead();
        first.Position = 4000;
        first.Dispose();

        Assert.AreEqual(0, second.Position);
        CollectionAssert.AreEqual(content, ReadAll(second));
        Assert.IsFalse(source.IsDisposed);
    }

    private sealed class CancelingStream(Stream inner, CancellationTokenSource cancellation, int afterReads) : Stream
    {
        private int _reads;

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
            if (++_reads == afterReads)
            {
                cancellation.Cancel();
            }

            return inner.Read(buffer, offset, Math.Min(count, 20_000));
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
}
