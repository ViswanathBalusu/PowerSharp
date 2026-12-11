// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of the package limits of the ZIP layer under the <c>Untrusted</c> preset (T06.01.09, FR-PKG-520 to FR-PKG-522, FR-PKG-527): the
/// input length and the entry count are judged before the pre-scan reads the directory or allocates anything per entry, the decompressed
/// output is bounded per entry, by ratio and in total, every failure reports PS0511 with the limit, names the entry where there is one, and
/// leaves the next operation unharmed. Hostile archives are built byte by byte with <see cref="ZipBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-520")]
[Requirement("FR-PKG-521")]
[Requirement("FR-PKG-522")]
[Requirement("FR-PKG-527")]
public sealed class PackageLimitsTests
{
    private const long MiB = 1024 * 1024;

    private static readonly byte[] s_good = [.. Enumerable.Range(0, 3_000).Select(static i => (byte)("a good package part "[i % 19]))];

    /// <summary>A seekable stream that reports a length but keeps no bytes: every read or seek is counted and fails.</summary>
    private sealed class LengthOnlyStream(long length) : Stream
    {
        public int Touches { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => 0;
            set => Touches++;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Touches++;
            throw new InvalidOperationException("The source must not be read.");
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Touches++;
            throw new InvalidOperationException("The source must not be sought.");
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
    }

    /// <summary>A view of an array that counts the bytes read from it.</summary>
    private sealed class CountingMemory(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data, writable: false);

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int read = _inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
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
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private static OperationScope NewScope(ResourceLimits limits, CollectingDiagnosticsSink sink)
    {
        return new OperationScope(limits, new DiagnosticsReporter(sink));
    }

    private static byte[] Noise(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    /// <summary>Reads every entry of an archive completely, strictly, and returns the number of bytes; counts what each read returned.</summary>
    private static long ReadEveryEntry(Stream source, OperationScope scope, out long lastChunkEnd)
    {
        var directory = ZipDirectory.Read(source, scope);
        using var reader = new ZipReader(source, directory, scope, CrcVerification.Strict);
        long total = 0;
        lastChunkEnd = 0;
        byte[] buffer = new byte[64 * 1024];
        foreach (ZipEntryInfo entry in directory.Entries)
        {
            using Stream stream = reader.OpenEntry(entry);
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                lastChunkEnd = total;
            }
        }

        return total;
    }

    /// <summary>The check that every failure test ends with: a new operation, with the same limits, loads and reads a good archive.</summary>
    private static void AssertFollowingLoadSucceeds(ResourceLimits limits)
    {
        byte[] archive = new ZipBuilder().Add("good.xml", s_good).Add(new ZipEntrySpec("good2.xml", s_good) { Method = ZipEntrySpec.MethodDeflate }).Build();
        using var source = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(limits, sink);

        long total = ReadEveryEntry(source, scope, out _);

        Assert.AreEqual(2L * s_good.Length, total);
        Assert.IsEmpty(sink.Diagnostics);
    }

    private static void AssertReportedPs0511(CollectingDiagnosticsSink sink, ResourceLimitExceededException exception)
    {
        Diagnostic reported = sink.Diagnostics.Single(static d => d.Code.Value == "PS0511");
        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(exception.Location?.PartName, reported.Location?.PartName);
    }

    // ---- FR-PKG-520: the input length, before the pre-scan reads anything ----

    [TestMethod]
    public void InputLongerThanMaxInputBytes_FailsBeforeTheSourceIsReadOrSought()
    {
        ResourceLimits limits = ResourceLimits.Untrusted;
        using var source = new LengthOnlyStream(limits.MaxInputBytes + 1);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(limits, sink);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipDirectory.Read(source, scope));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(limits.MaxInputBytes, exception.ConfiguredValue);
        Assert.AreEqual(limits.MaxInputBytes + 1, exception.ObservedValue);
        Assert.AreEqual(0, source.Touches, "Nothing of the archive may be read before the length is judged.");
        AssertReportedPs0511(sink, exception);
        AssertFollowingLoadSucceeds(limits);
    }

    [TestMethod]
    public void InputLongerThanMaxInputBytes_FailsThroughTheEndRecordsToo()
    {
        using var source = new LengthOnlyStream(ResourceLimits.Untrusted.MaxInputBytes * 2);
        using OperationScope scope = NewScope(ResourceLimits.Untrusted, new CollectingDiagnosticsSink());

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipEndRecords.Read(source, scope));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(0, source.Touches);
    }

    [TestMethod]
    public void CheckInputLength_AtTheLimitPassesAndOneAboveFails()
    {
        using OperationScope scope = NewScope(ResourceLimits.Untrusted with { MaxInputBytes = 1_000 }, new CollectingDiagnosticsSink());

        ZipLimitChecks.CheckInputLength(scope, 0);
        ZipLimitChecks.CheckInputLength(scope, 1_000);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipLimitChecks.CheckInputLength(scope, 1_001));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(1_000, exception.ConfiguredValue);
        Assert.AreEqual(1_001, exception.ObservedValue);
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipLimitChecks.CheckInputLength(null!, 1));
    }

    // ---- FR-PKG-521: the entry count, before anything is allocated per entry ----

    private static byte[] ArchiveWithEntries(int count, bool zip64)
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = zip64 };
        for (int i = 0; i < count; i++)
        {
            builder.Add("e" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), []);
        }

        return builder.Build();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EndRecordDeclaringMoreEntriesThanMaxPackageEntries_FailsBeforeTheDirectoryIsRead(bool zip64)
    {
        ResourceLimits limits = ResourceLimits.Untrusted;
        byte[] archive = ArchiveWithEntries((int)limits.MaxPackageEntries + 1, zip64);
        using var source = new CountingMemory(archive);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(limits, sink);
        const long EndRegion = 70_000;
        Assert.IsGreaterThan(4 * EndRegion, archive.Length, "The test archive must be much larger than the region that holds the end records.");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipDirectory.Read(source, scope));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
        Assert.AreEqual(limits.MaxPackageEntries, exception.ConfiguredValue);
        Assert.AreEqual(limits.MaxPackageEntries + 1, exception.ObservedValue);
        Assert.IsLessThanOrEqualTo(EndRegion, source.BytesRead, "Only the end of the archive may be read before the count is judged; read " + source.BytesRead + " bytes.");
        AssertReportedPs0511(sink, exception);
        AssertFollowingLoadSucceeds(limits);
    }

    [TestMethod]
    public void EntriesAtMaxPackageEntries_AreAccepted()
    {
        ResourceLimits limits = ResourceLimits.Untrusted;
        byte[] archive = ArchiveWithEntries((int)limits.MaxPackageEntries, zip64: false);
        using var source = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(limits, new CollectingDiagnosticsSink());

        var directory = ZipDirectory.Read(source, scope);

        Assert.AreEqual(limits.MaxPackageEntries, directory.Entries.Length);
    }

    [TestMethod]
    public void ZipArchiveCountBeyondWhatTheDirectoryCanHold_IsRejectedWithoutAllocatingForIt()
    {
        // A Zip64 end record that claims 2^40 entries: far above the limit, and not even possible in the bytes that the directory has.
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true, Zip64TotalEntries = 1UL << 40, Zip64EntriesOnDisk = 1UL << 40 };
        byte[] archive = builder.Add("a.xml", s_good).Build();
        using var source = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(ResourceLimits.Untrusted, new CollectingDiagnosticsSink());

        long before = GC.GetAllocatedBytesForCurrentThread();
        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => ZipDirectory.Read(source, scope));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsInstanceOfType<CorruptDocumentException>(exception);
        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.IsLessThan(2 * MiB, allocated, "Allocated " + allocated + " bytes for a claim of 2^40 entries.");
    }

    [TestMethod]
    public void CheckEntryCount_AtTheLimitPassesAndOneAboveFailsWithTheOffsetOfTheDirectory()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(ResourceLimits.Untrusted with { MaxPackageEntries = 10 }, sink);

        Assert.AreEqual(10, ZipLimitChecks.CheckEntryCount(scope, 10, 500));
        Assert.AreEqual(0, ZipLimitChecks.CheckEntryCount(scope, 0, 500));
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipLimitChecks.CheckEntryCount(scope, 11, 500));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
        Assert.AreEqual(500, exception.Location?.ByteOffset);
        Assert.AreEqual("PS0511", sink.Diagnostics.Single().Code.Value);
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipLimitChecks.CheckEntryCount(null!, 1, 0));
    }

    // ---- FR-PKG-522, FR-PKG-527: the decompressed output ----

    [TestMethod]
    public void CompressionBomb_OverTheRatio_StopsEarlyAndNamesTheEntry()
    {
        ResourceLimits limits = ResourceLimits.Untrusted;
        byte[] zeros = new byte[16 * (int)MiB];
        byte[] archive = new ZipBuilder().Add("ppt/slides/ok.xml", s_good).Add(new ZipEntrySpec("ppt/embeddings/bomb.bin", zeros) { Method = ZipEntrySpec.MethodDeflate }).Build();
        using var source = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(limits, sink);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadEveryEntry(source, scope, out _));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
        Assert.AreEqual("ppt/embeddings/bomb.bin", exception.Location?.PartName);
        Assert.AreEqual(limits.MaxCompressionRatio, exception.ConfiguredValue);
        AssertReportedPs0511(sink, exception);
        AssertFollowingLoadSucceeds(limits);
    }

    [TestMethod]
    public void CompressionBomb_StopsAfterAFractionOfTheOutput()
    {
        ResourceLimits limits = ResourceLimits.Untrusted;
        byte[] zeros = new byte[16 * (int)MiB];
        byte[] archive = new ZipBuilder().Add(new ZipEntrySpec("bomb.bin", zeros) { Method = ZipEntrySpec.MethodDeflate }).Build();
        using var source = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(limits, new CollectingDiagnosticsSink());
        var directory = ZipDirectory.Read(source, scope);
        using var reader = new ZipReader(source, directory, scope);
        long produced = 0;

        using (Stream stream = reader.OpenEntry(directory.Entries[0]))
        {
            byte[] buffer = new byte[64 * 1024];
            _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
            {
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    produced += read;
                }
            });
        }

        Assert.IsLessThan(8 * MiB, produced, "The bomb produced " + produced + " bytes before it was stopped.");
    }

    [TestMethod]
    [DataRow(ZipEntrySpec.MethodStored)]
    [DataRow(ZipEntrySpec.MethodDeflate)]
    public void EntryOverMaxEntryUncompressedBytes_FailsAtTheLimitAndNamesTheEntry(ushort method)
    {
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxEntryUncompressedBytes = MiB, MaxTotalUncompressedBytes = 8 * MiB };
        byte[] archive = new ZipBuilder().Add(new ZipEntrySpec("ppt/media/large.bin", Noise(3 * (int)MiB, 7)) { Method = method }).Build();
        using var source = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(limits, sink);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadEveryEntry(source, scope, out _));

        Assert.AreEqual(LimitIds.MaxEntryUncompressedBytes, exception.LimitId);
        Assert.AreEqual(MiB, exception.ConfiguredValue);
        Assert.AreEqual("ppt/media/large.bin", exception.Location?.PartName);
        AssertReportedPs0511(sink, exception);
        AssertFollowingLoadSucceeds(limits);
    }

    [TestMethod]
    public void EntryThatDeclaresASmallSize_IsStillStoppedAtTheLimit()
    {
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxEntryUncompressedBytes = MiB, MaxTotalUncompressedBytes = 8 * MiB };
        var lie = new ZipEntrySpec("lie.bin", Noise(2 * (int)MiB, 8)) { UncompressedSize = 10 };
        byte[] archive = new ZipBuilder().Add(lie).Build();
        using var source = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(limits, new CollectingDiagnosticsSink());

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadEveryEntry(source, scope, out _));

        Assert.AreEqual(LimitIds.MaxEntryUncompressedBytes, exception.LimitId);
        Assert.AreEqual("lie.bin", exception.Location?.PartName);
    }

    [TestMethod]
    public void EntriesTogetherOverMaxTotalUncompressedBytes_FailInTheEntryThatCrossesIt()
    {
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxEntryUncompressedBytes = 2 * MiB, MaxTotalUncompressedBytes = 4 * MiB };
        var builder = new ZipBuilder();
        for (int i = 1; i <= 4; i++)
        {
            builder.Add("ppt/media/part" + i + ".bin", Noise((int)(1.5 * MiB), i));
        }

        using var source = new MemoryStream(builder.Build(), writable: false);
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(limits, sink);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadEveryEntry(source, scope, out _));

        Assert.AreEqual(LimitIds.MaxTotalUncompressedBytes, exception.LimitId);
        Assert.AreEqual(4 * MiB, exception.ConfiguredValue);
        Assert.AreEqual("ppt/media/part3.bin", exception.Location?.PartName, "The first two parts take 3 MiB; the third crosses 4 MiB.");
        AssertReportedPs0511(sink, exception);
        AssertFollowingLoadSucceeds(limits);
    }

    [TestMethod]
    public void AFailedEntry_LeavesTheReaderAndTheSourceUsableForOtherEntries()
    {
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxEntryUncompressedBytes = MiB, MaxTotalUncompressedBytes = 16 * MiB };
        byte[] archive = new ZipBuilder().Add("big.bin", Noise(2 * (int)MiB, 9)).Add("small.xml", s_good).Build();
        using var source = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope(limits, new CollectingDiagnosticsSink());
        var directory = ZipDirectory.Read(source, scope);
        using var reader = new ZipReader(source, directory, scope, CrcVerification.Strict);

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            using Stream big = reader.OpenEntry(directory.Entries[0]);
            big.CopyTo(Stream.Null);
        });
        using var copy = new MemoryStream();
        using (Stream small = reader.OpenEntry(directory.Entries[1]))
        {
            small.CopyTo(copy);
        }

        CollectionAssert.AreEqual(s_good, copy.ToArray());
    }

    [TestMethod]
    public void LimitFailures_AreReportedOnceEachAndTheOperationEndsCleanly()
    {
        ResourceLimits limits = ResourceLimits.Untrusted with { MaxEntryUncompressedBytes = MiB, MaxTotalUncompressedBytes = 8 * MiB };
        byte[] archive = new ZipBuilder().Add("large.bin", Noise(2 * (int)MiB, 10)).Build();
        using var source = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        OperationScope scope = NewScope(limits, sink);

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadEveryEntry(source, scope, out _));
        scope.Dispose();

        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0511"));
        Assert.IsTrue(scope.IsClosed);
        AssertFollowingLoadSucceeds(limits);
    }
}
