// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderVersion = PowerSharp.Testing.Builders.CfbVersion;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>Header parsing and validation of compound files (T06.04.01, FR-PKG-330).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-330")]
public sealed class CfbHeaderTests
{
    private static readonly string[] s_threeDeviations = ["Header.MinorVersion", "Header.DirectorySectorCount", "Header.MiniStreamCutoff"];

    private static byte[] Build(BuilderVersion version, Action<CfbBuilder>? configure = null)
    {
        var builder = new CfbBuilder(version);
        builder.Root.AddStream("Data", new byte[100]);
        configure?.Invoke(builder);
        return builder.Build();
    }

    private static (CfbHeader Header, RecordingDiagnosticsSink Sink) Read(byte[] bytes)
    {
        var sink = new RecordingDiagnosticsSink();
        var header = CfbHeader.Read(bytes, new DiagnosticsReporter(sink));
        return (header, sink);
    }

    private static (CorruptDocumentException Exception, RecordingDiagnosticsSink Sink) ReadFailure(byte[] bytes)
    {
        var sink = new RecordingDiagnosticsSink();
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => CfbHeader.Read(bytes, new DiagnosticsReporter(sink)));
        return (exception, sink);
    }

    [TestMethod]
    public void Read_Version3File_ParsesEveryFieldWithoutDiagnostics()
    {
        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V3));

        Assert.AreEqual((ushort)3, header.MajorVersion);
        Assert.AreEqual((ushort)0x003E, header.MinorVersion);
        Assert.AreEqual((ushort)9, header.SectorShift);
        Assert.AreEqual(512, header.SectorSize);
        Assert.AreEqual((ushort)6, header.MiniSectorShift);
        Assert.AreEqual(64, header.MiniSectorSize);
        Assert.IsFalse(header.IsVersion4);
        Assert.AreEqual(Guid.Empty, header.Clsid);
        Assert.AreEqual(0UL, header.Reserved);
        Assert.AreEqual(0u, header.DirectorySectorCount);
        Assert.AreEqual(1u, header.FatSectorCount);
        Assert.AreEqual(4096u, header.MiniStreamCutoff);
        Assert.AreEqual(0u, header.TransactionSignature);
        Assert.AreEqual(109, header.DifatEntries.Length);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_Version4File_UsesTheLargeSector()
    {
        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V4));

        Assert.AreEqual((ushort)4, header.MajorVersion);
        Assert.AreEqual((ushort)12, header.SectorShift);
        Assert.AreEqual(4096, header.SectorSize);
        Assert.IsTrue(header.IsVersion4);
        Assert.AreEqual(64, header.MiniSectorSize);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_HeaderFields_AreTakenAsStored()
    {
        byte[] bytes = Build(
            BuilderVersion.V3,
            builder =>
            {
                builder.FirstDirectorySector = 7;
                builder.FatSectorCount = 3;
                builder.FirstMiniFatSector = 11;
                builder.MiniFatSectorCount = 2;
                builder.FirstDifatSector = 13;
                builder.DifatSectorCount = 5;
                builder.TransactionSignature = 0xCAFEBABE;
                builder.DifatOverrides[0] = 42;
                builder.DifatOverrides[108] = 99;
            });

        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(bytes);

        Assert.AreEqual(7u, header.FirstDirectorySector);
        Assert.AreEqual(3u, header.FatSectorCount);
        Assert.AreEqual(11u, header.FirstMiniFatSector);
        Assert.AreEqual(2u, header.MiniFatSectorCount);
        Assert.AreEqual(13u, header.FirstDifatSector);
        Assert.AreEqual(5u, header.DifatSectorCount);
        Assert.AreEqual(0xCAFEBABEu, header.TransactionSignature);
        Assert.AreEqual(42u, header.DifatEntries[0]);
        Assert.AreEqual(99u, header.DifatEntries[108]);
        Assert.AreEqual(CfbConstants.FreeSector, header.DifatEntries[50]);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_BadSignature_FailsWithPS0671AtOffsetZero()
    {
        byte[] bytes = Build(BuilderVersion.V3);
        bytes[0] ^= 0xFF;

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailure(bytes);

        Assert.AreEqual("PS0671", exception.Code.Value);
        Assert.AreEqual(0L, exception.Offset);
        sink.AssertCodes("PS0671");
        sink.AssertLocation("PS0671", new DiagnosticLocation(ByteOffset: 0, RecordPath: "Header.Signature"));
    }

    [TestMethod]
    public void Read_SourceShorterThanTheHeader_FailsWithPS0671()
    {
        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailure(Build(BuilderVersion.V3)[..511]);

        Assert.AreEqual("PS0671", exception.Code.Value);
        sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Read_EmptySource_FailsWithPS0671()
    {
        (CorruptDocumentException exception, _) = ReadFailure([]);

        Assert.AreEqual("PS0671", exception.Code.Value);
    }

    [TestMethod]
    public void Read_Version4WithSectorShift9_FailsAtTheSectorShift()
    {
        byte[] bytes = Build(BuilderVersion.V4, builder => builder.SectorShift = 9);

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailure(bytes);

        Assert.AreEqual("PS0671", exception.Code.Value);
        Assert.AreEqual((long)CfbConstants.SectorShiftOffset, exception.Offset);
        sink.AssertLocation("PS0671", new DiagnosticLocation(ByteOffset: CfbConstants.SectorShiftOffset, RecordPath: "Header.SectorShift"));
    }

    [TestMethod]
    public void Read_Version3WithSectorShift12_FailsAtTheSectorShift()
    {
        byte[] bytes = Build(BuilderVersion.V3, builder => builder.SectorShift = 12);

        (CorruptDocumentException exception, _) = ReadFailure(bytes);

        Assert.AreEqual((long)CfbConstants.SectorShiftOffset, exception.Offset);
    }

    [TestMethod]
    [DataRow(2, CfbConstants.MajorVersionOffset)]
    [DataRow(5, CfbConstants.MajorVersionOffset)]
    [DataRow(0, CfbConstants.MajorVersionOffset)]
    public void Read_UnsupportedMajorVersion_Fails(int majorVersion, int expectedOffset)
    {
        byte[] bytes = Build(BuilderVersion.V3, builder => builder.MajorVersion = (ushort)majorVersion);

        (CorruptDocumentException exception, _) = ReadFailure(bytes);

        Assert.AreEqual((long)expectedOffset, exception.Offset);
    }

    [TestMethod]
    [DataRow(0xFEFF)]
    [DataRow(0)]
    public void Read_ByteOrderOtherThanFFFE_Fails(int byteOrder)
    {
        byte[] bytes = Build(BuilderVersion.V3, builder => builder.ByteOrder = (ushort)byteOrder);

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailure(bytes);

        Assert.AreEqual((long)CfbConstants.ByteOrderOffset, exception.Offset);
        sink.AssertCodes("PS0671");
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(7)]
    public void Read_MiniSectorShiftOtherThan6_Fails(int shift)
    {
        byte[] bytes = Build(BuilderVersion.V3, builder => builder.MiniSectorShift = (ushort)shift);

        (CorruptDocumentException exception, _) = ReadFailure(bytes);

        Assert.AreEqual((long)CfbConstants.MiniSectorShiftOffset, exception.Offset);
    }

    [TestMethod]
    public void Read_NonStandardMiniStreamCutoff_IsReportedWithPS0670AndKept()
    {
        byte[] bytes = Build(BuilderVersion.V3, builder => builder.MiniStreamCutoff = 0x2000);

        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(bytes);

        Assert.AreEqual(0x2000u, header.MiniStreamCutoff);
        sink.AssertCodes("PS0670");
        sink.AssertSeverity("PS0670", DiagnosticSeverity.Info);
        sink.AssertLocation("PS0670", new DiagnosticLocation(ByteOffset: CfbConstants.MiniStreamCutoffOffset, RecordPath: "Header.MiniStreamCutoff"));
    }

    [TestMethod]
    public void Read_NonStandardMinorVersion_IsReportedWithPS0670()
    {
        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V3, builder => builder.MinorVersion = 0x0021));

        Assert.AreEqual((ushort)0x0021, header.MinorVersion);
        sink.AssertCodes("PS0670");
        sink.AssertLocation("PS0670", new DiagnosticLocation(ByteOffset: CfbConstants.MinorVersionOffset, RecordPath: "Header.MinorVersion"));
    }

    [TestMethod]
    public void Read_NonZeroClsid_IsReportedWithPS0670AndKept()
    {
        byte[] clsid = [1, 0, 0, 0, 2, 0, 3, 0, 4, 5, 6, 7, 8, 9, 10, 11];

        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V3, builder => builder.HeaderClsid = clsid));

        Assert.AreEqual(new Guid(clsid), header.Clsid);
        sink.AssertCodes("PS0670");
        sink.AssertLocation("PS0670", new DiagnosticLocation(ByteOffset: CfbConstants.ClsidOffset, RecordPath: "Header.Clsid"));
    }

    [TestMethod]
    public void Read_NonZeroReservedBytes_AreReportedWithPS0670AndKept()
    {
        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V3, builder => builder.HeaderReserved = [0, 0, 0, 0, 0, 0x80]));

        Assert.AreEqual(0x800000000000UL, header.Reserved);
        sink.AssertCodes("PS0670");
        sink.AssertLocation("PS0670", new DiagnosticLocation(ByteOffset: CfbConstants.ReservedOffset, RecordPath: "Header.Reserved"));
    }

    [TestMethod]
    public void Read_DirectorySectorCountInVersion3_IsReportedWithPS0670()
    {
        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V3, builder => builder.DirectorySectorCount = 1));

        Assert.AreEqual(1u, header.DirectorySectorCount);
        sink.AssertCodes("PS0670");
        sink.AssertLocation("PS0670", new DiagnosticLocation(ByteOffset: CfbConstants.DirectorySectorCountOffset, RecordPath: "Header.DirectorySectorCount"));
    }

    [TestMethod]
    public void Read_DirectorySectorCountInVersion4_IsNotADeviation()
    {
        (CfbHeader header, RecordingDiagnosticsSink sink) = Read(Build(BuilderVersion.V4, builder => builder.DirectorySectorCount = 1));

        Assert.AreEqual(1u, header.DirectorySectorCount);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_SeveralDeviations_AreEachReportedOnce()
    {
        byte[] bytes = Build(
            BuilderVersion.V3,
            builder =>
            {
                builder.MinorVersion = 0;
                builder.MiniStreamCutoff = 0;
                builder.DirectorySectorCount = 9;
            });

        (_, RecordingDiagnosticsSink sink) = Read(bytes);

        sink.AssertCodes("PS0670", "PS0670", "PS0670");
        string?[] paths = [.. sink.With("PS0670").Select(static diagnostic => diagnostic.Location?.RecordPath)];
        CollectionAssert.AreEquivalent(s_threeDeviations, paths);
    }

    [TestMethod]
    public void Read_BytesBeyondTheHeader_AreIgnored()
    {
        byte[] bytes = Build(BuilderVersion.V3);

        (CfbHeader whole, _) = Read(bytes);
        (CfbHeader prefix, _) = Read(bytes[..CfbConstants.HeaderSize]);

        Assert.AreEqual(whole.FirstDirectorySector, prefix.FirstDirectorySector);
        Assert.AreEqual(whole.FatSectorCount, prefix.FatSectorCount);
    }

    [TestMethod]
    public void Read_NullReporter_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CfbHeader.Read(new byte[512], null!));
    }
}
