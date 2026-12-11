// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Integration.Tests.Loading;

/// <summary>
/// The source-access test matrix (T05.05.05, TR-DIA-011, spec 05 section 3.6, FR-DIA-290 to FR-DIA-294): every
/// <see cref="SourceAccess"/> mode against every kind of input (a path, a seekable stream, an in-memory stream and a non-seekable
/// stream) under every resource condition (temporary files allowed or not, a memory budget that fits the deck or not), with the
/// outcome and the diagnostic that the spec table gives for each cell.
/// </summary>
/// <remarks>
/// <para>
/// A cell that opens is driven through the life of a loaded deck: open, load (the package is read through the source, and the whole
/// of it is registered as a lazy blob of the store), save (the blob goes to a file and to a stream, and for a path also over the
/// original), dispose the source and dispose the store. After each step the test looks at what the operating system and the library
/// show: the file handle on the original (it can be opened exclusively or not), the files in the temporary directory, the bytes that
/// the store holds, the diagnostics, and the state of the caller's stream (never disposed by the library). A cell that fails checks the
/// same things after the failure: nothing stays behind. The cells run against the public surface of the assemblies, which is
/// <see cref="PackageSource"/> and <see cref="BlobStore"/>, the pieces that the loader's <c>SourceOpener</c> delegates to.
/// </para>
/// <para>
/// Writes, size limits and the detection of a changed source (PS0553) belong to the loader and are not reachable here; the cells of
/// the companion class <c>SourceAccessMatrixLoaderTests</c> in <c>PowerSharp.Tests</c> cover them with the same modes and kinds. The
/// lock that a kept file holds is an operating-system fact on Windows only (other systems enforce share modes at most advisorily),
/// so the assertion that a kept file refuses a writer runs on Windows; the assertion that a released file is free runs everywhere.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-DIA-011")]
public sealed class SourceAccessMatrixTests
{
    private const int MediaLength = 150_000;
    private const long AmpleMemory = 64L * 1024 * 1024;
    private const long TinyMemory = 10_000;
    private const int ChunkLength = 16_384;

    private static readonly Lazy<Deck> s_synthetic = new(Deck.Synthetic, LazyThreadSafetyMode.ExecutionAndPublication);

    public enum SourceKind
    {
        Path,
        SeekableStream,
        MemoryStream,
        NonSeekableStream,
    }

    // ---- The matrix ----

    private static IEnumerable<SourceAccess> Accesses => [SourceAccess.KeepOpen, SourceAccess.CopyToTemp, SourceAccess.LoadIntoMemory];

    private static IEnumerable<SourceKind> Kinds => [SourceKind.Path, SourceKind.SeekableStream, SourceKind.MemoryStream, SourceKind.NonSeekableStream];

    public static IEnumerable<object[]> Cells()
    {
        foreach (SourceAccess access in Accesses)
        {
            foreach (SourceKind kind in Kinds)
            {
                foreach (bool allowTemp in new[] { true, false })
                {
                    foreach (bool ample in new[] { true, false })
                    {
                        yield return [access, kind, allowTemp, ample];
                    }
                }
            }
        }
    }

    public static IEnumerable<object[]> CellsWithCaller()
    {
        foreach (SourceAccess access in Accesses)
        {
            foreach (SourceKind kind in Kinds)
            {
                yield return [access, kind];
            }
        }
    }

    public static IEnumerable<object[]> StreamCells()
    {
        foreach (SourceAccess access in Accesses)
        {
            foreach (SourceKind kind in Kinds)
            {
                if (kind != SourceKind.Path)
                {
                    yield return [access, kind];
                }
            }
        }
    }

    public static IEnumerable<object[]> CopyingStreamCells()
    {
        foreach (object[] cell in StreamCells())
        {
            // A kept seekable stream is not copied: there is no copy to cancel.
            if ((SourceAccess)cell[0] != SourceAccess.KeepOpen || (SourceKind)cell[1] == SourceKind.NonSeekableStream)
            {
                yield return cell;
            }
        }
    }

    public static IEnumerable<object[]> CorpusCells()
    {
        foreach (SourceAccess access in Accesses)
        {
            foreach (SourceKind kind in new[] { SourceKind.Path, SourceKind.SeekableStream, SourceKind.NonSeekableStream })
            {
                yield return [access, kind];
            }
        }
    }

    public static string CellName(MethodInfo method, object?[]? data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string suffix = data.Length == 4
            ? string.Create(CultureInfo.InvariantCulture, $"/{((bool)data[2]! ? "temp-files" : "no-temp-files")}/{((bool)data[3]! ? "ample-memory" : "tiny-memory")}")
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{method.Name} {data[0]}/{data[1]}{suffix}");
    }

    /// <summary>The outcome that spec 05 section 3.6 and FR-DIA-291 give for a cell.</summary>
    private sealed record Expected(SourceAccess Effective, string[] Codes, string? FailureCode, Type? FailureType);

    private static Expected Opens(SourceAccess effective, params string[] codes)
    {
        return new Expected(effective, codes, FailureCode: null, FailureType: null);
    }

    private static Expected Fails(string code, Type type)
    {
        return new Expected(SourceAccess.KeepOpen, [code], code, type);
    }

    private static Expected Expect(SourceAccess access, SourceKind kind, bool allowTemporaryFiles, bool ampleMemory)
    {
        bool nonSeekable = kind == SourceKind.NonSeekableStream;
        if (access == SourceAccess.LoadIntoMemory)
        {
            // Read into memory within MaxInMemoryBytes, whatever the input is; temporary files play no part.
            return ampleMemory ? Opens(SourceAccess.LoadIntoMemory) : Fails("PS0511", typeof(ResourceLimitExceededException));
        }

        if (nonSeekable)
        {
            // KeepOpen and CopyToTemp both spool a stream that cannot be read again (FR-DIA-291): a temporary file when allowed,
            // else memory within the budget, else PS0552. PS0551 reports the spooling.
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

        // CopyToTemp of a path or a seekable stream: a temporary file (PS0550), or PS0552 when there may be none.
        return allowTemporaryFiles ? Opens(SourceAccess.CopyToTemp, "PS0550") : Fails("PS0552", typeof(PowerSharpException));
    }

    private static bool IsStream(SourceKind kind)
    {
        return kind != SourceKind.Path;
    }

    // ---- The main matrix: load, save, dispose ----

    [TestMethod]
    [DynamicData(nameof(Cells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-292")]
    [Requirement("FR-DIA-294")]
    public void Cell_LoadsSavesAndDisposes_WithTheOutcomeOfTheSpecTable(SourceAccess access, SourceKind kind, bool allowTemporaryFiles, bool ampleMemory)
    {
        RunLifecycle(s_synthetic.Value, access, kind, allowTemporaryFiles, ampleMemory);
    }

    [TestMethod]
    [DynamicData(nameof(CorpusCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    public void CorpusDeck_LoadsSavesAndDisposes_InEveryMode(SourceAccess access, SourceKind kind)
    {
        // The corpus is a cache that is filled by the corpus tool; without it the cell cannot run (the synthetic deck above does).
        CorpusFile? file = Corpus.Default.Files
            .Where(static candidate => candidate.IsCached && candidate.Format == "pptx" && candidate.Group != "hostile" && !candidate.HasTag("malformed") && candidate.Size is > 0 and <= 8_000_000)
            .OrderBy(static candidate => candidate.Size)
            .ThenBy(static candidate => candidate.Id, StringComparer.Ordinal)
            .FirstOrDefault();
        if (file is null)
        {
            Assert.Inconclusive("No pptx file of the corpus is in the cache. Fill it with: " + Corpus.FetchCommand);
        }

        byte[] content;
        using (Stream stream = file.OpenRead())
        using (MemoryStream copy = new())
        {
            stream.CopyTo(copy);
            content = copy.ToArray();
        }

        RunLifecycle(new Deck(content), access, kind, allowTemporaryFiles: true, ampleMemory: true);
    }

    private static void RunLifecycle(Deck deck, SourceAccess access, SourceKind kind, bool allowTemporaryFiles, bool ampleMemory)
    {
        Expected expected = Expect(access, kind, allowTemporaryFiles, ampleMemory);
        using Rig rig = new(deck, allowTemporaryFiles, ampleMemory ? AmpleMemory : TinyMemory);
        using Input input = rig.CreateInput(kind);
        input.AssertNothingHeld("before open");

        // Step 1: open.
        PackageSource? source = null;
        Exception? failure = Capture(() => source = input.Open(access, rig.Store, CancellationToken.None));
        if (expected.FailureCode is not null)
        {
            Assert.IsNotNull(failure, "The cell must fail with " + expected.FailureCode + ".");
            Assert.IsInstanceOfType(failure, expected.FailureType!);
            Assert.AreEqual(expected.FailureCode, ((PowerSharpException)failure).Code.Value);
            CollectionAssert.AreEqual(expected.Codes, rig.Codes(), "The failure is reported once.");
            input.AssertNothingHeld("after the failed open");
            input.AssertCallerStreamUntouched("after the failed open");
            return;
        }

        Assert.IsNull(failure, "The cell must open, but failed with " + failure);
        using PackageSource opened = source!;
        Assert.AreEqual(expected.Effective, opened.Access, "The mode in effect.");
        Assert.AreEqual(deck.Length, opened.Length);
        CollectionAssert.AreEqual(expected.Codes, rig.Codes(), "The diagnostics of the open.");
        if (expected.Codes is ["PS0550"])
        {
            Assert.AreEqual(
                deck.Length.ToString(CultureInfo.InvariantCulture),
                rig.Sink.Diagnostics.Single().Arguments.Single(static argument => argument.Key == "bytes").Value,
                "PS0550 carries the size of the temporary copy.");
        }

        int temporaryFiles = expected.Effective == SourceAccess.CopyToTemp ? 1 : 0;
        long memoryBytes = expected.Effective == SourceAccess.LoadIntoMemory ? deck.Length : 0;
        rig.AssertResources(temporaryFiles, memoryBytes, "after open");
        bool originalKept = expected.Effective == SourceAccess.KeepOpen;
        if (kind == SourceKind.Path)
        {
            rig.AssertOriginalFile(kept: originalKept, "after open");
        }

        input.AssertCallerStreamUntouched("after open");

        // A copy does not need the caller's stream any more: the caller may dispose it right away (FR-DIA-290).
        if (!originalKept && IsStream(kind))
        {
            input.MutateOriginal();
            input.DisposeCallerStream();
        }

        // Step 2: load. The package is read through the source, and registered as a lazy blob of the store.
        AssertReadsAsDeck(opened, deck, "after open");
        BlobId id = rig.Store.AddRange(opened.OpenRead, 0, opened.Length);
        Assert.IsTrue(rig.Store.TryGetBackingKind(id, out BlobBackingKind backing));
        Assert.AreEqual(BlobBackingKind.PackageRange, backing, "The whole package is a lazy range of the source, not a copy.");
        rig.AssertResources(temporaryFiles, memoryBytes, "after load: a lazy blob holds no bytes of its own");
        Assert.AreEqual(deck.Sha256, Hash(rig.Store.Get(id).OpenRead()));
        CollectionAssert.AreEqual(expected.Codes, rig.Codes(), "Loading raises nothing more.");

        // Step 3: save, to a file, to a stream and (for a path) over the original.
        string saved = rig.Temp.GetPath("out", "saved.pptx");
        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
        using (Stream blob = rig.Store.Get(id).OpenRead())
        using (FileStream output = new(saved, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            blob.CopyTo(output);
        }

        Assert.AreEqual(deck.Sha256, Hash(File.OpenRead(saved)), "The saved file is the deck.");
        using (MemoryStream memoryOutput = new())
        {
            using (Stream blob = rig.Store.Get(id).OpenRead())
            {
                blob.CopyTo(memoryOutput);
            }

            Assert.IsTrue(memoryOutput.CanWrite, "The stream that the caller saves to stays usable.");
            Assert.AreEqual(deck.Length, memoryOutput.Length);
        }

        if (kind == SourceKind.Path)
        {
            AssertSaveOverTheOriginal(rig, deck, opened, originalKept);
        }

        rig.AssertResources(temporaryFiles, memoryBytes, "after save");
        AssertReadsAsDeck(opened, deck, "after save");

        // Step 4: dispose the source.
        opened.Dispose();
        opened.Dispose();
        Assert.IsTrue(opened.IsDisposed);
        rig.AssertResources(0, 0, "after the source is disposed");
        Assert.Throws<ObjectDisposedException>(() => opened.OpenRead());
        if (kind == SourceKind.Path)
        {
            rig.AssertOriginalFile(kept: false, "after the source is disposed");
        }

        input.AssertCallerStreamUntouched("after the source is disposed");

        // Step 5: dispose the store.
        rig.Store.Dispose();
        Assert.IsTrue(rig.Store.IsDisposed);
        Assert.IsEmpty(rig.Store.CleanupFailures, "No temporary file was left behind.");
        rig.AssertDirectoryEmpty("after the store is disposed");
    }


    /// <summary>
    /// Saves over the original file. A kept original refuses on Windows (the share mode), and the loaded deck is intact; a copied or
    /// loaded original is free, so the save succeeds, and the loaded deck does not notice that the file changed or went away.
    /// </summary>
    private static void AssertSaveOverTheOriginal(Rig rig, Deck deck, PackageSource source, bool originalKept)
    {
        byte[] other = [.. deck.Bytes];
        other[^1] ^= 0xFF;
        if (originalKept)
        {
            if (OperatingSystem.IsWindows())
            {
                Assert.Throws<IOException>(() => File.WriteAllBytes(rig.DeckPath, other), "A kept file refuses a writer.");
                Assert.Throws<IOException>(() => File.Delete(rig.DeckPath), "A kept file refuses a delete.");
                Assert.AreEqual(deck.Sha256, Hash(source.OpenRead()));
                Assert.AreEqual(deck.Sha256, Hash(File.OpenRead(rig.DeckPath)), "The refused save did not touch the original.");
            }

            return;
        }

        File.WriteAllBytes(rig.DeckPath, other);
        AssertReadsAsDeck(source, deck, "after the original was overwritten");
        File.Delete(rig.DeckPath);
        Assert.IsFalse(File.Exists(rig.DeckPath));
        AssertReadsAsDeck(source, deck, "after the original was deleted");
    }

    private static void AssertReadsAsDeck(PackageSource source, Deck deck, string when)
    {
        using (Stream view = source.OpenRead())
        {
            Assert.AreEqual(deck.Length, view.Length, when);
            Assert.AreEqual(deck.Sha256, Hash(view), when);
        }

        // A reader of the package seeks inside the source: the zip directory is at its end.
        using Stream zipStream = source.OpenRead();
        using ZipArchive archive = new(zipStream, ZipArchiveMode.Read);
        Assert.AreEqual(deck.EntryCount, archive.Entries.Count, when);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            using Stream entryStream = entry.Open();
            entryStream.CopyTo(Stream.Null);
        }
    }

    // ---- Cancellation ----

    [TestMethod]
    [DynamicData(nameof(CellsWithCaller), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    public void Cell_CancelledBeforeTheOpen_CopiesNothingAndLeavesNothingBehind(SourceAccess access, SourceKind kind)
    {
        using Rig rig = new(s_synthetic.Value, allowTemporaryFiles: true, AmpleMemory);
        using Input input = rig.CreateInput(kind);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        PackageSource? source = null;
        Exception? failure = Capture(() => source = input.Open(access, rig.Store, cancellation.Token));

        // The token cancels the copy. A source that is only kept open is not copied, so nothing reads it and nothing can be cancelled
        // (the loader checks the token before it opens anything: see the loader cells in PowerSharp.Tests).
        bool copies = access != SourceAccess.KeepOpen || kind == SourceKind.NonSeekableStream;
        if (copies)
        {
            Assert.IsInstanceOfType<OperationCanceledException>(failure);
            Assert.IsNull(source);
            input.AssertNothingHeld("after the cancelled open");
        }
        else
        {
            Assert.IsNull(failure);
            Assert.AreEqual(SourceAccess.KeepOpen, source!.Access);
            source.Dispose();
            input.AssertNothingHeld("after the source is disposed");
        }

        input.AssertCallerStreamUntouched("after the cancelled open");
        Assert.IsFalse(input.StreamWasRead && copies, "A cancelled copy reads nothing.");
    }

    [TestMethod]
    [DynamicData(nameof(CopyingStreamCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-290")]
    public void Cell_CancelledDuringTheCopy_StopsReadingAndDeletesThePartialCopy(SourceAccess access, SourceKind kind)
    {
        using Rig rig = new(s_synthetic.Value, allowTemporaryFiles: true, AmpleMemory);
        using Input input = rig.CreateInput(kind);
        using CancellationTokenSource cancellation = new();
        input.AfterRead = reads =>
        {
            if (reads == 2)
            {
                cancellation.Cancel();
            }
        };

        Exception? failure = Capture(() => input.Open(access, rig.Store, cancellation.Token).Dispose());

        Assert.IsInstanceOfType<OperationCanceledException>(failure);
        Assert.AreEqual(2, input.ReadCalls, "The copy looks at the token before every read.");
        Assert.IsLessThan(ReadsToTheEnd(s_synthetic.Value), input.ReadCalls + 1, "The input was not read to its end.");
        input.AssertNothingHeld("after the cancelled copy");
        input.AssertCallerStreamUntouched("after the cancelled copy");
    }

    private static int ReadsToTheEnd(Deck deck)
    {
        return (int)((deck.Length + ChunkLength - 1) / ChunkLength);
    }

    // ---- The caller's stream ----

    [TestMethod]
    [DataRow(SourceKind.SeekableStream)]
    [DataRow(SourceKind.MemoryStream)]
    [Requirement("FR-DIA-292")]
    public void KeepOpen_CallerDisposesTheStreamEarly_ReadsFailAndTheSourceStillDisposesCleanly(SourceKind kind)
    {
        using Rig rig = new(s_synthetic.Value, allowTemporaryFiles: true, AmpleMemory);
        using Input input = rig.CreateInput(kind);
        using PackageSource source = input.Open(SourceAccess.KeepOpen, rig.Store, CancellationToken.None);
        AssertReadsAsDeck(source, s_synthetic.Value, "while the caller keeps the stream");

        // The spec obliges the caller to keep the stream until the presentation is disposed; a caller that does not gets a failed read,
        // never a wrong answer, and the source and the store still release what they hold.
        input.DisposeCallerStream();
        Assert.ThrowsExactly<ObjectDisposedException>(() => Hash(source.OpenRead()));

        source.Dispose();
        input.AssertNothingHeld("after the source is disposed");
    }

    [TestMethod]
    [DynamicData(nameof(StreamCells), DynamicDataDisplayName = nameof(CellName))]
    [Requirement("FR-DIA-292")]
    public void Cell_ReadsTheStreamFromItsCurrentPositionAndNeverDisposesIt(SourceAccess access, SourceKind kind)
    {
        Deck deck = s_synthetic.Value;
        byte[] prefix = [1, 2, 3, 4, 5, 6, 7];
        using Rig rig = new(deck, allowTemporaryFiles: true, AmpleMemory);
        using Input input = rig.CreateInput(kind, prefix);

        using PackageSource source = input.Open(access, rig.Store, CancellationToken.None);

        Assert.AreEqual(deck.Length, source.Length, "Only the content from the position to the end counts.");
        AssertReadsAsDeck(source, deck, "from the position of the stream");
        input.AssertCallerStreamUntouched("after the loads");
        source.Dispose();
        input.AssertCallerStreamUntouched("after the source is disposed");
        input.AssertNothingHeld("after the source is disposed");
    }

    // ---- Helpers ----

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

    private static string Hash(Stream stream)
    {
        using (stream)
        {
            return Convert.ToHexString(SHA256.HashData(stream));
        }
    }

    /// <summary>A deck: the bytes of a package (a zip with a media part) and what is known about it.</summary>
    private sealed class Deck
    {
        public Deck(byte[] bytes)
        {
            Bytes = bytes;
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes));
            using MemoryStream stream = new(bytes, writable: false);
            using ZipArchive archive = new(stream, ZipArchiveMode.Read);
            EntryCount = archive.Entries.Count;
        }

        public byte[] Bytes { get; }

        public long Length => Bytes.Length;

        public string Sha256 { get; }

        public int EntryCount { get; }

        public static Deck Synthetic()
        {
            using MemoryStream stream = new();
            using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                Add(archive, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"u8.ToArray(), CompressionLevel.Optimal);
                Add(archive, "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>"u8.ToArray(), CompressionLevel.Optimal);
                Add(archive, "ppt/presentation.xml", "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"u8.ToArray(), CompressionLevel.Optimal);
                Add(archive, "ppt/slides/slide1.xml", "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>"u8.ToArray(), CompressionLevel.Optimal);
                byte[] media = new byte[MediaLength];
                new Random(20261211).NextBytes(media);
                Add(archive, "ppt/media/image1.bin", media, CompressionLevel.NoCompression);
            }

            return new Deck(stream.ToArray());
        }

        private static void Add(ZipArchive archive, string name, byte[] content, CompressionLevel level)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name, level);
            entry.LastWriteTime = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
            using Stream stream = entry.Open();
            stream.Write(content);
        }
    }

    /// <summary>The temporary directory, the blob store and the sink of one cell, and the probes that look at them.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig(Deck deck, bool allowTemporaryFiles, long maxInMemoryBytes)
        {
            Deck = deck;
            Temp = new TestTempDirectory();
            StoreDirectory = Temp.GetPath("store");
            Directory.CreateDirectory(StoreDirectory);
            DeckPath = Temp.WriteAllBytes("deck.pptx", deck.Bytes);
            Sink = new CollectingDiagnosticsSink();
            Store = new BlobStore(
                new BlobStoreOptions { MaxInMemoryBytes = maxInMemoryBytes, AllowTemporaryFiles = allowTemporaryFiles, TemporaryDirectory = StoreDirectory },
                (DiagnosticsOptions.Default with { Sink = Sink }).CreateReporter());
        }

        public Deck Deck { get; }

        public TestTempDirectory Temp { get; }

        public string StoreDirectory { get; }

        public string DeckPath { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public BlobStore Store { get; }

        public string[] Codes()
        {
            return [.. Sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        }

        public Input CreateInput(SourceKind kind, byte[]? prefix = null)
        {
            return new Input(this, kind, prefix);
        }

        public void AssertResources(int temporaryFiles, long memoryBytes, string when)
        {
            Assert.AreEqual(temporaryFiles, Directory.GetFiles(StoreDirectory).Length, "Temporary files in the directory " + when);
            Assert.AreEqual(0, Store.TemporaryFileCount, "The copy of a source is not a blob, and a lazy blob is not a copy " + when);
            Assert.AreEqual(memoryBytes, Store.MemoryBytes, "Bytes held in memory " + when);
        }

        public void AssertDirectoryEmpty(string when)
        {
            Assert.IsEmpty(Directory.GetFiles(StoreDirectory), "Files in the temporary directory " + when);
        }

        /// <summary>
        /// Looks at the handle on the original. A file that is free can be opened exclusively on every system; a file that is kept
        /// refuses that on Windows, where the share mode is enforced.
        /// </summary>
        public void AssertOriginalFile(bool kept, string when)
        {
            if (!File.Exists(DeckPath))
            {
                return;
            }

            if (kept)
            {
                if (OperatingSystem.IsWindows())
                {
                    Assert.IsTrue(IsHeld(DeckPath), "The original is kept open " + when);
                }

                return;
            }

            Assert.IsFalse(IsHeld(DeckPath), "The original is released " + when);
        }

        public void Dispose()
        {
            Store.Dispose();
            Temp.Dispose();
        }

        private static bool IsHeld(string path)
        {
            try
            {
                using FileStream probe = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }
    }

    /// <summary>One input of a cell: a path, or a stream of the caller that records what the library does to it.</summary>
    private sealed class Input : IDisposable
    {
        private readonly Rig _rig;
        private readonly SourceKind _kind;
        private readonly ProbeStream? _stream;

        public Input(Rig rig, SourceKind kind, byte[]? prefix)
        {
            _rig = rig;
            _kind = kind;
            if (kind == SourceKind.Path)
            {
                return;
            }

            Stream inner;
            if (kind == SourceKind.SeekableStream)
            {
                // A file stream: seekable, backed by the operating system, and it holds the original file open for sharing.
                string path = prefix is null ? rig.DeckPath : rig.Temp.WriteAllBytes("prefixed.bin", [.. prefix, .. rig.Deck.Bytes]);
                inner = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            else
            {
                MemoryStream memory = new();
                if (prefix is not null)
                {
                    memory.Write(prefix);
                }

                memory.Write(rig.Deck.Bytes);
                memory.Position = prefix?.Length ?? 0;
                inner = memory;
            }

            if (prefix is not null)
            {
                inner.Position = prefix.Length;
            }

            _stream = new ProbeStream(inner, seekable: kind != SourceKind.NonSeekableStream, ChunkLength);
        }

        public bool StreamWasRead => ReadCalls > 0;

        public int ReadCalls => _stream?.ReadCalls ?? 0;

        public Action<int>? AfterRead
        {
            set => _stream!.AfterRead = value;
        }

        public bool CallerDisposed { get; private set; }

        public PackageSource Open(SourceAccess access, BlobStore store, CancellationToken cancellationToken)
        {
            return _kind == SourceKind.Path
                ? PackageSource.Open(_rig.DeckPath, access, store, cancellationToken)
                : PackageSource.Open(_stream!, access, store, cancellationToken);
        }

        /// <summary>Checks that the source holds nothing: no temporary file, no memory, and the original file (of a path) is free.</summary>
        public void AssertNothingHeld(string when)
        {
            _rig.AssertResources(0, 0, when);
            if (_kind == SourceKind.Path)
            {
                _rig.AssertOriginalFile(kept: false, when);
            }
        }

        /// <summary>The caller's stream must not be disposed by the library, nor be taken for another purpose.</summary>
        public void AssertCallerStreamUntouched(string when)
        {
            if (_stream is null || CallerDisposed)
            {
                return;
            }

            Assert.IsFalse(_stream.DisposeCalled, "The library disposed the caller's stream " + when);
            Assert.IsTrue(_stream.CanRead, "The caller's stream is still readable " + when);
        }

        /// <summary>The caller changes what a stream holds, when it can, as a caller does who reuses a buffer.</summary>
        public void MutateOriginal()
        {
            if (_kind == SourceKind.MemoryStream)
            {
                _stream!.Inner.SetLength(0);
            }
        }

        public void DisposeCallerStream()
        {
            _stream?.Dispose();
            CallerDisposed = true;
        }

        public void Dispose()
        {
            _stream?.Dispose();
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
