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
/// Tests of <see cref="ZipLocalHeaders"/>, <see cref="ZipOverlapDetector"/> and <see cref="ZipEntryValidity"/> (T06.01.03, FR-PKG-005 to
/// FR-PKG-007, FR-PKG-013, FR-PKG-032 to FR-PKG-035, FR-PKG-038): local headers read once each in offset order, data offsets from the local
/// lengths, the overlap algorithm of spec 06 section 6.2 (overlapping-entry bombs, an entry that reaches into the central directory),
/// out-of-range data, encrypted and unsupported-method entries, data descriptors in every variant, and the rules for names and duplicates.
/// Archives are built byte by byte with <see cref="ZipBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-032")]
public sealed class ZipValidityTests
{
    private static readonly byte[] s_payload = [1, 2, 3, 4, 5, 6, 7, 8];

    private sealed record Evaluated(byte[] Archive, ZipDirectory Directory, ZipEntryValidity Validity, CollectingDiagnosticsSink Sink)
    {
        public ZipEntryState this[int index] => Validity.Entries[index];

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static ZipBuilder Archive(params string[] names)
    {
        var builder = new ZipBuilder();
        foreach (string name in names)
        {
            builder.Add(name, s_payload);
        }

        return builder;
    }

    private static Evaluated Run(byte[] archive, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return Run(archive, stream, limits);
    }

    private static Evaluated Run(byte[] archive, Stream stream, ResourceLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, directory);
        return new Evaluated(archive, directory, validity, sink);
    }

    private static Evaluated Run(ZipBuilder builder)
    {
        return Run(builder.Build());
    }

    private static byte[] ReadData(byte[] archive, ZipEntryInfo entry, ZipEntryState state)
    {
        var raw = new MemoryStream(archive, (int)state.DataOffset, (int)entry.CompressedSize);
        if (entry.Method == 0)
        {
            return raw.ToArray();
        }

        using var deflate = new DeflateStream(raw, CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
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

    // A bomb must not flood the sink: the reporter caps one code at 100 deliveries and adds one PS0501 summary diagnostic.
    private static void AssertCappedOverlapDiagnostics(Evaluated result)
    {
        Assert.AreEqual(DiagnosticsReporter.DefaultMaxPerCode, result.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0611"));
        Assert.IsTrue(result.Sink.Diagnostics.All(static d => d.Code.Value is "PS0611" or "PS0501"));
    }

    private static void AssertSingleDiagnostic(Evaluated result, string code, string partName)
    {
        Diagnostic diagnostic = result.Sink.Diagnostics.Single();
        Assert.AreEqual(code, diagnostic.Code.Value);
        Assert.AreEqual(partName, diagnostic.Location?.PartName);
    }

    // ---- FR-PKG-005: local headers and data offsets ----

    [TestMethod]
    [Requirement("FR-PKG-005")]
    public void Evaluate_PlainArchive_AllEntriesReadableWithTheDataOffsetOfTheLocalHeader()
    {
        var builder = new ZipBuilder();
        builder.Add("[Content_Types].xml", s_payload);
        builder.Add(new ZipEntrySpec("ppt/presentation.xml", new byte[3000]) { Method = ZipEntrySpec.MethodDeflate });
        builder.Add(new ZipEntrySpec("ppt/media/image1.png", [9, 9, 9]) { Method = 9, CompressedData = [3, 0] });
        ZipLayout layout = builder.BuildLayout();

        Evaluated result = Run(layout.ToArray());

        Assert.AreEqual(3, result.Validity.ReadableCount);
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(ZipEntryDisposition.Readable, result[i].Disposition);
            Assert.AreEqual(layout.Entries[i].DataOffset, result[i].DataOffset);
            Assert.AreEqual(0, result[i].DescriptorLength);
        }

        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-005")]
    public void Evaluate_LocalExtraFieldLongerThanTheCentralOne_TheDataOffsetUsesTheLocalLengths()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload);
        entry.LocalExtraFields.Add(new ZipExtraField(0x9999, new byte[36]));
        entry.CentralExtraFields.Add(new ZipExtraField(0x9998, new byte[2]));
        ZipLayout layout = new ZipBuilder().Add(entry).BuildLayout();

        Evaluated result = Run(layout.ToArray());

        Assert.AreEqual(layout.Entries[0].DataOffset, result[0].DataOffset);
        Assert.AreEqual(30 + 5 + 40, result[0].DataOffset);
        Assert.IsTrue(result[0].IsReadable);
    }

    [TestMethod]
    [Requirement("FR-PKG-005")]
    public void Evaluate_LocalNameLongerThanTheCentralName_TheDataOffsetUsesTheLocalLengths()
    {
        var entry = new ZipEntrySpec("long/local/name.xml", s_payload) { CentralNameBytes = "a.xml"u8.ToArray() };
        ZipLayout layout = new ZipBuilder().Add(entry).BuildLayout();

        Evaluated result = Run(layout.ToArray());

        Assert.AreEqual("a.xml", result.Directory.Entries[0].Name);
        Assert.AreEqual(layout.Entries[0].DataOffset, result[0].DataOffset);
        CollectionAssert.AreEqual(s_payload, ReadData(layout.ToArray(), result.Directory.Entries[0], result[0]));
    }

    [TestMethod]
    [Requirement("FR-PKG-005")]
    public void Evaluate_Zip64Entries_FindTheDataBehindTheZip64ExtraField()
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { Zip64 = true });
        builder.Add(new ZipEntrySpec("b.xml", s_payload) { Zip64 = true, Zip64Offset = true });
        ZipLayout layout = builder.BuildLayout();

        Evaluated result = Run(layout.ToArray());

        Assert.AreEqual(2, result.Validity.ReadableCount);
        Assert.AreEqual(layout.Entries[0].DataOffset, result[0].DataOffset);
        Assert.AreEqual(layout.Entries[1].DataOffset, result[1].DataOffset);
    }

    [TestMethod]
    [Requirement("FR-PKG-005")]
    public void Evaluate_ArchiveWrittenByZipArchive_EveryEntryDecompressesFromItsDataOffset()
    {
        using var output = new MemoryStream();
        var expected = new List<byte[]>();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (int i = 0; i < 6; i++)
            {
                byte[] content = [.. Enumerable.Range(0, 100 + (i * 400)).Select(x => (byte)((x * (i + 1)) % 11))];
                expected.Add(content);
                ZipArchiveEntry entry = zip.CreateEntry("ppt/slides/slide" + i + ".xml", i % 2 == 0 ? CompressionLevel.Optimal : CompressionLevel.NoCompression);
                using Stream stream = entry.Open();
                stream.Write(content);
            }
        }

        Evaluated result = Run(output.ToArray());

        Assert.IsEmpty(result.Sink.Diagnostics);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.IsTrue(result[i].IsReadable, "Entry " + i);
            CollectionAssert.AreEqual(expected[i], ReadData(result.Archive, result.Directory.Entries[i], result[i]), "Entry " + i);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-038")]
    public void Evaluate_ReadsEachLocalHeaderOnceInTheOrderOfTheOffsets()
    {
        ZipBuilder builder = Archive("a.xml", "b.xml", "c.xml", "d.xml", "e.xml", "f.xml");
        builder.CentralDirectoryOrder = [4, 1, 5, 0, 3, 2];
        ZipLayout layout = builder.BuildLayout();
        using var recording = new RecordingStream(new MemoryStream(layout.ToArray()));
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(recording, scope);
        recording.Reads.Clear();

        var validity = ZipEntryValidity.Evaluate(recording, scope, directory);

        Assert.AreEqual(6, validity.ReadableCount);
        long[] expected = [.. layout.Entries.Select(static e => e.LocalHeaderOffset).Order()];
        CollectionAssert.AreEqual(expected, recording.Reads.Select(static r => r.Position).ToArray(), "One read per entry, in offset order.");
        Assert.IsTrue(recording.Reads.All(static r => r.Length == ZipSignatures.LocalFileHeaderLength), "Only the fixed part of a header is read.");
    }

    [TestMethod]
    [Requirement("FR-PKG-038")]
    public void Evaluate_EntriesThatAreRejectedFromTheDirectoryAlone_ReadNoLocalHeader()
    {
        var builder = new ZipBuilder();
        builder.Add("ok.xml", s_payload);
        builder.Add(new ZipEntrySpec("enc.xml", s_payload) { Flags = 1 });
        builder.Add(new ZipEntrySpec("bzip.xml", s_payload) { Method = 12 });
        builder.Add(new ZipEntrySpec("../bad.xml", s_payload));
        builder.Add(new ZipEntrySpec("folder/", []));
        builder.Add("OK.xml", s_payload);
        using var recording = new RecordingStream(new MemoryStream(builder.Build()));
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(recording, scope);
        recording.Reads.Clear();

        var validity = ZipEntryValidity.Evaluate(recording, scope, directory);

        Assert.AreEqual(1, validity.ReadableCount);
        Assert.HasCount(1, recording.Reads);
    }

    // ---- FR-PKG-013: data descriptors ----

    [TestMethod]
    [Requirement("FR-PKG-013")]
    [DataRow(true, false, 16)]
    [DataRow(false, false, 12)]
    [DataRow(true, true, 24)]
    [DataRow(false, true, 20)]
    public void Evaluate_DataDescriptorVariants_AreRecognizedAndTheNextEntryStaysReadable(bool signature, bool zip64, int expectedLength)
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = zip64 };
        builder.Add(new ZipEntrySpec("first.xml", s_payload) { DataDescriptor = true, DescriptorSignature = signature, Zip64 = zip64 });
        builder.Add(new ZipEntrySpec("second.xml", new byte[2000]) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = true, DescriptorSignature = signature, Zip64 = zip64 });
        builder.Add("third.xml", s_payload);
        ZipLayout layout = builder.BuildLayout();

        Evaluated result = Run(layout.ToArray());

        Assert.AreEqual(3, result.Validity.ReadableCount);
        Assert.AreEqual(expectedLength, result[0].DescriptorLength);
        Assert.AreEqual(expectedLength, result[1].DescriptorLength);
        Assert.AreEqual(0, result[2].DescriptorLength);
        Assert.AreEqual(layout.Entries[0].DescriptorLength, result[0].DescriptorLength);
        Assert.IsTrue(result.Directory.Entries[0].HasDataDescriptor);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_EightByteDescriptorOfAnEntryWithoutZip64Sizes_IsRecognizedByItsValues()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { DataDescriptor = true, DescriptorZip64 = true });
        builder.Add("b.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(24, result[0].DescriptorLength);
        Assert.AreEqual(2, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_FourByteDescriptorOfAZip64Entry_IsRecognizedByItsValues()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { Zip64 = true, DataDescriptor = true, DescriptorZip64 = false });
        builder.Add("b.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(16, result[0].DescriptorLength);
        Assert.AreEqual(2, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_DescriptorWhoseValuesDiffer_IsStillRecognizedBySignature()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { DataDescriptor = true, DescriptorCrc32 = 0x12345678, DescriptorCompressedSize = 99 });
        builder.Add("b.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(16, result[0].DescriptorLength);
        Assert.AreEqual(2, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_UnsignedDescriptorWhoseValuesDiffer_IsTreatedAsAbsentAndNothingElseSuffers()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { DataDescriptor = true, DescriptorSignature = false, DescriptorCrc32 = 0x12345678 });
        builder.Add("b.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(0, result[0].DescriptorLength);
        Assert.AreEqual(2, result.Validity.ReadableCount);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_DescriptorFlagWithoutADescriptor_LeavesTheEntryReadable()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { Flags = ZipEntrySpec.FlagDataDescriptor });
        builder.Add("b.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(0, result[0].DescriptorLength);
        Assert.AreEqual(2, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_DescriptorFlagOnlyInTheCentralDirectory_IsNotLookedFor()
    {
        // The local header decides whether a descriptor follows the data (APPNOTE 4.3.9).
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { Flags = 0, CentralFlags = ZipEntrySpec.FlagDataDescriptor });
        builder.Add("b.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(0, result[0].DescriptorLength);
        Assert.AreEqual(2, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-013")]
    public void Evaluate_ZipArchiveStreamingOutput_DescriptorsAreRecognizedAndNothingOverlaps()
    {
        using var output = new MemoryStream();
        var expected = new List<byte[]>();
        using (var zip = new ZipArchive(TestStreams.NonSeekable(output), ZipArchiveMode.Create, leaveOpen: true))
        {
            for (int i = 0; i < 8; i++)
            {
                byte[] content = [.. Enumerable.Range(0, 50 + (i * 700)).Select(x => (byte)((x * 7) % (i + 3)))];
                expected.Add(content);
                ZipArchiveEntry entry = zip.CreateEntry("part" + i + ".xml", CompressionLevel.Optimal);
                using Stream stream = entry.Open();
                stream.Write(content);
            }
        }

        Evaluated result = Run(output.ToArray());

        Assert.AreEqual(8, result.Validity.ReadableCount);
        Assert.IsEmpty(result.Sink.Diagnostics);
        Assert.IsTrue(result.Directory.Entries.All(static e => e.HasDataDescriptor), "The runtime writes descriptors for a non-seekable output.");
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.IsGreaterThan(0, result[i].DescriptorLength, "Entry " + i);
            CollectionAssert.AreEqual(expected[i], ReadData(result.Archive, result.Directory.Entries[i], result[i]), "Entry " + i);
        }
    }

    // ---- FR-PKG-006 and FR-PKG-007: methods and encryption ----

    [TestMethod]
    [Requirement("FR-PKG-006")]
    [DataRow((ushort)1)]
    [DataRow((ushort)6)]
    [DataRow((ushort)12)]
    [DataRow((ushort)14)]
    [DataRow((ushort)93)]
    [DataRow((ushort)99)]
    public void Evaluate_MethodOtherThanStoredDeflateOrDeflate64_IsUnreadableWithPs0603(ushort method)
    {
        var builder = new ZipBuilder();
        builder.Add("first.xml", s_payload);
        builder.Add(new ZipEntrySpec("other.xml", s_payload) { Method = method, CompressedData = [1, 2, 3, 4] });
        builder.Add("last.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.UnsupportedMethod, result[1].Disposition);
        Assert.IsTrue(result[0].IsReadable);
        Assert.IsTrue(result[2].IsReadable);
        Assert.AreEqual(2, result.Validity.ReadableCount, "The package still opens.");
        AssertSingleDiagnostic(result, "PS0603", "other.xml");
        Assert.AreEqual(-1, result[1].DataOffset);
    }

    [TestMethod]
    [Requirement("FR-PKG-006")]
    public void Evaluate_StoredDeflateAndDeflate64_AreReadable()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("stored.xml", s_payload) { Method = 0 });
        builder.Add(new ZipEntrySpec("deflate.xml", s_payload) { Method = 8 });
        builder.Add(new ZipEntrySpec("deflate64.xml", s_payload) { Method = 9, CompressedData = [3, 0] });

        Evaluated result = Run(builder);

        Assert.AreEqual(3, result.Validity.ReadableCount);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-007")]
    [DataRow((ushort)0x0001)]
    [DataRow((ushort)0x0040)]
    [DataRow((ushort)0x0041)]
    [DataRow((ushort)0x0009)]
    public void Evaluate_EncryptionFlags_MakeTheEntryUnreadableWithPs0604(ushort flags)
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("secret.xml", s_payload) { Flags = flags });
        builder.Add("plain.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Encrypted, result[0].Disposition);
        Assert.IsTrue(result[1].IsReadable);
        AssertSingleDiagnostic(result, "PS0604", "secret.xml");
    }

    [TestMethod]
    [Requirement("FR-PKG-007")]
    public void Evaluate_EncryptionFlagOnlyInTheLocalHeader_MakesTheEntryUnreadable()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("secret.xml", s_payload) { Flags = 1, CentralFlags = 0 });
        builder.Add("plain.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Encrypted, result[0].Disposition);
        Assert.IsTrue(result[1].IsReadable);
        AssertSingleDiagnostic(result, "PS0604", "secret.xml");
    }

    [TestMethod]
    [Requirement("FR-PKG-007")]
    public void Evaluate_EncryptedEntryThatOverlapsAnother_DoesNotTakeTheOtherDown()
    {
        // An entry that can never be decompressed takes no part in the overlap check.
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Add(new ZipEntrySpec("enc.xml", s_payload) { Flags = 1, OmitLocalRecord = true, CentralOffsetPointsToEntry = 0 });

        Evaluated result = Run(builder);

        Assert.IsTrue(result[0].IsReadable);
        Assert.AreEqual(ZipEntryDisposition.Encrypted, result[1].Disposition);
    }

    // ---- FR-PKG-033: out-of-range data (PS0610) ----

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_LocalHeaderOffsetPastTheSource_IsOutOfRange()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("far.xml", s_payload) { CentralLocalHeaderOffset = 1UL << 40 });
        builder.Add("ok.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[0].Disposition);
        Assert.IsTrue(result[1].IsReadable);
        AssertSingleDiagnostic(result, "PS0610", "far.xml");
        Assert.AreEqual(1L << 40, result.Sink.Diagnostics.Single().Location?.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_LocalHeaderOffsetInsideTheCentralDirectory_IsOutOfRange()
    {
        ZipBuilder builder = Archive("a.xml", "b.xml");
        ZipLayout layout = builder.BuildLayout();
        builder.Entries[0].CentralLocalHeaderOffset = (ulong)layout.CentralDirectoryOffset + 2;

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[0].Disposition);
        Assert.IsTrue(result[1].IsReadable);
    }

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_LocalHeaderOffsetAtTheCentralDirectoryStart_IsOutOfRange()
    {
        ZipBuilder builder = Archive("a.xml");
        ZipLayout layout = builder.BuildLayout();
        builder.Entries[0].CentralLocalHeaderOffset = (ulong)layout.CentralDirectoryOffset;

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[0].Disposition);
    }

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_ForgedLocalHeaderInsideTheCentralDirectoryComment_IsOutOfRange()
    {
        // A comment of a central directory header carries a perfect local header; pointing an entry at it does not make it data.
        byte[] forged = new ZipBuilder().Add("forged.xml", s_payload).Build()[..(30 + 10 + 8)];
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Entries[0].Comment = forged;
        ZipLayout layout = builder.BuildLayout();
        builder.Entries[0].CentralLocalHeaderOffset = (ulong)layout.Entries[0].CentralHeaderOffset + 46 + 5;

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[0].Disposition);
    }

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_WrongLocalSignature_IsOutOfRange()
    {
        ZipLayout layout = Archive("a.xml", "b.xml", "c.xml").BuildLayout();
        byte[] archive = layout.ToArray();
        archive[layout.Entries[1].LocalHeaderOffset + 3] = 0x09;

        Evaluated result = Run(archive);

        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[1].Disposition);
        Assert.AreEqual(2, result.Validity.ReadableCount);
        AssertSingleDiagnostic(result, "PS0610", "b.xml");
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, result.Sink.Diagnostics.Single().Location?.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_CompressedSizeBeyondTheSource_IsOutOfRangeWithoutAllocatingForIt()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("huge.xml", s_payload) { Zip64 = true, CompressedSize = 1UL << 50, UncompressedSize = 1UL << 52 });
        builder.Add(new ZipEntrySpec("big.xml", s_payload) { Zip64 = true, CompressedSize = 0x7FFFFFFFFFFFFFFF, UncompressedSize = 1 });
        builder.Add("ok.xml", s_payload);
        byte[] archive = builder.Build();
        long before = GC.GetAllocatedBytesForCurrentThread();

        Evaluated result = Run(archive);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[0].Disposition);
        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[1].Disposition);
        Assert.IsTrue(result[2].IsReadable);
        Assert.IsLessThan(2_000_000, allocated, "The claimed sizes decide nothing about memory.");
    }

    [TestMethod]
    [Requirement("FR-PKG-033")]
    public void Evaluate_CompressedSizeBeyondTheEndOfTheSource_IsOutOfRange()
    {
        var spec = new ZipEntrySpec("a.xml", s_payload);
        ZipBuilder builder = new ZipBuilder().Add(spec);
        ZipLayout layout = builder.BuildLayout();
        long sourceLength = layout.ToArray().Length;
        spec.CompressedSize = (ulong)(sourceLength - layout.Entries[0].DataOffset) + 1;

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.OutOfRange, result[0].Disposition);
        AssertSingleDiagnostic(result, "PS0610", "a.xml");
    }

    // ---- FR-PKG-032: overlap (PS0611) ----

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_OverlappingEntryBomb_NoEntryIsReadable()
    {
        // One real stream (64 KiB of zeros compresses to about 70 bytes) that 2,000 central directory entries claim as their own.
        byte[] stream = Deflate(new byte[65536]);
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("bomb0.bin", new byte[65536]) { Method = ZipEntrySpec.MethodDeflate, CompressedData = stream });
        for (int i = 1; i < 2000; i++)
        {
            builder.Add(new ZipEntrySpec("bomb" + i + ".bin", new byte[65536]) { Method = ZipEntrySpec.MethodDeflate, CompressedData = stream, OmitLocalRecord = true, CentralOffsetPointsToEntry = 0 });
        }

        Evaluated result = Run(builder);

        Assert.AreEqual(0, result.Validity.ReadableCount);
        Assert.IsTrue(result.Validity.Entries.All(static s => s.Disposition == ZipEntryDisposition.Overlapping));
        Assert.IsNotEmpty(result.Sink.Diagnostics);
        AssertCappedOverlapDiagnostics(result);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_TwoEntriesSharingOneLocalHeader_BothAreUnreadable()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Add(new ZipEntrySpec("b.xml", s_payload) { OmitLocalRecord = true, CentralOffsetPointsToEntry = 0 });
        builder.Add("c.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Overlapping, result[0].Disposition);
        Assert.AreEqual(ZipEntryDisposition.Overlapping, result[1].Disposition);
        Assert.IsTrue(result[2].IsReadable);
        Assert.AreEqual(2, result.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0611"));
        Diagnostic first = result.Sink.Diagnostics[0];
        Assert.AreEqual(0L, first.Location?.ByteOffset);
        Assert.AreEqual("a.xml", first.Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_EntryWhoseLocalHeaderIsForgedInsideAnotherEntrysData_BothAreUnreadable()
    {
        // The data of "outer" is a complete local record of "inner"; the central directory points "inner" into it.
        ZipLayout innerLayout = new ZipBuilder().Add("inner.xml", s_payload).BuildLayout();
        byte[] embedded = innerLayout.ToArray()[..(int)(innerLayout.Entries[0].DataOffset + innerLayout.Entries[0].DataLength)];
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("outer.xml", embedded));
        builder.Add(new ZipEntrySpec("inner.xml", s_payload) { OmitLocalRecord = true, CentralLocalHeaderOffset = 30 + 9 });
        builder.Add("after.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Overlapping, result[0].Disposition);
        Assert.AreEqual(ZipEntryDisposition.Overlapping, result[1].Disposition);
        Assert.IsTrue(result[2].IsReadable);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_EntriesBackToBackAndWithGaps_DoNotOverlap()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Add(new ZipEntrySpec("b.xml", s_payload) { GapBefore = new byte[17] });
        builder.Add(new ZipEntrySpec("c.xml", s_payload) { GapAfter = [0x50, 0x4B, 3, 4, 0, 0] });
        builder.Add("d.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(4, result.Validity.ReadableCount);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_DataEndingExactlyAtTheCentralDirectory_IsReadable()
    {
        Evaluated result = Run(Archive("a.xml"));

        Assert.IsTrue(result[0].IsReadable);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_DataReachingOneByteIntoTheCentralDirectory_OverlapsIt()
    {
        // The last entry of the data area, so that its data runs into the central directory right behind it.
        var last = new ZipEntrySpec("b.xml", s_payload);
        ZipBuilder builder = new ZipBuilder().Add("a.xml", s_payload).Add(last);
        last.CompressedSize = (ulong)s_payload.Length + 1;

        Evaluated result = Run(builder);

        Assert.IsTrue(result[0].IsReadable);
        Assert.AreEqual(ZipEntryDisposition.Overlapping, result[1].Disposition);
        Assert.AreEqual(1, result.Validity.ReadableCount);
        AssertSingleDiagnostic(result, "PS0611", "b.xml");
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_DataReachingIntoTheCentralDirectoryButNotPastTheSource_IsPs0611AndPastTheSourceIsPs0610()
    {
        var spec = new ZipEntrySpec("a.xml", s_payload);
        ZipBuilder builder = new ZipBuilder().Add(spec);
        ZipLayout layout = builder.BuildLayout();
        long sourceLength = layout.ToArray().Length;
        long room = sourceLength - layout.Entries[0].DataOffset;

        spec.CompressedSize = (ulong)room;
        Evaluated insideSource = Run(builder);
        spec.CompressedSize = (ulong)room + 1;
        Evaluated pastSource = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Overlapping, insideSource[0].Disposition);
        Assert.AreEqual("PS0611", insideSource.Sink.Diagnostics.Single().Code.Value);
        Assert.AreEqual(ZipEntryDisposition.OutOfRange, pastSource[0].Disposition);
        Assert.AreEqual("PS0610", pastSource.Sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_SeventyThousandEntriesSharingOneHeader_AreAllUnreadableQuickly()
    {
        byte[] stream = Deflate(new byte[1000]);
        byte[] content = new byte[1000];
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("p0", content) { Method = ZipEntrySpec.MethodDeflate, CompressedData = stream });
        for (int i = 1; i < 70_000; i++)
        {
            builder.Add(new ZipEntrySpec("p" + i, content) { Method = ZipEntrySpec.MethodDeflate, CompressedData = stream, OmitLocalRecord = true, CentralOffsetPointsToEntry = 0 });
        }

        Evaluated result = Run(builder);

        Assert.AreEqual(0, result.Validity.ReadableCount);
        Assert.AreEqual(70_000, result.Validity.Entries.Count(static s => s.Disposition == ZipEntryDisposition.Overlapping));
        AssertCappedOverlapDiagnostics(result);
    }

    [TestMethod]
    [Requirement("FR-PKG-038")]
    public void Evaluate_SeventyThousandEntries_ReadOneLocalHeaderEach()
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        for (int i = 0; i < 70_000; i++)
        {
            builder.Add("p" + i, []);
        }

        using var recording = new RecordingStream(new MemoryStream(builder.Build()));
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(recording, scope);
        recording.Reads.Clear();

        var validity = ZipEntryValidity.Evaluate(recording, scope, directory);

        Assert.AreEqual(70_000, validity.ReadableCount);
        Assert.HasCount(70_000, recording.Reads);
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- the overlap algorithm on its own ----

    private static bool[] Mark(long centralDirectoryStart, params (long Start, long End)[] ranges)
    {
        var input = new ZipOccupiedRange[ranges.Length];
        for (int i = 0; i < ranges.Length; i++)
        {
            input[i] = new ZipOccupiedRange(i, ranges[i].Start, ranges[i].End);
        }

        bool[] result = new bool[ranges.Length];
        ZipOverlapDetector.Mark(input, centralDirectoryStart, result);
        return result;
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_TouchingRanges_DoNotOverlap()
    {
        bool[] expected = [false, false, false];
        CollectionAssert.AreEqual(expected, Mark(1000, (0, 100), (100, 200), (200, 300)));
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_PartialOverlap_MarksBothOfThePair()
    {
        bool[] expected = [true, true, false];
        CollectionAssert.AreEqual(expected, Mark(1000, (0, 100), (99, 200), (200, 300)));
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_RangesGivenOutOfOrder_AreSortedFirst()
    {
        bool[] expected = [false, true, true, false];
        CollectionAssert.AreEqual(expected, Mark(1000, (300, 400), (100, 250), (200, 300), (0, 100)));
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_ContainedAndIdenticalRanges_AreMarked()
    {
        bool[] expected = [true, true, true, true, false];
        CollectionAssert.AreEqual(expected, Mark(1000, (0, 100), (10, 20), (15, 30), (15, 30), (100, 110)));
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_RangeEndingAfterTheCentralDirectoryStart_IsMarkedAlone()
    {
        bool[] expected = [false, true];
        CollectionAssert.AreEqual(expected, Mark(200, (0, 100), (100, 201)));
        bool[] touching = [false, false];
        CollectionAssert.AreEqual(touching, Mark(200, (0, 100), (100, 200)));
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_ReturnsTheNumberOfEntriesItMarked()
    {
        ZipOccupiedRange[] ranges =
        [
            new(0, 0, 10),
            new(1, 5, 15),
            new(2, 20, 30),
        ];
        bool[] overlapping = new bool[3];

        int marked = ZipOverlapDetector.Mark(ranges, 1000, overlapping);

        Assert.AreEqual(2, marked);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_NoRanges_MarksNothing()
    {
        Assert.AreEqual(0, ZipOverlapDetector.Mark([], 100, []));
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Mark_RandomRanges_AgreeWithThePairwiseDefinition()
    {
        var random = new Random(20261211);
        for (int trial = 0; trial < 600; trial++)
        {
            int count = random.Next(0, 40);
            long directoryStart = random.Next(150, 400);
            var input = new ZipOccupiedRange[count];
            for (int i = 0; i < count; i++)
            {
                long start = random.Next(0, 300);
                input[i] = new ZipOccupiedRange(i, start, start + random.Next(1, 60));
            }

            bool[] expected = new bool[count];
            for (int i = 0; i < count; i++)
            {
                expected[i] = input[i].End > directoryStart;
                for (int j = 0; j < count && !expected[i]; j++)
                {
                    expected[i] = i != j && input[i].Start < input[j].End && input[j].Start < input[i].End;
                }
            }

            bool[] actual = new bool[count];
            ZipOverlapDetector.Mark(input, directoryStart, actual);

            CollectionAssert.AreEqual(expected, actual, "Trial " + trial);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-038")]
    public void Mark_LargeInput_AllocatesNothingAndFinishesQuickly()
    {
        var random = new Random(7);
        var ranges = new ZipOccupiedRange[200_000];
        for (int i = 0; i < ranges.Length; i++)
        {
            long start = random.NextInt64(0, 100_000_000);
            ranges[i] = new ZipOccupiedRange(i, start, start + random.Next(1, 100));
        }

        bool[] overlapping = new bool[ranges.Length];
        // The first call on an input of this size sets up the sort and its comparer, which allocates once; only a later call is measured.
        ZipOverlapDetector.Mark((ZipOccupiedRange[])ranges.Clone(), long.MaxValue, new bool[ranges.Length]);
        long before = GC.GetAllocatedBytesForCurrentThread();

        ZipOverlapDetector.Mark(ranges, long.MaxValue, overlapping);

        Assert.IsLessThan(4096, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [Requirement("FR-PKG-038")]
    public void Mark_AllRangesIdentical_IsStillFast()
    {
        var ranges = new ZipOccupiedRange[300_000];
        for (int i = 0; i < ranges.Length; i++)
        {
            ranges[i] = new ZipOccupiedRange(i, 100, 200);
        }

        bool[] overlapping = new bool[ranges.Length];

        int marked = ZipOverlapDetector.Mark(ranges, long.MaxValue, overlapping);

        Assert.AreEqual(ranges.Length, marked);
    }

    // ---- FR-PKG-035: names ----

    [TestMethod]
    [Requirement("FR-PKG-035")]
    [DataRow("../x")]
    [DataRow("..")]
    [DataRow(".")]
    [DataRow("a/../b")]
    [DataRow("./a")]
    [DataRow("a/./b")]
    [DataRow("a/..")]
    [DataRow("/abs/path.xml")]
    [DataRow("a//b.xml")]
    [DataRow("//server/share/x")]
    [DataRow("C:/windows/x")]
    [DataRow("c:x")]
    [DataRow("Z:")]
    [DataRow("a\\b.xml")]
    [DataRow("..\\x")]
    [DataRow("a\0b.xml")]
    [DataRow("a\nb.xml")]
    [DataRow("a\tb.xml")]
    [DataRow("a\u007Fb.xml")]
    [DataRow("a\u0085b.xml")]
    [DataRow("a\u009Fb.xml")]
    [DataRow("")]
    public void IsValidItemName_HostileOrMalformedNames_AreRejected(string name)
    {
        Assert.IsFalse(ZipEntryValidity.IsValidItemName(name));
    }

    [TestMethod]
    [Requirement("FR-PKG-035")]
    [DataRow("[Content_Types].xml")]
    [DataRow("_rels/.rels")]
    [DataRow("ppt/slides/slide1.xml")]
    [DataRow("ppt/media/ü-中.png")]
    [DataRow("a.b/c..d/e...f")]
    [DataRow("ab:c/d")]
    [DataRow("1:x")]
    [DataRow("mimetype")]
    [DataRow("a b/c d.xml")]
    [DataRow(".hidden")]
    [DataRow("..x")]
    [DataRow("x..")]
    public void IsValidItemName_OrdinaryNames_AreAccepted(string name)
    {
        Assert.IsTrue(ZipEntryValidity.IsValidItemName(name));
    }

    [TestMethod]
    [Requirement("FR-PKG-035")]
    [DataRow("../x")]
    [DataRow("/abs.xml")]
    [DataRow("C:/x.xml")]
    [DataRow("a\\b.xml")]
    [DataRow("a\0b.xml")]
    [DataRow("a/../b.xml")]
    [DataRow("a//b.xml")]
    [DataRow("./a.xml")]
    public void Evaluate_HostileEntryName_IsIgnoredWithPs0613AndNeverRead(string name)
    {
        var builder = new ZipBuilder();
        builder.Add("ok.xml", s_payload);
        builder.Add(name, s_payload);
        using var recording = new RecordingStream(new MemoryStream(builder.Build()));
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(recording, scope);
        recording.Reads.Clear();

        var validity = ZipEntryValidity.Evaluate(recording, scope, directory);

        Assert.AreEqual(ZipEntryDisposition.Readable, validity.Entries[0].Disposition);
        Assert.AreEqual(ZipEntryDisposition.InvalidName, validity.Entries[1].Disposition);
        Assert.AreEqual(-1, validity.Entries[1].DataOffset);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0613", diagnostic.Code.Value);
        Assert.AreEqual(directory.Entries[1].CentralHeaderOffset, diagnostic.Location?.ByteOffset);
        Assert.IsFalse(diagnostic.Location!.PartName!.Contains('\0'), "The name in the diagnostic is sanitized.");
        Assert.HasCount(1, recording.Reads, "Only the good entry's header is read.");
    }

    [TestMethod]
    [Requirement("FR-PKG-035")]
    public void Evaluate_FolderItems_AreSetAsideSilently()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("ppt/", []));
        builder.Add(new ZipEntrySpec("../evil/", []));
        builder.Add("ppt/a.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Folder, result[0].Disposition);
        Assert.AreEqual(ZipEntryDisposition.Folder, result[1].Disposition);
        Assert.IsTrue(result[2].IsReadable);
        Assert.IsEmpty(result.Sink.Diagnostics);
        Assert.AreEqual(1, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-035")]
    public void Evaluate_NameDecodedFromCodePage437_IsJudgedAsDecoded()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec([(byte)'c', (byte)'a', (byte)'f', 0x82, (byte)'.', (byte)'x'], s_payload));
        builder.Add(new ZipEntrySpec([(byte)'a', 0x5C, (byte)'b'], s_payload));

        Evaluated result = Run(builder);

        Assert.IsTrue(result[0].IsReadable);
        Assert.AreEqual(ZipEntryDisposition.InvalidName, result[1].Disposition);
        Assert.AreEqual("PS0602,PS0613", string.Join(",", result.Codes));
    }

    // ---- FR-PKG-034: duplicates ----

    [TestMethod]
    [Requirement("FR-PKG-034")]
    public void Evaluate_NamesThatDifferOnlyInAsciiCase_TheFirstIsUsedAndTheLaterIgnoredWithPs0612()
    {
        var builder = new ZipBuilder();
        builder.Add("ppt/Slides/Slide1.xml", s_payload);
        builder.Add("other.xml", s_payload);
        builder.Add("PPT/slides/SLIDE1.XML", s_payload);
        builder.Add("ppt/slides/slide1.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.IsTrue(result[0].IsReadable);
        Assert.IsTrue(result[1].IsReadable);
        Assert.AreEqual(ZipEntryDisposition.DuplicateName, result[2].Disposition);
        Assert.AreEqual(ZipEntryDisposition.DuplicateName, result[3].Disposition);
        Assert.AreEqual(2, result.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0612"));
        Assert.AreEqual(2, result.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-034")]
    public void Evaluate_DuplicateOrderFollowsTheCentralDirectoryNotTheArchive()
    {
        ZipBuilder builder = Archive("a.xml", "A.XML");
        builder.CentralDirectoryOrder = [1, 0];

        Evaluated result = Run(builder);

        Assert.AreEqual("A.XML", result.Directory.Entries[0].Name);
        Assert.IsTrue(result[0].IsReadable);
        Assert.AreEqual(ZipEntryDisposition.DuplicateName, result[1].Disposition);
    }

    [TestMethod]
    [Requirement("FR-PKG-034")]
    public void Evaluate_NonAsciiLettersThatDifferInCase_AreDifferentNames()
    {
        Evaluated result = Run(Archive("é.xml", "É.xml"));

        Assert.AreEqual(2, result.Validity.ReadableCount);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-034")]
    public void Evaluate_FirstEntryUnreadable_StillWinsTheName()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { Flags = 1 });
        builder.Add("A.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual(ZipEntryDisposition.Encrypted, result[0].Disposition);
        Assert.AreEqual(ZipEntryDisposition.DuplicateName, result[1].Disposition);
        Assert.AreEqual("PS0604,PS0612", string.Join(",", result.Codes));
    }

    [TestMethod]
    [Requirement("FR-PKG-034")]
    public void Evaluate_DuplicatesDoNotTakePartInTheOverlapCheck()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Add(new ZipEntrySpec("A.xml", s_payload) { OmitLocalRecord = true, CentralOffsetPointsToEntry = 0 });

        Evaluated result = Run(builder);

        Assert.IsTrue(result[0].IsReadable);
        Assert.AreEqual(ZipEntryDisposition.DuplicateName, result[1].Disposition);
    }

    // ---- diagnostics ----

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_Diagnostics_AreReportedInDirectoryOrder()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("b.xml", s_payload) { Method = 12 });
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { Flags = 1 });
        builder.Add("../c.xml", s_payload);

        Evaluated result = Run(builder);

        Assert.AreEqual("PS0603,PS0604,PS0613", string.Join(",", result.Codes));
        CollectionAssert.AreEqual(
            result.Directory.Entries.Select(static e => e.CentralHeaderOffset).ToArray(),
            result.Sink.Diagnostics.Select(static d => d.Location?.ByteOffset ?? -1).ToArray());
    }

    [TestMethod]
    public void Evaluate_OutputIsIdenticalForTheSameArchive()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Add(new ZipEntrySpec("b.xml", s_payload) { OmitLocalRecord = true, CentralOffsetPointsToEntry = 0 });
        builder.Add(new ZipEntrySpec("c.xml", s_payload) { Flags = 1 });
        byte[] archive = builder.Build();

        Evaluated first = Run(archive);
        Evaluated second = Run(archive);

        CollectionAssert.AreEqual(first.Validity.Entries.ToArray(), second.Validity.Entries.ToArray());
        CollectionAssert.AreEqual(first.Codes, second.Codes);
    }

    // ---- arguments, cancellation, robustness ----

    [TestMethod]
    public void Evaluate_NullArguments_AreRejected()
    {
        using var stream = new MemoryStream(Archive("a.xml").Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var directory = ZipDirectory.Read(stream, scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEntryValidity.Evaluate(null!, scope, directory));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEntryValidity.Evaluate(stream, null!, directory));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEntryValidity.Evaluate(stream, scope, null!));
    }

    [TestMethod]
    public void Evaluate_EmptyArchive_HasNoVerdicts()
    {
        Evaluated result = Run(new ZipBuilder().Build());

        Assert.IsEmpty(result.Validity.Entries);
        Assert.AreEqual(0, result.Validity.ReadableCount);
    }

    [TestMethod]
    public void Evaluate_CancelledOperation_StopsTheScan()
    {
        var builder = new ZipBuilder();
        for (int i = 0; i < 3000; i++)
        {
            builder.Add("e" + i, []);
        }

        using var cancellation = new CancellationTokenSource();
        using var stream = new MemoryStream(builder.Build());
        using var readScope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var directory = ZipDirectory.Read(stream, readScope);
        cancellation.Cancel();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);

        Assert.Throws<OperationCanceledException>(() => ZipEntryValidity.Evaluate(stream, scope, directory));
    }

    [TestMethod]
    public void Evaluate_SourceThatReturnsOneByteAtATime_GivesTheSameVerdicts()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_payload) { DataDescriptor = true });
        builder.Add("b.xml", s_payload);
        builder.Add(new ZipEntrySpec("c.xml", s_payload) { Zip64 = true, DataDescriptor = true });
        byte[] archive = builder.Build();

        Evaluated expected = Run(archive);
        using Stream slow = TestStreams.Slow(new MemoryStream(archive), 1);
        Evaluated actual = Run(archive, slow);

        CollectionAssert.AreEqual(expected.Validity.Entries.ToArray(), actual.Validity.Entries.ToArray());
        Assert.AreEqual(3, actual.Validity.ReadableCount);
    }

    [TestMethod]
    [Requirement("FR-PKG-032")]
    public void Evaluate_MutatedArchives_NeverFailAndNeverLeaveOverlappingReadableEntries()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_payload);
        builder.Add(new ZipEntrySpec("b.xml", new byte[500]) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = true });
        builder.Add(new ZipEntrySpec("c.xml", s_payload) { Zip64 = true, DataDescriptor = true, DescriptorSignature = false });
        builder.Add("d/e.xml", s_payload);
        builder.Add(new ZipEntrySpec("f.xml", s_payload) { GapBefore = new byte[5] });
        builder.Add("g.xml", s_payload);
        byte[] original = builder.Build();
        var random = new Random(97);
        int evaluated = 0;
        for (int iteration = 0; iteration < 4000; iteration++)
        {
            byte[] mutated = (byte[])original.Clone();
            int changes = random.Next(1, 5);
            for (int c = 0; c < changes; c++)
            {
                mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
            }

            Evaluated result;
            try
            {
                result = Run(mutated);
            }
            catch (CorruptDocumentException)
            {
                continue;
            }
            catch (UnsupportedFormatException)
            {
                continue;
            }
            catch (ResourceLimitExceededException)
            {
                continue;
            }

            evaluated++;
            AssertReadableEntriesAreSound(result);
        }

        Assert.IsGreaterThan(500, evaluated, "The mutations must leave many archives that reach the evaluation.");
    }

    private static void AssertReadableEntriesAreSound(Evaluated result)
    {
        long directoryStart = result.Directory.EndRecords.CentralDirectoryOffset;
        var readable = new List<(long Start, long End)>();
        for (int i = 0; i < result.Directory.Entries.Length; i++)
        {
            ZipEntryState state = result.Validity.Entries[i];
            if (!state.IsReadable)
            {
                continue;
            }

            ZipEntryInfo entry = result.Directory.Entries[i];
            Assert.IsGreaterThan(entry.LocalHeaderOffset, state.DataOffset);
            long end = state.DataOffset + entry.CompressedSize + state.DescriptorLength;
            Assert.IsLessThanOrEqualTo(directoryStart, end);
            Assert.IsFalse(entry.IsEncrypted);
            Assert.IsTrue(ZipEntryValidity.IsReadableMethod(entry.Method));
            Assert.IsTrue(ZipEntryValidity.IsValidItemName(entry.Name));
            readable.Add((entry.LocalHeaderOffset, end));
        }

        for (int i = 0; i < readable.Count; i++)
        {
            for (int j = i + 1; j < readable.Count; j++)
            {
                Assert.IsFalse(readable[i].Start < readable[j].End && readable[j].Start < readable[i].End, "Readable entries overlap.");
            }
        }
    }

    /// <summary>A read-only seekable stream that logs every read: where it started and how many bytes were asked for.</summary>
    private sealed class RecordingStream(Stream inner) : Stream
    {
        public List<(long Position, int Length)> Reads { get; } = [];

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            Reads.Add((inner.Position, buffer.Length));
            return inner.Read(buffer);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return inner.Seek(offset, origin);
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
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
