// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Loading;

/// <summary>
/// Tests of <see cref="SourceSpooler"/> (T05.05.02, spec 05 section 3.6, FR-DIA-291): a non-seekable stream goes to a registered
/// temporary file when temporary files are allowed, otherwise into memory within <c>MaxInMemoryBytes</c> (PS0551), and fails with PS0552
/// when neither fits; the copy honours the checkpoints of the operation and <c>MaxInputBytes</c>, and leaves nothing behind when it fails.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SourceSpoolerTests
{
    private static byte[] Bytes(int length, int seed = 7)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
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

    private static OperationScope NewScope(
        out CollectingDiagnosticsSink sink,
        out DiagnosticsReporter reporter,
        ResourceLimits? limits = null,
        TimeProvider? time = null,
        CancellationToken cancellation = default)
    {
        sink = new CollectingDiagnosticsSink();
        reporter = (DiagnosticsOptions.Default with { Sink = sink }).CreateReporter();
        return new OperationScope(limits ?? ResourceLimits.Server, reporter, timeProvider: time, cancellation: cancellation);
    }

    private static BlobStore NewStore(string temporaryDirectory, DiagnosticsReporter reporter, long maxInMemory = 1_000_000, bool allowFiles = true)
    {
        Directory.CreateDirectory(temporaryDirectory);
        return new BlobStore(
            new BlobStoreOptions { MaxInMemoryBytes = maxInMemory, AllowTemporaryFiles = allowFiles, TemporaryDirectory = temporaryDirectory },
            reporter);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void NonSeekable_WithTemporaryFiles_IsSpooledToARegisteredTemporaryFile()
    {
        using TestTempDirectory temp = new();
        string tmp = temp.GetPath("tmp");
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(tmp, reporter, maxInMemory: 1000);
        byte[] content = Bytes(200_000);
        using DisposalTrackingStream inner = new(content);
        Stream caller = TestStreams.NonSeekable(inner);

        using PackageSource source = SourceSpooler.Open(caller, SourceAccess.KeepOpen, store, scope);

        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access, "A non-seekable stream cannot be kept: the effective mode is the copy.");
        Assert.AreEqual(content.Length, source.Length);
        Assert.HasCount(1, Directory.GetFiles(tmp), "The copy is a temporary file of the store's directory.");
        Assert.AreEqual(0, store.MemoryBytes);
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        AssertCodes(sink, "PS0551");
        Assert.AreEqual("a temporary file", sink.Diagnostics.Single().Arguments.Single(static argument => argument.Key == "destination").Value);
        Assert.IsFalse(inner.IsDisposed, "A stream of the caller is never disposed.");

        source.Dispose();
        Assert.IsEmpty(Directory.GetFiles(tmp), "Disposing the source deletes the temporary copy.");
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void NonSeekable_WithoutTemporaryFiles_IsSpooledIntoMemoryWithinTheBudget()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 500_000, allowFiles: false);
        byte[] content = Bytes(150_000);
        using DisposalTrackingStream inner = new(content);

        using PackageSource source = SourceSpooler.Open(TestStreams.Slow(TestStreams.NonSeekable(inner), 7_000), SourceAccess.KeepOpen, store, scope);

        Assert.AreEqual(SourceAccess.LoadIntoMemory, source.Access);
        Assert.AreEqual(content.Length, store.MemoryBytes, "The bytes count against the memory budget.");
        using (Stream view = source.OpenRead())
        {
            CollectionAssert.AreEqual(content, ReadAll(view));
        }

        AssertCodes(sink, "PS0551");
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
        Assert.IsFalse(inner.IsDisposed);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void NonSeekable_OverTheMemoryBudget_WithoutTemporaryFiles_FailsWithPs0552AndKeepsNothing()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 50_000, allowFiles: false);
        using DisposalTrackingStream inner = new(Bytes(120_000));

        PowerSharpException exception = Assert.Throws<PowerSharpException>(
            () => SourceSpooler.Open(TestStreams.NonSeekable(inner), SourceAccess.KeepOpen, store, scope));

        Assert.AreEqual("PS0552", exception.Code.Value);
        AssertCodes(sink, "PS0552");
        Assert.AreEqual(0, store.MemoryBytes, "The partial copy gives its reservation back.");
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
        Assert.IsFalse(inner.IsDisposed);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void NonSeekable_ForCopyToTemp_WithoutTemporaryFiles_FitsInMemoryOrFailsWithPs0552()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 10_000, allowFiles: false);

        using (PackageSource small = SourceSpooler.Open(TestStreams.NonSeekable(new MemoryStream(Bytes(5_000))), SourceAccess.CopyToTemp, store, scope))
        {
            Assert.AreEqual(SourceAccess.LoadIntoMemory, small.Access);
        }

        PowerSharpException exception = Assert.Throws<PowerSharpException>(
            () => SourceSpooler.Open(TestStreams.NonSeekable(new MemoryStream(Bytes(20_000))), SourceAccess.CopyToTemp, store, scope));
        Assert.AreEqual("PS0552", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void NonSeekable_LoadIntoMemory_OverTheBudget_FailsWithPs0511BecauseNothingWasSpooled()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 10_000);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => SourceSpooler.Open(TestStreams.NonSeekable(new MemoryStream(Bytes(50_000))), SourceAccess.LoadIntoMemory, store, scope));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        AssertCodes(sink, "PS0511");
        Assert.AreEqual(0, store.MemoryBytes);
    }

    // ---- MaxInputBytes ----

    [TestMethod]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-164")]
    public void NonSeekable_OverMaxInputBytes_FailsAfterOneByteBeyondTheLimitAndDeletesTheCopy()
    {
        using TestTempDirectory temp = new();
        string tmp = temp.GetPath("tmp");
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter, new ResourceLimits { MaxInputBytes = 100_000 });
        using BlobStore store = NewStore(tmp, reporter, maxInMemory: 10);
        using DisposalTrackingStream inner = new(Bytes(400_000));

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => SourceSpooler.Open(TestStreams.NonSeekable(inner), SourceAccess.KeepOpen, store, scope));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(100_000, exception.ConfiguredValue);
        Assert.AreEqual(100_001, exception.ObservedValue, "The copy stops one byte beyond the limit; it does not read on to learn the size.");
        Assert.IsLessThanOrEqualTo(100_001, inner.Position);
        AssertCodes(sink, "PS0511");
        Assert.IsEmpty(Directory.GetFiles(tmp), "The partial copy is deleted.");
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsFalse(inner.IsDisposed);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void NonSeekable_ExactlyMaxInputBytes_Succeeds()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter, new ResourceLimits { MaxInputBytes = 100_000 });
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        byte[] content = Bytes(100_000);

        using PackageSource source = SourceSpooler.Open(TestStreams.NonSeekable(new MemoryStream(content)), SourceAccess.KeepOpen, store, scope);

        Assert.AreEqual(100_000, source.Length);
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
        AssertCodes(sink, "PS0551");
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Seekable_OverMaxInputBytes_FailsBeforeAnyByteIsRead_ForEveryMode()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter, new ResourceLimits { MaxInputBytes = 1_000 });
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            using MemoryStream caller = new(Bytes(5_000));

            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => SourceSpooler.Open(caller, access, store, scope));

            Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId, access.ToString());
            Assert.AreEqual(5_000, exception.ObservedValue, access.ToString());
            Assert.AreEqual(0, caller.Position, "Nothing was read for " + access);
        }

        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.AreEqual(0, store.MemoryBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Seekable_CopyToTemp_LiesAboutItsLength_StillStopsAtMaxInputBytes()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter, new ResourceLimits { MaxInputBytes = 10_000 });
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        using DisposalTrackingStream inner = new(Bytes(80_000));
        Stream liar = TestStreams.LengthChanging(inner, 5_000, 5_000);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => SourceSpooler.Open(liar, SourceAccess.CopyToTemp, store, scope));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(10_001, exception.ObservedValue);
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Seekable_KeepOpen_IsNotCopiedAndStaysSeekable()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        byte[] content = Bytes(70_000);
        using MemoryStream caller = new(content);

        using PackageSource source = SourceSpooler.Open(caller, SourceAccess.KeepOpen, store, scope);

        Assert.AreEqual(SourceAccess.KeepOpen, source.Access);
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.AreEqual(0, store.MemoryBytes);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Seekable_CopyToTemp_IsReportedAsACopyNotAsSpooling()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        byte[] content = Bytes(60_000);

        using PackageSource source = SourceSpooler.Open(new MemoryStream(content), SourceAccess.CopyToTemp, store, scope);

        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        AssertCodes(sink, "PS0550");
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
    }

    // ---- Checkpoints ----

    [TestMethod]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-045")]
    public void Copy_WithACancelledToken_ThrowsBeforeReading()
    {
        using TestTempDirectory temp = new();
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter, cancellation: cancellation.Token);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        using DisposalTrackingStream inner = new(Bytes(10_000));

        Assert.Throws<OperationCanceledException>(() => SourceSpooler.Open(TestStreams.NonSeekable(inner), SourceAccess.KeepOpen, store, scope));

        Assert.AreEqual(0, inner.Position);
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-045")]
    public void Copy_CancelledWhileCopying_StopsAtTheNextReadAndDeletesTheCopy()
    {
        using TestTempDirectory temp = new();
        using CancellationTokenSource cancellation = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter, cancellation: cancellation.Token);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 10);
        using DisposalTrackingStream inner = new(Bytes(300_000));
        int reads = 0;
        Stream caller = new CallbackStream(
            TestStreams.NonSeekable(inner),
            () =>
            {
                if (++reads == 2)
                {
                    cancellation.Cancel();
                }
            });

        Assert.Throws<OperationCanceledException>(() => SourceSpooler.Open(caller, SourceAccess.KeepOpen, store, scope));

        Assert.AreEqual(2, reads, "The checkpoint before the third read stops the copy.");
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsFalse(inner.IsDisposed);
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    [Requirement("FR-DIA-045")]
    public void Copy_WhenMaxDurationPasses_FailsWithPs0512()
    {
        using TestTempDirectory temp = new();
        TestClock clock = new();
        using OperationScope scope = NewScope(
            out CollectingDiagnosticsSink sink,
            out DiagnosticsReporter reporter,
            new ResourceLimits { MaxDuration = TimeSpan.FromSeconds(1) },
            clock);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 10);
        int reads = 0;
        Stream caller = new CallbackStream(
            TestStreams.NonSeekable(new MemoryStream(Bytes(300_000))),
            () =>
            {
                if (++reads == 2)
                {
                    clock.Advance(TimeSpan.FromSeconds(5));
                }
            });

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => SourceSpooler.Open(caller, SourceAccess.KeepOpen, store, scope));

        Assert.AreEqual("PS0512", exception.Code.Value);
        Assert.AreEqual(LimitIds.MaxDuration, exception.LimitId);
        Assert.Contains("PS0512", Codes(sink));
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Copy_WhenTheStreamFails_LeavesNoTemporaryFileAndLeavesTheStreamOpen()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter, maxInMemory: 10);
        using DisposalTrackingStream inner = new(Bytes(100_000));
        Stream failing = TestStreams.FailAfter(TestStreams.NonSeekable(inner), 60_000);

        Assert.Throws<IOException>(() => SourceSpooler.Open(failing, SourceAccess.KeepOpen, store, scope));

        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsFalse(inner.IsDisposed);
    }

    // ---- Paths ----

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void File_OverMaxInputBytes_FailsForEveryMode_AndReleasesTheFile()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter, new ResourceLimits { MaxInputBytes = 1_000 });
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        string path = temp.WriteAllBytes("deck.pptx", Bytes(4_000));

        foreach (SourceAccess access in Enum.GetValues<SourceAccess>())
        {
            ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => SourceSpooler.OpenFile(path, access, store, scope));
            Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId, access.ToString());
        }

        File.Delete(path);
        Assert.IsFalse(File.Exists(path), "No handle on the file survived the failures.");
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsEmpty(Directory.GetFiles(temp.GetPath("tmp")));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void File_CopyToTemp_WithinTheLimit_CopiesAndReleasesTheOriginal()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        byte[] content = Bytes(90_000);
        string path = temp.WriteAllBytes("deck.pptx", content);

        using PackageSource source = SourceSpooler.OpenFile(path, SourceAccess.CopyToTemp, store, scope);
        File.Delete(path);

        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        AssertCodes(sink, "PS0550");
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
    }

    // ---- Through the opener ----

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Opener_WithAScope_SpoolsANonSeekableStreamAndReportsTheRequestedMode()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink, out DiagnosticsReporter reporter);
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        byte[] content = Bytes(40_000);

        using DocumentSource source = SourceOpener.Open(TestStreams.NonSeekable(new MemoryStream(content)), SourceAccess.KeepOpen, store, scope);

        Assert.AreEqual(SourceAccess.KeepOpen, source.RequestedAccess);
        Assert.AreEqual(SourceAccess.CopyToTemp, source.Access);
        Assert.IsTrue(source.IsOriginalReleased);
        Assert.IsFalse(source.IsGuarded, "A copy cannot change under the source.");
        AssertCodes(sink, "PS0551");
        using Stream view = source.OpenRead();
        CollectionAssert.AreEqual(content, ReadAll(view));
    }

    [TestMethod]
    [Requirement("FR-DIA-291")]
    public void Opener_WithAScope_RefusesAnInputOverMaxInputBytesForAPathAndAStream()
    {
        using TestTempDirectory temp = new();
        using OperationScope scope = NewScope(out _, out DiagnosticsReporter reporter, new ResourceLimits { MaxInputBytes = 2_000 });
        using BlobStore store = NewStore(temp.GetPath("tmp"), reporter);
        string path = temp.WriteAllBytes("deck.pptx", Bytes(9_000));

        Assert.Throws<ResourceLimitExceededException>(() => SourceOpener.Open(path, SourceAccess.KeepOpen, store, scope));
        Assert.Throws<ResourceLimitExceededException>(() => SourceOpener.Open(new MemoryStream(Bytes(9_000)), SourceAccess.KeepOpen, store, scope));

        File.Delete(path);
    }

    /// <summary>A stream over bytes that remembers whether it was disposed.</summary>
    private sealed class DisposalTrackingStream(byte[] content) : MemoryStream(content)
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>Calls back after each read of the wrapped stream; does not dispose it.</summary>
    private sealed class CallbackStream(Stream inner, Action afterRead) : Stream
    {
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
            // Small reads, so that the copy has several checkpoints.
            int read = inner.Read(buffer, offset, Math.Min(count, 40_000));
            afterRead();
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
}
