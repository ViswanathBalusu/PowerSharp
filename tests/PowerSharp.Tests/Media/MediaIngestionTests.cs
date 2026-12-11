// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

/// <summary>
/// Tests of <see cref="MediaIngestion"/> and <see cref="StreamAccess"/> (T05.05.04, spec 05 section 3.6, FR-DIA-295, FR-DIA-296):
/// <c>CopyAndRelease</c> reads the stream into the blob store before the call returns, <c>KeepOpen</c> registers a lazy blob over a
/// seekable stream and refuses any other, and a kept stream whose length changed fails the read with PS0553.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MediaIngestionTests
{
    private static byte[] Bytes(int length, int seed = 11)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static MemoryStream Growable(byte[] content)
    {
        MemoryStream stream = new();
        stream.Write(content);
        stream.Position = 0;
        return stream;
    }

    private static byte[] ReadAll(Stream stream)
    {
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static byte[] Read(BlobStore store, BlobId id)
    {
        using Stream view = store.Get(id).OpenRead();
        return ReadAll(view);
    }

    private static BlobStore NewStore(TestTempDirectory temp, out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter)
    {
        sink = new CollectingDiagnosticsSink();
        reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
        string directory = temp.GetPath("tmp");
        Directory.CreateDirectory(directory);
        return new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = 5_000_000, TemporaryDirectory = directory }, reporter);
    }

    // ---- The enum ----

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void StreamAccess_HasTheTwoValuesOfTheSpec_CopyAndReleaseFirst()
    {
        StreamAccess[] values = Enum.GetValues<StreamAccess>();
        Assert.HasCount(2, values);
        Assert.AreEqual(StreamAccess.CopyAndRelease, values[0]);
        Assert.AreEqual(StreamAccess.KeepOpen, values[1]);
        Assert.AreEqual(0, (int)StreamAccess.CopyAndRelease, "CopyAndRelease is the default.");
    }

    // ---- CopyAndRelease ----

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void CopyAndRelease_ReadsTheStreamFullyBeforeReturning_SoTheCallerMayDisposeIt()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(120_000);
        MemoryStream caller = new(content);

        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.CopyAndRelease);

        Assert.AreEqual(content.Length, caller.Position, "The stream was read to its end.");
        caller.Dispose();
        CollectionAssert.AreEqual(content, Read(store, id));
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreNotEqual(BlobBackingKind.PackageRange, kind, "The content is held by the store, not read from the stream.");
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void CopyAndRelease_AcceptsAStreamThatCannotSeek_FromItsCurrentPosition_AndDoesNotDisposeIt()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(50_000);
        using MemoryStream inner = new(content) { Position = 1_000 };
        Stream caller = TestStreams.Slow(TestStreams.NonSeekable(inner), 4_096);

        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.CopyAndRelease);

        CollectionAssert.AreEqual(content[1_000..], Read(store, id));
        Assert.IsTrue(inner.CanRead, "The library never disposes a stream of the caller.");
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void CopyAndRelease_ContentThatTheStoreHasAlreadyKeepsItsId()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(10_000);

        BlobId first = MediaIngestion.Ingest(store, new MemoryStream(content), StreamAccess.CopyAndRelease);
        BlobId second = MediaIngestion.Ingest(store, new MemoryStream(content), StreamAccess.CopyAndRelease);

        Assert.AreEqual(first, second);
        Assert.AreEqual(1, store.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void CopyAndRelease_WithACancelledToken_ThrowsAndStoresNothing()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => MediaIngestion.Ingest(store, new MemoryStream(Bytes(10_000)), StreamAccess.CopyAndRelease, cancellationToken: cancellation.Token));

        Assert.AreEqual(0, store.Count);
    }

    // ---- KeepOpen ----

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void KeepOpen_WithAStreamThatCannotSeek_IsRefusedWithArgumentException_AndStoresNothing()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out CollectingDiagnosticsSink sink, out _);
        using MemoryStream inner = new(Bytes(1_000));

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => MediaIngestion.Ingest(store, TestStreams.NonSeekable(inner), StreamAccess.KeepOpen));

        Assert.AreEqual("stream", exception.ParamName);
        Assert.AreEqual(0, store.Count);
        Assert.AreEqual(0, inner.Position, "Nothing was read.");
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void KeepOpen_RegistersALazyBlob_ThatReadsTheCallersStreamWhenItsContentIsNeeded()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out CollectingDiagnosticsSink sink, out _);
        byte[] content = Bytes(300_000);
        using MemoryStream caller = new(content);

        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen);

        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual(0, store.MemoryBytes, "A lazy blob takes no memory.");
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.AreEqual(BlobId.Compute(content), id);
        long afterRegistering = store.Metrics.GetBytesRead(BlobBackingKind.PackageRange);
        Assert.AreEqual(content.Length, afterRegistering, "Registering reads the range once, to compute its id.");

        // The save: the bytes come from the stream of the caller now.
        CollectionAssert.AreEqual(content, Read(store, id));
        Assert.AreEqual(afterRegistering + content.Length, store.Metrics.GetBytesRead(BlobBackingKind.PackageRange));
        CollectionAssert.AreEqual(content, Read(store, id));
        Assert.IsTrue(caller.CanRead, "The stream of the caller stays open and is not disposed.");
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void KeepOpen_ReadsTheContentThatTheStreamHasAtReadTime()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(20_000);
        using MemoryStream caller = new(content.ToArray());
        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen);

        // Same length: the caller broke the contract of an unchanged stream, which no length check can see; the read is the proof that the
        // bytes are not copied at registration.
        caller.Position = 5;
        caller.WriteByte((byte)(content[5] ^ 0xFF));

        byte[] later = Read(store, id);
        Assert.AreEqual((byte)(content[5] ^ 0xFF), later[5]);
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void KeepOpen_BeginsAtTheCurrentPosition_AndIsIndependentOfWhereTheCallerLeftTheStream()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(8_000);
        using MemoryStream caller = new(content) { Position = 1_500 };

        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen);
        caller.Position = 7_777;

        CollectionAssert.AreEqual(content[1_500..], Read(store, id));
        Assert.AreEqual(BlobId.Compute(content.AsSpan(1_500)), id);
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void KeepOpen_ABlobAndACopyOfTheSameContentShareOneId()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(9_000);

        BlobId lazy = MediaIngestion.Ingest(store, new MemoryStream(content), StreamAccess.KeepOpen);
        BlobId copy = MediaIngestion.Ingest(store, new MemoryStream(content), StreamAccess.CopyAndRelease);

        Assert.AreEqual(lazy, copy);
        Assert.AreEqual(1, store.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void KeepOpen_ConcurrentReadsOfOneStreamAreSerialised()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        byte[] content = Bytes(400_000);
        using MemoryStream caller = new(content);
        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen);
        int failures = 0;

        Parallel.For(0, 40, _ =>
        {
            if (!Read(store, id).AsSpan().SequenceEqual(content))
            {
                Interlocked.Increment(ref failures);
            }
        });

        Assert.AreEqual(0, failures);
    }

    [TestMethod]
    [Requirement("FR-DIA-296")]
    public void KeepOpen_TruncatedAfterRegistering_FailsTheNextReadWithPs0553()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using MemoryStream caller = new(Bytes(100_000));
        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen, reporter);

        caller.SetLength(40_000);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => Read(store, id));
        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.AreEqual("PS0553", sink.Diagnostics.Single().Code.Value);
        Assert.Contains("media stream", exception.Message);
        Assert.IsTrue(caller.CanRead, "A failed read does not dispose the stream.");
    }

    [TestMethod]
    [Requirement("FR-DIA-296")]
    public void KeepOpen_AppendedToAfterRegistering_FailsTheNextRead()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out DiagnosticsReporter reporter);
        using MemoryStream caller = Growable(Bytes(10_000));
        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen, reporter);
        caller.Seek(0, SeekOrigin.End);
        caller.Write(Bytes(10));

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => Read(store, id));

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DIA-296")]
    public void KeepOpen_TheLengthChangesWhileTheIdIsComputed_FailsRegistration()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using MemoryStream inner = new(Bytes(500_000));
        Stream caller = TestStreams.LengthChanging(inner, 500_000, 499_000, changeAfterReads: 1);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(
            () => MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen, reporter));

        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.AreEqual("PS0553", sink.Diagnostics.Single().Code.Value);
        Assert.AreEqual(0, store.Count, "A source that changed leaves no blob behind.");
        Assert.IsTrue(inner.CanRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-296")]
    public void KeepOpen_TheCallerDisposedTheStream_FailsTheReadWithPs0553()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out DiagnosticsReporter reporter);
        MemoryStream caller = new(Bytes(5_000));
        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen, reporter);
        caller.Dispose();

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => Read(store, id));

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DIA-296")]
    public void KeepOpen_WithoutAReporter_StillFailsWithPs0553()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out CollectingDiagnosticsSink sink, out _);
        using MemoryStream caller = new(Bytes(5_000));
        BlobId id = MediaIngestion.Ingest(store, caller, StreamAccess.KeepOpen);
        caller.SetLength(10);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => Read(store, id));

        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.IsEmpty(sink.Diagnostics, "Without a reporter the failure reaches no sink.");
    }

    // ---- Arguments ----

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void Ingest_ChecksItsArguments()
    {
        using TestTempDirectory temp = new();
        using BlobStore store = NewStore(temp, out _, out _);
        MemoryStream unreadable = new();
        unreadable.Dispose();

        Assert.Throws<ArgumentNullException>(() => MediaIngestion.Ingest(null!, new MemoryStream(), StreamAccess.CopyAndRelease));
        Assert.Throws<ArgumentNullException>(() => MediaIngestion.Ingest(store, null!, StreamAccess.CopyAndRelease));
        Assert.Throws<ArgumentOutOfRangeException>(() => MediaIngestion.Ingest(store, new MemoryStream(), (StreamAccess)7));
        Assert.Throws<ArgumentException>(() => MediaIngestion.Ingest(store, unreadable, StreamAccess.CopyAndRelease));
        Assert.Throws<ArgumentException>(() => MediaIngestion.Ingest(store, unreadable, StreamAccess.KeepOpen));
    }

    [TestMethod]
    [Requirement("FR-DIA-295")]
    public void Ingest_IntoADisposedStore_Throws()
    {
        using TestTempDirectory temp = new();
        BlobStore store = NewStore(temp, out _, out _);
        store.Dispose();

        Assert.Throws<ObjectDisposedException>(() => MediaIngestion.Ingest(store, new MemoryStream(Bytes(10)), StreamAccess.KeepOpen));
        Assert.Throws<ObjectDisposedException>(() => MediaIngestion.Ingest(store, new MemoryStream(Bytes(10)), StreamAccess.CopyAndRelease));
    }
}
