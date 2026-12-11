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
/// Tests of <see cref="ZipReader.OpenRawEntry"/> and <see cref="RawZipEntry"/> (T06.01.05, FR-PKG-014): the compressed bytes of stored,
/// Deflate and Deflate64 entries equal what the builder wrote, bounded to the entry, with method, CRC, sizes and the verified flag.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-014")]
public sealed class RawEntryTests
{
    private static readonly byte[] s_text = [.. Enumerable.Range(0, 4000).Select(static i => (byte)("raw entry bytes "[i % 16]))];

    private sealed class Fixture : IDisposable
    {
        public Fixture(ZipLayout layout, CrcVerification verification = CrcVerification.Report, CancellationToken cancellation = default)
        {
            Layout = layout;
            Source = new MemoryStream(layout.ToArray());
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
            Directory = ZipDirectory.Read(Source, Scope);
            Reader = new ZipReader(Source, Directory, Scope, verification);
        }

        public ZipLayout Layout { get; }

        public MemoryStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public ZipDirectory Directory { get; }

        public ZipReader Reader { get; }

        public ZipEntryInfo Entry(int index)
        {
            return Directory.Entries[index];
        }

        public byte[] ReadRaw(int index)
        {
            using RawZipEntry raw = Reader.OpenRawEntry(Entry(index));
            using var output = new MemoryStream();
            raw.Data.CopyTo(output);
            return output.ToArray();
        }

        public void Dispose()
        {
            Reader.Dispose();
            Scope.Dispose();
            Source.Dispose();
        }
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }

    private static byte[] Inflate(byte[] compressed)
    {
        using var deflate = new DeflateStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
    }

    private static ZipLayout Build(params ZipEntrySpec[] entries)
    {
        var builder = new ZipBuilder();
        foreach (ZipEntrySpec entry in entries)
        {
            builder.Add(entry);
        }

        return builder.BuildLayout();
    }

    [TestMethod]
    public void OpenRawEntry_StoredEntry_ReturnsTheInputBytesAndTheDescription()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)));

        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        Assert.AreEqual("a.xml", raw.Name);
        Assert.AreEqual((ushort)0, raw.Method);
        Assert.AreEqual(ZipCrc32.Compute(s_text), raw.Crc32);
        Assert.AreEqual(s_text.Length, raw.CompressedSize);
        Assert.AreEqual(s_text.Length, raw.UncompressedSize);
        Assert.IsFalse(raw.IsCrcVerified);
        Assert.AreEqual(s_text.Length, raw.Data.Length);
        using var output = new MemoryStream();
        raw.Data.CopyTo(output);
        CollectionAssert.AreEqual(s_text, output.ToArray());
    }

    [TestMethod]
    public void OpenRawEntry_DeflatedEntry_ReturnsTheCompressedBytesTheBuilderWrote()
    {
        byte[] compressed = Deflate(s_text);
        var spec = new ZipEntrySpec("a.xml", s_text) { Method = ZipEntrySpec.MethodDeflate, CompressedData = compressed };
        using var fixture = new Fixture(Build(spec));

        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        Assert.AreEqual((ushort)8, raw.Method);
        Assert.AreEqual(compressed.Length, raw.CompressedSize);
        Assert.AreEqual(s_text.Length, raw.UncompressedSize);
        Assert.AreEqual(ZipCrc32.Compute(s_text), raw.Crc32);
        using var output = new MemoryStream();
        raw.Data.CopyTo(output);
        CollectionAssert.AreEqual(compressed, output.ToArray());
        CollectionAssert.AreEqual(s_text, Inflate(output.ToArray()));
    }

    [TestMethod]
    public void OpenRawEntry_BuilderCompressedEntries_RawBytesInflateToTheInput()
    {
        byte[] other = [.. Enumerable.Range(0, 20_000).Select(static i => (byte)(i * 7 % 253))];
        using var fixture = new Fixture(Build(
            new ZipEntrySpec("a.xml", s_text) { Method = ZipEntrySpec.MethodDeflate },
            new ZipEntrySpec("b.bin", other) { Method = ZipEntrySpec.MethodDeflate },
            new ZipEntrySpec("c.bin", other)));

        CollectionAssert.AreEqual(s_text, Inflate(fixture.ReadRaw(0)));
        CollectionAssert.AreEqual(other, Inflate(fixture.ReadRaw(1)));
        CollectionAssert.AreEqual(other, fixture.ReadRaw(2));
    }

    [TestMethod]
    public void OpenRawEntry_Deflate64Entry_ReturnsTheStoredBytesAndMethod9()
    {
        byte[] payload = [1, 0, 3, 0, 0xFC, 0xFF, 1, 2, 3];
        var spec = new ZipEntrySpec("v.bin", [1, 2, 3]) { Method = 9, CompressedData = payload };
        using var fixture = new Fixture(Build(spec));

        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        Assert.AreEqual((ushort)9, raw.Method);
        CollectionAssert.AreEqual(payload, fixture.ReadRaw(0));
    }

    [TestMethod]
    public void OpenRawEntry_AdjacentEntriesAndDescriptors_StopAtTheEndOfTheEntry()
    {
        var first = new ZipEntrySpec("first.xml", s_text) { DataDescriptor = true, Method = ZipEntrySpec.MethodDeflate };
        var second = new ZipEntrySpec("second.xml", [9, 9, 9, 9]);
        using var fixture = new Fixture(Build(first, second, new ZipEntrySpec("third.xml", [7])));

        byte[] raw = fixture.ReadRaw(0);

        Assert.AreEqual(fixture.Entry(0).CompressedSize, raw.Length);
        CollectionAssert.AreEqual(s_text, Inflate(raw));
        CollectionAssert.AreEqual(new byte[] { 9, 9, 9, 9 }, fixture.ReadRaw(1));
        CollectionAssert.AreEqual(new byte[] { 7 }, fixture.ReadRaw(2));
    }

    [TestMethod]
    public void OpenRawEntry_ReadPastTheEnd_ReturnsZeroAndNeverEntersTheNextEntry()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", [1, 2, 3, 4]), new ZipEntrySpec("b.xml", [5, 6, 7, 8])));
        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        byte[] buffer = new byte[100];

        Assert.AreEqual(4, raw.Data.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, raw.Data.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(-1, raw.Data.ReadByte());
        Assert.AreEqual(0, raw.Data.Read(buffer, 0, 0));
    }

    [TestMethod]
    public void OpenRawEntry_Data_IsSeekableWithinTheRangeAndReadOnly()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", [10, 11, 12, 13, 14])));
        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        Assert.IsTrue(raw.Data.CanRead);
        Assert.IsTrue(raw.Data.CanSeek);
        Assert.IsFalse(raw.Data.CanWrite);
        raw.Data.Position = 3;
        Assert.AreEqual(13, raw.Data.ReadByte());
        Assert.AreEqual(2, raw.Data.Seek(-3, SeekOrigin.End));
        Assert.AreEqual(12, raw.Data.ReadByte());
        Assert.ThrowsExactly<NotSupportedException>(() => raw.Data.WriteByte(1));
        Assert.ThrowsExactly<NotSupportedException>(() => raw.Data.SetLength(1));
        Assert.ThrowsExactly<IOException>(() => raw.Data.Seek(-1, SeekOrigin.Begin));
    }

    [TestMethod]
    public void OpenRawEntry_AfterTheEntryWasReadAndTheCrcMatched_IsMarkedVerified()
    {
        byte[] compressed = Deflate(s_text);
        var spec = new ZipEntrySpec("a.xml", s_text) { Method = ZipEntrySpec.MethodDeflate, CompressedData = compressed };
        using var fixture = new Fixture(Build(spec, new ZipEntrySpec("b.xml", s_text)));
        using (RawZipEntry before = fixture.Reader.OpenRawEntry(fixture.Entry(0)))
        {
            Assert.IsFalse(before.IsCrcVerified);
        }

        using (Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0)))
        {
            stream.CopyTo(Stream.Null);
        }

        using RawZipEntry after = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        using RawZipEntry other = fixture.Reader.OpenRawEntry(fixture.Entry(1));
        Assert.IsTrue(after.IsCrcVerified);
        Assert.IsFalse(other.IsCrcVerified, "Only the entry that was read is verified.");
    }

    [TestMethod]
    public void OpenRawEntry_EntryThatWasReadWithoutReachingItsEnd_IsNotVerified()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)));
        using (Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0)))
        {
            Assert.AreEqual(10, stream.Read(new byte[10], 0, 10));
        }

        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        Assert.IsFalse(raw.IsCrcVerified);
    }

    [TestMethod]
    public void OpenRawEntry_EntryWithAWrongCrc_IsNeverVerifiedAndTheRawBytesAreStillDelivered()
    {
        var spec = new ZipEntrySpec("a.xml", s_text) { Crc32 = 1 };
        using var fixture = new Fixture(Build(spec));
        using (Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0)))
        {
            stream.CopyTo(Stream.Null);
        }

        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        Assert.IsFalse(raw.IsCrcVerified);
        Assert.AreEqual(1u, raw.Crc32);
        Assert.AreEqual(s_text.Length, fixture.ReadRaw(0).Length);
    }

    [TestMethod]
    public void OpenRawEntry_CrcVerificationOff_NeverMarksAnEntryVerified()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)), CrcVerification.Off);
        using (Stream stream = fixture.Reader.OpenEntry(fixture.Entry(0)))
        {
            stream.CopyTo(Stream.Null);
        }

        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        Assert.IsFalse(raw.IsCrcVerified);
    }

    [TestMethod]
    public void OpenRawEntry_ReadsNothingUntilTheDataIsRead_AndTwoViewsOfOneEntryAreIndependent()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)));
        using RawZipEntry first = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        using RawZipEntry second = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        byte[] a = new byte[10];
        byte[] b = new byte[10];

        Assert.AreEqual(10, first.Data.Read(a, 0, 10));
        Assert.AreEqual(10, first.Data.Read(a, 0, 10));
        Assert.AreEqual(10, second.Data.Read(b, 0, 10));

        CollectionAssert.AreEqual(s_text[10..20], a);
        CollectionAssert.AreEqual(s_text[..10], b);
    }

    [TestMethod]
    public void OpenRawEntry_Dispose_ReleasesTheDataAndIsIdempotent()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)));
        RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        raw.Dispose();
        raw.Dispose();

        Assert.IsFalse(raw.Data.CanRead);
        Assert.ThrowsExactly<ObjectDisposedException>(() => raw.Data.ReadByte());
        Assert.IsFalse(fixture.Scope.Unregister(raw), "A disposed raw entry is no longer registered.");
    }

    [TestMethod]
    public void OpenRawEntry_OperationScopeEnds_DisposesTheOpenRawEntries()
    {
        var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)));
        RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));

        fixture.Scope.Complete();

        Assert.IsFalse(raw.Data.CanRead);
        Assert.ThrowsExactly<ObjectDisposedException>(() => fixture.Reader.OpenRawEntry(fixture.Entry(0)));
        fixture.Source.Dispose();
    }

    [TestMethod]
    public void OpenRawEntry_Cancelled_ThrowsOperationCanceledOnRead()
    {
        using var cancellation = new CancellationTokenSource();
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)), cancellation: cancellation.Token);
        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        Assert.AreEqual(5, raw.Data.Read(new byte[5], 0, 5));

        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => raw.Data.Read(new byte[5], 0, 5));
        Assert.ThrowsExactly<OperationCanceledException>(() => raw.Data.ReadAsync(new byte[5], CancellationToken.None).AsTask().GetAwaiter().GetResult());
    }

    [TestMethod]
    public void OpenRawEntry_AsyncRead_DeliversTheBytes()
    {
        using var fixture = new Fixture(Build(new ZipEntrySpec("a.xml", s_text)));
        using RawZipEntry raw = fixture.Reader.OpenRawEntry(fixture.Entry(0));
        using var output = new MemoryStream();

        raw.Data.CopyToAsync(output).GetAwaiter().GetResult();

        CollectionAssert.AreEqual(s_text, output.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PKG-015")]
    public void OpenRawEntry_ManyThreads_EachReadsItsOwnEntry()
    {
        var specs = new List<ZipEntrySpec>();
        var contents = new List<byte[]>();
        for (int i = 0; i < 16; i++)
        {
            byte[] content = [.. Enumerable.Range(0, 10_000 + (i * 500)).Select(x => (byte)((x * (i + 3)) % 249))];
            contents.Add(content);
            specs.Add(new ZipEntrySpec("part" + i + ".bin", content) { Method = i % 2 == 0 ? ZipEntrySpec.MethodDeflate : ZipEntrySpec.MethodStored });
        }

        using var fixture = new Fixture(Build([.. specs]));
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(
            0,
            64,
            new ParallelOptions { MaxDegreeOfParallelism = 8 },
            round =>
            {
                int i = round % 16;
                byte[] raw = fixture.ReadRaw(i);
                byte[] data = i % 2 == 0 ? Inflate(raw) : raw;
                if (!data.AsSpan().SequenceEqual(contents[i]))
                {
                    failures.Add("Entry " + i);
                }
            });

        Assert.IsEmpty(failures, string.Join(", ", failures));
    }
}
