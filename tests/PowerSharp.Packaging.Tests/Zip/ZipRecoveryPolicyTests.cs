// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of the policies of <see cref="ZipRecovery"/> (T06.07.02): a truncated final entry is dropped and reported with PS0616 while the entries
/// before it stay usable (FR-PKG-083), and a local header that disagrees with its central directory header in name, method or sizes is reported
/// with PS0617 while the central directory wins (FR-PKG-084). Archives are built byte by byte with <see cref="ZipBuilder"/>; expected offsets
/// and names come from the builder's layout and from the specs, never from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-083")]
[Requirement("FR-PKG-084")]
public sealed class ZipRecoveryPolicyTests
{
    private static readonly byte[] s_xml = [.. Enumerable.Range(0, 3_000).Select(static i => (byte)("<a:p>slide text</a:p>"[i % 21]))];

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

    private static void AssertSequence(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static string[] CodesOf(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    // ---- FR-PKG-083: a truncated final entry ----

    private sealed record Recovered(ZipRecoveryResult Result, CollectingDiagnosticsSink Sink, byte[] Archive)
    {
        public ZipDirectory Directory => Result.Directory;

        public string[] Names => [.. Directory.Entries.Select(static e => e.Name)];
    }

    private static Recovered Recover(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        return new Recovered(ZipRecovery.Recover(stream, scope), sink, archive);
    }

    private static byte[] ReadRecoveredEntry(Recovered recovered, int index)
    {
        using var stream = new MemoryStream(recovered.Archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var reader = new ZipReader(stream, recovered.Directory, scope, CrcVerification.Strict);
        using Stream entry = reader.OpenEntry(recovered.Directory.Entries[index]);
        using var output = new MemoryStream();
        entry.CopyTo(output);
        return output.ToArray();
    }

    private static (byte[] Archive, ZipEntryLayout Last) BuildCutArchive(string cut, string lastName = "last-entry.xml", bool utf8 = false)
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("first.xml", s_xml);
        builder.Add(Deflated("second.xml", s_xml));
        bool deflate = cut.Contains("Deflate", StringComparison.Ordinal);
        bool descriptor = cut.Contains("Descriptor", StringComparison.Ordinal);
        byte[] data = Noise(5_000, 5);
        ZipEntrySpec last = deflate ? Deflated(lastName, data, descriptor) : new ZipEntrySpec(lastName, data);
        last.NameIsUtf8 = utf8;
        builder.Add(last);
        ZipLayout layout = builder.BuildLayout();
        ZipEntryLayout lastLayout = layout.Entries[2];
        long cutAt = cut switch
        {
            "InHeader" => lastLayout.LocalHeaderOffset + 12,
            "InName" => lastLayout.LocalHeaderOffset + 30 + 4,
            "AfterHeader" => lastLayout.DataOffset,
            "BeforeDescriptorOfDeflate" => lastLayout.DataOffset + lastLayout.DataLength - 1,
            _ => lastLayout.DataOffset + (lastLayout.DataLength / 2),
        };
        return (layout.ToArray()[..(int)cutAt], lastLayout);
    }

    [TestMethod]
    [DataRow("InHeader", false)]
    [DataRow("InName", false)]
    [DataRow("AfterHeader", true)]
    [DataRow("InStoredData", true)]
    [DataRow("InDeflateData", true)]
    [DataRow("InDeflateDataWithDescriptor", true)]
    [DataRow("BeforeDescriptorOfDeflate", true)]
    public void Recover_TruncatedFinalEntry_IsDroppedWithPS0616AndEarlierEntriesStayUsable(string cut, bool nameKnown)
    {
        (byte[] archive, ZipEntryLayout last) = BuildCutArchive(cut);

        Recovered result = Recover(archive);

        AssertSequence(result.Names, "first.xml", "second.xml");
        Assert.AreEqual(ZipRecoveryStop.Truncated, result.Result.Stop);
        AssertSequence(CodesOf(result.Sink), "PS0615", "PS0616");
        Diagnostic truncated = result.Sink.Diagnostics[1];
        Assert.AreEqual(last.LocalHeaderOffset, truncated.Location?.ByteOffset);
        Assert.AreEqual(nameKnown ? "last-entry.xml" : null, truncated.Location?.PartName);
        CollectionAssert.AreEqual(s_xml, ReadRecoveredEntry(result, 0));
        CollectionAssert.AreEqual(s_xml, ReadRecoveredEntry(result, 1));
    }

    [TestMethod]
    public void Recover_TruncatedFinalEntryWithUtf8Name_NamesTheEntryAsText()
    {
        const string Name = "ppt/slides/für-été.xml";
        (byte[] archive, ZipEntryLayout last) = BuildCutArchive("InStoredData", Name, utf8: true);

        Recovered result = Recover(archive);

        Assert.AreEqual(ZipRecoveryStop.Truncated, result.Result.Stop);
        Diagnostic truncated = result.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0616");
        Assert.AreEqual(Name, truncated.Location?.PartName);
        Assert.AreEqual(last.LocalHeaderOffset, truncated.Location?.ByteOffset);
    }

    [TestMethod]
    public void Recover_OnlyEntryTruncated_ReturnsAnEmptyDirectoryWithPS0616()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("only.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray()[..(int)(layout.Entries[0].DataOffset + 100)]);

        Assert.IsEmpty(result.Directory.Entries);
        Assert.AreEqual(0, result.Result.StopOffset);
        AssertSequence(CodesOf(result.Sink), "PS0615", "PS0616");
        Assert.AreEqual("only.xml", result.Sink.Diagnostics[1].Location?.PartName);
    }

    [TestMethod]
    public void Recover_CentralDirectoryCutInTheMiddle_IsNotATruncatedEntry()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_xml);
        builder.Add(Deflated("b.xml", s_xml));
        builder.Add("c.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray()[..(int)(layout.CentralDirectoryOffset + 60)];

        Recovered result = Recover(archive);

        Assert.AreEqual(ZipRecoveryStop.CentralDirectory, result.Result.Stop);
        AssertSequence(result.Names, "a.xml", "b.xml", "c.xml");
        AssertSequence(CodesOf(result.Sink), "PS0615");
    }

    [TestMethod]
    public void Recover_ZeroedDirectory_IsNotATruncatedEntry()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_xml);
        builder.Add(Deflated("b.xml", s_xml, descriptor: true));
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();
        Array.Clear(archive, (int)layout.CentralDirectoryOffset, archive.Length - (int)layout.CentralDirectoryOffset);

        Recovered result = Recover(archive);

        Assert.AreEqual(ZipRecoveryStop.UnrecognizedData, result.Result.Stop);
        AssertSequence(CodesOf(result.Sink), "PS0615");
    }

    [TestMethod]
    public void Recover_DataThatCannotBeDelimited_IsNotATruncatedEntry()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(new ZipEntrySpec("b.xml", s_xml) { DataDescriptor = true });
        builder.Add("c.xml", s_xml);
        ZipLayout layout = builder.BuildLayout();

        Recovered result = Recover(layout.ToArray());

        Assert.AreEqual(ZipRecoveryStop.Undelimitable, result.Result.Stop);
        AssertSequence(result.Names, "a.xml");
        AssertSequence(CodesOf(result.Sink), "PS0615");
    }

    [TestMethod]
    public void Recover_ArchiveWithoutCentralDirectory_ReportsOnlyPS0615()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        builder.Add(Deflated("b.xml", s_xml, descriptor: true));

        Recovered result = Recover(builder.Build());

        Assert.AreEqual(ZipRecoveryStop.EndOfSource, result.Result.Stop);
        AssertSequence(CodesOf(result.Sink), "PS0615");
    }

    [TestMethod]
    public void ReportTruncatedEntry_OtherStops_ReportNothingAndReturnFalse()
    {
        var builder = new ZipBuilder { OmitCentralDirectory = true, OmitEndOfCentralDirectory = true };
        builder.Add("a.xml", s_xml);
        byte[] archive = builder.Build();
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        ZipRecoveryResult scanned = ZipRecovery.Scan(stream, scope);
        int before = sink.Diagnostics.Count;

        bool reported = ZipRecovery.ReportTruncatedEntry(stream, scope, scanned);

        Assert.IsFalse(reported);
        Assert.AreEqual(before, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void ReportTruncatedEntry_TruncatedScan_ReportsOnceAndReturnsTrue()
    {
        (byte[] archive, ZipEntryLayout last) = BuildCutArchive("InStoredData");
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        ZipRecoveryResult scanned = ZipRecovery.Scan(stream, scope);

        bool reported = ZipRecovery.ReportTruncatedEntry(stream, scope, scanned);

        Assert.IsTrue(reported);
        Diagnostic truncated = sink.Diagnostics.Single(static d => d.Code.Value == "PS0616");
        Assert.AreEqual(last.LocalHeaderOffset, truncated.Location?.ByteOffset);
    }

    [TestMethod]
    public void ReportTruncatedEntry_InvalidArguments_AreRejected()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream();
        var result = new ZipRecoveryResult(new ZipDirectory(new ZipEndRecords(0, null, 0, 0, 0, 0), []), ZipRecoveryStop.Truncated, 0);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportTruncatedEntry(null!, scope, result));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportTruncatedEntry(stream, null!, result));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportTruncatedEntry(stream, scope, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ZipRecovery.ReportTruncatedEntry(TestStreams.NonSeekable(new MemoryStream()), scope, result));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.Recover(null!, scope));
    }

    // ---- FR-PKG-084: a local header that disagrees with the central directory ----

    private sealed record Checked(ZipDirectory Directory, ZipEntryValidity Validity, ImmutableArray<ZipHeaderMismatch> Mismatches, CollectingDiagnosticsSink Sink, ZipLayout Layout);

    private static Checked Compare(ZipBuilder builder)
    {
        ZipLayout layout = builder.BuildLayout();
        using var stream = new MemoryStream(layout.ToArray(), writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, directory);
        ImmutableArray<ZipHeaderMismatch> mismatches = ZipRecovery.ReportHeaderMismatches(stream, scope, directory, validity);
        return new Checked(directory, validity, mismatches, sink, layout);
    }

    private static string[] Mismatching(Checked result)
    {
        return [.. result.Sink.Diagnostics.Where(static d => d.Code.Value == "PS0617").Select(static d => d.Location?.PartName ?? "?")];
    }

    private static Checked CompareOne(ZipEntrySpec spec)
    {
        var builder = new ZipBuilder();
        builder.Add(spec);
        return Compare(builder);
    }

    [TestMethod]
    public void ReportHeaderMismatches_ConsistentArchive_ReportsNothing()
    {
        var builder = new ZipBuilder();
        builder.Add("[Content_Types].xml", s_xml);
        builder.Add(Deflated("ppt/presentation.xml", s_xml));
        builder.Add(Deflated("ppt/slides/slide1.xml", Noise(9_000, 3), descriptor: true));
        builder.Add(new ZipEntrySpec("ppt/media/image1.png", Noise(400, 4)) { Zip64 = true });
        builder.Add(new ZipEntrySpec("ppt/slides/für.xml", s_xml));
        builder.Add(new ZipEntrySpec("ppt/media/", []));
        builder.Add(new ZipEntrySpec("ppt/media/legacy.xml", s_xml) { NameBytes = [0x70, 0x70, 0x74, 0x2F, 0x82, 0x2E, 0x78, 0x6D, 0x6C] });

        Checked result = Compare(builder);

        Assert.IsEmpty(result.Mismatches);
        Assert.IsEmpty(Mismatching(result));
    }

    [TestMethod]
    public void ReportHeaderMismatches_DifferentName_ReportsPS0617AndTheCentralNameWins()
    {
        var spec = new ZipEntrySpec("ppt/local-name.xml", s_xml) { CentralNameBytes = Encoding.UTF8.GetBytes("ppt/central-name.xml") };

        Checked result = CompareOne(spec);

        Assert.AreEqual(new ZipHeaderMismatch(0, ZipHeaderFields.Name), result.Mismatches.Single());
        Assert.AreEqual("ppt/central-name.xml", result.Directory.Entries[0].Name);
        Diagnostic mismatch = result.Sink.Diagnostics.Single(static d => d.Code.Value == "PS0617");
        Assert.AreEqual("ppt/central-name.xml", mismatch.Location?.PartName);
        Assert.AreEqual(result.Layout.Entries[0].LocalHeaderOffset, mismatch.Location?.ByteOffset);
        Assert.IsTrue(result.Validity.Entries[0].IsReadable);
    }

    [TestMethod]
    public void ReportHeaderMismatches_NameThatDiffersOnlyInTheEncodingFlag_IsADifference()
    {
        // The central header says UTF-8 and the local one says nothing: the bytes decode to different text.
        byte[] bytes = Encoding.UTF8.GetBytes("ppt/é.xml");
        var spec = new ZipEntrySpec(bytes, s_xml) { Flags = 0, CentralFlags = ZipEntrySpec.FlagUtf8 };

        Checked result = CompareOne(spec);

        Assert.AreEqual(ZipHeaderFields.Name, result.Mismatches.Single().Fields);
        Assert.AreEqual("ppt/é.xml", result.Directory.Entries[0].Name);
    }

    [TestMethod]
    public void ReportHeaderMismatches_DifferentMethod_ReportsPS0617()
    {
        var spec = new ZipEntrySpec("a.xml", s_xml) { Method = ZipEntrySpec.MethodStored, CentralMethod = ZipEntrySpec.MethodDeflate };

        Checked result = CompareOne(spec);

        Assert.AreEqual(new ZipHeaderMismatch(0, ZipHeaderFields.Method), result.Mismatches.Single());
        Assert.AreEqual(ZipEntrySpec.MethodDeflate, result.Directory.Entries[0].Method);
        AssertSequence(Mismatching(result), "a.xml");
    }

    [TestMethod]
    public void ReportHeaderMismatches_DifferentCompressedSize_ReportsPS0617AndTheCentralSizeWins()
    {
        var spec = new ZipEntrySpec("a.xml", s_xml) { LocalCompressedSize = 7 };

        Checked result = CompareOne(spec);

        Assert.AreEqual(new ZipHeaderMismatch(0, ZipHeaderFields.CompressedSize), result.Mismatches.Single());
        Assert.AreEqual(s_xml.LongLength, result.Directory.Entries[0].CompressedSize);
    }

    [TestMethod]
    public void ReportHeaderMismatches_DifferentUncompressedSize_ReportsPS0617()
    {
        var spec = new ZipEntrySpec("a.xml", s_xml) { LocalUncompressedSize = (ulong)s_xml.Length + 1 };

        Checked result = CompareOne(spec);

        Assert.AreEqual(new ZipHeaderMismatch(0, ZipHeaderFields.UncompressedSize), result.Mismatches.Single());
        Assert.AreEqual(s_xml.LongLength, result.Directory.Entries[0].UncompressedSize);
    }

    [TestMethod]
    public void ReportHeaderMismatches_SeveralDifferences_AreOneDiagnosticWithAllFields()
    {
        var spec = new ZipEntrySpec("local.xml", s_xml)
        {
            CentralNameBytes = Encoding.UTF8.GetBytes("central.xml"),
            Method = ZipEntrySpec.MethodStored,
            CentralMethod = ZipEntrySpec.MethodDeflate,
            LocalCompressedSize = 1,
            LocalUncompressedSize = 2,
        };

        Checked result = CompareOne(spec);

        const ZipHeaderFields All = ZipHeaderFields.Name | ZipHeaderFields.Method | ZipHeaderFields.CompressedSize | ZipHeaderFields.UncompressedSize;
        Assert.AreEqual(new ZipHeaderMismatch(0, All), result.Mismatches.Single());
        AssertSequence(Mismatching(result), "central.xml");
    }

    [TestMethod]
    public void ReportHeaderMismatches_DataDescriptor_ZeroLocalSizesAreNotADifference()
    {
        Checked result = CompareOne(Deflated("a.xml", s_xml, descriptor: true));

        Assert.IsEmpty(result.Mismatches);
        Assert.IsEmpty(Mismatching(result));
    }

    [TestMethod]
    public void ReportHeaderMismatches_DataDescriptor_LocalSizesAreNotComparedWhateverTheyHold()
    {
        ZipEntrySpec spec = Deflated("a.xml", s_xml, descriptor: true);
        spec.LocalCompressedSize = 5;
        spec.LocalUncompressedSize = 6;

        Checked result = CompareOne(spec);

        Assert.IsEmpty(result.Mismatches);
    }

    [TestMethod]
    public void ReportHeaderMismatches_DataDescriptorWithOtherDifferences_StillComparesNameAndMethod()
    {
        ZipEntrySpec spec = Deflated("local.xml", s_xml, descriptor: true);
        spec.CentralNameBytes = Encoding.UTF8.GetBytes("central.xml");
        spec.CentralMethod = ZipEntrySpec.MethodStored;

        Checked result = CompareOne(spec);

        Assert.AreEqual(ZipHeaderFields.Name | ZipHeaderFields.Method, result.Mismatches.Single().Fields);
    }

    [TestMethod]
    public void ReportHeaderMismatches_Zip64Sizes_AreComparedAfterTheZip64FieldsAreApplied()
    {
        var consistent = new ZipEntrySpec("a.xml", s_xml) { Zip64 = true };
        var differing = new ZipEntrySpec("b.xml", s_xml) { Zip64 = true, LocalUncompressedSize = 123_456 };
        var builder = new ZipBuilder();
        builder.Add(consistent);
        builder.Add(differing);

        Checked result = Compare(builder);

        Assert.AreEqual(new ZipHeaderMismatch(1, ZipHeaderFields.UncompressedSize), result.Mismatches.Single());
        AssertSequence(Mismatching(result), "b.xml");
    }

    [TestMethod]
    public void ReportHeaderMismatches_CentralDirectoryWins_TheEntryIsReadWithTheCentralValues()
    {
        // The local compressed size is wrong; the data is read by the central size and is whole.
        var spec = new ZipEntrySpec("a.xml", s_xml) { Method = ZipEntrySpec.MethodDeflate, LocalCompressedSize = 3 };
        var builder = new ZipBuilder();
        builder.Add(spec);
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();
        using var stream = new MemoryStream(archive, writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var directory = ZipDirectory.Read(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, directory);

        ImmutableArray<ZipHeaderMismatch> mismatches = ZipRecovery.ReportHeaderMismatches(stream, scope, directory, validity);

        Assert.AreEqual(ZipHeaderFields.CompressedSize, mismatches.Single().Fields);
        using var reader = new ZipReader(stream, directory, validity, scope, CrcVerification.Strict);
        using Stream data = reader.OpenEntry(directory.Entries[0]);
        using var output = new MemoryStream();
        data.CopyTo(output);
        CollectionAssert.AreEqual(s_xml, output.ToArray());
    }

    [TestMethod]
    public void ReportHeaderMismatches_SeveralEntries_ListsOnlyTheDisagreeingOnesInDirectoryOrder()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("a.xml", s_xml) { LocalUncompressedSize = 1 });
        builder.Add("b.xml", s_xml);
        builder.Add(new ZipEntrySpec("c.xml", s_xml) { CentralNameBytes = Encoding.UTF8.GetBytes("d.xml") });
        builder.Add("e.xml", s_xml);

        Checked result = Compare(builder);

        Assert.HasCount(2, result.Mismatches);
        Assert.AreEqual(0, result.Mismatches[0].EntryIndex);
        Assert.AreEqual(2, result.Mismatches[1].EntryIndex);
        AssertSequence(Mismatching(result), "a.xml", "d.xml");
    }

    [TestMethod]
    public void ReportHeaderMismatches_EntriesThatCannotBeRead_AreNotCompared()
    {
        // The second entry repeats the central name of the first (PS0612), so it is not readable, and its local name differs.
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_xml);
        builder.Add(new ZipEntrySpec("other.xml", s_xml) { CentralNameBytes = Encoding.UTF8.GetBytes("A.XML") });
        builder.Add(new ZipEntrySpec("dangling.xml", s_xml) { OmitLocalRecord = true });

        Checked result = Compare(builder);

        Assert.IsFalse(result.Validity.Entries[1].IsReadable);
        Assert.IsFalse(result.Validity.Entries[2].IsReadable);
        Assert.IsEmpty(result.Mismatches);
        Assert.IsEmpty(Mismatching(result));
    }

    [TestMethod]
    public void ReportHeaderMismatches_HeaderWithTheLongestNameAndExtraField_IsReadThroughOneBuffer()
    {
        string name = new('n', ushort.MaxValue - 1000);
        var spec = new ZipEntrySpec(name, s_xml) { CentralNameBytes = Encoding.UTF8.GetBytes(name[..^1] + "m") };
        spec.LocalExtraFields.Add(new ZipExtraField(0xCAFE, new byte[ushort.MaxValue - 5000]));

        Checked result = CompareOne(spec);

        Assert.AreEqual(ZipHeaderFields.Name, result.Mismatches.Single().Fields);
    }

    [TestMethod]
    public void ReportHeaderMismatches_Cancelled_Stops()
    {
        var builder = new ZipBuilder();
        for (int i = 0; i < 1_200; i++)
        {
            builder.Add("p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml", [1, 2, 3]);
        }

        using var stream = new MemoryStream(builder.Build(), writable: false);
        using var cancellation = new CancellationTokenSource();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);
        var directory = ZipDirectory.Read(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, directory);
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => ZipRecovery.ReportHeaderMismatches(stream, scope, directory, validity));
    }

    [TestMethod]
    public void ReportHeaderMismatches_InvalidArguments_AreRejected()
    {
        var builder = new ZipBuilder();
        builder.Add("a.xml", s_xml);
        using var stream = new MemoryStream(builder.Build(), writable: false);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var directory = ZipDirectory.Read(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, directory);
        var other = new ZipBuilder();
        other.Add("a.xml", s_xml);
        other.Add("b.xml", s_xml);
        using var otherStream = new MemoryStream(other.Build(), writable: false);
        var otherValidity = ZipEntryValidity.Evaluate(otherStream, scope, ZipDirectory.Read(otherStream, scope));

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportHeaderMismatches(null!, scope, directory, validity));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportHeaderMismatches(stream, null!, directory, validity));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportHeaderMismatches(stream, scope, null!, validity));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ZipRecovery.ReportHeaderMismatches(stream, scope, directory, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ZipRecovery.ReportHeaderMismatches(TestStreams.NonSeekable(new MemoryStream()), scope, directory, validity));
        _ = Assert.ThrowsExactly<ArgumentException>(() => ZipRecovery.ReportHeaderMismatches(stream, scope, directory, otherValidity));
    }

    // ---- recovery mode: the local headers are the authority, so there is nothing to compare ----

    [TestMethod]
    public void Recover_LocalHeaderThatDisagreesWithTheCentralDirectory_ReportsNoPS0617()
    {
        var spec = new ZipEntrySpec("local.xml", s_xml) { CentralNameBytes = Encoding.UTF8.GetBytes("central.xml") };
        var builder = new ZipBuilder { OmitEndOfCentralDirectory = true };
        builder.Add(spec);

        Recovered result = Recover(builder.Build());

        AssertSequence(result.Names, "local.xml");
        AssertSequence(CodesOf(result.Sink), "PS0615");
    }
}
