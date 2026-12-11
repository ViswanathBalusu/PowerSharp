// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="ZipReadOptions"/> and <see cref="ZipDirectory.Scan"/> (T06.07.03, FR-PKG-082; spec 06 sections 3.2 and 6.1 step 6): what
/// <see cref="ZipRecoveryMode.Off"/>, <see cref="ZipRecoveryMode.OnFailure"/> and <see cref="ZipRecoveryMode.Always"/> do with intact and damaged
/// archives, the flag <see cref="ZipDirectory.WasRecovered"/>, and the failures that are never recovered. Archives are built byte by byte with
/// <see cref="ZipBuilder"/>; the expected names, their order and their contents come from the builder, never from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-082")]
[Requirement("FR-PKG-030")]
[Requirement("FR-PKG-080")]
[Requirement("FR-PKG-081")]
public sealed class ZipRecoveryOptionTests
{
    private static readonly byte[] s_xml = [.. Enumerable.Range(0, 2_000).Select(static i => (byte)("<a:p>slide text</a:p>"[i % 21]))];

    private static readonly string[] s_names = ["[Content_Types].xml", "ppt/presentation.xml", "ppt/slides/slide1.xml"];

    private sealed record Opened(ZipDirectory Directory, CollectingDiagnosticsSink Sink)
    {
        public string[] Names => [.. Directory.Entries.Select(static e => e.Name)];

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static ZipBuilder ThreeEntries(bool omitDirectory = false)
    {
        var builder = new ZipBuilder { OmitCentralDirectory = omitDirectory, OmitEndOfCentralDirectory = omitDirectory };
        builder.Add(s_names[0], s_xml);
        builder.Add(new ZipEntrySpec(s_names[1], s_xml) { Method = ZipEntrySpec.MethodDeflate });
        builder.Add(new ZipEntrySpec(s_names[2], s_xml) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = true });
        return builder;
    }

    private static ZipReadOptions Mode(ZipRecoveryMode mode)
    {
        return new ZipReadOptions { Recovery = mode };
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation);
    }

    private static Opened Open(byte[] archive, ZipRecoveryMode mode, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, limits);
        return new Opened(ZipDirectory.Scan(stream, Mode(mode), scope), sink);
    }

    private static byte[] ReadEntry(byte[] archive, ZipDirectory directory, int index)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var reader = new ZipReader(stream, directory, scope, CrcVerification.Strict);
        using Stream entry = reader.OpenEntry(directory.Entries[index]);
        using var output = new MemoryStream();
        entry.CopyTo(output);
        return output.ToArray();
    }

    private static void AssertRecoveredWithEveryEntry(byte[] archive, Opened opened)
    {
        Assert.IsTrue(opened.Directory.WasRecovered);
        CollectionAssert.AreEqual(s_names, opened.Names);
        Assert.AreEqual(1, opened.Codes.Count(static c => c == "PS0615"));
        for (int i = 0; i < s_names.Length; i++)
        {
            CollectionAssert.AreEqual(s_xml, ReadEntry(archive, opened.Directory, i), "Entry " + i);
        }
    }

    // ---- the options ----

    [TestMethod]
    public void ReadOptions_Defaults_ReportCrcMismatchesAndRecoverOnFailure()
    {
        var options = new ZipReadOptions();

        Assert.AreEqual(ZipRecoveryMode.OnFailure, options.Recovery);
        Assert.AreEqual(CrcVerification.Report, options.VerifyCrc);
        Assert.AreEqual(options, new ZipReadOptions());
        Assert.AreNotEqual(options, options with { Recovery = ZipRecoveryMode.Off });
    }

    [TestMethod]
    public void ReadOptions_ModesAreTheThreeOfTheSpec()
    {
        CollectionAssert.AreEqual(
            new[] { ZipRecoveryMode.Off, ZipRecoveryMode.OnFailure, ZipRecoveryMode.Always },
            Enum.GetValues<ZipRecoveryMode>());
    }

    // ---- an intact archive ----

    [TestMethod]
    [DataRow((int)ZipRecoveryMode.Off)]
    [DataRow((int)ZipRecoveryMode.OnFailure)]
    public void Scan_IntactArchive_IsReadFromTheCentralDirectoryAndNotFlagged(int modeValue)
    {
        var mode = (ZipRecoveryMode)modeValue;
        byte[] archive = ThreeEntries().Build();

        Opened opened = Open(archive, mode);

        Assert.IsFalse(opened.Directory.WasRecovered);
        CollectionAssert.AreEqual(s_names, opened.Names);
        Assert.AreEqual(0, opened.Codes.Length);
        Assert.AreEqual(archive.Length - 22, opened.Directory.EndRecords.EndRecordOffset);
    }

    [TestMethod]
    public void Scan_ReadingTheDirectoryDirectly_IsNotFlagged()
    {
        byte[] archive = ThreeEntries().Build();
        using var stream = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        var directory = ZipDirectory.Read(stream, scope);

        Assert.IsFalse(directory.WasRecovered);
    }

    [TestMethod]
    public void Scan_IntactArchiveWithTheCentralDirectoryInAnotherOrder_KeepsThatOrderUnlessRecoveryIsAlways()
    {
        ZipBuilder builder = ThreeEntries();
        builder.CentralDirectoryOrder = [2, 0, 1];
        byte[] archive = builder.Build();

        Opened off = Open(archive, ZipRecoveryMode.Off);
        Opened onFailure = Open(archive, ZipRecoveryMode.OnFailure);
        Opened always = Open(archive, ZipRecoveryMode.Always);

        string[] central = [s_names[2], s_names[0], s_names[1]];
        CollectionAssert.AreEqual(central, off.Names);
        CollectionAssert.AreEqual(central, onFailure.Names);
        Assert.IsFalse(off.Directory.WasRecovered || onFailure.Directory.WasRecovered);

        // Always does not look at the central directory: the entries come in the order of the local headers.
        CollectionAssert.AreEqual(s_names, always.Names);
        Assert.IsTrue(always.Directory.WasRecovered);
        AssertCodes(always, "PS0615");
    }

    [TestMethod]
    public void Scan_AlwaysOnAnIntactArchive_RebuildsEveryEntryAndReportsPs0615Once()
    {
        byte[] archive = ThreeEntries().Build();

        Opened opened = Open(archive, ZipRecoveryMode.Always);

        AssertRecoveredWithEveryEntry(archive, opened);
    }

    // ---- recovery off ----

    [TestMethod]
    public void Scan_OffOnAnArchiveWithoutCentralDirectory_FailsWithPs0610AndRecoversNothing()
    {
        byte[] archive = ThreeEntries(omitDirectory: true).Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ZipDirectory.Scan(stream, Mode(ZipRecoveryMode.Off), scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS0615"));
    }

    // ---- damage that on-failure recovers ----

    [TestMethod]
    public void Scan_OnFailureWithoutCentralDirectoryAndEndRecord_RecoversFromTheLocalHeaders()
    {
        byte[] archive = ThreeEntries(omitDirectory: true).Build();

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
        Assert.IsTrue(opened.Codes.Contains("PS0610"), "The failure that led to recovery stays among the diagnostics.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Scan_OnFailureWithAZeroedDirectory_RecoversFromTheLocalHeaders(bool zeroTheEndRecordToo)
    {
        ZipLayout layout = ThreeEntries().BuildLayout();
        byte[] archive = layout.ToArray();
        long zeroEnd = zeroTheEndRecordToo ? archive.Length : layout.EndOfCentralDirectoryOffset;
        Array.Clear(archive, (int)layout.CentralDirectoryOffset, (int)(zeroEnd - layout.CentralDirectoryOffset));

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
    }

    [TestMethod]
    public void Scan_OnFailureWithTheSourceCutInsideTheCentralDirectory_RecoversFromTheLocalHeaders()
    {
        ZipLayout layout = ThreeEntries().BuildLayout();
        byte[] archive = layout.ToArray()[..(int)(layout.Entries[1].CentralHeaderOffset + 20)];

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
    }

    [TestMethod]
    public void Scan_OnFailureWithTheDirectoryOffsetOfTheEndRecordWrong_RecoversFromTheLocalHeaders()
    {
        ZipBuilder builder = ThreeEntries();
        builder.EndCentralDirectoryOffset = 0x00FF_0000;
        byte[] archive = builder.Build();

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
    }

    [TestMethod]
    public void Scan_OnFailureWithAnEntryCountThatDoesNotFitTheDirectory_RecoversFromTheLocalHeaders()
    {
        ZipBuilder builder = ThreeEntries();
        builder.EndTotalEntries = 40;
        builder.EndEntriesOnDisk = 40;
        byte[] archive = builder.Build();

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
    }

    [TestMethod]
    public void Scan_OnFailureWithABrokenCentralDirectoryHeader_RecoversFromTheLocalHeaders()
    {
        ZipLayout layout = ThreeEntries().BuildLayout();
        byte[] archive = layout.ToArray();
        archive[layout.Entries[1].CentralHeaderOffset + 2] ^= 0xFF; // the signature of the second header

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
    }

    [TestMethod]
    public void Scan_OnFailureWithAStubBeforeTheFirstHeader_RecoversFromTheFirstLocalHeader()
    {
        ZipBuilder builder = ThreeEntries();
        builder.Prefix = [.. Enumerable.Repeat((byte)0xAA, 64)];
        builder.EndCentralDirectoryOffset = 0; // the offsets of a stub that was not adjusted
        byte[] archive = builder.Build();

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        AssertRecoveredWithEveryEntry(archive, opened);
        Assert.AreEqual(64, opened.Directory.Entries[0].LocalHeaderOffset);
    }

    [TestMethod]
    public void Scan_OnFailureWithATruncatedLastEntry_KeepsTheEntriesBeforeIt()
    {
        ZipLayout layout = ThreeEntries(omitDirectory: true).BuildLayout();
        byte[] archive = layout.ToArray()[..(int)(layout.Entries[2].DataOffset + 10)];

        Opened opened = Open(archive, ZipRecoveryMode.OnFailure);

        Assert.IsTrue(opened.Directory.WasRecovered);
        CollectionAssert.AreEqual(s_names[..2], opened.Names);
        for (int i = 0; i < 2; i++)
        {
            CollectionAssert.AreEqual(s_xml, ReadEntry(archive, opened.Directory, i), "Entry " + i);
        }
    }

    // ---- damage that recovery cannot help ----

    [TestMethod]
    public void Scan_OnFailureWithNoLocalHeaderAtAll_FailsWithTheOriginalPs0610()
    {
        byte[] archive = [.. Enumerable.Range(0, 5_000).Select(static i => (byte)(0x80 | ((i * 37) & 0x7F)))];
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ZipDirectory.Scan(stream, Mode(ZipRecoveryMode.OnFailure), scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0610"));
    }

    [TestMethod]
    public void Scan_OnFailureWithAnEmptySource_FailsWithPs0610()
    {
        using var stream = new MemoryStream();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ZipDirectory.Scan(stream, Mode(ZipRecoveryMode.OnFailure), scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    [TestMethod]
    [DataRow((int)ZipRecoveryMode.Off)]
    [DataRow((int)ZipRecoveryMode.OnFailure)]
    public void Scan_SplitArchive_IsNeverRecovered(int modeValue)
    {
        var mode = (ZipRecoveryMode)modeValue;
        ZipBuilder builder = ThreeEntries();
        builder.EndDiskNumber = 1;
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => ZipDirectory.Scan(stream, Mode(mode), scope));

        Assert.AreEqual("PS0605", exception.Code.Value);
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS0615"));
    }

    // ---- always ----

    [TestMethod]
    public void Scan_AlwaysWhenNoEntryCanBeRecovered_ReadsTheCentralDirectoryInstead()
    {
        ZipBuilder builder = new();
        builder.Add(s_names[0], s_xml);
        byte[] archive = builder.Build();
        archive[0] = 0; // the signature of the only local header; nothing else in the archive looks like a local header

        Opened opened = Open(archive, ZipRecoveryMode.Always);

        Assert.IsFalse(opened.Directory.WasRecovered);
        CollectionAssert.AreEqual(s_names[..1], opened.Names);
    }

    [TestMethod]
    public void Scan_AlwaysOnAnEmptyArchive_ReturnsAnEmptyDirectory()
    {
        byte[] archive = new ZipBuilder().Build();

        Opened opened = Open(archive, ZipRecoveryMode.Always);

        Assert.IsTrue(opened.Directory.Entries.IsEmpty);
    }

    [TestMethod]
    public void Scan_AlwaysOnNothingUsable_FailsWithPs0610()
    {
        using var stream = new MemoryStream([1, 2, 3, 4, 5]);
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ZipDirectory.Scan(stream, Mode(ZipRecoveryMode.Always), scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    // ---- limits, cancellation and arguments ----

    [TestMethod]
    [DataRow((int)ZipRecoveryMode.OnFailure)]
    [DataRow((int)ZipRecoveryMode.Always)]
    public void Scan_RecoveryObeysMaxPackageEntries(int modeValue)
    {
        var mode = (ZipRecoveryMode)modeValue;
        ZipBuilder builder = new() { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        for (int i = 0; i < 4; i++)
        {
            builder.Add("p" + i + ".xml", s_xml);
        }

        using var stream = new MemoryStream(builder.Build(), writable: false);
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), ResourceLimits.Server with { MaxPackageEntries = 3 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => ZipDirectory.Scan(stream, Mode(mode), scope));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
    }

    [TestMethod]
    [DataRow((int)ZipRecoveryMode.Off)]
    [DataRow((int)ZipRecoveryMode.OnFailure)]
    [DataRow((int)ZipRecoveryMode.Always)]
    public void Scan_SourceLargerThanMaxInputBytes_FailsInEveryMode(int modeValue)
    {
        var mode = (ZipRecoveryMode)modeValue;
        byte[] archive = ThreeEntries().Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, ResourceLimits.Server with { MaxInputBytes = 100 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => ZipDirectory.Scan(stream, Mode(mode), scope));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.IsFalse(sink.Diagnostics.Any(static d => d.Code.Value == "PS0615"));
    }

    [TestMethod]
    public void Scan_RecoveredDeflateBomb_StopsAtTheRatioLimit()
    {
        ZipBuilder builder = new() { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("bomb.xml", new byte[16 * 1024 * 1024]) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = true });
        using var stream = new MemoryStream(builder.Build(), writable: false);
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), ResourceLimits.Untrusted);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => ZipDirectory.Scan(stream, Mode(ZipRecoveryMode.OnFailure), scope));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
    }

    [TestMethod]
    public void Scan_CancelledOperation_IsNotSwallowedByRecovery()
    {
        ZipBuilder builder = new() { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("a.xml", s_xml) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = true });
        using var stream = new MemoryStream(builder.Build(), writable: false);
        using var cancellation = new CancellationTokenSource();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), cancellation: cancellation.Token);
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => ZipDirectory.Scan(stream, Mode(ZipRecoveryMode.OnFailure), scope));
    }

    [TestMethod]
    public void Scan_InvalidArguments_AreRejected()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var stream = new MemoryStream();
        ZipReadOptions options = new();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Scan(null!, options, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Scan(stream, null!, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Scan(stream, options, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ZipDirectory.Scan(stream, options with { Recovery = (ZipRecoveryMode)99 }, scope));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ZipDirectory.Scan(new NonSeekableStream(), options, scope));
    }

    private static void AssertCodes(Opened opened, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, opened.Codes);
    }

    private sealed class NonSeekableStream : Stream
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
            throw new NotSupportedException();
        }
    }
}
