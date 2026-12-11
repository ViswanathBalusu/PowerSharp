// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Cancellation;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of the streaming mode, the incompressible-content policy, empty entries and the ODF <c>mimetype</c> entry of
/// <see cref="DeterministicZipWriter"/> (T06.01.07, FR-PKG-054, FR-PKG-056, FR-PKG-057, FR-PKG-060, FR-PKG-064). Archives are written to a
/// non-seekable output, then checked field by field, with the repository's pre-scan and validity checks, with <see cref="ZipArchive"/> and,
/// where the tool exists, with <c>unzip -t</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-060")]
public sealed class ZipStreamingTests
{
    private const uint LocalSignature = 0x04034B50;
    private const uint DescriptorSignature = 0x08074B50;
    private const int LocalFixed = 30;

    private static readonly ZipWriteOptions s_streaming = new() { Mode = ZipWriteMode.Streaming };

    private sealed record Item(string Name, byte[] Content, string? ContentType = null, EntryCompression Compression = EntryCompression.Default);

    private sealed record LocalHeader(long Offset, ushort Version, ushort Flags, ushort Method, uint Crc, uint CompressedSize, uint UncompressedSize, int NameLength, int ExtraLength)
    {
        public long DataOffset => Offset + LocalFixed + NameLength + ExtraLength;
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null, IProgress<ProgressInfo>? progress = null)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()), progress);
    }

    private static byte[] Compressible(int length, int seed)
    {
        string[] words = ["slide", "shape", "text", "run", "paragraph", "theme", "color", "layout", "master", "notes", "<p:sp>", "</p:sp>"];
        var builder = new StringBuilder(length + 16);
        uint state = (uint)seed * 2654435761u;
        while (builder.Length < length)
        {
            state = (state * 1103515245u) + 12345u;
            builder.Append(words[(state >> 16) % (uint)words.Length]).Append(' ');
        }

        return Encoding.ASCII.GetBytes(builder.ToString(0, length));
    }

    private static byte[] Noise(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    /// <summary>Content that starts with a file signature and goes on with a long run of zeros, which Deflate shrinks to almost nothing.</summary>
    private static byte[] WithSignature(byte[] signature, int length = 20_000)
    {
        byte[] data = new byte[Math.Max(length, signature.Length)];
        signature.CopyTo(data, 0);
        return data;
    }

    private static byte[] Concat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static ZipWriteOptions With(ZipWriteMode mode, Zip64Mode zip64 = Zip64Mode.IfNecessary, int level = 6, IncompressibleContentPolicy policy = IncompressibleContentPolicy.Store)
    {
        return new ZipWriteOptions { Mode = mode, Zip64 = zip64, CompressionLevel = level, IncompressibleContent = policy };
    }

    private static byte[] Write(IEnumerable<Item> items, ZipWriteOptions options, Action<DeterministicZipWriter>? configure = null, int writeSize = int.MaxValue)
    {
        using var target = new MemoryStream();
        using var output = new NonSeekableStream(target);
        using OperationScope scope = NewScope();
        using (var writer = new DeterministicZipWriter(output, options, scope))
        {
            configure?.Invoke(writer);
            foreach (Item item in items)
            {
                using Stream entry = writer.CreateEntry(item.Name, item.Compression, item.ContentType);
                ReadOnlySpan<byte> rest = item.Content;
                while (!rest.IsEmpty)
                {
                    int count = Math.Min(writeSize, rest.Length);
                    entry.Write(rest[..count]);
                    rest = rest[count..];
                }
            }

            writer.Finish();
        }

        Assert.AreEqual(0, output.SeekCalls);
        return target.ToArray();
    }

    private static ZipDirectory ReadDirectory(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope();
        return ZipDirectory.Read(stream, scope);
    }

    private static ZipEntryValidity Evaluate(byte[] archive, ZipDirectory directory)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope();
        return ZipEntryValidity.Evaluate(stream, scope, directory);
    }

    private static LocalHeader ReadLocal(byte[] archive, long offset)
    {
        ReadOnlySpan<byte> bytes = archive.AsSpan((int)offset);
        Assert.AreEqual(LocalSignature, BinaryPrimitives.ReadUInt32LittleEndian(bytes), "A local header starts at offset " + offset);
        return new LocalHeader(
            offset,
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[18..]),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[22..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[26..]),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..]));
    }

    private static void AssertZipArchiveReads(byte[] archive, IReadOnlyList<Item> expected)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.HasCount(expected.Count, zip.Entries);
        for (int i = 0; i < expected.Count; i++)
        {
            ZipArchiveEntry entry = zip.Entries[i];
            Assert.AreEqual(expected[i].Name, entry.FullName);
            Assert.AreEqual(expected[i].Content.Length, entry.Length);
            using Stream content = entry.Open();
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            CollectionAssert.AreEqual(expected[i].Content, copy.ToArray(), "Content of " + expected[i].Name);
        }
    }

    private static Item[] SampleItems()
    {
        return
        [
            new("[Content_Types].xml", Ascii("<?xml version=\"1.0\"?><Types/>")),
            new("ppt/slides/slide1.xml", Compressible(150_000, 2)),
            new("ppt/media/image1.bin", Noise(3_000, 3)),
            new("docProps/empty.xml", []),
            new("ppt/slides/slide2.xml", Compressible(70_000, 5)),
        ];
    }

    // ---- streaming layout (FR-PKG-054, FR-PKG-060) ----

    [TestMethod]
    public void Streaming_NonSeekableOutput_WritesBit3AndSignedDescriptorsAndReadsBack()
    {
        Item[] items = SampleItems();

        byte[] archive = Write(items, s_streaming);

        AssertZipArchiveReads(archive, items);
        ZipDirectory directory = ReadDirectory(archive);
        ZipEntryValidity validity = Evaluate(archive, directory);
        Assert.AreEqual(items.Length, directory.Entries.Length);
        for (int i = 0; i < items.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            LocalHeader local = ReadLocal(archive, entry.LocalHeaderOffset);

            Assert.AreEqual(ZipEntryInfo.DataDescriptorFlag, entry.Flags, "Bit 3 and nothing else in the central header: " + entry.Name);
            Assert.AreEqual(entry.Flags, local.Flags);
            Assert.AreEqual(entry.Method, local.Method);
            Assert.AreEqual(0u, local.Crc, "The local header holds no CRC.");
            Assert.AreEqual(0u, local.CompressedSize);
            Assert.AreEqual(0u, local.UncompressedSize);
            Assert.AreEqual(0, local.ExtraLength);
            Assert.AreEqual(ZipCrc32.Compute(items[i].Content), entry.Crc32);
            Assert.AreEqual(items[i].Content.Length, entry.UncompressedSize);

            ReadOnlySpan<byte> descriptor = archive.AsSpan((int)(local.DataOffset + entry.CompressedSize));
            Assert.AreEqual(DescriptorSignature, BinaryPrimitives.ReadUInt32LittleEndian(descriptor), "The descriptor is signed.");
            Assert.AreEqual(entry.Crc32, BinaryPrimitives.ReadUInt32LittleEndian(descriptor[4..]));
            Assert.AreEqual(entry.CompressedSize, BinaryPrimitives.ReadUInt32LittleEndian(descriptor[8..]));
            Assert.AreEqual(entry.UncompressedSize, BinaryPrimitives.ReadUInt32LittleEndian(descriptor[12..]));

            Assert.IsTrue(validity.Entries[i].IsReadable, entry.Name);
            Assert.AreEqual(local.DataOffset, validity.Entries[i].DataOffset);
            Assert.AreEqual(16, validity.Entries[i].DescriptorLength);
            long next = local.DataOffset + entry.CompressedSize + 16;
            Assert.AreEqual(i + 1 < items.Length ? directory.Entries[i + 1].LocalHeaderOffset : directory.EndRecords.CentralDirectoryOffset, next, "The descriptor ends where the next record starts.");
        }

        Assert.AreEqual((ushort)8, directory.Entries[1].Method);
        Assert.AreEqual((ushort)20, directory.Entries[1].VersionNeeded);
        Assert.IsLessThan(directory.Entries[1].UncompressedSize, directory.Entries[1].CompressedSize);
    }

    [TestMethod]
    public void Streaming_EmptyEntry_IsStoredWithZeroCrcAndSizes()
    {
        byte[] archive = Write([new Item("docProps/empty.xml", []), new Item("a/b.jpg", [], "image/jpeg")], s_streaming);

        ZipDirectory directory = ReadDirectory(archive);
        foreach (ZipEntryInfo entry in directory.Entries)
        {
            Assert.AreEqual((ushort)0, entry.Method, entry.Name);
            Assert.AreEqual(0u, entry.Crc32);
            Assert.AreEqual(0L, entry.CompressedSize);
            Assert.AreEqual(0L, entry.UncompressedSize);
            Assert.AreEqual((ushort)10, entry.VersionNeeded);
            LocalHeader local = ReadLocal(archive, entry.LocalHeaderOffset);
            ReadOnlySpan<byte> descriptor = archive.AsSpan((int)local.DataOffset);
            Assert.AreEqual(DescriptorSignature, BinaryPrimitives.ReadUInt32LittleEndian(descriptor));
            Assert.IsTrue(descriptor[4..16].SequenceEqual(new byte[12]), "CRC and both sizes are 0.");
        }

        AssertZipArchiveReads(archive, [new("docProps/empty.xml", []), new("a/b.jpg", [])]);
    }

    [TestMethod]
    public void BufferedAndStreaming_EmptyEntries_AreStoredWithZeroCrcAndSizes()
    {
        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            foreach (EntryCompression compression in new[] { EntryCompression.Default, EntryCompression.Compress })
            {
                byte[] archive = Write([new Item("a.xml", [], null, compression)], With(mode));

                ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();
                Assert.AreEqual((ushort)0, entry.Method, mode + " " + compression);
                Assert.AreEqual(0u, entry.Crc32);
                Assert.AreEqual(0L, entry.CompressedSize);
                Assert.AreEqual(0L, entry.UncompressedSize);
            }
        }
    }

    [TestMethod]
    public void Streaming_DataReachesTheOutputBeforeTheEntryIsClosed()
    {
        using var target = new MemoryStream();
        using var output = new NonSeekableStream(target);
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, s_streaming, scope);
        Stream entry = writer.CreateEntry("ppt/slides/slide1.xml");

        byte[] content = Noise(300_000, 1);

        entry.Write(content);

        Assert.IsGreaterThan(200_000L, target.Length, "Whole 64 KiB blocks were compressed and written already.");
        entry.Dispose();
        writer.Finish();
        AssertZipArchiveReads(target.ToArray(), [new("ppt/slides/slide1.xml", content)]);
    }

    [TestMethod]
    public void Streaming_OutputDoesNotDependOnTheSizeOfTheCallersWrites()
    {
        Item[] items =
        [
            new("a.xml", Compressible(200_000, 1)),
            new("b.jpg", WithSignature([0xFF, 0xD8, 0xFF, 0xE0], 90_000)),
            new("c.bin", Concat(Ascii("ftypmp42"), Noise(1_000, 4))),
            new("d.xml", Compressible(10, 2)),
        ];

        byte[] whole = Write(items, s_streaming);

        CollectionAssert.AreEqual(whole, Write(items, s_streaming, writeSize: 1_000));
        CollectionAssert.AreEqual(whole, Write(items, s_streaming, writeSize: 7));
        CollectionAssert.AreEqual(whole, Write(items, s_streaming), "Equal input gives equal archives (FR-PKG-063).");
    }

    [TestMethod]
    public void Streaming_AndBuffered_CompressTheDataTheSame()
    {
        Item[] items = [new("a.xml", Compressible(150_000, 1)), new("b.bin", Noise(5_000, 2))];

        ZipDirectory buffered = ReadDirectory(Write(items, With(ZipWriteMode.Buffered)));
        ZipDirectory streamed = ReadDirectory(Write(items, s_streaming));

        for (int i = 0; i < items.Length; i++)
        {
            Assert.AreEqual(buffered.Entries[i].CompressedSize, streamed.Entries[i].CompressedSize);
            Assert.AreEqual(buffered.Entries[i].Method, streamed.Entries[i].Method);
            Assert.AreEqual(buffered.Entries[i].Crc32, streamed.Entries[i].Crc32);
        }
    }

    [TestMethod]
    public void Streaming_StoredLevelZero_WritesTheContentAsItComes()
    {
        Item[] items = [new("a.bin", Noise(200_000, 1)), new("b.xml", Compressible(1_000, 2))];

        byte[] archive = Write(items, With(ZipWriteMode.Streaming, level: 0));

        AssertZipArchiveReads(archive, items);
        ZipDirectory directory = ReadDirectory(archive);
        Assert.IsTrue(directory.Entries.All(static entry => entry.Method == 0 && entry.CompressedSize == entry.UncompressedSize));
    }

    [TestMethod]
    public void Streaming_Utf8Name_SetsBit11AndBit3()
    {
        byte[] archive = Write([new Item("Folien/Übersicht.xml", Compressible(100, 1))], s_streaming);

        ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();

        Assert.AreEqual((ushort)(ZipEntryInfo.Utf8Flag | ZipEntryInfo.DataDescriptorFlag), entry.Flags);
        Assert.AreEqual("Folien/Übersicht.xml", entry.Name);
        AssertZipArchiveReads(archive, [new("Folien/Übersicht.xml", Compressible(100, 1))]);
    }

    [TestMethod]
    public void Streaming_ReportsProgressInBytes()
    {
        var reports = new List<ProgressInfo>();
        using var target = new MemoryStream();
        using (OperationScope scope = NewScope(progress: new SynchronousProgress(reports.Add)))
        {
            scope.Run(s =>
            {
                using var writer = new DeterministicZipWriter(target, s_streaming, s);
                foreach (Item item in SampleItems())
                {
                    using Stream entry = writer.CreateEntry(item.Name);
                    entry.Write(item.Content);
                }

                writer.Finish();
            });
        }

        Assert.IsNotEmpty(reports);
        Assert.IsTrue(reports.All(static report => report.Phase == ProgressPhase.Writing && report.Unit == ProgressUnit.Bytes));
        Assert.AreEqual(target.Length, reports[^1].Completed);
    }

    [TestMethod]
    public void Streaming_CancelledAtEveryOutputWrite_ReleasesBuffers()
    {
        CancellationSweepResult result = CancellationSweep.Run(
            static context =>
            {
                using var target = new MemoryStream();
                using var output = new CheckpointStream(target, context);
                using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Mode = ZipWriteMode.Streaming }, context.Scope);
                foreach (Item item in SampleItems())
                {
                    using Stream entry = writer.CreateEntry(item.Name);
                    entry.Write(item.Content);
                }

                writer.Finish();
            },
            new CancellationSweepOptions { RequireTargetUnchanged = false });

        Assert.IsGreaterThan(5, result.CheckpointCount);
    }

    [TestMethod]
    public void Streaming_AfterAFailureOfTheOutput_TheWriterIsFaulted()
    {
        using var output = new FailingStream(failAfterBytes: 100);
        using OperationScope scope = NewScope();
        var writer = new DeterministicZipWriter(output, s_streaming, scope);
        Stream entry = writer.CreateEntry("a.xml");

        Assert.Throws<IOException>(() => entry.Write(Noise(300_000, 1)));

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("b"));
        entry.Dispose();
        writer.Dispose();
        Assert.AreEqual(0, scope.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Streaming_DisposedWithAnOpenEntry_ReturnsItsBuffers()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        var writer = new DeterministicZipWriter(output, s_streaming, scope);
        Stream entry = writer.CreateEntry("a.xml");
        entry.Write(Compressible(100_000, 1));

        writer.Dispose();
        entry.Dispose();

        Assert.AreEqual(0, scope.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Streaming_UnzipTest_AcceptsTheArchive()
    {
        string? unzip = FindOnPath("unzip");
        if (unzip is null)
        {
            Assert.Inconclusive("unzip is not installed; the Linux leg of CI runs this check.");
            return;
        }

        string directory = Path.Combine(Path.GetTempPath(), "powersharp-zip-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "streamed.zip");
            File.WriteAllBytes(path, Write(SampleItems(), s_streaming));
            string zip64 = Path.Combine(directory, "streamed64.zip");
            File.WriteAllBytes(zip64, Write(SampleItems(), With(ZipWriteMode.Streaming, Zip64Mode.Always)));

            foreach (string archive in new[] { path, zip64 })
            {
                using Process process = Process.Start(new ProcessStartInfo(unzip, ["-t", archive]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
                string text = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                Assert.AreEqual(0, process.ExitCode, text);
                StringAssert.Contains(text, "No errors detected");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ---- Zip64 in streaming mode (FR-PKG-058, FR-PKG-060) ----

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Streaming_Zip64Always_WritesZeroSizesInTheLocalZip64FieldAndWideDescriptors()
    {
        Item[] items = [new("a.xml", Compressible(5_000, 1)), new("b.xml", [])];

        byte[] archive = Write(items, With(ZipWriteMode.Streaming, Zip64Mode.Always));

        AssertZipArchiveReads(archive, items);
        ZipDirectory directory = ReadDirectory(archive);
        ZipEntryValidity validity = Evaluate(archive, directory);
        Assert.IsTrue(directory.EndRecords.UsesZip64);
        for (int i = 0; i < items.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            LocalHeader local = ReadLocal(archive, entry.LocalHeaderOffset);
            Assert.IsTrue(entry.UsesZip64);
            Assert.AreEqual((ushort)45, local.Version);
            Assert.AreEqual((ushort)45, entry.VersionNeeded);
            Assert.AreEqual(ZipEntryInfo.DataDescriptorFlag, local.Flags);
            Assert.AreEqual(20, local.ExtraLength);
            Assert.AreEqual(0u, local.CompressedSize);
            ReadOnlySpan<byte> extra = archive.AsSpan((int)(local.Offset + LocalFixed + local.NameLength), 20);
            Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(extra));
            Assert.AreEqual((ushort)16, BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]));
            Assert.IsTrue(extra[4..].SequenceEqual(new byte[16]), "The Zip64 field of a streamed local header holds zero sizes.");

            ReadOnlySpan<byte> descriptor = archive.AsSpan((int)(local.DataOffset + entry.CompressedSize));
            Assert.AreEqual(DescriptorSignature, BinaryPrimitives.ReadUInt32LittleEndian(descriptor));
            Assert.AreEqual(entry.CompressedSize, BinaryPrimitives.ReadInt64LittleEndian(descriptor[8..]));
            Assert.AreEqual(entry.UncompressedSize, BinaryPrimitives.ReadInt64LittleEndian(descriptor[16..]));
            Assert.AreEqual(24, validity.Entries[i].DescriptorLength);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Streaming_Zip64IfNecessary_WritesAWideDescriptorOnlyForAnEntryThatNeedsIt()
    {
        Item[] items = [new("small.bin", Noise(20, 1)), new("large.bin", Noise(300, 2)), new("small2.bin", Noise(20, 3))];

        // The threshold is lowered to 100 bytes so that "large.bin" counts as an entry of 4 GiB or more.
        byte[] archive = Write(items, With(ZipWriteMode.Streaming, level: 0), static writer => writer.Zip64Threshold = 100);

        AssertZipArchiveReads(archive, items);
        ZipDirectory directory = ReadDirectory(archive);
        ZipEntryValidity validity = Evaluate(archive, directory);
        Assert.IsFalse(directory.Entries[0].UsesZip64);
        Assert.IsTrue(directory.Entries[1].UsesZip64, "The central header of the large entry carries the Zip64 sizes.");
        Assert.AreEqual(300L, directory.Entries[1].UncompressedSize);
        Assert.AreEqual(16, validity.Entries[0].DescriptorLength);
        Assert.AreEqual(24, validity.Entries[1].DescriptorLength);
        Assert.AreEqual(0, ReadLocal(archive, directory.Entries[1].LocalHeaderOffset).ExtraLength, "The local header was written before the size was known.");
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Streaming_Zip64IfNecessary_AnOffsetPastTheThresholdGoesToTheCentralZip64Field()
    {
        Item[] items = [new("a.bin", Noise(90, 1)), new("b.bin", Noise(10, 2))];

        byte[] archive = Write(items, With(ZipWriteMode.Streaming, level: 0), static writer => writer.Zip64Threshold = 100);

        AssertZipArchiveReads(archive, items);
        ZipDirectory directory = ReadDirectory(archive);
        Assert.IsFalse(directory.Entries[0].UsesZip64);
        Assert.IsTrue(directory.Entries[1].UsesZip64);
        Assert.IsGreaterThan(100L, directory.Entries[1].LocalHeaderOffset);
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Streaming_Zip64Never_AnEntryThatReachesTheThreshold_FailsWithPS0620AsSoonAsItDoes()
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, With(ZipWriteMode.Streaming, Zip64Mode.Never, level: 0), scope) { Zip64Threshold = 100 };
        Stream entry = writer.CreateEntry("ppt/media/big.bin");
        entry.Write(Noise(60, 2));

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => entry.Write(Noise(40, 3)));

        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.AreEqual("ppt/media/big.bin", exception.Location?.PartName);
        Assert.AreEqual("PS0620", sink.Diagnostics.Single().Code.Value, "Reported once, before the throw.");
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("next"));
        entry.Dispose();
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Streaming_Zip64Never_AnUncompressedSizeThatReachesTheThreshold_FailsEvenWhenTheDataShrinks()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, With(ZipWriteMode.Streaming, Zip64Mode.Never), scope) { Zip64Threshold = 1_000 };
        Stream entry = writer.CreateEntry("zeros.xml");

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => entry.Write(new byte[1_000]));

        Assert.AreEqual("PS0620", exception.Code.Value);
        entry.Dispose();
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Streaming_Zip64Never_AnOffsetPastTheThreshold_FailsAtTheNextEntry()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, With(ZipWriteMode.Streaming, Zip64Mode.Never, level: 0), scope) { Zip64Threshold = 100 };
        using (Stream first = writer.CreateEntry("first"))
        {
            first.Write(Noise(60, 3));
        }

        Stream second = writer.CreateEntry("second");

        // The first entry takes 30 + 5 bytes of header, 60 of data and 16 of descriptor; the header of the second is written with its first byte.
        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => second.WriteByte(1));
        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.AreEqual(111L, exception.Location?.ByteOffset);
        second.Dispose();
    }

    // ---- incompressible content (FR-PKG-056) ----

    public static IEnumerable<object[]> Signatures()
    {
        yield return ["JPEG", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00 }];
        yield return ["PNG", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D }];
        yield return ["GIF87a", Ascii("GIF87a")];
        yield return ["GIF89a", Ascii("GIF89a")];
        yield return ["WebP", Concat(Ascii("RIFF"), [0x10, 0x27, 0x00, 0x00], Ascii("WEBPVP8 "))];
        yield return ["MP3 ID3", Ascii("ID3\u0004\0\0\0\0\0\0")];
        yield return ["MP3 frame MPEG-1", new byte[] { 0xFF, 0xFB, 0x90, 0x64 }];
        yield return ["MP3 frame MPEG-2", new byte[] { 0xFF, 0xF3, 0x48, 0xC4 }];
        yield return ["MP4", Concat([0x00, 0x00, 0x00, 0x18], Ascii("ftypmp42"), [0, 0, 0, 0])];
        yield return ["M4A", Concat([0x00, 0x00, 0x00, 0x20], Ascii("ftypM4A "), [0, 0, 0, 0])];
        yield return ["ASF (WMA, WMV)", new byte[] { 0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C, 0x01 }];
        yield return ["ZIP", Ascii("PK\u0003\u0004\u0014\0")];
        yield return ["WOFF", Ascii("wOFF\0\u0001\0\0")];
        yield return ["WOFF2", Ascii("wOF2\0\u0001\0\0")];
    }

    [TestMethod]
    [DynamicData(nameof(Signatures))]
    [Requirement("FR-PKG-056")]
    public void Signature_OfACompressedFormat_StoresTheEntryInBothModes(string format, byte[] signature)
    {
        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            // A name that says nothing about the content, and no content type: the first bytes decide.
            var item = new Item("ppt/media/blob.dat", WithSignature(signature));

            byte[] archive = Write([item], With(mode));

            ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();
            Assert.AreEqual((ushort)0, entry.Method, format + " " + mode);
            Assert.AreEqual(entry.UncompressedSize, entry.CompressedSize);
            Assert.AreEqual((ushort)10, entry.VersionNeeded);
            AssertZipArchiveReads(archive, [item]);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Signatures))]
    [Requirement("FR-PKG-056")]
    public void Signature_OfACompressedFormat_IsDeflatedWhenThePolicyIsCompressOrTheEntryAsksForIt(string format, byte[] signature)
    {
        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            var item = new Item("blob.dat", WithSignature(signature));

            ZipEntryInfo byPolicy = ReadDirectory(Write([item], With(mode, policy: IncompressibleContentPolicy.Compress))).Entries.Single();
            ZipEntryInfo byEntry = ReadDirectory(Write([item with { Compression = EntryCompression.Compress }], With(mode))).Entries.Single();

            Assert.AreEqual((ushort)8, byPolicy.Method, format + " " + mode);
            Assert.AreEqual((ushort)8, byEntry.Method, format + " " + mode);
            Assert.IsLessThan(byPolicy.UncompressedSize, byPolicy.CompressedSize);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void Signature_OfAJpegAndAnMp4_IsStoredWithTheContentFollowingTheHeaderUnchanged()
    {
        // The two formats that the task's acceptance test names, with more than one block of data after the signature.
        byte[] jpeg = Concat([0xFF, 0xD8, 0xFF, 0xE0], Compressible(200_000, 3));
        byte[] mp4 = Concat([0, 0, 0, 0x18], Ascii("ftypisom"), Compressible(150_000, 4));
        Item[] items = [new("ppt/media/image1.jpeg", jpeg), new("ppt/media/media1.mp4", mp4), new("ppt/slides/slide1.xml", Compressible(30_000, 5))];

        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            byte[] archive = Write(items, With(mode));

            ZipDirectory directory = ReadDirectory(archive);
            Assert.AreEqual((ushort)0, directory.Entries[0].Method, "JPEG is stored (" + mode + ").");
            Assert.AreEqual((ushort)0, directory.Entries[1].Method, "MP4 is stored (" + mode + ").");
            Assert.AreEqual((ushort)8, directory.Entries[2].Method, "XML is deflated.");
            Assert.AreEqual(jpeg.Length, directory.Entries[0].CompressedSize);
            AssertZipArchiveReads(archive, items);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void Signature_SplitAcrossManySmallWrites_IsStillRecognized()
    {
        Item[] items = [new("a.dat", Concat([0xFF, 0xD8, 0xFF, 0xE0], Compressible(5_000, 1))), new("b.dat", Concat([0, 0, 0, 0x18], Ascii("ftypmp42"), Compressible(5_000, 2)))];

        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            byte[] archive = Write(items, With(mode), writeSize: 1);

            Assert.IsTrue(ReadDirectory(archive).Entries.All(static entry => entry.Method == 0));
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void Signature_OnlyTheStartOfTheContentCounts()
    {
        // A JPEG marker in the middle, a signature that is cut short, and text that merely mentions a format.
        Item[] items =
        [
            new("a.dat", Concat(Compressible(100, 1), [0xFF, 0xD8, 0xFF, 0xE0], Compressible(5_000, 2))),
            new("b.dat", Concat([0xFF, 0xD8], Compressible(5_000, 3))),
            new("c.dat", Concat(Ascii("PK"), Compressible(5_000, 4))),
            new("d.dat", Concat(Ascii("GIF9"), Compressible(5_000, 5))),
            new("e.dat", Concat(Ascii("ID"), Compressible(5_000, 6))),
            new("f.dat", Concat([0xFF, 0xFB, 0xF0, 0x00], Compressible(5_000, 7))),
            new("g.xml", Ascii("<?xml version=\"1.0\"?>" + new string('a', 4_000))),
        ];

        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            ZipDirectory directory = ReadDirectory(Write(items, With(mode)));

            Assert.IsTrue(directory.Entries.All(static entry => entry.Method == 8), mode.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void Signature_OfAnEntryShorterThanTheSignatureOrJustAsLong_IsDecidedOnWhatIsThere()
    {
        Item[] items =
        [
            new("a.dat", [0xFF, 0xD8, 0xFF]),
            new("b.dat", Ascii("GIF89a")),
            new("c.dat", [0xFF, 0xD8]),
            new("d.dat", Ascii("wOF")),
        ];

        ZipDirectory directory = ReadDirectory(Write(items, s_streaming));

        Assert.AreEqual((ushort)0, directory.Entries[0].Method);
        Assert.AreEqual((ushort)0, directory.Entries[1].Method);
        Assert.AreEqual((ushort)8, directory.Entries[2].Method);
        Assert.AreEqual((ushort)8, directory.Entries[3].Method);
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void ContentTypeHint_OfACompressedFormat_StoresTheEntryWhateverItsContent()
    {
        foreach (string? contentType in new[] { "image/jpeg", "IMAGE/PNG", "image/gif", "image/webp", "audio/mpeg", "video/mp4; codecs=\"avc1.42E01E\"", " audio/x-ms-wma ", "video/x-ms-wmv", "font/woff", "font/woff2", "application/zip", "application/vnd.openxmlformats-officedocument.presentationml.presentation", "application/vnd.oasis.opendocument.presentation" })
        {
            foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
            {
                byte[] archive = Write([new Item("x.dat", Compressible(70_000, 1), contentType)], With(mode));

                ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();
                Assert.AreEqual((ushort)0, entry.Method, contentType + " " + mode);
                Assert.AreEqual(70_000L, entry.CompressedSize);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void ContentTypeHint_OfOtherContent_DoesNotStoreTheEntry()
    {
        foreach (string? contentType in new[] { null, "", "  ", ";", "application/xml", "text/xml; charset=utf-8", "image/svg+xml", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", "application/vnd.oasis.opendocument.text-flat-xml", "application/vnd.openxmlformats-officedocument.oleObject", "image/bmp", "audio/wav" })
        {
            byte[] archive = Write([new Item("x.dat", Compressible(5_000, 1), contentType)], s_streaming);

            Assert.AreEqual((ushort)8, ReadDirectory(archive).Entries.Single().Method, contentType ?? "(null)");
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void ContentTypeHint_IsIgnoredWhenThePolicyIsCompressOrTheEntryAsksForCompression()
    {
        byte[] content = Compressible(5_000, 1);

        byte[] byPolicy = Write([new Item("x.dat", content, "image/jpeg")], With(ZipWriteMode.Streaming, policy: IncompressibleContentPolicy.Compress));
        byte[] byEntry = Write([new Item("x.dat", content, "image/jpeg", EntryCompression.Compress)], s_streaming);
        byte[] stored = Write([new Item("x.dat", content, "text/xml", EntryCompression.Store)], s_streaming);

        Assert.AreEqual((ushort)8, ReadDirectory(byPolicy).Entries.Single().Method);
        Assert.AreEqual((ushort)8, ReadDirectory(byEntry).Entries.Single().Method);
        Assert.AreEqual((ushort)0, ReadDirectory(stored).Entries.Single().Method);
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void IncompressibleContent_Decision_FollowsTheEntryThePolicyAndTheType()
    {
        Assert.AreEqual(StoreDecision.Store, IncompressibleContent.Decide(EntryCompression.Store, IncompressibleContentPolicy.Compress, null));
        Assert.AreEqual(StoreDecision.Deflate, IncompressibleContent.Decide(EntryCompression.Compress, IncompressibleContentPolicy.Store, "image/jpeg"));
        Assert.AreEqual(StoreDecision.Deflate, IncompressibleContent.Decide(EntryCompression.Default, IncompressibleContentPolicy.Compress, "image/jpeg"));
        Assert.AreEqual(StoreDecision.Store, IncompressibleContent.Decide(EntryCompression.Default, IncompressibleContentPolicy.Store, "image/jpeg"));
        Assert.AreEqual(StoreDecision.Sniff, IncompressibleContent.Decide(EntryCompression.Default, IncompressibleContentPolicy.Store, "application/xml"));
        Assert.AreEqual(StoreDecision.Sniff, IncompressibleContent.Decide(EntryCompression.Default, IncompressibleContentPolicy.Store, null));
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void IncompressibleContent_Signature_ChecksTheExactBytes()
    {
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature([]));
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature([0xFF, 0xD8]));
        Assert.IsTrue(IncompressibleContent.HasIncompressibleSignature([0xFF, 0xD8, 0xFF]));
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(Ascii("GIF8")));
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(Ascii("GIF88a")));
        Assert.IsTrue(IncompressibleContent.HasIncompressibleSignature(Ascii("GIF87a")));
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(Concat(Ascii("RIFF"), [0, 0, 0, 0], Ascii("WAVE"))), "WAV is not WebP.");
        Assert.IsTrue(IncompressibleContent.HasIncompressibleSignature(Concat(Ascii("RIFF"), [0, 0, 0, 0], Ascii("WEBP"))));
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0B }), "PNG needs all eight bytes.");
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(new byte[] { 0xFF, 0xFB, 0xF0, 0x00 }), "Bitrate index 15 is invalid.");
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(new byte[] { 0xFF, 0xFB, 0x9C, 0x00 }), "Sample rate index 3 is reserved.");
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(new byte[] { 0xFF, 0xE9, 0x90, 0x00 }), "Layer II is not MP3.");
        Assert.IsFalse(IncompressibleContent.HasIncompressibleSignature(Concat([0, 0, 0, 0x18], Ascii("moov"))));
    }

    [TestMethod]
    [Requirement("FR-PKG-056")]
    public void IncompressibleContent_ContentType_IsMatchedOnTheMediaTypeAlone()
    {
        Assert.IsTrue(IncompressibleContent.IsIncompressibleContentType("Image/JPEG"));
        Assert.IsTrue(IncompressibleContent.IsIncompressibleContentType("image/jpeg;q=0.9"));
        Assert.IsFalse(IncompressibleContent.IsIncompressibleContentType("image/jpegx"));
        Assert.IsFalse(IncompressibleContent.IsIncompressibleContentType(null));
        Assert.IsFalse(IncompressibleContent.IsIncompressibleContentType(new string('a', 500)));
    }

    // ---- the ODF mimetype entry (FR-PKG-064) ----

    public static IEnumerable<object[]> ModesAndZip64()
    {
        foreach (ZipWriteMode mode in new[] { ZipWriteMode.Buffered, ZipWriteMode.Streaming })
        {
            foreach (Zip64Mode zip64 in new[] { Zip64Mode.Never, Zip64Mode.IfNecessary, Zip64Mode.Always })
            {
                yield return [mode, zip64];
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(ModesAndZip64))]
    [Requirement("FR-PKG-064")]
    public void OdfMimetype_FirstEntryStored_HasNoExtraFieldAndNoDescriptor(ZipWriteMode mode, Zip64Mode zip64)
    {
        byte[] mimetype = Ascii("application/vnd.oasis.opendocument.presentation");
        Item[] items =
        [
            new("mimetype", mimetype, null, EntryCompression.Store),
            new("content.xml", Compressible(20_000, 1)),
            new("META-INF/manifest.xml", Compressible(1_000, 2)),
        ];

        byte[] archive = Write(items, With(mode, zip64));

        // Where ODF readers look for it: "PK", the name at offset 30 and the content right behind it.
        Assert.AreEqual("PK\u0003\u0004", Encoding.ASCII.GetString(archive, 0, 4));
        Assert.AreEqual("mimetype", Encoding.ASCII.GetString(archive, 30, 8));
        CollectionAssert.AreEqual(mimetype, archive.AsSpan(38, mimetype.Length).ToArray());
        LocalHeader local = ReadLocal(archive, 0);
        Assert.AreEqual((ushort)0, local.Flags, "No bit 3.");
        Assert.AreEqual((ushort)0, local.Method);
        Assert.AreEqual(0, local.ExtraLength, "No extra field, whatever the Zip64 mode.");
        Assert.AreEqual((ushort)10, local.Version);
        Assert.AreEqual(ZipCrc32.Compute(mimetype), local.Crc);
        Assert.AreEqual((uint)mimetype.Length, local.CompressedSize);
        Assert.AreEqual((uint)mimetype.Length, local.UncompressedSize);

        ZipDirectory directory = ReadDirectory(archive);
        ZipEntryInfo entry = directory.Entries[0];
        Assert.AreEqual((ushort)0, entry.Flags);
        Assert.AreEqual((ushort)10, entry.VersionNeeded);
        Assert.IsFalse(entry.UsesZip64);
        Assert.AreEqual(local.DataOffset + mimetype.Length, directory.Entries[1].LocalHeaderOffset, "The next local header follows the data directly: no descriptor.");
        Assert.AreEqual(0, ZipRecordExtraLength(archive, entry), "No extra field in the central header either.");

        bool streaming = mode == ZipWriteMode.Streaming;
        Assert.AreEqual(streaming ? ZipEntryInfo.DataDescriptorFlag : (ushort)0, directory.Entries[1].Flags, "The other entries follow the mode.");
        Assert.AreEqual(zip64 == Zip64Mode.Always, directory.Entries[1].UsesZip64);
        AssertZipArchiveReads(archive, items);
    }

    [TestMethod]
    [Requirement("FR-PKG-064")]
    public void OdfMimetype_NotFirstOrNotStored_FollowsTheModeLikeAnyEntry()
    {
        byte[] mimetype = Ascii("application/vnd.oasis.opendocument.presentation");

        ZipDirectory second = ReadDirectory(Write([new Item("a.xml", [1]), new Item("mimetype", mimetype, null, EntryCompression.Store)], s_streaming));
        ZipDirectory deflated = ReadDirectory(Write([new Item("mimetype", Compressible(2_000, 1))], s_streaming));

        Assert.AreEqual(ZipEntryInfo.DataDescriptorFlag, second.Entries[1].Flags);
        Assert.AreEqual(ZipEntryInfo.DataDescriptorFlag, deflated.Entries[0].Flags);
        Assert.AreEqual((ushort)8, deflated.Entries[0].Method);
    }

    [TestMethod]
    [Requirement("FR-PKG-064")]
    public void OdfMimetype_IsReadBackByZipArchiveFromANonSeekableStreamingWrite()
    {
        Item[] items = [new("mimetype", Ascii("application/vnd.oasis.opendocument.text"), null, EntryCompression.Store), new("content.xml", Compressible(1_000, 1))];

        byte[] archive = Write(items, s_streaming);

        AssertZipArchiveReads(archive, items);
        Assert.IsTrue(Evaluate(archive, ReadDirectory(archive)).Entries.All(static state => state.IsReadable));
    }

    // ---- helpers ----

    private static int ZipRecordExtraLength(byte[] archive, ZipEntryInfo entry)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan((int)entry.CentralHeaderOffset + 30));
    }

    private static string? FindOnPath(string tool)
    {
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(directory.Trim(), name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private sealed class SynchronousProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            handler(value);
        }
    }

    /// <summary>A pipe-like output: it can only be written forward, and every attempt to seek or to ask for the length or position fails.</summary>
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

    /// <summary>An output that fails once more than a number of bytes were written.</summary>
    private sealed class FailingStream(int failAfterBytes) : Stream
    {
        private long _written;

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
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _written += buffer.Length;
            if (_written > failAfterBytes)
            {
                throw new IOException("The output failed.");
            }
        }
    }

    /// <summary>An output that passes a checkpoint of the cancellation sweep before every write.</summary>
    private sealed class CheckpointStream(Stream inner, CancellationSweepContext context) : Stream
    {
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
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            context.Checkpoint();
            inner.Write(buffer);
        }
    }
}
