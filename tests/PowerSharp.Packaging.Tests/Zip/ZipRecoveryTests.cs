// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="ZipRecovery"/> (T06.07.01, FR-PKG-080, FR-PKG-081; spec 06 section 6.4): the entry list rebuilt from local headers when the
/// central directory was removed or zeroed, Deflate data delimited by decompression and stored data by size, data descriptors in every shape,
/// the places where the scan stops, and the limits and checkpoints that apply to it. Archives are built byte by byte with <see cref="ZipBuilder"/>;
/// expected offsets, sizes and checksums come from the builder's layout and from <see cref="ZipCrc32"/>, never from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-080")]
[Requirement("FR-PKG-081")]
public sealed class ZipRecoveryTests
{
    private const long MiB = 1024 * 1024;

    private static readonly byte[] s_xml = [.. Enumerable.Range(0, 3_000).Select(static i => (byte)("<a:p>slide text</a:p>"[i % 21]))];

    private sealed record Recovered(ZipRecoveryResult Result, CollectingDiagnosticsSink Sink)
    {
        public ZipDirectory Directory => Result.Directory;

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public string[] Names => [.. Directory.Entries.Select(static e => e.Name)];
    }

    private static void AssertNames(Recovered result, params string[] expected)
    {
        AssertNames(result.Names, expected);
    }

    private static void AssertNames(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static byte[] Noise(int length, int seed)
    {
        byte[] data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    private static ZipEntrySpec Deflated(string name, byte[] data, bool descriptor = false)
    {
        return new ZipEntrySpec(name, data) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = descriptor };
    }

    private static Recovered Recover(byte[] archive, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        return new Recovered(ZipRecovery.Scan(stream, scope), sink);
    }

    private static byte[] ReadEntry(byte[] archive, ZipDirectory directory, int index)
    {
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var reader = new ZipReader(stream, directory, scope, CrcVerification.Strict);
        using Stream entry = reader.OpenEntry(directory.Entries[index]);
        using var output = new MemoryStream();
        entry.CopyTo(output);
        return output.ToArray();
    }

    private static void AssertEntryMatchesLayout(ZipEntryInfo entry, ZipEntrySpec spec, ZipEntryLayout layout)
    {
        Assert.AreEqual(layout.LocalHeaderOffset, entry.LocalHeaderOffset);
        Assert.AreEqual(spec.Method, entry.Method);
        Assert.AreEqual(layout.DataLength, entry.CompressedSize);
        Assert.AreEqual(spec.Data.LongLength, entry.UncompressedSize);
        Assert.AreEqual(ZipCrc32.Compute(spec.Data), entry.Crc32);
    }

    // ---- the central directory is gone ----

    [TestMethod]
    public void Scan_CentralDirectoryAndEndRecordRemoved_RebuildsEveryEntryFromTheLocalHeaders()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("[Content_Types].xml", s_xml));
        builder.Add(Deflated("ppt/presentation.xml", s_xml));
        builder.Add(Deflated("ppt/slides/slide1.xml", s_xml, descriptor: true));
        builder.Add(new ZipEntrySpec("ppt/media/image1.png", Noise(500, 1)));
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();

        Recovered result = Recover(archive);

        Assert.AreEqual(ZipRecoveryStop.EndOfSource, result.Result.Stop);
        Assert.AreEqual(archive.Length, result.Result.StopOffset);
        AssertNames(result, "[Content_Types].xml", "ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/media/image1.png");
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(i, result.Directory.Entries[i].Index);
            AssertEntryMatchesLayout(result.Directory.Entries[i], builder.Entries[i], layout.Entries[i]);
            CollectionAssert.AreEqual(builder.Entries[i].Data, ReadEntry(archive, result.Directory, i), "Entry " + i);
        }

        Assert.AreEqual(archive.Length, result.Directory.EndRecords.CentralDirectoryOffset);
        AssertNames(result.Codes, "PS0615");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Scan_ZeroedDirectory_RecoversEveryEntryAndStopsAtTheZeros(bool zeroTheEndRecordToo)
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_xml);
        builder.Add(Deflated("b.xml", s_xml));
        builder.Add(Deflated("c.xml", s_xml, descriptor: true));
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();
        long zeroEnd = zeroTheEndRecordToo ? archive.Length : layout.EndOfCentralDirectoryOffset;
        Array.Clear(archive, (int)layout.CentralDirectoryOffset, (int)(zeroEnd - layout.CentralDirectoryOffset));

        Recovered result = Recover(archive);

        Assert.AreEqual(ZipRecoveryStop.UnrecognizedData, result.Result.Stop);
        Assert.AreEqual(layout.CentralDirectoryOffset, result.Result.StopOffset);
        AssertNames(result, "a.xml", "b.xml", "c.xml");
        for (int i = 0; i < 3; i++)
        {
            AssertEntryMatchesLayout(result.Directory.Entries[i], builder.Entries[i], layout.Entries[i]);
        }
    }

    [TestMethod]
    public void Scan_EndRecordRemoved_StopsAtTheStartOfTheCentralDirectory()
    {
        var builder = new ZipBuilder { OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(Deflated("b.xml", s_xml));
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        Assert.AreEqual(ZipRecoveryStop.CentralDirectory, result.Result.Stop);
        Assert.AreEqual(layout.CentralDirectoryOffset, result.Result.StopOffset);
        AssertNames(result, "a.xml", "b.xml");
    }

    [TestMethod]
    public void Scan_IntactArchive_AgreesWithTheCentralDirectoryOnEveryField()
    {
        var builder = new ZipBuilder();
        builder.Add("[Content_Types].xml", s_xml);
        builder.Add(Deflated("ppt/presentation.xml", s_xml));
        builder.Add(Deflated("ppt/slides/slide1.xml", Noise(20_000, 2), descriptor: true));
        builder.Add(new ZipEntrySpec("ppt/media/image1.png", Noise(700, 3)) { DosTime = 0x4A21, DosDate = 0x5821 });
        builder.Add(new ZipEntrySpec("ppt/media/", []));
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var central = ZipDirectory.Read(stream, scope);

        Recovered result = Recover(archive);

        Assert.AreEqual(central.Entries.Length, result.Directory.Entries.Length);
        for (int i = 0; i < central.Entries.Length; i++)
        {
            ZipEntryInfo expected = central.Entries[i];
            ZipEntryInfo actual = result.Directory.Entries[i];
            Assert.AreEqual(expected.Name, actual.Name, "Name " + i);
            Assert.AreEqual(expected.LocalHeaderOffset, actual.LocalHeaderOffset, "Offset " + i);
            Assert.AreEqual(expected.Method, actual.Method, "Method " + i);
            Assert.AreEqual(expected.Flags, actual.Flags, "Flags " + i);
            Assert.AreEqual(expected.Crc32, actual.Crc32, "CRC " + i);
            Assert.AreEqual(expected.CompressedSize, actual.CompressedSize, "Compressed " + i);
            Assert.AreEqual(expected.UncompressedSize, actual.UncompressedSize, "Uncompressed " + i);
            Assert.AreEqual(expected.DosTime, actual.DosTime, "Time " + i);
            Assert.AreEqual(expected.DosDate, actual.DosDate, "Date " + i);
        }

        Assert.AreEqual(ZipRecoveryStop.CentralDirectory, result.Result.Stop);
    }

    [TestMethod]
    public void Scan_NoEntriesAtAll_ReturnsAnEmptyDirectoryAndSaysWhy()
    {
        Recovered empty = Recover([]);
        Recovered onlyEndRecord = Recover(new ZipBuilder().Build());
        Recovered garbage = Recover(Noise(5_000, 4).Select(static b => (byte)(b | 0x80)).ToArray());

        Assert.AreEqual(ZipRecoveryStop.EndOfSource, empty.Result.Stop);
        Assert.AreEqual(ZipRecoveryStop.CentralDirectory, onlyEndRecord.Result.Stop);
        Assert.AreEqual(ZipRecoveryStop.UnrecognizedData, garbage.Result.Stop);
        Assert.IsTrue(empty.Directory.Entries.IsEmpty && onlyEndRecord.Directory.Entries.IsEmpty && garbage.Directory.Entries.IsEmpty);
    }

    // ---- delimiting the data ----

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public void Scan_DeflateWithDataDescriptor_IsDelimitedByDecompressionInEveryDescriptorShape(bool signature, bool zip64)
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        for (int i = 0; i < 3; i++)
        {
            ZipEntrySpec entry = Deflated("part" + i + ".xml", [.. s_xml.Take(1_000 + (i * 700))], descriptor: true);
            entry.DescriptorSignature = signature;
            entry.Zip64 = zip64;
            builder.Add(entry);
        }

        builder.Add("last.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();

        Recovered result = Recover(archive);

        Assert.AreEqual(4, result.Directory.Entries.Length);
        for (int i = 0; i < 4; i++)
        {
            AssertEntryMatchesLayout(result.Directory.Entries[i], builder.Entries[i], layout.Entries[i]);
            CollectionAssert.AreEqual(builder.Entries[i].Data, ReadEntry(archive, result.Directory, i));
        }

        Assert.AreEqual(zip64, result.Directory.Entries[0].UsesZip64);
        Assert.AreEqual(ZipRecoveryStop.EndOfSource, result.Result.Stop);
    }

    [TestMethod]
    public void Scan_DeflateWithBitThreeButNoDescriptor_StillFindsTheNextHeader()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("a.xml", s_xml) { Method = ZipEntrySpec.MethodDeflate, Flags = ZipEntrySpec.FlagDataDescriptor });
        builder.Add("b.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml", "b.xml");
        Assert.AreEqual(layout.Entries[0].DataLength, result.Directory.Entries[0].CompressedSize);
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, result.Directory.Entries[1].LocalHeaderOffset);
    }

    [TestMethod]
    public void Scan_DeflateEndsExactlyAtTheEndOfItsStream_ForEveryLengthAroundTheDecoderBuffer()
    {
        int[] lengths = [1, 2, 7, 255, 4_095, 8_191, 8_192, 8_193, 16_384, 16_385, 40_000, 65_549];
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        foreach (int length in lengths)
        {
            // Unsigned descriptors: a byte too many or too few in the end of the data would put the next header in the wrong place.
            ZipEntrySpec noise = Deflated("noise" + length + ".bin", Noise(length, length), descriptor: true);
            noise.DescriptorSignature = false;
            builder.Add(noise);
            ZipEntrySpec text = Deflated("text" + length + ".xml", [.. Enumerable.Range(0, length).Select(static i => (byte)("slide "[i % 6]))], descriptor: true);
            text.DescriptorSignature = false;
            builder.Add(text);
        }

        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        Assert.AreEqual(lengths.Length * 2, result.Directory.Entries.Length);
        Assert.AreEqual(ZipRecoveryStop.EndOfSource, result.Result.Stop);
        for (int i = 0; i < result.Directory.Entries.Length; i++)
        {
            AssertEntryMatchesLayout(result.Directory.Entries[i], builder.Entries[i], layout.Entries[i]);
        }
    }

    [TestMethod]
    public void Scan_DeflateWithAWrongLocalSize_IsDelimitedByDecompressionAndKeepsTheLocalCrc()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("a.xml", s_xml) { Method = ZipEntrySpec.MethodDeflate, LocalCompressedSize = 0x00FF_FFFF });
        builder.Add("b.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml", "b.xml");
        Assert.AreEqual(layout.Entries[0].DataLength, result.Directory.Entries[0].CompressedSize);
        Assert.AreEqual(ZipCrc32.Compute(s_xml), result.Directory.Entries[0].Crc32);
    }

    [TestMethod]
    public void Scan_Zip64LocalSizesWithoutADescriptor_AreTakenFromTheLocalZip64Field()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("a.xml", s_xml) { Zip64 = true });
        builder.Add(new ZipEntrySpec("b.xml", s_xml) { Zip64 = true, Method = ZipEntrySpec.MethodDeflate });
        builder.Add("c.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        Assert.AreEqual(3, result.Directory.Entries.Length);
        Assert.IsTrue(result.Directory.Entries[0].UsesZip64);
        Assert.AreEqual(s_xml.Length, result.Directory.Entries[0].CompressedSize);
        Assert.AreEqual(layout.Entries[1].DataLength, result.Directory.Entries[1].CompressedSize);
        Assert.AreEqual(layout.Entries[2].LocalHeaderOffset, result.Directory.Entries[2].LocalHeaderOffset);
    }

    [TestMethod]
    public void Scan_Deflate64DelimitedBySize_IsKept()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("a.bin", [9, 9, 9]) { Method = 9, CompressedData = [3, 0] });
        builder.Add("b.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.bin", "b.xml");
        Assert.AreEqual((ushort)9, result.Directory.Entries[0].Method);
        Assert.AreEqual(2, result.Directory.Entries[0].CompressedSize);
    }

    // ---- where the scan stops ----

    [TestMethod]
    [DataRow(ZipEntrySpec.MethodStored)]
    [DataRow((ushort)9)]
    public void Scan_StoredOrDeflate64DataWithADescriptor_CannotBeDelimitedAndEndsTheScan(ushort method)
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(new ZipEntrySpec("b.bin", [1, 2, 3, 4]) { Method = method, CompressedData = method == 9 ? [3, 0] : null, DataDescriptor = true });
        builder.Add("c.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml");
        Assert.AreEqual(ZipRecoveryStop.Undelimitable, result.Result.Stop);
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, result.Result.StopOffset);
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, result.Directory.EndRecords.CentralDirectoryOffset);
    }

    [TestMethod]
    public void Scan_CorruptDeflateStream_EndsTheScanWithTheEntriesBeforeIt()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(new ZipEntrySpec("b.xml", s_xml) { Method = ZipEntrySpec.MethodDeflate, DataDescriptor = true, CompressedData = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF] });
        builder.Add("c.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml");
        Assert.AreEqual(ZipRecoveryStop.Undelimitable, result.Result.Stop);
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, result.Result.StopOffset);
    }

    [TestMethod]
    [DataRow("InHeader")]
    [DataRow("InName")]
    [DataRow("AfterHeader")]
    [DataRow("InStoredData")]
    [DataRow("InDeflateData")]
    [DataRow("InDeflateDataWithDescriptor")]
    [DataRow("BeforeDescriptorOfDeflate")]
    public void Scan_TruncatedFinalEntry_IsDroppedAndEarlierEntriesStayUsable(string cut)
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("first.xml", s_xml);
        builder.Add(Deflated("second.xml", s_xml));
        bool deflate = cut.Contains("Deflate", StringComparison.Ordinal);
        bool descriptor = cut.Contains("Descriptor", StringComparison.Ordinal);
        builder.Add(deflate ? Deflated("last-entry.xml", Noise(5_000, 5), descriptor) : new ZipEntrySpec("last-entry.xml", Noise(5_000, 5)));
        ZipLayout layout = builder.BuildLayout();
        ZipEntryLayout last = layout.Entries[2];
        long cutAt = cut switch
        {
            "InHeader" => last.LocalHeaderOffset + 12,
            "InName" => last.LocalHeaderOffset + 30 + 4,
            "AfterHeader" => last.DataOffset,
            "BeforeDescriptorOfDeflate" => last.DataOffset + last.DataLength - 1,
            _ => last.DataOffset + (last.DataLength / 2),
        };
        byte[] archive = layout.ToArray()[..(int)cutAt];

        Recovered result = Recover(archive);

        AssertNames(result, "first.xml", "second.xml");
        Assert.AreEqual(ZipRecoveryStop.Truncated, result.Result.Stop);
        Assert.AreEqual(last.LocalHeaderOffset, result.Result.StopOffset);
        CollectionAssert.AreEqual(s_xml, ReadEntry(archive, result.Directory, 1));
    }

    [TestMethod]
    public void Scan_BytesAfterTheLastEntryThatAreNoRecord_EndTheScanAsUnrecognized()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(new ZipEntrySpec("b.xml", s_xml) { GapAfter = [1, 2, 3, 4, 5, 6, 7, 8] });
        builder.Add("c.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml", "b.xml");
        Assert.AreEqual(ZipRecoveryStop.UnrecognizedData, result.Result.Stop);
        Assert.AreEqual(layout.Entries[1].DataOffset + layout.Entries[1].DataLength, result.Result.StopOffset);
    }

    // ---- what is accepted ----

    [TestMethod]
    public void Scan_GarbagePrefix_StartsAtTheFirstLocalHeader()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(Deflated("b.xml", s_xml, descriptor: true));
        builder.Prefix = [.. Enumerable.Repeat((byte)0xAA, 100)];
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml", "b.xml");
        Assert.AreEqual(100, result.Directory.Entries[0].LocalHeaderOffset);
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, result.Directory.Entries[1].LocalHeaderOffset);
        Assert.AreEqual(ZipRecoveryStop.EndOfSource, result.Result.Stop);
    }

    [TestMethod]
    public void Scan_PrefixWithASignatureWhoseHeaderDoesNotFit_SkipsToTheRealHeader()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);

        // A fake local header signature with a name length of 65,535 bytes, far beyond what the small source can hold.
        byte[] fake = new byte[30];
        fake[0] = 0x50;
        fake[1] = 0x4B;
        fake[2] = 0x03;
        fake[3] = 0x04;
        fake[26] = 0xFF;
        fake[27] = 0xFF;
        builder.Prefix = [0x01, 0x02, .. fake, 0x03];
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        AssertNames(result, "a.xml");
        Assert.AreEqual(layout.Entries[0].LocalHeaderOffset, result.Directory.Entries[0].LocalHeaderOffset);
    }

    [TestMethod]
    public void Scan_InvalidAndDuplicateNames_StayInTheDirectoryForTheValidityStageToJudge()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("../evil.xml", s_xml);
        builder.Add("a.xml", s_xml);
        builder.Add("A.xml", s_xml);
        builder.Add("ppt/", []);
        builder.Add("b.xml", s_xml);
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        ZipRecoveryResult result = ZipRecovery.Scan(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, result.Directory);

        Assert.AreEqual(5, result.Directory.Entries.Length);
        ZipEntryDisposition[] expected =
        [
            ZipEntryDisposition.InvalidName,
            ZipEntryDisposition.Readable,
            ZipEntryDisposition.DuplicateName,
            ZipEntryDisposition.Folder,
            ZipEntryDisposition.Readable,
        ];
        CollectionAssert.AreEqual(expected, validity.Entries.Select(static s => s.Disposition).ToArray());
        AssertNames([.. sink.Diagnostics.Select(static d => d.Code.Value).Order()], "PS0612", "PS0613", "PS0615");
    }

    [TestMethod]
    public void Scan_EncryptedAndUnknownMethodEntriesDelimitedBySize_StayInTheDirectory()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec("secret.xml", s_xml) { Flags = 0x0001 });
        builder.Add(new ZipEntrySpec("odd.bin", [1, 2, 3]) { Method = 99 });
        builder.Add("ok.xml", s_xml);
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ZipRecoveryResult result = ZipRecovery.Scan(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, result.Directory);

        ZipEntryDisposition[] expected = [ZipEntryDisposition.Encrypted, ZipEntryDisposition.UnsupportedMethod, ZipEntryDisposition.Readable];
        CollectionAssert.AreEqual(expected, validity.Entries.Select(static s => s.Disposition).ToArray());
    }

    [TestMethod]
    public void Scan_NameInCodePage437_IsDecodedAndReportedAsPs0602()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(new ZipEntrySpec([(byte)'d', 0x82, (byte)'.', (byte)'x'], s_xml));

        Recovered result = Recover(builder.Build());

        AssertNames(result, "dé.x");
        AssertNames([.. result.Codes.Order()], "PS0602", "PS0615");
    }

    // ---- limits, checkpoints and arguments ----

    [TestMethod]
    public void Scan_MoreEntriesThanMaxPackageEntries_FailsWithPs0511BeforeTheEntryIsAdded()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        for (int i = 0; i < 4; i++)
        {
            builder.Add("p" + i + ".xml", s_xml);
        }

        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server with { MaxPackageEntries = 3 }, new DiagnosticsReporter(sink));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipRecovery.Scan(stream, scope));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
        Assert.AreEqual(4, exception.ObservedValue);
        Assert.AreEqual("PS0511", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Scan_SourceLargerThanMaxInputBytes_FailsBeforeAnyRead()
    {
        byte[] archive = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true }.Add("a.xml", s_xml).Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server with { MaxInputBytes = 100 }, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipRecovery.Scan(stream, scope));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.AreEqual(0, stream.Position);
    }

    [TestMethod]
    public void Scan_DeflateBombWithADescriptor_StopsAtTheRatioAndNamesTheEntry()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(Deflated("ppt/embeddings/bomb.bin", new byte[16 * (int)MiB], descriptor: true));
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(sink));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipRecovery.Scan(stream, scope));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
        Assert.AreEqual("ppt/embeddings/bomb.bin", exception.Location?.PartName);
        Assert.AreEqual(0, scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    public void Scan_EntryOverMaxEntryUncompressedBytes_FailsAtTheLimit()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(Deflated("large.bin", Noise(3 * (int)MiB, 6), descriptor: true));
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Untrusted with { MaxEntryUncompressedBytes = MiB }, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipRecovery.Scan(stream, scope));

        Assert.AreEqual(LimitIds.MaxEntryUncompressedBytes, exception.LimitId);
        Assert.AreEqual("large.bin", exception.Location?.PartName);
    }

    [TestMethod]
    public void Scan_EntriesTogetherOverMaxTotalUncompressedBytes_FailAndLeaveNothingCharged()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(Deflated("one.bin", Noise((int)(1.5 * MiB), 7), descriptor: true));
        builder.Add(Deflated("two.bin", Noise((int)(1.5 * MiB), 8), descriptor: true));
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Untrusted with { MaxTotalUncompressedBytes = 2 * MiB }, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ZipRecovery.Scan(stream, scope));

        Assert.AreEqual(LimitIds.MaxTotalUncompressedBytes, exception.LimitId);
        Assert.AreEqual("two.bin", exception.Location?.PartName);
        Assert.AreEqual(0, scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    public void Scan_ThenReadingEveryEntry_DoesNotCountTheUnpackedBytesTwice()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(Deflated("one.bin", Noise((int)(1.5 * MiB), 9), descriptor: true));
        builder.Add(Deflated("two.bin", Noise((int)(1.5 * MiB), 10), descriptor: true));
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Untrusted with { MaxTotalUncompressedBytes = 4 * MiB }, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ZipRecoveryResult result = ZipRecovery.Scan(stream, scope);
        Assert.AreEqual(0, scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));

        using var reader = new ZipReader(stream, result.Directory, scope, CrcVerification.Strict);
        long total = 0;
        foreach (ZipEntryInfo entry in result.Directory.Entries)
        {
            using Stream data = reader.OpenEntry(entry);
            byte[] buffer = new byte[64 * 1024];
            int read;
            while ((read = data.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
            }
        }

        Assert.AreEqual(2 * (long)(1.5 * MiB), total);
        Assert.AreEqual(total, scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    public void Scan_CancelledOperation_StopsWhileDecompressing()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add(Deflated("a.xml", s_xml, descriptor: true));
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        using var cancellation = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => ZipRecovery.Scan(stream, scope));
    }

    [TestMethod]
    public void Scan_InvalidArguments_AreRejected()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.Scan(null!, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.Scan(stream, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ZipRecovery.Scan(new NonSeekableStream(), scope));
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
            return 0;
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
