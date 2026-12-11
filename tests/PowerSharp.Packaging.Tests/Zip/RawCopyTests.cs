// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="DeterministicZipWriter.CopyRawEntry"/> (T06.01.08, FR-PKG-061, FR-PKG-067): the compressed bytes, the method, the CRC-32
/// and the sizes of the source entries arrive unchanged in the new archive, the CRC-32 of an entry that was not verified is verified once (and
/// a wrong one is caught before anything is written), Zip64 fields follow the destination, and the copy works in both write modes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-061")]
[Requirement("FR-PKG-067")]
public sealed class RawCopyTests
{
    private const uint LocalSignature = 0x04034B50;

    private static readonly byte[] s_text = [.. Enumerable.Range(0, 20_000).Select(static i => (byte)("raw copy test text "[i % 19]))];

    /// <summary>A seekable view of an array that counts the bytes that were read from it, however they were asked for.</summary>
    private sealed class CountingMemory(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data, writable: false);
        private long _bytesRead;

        public long BytesRead => Interlocked.Read(ref _bytesRead);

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
            Interlocked.Add(ref _bytesRead, read);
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
    private sealed class Source : IDisposable
    {
        public Source(byte[] archive, CancellationToken cancellation = default)
        {
            Archive = archive;
            Stream = new CountingMemory(archive);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
            Directory = ZipDirectory.Read(Stream, Scope);
            Reader = new ZipReader(Stream, Directory, Scope);
        }

        public byte[] Archive { get; }

        public CountingMemory Stream { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ZipDirectory Directory { get; }

        public ZipReader Reader { get; }

        public ZipEntryInfo Entry(int index)
        {
            return Directory.Entries[index];
        }

        public byte[] RawBytes(int index)
        {
            using RawZipEntry raw = Reader.OpenRawEntry(Entry(index));
            using var output = new MemoryStream();
            raw.Data.CopyTo(output);
            return output.ToArray();
        }

        public void ReadThrough(int index)
        {
            using Stream stream = Reader.OpenEntry(Entry(index));
            stream.CopyTo(System.IO.Stream.Null);
        }

        public void Dispose()
        {
            Reader.Dispose();
            Scope.Dispose();
            Stream.Dispose();
        }
    }

    /// <summary>A pipe-like output: written forward only; every attempt to seek or to ask for the length or position fails.</summary>
    private sealed class NonSeekableStream(Stream inner) : Stream
    {
        public int SeekCalls { get; private set; }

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
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            SeekCalls++;
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            SeekCalls++;
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
        }
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null, CancellationToken cancellation = default)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()), cancellation: cancellation);
    }

    // Uncompressed Deflate blocks (RFC 1951 BTYPE 00) are valid Deflate and Deflate64 whatever the encoder of the runtime does.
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

    private static byte[] MixedArchive()
    {
        byte[] d64 = Pattern(40_000, 5);
        return new ZipBuilder()
            .Add("[Content_Types].xml", s_text[..300])
            .Add(new ZipEntrySpec("ppt/slides/slide1.xml", s_text) { Method = ZipEntrySpec.MethodDeflate })
            .Add(new ZipEntrySpec("ppt/media/blocks.bin", Pattern(70_000, 2)) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .Add("docProps/empty.xml", [])
            .Add(new ZipEntrySpec("ppt/media/wide.bin", d64) { Method = 9, CompressedData = StoredBlocks(d64) })
            .Add(new ZipEntrySpec("ppt/ünï.xml", s_text[..2_000]) { Method = ZipEntrySpec.MethodDeflate })
            .Build();
    }

    private static byte[] CopyAll(Source source, ZipWriteOptions? options = null, Action<DeterministicZipWriter>? configure = null, Stream? target = null)
    {
        using var buffer = new MemoryStream();
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(target ?? buffer, options ?? ZipWriteOptions.Default, scope))
        {
            configure?.Invoke(writer);
            foreach (ZipEntryInfo info in source.Directory.Entries)
            {
                using RawZipEntry raw = source.Reader.OpenRawEntry(info);
                writer.CopyRawEntry(raw);
            }

            writer.Finish();
        }

        return buffer.ToArray();
    }

    private static ZipDirectory ReadDirectory(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope();
        return ZipDirectory.Read(stream, scope);
    }

    private static void AssertZipArchiveReads(byte[] archive, params (string Name, byte[] Content)[] expected)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.HasCount(expected.Length, zip.Entries);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Name, zip.Entries[i].FullName);
            using Stream content = zip.Entries[i].Open();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            CollectionAssert.AreEqual(expected[i].Content, copy.ToArray(), "Content of " + expected[i].Name);
        }
    }

    private static ushort U16(byte[] data, long offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)offset));
    }

    // ---- verbatim copy ----

    [TestMethod]
    public void CopyRawEntry_EveryMethod_KeepsBytesMethodCrcAndSizes()
    {
        using var source = new Source(MixedArchive());

        byte[] copy = CopyAll(source);

        ZipDirectory directory = ReadDirectory(copy);
        Assert.HasCount(source.Directory.Entries.Length, directory.Entries);
        using var destination = new Source(copy);
        var methods = new List<ushort>();
        for (int i = 0; i < directory.Entries.Length; i++)
        {
            ZipEntryInfo expected = source.Entry(i);
            ZipEntryInfo actual = destination.Entry(i);
            Assert.AreEqual(expected.Name, actual.Name);
            Assert.AreEqual(expected.Method, actual.Method, expected.Name);
            Assert.AreEqual(expected.Crc32, actual.Crc32, expected.Name);
            Assert.AreEqual(expected.CompressedSize, actual.CompressedSize, expected.Name);
            Assert.AreEqual(expected.UncompressedSize, actual.UncompressedSize, expected.Name);
            CollectionAssert.AreEqual(source.RawBytes(i), destination.RawBytes(i), "The compressed bytes of " + expected.Name);
            methods.Add(actual.Method);
        }

        CollectionAssert.Contains(methods, (ushort)0);
        CollectionAssert.Contains(methods, (ushort)8);
        CollectionAssert.Contains(methods, (ushort)9);
        Assert.IsEmpty(destination.Sink.Diagnostics);
    }

    [TestMethod]
    public void CopyRawEntry_CopiedArchive_ReadsBackThroughTheReaderAndZipArchive()
    {
        byte[] wide = Pattern(40_000, 5);
        using var source = new Source(MixedArchive());

        byte[] copy = CopyAll(source);

        using var destination = new Source(copy);
        CollectionAssert.AreEqual(s_text, ReadEntry(destination, 1));
        CollectionAssert.AreEqual(wide, ReadEntry(destination, 4));
        Assert.IsEmpty(destination.Sink.Diagnostics);

        // ZipArchive cannot read Deflate64 entries of a ZIP64-less archive differently from the reader; leave that entry out of its check.
        byte[] withoutWide = CopyOnly(source, [0, 1, 2, 3, 5]);
        AssertZipArchiveReads(
            withoutWide,
            ("[Content_Types].xml", s_text[..300]),
            ("ppt/slides/slide1.xml", s_text),
            ("ppt/media/blocks.bin", Pattern(70_000, 2)),
            ("docProps/empty.xml", []),
            ("ppt/ünï.xml", s_text[..2_000]));
    }

    private static byte[] ReadEntry(Source source, int index)
    {
        using Stream stream = source.Reader.OpenEntry(source.Entry(index));
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    private static byte[] CopyOnly(Source source, int[] indexes)
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            foreach (int index in indexes)
            {
                using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(index));
                writer.CopyRawEntry(raw);
            }

            writer.Finish();
        }

        return output.ToArray();
    }

    [TestMethod]
    [Requirement("FR-PKG-063")]
    public void CopyRawEntry_ArchiveThatTheWriterMade_IsCopiedToTheSameBytes()
    {
        byte[] original = WriteOriginal(ZipWriteOptions.Default);
        using var source = new Source(original);

        byte[] copy = CopyAll(source);

        CollectionAssert.AreEqual(original, copy);
    }

    [TestMethod]
    [Requirement("FR-PKG-063")]
    public void CopyRawEntry_ArchiveWithZip64Always_IsCopiedToTheSameBytes()
    {
        var options = new ZipWriteOptions { Zip64 = Zip64Mode.Always };
        byte[] original = WriteOriginal(options);
        using var source = new Source(original);

        byte[] copy = CopyAll(source, options);

        CollectionAssert.AreEqual(original, copy);
    }

    private static byte[] WriteOriginal(ZipWriteOptions options)
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, options, scope))
        {
            foreach ((string name, byte[] content) in new (string, byte[])[]
            {
                ("[Content_Types].xml", s_text[..200]),
                ("ppt/slides/slide1.xml", s_text),
                ("ppt/media/image1.bin", Pattern(3_000, 3)),
                ("docProps/empty.xml", []),
                ("ppt/ünï.xml", s_text[..500]),
            })
            {
                using Stream entry = writer.CreateEntry(name);
                entry.Write(content);
            }

            writer.Finish();
        }

        return output.ToArray();
    }

    [TestMethod]
    public void CopyRawEntry_WithAnItemName_WritesTheEntryUnderThatName()
    {
        using var source = new Source(MixedArchive());
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(1));
            writer.CopyRawEntry(raw, "ppt/slides/renamed.xml");
            writer.CopyRawEntry(raw, "other/ä.xml");
            writer.Finish();
        }

        ZipDirectory directory = ReadDirectory(output.ToArray());
        Assert.AreEqual("ppt/slides/renamed.xml", directory.Entries[0].Name);
        Assert.AreEqual("other/ä.xml", directory.Entries[1].Name);
        Assert.AreEqual(source.Entry(1).Crc32, directory.Entries[1].Crc32);
        Assert.AreEqual((ushort)0x0800, directory.Entries[1].Flags);
    }

    // ---- the CRC-32 is verified once ----

    [TestMethod]
    public void CopyRawEntry_UnverifiedEntry_IsReadOnceToVerifyAndOnceToCopy()
    {
        byte[] content = Pattern(100_000, 1);
        using var source = new Source(new ZipBuilder().Add("data.bin", content).Build());
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));
        Assert.IsFalse(raw.IsCrcVerified);
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        long before = source.Stream.BytesRead;

        writer.CopyRawEntry(raw);

        Assert.AreEqual(2 * content.Length, source.Stream.BytesRead - before, "Once to verify the CRC-32 and once to copy the compressed bytes.");
        Assert.IsTrue(raw.IsCrcVerified);
    }

    [TestMethod]
    public void CopyRawEntry_SameEntryTwice_VerifiesOnlyOnce()
    {
        byte[] content = Pattern(100_000, 1);
        using var source = new Source(new ZipBuilder().Add("data.bin", content).Build());
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        writer.CopyRawEntry(raw);
        long before = source.Stream.BytesRead;

        writer.CopyRawEntry(raw, "again.bin");

        Assert.AreEqual(content.Length, source.Stream.BytesRead - before, "Only the copy reads the source the second time.");
    }

    [TestMethod]
    public void CopyRawEntry_EntryThatWasReadAndVerified_IsNotVerifiedAgain()
    {
        byte[] content = Pattern(100_000, 1);
        using var source = new Source(new ZipBuilder().Add(new ZipEntrySpec("data.bin", content) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks }).Build());
        source.ReadThrough(0);
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));
        Assert.IsTrue(raw.IsCrcVerified);
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        long before = source.Stream.BytesRead;

        writer.CopyRawEntry(raw);

        Assert.AreEqual(source.Entry(0).CompressedSize, source.Stream.BytesRead - before);
    }

    [TestMethod]
    public void CopyRawEntry_AfterACopyTheReaderKnowsTheEntryIsVerified()
    {
        using var source = new Source(new ZipBuilder().Add("data.bin", s_text).Build());
        using (RawZipEntry first = source.Reader.OpenRawEntry(source.Entry(0)))
        {
            using var output = new MemoryStream();
            using OperationScope scope = NewScope();
            using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
            writer.CopyRawEntry(first);
        }

        using RawZipEntry second = source.Reader.OpenRawEntry(source.Entry(0));

        Assert.IsTrue(second.IsCrcVerified);
    }

    [TestMethod]
    [DataRow(ZipEntrySpec.MethodStored)]
    [DataRow(ZipEntrySpec.MethodDeflate)]
    public void CopyRawEntry_WrongCrcInTheSource_FailsWithPs0606BeforeAnythingIsWritten(ushort method)
    {
        var bad = new ZipEntrySpec("bad.xml", s_text) { Method = method, Crc32 = 0x0BADC0DE };
        using var source = new Source(new ZipBuilder().Add("good.xml", s_text[..100]).Add(bad).Build());
        using var output = new MemoryStream();
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(1));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => writer.CopyRawEntry(raw));

        Assert.AreEqual("PS0606", exception.Code.Value);
        Assert.AreEqual("bad.xml", exception.PartName);
        Assert.AreEqual(0, writer.BytesWritten);
        Assert.AreEqual(0, writer.EntryCount);
        Assert.IsFalse(raw.IsCrcVerified);
        Assert.Contains("PS0606", source.Sink.Diagnostics.Select(static d => d.Code.Value).ToArray());

        // The verification failed on the reading side: the writer is not faulted, and the name is free again.
        using RawZipEntry good = source.Reader.OpenRawEntry(source.Entry(0));
        writer.CopyRawEntry(good);
        using (Stream entry = writer.CreateEntry("bad.xml"))
        {
            entry.Write(s_text);
        }

        writer.Finish();
        AssertZipArchiveReads(output.ToArray(), ("good.xml", s_text[..100]), ("bad.xml", s_text));
    }

    [TestMethod]
    public void CopyRawEntry_CorruptDeflateDataInTheSource_FailsWithPs0610()
    {
        var bad = new ZipEntrySpec("bad.xml", s_text) { Method = ZipEntrySpec.MethodDeflate, CompressedData = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF] };
        using var source = new Source(new ZipBuilder().Add(bad).Build());
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => writer.CopyRawEntry(raw));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(0, writer.BytesWritten);
    }

    [TestMethod]
    [Requirement("FR-PKG-522")]
    public void CopyRawEntry_VerificationRunsUnderTheLimitsOfTheReader()
    {
        byte[] zeros = new byte[8 * 1024 * 1024];
        byte[] archive = new ZipBuilder().Add(new ZipEntrySpec("bomb.xml", zeros) { Method = ZipEntrySpec.MethodDeflate }).Build();
        using var stream = new MemoryStream(archive);
        using var scope = new OperationScope(ResourceLimits.Server with { MaxCompressionRatio = 50 }, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var directory = ZipDirectory.Read(stream, scope);
        using var reader = new ZipReader(stream, directory, scope);
        using RawZipEntry raw = reader.OpenRawEntry(directory.Entries[0]);
        using var output = new MemoryStream();
        using OperationScope writerScope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, writerScope);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => writer.CopyRawEntry(raw));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
        Assert.AreEqual("bomb.xml", exception.Location?.PartName);
        Assert.AreEqual(0, writer.BytesWritten);
    }

    // ---- Zip64 follows the destination ----

    [TestMethod]
    public void CopyRawEntry_Zip64FieldsOfTheSource_AreNotCarriedOverWhenTheDestinationNeedsNone()
    {
        var spec = new ZipEntrySpec("big.bin", s_text) { Zip64 = true, Zip64Offset = true };
        using var source = new Source(new ZipBuilder { Zip64EndOfCentralDirectory = true }.Add(spec).Build());
        Assert.IsTrue(source.Entry(0).UsesZip64);

        byte[] copy = CopyAll(source);

        Assert.IsFalse(ReadDirectory(copy).Entries[0].UsesZip64);
        Assert.AreEqual((ushort)10, U16(copy, 4), "A stored entry without Zip64 fields needs version 1.0.");
    }

    [TestMethod]
    public void CopyRawEntry_LoweredZip64Threshold_AddsFieldsOnlyToTheEntriesThatNeedThem()
    {
        byte[] first = Pattern(1_500, 1);
        byte[] second = Pattern(1_500, 2);
        byte[] big = Pattern(2_500, 3);
        ZipBuilder builder = new ZipBuilder().Add("a.bin", first).Add("b.bin", second).Add("c.bin", big).Add("d.bin", first);
        using var source = new Source(builder.Build());

        byte[] copy = CopyAll(source, configure: writer => writer.Zip64Threshold = 2_000);

        ZipDirectory directory = ReadDirectory(copy);
        Assert.IsFalse(directory.Entries[0].UsesZip64, "a.bin: sizes and offset are below the threshold");
        Assert.IsFalse(directory.Entries[1].UsesZip64, "b.bin starts at an offset below the threshold");
        Assert.IsTrue(directory.Entries[2].UsesZip64, "c.bin has sizes of 2,500 and starts above the threshold");
        Assert.IsTrue(directory.Entries[3].UsesZip64, "d.bin starts above the threshold");
        Assert.AreEqual(2_500, directory.Entries[2].UncompressedSize);
        AssertZipArchiveReads(copy, ("a.bin", first), ("b.bin", second), ("c.bin", big), ("d.bin", first));
        Assert.AreEqual((ushort)45, U16(copy, directory.Entries[3].LocalHeaderOffset + 4), "A Zip64 entry needs version 4.5");
    }

    [TestMethod]
    public void CopyRawEntry_Zip64Always_GivesEveryEntryZip64FieldsExceptTheOdfMimetype()
    {
        byte[] mimetype = Encoding.ASCII.GetBytes("application/vnd.oasis.opendocument.presentation");
        using var source = new Source(new ZipBuilder().Add("mimetype", mimetype).Add("content.xml", s_text[..400]).Build());

        byte[] copy = CopyAll(source, new ZipWriteOptions { Zip64 = Zip64Mode.Always });

        ZipDirectory directory = ReadDirectory(copy);
        Assert.IsFalse(directory.Entries[0].UsesZip64, "The ODF mimetype entry has no extra field (FR-PKG-064).");
        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(copy.AsSpan(28)), "No extra field in the local header of the mimetype entry");
        Assert.IsTrue(directory.Entries[1].UsesZip64);
        Assert.IsTrue(directory.EndRecords.UsesZip64);
    }

    [TestMethod]
    public void CopyRawEntry_Zip64NeverAndAnEntryThatNeedsIt_FailsWithPs0620AndFaultsTheWriter()
    {
        using var source = new Source(new ZipBuilder().Add("a.bin", Pattern(3_000, 1)).Build());
        using var output = new MemoryStream();
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Zip64 = Zip64Mode.Never }, scope);
        writer.Zip64Threshold = 2_000;
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => writer.CopyRawEntry(raw));

        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.AreEqual("PS0620", sink.Diagnostics.Single().Code.Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("next.bin"));
    }

    // ---- write modes ----

    [TestMethod]
    public void CopyRawEntry_InStreamingMode_WritesKnownValuesWithoutADescriptorAndNeverSeeks()
    {
        using var source = new Source(MixedArchive());
        using var target = new MemoryStream();
        using var output = new NonSeekableStream(target);
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Mode = ZipWriteMode.Streaming }, scope))
        {
            using (Stream streamed = writer.CreateEntry("streamed.xml"))
            {
                streamed.Write(s_text);
            }

            foreach (ZipEntryInfo info in source.Directory.Entries)
            {
                using RawZipEntry raw = source.Reader.OpenRawEntry(info);
                writer.CopyRawEntry(raw);
            }

            writer.Finish();
        }

        Assert.AreEqual(0, output.SeekCalls);
        byte[] copy = target.ToArray();
        ZipDirectory directory = ReadDirectory(copy);
        Assert.AreEqual((ushort)0x0008, (ushort)(directory.Entries[0].Flags & 0x0008), "The entry that the writer compressed uses a data descriptor.");
        for (int i = 1; i < directory.Entries.Length; i++)
        {
            Assert.AreEqual(0, directory.Entries[i].Flags & 0x0008, directory.Entries[i].Name);
            Assert.AreEqual(source.Entry(i - 1).Crc32, directory.Entries[i].Crc32);
            Assert.AreEqual(source.Entry(i - 1).CompressedSize, directory.Entries[i].CompressedSize);
        }

        using var destination = new Source(copy);
        CollectionAssert.AreEqual(s_text, ReadEntry(destination, 0));
        CollectionAssert.AreEqual(s_text, ReadEntry(destination, 2));
        Assert.IsEmpty(destination.Sink.Diagnostics);
    }

    [TestMethod]
    public void CopyRawEntry_Deflate64Entry_GetsVersionNeeded21AndReadsBack()
    {
        byte[] content = Pattern(30_000, 9);
        var spec = new ZipEntrySpec("wide.bin", content) { Method = 9, CompressedData = StoredBlocks(content) };
        using var source = new Source(new ZipBuilder().Add(spec).Build());

        byte[] copy = CopyAll(source);

        Assert.AreEqual(LocalSignature, BinaryPrimitives.ReadUInt32LittleEndian(copy));
        Assert.AreEqual((ushort)21, U16(copy, 4));
        using var destination = new Source(copy);
        Assert.AreEqual((ushort)9, destination.Entry(0).Method);
        CollectionAssert.AreEqual(content, ReadEntry(destination, 0));
    }

    // ---- arguments and failures ----

    [TestMethod]
    public void CopyRawEntry_NullEntry_Throws()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => writer.CopyRawEntry(null!));
    }

    [TestMethod]
    public void CopyRawEntry_DuplicateNameIgnoringAsciiCase_ThrowsArgumentException()
    {
        using var source = new Source(new ZipBuilder().Add("one.xml", s_text[..100]).Build());
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        using RawZipEntry first = source.Reader.OpenRawEntry(source.Entry(0));
        writer.CopyRawEntry(first, "Data.xml");

        Assert.ThrowsExactly<ArgumentException>(() => writer.CopyRawEntry(first, "data.XML"));
        using Stream created = writer.CreateEntry("other.xml");
    }

    [TestMethod]
    public void CopyRawEntry_WhileAnEntryIsOpenOrAfterFinish_ThrowsInvalidOperation()
    {
        using var source = new Source(new ZipBuilder().Add("a.xml", s_text[..100]).Add("b.xml", s_text[..100]).Build());
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        using RawZipEntry first = source.Reader.OpenRawEntry(source.Entry(0));
        using RawZipEntry second = source.Reader.OpenRawEntry(source.Entry(1));
        using (Stream open = writer.CreateEntry("open.xml"))
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => writer.CopyRawEntry(first));
        }

        writer.CopyRawEntry(first);
        writer.Finish();
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CopyRawEntry(second));
    }

    [TestMethod]
    public void CopyRawEntry_DisposedEntry_ThrowsObjectDisposed()
    {
        using var source = new Source(new ZipBuilder().Add("a.xml", s_text[..100]).Build());
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));
        raw.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.CopyRawEntry(raw));
    }

    [TestMethod]
    public void CopyRawEntry_MethodOtherThanStoredDeflateAndDeflate64_ThrowsArgumentException()
    {
        using var data = new MemoryStream(new byte[10]);
        using var raw = new RawZipEntry("bzip.bin", 12, 0, 10, 10, isCrcVerified: true, data, static () => { }, onDisposed: null);
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => writer.CopyRawEntry(raw));

        Assert.AreEqual("entry", exception.ParamName);
    }

    [TestMethod]
    public void CopyRawEntry_CompressedBytesShorterThanDeclared_FailsWithPs0610AndFaultsTheWriter()
    {
        using var data = new MemoryStream(new byte[4]);
        using var raw = new RawZipEntry("short.bin", 0, 0, 10, 10, isCrcVerified: true, data, static () => { }, onDisposed: null);
        using var output = new MemoryStream();
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => writer.CopyRawEntry(raw));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("short.bin", exception.PartName);
        Assert.AreEqual("PS0610", sink.Diagnostics.Single().Code.Value);
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("next.bin"));
    }

    [TestMethod]
    public void CopyRawEntry_AlreadyReadData_IsCopiedFromItsStart()
    {
        using var source = new Source(new ZipBuilder().Add("a.xml", s_text).Build());
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));
        Assert.AreEqual(1_000, raw.Data.Read(new byte[1_000], 0, 1_000));
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            writer.CopyRawEntry(raw);
            writer.Finish();
        }

        AssertZipArchiveReads(output.ToArray(), ("a.xml", s_text));
    }

    [TestMethod]
    public void CopyRawEntry_CancelledOperation_ThrowsOperationCanceled()
    {
        using var source = new Source(new ZipBuilder().Add("a.xml", s_text).Build());
        using var cancellation = new CancellationTokenSource();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(cancellation: cancellation.Token);
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        using RawZipEntry raw = source.Reader.OpenRawEntry(source.Entry(0));
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => writer.CopyRawEntry(raw));
    }

    [TestMethod]
    public void CopyRawEntry_PublicSurface_IsAdvancedAndHasTheSignatureOfTheSpec()
    {
        System.Reflection.MethodInfo method = typeof(DeterministicZipWriter).GetMethod(nameof(DeterministicZipWriter.CopyRawEntry))!;
        var browsable = (System.ComponentModel.EditorBrowsableAttribute)Attribute.GetCustomAttribute(method, typeof(System.ComponentModel.EditorBrowsableAttribute))!;

        Assert.AreEqual(System.ComponentModel.EditorBrowsableState.Advanced, browsable.State);
        Assert.AreEqual(typeof(RawZipEntry), method.GetParameters()[0].ParameterType);
        Assert.AreEqual(typeof(void), method.ReturnType);
        Assert.IsTrue(typeof(RawZipEntry).IsPublic);
    }
}
