// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="ZipReader.OpenEntry"/> (T06.01.04, FR-PKG-009 to FR-PKG-013, FR-PKG-015, FR-PKG-522, FR-PKG-527): decompression through
/// the monitor, the CRC-32 check at the end of the stream (PS0606, strict failure), size mismatches in both directions (PS0607), bombs
/// (entry limit, ratio, total), Deflate64, data descriptors, corrupt compressed data, cancellation and concurrent readers. Archives are built
/// byte by byte with <see cref="ZipBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-009")]
public sealed class ZipReaderTests
{
    private static readonly byte[] s_text = [.. Enumerable.Range(0, 5000).Select(static i => (byte)("PowerSharp ZIP reader "[i % 22]))];

    private sealed class Fixture : IDisposable
    {
        public Fixture(byte[] archive, ResourceLimits? limits, CrcVerification verification, Func<MemoryStream, Stream>? wrap, CancellationToken cancellation)
        {
            Archive = archive;
            Memory = new MemoryStream(archive, writable: true);
            Source = wrap is null ? Memory : wrap(Memory);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
            Directory = ZipDirectory.Read(Source, Scope);
            Validity = ZipEntryValidity.Evaluate(Source, Scope, Directory);
            Reader = new ZipReader(Source, Directory, Validity, Scope, verification);
        }

        public byte[] Archive { get; }

        public MemoryStream Memory { get; }

        public Stream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ZipDirectory Directory { get; }

        public ZipEntryValidity Validity { get; }

        public ZipReader Reader { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public ZipEntryInfo Entry(int index)
        {
            return Directory.Entries[index];
        }

        public byte[] ReadAll(int index)
        {
            using Stream stream = Reader.OpenEntry(Entry(index));
            using var output = new MemoryStream();
            stream.CopyTo(output);
            return output.ToArray();
        }

        public void Dispose()
        {
            Reader.Dispose();
            Scope.Dispose();
            Source.Dispose();
        }
    }

    private sealed class ReadCountingStream(byte[] data) : MemoryStream(data, writable: false)
    {
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public override int Read(byte[] buffer, int offset, int count)
        {
            Interlocked.Increment(ref _reads);
            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            Interlocked.Increment(ref _reads);
            return base.Read(buffer);
        }
    }

    private sealed class TrackedViewStream(byte[] data, Action disposed) : MemoryStream(data, writable: false)
    {
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                disposed();
            }

            base.Dispose(disposing);
        }
    }

    private static Fixture Open(
        byte[] archive,
        ResourceLimits? limits = null,
        CrcVerification verification = CrcVerification.Report,
        Func<MemoryStream, Stream>? wrap = null,
        CancellationToken cancellation = default)
    {
        return new Fixture(archive, limits, verification, wrap, cancellation);
    }

    private static Fixture Open(ZipBuilder builder, ResourceLimits? limits = null, CrcVerification verification = CrcVerification.Report)
    {
        return Open(builder.Build(), limits, verification);
    }

    private static ZipEntrySpec Deflated(string name, byte[] data)
    {
        return new ZipEntrySpec(name, data) { Method = ZipEntrySpec.MethodDeflate };
    }

    // Uncompressed Deflate blocks (RFC 1951 BTYPE 00) are also valid Deflate64, so they stand for a Deflate64 stream.
    private static byte[] StoredBlocks(byte[] data)
    {
        using var output = new MemoryStream();
        int position = 0;
        do
        {
            int length = Math.Min(data.Length - position, ushort.MaxValue);
            bool last = position + length >= data.Length;
            output.WriteByte((byte)(last ? 1 : 0));
            output.WriteByte((byte)length);
            output.WriteByte((byte)(length >> 8));
            output.WriteByte((byte)~length);
            output.WriteByte((byte)(~length >> 8));
            output.Write(data, position, length);
            position += length;
        }
        while (position < data.Length);

        return output.ToArray();
    }

    private static byte[] Pattern(int length, int seed)
    {
        return [.. Enumerable.Range(0, length).Select(i => (byte)(((i * 31) + (i / 97) + seed) % 251))];
    }

    private static void AssertCodes(Fixture fixture, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, fixture.Codes);
    }

    // ---- FR-PKG-009: monitored decompression ----

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_StoredAndDeflatedEntries_DeliverTheContentWithoutDiagnostics()
    {
        byte[] big = Pattern(300_000, 3);
        var builder = new ZipBuilder();
        builder.Add("stored.xml", s_text);
        builder.Add(Deflated("deflated.xml", s_text));
        builder.Add(Deflated("big.bin", big));
        builder.Add("empty-stored.xml", []);
        builder.Add(Deflated("empty-deflated.xml", []));
        using Fixture fixture = Open(builder);

        CollectionAssert.AreEqual(s_text, fixture.ReadAll(0));
        CollectionAssert.AreEqual(s_text, fixture.ReadAll(1));
        CollectionAssert.AreEqual(big, fixture.ReadAll(2));
        Assert.IsEmpty(fixture.ReadAll(3));
        Assert.IsEmpty(fixture.ReadAll(4));
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    public void OpenEntry_ArchiveWrittenByZipArchive_EveryEntryRoundTrips()
    {
        using var output = new MemoryStream();
        var expected = new List<byte[]>();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (int i = 0; i < 8; i++)
            {
                byte[] content = Pattern(50 + (i * 1300), i);
                expected.Add(content);
                ZipArchiveEntry entry = zip.CreateEntry("ppt/slides/slide" + i + ".xml", i % 2 == 0 ? CompressionLevel.Optimal : CompressionLevel.NoCompression);
                using Stream stream = entry.Open();
                stream.Write(content);
            }
        }

        using Fixture fixture = Open(output.ToArray());

        for (int i = 0; i < expected.Count; i++)
        {
            CollectionAssert.AreEqual(expected[i], fixture.ReadAll(i), "Entry " + i);
        }

        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    public void OpenEntry_DifferentReadShapes_AllDeliverTheSameBytes()
    {
        byte[] content = Pattern(20_000, 5);
        using Fixture fixture = Open(new ZipBuilder().Add(Deflated("a.bin", content)));
        ZipEntryInfo entry = fixture.Entry(0);

        using (Stream byteWise = fixture.Reader.OpenEntry(entry))
        {
            var collected = new List<byte>();
            int value;
            while ((value = byteWise.ReadByte()) >= 0)
            {
                collected.Add((byte)value);
            }

            CollectionAssert.AreEqual(content, collected);
        }

        using (Stream arrays = fixture.Reader.OpenEntry(entry))
        {
            byte[] buffer = new byte[777];
            using var output = new MemoryStream();
            int read;
            while ((read = arrays.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
            }

            CollectionAssert.AreEqual(content, output.ToArray());
        }

        using (Stream asyncRead = fixture.Reader.OpenEntry(entry))
        using (var output = new MemoryStream())
        {
            asyncRead.CopyToAsync(output).GetAwaiter().GetResult();
            CollectionAssert.AreEqual(content, output.ToArray());
        }

        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    public void OpenEntry_SourceThatDeliversOneByteAtATime_StillDecompresses()
    {
        byte[] content = Pattern(3000, 9);
        using Fixture fixture = Open(
            new ZipBuilder().Add(Deflated("a.bin", content)).Build(),
            wrap: memory => TestStreams.Slow(memory, 1));

        CollectionAssert.AreEqual(content, fixture.ReadAll(0));
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    public void OpenEntry_BeforeTheFirstRead_ReadsNothingFromTheSource()
    {
        byte[] archive = new ZipBuilder().Add(Deflated("a.xml", s_text)).Add("b.xml", s_text).Build();
        ReadCountingStream? counting = null;
        using Fixture fixture = Open(archive, wrap: _ => counting = new ReadCountingStream(archive));
        int afterScan = counting!.Reads;

        using Stream deflated = fixture.Reader.OpenEntry(fixture.Entry(0));
        using Stream stored = fixture.Reader.OpenEntry(fixture.Entry(1));

        Assert.AreEqual(afterScan, counting.Reads, "Opening an entry is lazy.");
        Assert.IsGreaterThan(0, deflated.Read(new byte[100], 0, 100));
        Assert.IsGreaterThan(afterScan, counting.Reads);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void OpenEntry_DataDescriptorVariants_AreReadableWithSizesAndCrcFromTheCentralDirectory()
    {
        var signed = new ZipEntrySpec("signed.xml", s_text) { DataDescriptor = true, Method = ZipEntrySpec.MethodDeflate };
        var unsigned = new ZipEntrySpec("unsigned.xml", s_text) { DataDescriptor = true, DescriptorSignature = false, Method = ZipEntrySpec.MethodDeflate };
        var wide = new ZipEntrySpec("wide.xml", s_text) { DataDescriptor = true, DescriptorZip64 = true };
        var storedDescriptor = new ZipEntrySpec("stored.xml", s_text) { DataDescriptor = true };
        using Fixture fixture = Open(new ZipBuilder().Add(signed).Add(unsigned).Add(wide).Add(storedDescriptor));

        for (int i = 0; i < 4; i++)
        {
            Assert.IsTrue(fixture.Validity.Entries[i].IsReadable, "Entry " + i);
            CollectionAssert.AreEqual(s_text, fixture.ReadAll(i), "Entry " + i);
        }

        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    // ---- FR-PKG-010: CRC-32 ----

    [TestMethod]
    [Requirement("FR-PKG-010")]
    public void OpenEntry_FlippedCrcInTheDirectory_ReportsPs0606AtTheEndAndDeliversTheData()
    {
        uint crc = ZipCrc32.Compute(s_text);
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("bad.xml", s_text) { Crc32 = crc ^ 1 });
        builder.Add(new ZipEntrySpec("bad-deflated.xml", s_text) { Crc32 = crc ^ 0x80000000u, Method = ZipEntrySpec.MethodDeflate });
        using Fixture fixture = Open(builder);

        CollectionAssert.AreEqual(s_text, fixture.ReadAll(0));
        CollectionAssert.AreEqual(s_text, fixture.ReadAll(1));

        Assert.AreEqual(2, fixture.Sink.Diagnostics.Count);
        Assert.IsTrue(fixture.Sink.Diagnostics.All(static d => d.Code.Value == "PS0606"));
        Assert.AreEqual("bad.xml", fixture.Sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual("bad-deflated.xml", fixture.Sink.Diagnostics[1].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-PKG-010")]
    public void OpenEntry_FlippedDataByteOfAStoredEntry_ReportsPs0606()
    {
        ZipLayout layout = new ZipBuilder().Add("a.xml", s_text).BuildLayout();
        byte[] archive = layout.ToArray();
        archive[layout.Entries[0].DataOffset + 100] ^= 0x40;
        using Fixture fixture = Open(archive);

        byte[] read = fixture.ReadAll(0);

        Assert.AreEqual(s_text.Length, read.Length);
        AssertCodes(fixture, "PS0606");
    }

    [TestMethod]
    [Requirement("FR-PKG-010")]
    public void OpenEntry_StrictModeAndCrcMismatch_FailsTheReadThatEndsTheStreamWithCorruptDocument()
    {
        var spec = new ZipEntrySpec("bad.xml", s_text) { Crc32 = 12345 };
        using Fixture fixture = Open(new ZipBuilder().Add(spec), verification: CrcVerification.Strict);
        using Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0));
        byte[] buffer = new byte[s_text.Length];

        // The data arrives; the failure is on the read that finds the end.
        Assert.AreEqual(s_text.Length, stream.Read(buffer, 0, buffer.Length));
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => stream.Read(buffer, 0, buffer.Length));
        CorruptDocumentException again = Assert.ThrowsExactly<CorruptDocumentException>(() => stream.Read(buffer, 0, buffer.Length));

        Assert.AreEqual("PS0606", exception.Code.Value);
        Assert.AreEqual("bad.xml", exception.PartName);
        Assert.AreSame(exception, again, "A faulted stream throws the same exception again.");
        AssertCodes(fixture, "PS0606");
    }

    [TestMethod]
    [Requirement("FR-PKG-010")]
    public void OpenEntry_CrcVerificationOff_ChecksNothing()
    {
        var spec = new ZipEntrySpec("bad.xml", s_text) { Crc32 = 12345 };
        using Fixture fixture = Open(new ZipBuilder().Add(spec), verification: CrcVerification.Off);

        CollectionAssert.AreEqual(s_text, fixture.ReadAll(0));
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-010")]
    public void OpenEntry_ReadStoppedBeforeTheEnd_ChecksNothing()
    {
        var spec = new ZipEntrySpec("bad.xml", s_text) { Crc32 = 12345 };
        using Fixture fixture = Open(new ZipBuilder().Add(spec));

        using (Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0)))
        {
            Assert.AreEqual(10, stream.Read(new byte[10], 0, 10));
        }

        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    // ---- FR-PKG-011: size mismatches ----

    [TestMethod]
    [Requirement("FR-PKG-011")]
    public void OpenEntry_DeclaredSizeSmallerThanTheData_ReportsPs0607OnceAndDeliversEverything()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("small-lie.xml", s_text) { UncompressedSize = 3, Method = ZipEntrySpec.MethodDeflate });
        builder.Add(new ZipEntrySpec("small-lie-stored.xml", s_text) { UncompressedSize = 3 });
        using Fixture fixture = Open(builder);

        CollectionAssert.AreEqual(s_text, fixture.ReadAll(0));
        CollectionAssert.AreEqual(s_text, fixture.ReadAll(1));

        Assert.AreEqual(2, fixture.Sink.Diagnostics.Count);
        Assert.IsTrue(fixture.Sink.Diagnostics.All(static d => d.Code.Value == "PS0607"), string.Join(",", fixture.Codes));
    }

    [TestMethod]
    [Requirement("FR-PKG-011")]
    public void OpenEntry_DeclaredSizeLargerThanTheData_ReportsPs0607AtTheEnd()
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("big-lie.xml", s_text) { UncompressedSize = 1_000_000, Method = ZipEntrySpec.MethodDeflate });
        builder.Add(new ZipEntrySpec("huge-lie.xml", s_text) { UncompressedSize = 1UL << 40, Zip64 = true });
        using Fixture fixture = Open(builder);

        CollectionAssert.AreEqual(s_text, fixture.ReadAll(0));
        CollectionAssert.AreEqual(s_text, fixture.ReadAll(1));

        Assert.AreEqual(2, fixture.Sink.Diagnostics.Count);
        Assert.IsTrue(fixture.Sink.Diagnostics.All(static d => d.Code.Value == "PS0607"), string.Join(",", fixture.Codes));
    }

    [TestMethod]
    [Requirement("FR-PKG-011")]
    [Requirement("FR-PKG-522")]
    public void OpenEntry_SizeLieSmallerThanTheDataAndEntryLimit_StillStopsAtTheEntryLimit()
    {
        byte[] data = new byte[100_000];
        var spec = new ZipEntrySpec("lie.bin", data) { UncompressedSize = 10, Method = ZipEntrySpec.MethodDeflate };
        ResourceLimits limits = ResourceLimits.Server with { MaxEntryUncompressedBytes = 4096 };
        using Fixture fixture = Open(new ZipBuilder().Add(spec), limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.ReadAll(0));

        Assert.AreEqual(LimitIds.MaxEntryUncompressedBytes, exception.LimitId);
        Assert.AreEqual("lie.bin", exception.Location?.PartName);
        Assert.Contains("PS0511", fixture.Codes);
    }

    // ---- FR-PKG-522, FR-PKG-527: limits on what is produced ----

    [TestMethod]
    [Requirement("FR-PKG-522")]
    [Requirement("FR-PKG-527")]
    public void OpenEntry_RatioBomb_FailsWithPs0511NamingTheEntry()
    {
        byte[] zeros = new byte[8 * 1024 * 1024];
        ResourceLimits limits = ResourceLimits.Server with { MaxCompressionRatio = 50 };
        using Fixture fixture = Open(new ZipBuilder().Add(Deflated("ppt/slides/bomb.xml", zeros)), limits);
        Assert.IsLessThan(64 * 1024, fixture.Entry(0).CompressedSize);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.ReadAll(0));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
        Assert.AreEqual("ppt/slides/bomb.xml", exception.Location?.PartName);
        Assert.Contains("PS0511", fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void OpenEntry_SmallHighlyCompressibleEntry_IsExemptFromTheRatioInTheFirstMebibyte()
    {
        byte[] zeros = new byte[512 * 1024];
        ResourceLimits limits = ResourceLimits.Server with { MaxCompressionRatio = 50 };
        using Fixture fixture = Open(new ZipBuilder().Add(Deflated("zeros.bin", zeros)), limits);

        Assert.AreEqual(zeros.Length, fixture.ReadAll(0).Length);
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void OpenEntry_EntryLargerThanTheLimit_FailsWithTheEntryLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxEntryUncompressedBytes = 2000 };
        using Fixture fixture = Open(new ZipBuilder().Add("stored.bin", s_text), limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.ReadAll(0));

        Assert.AreEqual(LimitIds.MaxEntryUncompressedBytes, exception.LimitId);
        Assert.AreEqual(2000, exception.ConfiguredValue);
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void OpenEntry_TotalOfSeveralEntriesAboveTheLimit_FailsWithTheTotalLimit()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxTotalUncompressedBytes = 12_000 };
        var builder = new ZipBuilder();
        for (int i = 0; i < 4; i++)
        {
            builder.Add("e" + i + ".xml", s_text);
        }

        using Fixture fixture = Open(builder, limits);

        Assert.AreEqual(s_text.Length, fixture.ReadAll(0).Length);
        Assert.AreEqual(s_text.Length, fixture.ReadAll(1).Length);
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.ReadAll(2));

        Assert.AreEqual(LimitIds.MaxTotalUncompressedBytes, exception.LimitId);
        Assert.AreEqual("e2.xml", exception.Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-PKG-009")]
    public void OpenEntry_ClaimedSizesAreHugeButTheDataIsSmall_AllocatesNothingFromTheClaims()
    {
        // 1 TiB claimed for the uncompressed size, and a tiny entry: nothing may be sized by the claim.
        var spec = new ZipEntrySpec("claim.xml", s_text) { UncompressedSize = 1UL << 40, Zip64 = true, Method = ZipEntrySpec.MethodDeflate };
        using Fixture fixture = Open(new ZipBuilder { Zip64EndOfCentralDirectory = true }.Add(spec));
        byte[] warm = fixture.ReadAll(0);
        Assert.AreEqual(s_text.Length, warm.Length);

        long before = GC.GetAllocatedBytesForCurrentThread();
        byte[] read = fixture.ReadAll(0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(s_text.Length, read.Length);
        Assert.IsLessThan(1024 * 1024, allocated, "Allocated " + allocated + " bytes for a 5 KB entry that claims 1 TiB.");
    }

    // ---- FR-PKG-006, FR-PKG-012: Deflate64 through ZipArchive ----

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_Deflate64Entry_DecompressesThroughZipArchive()
    {
        byte[] content = Pattern(150_000, 11);
        var spec = new ZipEntrySpec("media/video.bin", content) { Method = 9, CompressedData = StoredBlocks(content) };
        var neighbour = new ZipEntrySpec("after.xml", s_text);
        using Fixture fixture = Open(new ZipBuilder().Add(spec).Add(neighbour));

        Assert.IsTrue(fixture.Validity.Entries[0].IsReadable);
        CollectionAssert.AreEqual(content, fixture.ReadAll(0));
        CollectionAssert.AreEqual(s_text, fixture.ReadAll(1));
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_Deflate64EntryWithADeclaredZip64Size_StillOpens()
    {
        byte[] content = Pattern(1000, 2);
        var spec = new ZipEntrySpec("big.bin", content) { Method = 9, CompressedData = StoredBlocks(content), Zip64 = true };
        using Fixture fixture = Open(new ZipBuilder { Zip64EndOfCentralDirectory = true }.Add(spec));

        CollectionAssert.AreEqual(content, fixture.ReadAll(0));
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_Deflate64EntryWithLongMatches_DecodesWhatPlainDeflateCannot()
    {
        // Length code 285 means 3 + 16 extra bits in Deflate64 (258 in Deflate), so only a Deflate64 decoder gets this right.
        byte[] zeros = new byte[300_000];
        var spec = new ZipEntrySpec("zeros.bin", zeros) { Method = 9, CompressedData = Deflate64Zeros(zeros.Length) };
        using Fixture fixture = Open(new ZipBuilder().Add(spec));

        CollectionAssert.AreEqual(zeros, fixture.ReadAll(0));
        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-009")]
    public void OpenEntry_Deflate64Bomb_IsCaughtByTheRatioOfTheCompressedBytesOfTheEntry()
    {
        // Deflate64 data of 8 MiB of zeros: a fixed-Huffman block with maximal matches (length code 285, 16 extra bits: 65,538 bytes).
        byte[] bomb = Deflate64Zeros(8 * 1024 * 1024);
        var spec = new ZipEntrySpec("bomb.bin", new byte[8 * 1024 * 1024]) { Method = 9, CompressedData = bomb };
        ResourceLimits limits = ResourceLimits.Server with { MaxCompressionRatio = 50 };
        using Fixture fixture = Open(new ZipBuilder().Add(spec), limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.ReadAll(0));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
    }

    // The first literal is a zero; every following match has distance 1 and the Deflate64 maximum length. Fixed Huffman codes (RFC 1951 3.2.6).
    private static byte[] Deflate64Zeros(int total)
    {
        var bits = new List<byte>();
        int bitCount = 0;
        void Put(int value, int count, bool huffman)
        {
            for (int i = 0; i < count; i++)
            {
                int bit = huffman ? (value >> (count - 1 - i)) & 1 : (value >> i) & 1;
                if (bitCount % 8 == 0)
                {
                    bits.Add(0);
                }

                bits[^1] |= (byte)(bit << (bitCount % 8));
                bitCount++;
            }
        }

        Put(1, 1, huffman: false); // BFINAL
        Put(1, 2, huffman: false); // BTYPE 01
        Put(0x30, 8, huffman: true); // literal 0
        int remaining = total - 1;
        while (remaining > 0)
        {
            int length = Math.Min(remaining, 65_538);
            if (length >= 3)
            {
                Put(0xC0 + (285 - 280), 8, huffman: true); // length code 285 (Deflate64: 3 + 16 extra bits)
                Put(length - 3, 16, huffman: false);
                Put(0, 5, huffman: true); // distance code 0 = distance 1
            }
            else
            {
                for (int i = 0; i < length; i++)
                {
                    Put(0x30, 8, huffman: true);
                }
            }

            remaining -= length;
        }

        Put(0, 7, huffman: true); // end of block, code 256
        return [.. bits];
    }

    // ---- corrupt compressed data ----

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_CorruptDeflateData_FailsWithPs0610AndKeepsFailing()
    {
        var spec = new ZipEntrySpec("bad.xml", s_text) { Method = ZipEntrySpec.MethodDeflate, CompressedData = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF] };
        using Fixture fixture = Open(new ZipBuilder().Add(spec));
        using Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0));
        byte[] buffer = new byte[100];

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => stream.Read(buffer, 0, buffer.Length));
        CorruptDocumentException again = Assert.ThrowsExactly<CorruptDocumentException>(() => stream.Read(buffer, 0, buffer.Length));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("bad.xml", exception.PartName);
        Assert.AreSame(exception, again);
        AssertCodes(fixture, "PS0610");
    }

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_TruncatedDeflateData_NeverReturnsMoreThanTheDataAndReportsTheProblem()
    {
        byte[] content = Pattern(100_000, 1);
        byte[] compressed = DeflateBytes(content);
        byte[] truncated = compressed[..(compressed.Length / 2)];
        var spec = new ZipEntrySpec("cut.bin", content) { Method = ZipEntrySpec.MethodDeflate, CompressedData = truncated };
        using Fixture fixture = Open(new ZipBuilder().Add(spec));

        // Depending on the runtime a truncated stream ends early (size and CRC mismatch) or fails as corrupt (PS0610); never silently complete.
        try
        {
            byte[] read = fixture.ReadAll(0);
            Assert.IsLessThan(content.Length, read.Length);
            Assert.Contains("PS0607", fixture.Codes);
            Assert.Contains("PS0606", fixture.Codes);
        }
        catch (CorruptDocumentException exception)
        {
            Assert.AreEqual("PS0610", exception.Code.Value);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_CorruptDeflate64Data_FailsWithPs0610()
    {
        var spec = new ZipEntrySpec("bad.bin", s_text) { Method = 9, CompressedData = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF] };
        using Fixture fixture = Open(new ZipBuilder().Add(spec));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fixture.ReadAll(0));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("bad.bin", exception.PartName);
    }

    [TestMethod]
    [Requirement("FR-PKG-011")]
    public void OpenEntry_DeflateEntryWithNoCompressedBytes_IsEmptyAndTheDeclaredSizeIsReported()
    {
        var spec = new ZipEntrySpec("none.xml", s_text) { Method = ZipEntrySpec.MethodDeflate, CompressedData = [] };
        using Fixture fixture = Open(new ZipBuilder().Add(spec));

        Assert.IsEmpty(fixture.ReadAll(0));
        Assert.Contains("PS0607", fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PKG-012")]
    public void OpenEntry_SourceShrinksAfterTheScan_FailsWithPs0553()
    {
        byte[] content = Pattern(60_000, 4);
        ZipLayout layout = new ZipBuilder().Add("a.bin", content).BuildLayout();
        using Fixture fixture = Open(layout.ToArray());
        using Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0));
        Assert.AreEqual(100, stream.Read(new byte[100], 0, 100));

        fixture.Memory.SetLength(layout.Entries[0].DataOffset + 5000);

        PowerSharpException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => stream.CopyTo(Stream.Null));
        Assert.AreEqual("PS0553", exception.Code.Value);
    }

    // ---- cancellation and lifetime ----

    [TestMethod]
    [Requirement("FR-PKG-009")]
    public void OpenEntry_CancelledBeforeTheRead_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        using Fixture fixture = Open(new ZipBuilder().Add(Deflated("a.xml", s_text)).Build(), cancellation: cancellation.Token);
        using Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0));
        Assert.AreEqual(10, stream.Read(new byte[10], 0, 10));

        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => stream.Read(new byte[10], 0, 10));
        Assert.ThrowsExactly<OperationCanceledException>(() => stream.ReadByte());
    }

    [TestMethod]
    [Requirement("FR-PKG-009")]
    public void OpenEntry_AsyncReadWithACancelledToken_ThrowsOperationCanceled()
    {
        using Fixture fixture = Open(new ZipBuilder().Add(Deflated("a.xml", s_text)));
        using Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => stream.ReadAsync(new byte[10], cancellation.Token).AsTask().GetAwaiter().GetResult());
    }

    [TestMethod]
    [Requirement("FR-PKG-009")]
    public void OpenEntry_OperationScopeEnds_DisposesTheOpenEntryStreams()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] archive = new ZipBuilder().Add(Deflated("a.xml", s_text)).Build();
        using var source = new MemoryStream(archive);
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(source, scope);
        var reader = new ZipReader(source, directory, scope);
        Stream stream = reader.OpenEntry(directory.Entries[0]);

        scope.Complete();

        Assert.IsFalse(stream.CanRead);
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.OpenEntry(directory.Entries[0]));
    }

    [TestMethod]
    public void OpenEntry_DisposedStream_IsUnregisteredFromTheScope()
    {
        using Fixture fixture = Open(new ZipBuilder().Add("a.xml", s_text));
        Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0));

        stream.Dispose();

        Assert.IsFalse(fixture.Scope.Unregister(stream), "A disposed entry stream is no longer registered.");
        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.ReadByte());
    }

    // ---- argument checks ----

    [TestMethod]
    public void OpenEntry_UnreadableEntries_AreRefusedWithAnArgumentException()
    {
        var encrypted = new ZipEntrySpec("secret.xml", s_text) { Flags = 1 };
        var bzip = new ZipEntrySpec("bzip.xml", s_text) { Method = 12, CompressedData = [1, 2, 3] };
        ZipBuilder builder = new ZipBuilder().Add("ok.xml", s_text).Add(encrypted).Add(bzip).Add("folder/", []);
        using Fixture fixture = Open(builder);

        Assert.IsTrue(fixture.Validity.Entries[0].IsReadable);
        for (int i = 1; i < 4; i++)
        {
            int index = i;
            Assert.ThrowsExactly<ArgumentException>(() => fixture.Reader.OpenEntry(fixture.Entry(index)), "Entry " + index);
            Assert.ThrowsExactly<ArgumentException>(() => fixture.Reader.OpenRawEntry(fixture.Entry(index)), "Raw entry " + index);
        }
    }

    [TestMethod]
    public void OpenEntry_InvalidArguments_Throw()
    {
        using Fixture fixture = Open(new ZipBuilder().Add("a.xml", s_text));
        using Fixture other = Open(new ZipBuilder().Add("b.xml", s_text).Add("c.xml", s_text));

        Assert.ThrowsExactly<ArgumentNullException>(() => fixture.Reader.OpenEntry(null!));
        Assert.ThrowsExactly<ArgumentException>(() => fixture.Reader.OpenEntry(other.Entry(1)));
        var reader = new ZipReader(fixture.Source, fixture.Directory, fixture.Validity, fixture.Scope);
        reader.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.OpenEntry(fixture.Entry(0)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ZipReader((Stream)null!, fixture.Directory, fixture.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ZipReader(fixture.Source, null!, fixture.Validity, fixture.Scope));
        Assert.ThrowsExactly<ArgumentException>(() => new ZipReader(fixture.Source, fixture.Directory, other.Validity, fixture.Scope));
        Assert.ThrowsExactly<ArgumentException>(() => new ZipReader(TestStreams.NonSeekable(new MemoryStream()), fixture.Directory, fixture.Validity, fixture.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ZipReader((Func<Stream>)null!, fixture.Directory, fixture.Validity, fixture.Scope));
    }

    // ---- FR-PKG-015: concurrent readers ----

    [TestMethod]
    [Requirement("FR-PKG-015")]
    public void OpenEntry_EightThreadsReadingDifferentEntriesOfOneSource_AllGetTheirOwnContent()
    {
        var builder = new ZipBuilder();
        var contents = new List<byte[]>();
        for (int i = 0; i < 24; i++)
        {
            byte[] content = Pattern(20_000 + (i * 3_000), i);
            contents.Add(content);
            builder.Add(i % 3 == 0 ? new ZipEntrySpec("part" + i + ".bin", content) : Deflated("part" + i + ".bin", content));
        }

        using Fixture fixture = Open(builder);

        RunConcurrently(fixture.Reader, fixture.Directory, contents, threads: 8, rounds: 4);

        Assert.IsEmpty(fixture.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-015")]
    public void OpenEntry_EightThreadsOverAFactoryOfSources_EveryEntryStreamHasASourceOfItsOwn()
    {
        var builder = new ZipBuilder();
        var contents = new List<byte[]>();
        for (int i = 0; i < 16; i++)
        {
            byte[] content = Pattern(30_000 + (i * 1_000), i + 100);
            contents.Add(content);
            builder.Add(Deflated("part" + i + ".bin", content));
        }

        byte[] archive = builder.Build();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var source = new MemoryStream(archive);
        var directory = ZipDirectory.Read(source, scope);
        var validity = ZipEntryValidity.Evaluate(source, scope, directory);
        int opened = 0;
        int disposed = 0;
        Stream Factory()
        {
            Interlocked.Increment(ref opened);
            return new TrackedViewStream(archive, () => Interlocked.Increment(ref disposed));
        }

        using var reader = new ZipReader(Factory, directory, validity, scope);

        RunConcurrently(reader, directory, contents, threads: 8, rounds: 3);

        Assert.AreEqual(16 * 3, opened, "One source per entry stream.");
        Assert.AreEqual(opened, disposed, "Each entry stream disposes its source.");
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-015")]
    public void OpenEntry_TwoStreamsOfTheSameEntryReadInterleaved_DoNotDisturbEachOther()
    {
        byte[] content = Pattern(100_000, 6);
        using Fixture fixture = Open(new ZipBuilder().Add(Deflated("a.bin", content)));
        using Stream first = fixture.Reader.OpenEntry(fixture.Entry(0));
        using Stream second = fixture.Reader.OpenEntry(fixture.Entry(0));
        using var firstOutput = new MemoryStream();
        using var secondOutput = new MemoryStream();
        byte[] buffer = new byte[1000];

        int a;
        int b;
        do
        {
            a = first.Read(buffer, 0, 700);
            firstOutput.Write(buffer, 0, a);
            b = second.Read(buffer, 0, 1000);
            secondOutput.Write(buffer, 0, b);
        }
        while (a > 0 || b > 0);

        CollectionAssert.AreEqual(content, firstOutput.ToArray());
        CollectionAssert.AreEqual(content, secondOutput.ToArray());
    }

    private static void RunConcurrently(ZipReader reader, ZipDirectory directory, List<byte[]> contents, int threads, int rounds)
    {
        var barrier = new Barrier(threads);
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var workers = new Thread[threads];
        for (int t = 0; t < threads; t++)
        {
            int thread = t;
            workers[t] = new Thread(() =>
            {
                barrier.SignalAndWait();
                for (int round = 0; round < rounds; round++)
                {
                    for (int i = thread; i < contents.Count; i += threads)
                    {
                        using Stream stream = reader.OpenEntry(directory.Entries[i]);
                        using var output = new MemoryStream();
                        stream.CopyTo(output);
                        if (!output.ToArray().AsSpan().SequenceEqual(contents[i]))
                        {
                            failures.Add("Entry " + i + " read by thread " + thread + " differs.");
                        }
                    }
                }
            });
            workers[t].Start();
        }

        foreach (Thread worker in workers)
        {
            worker.Join();
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    private static byte[] DeflateBytes(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }
}
