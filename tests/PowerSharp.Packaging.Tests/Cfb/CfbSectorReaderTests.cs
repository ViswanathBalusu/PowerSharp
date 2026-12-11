// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderVersion = PowerSharp.Testing.Builders.CfbVersion;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>Sector offsets, zero-padded reads and truncated files (T06.04.01, FR-PKG-330, FR-PKG-339).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-330")]
[Requirement("FR-PKG-339")]
public sealed class CfbSectorReaderTests
{
    private static byte[] Build(BuilderVersion version, int streamLength = 6000)
    {
        var builder = new CfbBuilder(version);
        byte[] data = new byte[streamLength];
        for (int index = 0; index < data.Length; index++)
        {
            data[index] = (byte)(index * 7);
        }

        builder.Root.AddStream("Data", data);
        return builder.Build();
    }

    private static (CfbSectorReader Reader, RecordingDiagnosticsSink Sink) Open(byte[] bytes)
    {
        var sink = new RecordingDiagnosticsSink();
        var reader = CfbSectorReader.Open(new MemoryStream(bytes), new DiagnosticsReporter(sink));
        return (reader, sink);
    }

    [TestMethod]
    public void Open_Version3_CountsTheSectorsAfterTheHeader()
    {
        byte[] bytes = Build(BuilderVersion.V3);

        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(bytes);

        Assert.AreEqual(512, reader.SectorSize);
        Assert.AreEqual(bytes.Length, reader.SourceLength);
        Assert.AreEqual((bytes.Length - 512) / 512L, reader.SectorCount);
        Assert.IsFalse(reader.IsTruncated);
        Assert.AreEqual((ushort)3, reader.Header.MajorVersion);
        sink.AssertNone();
    }

    [TestMethod]
    public void Open_Version4_CountsTheSectorsAfterTheHeaderSector()
    {
        byte[] bytes = Build(BuilderVersion.V4);

        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(bytes);

        Assert.AreEqual(4096, reader.SectorSize);
        Assert.AreEqual((bytes.Length - 4096) / 4096L, reader.SectorCount);
        Assert.IsFalse(reader.IsTruncated);
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow(false, 0u, 512L)]
    [DataRow(false, 1u, 1024L)]
    [DataRow(false, 100u, 101L * 512)]
    [DataRow(true, 0u, 4096L)]
    [DataRow(true, 1u, 8192L)]
    [DataRow(true, 0xFFFFFFFAu, 0xFFFFFFFBL * 4096)]
    public void GetSectorOffset_AddsTheHeaderSector(bool version4, uint sector, long expected)
    {
        (CfbSectorReader reader, _) = Open(Build(version4 ? BuilderVersion.V4 : BuilderVersion.V3));

        Assert.AreEqual(expected, reader.GetSectorOffset(sector));
    }

    [TestMethod]
    [DataRow(0xFFFFFFFBu)]
    [DataRow(CfbConstants.DifatSector)]
    [DataRow(CfbConstants.FatSector)]
    [DataRow(CfbConstants.EndOfChain)]
    [DataRow(CfbConstants.FreeSector)]
    public void GetSectorOffset_SpecialSectorNumber_Throws(uint sector)
    {
        (CfbSectorReader reader, _) = Open(Build(BuilderVersion.V3));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.GetSectorOffset(sector));
    }

    [TestMethod]
    public void IsRegularSector_SeparatesSpecialNumbers()
    {
        Assert.IsTrue(CfbSectorReader.IsRegularSector(0));
        Assert.IsTrue(CfbSectorReader.IsRegularSector(CfbConstants.MaxRegularSector));
        Assert.IsFalse(CfbSectorReader.IsRegularSector(CfbConstants.ReservedSector));
        Assert.IsFalse(CfbSectorReader.IsRegularSector(CfbConstants.DifatSector));
        Assert.IsFalse(CfbSectorReader.IsRegularSector(CfbConstants.FatSector));
        Assert.IsFalse(CfbSectorReader.IsRegularSector(CfbConstants.EndOfChain));
        Assert.IsFalse(CfbSectorReader.IsRegularSector(CfbConstants.FreeSector));
    }

    [TestMethod]
    public void Contains_IsBoundedByTheSectorCount()
    {
        (CfbSectorReader reader, _) = Open(Build(BuilderVersion.V3));
        uint last = (uint)(reader.SectorCount - 1);

        Assert.IsTrue(reader.Contains(0));
        Assert.IsTrue(reader.Contains(last));
        Assert.IsFalse(reader.Contains(last + 1));
        Assert.IsFalse(reader.Contains(CfbConstants.EndOfChain));
        Assert.IsFalse(reader.Contains(CfbConstants.FreeSector));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReadSector_ReturnsTheBytesAtTheSectorOffset(bool version4)
    {
        byte[] bytes = Build(version4 ? BuilderVersion.V4 : BuilderVersion.V3, 20000);
        (CfbSectorReader reader, _) = Open(bytes);
        byte[] sector = new byte[reader.SectorSize];

        for (uint number = 0; number < reader.SectorCount; number++)
        {
            reader.ReadSector(number, sector);

            CollectionAssert.AreEqual(bytes[(int)reader.GetSectorOffset(number)..][..reader.SectorSize], sector, $"sector {number}");
        }
    }

    [TestMethod]
    public void Read_Range_ReturnsPartOfTheSector()
    {
        byte[] bytes = Build(BuilderVersion.V3);
        (CfbSectorReader reader, _) = Open(bytes);
        byte[] part = new byte[64];

        reader.Read(2, 128, part);

        CollectionAssert.AreEqual(bytes[(int)(reader.GetSectorOffset(2) + 128)..][..64], part);
    }

    [TestMethod]
    public void Read_IgnoresThePositionOfTheSource()
    {
        byte[] bytes = Build(BuilderVersion.V3);
        using var stream = new MemoryStream(bytes);
        var reader = CfbSectorReader.Open(stream, new DiagnosticsReporter(DiagnosticsSinks.Null));
        stream.Position = stream.Length - 3;
        byte[] sector = new byte[512];

        reader.ReadSector(1, sector);

        CollectionAssert.AreEqual(bytes[1024..1536], sector);
    }

    [TestMethod]
    public void Read_SectorOutsideTheFile_Throws()
    {
        (CfbSectorReader reader, _) = Open(Build(BuilderVersion.V3));
        byte[] sector = new byte[512];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.ReadSector((uint)reader.SectorCount, sector));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.ReadSector(CfbConstants.EndOfChain, sector));
    }

    [TestMethod]
    public void Read_RangeOutsideTheSector_Throws()
    {
        (CfbSectorReader reader, _) = Open(Build(BuilderVersion.V3));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.Read(0, 500, new byte[13]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.Read(0, -1, new byte[1]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => reader.ReadSector(0, new byte[511]));
    }

    [TestMethod]
    public void Open_FileEndingInsideASector_ReadsZeroPaddedAndReportsPS0675()
    {
        byte[] full = Build(BuilderVersion.V3);
        byte[] bytes = full[..^100];

        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(bytes);

        Assert.IsTrue(reader.IsTruncated);
        Assert.AreEqual(full.Length / 512L - 1, reader.SectorCount, "the partial last sector counts");
        sink.AssertCodes("PS0675");
        sink.AssertSeverity("PS0675", DiagnosticSeverity.Info);
        sink.AssertLocation("PS0675", new DiagnosticLocation(ByteOffset: bytes.Length));

        uint last = (uint)(reader.SectorCount - 1);
        byte[] sector = new byte[512];
        reader.ReadSector(last, sector);

        int present = 512 - 100;
        CollectionAssert.AreEqual(full[(int)reader.GetSectorOffset(last)..][..present], sector[..present]);
        CollectionAssert.AreEqual(new byte[100], sector[present..]);
    }

    [TestMethod]
    public void Open_FileEndingOneByteIntoASector_ReadsThatByteAndZeros()
    {
        byte[] full = Build(BuilderVersion.V3);
        byte[] bytes = [.. full.AsSpan(0, full.Length - 511)];

        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(bytes);

        sink.AssertCodes("PS0675");
        byte[] sector = new byte[512];
        reader.ReadSector((uint)(reader.SectorCount - 1), sector);
        Assert.AreEqual(full[^512], sector[0]);
        CollectionAssert.AreEqual(new byte[511], sector[1..]);
    }

    [TestMethod]
    public void Open_Version4FileEndingInsideASector_ReportsPS0675Once()
    {
        byte[] full = Build(BuilderVersion.V4);
        byte[] bytes = full[..^1];

        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(bytes);

        Assert.IsTrue(reader.IsTruncated);
        Assert.AreEqual(full.Length / 4096L - 1, reader.SectorCount);
        sink.AssertCodes("PS0675");
        byte[] sector = new byte[4096];
        reader.ReadSector((uint)(reader.SectorCount - 1), sector);
        Assert.AreEqual((byte)0, sector[^1]);
    }

    [TestMethod]
    public void Open_Version4FileEndingInsideTheHeaderSector_HasNoSectors()
    {
        byte[] bytes = Build(BuilderVersion.V4)[..1000];

        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(bytes);

        Assert.AreEqual(0L, reader.SectorCount);
        Assert.IsFalse(reader.Contains(0));
        sink.AssertCodes("PS0675");
    }

    [TestMethod]
    public void Open_FileWithOnlyTheVersion3Header_HasNoSectorsAndNoDiagnostics()
    {
        (CfbSectorReader reader, RecordingDiagnosticsSink sink) = Open(Build(BuilderVersion.V3)[..512]);

        Assert.AreEqual(0L, reader.SectorCount);
        Assert.IsFalse(reader.IsTruncated);
        sink.AssertNone();
    }

    [TestMethod]
    public void Open_Version4PaddingAfterTheHeaderIsNotZero_ReportsPS0670()
    {
        byte[] bytes = Build(BuilderVersion.V4);
        bytes[2000] = 1;

        (_, RecordingDiagnosticsSink sink) = Open(bytes);

        sink.AssertCodes("PS0670");
        sink.AssertLocation("PS0670", new DiagnosticLocation(ByteOffset: 2000 / 512 * 512, RecordPath: "Header.Padding"));
    }

    [TestMethod]
    public void Open_BadSignature_Fails()
    {
        byte[] bytes = Build(BuilderVersion.V3);
        bytes[3] = 0;
        var sink = new RecordingDiagnosticsSink();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => CfbSectorReader.Open(new MemoryStream(bytes), new DiagnosticsReporter(sink)));

        Assert.AreEqual("PS0671", exception.Code.Value);
        sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Open_SourceShorterThanTheHeader_Fails()
    {
        var sink = new RecordingDiagnosticsSink();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => CfbSectorReader.Open(new MemoryStream(new byte[100]), new DiagnosticsReporter(sink)));

        Assert.AreEqual("PS0671", exception.Code.Value);
    }

    [TestMethod]
    public void Open_NonSeekableSource_Throws()
    {
        using var source = new NonSeekableStream(Build(BuilderVersion.V3));

        Assert.ThrowsExactly<ArgumentException>(() => CfbSectorReader.Open(source, new DiagnosticsReporter(DiagnosticsSinks.Null)));
    }

    [TestMethod]
    public void Open_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CfbSectorReader.Open(null!, new DiagnosticsReporter(DiagnosticsSinks.Null)));
        Assert.ThrowsExactly<ArgumentNullException>(() => CfbSectorReader.Open(new MemoryStream(), null!));
    }

    [TestMethod]
    public void Open_LeavesTheSourceOpen()
    {
        using var stream = new MemoryStream(Build(BuilderVersion.V3));

        _ = CfbSectorReader.Open(stream, new DiagnosticsReporter(DiagnosticsSinks.Null));

        Assert.IsTrue(stream.CanRead);
    }

    [TestMethod]
    public void Open_ReadsNothingBeyondTheHeaderUntilASectorIsRequested()
    {
        byte[] bytes = Build(BuilderVersion.V3, 20000);
        using var counting = new CountingReadStream(bytes);

        var reader = CfbSectorReader.Open(counting, new DiagnosticsReporter(DiagnosticsSinks.Null));

        Assert.AreEqual(512L, counting.BytesRead);

        reader.ReadSector(3, new byte[512]);

        Assert.AreEqual(1024L, counting.BytesRead);
    }

    private sealed class NonSeekableStream : MemoryStream
    {
        public NonSeekableStream(byte[] buffer)
            : base(buffer)
        {
        }

        public override bool CanSeek => false;
    }

    private sealed class CountingReadStream : MemoryStream
    {
        public CountingReadStream(byte[] buffer)
            : base(buffer)
        {
        }

        public long BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }
    }
}
