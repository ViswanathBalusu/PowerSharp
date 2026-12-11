// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of <see cref="SourceGuard"/> and of the guard of <see cref="DocumentSource"/> (T05.05.03, spec 05 section 3.6, FR-DIA-293):
/// a source that is kept open and still read lazily records its length (and last-write time for a file), and a read that finds it
/// changed fails with PS0553 and <see cref="CorruptDocumentException"/> instead of delivering mixed content.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SourceGuardTests
{
    private static byte[] Bytes(int length, int seed = 3)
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

    private static DiagnosticsReporter NewReporter(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
    }

    private static BlobStore NewStore(TestTempDirectory temp, DiagnosticsReporter reporter)
    {
        string directory = temp.GetPath("tmp");
        Directory.CreateDirectory(directory);
        return new BlobStore(new BlobStoreOptions { MaxInMemoryBytes = 1_000_000, TemporaryDirectory = directory }, reporter);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static CorruptDocumentException AssertModified(CollectingDiagnosticsSink sink, Action action)
    {
        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(action);
        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.AreEqual("PS0553", sink.Diagnostics[^1].Code.Value, "The diagnostic is reported before the exception is thrown.");
        return exception;
    }

    // ---- Files ----

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void File_Unchanged_PassesAnyNumberOfChecks()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(5_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        var guard = SourceGuard.ForFile(path, content.Length, reporter);

        guard.Verify();
        guard.Verify();

        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(5_000, guard.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void File_AppendedTo_FailsWithPs0553NamingTheFileButNotItsDirectory()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(5_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        var guard = SourceGuard.ForFile(path, content.Length, reporter);

        using (FileStream append = new(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            append.Write([1, 2, 3]);
        }

        CorruptDocumentException exception = AssertModified(sink, guard.Verify);

        Assert.Contains("deck.pptx", exception.Message);
        Assert.DoesNotContain(temp.Path, exception.Message, "The directory never reaches a message.");
        Assert.DoesNotContain(temp.Path, sink.Diagnostics[^1].Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void File_TruncatedOrDeleted_Fails()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(5_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        var guard = SourceGuard.ForFile(path, content.Length, reporter);

        File.WriteAllBytes(path, content[..100]);
        _ = AssertModified(sink, guard.Verify);

        File.Delete(path);
        _ = AssertModified(sink, guard.Verify);
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void File_RewrittenWithTheSameLength_IsCaughtByTheLastWriteTime()
    {
        using TestTempDirectory temp = new();
        byte[] content = Bytes(5_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        var guard = SourceGuard.ForFile(path, content.Length, reporter);

        File.WriteAllBytes(path, Bytes(5_000, seed: 99));
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));

        _ = AssertModified(sink, guard.Verify);
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void File_WithoutAReporter_StillThrowsPs0553()
    {
        using TestTempDirectory temp = new();
        string path = temp.WriteAllBytes("deck.pptx", Bytes(100));
        var guard = SourceGuard.ForFile(path, 100);
        File.AppendAllText(path, "x");

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(guard.Verify);

        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    // ---- Streams ----

    [TestMethod]
    [Requirement("FR-DIA-293")]
    [Requirement("FR-DIA-296")]
    public void Stream_Truncated_Appended_Disposed_Fails()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        MemoryStream caller = Growable(Bytes(4_000));
        var guard = SourceGuard.ForStream(caller, "media stream", reporter);
        guard.Verify();

        caller.SetLength(3_000);
        CorruptDocumentException exception = AssertModified(sink, guard.Verify);
        Assert.Contains("media stream", exception.Message);

        caller.SetLength(4_000);
        guard.Verify();

        caller.SetLength(4_001);
        _ = AssertModified(sink, guard.Verify);

        caller.SetLength(4_000);
        caller.Dispose();
        _ = AssertModified(sink, guard.Verify);
    }

    [TestMethod]
    [Requirement("FR-DIA-296")]
    public void Stream_ThatCannotSeek_HasNoLengthToGuard()
    {
        using MemoryStream inner = new(Bytes(10));

        Assert.Throws<ArgumentException>(() => SourceGuard.ForStream(TestStreams.NonSeekable(inner), "stream"));
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void Guard_ChecksBeforeEveryOpen_AndDoesNotOpenAfterAChange()
    {
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        using MemoryStream caller = new(Bytes(1_000));
        var guard = SourceGuard.ForStream(caller, "stream", reporter);
        int opened = 0;
        Func<Stream> open = guard.Guard(() =>
        {
            opened++;
            return new MemoryStream();
        });

        open().Dispose();
        open().Dispose();
        caller.SetLength(10);

        _ = AssertModified(sink, () => open());
        Assert.AreEqual(2, opened, "The source is not opened once it changed.");
    }

    // ---- DocumentSource ----

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void DocumentSource_KeepOpenStream_ReadsFailAfterATruncation_WithTheReporterOfTheOperation()
    {
        using TestTempDirectory temp = new();
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        using BlobStore store = NewStore(temp, reporter);
        using OperationScope scope = new(ResourceLimits.Server, reporter);
        byte[] content = Bytes(60_000);
        using MemoryStream caller = new(content);
        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store, scope);
        BlobId blob = source.AddRange(1_000, 20_000);
        Assert.IsTrue(source.IsGuarded);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        using (Stream blobView = store.Get(blob).OpenRead())
        {
            CollectionAssert.AreEqual(content[1_000..21_000], ReadAll(blobView));
        }

        caller.SetLength(30_000);

        _ = AssertModified(sink, () => source.OpenRead());
        _ = AssertModified(sink, () => store.Get(blob).OpenRead().ReadByte());
        _ = AssertModified(sink, () => source.AddRange(0, 10));
        Assert.IsTrue(caller.CanRead, "The stream of the caller is not disposed by the failure.");
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void DocumentSource_KeepOpenStream_AppendedTo_FailsToo()
    {
        using TestTempDirectory temp = new();
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        using BlobStore store = NewStore(temp, reporter);
        using OperationScope scope = new(ResourceLimits.Server, reporter);
        using MemoryStream caller = Growable(Bytes(2_000));
        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store, scope);

        caller.Seek(0, SeekOrigin.End);
        caller.Write([9, 9, 9]);

        _ = AssertModified(sink, () => source.OpenRead());
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void DocumentSource_WithoutAScope_IsGuardedToo_ButHasNoReporterToDeliverPs0553To()
    {
        using TestTempDirectory temp = new();
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        using BlobStore store = NewStore(temp, reporter);
        using MemoryStream caller = Growable(Bytes(2_000));
        using DocumentSource source = SourceOpener.Open(caller, SourceAccess.KeepOpen, store);
        caller.SetLength(5);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => source.OpenRead());

        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void DocumentSource_KeepOpenPath_IsGuarded_AndOnWindowsTheFileCannotBeWritten()
    {
        using TestTempDirectory temp = new();
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        using BlobStore store = NewStore(temp, reporter);
        using OperationScope scope = new(ResourceLimits.Server, reporter);
        byte[] content = Bytes(8_000);
        string path = temp.WriteAllBytes("deck.pptx", content);
        using DocumentSource source = SourceOpener.Open(path, SourceAccess.KeepOpen, store, scope);

        Assert.IsTrue(source.IsGuarded);
        source.OpenRead().Dispose();
        if (OperatingSystem.IsWindows())
        {
            // The share mode keeps writers out, so the guard has nothing to catch here; the next test drives it on a file without a lock.
            Assert.Throws<IOException>(() => File.AppendAllText(path, "x"));
            source.OpenRead().Dispose();
            Assert.IsEmpty(sink.Diagnostics);
        }
        else
        {
            File.AppendAllText(path, "x");
            _ = AssertModified(sink, () => source.OpenRead());
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void DocumentSource_WithAFileGuard_FailsEveryReadAfterTheFileGrew()
    {
        using TestTempDirectory temp = new();
        DiagnosticsReporter reporter = NewReporter(out CollectingDiagnosticsSink sink);
        using BlobStore store = NewStore(temp, reporter);
        byte[] content = Bytes(8_000);
        string path = temp.WriteAllBytes("deck.pptx", content);

        // The original is held through a copy here so that the test can write to it on every system; the guard is the one of a kept-open file.
        var package = PackageSource.Open(path, SourceAccess.CopyToTemp, store);
        using DocumentSource source = new(package, store, SourceAccess.KeepOpen, "deck.pptx", SourceGuard.ForFile(path, content.Length, reporter));
        BlobId blob = source.AddRange(100, 4_000);
        using (Stream first = store.Get(blob).OpenRead())
        {
            CollectionAssert.AreEqual(content[100..4_100], ReadAll(first));
        }

        File.AppendAllText(path, "tail");

        _ = AssertModified(sink, () => store.Get(blob).OpenRead().ReadByte());
        _ = AssertModified(sink, () => source.OpenRead());
    }

    [TestMethod]
    [Requirement("FR-DIA-293")]
    public void DocumentSource_CopiedModes_AreNotGuarded_BecauseTheOriginalWasReleased()
    {
        using TestTempDirectory temp = new();
        DiagnosticsReporter reporter = NewReporter(out _);
        using BlobStore store = NewStore(temp, reporter);
        using OperationScope scope = new(ResourceLimits.Server, reporter);
        MemoryStream caller = new(Bytes(3_000));

        using DocumentSource copied = SourceOpener.Open(caller, SourceAccess.CopyToTemp, store, scope);
        caller.Position = 0;
        using DocumentSource memory = SourceOpener.Open(caller, SourceAccess.LoadIntoMemory, store, scope);
        caller.SetLength(1);

        Assert.IsFalse(copied.IsGuarded);
        Assert.IsFalse(memory.IsGuarded);
        copied.OpenRead().Dispose();
        memory.OpenRead().Dispose();
    }
}
