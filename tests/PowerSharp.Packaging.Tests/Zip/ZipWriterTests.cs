// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Cancellation;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="DeterministicZipWriter"/>, <see cref="ZipWriteOptions"/> and <see cref="ZipRecordWriter"/> in buffered mode (T06.01.06,
/// FR-PKG-050 to FR-PKG-055, FR-PKG-057 to FR-PKG-059, FR-PKG-062, FR-PKG-065, FR-PKG-066, SR-PKG-012, SR-PKG-013). Every archive is read back
/// with the repository's pre-scan (<see cref="ZipDirectory"/>) and with <see cref="ZipArchive"/>; header bytes are checked field by field;
/// Zip64 runs on small archives through <see cref="DeterministicZipWriter.Zip64Threshold"/> and on real 70,000-entry archives; a golden
/// SHA-256 pins the bytes of a fixed input set.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-050")]
public sealed class ZipWriterTests
{
    // SHA-256 of GoldenEntries at level 0: stored entries do not depend on the Deflate encoder, so this value holds on every runtime.
    private const string GoldenStoredSha256 = "8178d2d7f24fffff80288d120e01d67daf567561843c2c682bd452b4a657bb99";

    // SHA-256 of GoldenEntries at the default level 6. It pins the runtime's Deflate encoder (zlib-ng in System.IO.Compression); a change of
    // the runtime that changes the compressed bytes fails here, which is the report FR-PKG-063 asks for (T06.01.08 compares the Tier 1 RIDs).
    private const string GoldenDeflatedSha256 = "6038945adadcc31efdb17aa9df9121e665b2be781565e9cac5c1f98eef8bac99";

    private static readonly DateTime s_epoch = new(1980, 1, 1);

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null, IProgress<ProgressInfo>? progress = null, CancellationToken cancellation = default)
    {
        return new OperationScope(
            ResourceLimits.Server,
            new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()),
            progress,
            cancellation: cancellation);
    }

    private static byte[] Text(string value)
    {
        return Encoding.UTF8.GetBytes(value);
    }

    private static byte[] Compressible(int length, int seed)
    {
        // Text-like content that Deflate shrinks: words from a small vocabulary in a pseudo-random but fixed order.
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

    private static (string Name, byte[] Content)[] GoldenEntries()
    {
        return
        [
            ("[Content_Types].xml", Text("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>")),
            ("_rels/.rels", Text("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>")),
            ("ppt/presentation.xml", Compressible(5_000, 1)),
            ("ppt/slides/slide1.xml", Compressible(150_000, 2)),
            ("ppt/media/image1.bin", Noise(3_000, 3)),
            ("docProps/empty.xml", []),
        ];
    }

    private static byte[] WriteArchive(IEnumerable<(string Name, byte[] Content)> entries, ZipWriteOptions? options = null, OperationScope? scope = null, Action<DeterministicZipWriter>? configure = null)
    {
        using var output = new MemoryStream();
        using OperationScope owned = scope ?? NewScope();
        using (var writer = new DeterministicZipWriter(output, options ?? ZipWriteOptions.Default, owned))
        {
            configure?.Invoke(writer);
            foreach ((string name, byte[] content) in entries)
            {
                using Stream entry = writer.CreateEntry(name);
                entry.Write(content);
            }

            writer.Finish();
        }

        return output.ToArray();
    }

    private static ZipDirectory ReadDirectory(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using OperationScope scope = NewScope();
        return ZipDirectory.Read(stream, scope);
    }

    private static void AssertZipArchiveReads(byte[] archive, IReadOnlyList<(string Name, byte[] Content)> expected)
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

    private static string Sha256(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static ushort U16(byte[] data, long offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan((int)offset));
    }

    private static uint U32(byte[] data, long offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)offset));
    }

    private static ulong U64(byte[] data, long offset)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan((int)offset));
    }

    // ---- round trips: ZipArchive and the pre-scan ----

    [TestMethod]
    public void Write_MixedEntries_ZipArchiveReadsEveryEntryInOrder()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();

        byte[] archive = WriteArchive(entries);

        AssertZipArchiveReads(archive, entries);
    }

    [TestMethod]
    [Requirement("FR-PKG-052")]
    [Requirement("FR-PKG-053")]
    public void Write_MixedEntries_PreScanReadsTheFixedFields()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();

        ZipDirectory directory = ReadDirectory(WriteArchive(entries));

        Assert.AreEqual(entries.Length, directory.Entries.Length);
        Assert.IsFalse(directory.EndRecords.UsesZip64);
        Assert.AreEqual(0, directory.EndRecords.CommentLength);
        for (int i = 0; i < entries.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            bool empty = entries[i].Content.Length == 0;
            Assert.AreEqual(entries[i].Name, entry.Name);
            Assert.AreEqual(ZipNameSource.Ascii, entry.NameSource);
            Assert.AreEqual((ushort)(empty ? 0 : 8), entry.Method, entry.Name);
            Assert.AreEqual((ushort)20, entry.VersionMadeBy, "Host 0 (MS-DOS), specification 2.0.");
            Assert.AreEqual((ushort)(empty ? 10 : 20), entry.VersionNeeded);
            Assert.AreEqual((ushort)0, entry.Flags);
            Assert.AreEqual((ushort)0x0021, entry.DosDate, "1980-01-01 (SR-PKG-013).");
            Assert.AreEqual((ushort)0x0000, entry.DosTime);
            Assert.AreEqual(ZipCrc32.Compute(entries[i].Content), entry.Crc32);
            Assert.AreEqual(entries[i].Content.Length, entry.UncompressedSize);
            Assert.AreEqual((ushort)0, entry.InternalAttributes);
            Assert.AreEqual(0u, entry.ExternalAttributes);
            Assert.IsFalse(entry.UsesZip64);
        }

        Assert.AreEqual(0, directory.Entries[0].LocalHeaderOffset);
    }

    [TestMethod]
    public void Write_LargeEntryAcrossManyBlocks_RoundTripsAndKeepsTheCrc()
    {
        (string, byte[])[] entries = [("big.xml", Compressible(1_000_000, 7)), ("noise.bin", Noise(200_000, 8))];

        byte[] archive = WriteArchive(entries);

        AssertZipArchiveReads(archive, entries);
        ZipDirectory directory = ReadDirectory(archive);
        Assert.AreEqual(ZipCrc32.Compute(entries[0].Item2), directory.Entries[0].Crc32);
        Assert.IsLessThan(500_000L, directory.Entries[0].CompressedSize, "Text-like content is deflated.");
    }

    [TestMethod]
    public void Write_ToNonSeekableOutput_GivesTheSameBytes()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();
        byte[] expected = WriteArchive(entries);

        using var target = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new DeterministicZipWriter(TestStreams.NonSeekable(target), ZipWriteOptions.Default, scope))
        {
            foreach ((string name, byte[] content) in entries)
            {
                using Stream entry = writer.CreateEntry(name);
                entry.Write(content);
            }

            writer.Finish();
        }

        CollectionAssert.AreEqual(expected, target.ToArray());
    }

    // ---- SR-PKG-012, SR-PKG-013: header bytes ----

    [TestMethod]
    [Requirement("SR-PKG-012")]
    [Requirement("FR-PKG-066")]
    public void Write_StoredEntry_HeaderBytesMatchTheExpectedFields()
    {
        byte[] content = Text("hello");
        uint crc = ZipCrc32.Compute(content);

        byte[] archive = WriteArchive([("a.txt", content)], new ZipWriteOptions { CompressionLevel = 0 });

        using var expected = new MemoryStream();
        var w = new BinaryWriter(expected);
        // Local file header (APPNOTE 4.3.7).
        w.Write(0x04034B50u);
        w.Write((ushort)10); // version needed: stored
        w.Write((ushort)0); // flags
        w.Write((ushort)0); // method: stored
        w.Write((ushort)0x0000); // time
        w.Write((ushort)0x0021); // date: 1980-01-01
        w.Write(crc);
        w.Write(5u); // compressed size
        w.Write(5u); // uncompressed size
        w.Write((ushort)5); // name length
        w.Write((ushort)0); // extra length
        w.Write(Text("a.txt"));
        w.Write(content);
        // Central directory header (APPNOTE 4.3.12).
        w.Write(0x02014B50u);
        w.Write((ushort)20); // version made by: MS-DOS, 2.0
        w.Write((ushort)10);
        w.Write((ushort)0);
        w.Write((ushort)0);
        w.Write((ushort)0x0000);
        w.Write((ushort)0x0021);
        w.Write(crc);
        w.Write(5u);
        w.Write(5u);
        w.Write((ushort)5);
        w.Write((ushort)0); // extra length
        w.Write((ushort)0); // comment length
        w.Write((ushort)0); // disk number start
        w.Write((ushort)0); // internal attributes
        w.Write(0u); // external attributes
        w.Write(0u); // local header offset
        w.Write(Text("a.txt"));
        // End of central directory record (APPNOTE 4.3.16).
        w.Write(0x06054B50u);
        w.Write((ushort)0);
        w.Write((ushort)0);
        w.Write((ushort)1);
        w.Write((ushort)1);
        w.Write(51u); // directory size: 46 + 5
        w.Write(40u); // directory offset: 30 + 5 + 5
        w.Write((ushort)0); // comment length
        w.Flush();

        CollectionAssert.AreEqual(expected.ToArray(), archive);
    }

    [TestMethod]
    [Requirement("FR-PKG-053")]
    public void Write_DeflatedEntry_LocalHeaderHoldsTheFinalCrcAndSizesAndNoDescriptor()
    {
        byte[] content = Compressible(10_000, 4);

        byte[] archive = WriteArchive([("x.xml", content)]);

        ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();
        Assert.AreEqual(0x04034B50u, U32(archive, 0));
        Assert.AreEqual((ushort)20, U16(archive, 4), "Version needed: Deflate.");
        Assert.AreEqual((ushort)0, U16(archive, 6), "No bit 3: buffered mode writes no data descriptor (FR-PKG-059).");
        Assert.AreEqual((ushort)8, U16(archive, 8));
        Assert.AreEqual(ZipCrc32.Compute(content), U32(archive, 14));
        Assert.AreEqual((uint)entry.CompressedSize, U32(archive, 18));
        Assert.AreEqual((uint)content.Length, U32(archive, 22));
        Assert.AreEqual((ushort)0, U16(archive, 28));
        long dataEnd = 30 + 5 + entry.CompressedSize;
        Assert.AreEqual(0x02014B50u, U32(archive, dataEnd), "The central directory follows the data directly.");
    }

    [TestMethod]
    [Requirement("SR-PKG-013")]
    [Requirement("FR-PKG-052")]
    public void Write_EntryTimestamp_IsEncodedAsDosDateAndTime()
    {
        var options = new ZipWriteOptions { EntryTimestamp = new DateTime(2024, 6, 15, 13, 45, 31, 900, DateTimeKind.Utc) };

        ZipEntryInfo entry = ReadDirectory(WriteArchive([("a", [1])], options)).Entries.Single();

        Assert.AreEqual((ushort)(((2024 - 1980) << 9) | (6 << 5) | 15), entry.DosDate);
        Assert.AreEqual((ushort)((13 << 11) | (45 << 5) | 15), entry.DosTime, "Seconds are halved and rounded down.");
        Assert.AreEqual(new DateTime(2024, 6, 15, 13, 45, 30), entry.LastModified);
    }

    [TestMethod]
    [Requirement("SR-PKG-013")]
    public void ToDosDateTime_LastRepresentableInstant_Encodes()
    {
        (ushort time, ushort date) = ZipRecordWriter.ToDosDateTime(ZipWriteOptions.MaxEntryTimestamp);

        Assert.AreEqual((ushort)((127 << 9) | (12 << 5) | 31), date);
        Assert.AreEqual((ushort)((23 << 11) | (59 << 5) | 29), time);
    }

    [TestMethod]
    [Requirement("FR-PKG-054")]
    public void Write_NonAsciiName_SetsBit11AndRoundTrips()
    {
        (string, byte[])[] entries = [("Folien/Übersicht.xml", Text("x")), ("ascii.xml", Text("y"))];

        byte[] archive = WriteArchive(entries);

        ZipDirectory directory = ReadDirectory(archive);
        Assert.AreEqual((ushort)0x0800, directory.Entries[0].Flags);
        Assert.AreEqual(ZipNameSource.Utf8Flag, directory.Entries[0].NameSource);
        Assert.AreEqual("Folien/Übersicht.xml", directory.Entries[0].Name);
        Assert.AreEqual((ushort)0, directory.Entries[1].Flags);
        AssertZipArchiveReads(archive, entries);
    }

    // ---- FR-PKG-055, FR-PKG-057: methods and levels ----

    [TestMethod]
    [Requirement("FR-PKG-055")]
    public void Write_LevelZero_StoresEveryEntry()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();

        byte[] archive = WriteArchive(entries, new ZipWriteOptions { CompressionLevel = 0 });

        ZipDirectory directory = ReadDirectory(archive);
        Assert.IsTrue(directory.Entries.All(static entry => entry.Method == 0 && entry.CompressedSize == entry.UncompressedSize && entry.VersionNeeded == 10));
        AssertZipArchiveReads(archive, entries);
    }

    [TestMethod]
    [Requirement("FR-PKG-055")]
    [DataRow(1)]
    [DataRow(6)]
    [DataRow(9)]
    public void Write_Level_DeflatesWithTheZlibLevelOfTheSameNumber(int level)
    {
        byte[] content = Compressible(40_000, level);
        byte[] archive = WriteArchive([("a.xml", content)], new ZipWriteOptions { CompressionLevel = level });

        using var reference = new MemoryStream();
        using (var deflate = new DeflateStream(reference, new ZLibCompressionOptions { CompressionLevel = level, CompressionStrategy = ZLibCompressionStrategy.Default }, leaveOpen: true))
        {
            deflate.Write(content);
        }

        ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();
        Assert.AreEqual((ushort)8, entry.Method);
        byte[] data = archive.AsSpan(30 + 5, (int)entry.CompressedSize).ToArray();
        CollectionAssert.AreEqual(reference.ToArray(), data, "The data is the runtime encoder's output at that level and the default strategy.");
    }

    [TestMethod]
    public void Write_DifferentLevels_GiveDifferentData()
    {
        byte[] content = Compressible(200_000, 11);

        long fast = ReadDirectory(WriteArchive([("a", content)], new ZipWriteOptions { CompressionLevel = 1 })).Entries[0].CompressedSize;
        long best = ReadDirectory(WriteArchive([("a", content)], new ZipWriteOptions { CompressionLevel = 9 })).Entries[0].CompressedSize;

        Assert.IsLessThan(fast, best, "Level 9 compresses at least as well as level 1 on text, and here better.");
    }

    [TestMethod]
    [Requirement("FR-PKG-057")]
    [DataRow(0)]
    [DataRow(6)]
    [DataRow(9)]
    public void Write_EmptyEntry_IsStoredWithCrcAndSizesZero(int level)
    {
        byte[] archive = WriteArchive([("empty.xml", [])], new ZipWriteOptions { CompressionLevel = level });

        ZipEntryInfo entry = ReadDirectory(archive).Entries.Single();
        Assert.AreEqual((ushort)0, entry.Method);
        Assert.AreEqual(0u, entry.Crc32);
        Assert.AreEqual(0L, entry.CompressedSize);
        Assert.AreEqual(0L, entry.UncompressedSize);
        Assert.AreEqual((ushort)10, entry.VersionNeeded);
        AssertZipArchiveReads(archive, [("empty.xml", [])]);
    }

    [TestMethod]
    public void CreateEntry_EntryCompression_OverridesTheLevel()
    {
        byte[] content = Compressible(5_000, 5);
        using var output = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new DeterministicZipWriter(output, new ZipWriteOptions { CompressionLevel = 9 }, scope))
        {
            using (Stream stored = writer.CreateEntry("stored", EntryCompression.Store))
            {
                stored.Write(content);
            }

            writer.Finish();
        }

        using var output0 = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new DeterministicZipWriter(output0, new ZipWriteOptions { CompressionLevel = 0 }, scope))
        {
            using (Stream compressed = writer.CreateEntry("compressed", EntryCompression.Compress, "application/xml"))
            {
                compressed.Write(content);
            }

            writer.Finish();
        }

        Assert.AreEqual((ushort)0, ReadDirectory(output.ToArray()).Entries[0].Method);
        ZipEntryInfo compressedEntry = ReadDirectory(output0.ToArray()).Entries[0];
        Assert.AreEqual((ushort)8, compressedEntry.Method);
        Assert.IsLessThan((long)content.Length, compressedEntry.CompressedSize);
    }

    // ---- FR-PKG-063: determinism and the golden hashes ----

    [TestMethod]
    [Requirement("FR-PKG-063")]
    public void Write_SameInputTwice_GivesIdenticalBytes()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();

        CollectionAssert.AreEqual(WriteArchive(entries), WriteArchive(entries));
    }

    [TestMethod]
    [Requirement("FR-PKG-063")]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(4_096)]
    [DataRow(65_537)]
    public void Write_DifferentWriteSizes_GiveIdenticalBytes(int writeSize)
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();
        byte[] expected = WriteArchive(entries);

        using var output = new MemoryStream();
        using (OperationScope scope = NewScope())
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            foreach ((string name, byte[] content) in entries)
            {
                using Stream entry = writer.CreateEntry(name);
                for (int offset = 0; offset < content.Length; offset += writeSize)
                {
                    entry.Write(content, offset, Math.Min(writeSize, content.Length - offset));
                }
            }

            writer.Finish();
        }

        CollectionAssert.AreEqual(expected, output.ToArray(), "The encoder is fed in fixed blocks, so the caller's write sizes do not matter.");
    }

    [TestMethod]
    [Requirement("FR-PKG-063")]
    public void Write_GoldenInputStored_HasTheGoldenSha256()
    {
        byte[] archive = WriteArchive(GoldenEntries(), new ZipWriteOptions { CompressionLevel = 0 });

        Assert.AreEqual(GoldenStoredSha256, Sha256(archive));
    }

    [TestMethod]
    [Requirement("FR-PKG-063")]
    public void Write_GoldenInputDeflated_HasTheGoldenSha256()
    {
        byte[] archive = WriteArchive(GoldenEntries());

        Assert.AreEqual(
            GoldenDeflatedSha256,
            Sha256(archive),
            "The runtime's Deflate encoder produced different bytes than the golden archive; see FR-PKG-063 and decision D-034.");
    }

    // ---- FR-PKG-062: names ----

    [TestMethod]
    [Requirement("FR-PKG-062")]
    [DataRow("ppt/slides/slide1.xml", "PPT/Slides/Slide1.XML")]
    [DataRow("a", "A")]
    [DataRow("[Content_Types].xml", "[content_types].XML")]
    public void CreateEntry_NameEquivalentIgnoringAsciiCase_IsRejected(string first, string second)
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        writer.CreateEntry(first).Dispose();

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => writer.CreateEntry(second));

        Assert.AreEqual("itemName", exception.ParamName);
        writer.CreateEntry("other").Dispose();
        writer.Finish();
        Assert.AreEqual(2, writer.EntryCount, "A rejected name does not fault the writer.");
    }

    [TestMethod]
    [Requirement("FR-PKG-062")]
    public void CreateEntry_NamesThatDifferOnlyInNonAsciiCase_AreDistinct()
    {
        (string, byte[])[] entries = [("é.xml", [1]), ("É.xml", [2])];

        byte[] archive = WriteArchive(entries);

        AssertZipArchiveReads(archive, entries);
    }

    [TestMethod]
    public void CreateEntry_EmptyOrMalformedName_IsRejected()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        string loneSurrogate = "bad" + (char)0xD800 + "name";

        Assert.ThrowsExactly<ArgumentException>(() => writer.CreateEntry(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => writer.CreateEntry(loneSurrogate));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.CreateEntry(null!));
    }

    [TestMethod]
    public void CreateEntry_NameLongerThan65535Utf8Bytes_IsRejected()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);

        Assert.ThrowsExactly<ArgumentException>(() => writer.CreateEntry(new string('é', 32_768)));
        writer.CreateEntry(new string('a', 65_535)).Dispose();
        writer.Finish();
        Assert.AreEqual(65_535, ReadDirectory(output.ToArray()).Entries[0].Name.Length);
    }

    // ---- FR-PKG-058: Zip64 ----

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64Always_SmallArchiveHasZip64FieldsAndEndRecords()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();

        byte[] archive = WriteArchive(entries, new ZipWriteOptions { Zip64 = Zip64Mode.Always });

        ZipDirectory directory = ReadDirectory(archive);
        Assert.IsTrue(directory.EndRecords.UsesZip64);
        Assert.AreEqual(entries.Length, directory.EndRecords.EntryCount);
        for (int i = 0; i < entries.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            Assert.IsTrue(entry.UsesZip64, entry.Name);
            Assert.AreEqual((ushort)45, entry.VersionMadeBy);
            Assert.AreEqual((ushort)45, entry.VersionNeeded);
            Assert.AreEqual(entries[i].Content.Length, entry.UncompressedSize);
        }

        // The local header of the first entry: markers in both sizes and a 20-byte Zip64 field with both sizes (APPNOTE 4.5.3).
        ZipEntryInfo first = directory.Entries[0];
        Assert.AreEqual((ushort)45, U16(archive, 4));
        Assert.AreEqual(0xFFFFFFFFu, U32(archive, 18));
        Assert.AreEqual(0xFFFFFFFFu, U32(archive, 22));
        int nameLength = U16(archive, 26);
        Assert.AreEqual((ushort)20, U16(archive, 28));
        long field = 30 + nameLength;
        Assert.AreEqual((ushort)1, U16(archive, field));
        Assert.AreEqual((ushort)16, U16(archive, field + 2));
        Assert.AreEqual((ulong)first.UncompressedSize, U64(archive, field + 4));
        Assert.AreEqual((ulong)first.CompressedSize, U64(archive, field + 12));
        AssertZipArchiveReads(archive, entries);
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64IfNecessary_SmallArchiveHasNoZip64()
    {
        byte[] archive = WriteArchive(GoldenEntries());

        ZipDirectory directory = ReadDirectory(archive);
        Assert.IsFalse(directory.EndRecords.UsesZip64);
        Assert.IsFalse(directory.Entries.Any(static entry => entry.UsesZip64 || entry.VersionNeeded == 45));
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64IfNecessary_ValuesAtTheThresholdGoToZip64Fields()
    {
        // With the threshold at 100: the first entry's sizes (200) need Zip64, its offset (0) does not; the second entry is small but starts past
        // 100; the directory starts past 100, so the Zip64 end records are written and the end record holds the marker for the offset.
        (string, byte[])[] entries = [("big", Noise(200, 1)), ("small", [1, 2, 3])];

        byte[] archive = WriteArchive(entries, new ZipWriteOptions { CompressionLevel = 0 }, configure: static writer => writer.Zip64Threshold = 100);

        ZipDirectory directory = ReadDirectory(archive);
        ZipEntryInfo big = directory.Entries[0];
        ZipEntryInfo small = directory.Entries[1];
        Assert.IsTrue(big.UsesZip64);
        Assert.AreEqual(200L, big.UncompressedSize);
        Assert.AreEqual(200L, big.CompressedSize);
        Assert.AreEqual(0L, big.LocalHeaderOffset);
        Assert.AreEqual(0u, U32(archive, big.CentralHeaderOffset + 42), "The offset below the threshold stays in its 32-bit field.");
        Assert.IsTrue(small.UsesZip64);
        Assert.AreEqual(3L, small.UncompressedSize);
        Assert.AreEqual(3u, U32(archive, small.CentralHeaderOffset + 24), "Sizes below the threshold stay in their 32-bit fields.");
        Assert.AreEqual(0xFFFFFFFFu, U32(archive, small.CentralHeaderOffset + 42));
        Assert.AreEqual((ushort)12, U16(archive, small.CentralHeaderOffset + 30), "Only the offset is in the Zip64 field: 4 + 8 bytes.");
        Assert.AreEqual(30 + 3 + 20 + 200, small.LocalHeaderOffset);
        Assert.IsTrue(directory.EndRecords.UsesZip64);
        Assert.AreEqual(0xFFFFFFFFu, U32(archive, directory.EndRecords.EndRecordOffset + 16));
        Assert.AreEqual((ushort)2, U16(archive, directory.EndRecords.EndRecordOffset + 10), "The entry count fits and is written as it is.");
        AssertZipArchiveReads(archive, entries);
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64IfNecessary_70000Entries_WritesTheZip64EndRecords()
    {
        const int Count = 70_000;

        byte[] archive = WriteArchive(Enumerable.Range(0, Count).Select(static i => (i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture), Array.Empty<byte>())));

        ZipDirectory directory = ReadDirectory(archive);
        Assert.AreEqual(Count, directory.Entries.Length);
        Assert.IsTrue(directory.EndRecords.UsesZip64);
        Assert.AreEqual(ZipSignatures.Marker16, U16(archive, directory.EndRecords.EndRecordOffset + 10));
        Assert.IsFalse(directory.Entries.Any(static entry => entry.UsesZip64), "No entry needs Zip64 fields.");
        using var stream = new MemoryStream(archive, writable: false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.HasCount(Count, zip.Entries);
        Assert.AreEqual("69999", zip.Entries[^1].FullName);
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64Never_70000Entries_FailsWithPS0620AtThe65536thEntry()
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Zip64 = Zip64Mode.Never }, scope);
        int created = 0;

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() =>
        {
            for (int i = 0; i < 70_000; i++)
            {
                writer.CreateEntry(i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture)).Dispose();
                created++;
            }
        });

        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.AreEqual(65_535, created);
        Assert.AreEqual("PS0620", sink.Diagnostics.Single().Code.Value, "The failure is reported before it is thrown (FR-DIA-112).");
        Assert.AreEqual("65535", exception.Location?.PartName);
        Assert.ThrowsExactly<InvalidOperationException>(writer.Finish, "The writer is faulted.");
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64Never_65535Entries_Succeeds()
    {
        const int Count = 65_535;

        byte[] archive = WriteArchive(
            Enumerable.Range(0, Count).Select(static i => (i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture), Array.Empty<byte>())),
            new ZipWriteOptions { Zip64 = Zip64Mode.Never });

        ZipDirectory directory = ReadDirectory(archive);
        Assert.AreEqual(Count, directory.Entries.Length);
        Assert.IsFalse(directory.EndRecords.UsesZip64);
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64NeverAndALargeEntry_FailsWithPS0620NamingTheEntry()
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Zip64 = Zip64Mode.Never, CompressionLevel = 0 }, scope) { Zip64Threshold = 100 };
        Stream entry = writer.CreateEntry("ppt/media/big.bin");
        entry.Write(Noise(100, 2));

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(entry.Dispose);

        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.AreEqual("ppt/media/big.bin", exception.Location?.PartName);
        Assert.AreEqual("PS0620", sink.Diagnostics.Single().Code.Value);
        Assert.AreEqual(0L, output.Length, "Nothing of the entry was written.");
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("next"));
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Write_Zip64NeverAndAnEntryPastTheThreshold_FailsWithPS0620()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Zip64 = Zip64Mode.Never, CompressionLevel = 0 }, scope) { Zip64Threshold = 100 };
        using (Stream first = writer.CreateEntry("first"))
        {
            first.Write(Noise(80, 3));
        }

        Stream second = writer.CreateEntry("second");
        second.WriteByte(1);

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(second.Dispose);
        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.AreEqual(115L, exception.Location?.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-PKG-058")]
    public void Finish_Zip64NeverAndADirectoryPastTheThreshold_FailsWithPS0620()
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Zip64 = Zip64Mode.Never, CompressionLevel = 0 }, scope) { Zip64Threshold = 100 };
        using (Stream entry = writer.CreateEntry("a"))
        {
            entry.Write(Noise(60, 4));
        }

        using (Stream entry = writer.CreateEntry("b"))
        {
            entry.Write(Noise(10, 5));
        }

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(writer.Finish);

        Assert.AreEqual("PS0620", exception.Code.Value);
        Assert.IsNull(exception.Location?.PartName);
        Assert.AreEqual("PS0620", sink.Diagnostics.Single().Code.Value);
        Assert.IsFalse(writer.IsFinished);
    }

    // ---- FR-PKG-059: temporary storage ----

    [TestMethod]
    [Requirement("FR-PKG-059")]
    public void Write_EntriesSpilledToTemporaryFiles_GiveTheSameBytesAndLeaveNoFile()
    {
        (string Name, byte[] Content)[] entries = GoldenEntries();
        byte[] expected = WriteArchive(entries);
        using var directory = new TestTempDirectory();
        var options = new ZipWriteOptions { TemporaryStorage = new BlobStoreOptions { MaxInMemoryBytes = 1_000, TemporaryDirectory = directory.Path } };

        using OperationScope scope = NewScope();
        byte[] spilled;
        using (var output = new MemoryStream())
        {
            using (var writer = new DeterministicZipWriter(output, options, scope))
            {
                foreach ((string name, byte[] content) in entries)
                {
                    using (Stream entry = writer.CreateEntry(name))
                    {
                        entry.Write(content);
                    }

                    if (name == "ppt/media/image1.bin")
                    {
                        // 3,000 bytes of noise do not shrink below the 1,000 bytes allowed in memory.
                        Assert.HasCount(1, Directory.GetFiles(directory.Path), "The entry went to a temporary file of the operation, which is kept for the next entries.");
                    }
                }

                writer.Finish();
            }

            spilled = output.ToArray();
        }

        CollectionAssert.AreEqual(expected, spilled);
        Assert.IsEmpty(Directory.GetFiles(directory.Path), "Disposing the writer deletes the temporary file.");
        Assert.AreEqual(0, scope.TemporaryFiles.Count);
    }

    [TestMethod]
    [Requirement("FR-PKG-059")]
    public void Write_EntryOverTheMemoryLimitWithoutTemporaryFiles_FailsWithPS0511()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new ZipWriteOptions
        {
            CompressionLevel = 0,
            TemporaryStorage = new BlobStoreOptions { MaxInMemoryBytes = 1_000, AllowTemporaryFiles = false },
        };
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(sink);
        using var writer = new DeterministicZipWriter(output, options, scope);
        Stream entry = writer.CreateEntry("ppt/media/image1.png");
        entry.Write(Noise(900, 6));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => entry.Write(Noise(200, 7)));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        Assert.AreEqual(1_000L, exception.ConfiguredValue);
        Assert.AreEqual(1_100L, exception.ObservedValue);
        Assert.AreEqual("ppt/media/image1.png", exception.Location?.PartName);
        Assert.AreEqual("PS0511", sink.Diagnostics.Single().Code.Value);
        entry.Dispose();
        Assert.AreEqual(0L, output.Length, "A faulted entry is not written.");
    }

    // ---- FR-PKG-065: progress and cancellation ----

    [TestMethod]
    [Requirement("FR-PKG-065")]
    public void Write_ReportsWritingProgressInBytes()
    {
        var reports = new List<ProgressInfo>();
        var progress = new SynchronousProgress(reports.Add);
        byte[] archive;
        using (var output = new MemoryStream())
        {
            using (OperationScope scope = NewScope(progress: progress))
            {
                scope.Run(s =>
                {
                    using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, s);
                    foreach ((string name, byte[] content) in GoldenEntries())
                    {
                        using Stream entry = writer.CreateEntry(name);
                        entry.Write(content);
                    }

                    writer.Finish();
                });
            }

            archive = output.ToArray();
        }

        Assert.IsNotEmpty(reports);
        Assert.IsTrue(reports.All(static report => report.Phase == ProgressPhase.Writing && report.Unit == ProgressUnit.Bytes));
        Assert.AreEqual(archive.Length, reports[^1].Completed);
        Assert.AreEqual(1.0, reports[^1].Fraction);
    }

    [TestMethod]
    [Requirement("FR-PKG-065")]
    public void Write_IntoTheCallersPhase_CountsTheBytesThere()
    {
        var reports = new List<ProgressInfo>();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(progress: new SynchronousProgress(reports.Add));
        using ProgressScope phase = scope.Progress.BeginPhase(ProgressPhase.Compressing, 0.5, null, ProgressUnit.Bytes);
        using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope, phase))
        {
            using (Stream entry = writer.CreateEntry("a.xml"))
            {
                entry.Write(Compressible(300_000, 9));
            }

            writer.Finish();
        }

        Assert.AreEqual(output.Length, phase.Completed);
        Assert.IsTrue(reports.All(static report => report.Phase == ProgressPhase.Compressing), "The writer began no phase of its own.");
    }

    [TestMethod]
    [Requirement("FR-PKG-065")]
    public void Write_CancelledToken_StopsAtTheNextEntry()
    {
        using var source = new CancellationTokenSource();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(cancellation: source.Token);
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        writer.CreateEntry("a").Dispose();
        source.Cancel();

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => writer.CreateEntry("b"));

        Assert.AreEqual(source.Token, exception.CancellationToken);
    }

    [TestMethod]
    [Requirement("FR-PKG-065")]
    public void Write_CancelledAtEveryOutputWrite_ReleasesBuffersAndTemporaryFiles()
    {
        CancellationSweepResult result = CancellationSweep.Run(
            static context =>
            {
                var options = new ZipWriteOptions { TemporaryStorage = new BlobStoreOptions { MaxInMemoryBytes = 4_096, TemporaryDirectory = context.WorkingDirectory } };
                using var target = new MemoryStream();
                using var output = new CheckpointStream(target, context);
                using var writer = new DeterministicZipWriter(output, options, context.Scope);
                foreach ((string name, byte[] content) in GoldenEntries())
                {
                    using Stream entry = writer.CreateEntry(name);
                    entry.Write(content);
                }

                writer.Finish();
            },
            new CancellationSweepOptions { RequireTargetUnchanged = false });

        Assert.IsGreaterThan(5, result.CheckpointCount);
    }

    // ---- misuse and options ----

    [TestMethod]
    public void CreateEntry_WhileAnEntryIsOpen_Throws()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        using Stream open = writer.CreateEntry("a");

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("b"));
        Assert.ThrowsExactly<InvalidOperationException>(writer.Finish);
    }

    [TestMethod]
    public void Finish_Twice_DoesNothingTheSecondTimeAndForbidsNewEntries()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        writer.CreateEntry("a").Dispose();
        writer.Finish();
        long length = output.Length;

        writer.Finish();

        Assert.AreEqual(length, output.Length);
        Assert.IsTrue(writer.IsFinished);
        Assert.AreEqual(length, writer.BytesWritten);
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.CreateEntry("b"));
    }

    [TestMethod]
    public void Dispose_WithoutFinish_LeavesTheOutputOpenAndUnfinished()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope);
        writer.CreateEntry("a").Dispose();
        Stream open = writer.CreateEntry("b");
        open.Write(Compressible(100_000, 1));

        writer.Dispose();
        open.Dispose();

        Assert.IsTrue(output.CanWrite, "The output stays the caller's.");
        Assert.AreEqual(31L, output.Length, "Only the first entry's local header was written.");
        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.CreateEntry("c"));
        Assert.AreEqual(0, scope.Buffers.OutstandingCount, "Every pooled buffer was returned.");
    }

    [TestMethod]
    public async Task DisposeAsync_ReleasesTheBuffers()
    {
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        await using (var writer = new DeterministicZipWriter(output, ZipWriteOptions.Default, scope))
        {
            await using (Stream entry = writer.CreateEntry("a"))
            {
                await entry.WriteAsync(Compressible(70_000, 2));
            }

            writer.Finish();
        }

        Assert.AreEqual(0, scope.Buffers.OutstandingCount);
        Assert.HasCount(1, ReadDirectory(output.ToArray()).Entries);
    }

    [TestMethod]
    public void Constructor_InvalidArguments_Throw()
    {
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        using var readOnly = new MemoryStream([], writable: false);

        Assert.ThrowsExactly<ArgumentNullException>(() => new DeterministicZipWriter(null!, ZipWriteOptions.Default, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeterministicZipWriter(output, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DeterministicZipWriter(output, ZipWriteOptions.Default, null!));
        Assert.ThrowsExactly<ArgumentException>(() => new DeterministicZipWriter(readOnly, ZipWriteOptions.Default, scope));
        Assert.ThrowsExactly<ArgumentException>(() => new DeterministicZipWriter(output, new ZipWriteOptions { CompressionLevel = 10 }, scope));
        Assert.ThrowsExactly<NotSupportedException>(() => new DeterministicZipWriter(output, new ZipWriteOptions { Mode = ZipWriteMode.Streaming }, scope));
    }

    [TestMethod]
    public void Options_Defaults_FollowTheSpecification()
    {
        ZipWriteOptions options = ZipWriteOptions.Default;

        Assert.AreEqual(6, options.CompressionLevel);
        Assert.AreEqual(Zip64Mode.IfNecessary, options.Zip64);
        Assert.AreEqual(ZipWriteMode.Buffered, options.Mode);
        Assert.AreEqual(IncompressibleContentPolicy.Store, options.IncompressibleContent);
        Assert.AreEqual(s_epoch, options.EntryTimestamp);
        Assert.AreSame(BlobStoreOptions.Default, options.TemporaryStorage);
        options.Validate();
    }

    [TestMethod]
    [DataRow(-1, "CompressionLevel")]
    [DataRow(10, "CompressionLevel")]
    public void Options_LevelOutOfRange_IsRejected(int level, string property)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { CompressionLevel = level }.Validate());

        Assert.AreEqual(property, exception.ParamName);
    }

    [TestMethod]
    public void Options_InvalidMembers_AreRejectedWithTheirNames()
    {
        Assert.AreEqual("EntryTimestamp", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { EntryTimestamp = new DateTime(1979, 12, 31, 23, 59, 59) }.Validate()).ParamName);
        Assert.AreEqual("EntryTimestamp", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { EntryTimestamp = new DateTime(2108, 1, 1) }.Validate()).ParamName);
        Assert.AreEqual("Zip64", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { Zip64 = (Zip64Mode)7 }.Validate()).ParamName);
        Assert.AreEqual("Mode", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { Mode = (ZipWriteMode)7 }.Validate()).ParamName);
        Assert.AreEqual("IncompressibleContent", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { IncompressibleContent = (IncompressibleContentPolicy)7 }.Validate()).ParamName);
        Assert.AreEqual("TemporaryStorage", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { TemporaryStorage = null! }.Validate()).ParamName);
        Assert.AreEqual("TemporaryStorage", Assert.ThrowsExactly<ArgumentException>(() => new ZipWriteOptions { TemporaryStorage = new BlobStoreOptions { MaxInMemoryBytes = -1 } }.Validate()).ParamName);
        new ZipWriteOptions { EntryTimestamp = ZipWriteOptions.MaxEntryTimestamp.AddSeconds(1) }.Validate();
    }

    [TestMethod]
    public void ZipChecksum_AgreesWithTheBuilderCrc()
    {
        byte[] data = Noise(10_007, 12);

        Assert.AreEqual(ZipCrc32.Compute(data), ZipChecksum.Compute(data));
        Assert.AreEqual(0u, ZipChecksum.Compute([]));
        Assert.AreEqual(0xCBF43926u, ZipChecksum.Compute(Text("123456789")), "The CRC-32 check value.");
    }

    /// <summary>A progress handler that runs on the reporting thread, unlike <see cref="Progress{T}"/>.</summary>
    private sealed class SynchronousProgress(Action<ProgressInfo> handler) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            handler(value);
        }
    }

    /// <summary>An output that passes a checkpoint of the cancellation sweep before every write.</summary>
    private sealed class CheckpointStream(Stream inner, CancellationSweepContext context) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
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
