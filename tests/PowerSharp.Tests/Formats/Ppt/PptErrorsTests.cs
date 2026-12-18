// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of <see cref="PptErrors"/> and of the places that raise through it (T22.24.02, FR-PPT-383, FR-PPT-385, FR-PPT-437): the
/// exception names the format, the stream, the offset, the record path and the code. The offsets are the positions at which
/// <see cref="SyntheticPpt"/> wrote the records, and the damaged compound file is patched byte by byte at the places that [MS-CFB] 2.3 gives.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-383")]
[Requirement("FR-PPT-437")]
public sealed class PptErrorsTests
{
    private const int SectorSize = 512;

    // ---- the contract of the helper ----

    [TestMethod]
    public void ThrowCorrupt_CarriesFormatStreamOffsetRecordPathAndCode_AndReportsOneError()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptErrors.ThrowCorrupt(reporter, DiagnosticCode.Parse("PS2201", CultureInfo.InvariantCulture), DiagnosticCategory.SourceCorruption, "damaged", "PowerPoint Document", 1234, "UserEditAtom"));

        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
        Assert.AreEqual("PS2201", exception.Code.Value);
        Assert.AreEqual("PowerPoint Document", exception.PartName);
        Assert.AreEqual(1234, exception.Offset);
        Assert.AreEqual("UserEditAtom", exception.Location!.RecordPath);
        Assert.AreEqual("damaged", exception.Reason);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
        Assert.AreEqual("PS2201", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual("UserEditAtom", sink.Diagnostics[0].Location!.RecordPath);
    }

    [TestMethod]
    public void GetFormat_OfAnExceptionThatPptErrorsDidNotRaise_IsNull()
    {
        Assert.IsNull(PptErrors.GetFormat(new InvalidDataException("not ours")));
    }

    [TestMethod]
    public void ThrowCompoundFile_MapsForeignDamageToPS0671WithTheStreamName()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptErrors.ThrowCompoundFile(reporter, new InvalidDataException("sector chain"), "Current User"));

        Assert.AreEqual("PS0671", exception.Code.Value);
        Assert.AreEqual("Current User", exception.PartName);
        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
        Assert.IsInstanceOfType<InvalidDataException>(exception.InnerException);
    }

    // ---- unrecoverable structures ----

    [TestMethod]
    public void Open_MissingDocumentContainer_RaisesCorruptWithTheRecordPathOfTheLastStep()
    {
        SyntheticPpt.Document document = SyntheticPpt.PresentationWithoutDocumentContainer();
        byte[] file = SyntheticPpt.Cfb(document.Stream, SyntheticPpt.CurrentUser(document.EditOffset));
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptReader.Open(stream, "deck.ppt", new PptLoadOptions(), scope));

        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
        Assert.AreEqual("PS2201", exception.Code.Value);
        Assert.AreEqual("PowerPoint Document", exception.PartName);
        Assert.AreEqual(document.EditOffset, exception.Offset, "the offset the Current User stream names");
        Assert.AreEqual("UserEditAtom/DocumentContainer", exception.Location!.RecordPath);
        Assert.AreEqual(sink.Diagnostics[^1].Code.Value, exception.Code.Value, "the error is the last diagnostic the operation reported");
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[^1].Severity);
    }

    [TestMethod]
    public void Open_NoUserEditAtAll_RaisesCorruptWithoutAnOffset()
    {
        // A Current User stream that points nowhere, over a stream with a document container but no user edit: recovery finds nothing.
        var b = new SyntheticPpt.StreamBuilder();
        _ = b.Container(SyntheticPpt.DocumentType);
        byte[] file = SyntheticPpt.Cfb(b.ToArray(), SyntheticPpt.CurrentUser(4096));
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out _);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptReader.Open(stream, null, new PptLoadOptions(), scope));

        Assert.AreEqual("PS2201", exception.Code.Value);
        Assert.AreEqual(4096, exception.Offset);
        Assert.AreEqual("UserEditAtom", exception.Location!.RecordPath);
    }

    [TestMethod]
    public void Open_MissingDocumentStream_RaisesCorruptNamingTheStream()
    {
        byte[] file = SyntheticPpt.Cfb(document: null, SyntheticPpt.CurrentUser(0));
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out _);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptReader.Open(stream, null, new PptLoadOptions(), scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("PowerPoint Document", exception.PartName);
        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
    }

    // ---- compound-file errors ----

    [TestMethod]
    public void Open_SectorChainErrorInTheDocumentStream_IsWrappedWithFormatStreamAndCode()
    {
        // A stream of 8 sectors lives in the FAT; the second sector is made to point back at the first, so the chain loops.
        byte[] content = new byte[8 * SectorSize];
        for (int i = 0; i < content.Length; i += SectorSize)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(content.AsSpan(i), 0x5050_5450_0000_0000UL + (ulong)(i / SectorSize));
        }

        byte[] file = SyntheticPpt.Cfb(content, currentUser: null);
        PatchChainIntoALoop(file, firstSectorMarker: 0x5050_5450_0000_0000UL);
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptReader.Open(stream, null, new PptLoadOptions(), scope));

        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
        Assert.StartsWith("PS06", exception.Code.Value, "a packaging code of the compound-file layer");
        Assert.AreEqual("PowerPoint Document", exception.PartName);
        Assert.IsNotNull(exception.InnerException, "the compound-file failure stays as the cause");
        Assert.IsTrue(sink.Diagnostics.Any(d => d.Code == exception.Code), "the same code was reported to the operation");
    }

    [TestMethod]
    public void Open_NotACompoundFile_IsWrappedWithTheRootEntryAndFormat()
    {
        using var stream = new MemoryStream(new byte[2048]);
        using OperationScope scope = SyntheticPpt.Scope(out _);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => PptReader.Open(stream, null, new PptLoadOptions(), scope));

        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
        Assert.AreEqual("Root Entry", exception.PartName);
    }

    // Finds the sectors of the stream by the marker that opens each of them, then writes the sector number of the first into the FAT entry of the
    // second, so that the chain reads first, second, first, ...
    private static void PatchChainIntoALoop(byte[] file, ulong firstSectorMarker)
    {
        int shift = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(0x1E));
        Assert.AreEqual(9, shift, "the writer is expected to write version 3 files of 512-byte sectors");
        uint fatSector = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(0x4C));
        int fatOffset = (int)((fatSector + 1) * SectorSize);

        int first = -1;
        int second = -1;
        for (int sector = 0; (sector + 1) * SectorSize + SectorSize <= file.Length; sector++)
        {
            ulong marker = BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan((sector + 1) * SectorSize));
            if (marker == firstSectorMarker)
            {
                first = sector;
            }
            else if (marker == firstSectorMarker + 1)
            {
                second = sector;
            }
        }

        Assert.IsTrue(first >= 0 && second >= 0, "the markers of the stream are in the file");
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(fatOffset + (4 * second)), (uint)first);
    }
}
