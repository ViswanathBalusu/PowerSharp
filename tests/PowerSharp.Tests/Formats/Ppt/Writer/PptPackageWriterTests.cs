// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="PptPackageWriter"/> (T22.18.03, FR-PPT-005, FR-PPT-310, FR-PPT-338, FR-PPT-339): the stream list and the root class
/// identifier of the compound file (checked in the raw bytes of the directory as well as through the reader), the identical bytes of two
/// saves and of the three formats, and the survival of preserved root streams and storages with their class identifiers, state bits, times
/// and subtrees. The class identifiers, the file signature and the directory offsets are literals taken from [MS-PPT] 2.1 and [MS-CFB]
/// 2.2 and 2.6.1, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-005")]
[Requirement("FR-PPT-310")]
[Requirement("FR-PPT-338")]
[Requirement("FR-PPT-339")]
public sealed class PptPackageWriterTests
{
    private static readonly Guid s_presentationClassId = new("64818D10-4F9B-11CF-86EA-00AA00B929E8");
    private static readonly Guid s_customClassId = new("00112233-4455-6677-8899-AABBCCDDEEFF");
    private static readonly Guid s_signatureClassId = new("0D0E0F10-1112-1314-1516-1718191A1B1C");
    private static readonly Guid s_nestedClassId = new("A1A2A3A4-B1B2-C1C2-D1D2-D3D4D5D6D7D8");

    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    private static readonly DateTime s_created = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime s_modified = new(2021, 6, 7, 8, 9, 10, DateTimeKind.Utc);

    // The names of the root streams in the order of the root storage ([MS-CFB] 2.6.4: shorter names first, then by uppercase code unit):
    // "Pictures" (8), "Current User" (12), U+0005 "SummaryInformation" (19, U+0005 sorts before 'P'), "PowerPoint Document" (19) and
    // U+0005 "DocumentSummaryInformation" (27).
    private static readonly string[] s_expectedAllOrder =
    [
        "Pictures",
        "Current User",
        "\u0005SummaryInformation",
        "PowerPoint Document",
        "\u0005DocumentSummaryInformation",
    ];

    private static readonly string[] s_minimalNames = ["Current User", "PowerPoint Document"];
    private static readonly string[] s_preservedNames = ["Kept", "Pictures"];
    private static readonly string[] s_droppedCodes = ["PS0102"];

    private static byte[] Pattern(int length, int seed)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)((i * 31) + seed);
        }

        return bytes;
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Reporter = new DiagnosticsReporter(Sink);
            Scope = new OperationScope(ResourceLimits.Server, Reporter);
            Store = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public OperationScope Scope { get; }

        public BlobStore Store { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public IBlobSource Blob(byte[] bytes)
        {
            return Store.Get(Store.Add(bytes));
        }

        public void Dispose()
        {
            Store.Dispose();
            Scope.Dispose();
        }
    }

    private static PptPackageParts FullParts(Run run, IReadOnlyList<PptPreservedPart>? preserved = null)
    {
        return new PptPackageParts(
            run.Blob(Pattern(20000, 1)),
            Pattern(32, 2),
            run.Blob(Pattern(5000, 3)),
            Pattern(300, 4),
            Pattern(700, 5),
            preserved);
    }

    private static byte[] Write(Run run, PptPackageParts parts, DocumentFormat format = DocumentFormat.Ppt, Guid? rootClassId = null)
    {
        using var output = new MemoryStream();
        PptPackageWriter.Write(parts, format, rootClassId ?? PptPackageWriter.DefaultRootClassId, output, run.Scope);
        return output.ToArray();
    }

    private static CompoundFile Open(Run run, byte[] file)
    {
        return CompoundFile.Open(new MemoryStream(file, writable: false), run.Scope);
    }

    private static byte[] Read(CfbStreamEntry stream)
    {
        using Stream input = stream.OpenRead();
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        return copy.ToArray();
    }

    // ---- The stream list and the root class identifier (FR-PPT-310, FR-PPT-005) ----

    [TestMethod]
    public void Write_ProducesTheFiveStreamsOfAPresentationInDirectoryOrder()
    {
        using var run = new Run();
        byte[] file = Write(run, FullParts(run));

        using CompoundFile opened = Open(run, file);
        Assert.AreEqual(s_expectedAllOrder.Length, opened.Root.Entries.Count);
        CollectionAssert.AreEqual(s_expectedAllOrder, opened.Root.Entries.Select(static e => e.Name).ToArray());
        Assert.IsTrue(opened.Root.Entries.All(static e => e is CfbStreamEntry));
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Write_KeepsTheContentOfEveryStream()
    {
        using var run = new Run();
        byte[] file = Write(run, FullParts(run));

        using CompoundFile opened = Open(run, file);
        CollectionAssert.AreEqual(Pattern(20000, 1), Read(opened.Root.GetStream("PowerPoint Document")!));
        CollectionAssert.AreEqual(Pattern(32, 2), Read(opened.Root.GetStream("Current User")!));
        CollectionAssert.AreEqual(Pattern(5000, 3), Read(opened.Root.GetStream("Pictures")!));
        CollectionAssert.AreEqual(Pattern(300, 4), Read(opened.Root.GetStream("\u0005SummaryInformation")!));
        CollectionAssert.AreEqual(Pattern(700, 5), Read(opened.Root.GetStream("\u0005DocumentSummaryInformation")!));
    }

    [TestMethod]
    public void Write_LeavesOutThePicturesAndPropertySetsThatAreAbsent()
    {
        using var run = new Run();
        var parts = new PptPackageParts(run.Blob(Pattern(100, 1)), Pattern(20, 2));
        byte[] file = Write(run, parts);

        using CompoundFile opened = Open(run, file);
        CollectionAssert.AreEqual(
            s_minimalNames,
            opened.Root.Entries.Select(static e => e.Name).ToArray());
        Assert.IsNull(opened.Root.GetStream("Pictures"));
        Assert.IsNull(opened.Root.GetStream("\u0005SummaryInformation"));
        Assert.IsNull(opened.Root.GetStream("\u0005DocumentSummaryInformation"));
    }

    [TestMethod]
    public void Write_SetsTheDefaultRootClassIdInTheDirectory()
    {
        using var run = new Run();
        byte[] file = Write(run, FullParts(run));

        // [MS-CFB] 2.2: the file starts with the signature; 0x30 holds the first directory sector, which is at (sector + 1) * 512 in a
        // version 3 file; [MS-CFB] 2.6.1: the CLSID of the entry is at 80 of the 128-byte entry, and the root entry is the first.
        CollectionAssert.AreEqual(s_cfbSignature, file[..8]);
        uint firstDirectorySector = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(0x30));
        int directoryOffset = (int)((firstDirectorySector + 1) * 512);
        Assert.AreEqual(s_presentationClassId, new Guid(file.AsSpan(directoryOffset + 80, 16)));
        Assert.AreEqual("Root Entry", System.Text.Encoding.Unicode.GetString(file, directoryOffset, 20));

        using CompoundFile opened = Open(run, file);
        Assert.AreEqual(s_presentationClassId, opened.Root.ClassId);
    }

    [TestMethod]
    public void Write_UsesTheRootClassIdThatTheCallerGives()
    {
        using var run = new Run();
        byte[] custom = Write(run, FullParts(run), rootClassId: s_customClassId);
        byte[] none = Write(run, FullParts(run), rootClassId: Guid.Empty);

        using (CompoundFile opened = Open(run, custom))
        {
            Assert.AreEqual(s_customClassId, opened.Root.ClassId);
        }

        using (CompoundFile opened = Open(run, none))
        {
            Assert.AreEqual(Guid.Empty, opened.Root.ClassId);
        }
    }

    // ---- Determinism and the three formats (FR-PPT-314, FR-PPT-338) ----

    [TestMethod]
    public void Write_TwoSavesAreByteIdentical()
    {
        using var run = new Run();
        byte[] first = Write(run, FullParts(run));
        byte[] second = Write(run, FullParts(run));

        Assert.IsTrue(first.Length > 20000);
        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Write_PptPpsAndPotDifferOnlyInIdentity()
    {
        using var run = new Run();
        byte[] ppt = Write(run, FullParts(run), DocumentFormat.Ppt);
        byte[] pps = Write(run, FullParts(run), DocumentFormat.Pps);
        byte[] pot = Write(run, FullParts(run), DocumentFormat.Pot);

        CollectionAssert.AreEqual(ppt, pps);
        CollectionAssert.AreEqual(ppt, pot);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Ppt95)]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Unknown)]
    public void Write_RejectsAFormatOutsideTheFamily(DocumentFormat format)
    {
        using var run = new Run();
        PptPackageParts parts = FullParts(run);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => PptPackageWriter.Write(parts, format, PptPackageWriter.DefaultRootClassId, output, run.Scope));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_FailsForNullArguments()
    {
        using var run = new Run();
        PptPackageParts parts = FullParts(run);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(
            () => PptPackageWriter.Write(null!, DocumentFormat.Ppt, Guid.Empty, output, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(
            () => PptPackageWriter.Write(parts, DocumentFormat.Ppt, Guid.Empty, null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(
            () => PptPackageWriter.Write(parts, DocumentFormat.Ppt, Guid.Empty, output, null!));
    }

    // ---- The pipeline of the writer: record writer, persist writer, package ----

    [TestMethod]
    public void Write_PackagesTheOutputOfThePersistWriterSoThatTheCurrentUserPointsAtTheUserEdit()
    {
        using var run = new Run();
        using var document = new MemoryStream();
        var records = new RecordWriter(document, run.Reporter);
        var persist = new PersistWriter(records, run.Reporter);
        _ = persist.BeginObject(PersistWriter.DocumentPersistId);
        records.WriteAtom(0x03E8, Pattern(40, 7));
        PersistWriteResult result = persist.Complete(0, 1);
        byte[] currentUser = PersistWriter.BuildCurrentUser("Ada", result.UserEditOffset);

        byte[] file = Write(run, new PptPackageParts(run.Blob(document.ToArray()), currentUser));

        using CompoundFile opened = Open(run, file);
        byte[] documentBytes = Read(opened.Root.GetStream("PowerPoint Document")!);
        byte[] userBytes = Read(opened.Root.GetStream("Current User")!);

        // [MS-PPT] 2.3.2: offsetToCurrentEdit is at 16 of the CurrentUserAtom record; [MS-PPT] 2.4.15: the UserEditAtom has recType 0x0FF5.
        CollectionAssert.AreEqual(currentUser, userBytes);
        uint editOffset = BinaryPrimitives.ReadUInt32LittleEndian(userBytes.AsSpan(16));
        Assert.AreEqual(result.UserEditOffset, editOffset);
        Assert.AreEqual((ushort)0x0FF5, BinaryPrimitives.ReadUInt16LittleEndian(documentBytes.AsSpan((int)editOffset + 2)));
        CollectionAssert.AreEqual(document.ToArray(), documentBytes);
    }

    // ---- Preserved root parts (FR-PPT-004, FR-PPT-339) ----

    private static byte[] BuildSourceWithPreservedParts(Run run)
    {
        using var source = CompoundFile.Create();
        source.Root.AddStream("PowerPoint Document").SetContent(Pattern(10, 9));
        CfbStreamEntry signatures = source.Root.AddStream("_signatures");
        signatures.SetContent(Pattern(6000, 11));
        signatures.ClassId = s_signatureClassId;
        signatures.StateBits = 0x1234;

        CfbStorage xml = source.Root.AddStorage("_xmlsignatures");
        xml.ClassId = s_nestedClassId;
        xml.StateBits = 0x56;
        xml.CreationTimeUtc = s_created;
        xml.ModifiedTimeUtc = s_modified;
        xml.AddStream("sig1").SetContent(Pattern(100, 12));
        CfbStorage inner = xml.AddStorage("inner");
        inner.ClassId = s_customClassId;
        CfbStreamEntry deep = inner.AddStream("deep");
        deep.SetContent(Pattern(5000, 13));
        deep.StateBits = 7;

        source.Root.AddStream("\u0005Extra").SetContent(Pattern(3, 14));

        using var output = new MemoryStream();
        source.Save(output, new CfbWriteOptions(), run.Scope);
        return output.ToArray();
    }

    [TestMethod]
    public void Write_ReEmitsPreservedStreamsAndStoragesWithTheirMetadataAndSubtrees()
    {
        using var run = new Run();
        byte[] sourceBytes = BuildSourceWithPreservedParts(run);
        using CompoundFile source = Open(run, sourceBytes);
        var set = PptStreamSet.Open(source, DocumentFormat.Ppt, run.Reporter);
        Assert.AreEqual(3, set.PreservedParts.Count);

        byte[] file = Write(run, FullParts(run, set.PreservedParts));

        using CompoundFile opened = Open(run, file);
        string[] expectedNames =
        [
            "\u0005Extra",
            "Pictures",
            "_signatures",
            "Current User",
            "_xmlsignatures",
            "\u0005SummaryInformation",
            "PowerPoint Document",
            "\u0005DocumentSummaryInformation",
        ];
        CollectionAssert.AreEqual(expectedNames, opened.Root.Entries.Select(static e => e.Name).ToArray());

        CfbStreamEntry signatures = opened.Root.GetStream("_signatures")!;
        CollectionAssert.AreEqual(Pattern(6000, 11), Read(signatures));
        Assert.AreEqual(s_signatureClassId, signatures.ClassId);
        Assert.AreEqual(0x1234u, signatures.StateBits);
        CollectionAssert.AreEqual(Pattern(3, 14), Read(opened.Root.GetStream("\u0005Extra")!));

        CfbStorage xml = opened.Root.GetStorage("_xmlsignatures")!;
        Assert.AreEqual(s_nestedClassId, xml.ClassId);
        Assert.AreEqual(0x56u, xml.StateBits);
        Assert.AreEqual(s_created, xml.CreationTimeUtc);
        Assert.AreEqual(s_modified, xml.ModifiedTimeUtc);
        CollectionAssert.AreEqual(Pattern(100, 12), Read(xml.GetStream("sig1")!));
        CfbStorage inner = xml.GetStorage("inner")!;
        Assert.AreEqual(s_customClassId, inner.ClassId);
        CfbStreamEntry deep = inner.GetStream("deep")!;
        CollectionAssert.AreEqual(Pattern(5000, 13), Read(deep));
        Assert.AreEqual(7u, deep.StateBits);

        // The mapped streams are the ones that were written, not anything of the source file.
        CollectionAssert.AreEqual(Pattern(20000, 1), Read(opened.Root.GetStream("PowerPoint Document")!));
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Write_WithPreservedPartsTwoSavesAreByteIdentical()
    {
        using var run = new Run();
        byte[] sourceBytes = BuildSourceWithPreservedParts(run);
        using CompoundFile source = Open(run, sourceBytes);
        var set = PptStreamSet.Open(source, DocumentFormat.Ppt, run.Reporter);

        byte[] first = Write(run, FullParts(run, set.PreservedParts));
        byte[] second = Write(run, FullParts(run, set.PreservedParts), DocumentFormat.Pot);

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Write_DropsAPreservedPartThatTakesTheNameOfAWrittenStream()
    {
        using var run = new Run();

        // A storage named "Pictures" is not the mapped stream, so the reader preserves it; a presentation with pictures writes the stream.
        byte[] sourceBytes;
        using (var source = CompoundFile.Create())
        {
            source.Root.AddStream("PowerPoint Document").SetContent(Pattern(10, 9));
            source.Root.AddStorage("Pictures").AddStream("x").SetContent(Pattern(4, 1));
            source.Root.AddStream("Kept").SetContent(Pattern(4, 2));
            using var output = new MemoryStream();
            source.Save(output, new CfbWriteOptions(), run.Scope);
            sourceBytes = output.ToArray();
        }

        using CompoundFile read = Open(run, sourceBytes);
        var set = PptStreamSet.Open(read, DocumentFormat.Ppt, run.Reporter);
        CollectionAssert.AreEqual(s_preservedNames, set.PreservedParts.Select(static p => p.Name).ToArray());

        byte[] file = Write(run, FullParts(run, set.PreservedParts));

        using CompoundFile opened = Open(run, file);
        Assert.IsNotNull(opened.Root.GetStream("Pictures"));
        Assert.IsNull(opened.Root.GetStorage("Pictures"));
        CollectionAssert.AreEqual(Pattern(4, 2), Read(opened.Root.GetStream("Kept")!));
        CollectionAssert.AreEqual(s_droppedCodes, run.Codes);
        StringAssert.EndsWith(run.Sink.Diagnostics[0].Message, ": Storage Pictures.");
    }

    [TestMethod]
    public void Write_FailsBeforeWritingWhenAStreamIsOverTheLimit()
    {
        using var run = new Run();
        ResourceLimits limits = ResourceLimits.Server with { MaxCfbStreamBytes = 1000 };
        using var scope = new OperationScope(limits, run.Reporter);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => PptPackageWriter.Write(FullParts(run), DocumentFormat.Ppt, PptPackageWriter.DefaultRootClassId, output, scope));
        Assert.AreEqual(0, output.Length);
    }
}
