// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// The source-access test matrix at the level of the loader (T05.05.05, TR-DIA-011, spec 05 section 3.6, FR-DIA-290 to FR-DIA-296):
/// every <see cref="SourceAccess"/> mode against every kind of input (a path, a seekable stream, an in-memory stream and a non-seekable
/// stream), driven through <see cref="SourceOpener"/>, <see cref="DocumentSource"/>, <see cref="SourceGuard"/> and
/// <see cref="MediaIngestion"/>. It is the companion of <c>SourceAccessMatrixTests</c> in <c>PowerSharp.Integration.Tests</c>, which
/// runs the load, save and dispose life of a deck through the public surface; the cells here are the ones that need the loader: the
/// operation budget (<c>MaxInputBytes</c>, the checkpoints), the detection of a source that changed (PS0553), a caller stream that
/// was disposed, and the lazy media streams of <see cref="StreamAccess"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DIA-011")]
public sealed class SourceAccessMatrixLoaderTests
{
    private const int ContentLength = 150_000;
    private const long AmpleMemory = 64L * 1024 * 1024;
    private const long TinyMemory = 10_000;
    private const int ChunkLength = 16_384;

    public enum Kind
    {
        Path,
        SeekableStream,
        MemoryStream,
        NonSeekableStream,
    }

    // ---- Matrix data ----

    private static readonly SourceAccess[] s_accesses = [SourceAccess.KeepOpen, SourceAccess.CopyToTemp, SourceAccess.LoadIntoMemory];

    private static readonly Kind[] s_kinds = [Kind.Path, Kind.SeekableStream, Kind.MemoryStream, Kind.NonSeekableStream];

    public static IEnumerable<object[]> Cells()
    {
        foreach (SourceAccess access in s_accesses)
        {
            foreach (Kind kind in s_kinds)
            {
                yield return [access, kind];
            }
        }
    }

    public static IEnumerable<object[]> CellsWithConditions()
    {
        foreach (object[] cell in Cells())
        {
            foreach (bool allowTemporaryFiles in new[] { true, false })
            {
                foreach (bool ampleMemory in new[] { true, false })
                {
                    yield return [cell[0], cell[1], allowTemporaryFiles, ampleMemory];
                }
            }
        }
    }

    /// <summary>The cells where the loader keeps the original in use, and so guards it: <c>KeepOpen</c> of a path or a seekable stream.</summary>
    public static IEnumerable<object[]> KeptCells()
    {
        foreach (Kind kind in new[] { Kind.Path, Kind.SeekableStream, Kind.MemoryStream })
        {
            yield return [kind];
        }
    }

    /// <summary>The cells that copy the original and so release it, with every kind of input.</summary>
    public static IEnumerable<object[]> ReleasedCells()
    {
        foreach (SourceAccess access in new[] { SourceAccess.CopyToTemp, SourceAccess.LoadIntoMemory })
        {
            foreach (Kind kind in s_kinds)
            {
                yield return [access, kind];
            }
        }

        // A non-seekable stream that is asked to be kept is spooled, which releases it as well.
        yield return [SourceAccess.KeepOpen, Kind.NonSeekableStream];
    }

    public static IEnumerable<object[]> CopyingStreamCells()
    {
        foreach (object[] cell in ReleasedCells())
        {
            if ((Kind)cell[1] != Kind.Path)
            {
                yield return cell;
            }
        }
    }

    public static IEnumerable<object[]> MediaCells()
    {
        foreach (StreamAccess access in new[] { StreamAccess.CopyAndRelease, StreamAccess.KeepOpen })
        {
            foreach (Kind kind in new[] { Kind.SeekableStream, Kind.MemoryStream, Kind.NonSeekableStream })
            {
                yield return [access, kind];
            }
        }
    }

    public static string CellName(MethodInfo method, object?[]? data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string[] parts = [.. data.Select(static item => item switch
        {
            bool flag => flag ? "yes" : "no",
            _ => string.Create(CultureInfo.InvariantCulture, $"{item}"),
        })];
        return method.Name + " " + string.Join('/', parts);
    }

    // ---- The table of spec 05 section 3.6 ----

    private sealed record Expected(SourceAccess Effective, string[] Codes, string? FailureCode, Type? FailureType);

    private static Expected Opens(SourceAccess effective, params string[] codes)
    {
        return new Expected(effective, codes, FailureCode: null, FailureType: null);
    }

    private static Expected Fails(string code, Type type)
    {
        return new Expected(SourceAccess.KeepOpen, [code], code, type);
    }

    private static Expected Expect(SourceAccess access, Kind kind, bool allowTemporaryFiles, bool ampleMemory)
    {
        if (access == SourceAccess.LoadIntoMemory)
        {
            return ampleMemory ? Opens(SourceAccess.LoadIntoMemory) : Fails("PS0511", typeof(ResourceLimitExceededException));
        }

        if (kind == Kind.NonSeekableStream)
        {
            if (allowTemporaryFiles)
            {
                return Opens(SourceAccess.CopyToTemp, "PS0551");
            }

            return ampleMemory ? Opens(SourceAccess.LoadIntoMemory, "PS0551") : Fails("PS0552", typeof(PowerSharpException));
        }

        if (access == SourceAccess.KeepOpen)
        {
            return Opens(SourceAccess.KeepOpen);
        }

        return allowTemporaryFiles ? Opens(SourceAccess.CopyToTemp, "PS0550") : Fails("PS0552", typeof(PowerSharpException));
    }

    // ---- The table, through the loader ----

    [TestMethod]
    [DynamicData(nameof(CellsWithConditions), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-292")]
    [Requirement("FR-DIA-294")]
    public void Cell_OpensAsTheTableSays_AndReleasesEverythingOnDispose(SourceAccess access, Kind kind, bool allowTemporaryFiles, bool ampleMemory)
    {
        Expected expected = Expect(access, kind, allowTemporaryFiles, ampleMemory);
        using Cell cell = new(kind, allowTemporaryFiles, ampleMemory ? AmpleMemory : TinyMemory);
        using OperationScope scope = cell.NewScope();

        DocumentSource? source = null;
        Exception? failure = Capture(() => source = cell.Open(access, scope));
        if (expected.FailureCode is not null)
        {
            Assert.IsNotNull(failure, "The cell must fail with " + expected.FailureCode);
            Assert.IsInstanceOfType(failure, expected.FailureType!);
            Assert.AreEqual(expected.FailureCode, ((PowerSharpException)failure).Code.Value);
            CollectionAssert.AreEqual(expected.Codes, cell.Codes());
            cell.AssertNothingHeld("after the failed open");
            return;
        }

        Assert.IsNull(failure, "The cell must open, but failed with " + failure);
        using DocumentSource opened = source!;
        Assert.AreEqual(expected.Effective, opened.Access);
        Assert.AreEqual(access, opened.RequestedAccess);
        Assert.AreEqual(cell.Content.Length, opened.Length);
        Assert.AreEqual(kind == Kind.Path, opened.IsFile);
        Assert.AreEqual(kind == Kind.Path ? "deck.pptx" : null, opened.FileName, "A file is named without its directory.");
        bool kept = expected.Effective == SourceAccess.KeepOpen;
        Assert.AreEqual(!kept, opened.IsOriginalReleased);
        Assert.AreEqual(kept, opened.IsGuarded, "Exactly a source that is still in use is guarded.");
        CollectionAssert.AreEqual(expected.Codes, cell.Codes());
        cell.AssertResources(expected.Effective == SourceAccess.CopyToTemp ? 1 : 0, expected.Effective == SourceAccess.LoadIntoMemory ? cell.Content.Length : 0, "after open");
        cell.AssertCallerStreamUntouched("after open");

        using (Stream view = opened.OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content, ReadAll(view));
        }

        BlobId blob = opened.AddRange(1_000, 20_000);
        using (Stream view = cell.Store.Get(blob).OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content[1_000..21_000], ReadAll(view));
        }

        CollectionAssert.AreEqual(expected.Codes, cell.Codes(), "Reading raises nothing.");
        opened.Dispose();
        Assert.IsTrue(opened.IsDisposed);
        cell.AssertNothingHeld("after dispose");
        cell.AssertCallerStreamUntouched("after dispose");
    }

    // ---- Size limit ----

    [TestMethod]
    [DynamicData(nameof(Cells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-291")]
    public void Cell_OverMaxInputBytes_FailsWithPs0511AndLeavesNothingBehind(SourceAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory);
        using OperationScope scope = cell.NewScope(new ResourceLimits { MaxInputBytes = ContentLength - 1 });

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => cell.Open(access, scope).Dispose());

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual("PS0511", Assert.ContainsSingle(cell.Codes()), "The refusal is reported once.");
        cell.AssertNothingHeld("after the refused open");
        cell.AssertCallerStreamUntouched("after the refused open");
        if (kind != Kind.NonSeekableStream)
        {
            Assert.AreEqual(0, cell.ReadCalls, "A source whose length is known is refused before any byte is read.");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Cells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-291")]
    public void Cell_ExactlyMaxInputBytes_Opens(SourceAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory);
        using OperationScope scope = cell.NewScope(new ResourceLimits { MaxInputBytes = ContentLength });

        using DocumentSource source = cell.Open(access, scope);

        Assert.AreEqual(ContentLength, source.Length);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(cell.Content, ReadAll(view));
    }

    // ---- Cancellation ----

    [TestMethod]
    [DynamicData(nameof(Cells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    public void Cell_CancelledBeforeTheOpen_ThrowsForEveryMode_AndLeavesNothingBehind(SourceAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        using OperationScope scope = cell.NewScope(cancellation: cancellation.Token);

        // The loader looks at the token before it opens anything, so even a source that is only kept open is refused.
        Assert.Throws<OperationCanceledException>(() => cell.Open(access, scope));
        cell.AssertNothingHeld("after the cancelled open (scope)");
        Assert.Throws<OperationCanceledException>(() => cell.OpenWithToken(access, cancellation.Token));
        cell.AssertNothingHeld("after the cancelled open (token)");
        cell.AssertCallerStreamUntouched("after the cancelled open");
        Assert.AreEqual(0, cell.ReadCalls, "A cancelled open reads nothing.");
    }

    [TestMethod]
    [DynamicData(nameof(CopyingStreamCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-291")]
    public void Cell_CancelledDuringTheCopy_StopsAtTheNextCheckpointAndDeletesThePartialCopy(SourceAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory);
        using CancellationTokenSource cancellation = new();
        using OperationScope scope = cell.NewScope(cancellation: cancellation.Token);
        cell.AfterRead = reads =>
        {
            if (reads == 2)
            {
                cancellation.Cancel();
            }
        };

        Assert.Throws<OperationCanceledException>(() => cell.Open(access, scope).Dispose());

        Assert.AreEqual(2, cell.ReadCalls, "The copy looks at the signals of the operation before every read.");
        cell.AssertNothingHeld("after the cancelled copy");
        cell.AssertCallerStreamUntouched("after the cancelled copy");
    }

    // ---- A source that changed (FR-DIA-293) ----

    [TestMethod]
    [DynamicData(nameof(KeptCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-293")]
    public void KeepOpen_SourceTruncated_FailsEveryReadWithPs0553_AndTheReporterHearsIt(Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory, writableOriginal: true);
        using OperationScope scope = cell.NewScope();
        using DocumentSource source = cell.Open(SourceAccess.KeepOpen, scope);
        BlobId blob = source.AddRange(1_000, 20_000);
        source.OpenRead().Dispose();

        if (kind == Kind.Path && OperatingSystem.IsWindows())
        {
            // The share mode keeps every writer out, so a kept file cannot change here: the guard has nothing to catch.
            Assert.Throws<IOException>(() => File.WriteAllBytes(cell.DeckPath, cell.Content[..100]));
            Assert.Throws<IOException>(() => File.AppendAllText(cell.DeckPath, "x"));
            source.OpenRead().Dispose();
            Assert.IsEmpty(cell.Codes());
            return;
        }

        cell.Truncate(100);

        AssertModified(cell, () => source.OpenRead());
        AssertModified(cell, () => cell.Store.Get(blob).OpenRead().ReadByte());
        AssertModified(cell, () => source.AddRange(0, 10));
        cell.AssertCallerStreamUntouched("after the failed reads");
    }

    [TestMethod]
    [DynamicData(nameof(KeptCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-293")]
    public void KeepOpen_SourceAppendedTo_FailsWithPs0553(Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory, writableOriginal: true);
        using OperationScope scope = cell.NewScope();
        using DocumentSource source = cell.Open(SourceAccess.KeepOpen, scope);

        if (kind == Kind.Path && OperatingSystem.IsWindows())
        {
            Assert.Throws<IOException>(() => File.AppendAllText(cell.DeckPath, "x"));
            source.OpenRead().Dispose();
            return;
        }

        cell.Append([1, 2, 3]);

        AssertModified(cell, () => source.OpenRead());
    }

    [TestMethod]
    [DynamicData(nameof(ReleasedCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-293")]
    public void Released_SourceChangedAfterTheOpen_IsNotDetected_BecauseTheCopyIsWhatIsRead(SourceAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory, writableOriginal: true);
        using OperationScope scope = cell.NewScope();
        using DocumentSource source = cell.Open(access, scope);
        BlobId blob = source.AddRange(1_000, 20_000);
        Assert.IsTrue(source.IsOriginalReleased);
        Assert.IsFalse(source.IsGuarded);

        cell.Truncate(100);
        cell.Append([1, 2, 3]);
        cell.DeleteFile();

        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content, ReadAll(view));
        }

        using (Stream view = cell.Store.Get(blob).OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content[1_000..21_000], ReadAll(view));
        }

        Assert.IsEmpty(cell.Codes().Where(static code => code == "PS0553"));
    }

    // ---- A caller stream that was disposed ----

    [TestMethod]
    [DataRow(Kind.SeekableStream)]
    [DataRow(Kind.MemoryStream)]
    [Requirement("FR-DIA-292")]
    [Requirement("FR-DIA-293")]
    public void KeepOpen_CallerDisposesTheStreamEarly_ReadsFailWithPs0553AndDisposeStaysClean(Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory);
        using OperationScope scope = cell.NewScope();
        using DocumentSource source = cell.Open(SourceAccess.KeepOpen, scope);
        BlobId blob = source.AddRange(1_000, 20_000);

        // The caller must keep the stream until the presentation is disposed; one that does not gets a failed read that names the
        // source as changed, never other bytes, and disposing the source afterwards works.
        cell.DisposeCallerStream();

        AssertModified(cell, () => source.OpenRead());
        AssertModified(cell, () => cell.Store.Get(blob).OpenRead().ReadByte());
        source.Dispose();
        cell.AssertNothingHeld("after dispose");
    }

    [TestMethod]
    [DynamicData(nameof(CopyingStreamCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-294")]
    public void Released_CallerMayDisposeTheStreamRightAfterTheOpen(SourceAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory);
        using OperationScope scope = cell.NewScope();
        using DocumentSource source = cell.Open(access, scope);
        BlobId blob = source.AddRange(1_000, 20_000);

        cell.DisposeCallerStream();

        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content, ReadAll(view));
        }

        using (Stream view = cell.Store.Get(blob).OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content[1_000..21_000], ReadAll(view));
        }

        source.Dispose();
        cell.AssertNothingHeld("after dispose");
    }

    // ---- Media streams: StreamAccess (FR-DIA-295, FR-DIA-296) ----

    [TestMethod]
    [DynamicData(nameof(MediaCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-295")]
    public void Media_StreamAccess_CopiesOrReadsLazilyAsTheTableSays(StreamAccess access, Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, TinyMemory);

        if (access == StreamAccess.KeepOpen && kind == Kind.NonSeekableStream)
        {
            Assert.Throws<ArgumentException>(() => MediaIngestion.Ingest(cell.Store, cell.CallerStream!, access, cell.Reporter));
            cell.AssertResources(0, 0, "after the refused media stream");
            cell.AssertCallerStreamUntouched("after the refused media stream");
            Assert.AreEqual(0, cell.ReadCalls, "A refused stream is not read.");
            return;
        }

        BlobId id = MediaIngestion.Ingest(cell.Store, cell.CallerStream!, access, cell.Reporter);

        cell.AssertCallerStreamUntouched("after the ingestion");
        if (access == StreamAccess.CopyAndRelease)
        {
            // The stream is read fully before the method returns, into a temporary file here because the budget is tiny; it can go now.
            Assert.IsTrue(cell.Store.TryGetBackingKind(id, out BlobBackingKind backing));
            Assert.AreEqual(BlobBackingKind.TemporaryFile, backing);
            cell.DisposeCallerStream();
        }
        else
        {
            Assert.IsTrue(cell.Store.TryGetBackingKind(id, out BlobBackingKind backing));
            Assert.AreEqual(BlobBackingKind.PackageRange, backing, "A kept stream is read on demand.");
            Assert.AreEqual(0, cell.Store.MemoryBytes);
            cell.AssertResources(0, 0, "after a lazy registration: the blob copies nothing");
        }

        using (Stream view = cell.Store.Get(id).OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content, ReadAll(view));
        }

        cell.AssertCallerStreamUntouched("after the blob was read");
        Assert.IsEmpty(cell.Codes());
    }

    [TestMethod]
    [DataRow(Kind.SeekableStream)]
    [DataRow(Kind.MemoryStream)]
    [Requirement("FR-DIA-296")]
    public void Media_KeepOpen_StreamChangedBeforeTheRead_FailsThatReadWithPs0553(Kind kind)
    {
        using Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory, writableOriginal: true);
        BlobId id = MediaIngestion.Ingest(cell.Store, cell.CallerStream!, StreamAccess.KeepOpen, cell.Reporter);
        using (Stream view = cell.Store.Get(id).OpenRead())
        {
            CollectionAssert.AreEqual(cell.Content, ReadAll(view));
        }

        cell.Truncate(100);

        AssertModified(cell, () => cell.Store.Get(id).OpenRead().ReadByte());
        cell.AssertCallerStreamUntouched("after the failed read");
    }

    [TestMethod]
    [DataRow(Kind.SeekableStream)]
    [DataRow(Kind.MemoryStream)]
    [DataRow(Kind.NonSeekableStream)]
    [Requirement("FR-DIA-295")]
    public void Media_CopyAndRelease_CancelledOrOverBudget_LeavesNothingBehind(Kind kind)
    {
        using (Cell cell = new(kind, allowTemporaryFiles: true, AmpleMemory))
        using (CancellationTokenSource cancellation = new())
        {
            cell.AfterRead = reads =>
            {
                if (reads == 2)
                {
                    cancellation.Cancel();
                }
            };

            Assert.Throws<OperationCanceledException>(
                () => MediaIngestion.Ingest(cell.Store, cell.CallerStream!, StreamAccess.CopyAndRelease, cell.Reporter, cancellation.Token));

            cell.AssertResources(0, 0, "after the cancelled copy");
            cell.AssertCallerStreamUntouched("after the cancelled copy");
        }

        // Neither a temporary file nor enough memory: the content fits nowhere.
        using (Cell cell = new(kind, allowTemporaryFiles: false, TinyMemory))
        {
            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
                () => MediaIngestion.Ingest(cell.Store, cell.CallerStream!, StreamAccess.CopyAndRelease, cell.Reporter));

            Assert.AreEqual("PS0511", exception.Code.Value);
            cell.AssertResources(0, 0, "after the refused copy");
            cell.AssertCallerStreamUntouched("after the refused copy");
        }
    }

    // ---- Helpers ----

    private static void AssertModified(Cell cell, Action action)
    {
        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(action);
        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.AreEqual("PS0553", cell.Codes()[^1], "The diagnostic is reported before the exception is thrown.");
        Assert.DoesNotContain(cell.Temp.Path, exception.Message, "The directory of the file never reaches a message.");
    }

    private static Exception? Capture(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private static byte[] ReadAll(Stream stream)
    {
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The temporary directory, the store, the reporter and the input of one cell, and the probes that look at them.</summary>
    private sealed class Cell : IDisposable
    {
        private readonly Kind _kind;
        private readonly ProbeStream? _stream;
        private bool _callerDisposed;

        public Cell(Kind kind, bool allowTemporaryFiles, long maxInMemoryBytes, bool writableOriginal = false)
        {
            _kind = kind;
            Temp = new TestTempDirectory();
            StoreDirectory = Temp.GetPath("store");
            Directory.CreateDirectory(StoreDirectory);
            Content = new byte[ContentLength];
            new Random(2026_1211).NextBytes(Content);
            DeckPath = Temp.WriteAllBytes("deck.pptx", Content);
            Sink = new CollectingDiagnosticsSink();
            Reporter = (DiagnosticsOptions.Default with { Sink = Sink }).CreateReporter();
            Store = new BlobStore(
                new BlobStoreOptions { MaxInMemoryBytes = maxInMemoryBytes, AllowTemporaryFiles = allowTemporaryFiles, TemporaryDirectory = StoreDirectory },
                Reporter);
            if (kind != Kind.Path)
            {
                Stream inner = kind == Kind.MemoryStream
                    ? CreateMemoryStream(Content)
                    : new FileStream(DeckPath, FileMode.Open, writableOriginal ? FileAccess.ReadWrite : FileAccess.Read, FileShare.Read);
                _stream = new ProbeStream(inner, seekable: kind != Kind.NonSeekableStream, ChunkLength);
            }
        }

        public TestTempDirectory Temp { get; }

        public string StoreDirectory { get; }

        public string DeckPath { get; }

        public byte[] Content { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public BlobStore Store { get; }

        public Stream? CallerStream => _stream;

        public int ReadCalls => _stream?.ReadCalls ?? 0;

        public Action<int>? AfterRead
        {
            set => _stream!.AfterRead = value;
        }

        public OperationScope NewScope(ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            return new OperationScope(limits ?? ResourceLimits.Server, Reporter, cancellation: cancellation);
        }

        public DocumentSource Open(SourceAccess access, OperationScope scope)
        {
            return _kind == Kind.Path
                ? SourceOpener.Open(DeckPath, access, Store, scope)
                : SourceOpener.Open(_stream!, access, Store, scope);
        }

        public DocumentSource OpenWithToken(SourceAccess access, CancellationToken cancellationToken)
        {
            return _kind == Kind.Path
                ? SourceOpener.Open(DeckPath, access, Store, cancellationToken)
                : SourceOpener.Open(_stream!, access, Store, cancellationToken);
        }

        public string[] Codes()
        {
            return [.. Sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        }

        /// <summary>The caller shortens what the original holds: the file, or the stream.</summary>
        public void Truncate(int length)
        {
            switch (_kind)
            {
                case Kind.Path:
                    using (FileStream file = new(DeckPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    {
                        file.SetLength(length);
                    }

                    break;
                case Kind.NonSeekableStream:
                    break;
                default:
                    if (!_callerDisposed)
                    {
                        _stream!.Inner.SetLength(length);
                    }

                    break;
            }
        }

        public void Append(byte[] data)
        {
            switch (_kind)
            {
                case Kind.Path:
                    using (FileStream file = new(DeckPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    {
                        file.Write(data);
                    }

                    break;
                case Kind.NonSeekableStream:
                    break;
                default:
                    if (!_callerDisposed)
                    {
                        _stream!.Inner.Seek(0, SeekOrigin.End);
                        _stream.Inner.Write(data);
                    }

                    break;
            }
        }

        public void DeleteFile()
        {
            if (_kind == Kind.Path)
            {
                File.Delete(DeckPath);
            }
        }

        public void DisposeCallerStream()
        {
            _stream?.Dispose();
            _callerDisposed = true;
        }

        public void AssertResources(int temporaryFiles, long memoryBytes, string when)
        {
            Assert.AreEqual(temporaryFiles, Directory.GetFiles(StoreDirectory).Length, "Temporary files in the directory " + when);
            Assert.AreEqual(memoryBytes, Store.MemoryBytes, "Bytes held in memory " + when);
        }

        /// <summary>Checks that nothing is held: no temporary file, no memory, and the original file of a path is free.</summary>
        public void AssertNothingHeld(string when)
        {
            AssertResources(0, 0, when);
            if (_kind == Kind.Path && File.Exists(DeckPath))
            {
                try
                {
                    using FileStream probe = new(DeckPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException)
                {
                    Assert.Fail("The original file is still held " + when);
                }
            }
        }

        public void AssertCallerStreamUntouched(string when)
        {
            if (_stream is null || _callerDisposed)
            {
                return;
            }

            Assert.IsFalse(_stream.DisposeCalled, "The library disposed the caller's stream " + when);
            Assert.IsTrue(_stream.CanRead, "The caller's stream is still readable " + when);
        }

        public void Dispose()
        {
            _stream?.Dispose();
            Store.Dispose();
            Temp.Dispose();
        }

        private static MemoryStream CreateMemoryStream(byte[] content)
        {
            // Growable, so that a test can append to it.
            MemoryStream stream = new();
            stream.Write(content);
            stream.Position = 0;
            return stream;
        }
    }

    /// <summary>
    /// A stream of the caller that can pose as non-seekable, delivers a few bytes per read, counts its reads, calls a hook after each
    /// of them and records whether it was disposed.
    /// </summary>
    private sealed class ProbeStream : Stream
    {
        private readonly bool _seekable;
        private readonly int _chunk;
        private int _reads;

        public ProbeStream(Stream inner, bool seekable, int chunk)
        {
            Inner = inner;
            _seekable = seekable;
            _chunk = chunk;
        }

        public Stream Inner { get; }

        public bool DisposeCalled { get; private set; }

        public Action<int>? AfterRead { get; set; }

        public int ReadCalls => Volatile.Read(ref _reads);

        public override bool CanRead => !DisposeCalled && Inner.CanRead;

        public override bool CanSeek => !DisposeCalled && _seekable && Inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => _seekable ? Inner.Length : throw new NotSupportedException();

        public override long Position
        {
            get => _seekable ? Inner.Position : throw new NotSupportedException();
            set
            {
                if (!_seekable)
                {
                    throw new NotSupportedException();
                }

                Inner.Position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(DisposeCalled, this);
            int read = Inner.Read(buffer[..Math.Min(buffer.Length, _chunk)]);
            int reads = Interlocked.Increment(ref _reads);
            AfterRead?.Invoke(reads);
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _seekable ? Inner.Seek(offset, origin) : throw new NotSupportedException();
        }

        public override void Flush()
        {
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
                DisposeCalled = true;
                Inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
