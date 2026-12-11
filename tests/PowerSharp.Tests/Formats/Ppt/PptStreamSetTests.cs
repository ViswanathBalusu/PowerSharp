// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of <see cref="PptStreamSet"/> and <see cref="PptFormatDetection"/> (T22.01.04, FR-PPT-001, FR-PPT-003, FR-PPT-004, FR-PPT-006):
/// the format of each extension, the mapped streams, the absence of the optional streams without a diagnostic, and the survival of the
/// unmapped root entries with their class identifiers through a save and a second open. The compound files are built here through the
/// writer of the packaging assembly; the stream names, class identifiers and name order are literals taken from [MS-PPT] section 2.1 and
/// [MS-CFB] section 2.6.4, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-001")]
[Requirement("FR-PPT-003")]
[Requirement("FR-PPT-004")]
[Requirement("FR-PPT-006")]
public sealed class PptStreamSetTests
{
    // The class identifier of a PowerPoint 97-2003 presentation root storage (spec 22 section 3.3, FR-PPT-005).
    private static readonly Guid s_presentationClassId = new("64818D10-4F9B-11CF-86EA-00AA00B929E8");

    // The class identifier of the _xmlsignatures storage and of the MsoDataStore storage in the test files: arbitrary but distinct.
    private static readonly Guid s_signatureClassId = new("0D0E0F10-1112-1314-1516-1718191A1B1C");
    private static readonly Guid s_dataStoreClassId = new("A1A2A3A4-B1B2-C1C2-D1D2-D3D4D5D6D7D8");

    // In the order of the root storage: shorter names first ([MS-CFB] 2.6.4), so U+0005 "Extra" (6), "_signatures" (11), "MsoDataStore"
    // (12) and "_xmlsignatures" (14).
    private static readonly string[] s_expectedPreservedNames = ["\u0005Extra", "_signatures", "MsoDataStore", "_xmlsignatures"];

    private static readonly string[] s_expectedFailureCodes = ["PS0610"];

    private sealed class CountingStream : MemoryStream
    {
        public CountingStream(byte[] bytes)
            : base(bytes, writable: false)
        {
        }

        public int ReadCalls { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ReadCalls++;
            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            ReadCalls++;
            return base.Read(buffer);
        }
    }

    private sealed class Opened : IDisposable
    {
        public Opened(byte[] file, CountingStream? source = null)
        {
            Source = source ?? new CountingStream(file);
            Sink = new CollectingDiagnosticsSink();
            Reporter = new DiagnosticsReporter(Sink);
            Scope = new OperationScope(ResourceLimits.Server, Reporter);
            File = CompoundFile.Open(Source, Scope);
        }

        public CountingStream Source { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public OperationScope Scope { get; }

        public CompoundFile File { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            File.Dispose();
            Scope.Dispose();
            Source.Dispose();
        }
    }

    // ---- The format of the extension (FR-PPT-001) ----

    [TestMethod]
    [DataRow("deck.ppt", DocumentFormat.Ppt)]
    [DataRow("deck.pps", DocumentFormat.Pps)]
    [DataRow("deck.pot", DocumentFormat.Pot)]
    [DataRow("DECK.PPS", DocumentFormat.Pps)]
    [DataRow("Deck.Pot", DocumentFormat.Pot)]
    [DataRow(@"C:\slides\show.pps", DocumentFormat.Pps)]
    [DataRow("/home/me/template.pot", DocumentFormat.Pot)]
    [DataRow("archive.tar.pot", DocumentFormat.Pot)]
    public void FromPath_MapsTheExtensionToTheMemberOfTheFamily(string path, DocumentFormat expected)
    {
        Assert.AreEqual(expected, PptFormatDetection.FromPath(path));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("deck")]
    [DataRow("deck.bin")]
    [DataRow("deck.pptx")]
    [DataRow("deck.potx")]
    [DataRow("deck.odp")]
    [DataRow("deck.pot.bak")]
    [DataRow(@"C:\show.pps\deck")]
    public void FromPath_GivesPptForAStreamAndForAnyOtherExtension(string? path)
    {
        Assert.AreEqual(DocumentFormat.Ppt, PptFormatDetection.FromPath(path));
    }

    [TestMethod]
    public void IsPptFamily_AcceptsTheThreeFormatsOnly()
    {
        Assert.IsTrue(PptFormatDetection.IsPptFamily(DocumentFormat.Ppt));
        Assert.IsTrue(PptFormatDetection.IsPptFamily(DocumentFormat.Pps));
        Assert.IsTrue(PptFormatDetection.IsPptFamily(DocumentFormat.Pot));
        Assert.IsFalse(PptFormatDetection.IsPptFamily(DocumentFormat.Ppt95));
        Assert.IsFalse(PptFormatDetection.IsPptFamily(DocumentFormat.Pptx));
        Assert.IsFalse(PptFormatDetection.IsPptFamily(DocumentFormat.Unknown));
    }

    [TestMethod]
    public void GetExtension_NamesTheFileOfEachFormat()
    {
        Assert.AreEqual(".ppt", PptFormatDetection.GetExtension(DocumentFormat.Ppt));
        Assert.AreEqual(".pps", PptFormatDetection.GetExtension(DocumentFormat.Pps));
        Assert.AreEqual(".pot", PptFormatDetection.GetExtension(DocumentFormat.Pot));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PptFormatDetection.GetExtension(DocumentFormat.Odp));
    }

    [TestMethod]
    public void Open_ReportsTheFormatOfThePathAndPptForAStream()
    {
        using var opened = new Opened(BuildPresentation());

        Assert.AreEqual(DocumentFormat.Pps, PptStreamSet.Open(opened.File, "show.PPS", opened.Reporter).Format);
        Assert.AreEqual(DocumentFormat.Pot, PptStreamSet.Open(opened.File, "base.pot", opened.Reporter).Format);
        Assert.AreEqual(DocumentFormat.Ppt, PptStreamSet.Open(opened.File, "deck.ppt", opened.Reporter).Format);
        Assert.AreEqual(DocumentFormat.Ppt, PptStreamSet.Open(opened.File, null, opened.Reporter).Format);
        Assert.AreEqual(DocumentFormat.Pot, PptStreamSet.Open(opened.File, DocumentFormat.Pot, opened.Reporter).Format);
    }

    [TestMethod]
    public void Open_RejectsAFormatOutsideTheFamily()
    {
        using var opened = new Opened(BuildPresentation());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PptStreamSet.Open(opened.File, DocumentFormat.Ppt95, opened.Reporter));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PptStreamSet.Open(opened.File, DocumentFormat.Unknown, opened.Reporter));
    }

    // ---- The mapped streams (FR-PPT-001) ----

    [TestMethod]
    public void Open_MapsTheFiveStreamsAndTheRootClassId()
    {
        using var opened = new Opened(BuildPresentation());

        var set = PptStreamSet.Open(opened.File, "deck.ppt", opened.Reporter);

        Assert.AreEqual(s_presentationClassId, set.RootClassId);
        Assert.AreEqual("PowerPoint Document", set.PowerPointDocument.Name);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, ReadAll(set.PowerPointDocument));
        Assert.IsNotNull(set.CurrentUser);
        Assert.AreEqual("Current User", set.CurrentUser.Name);
        CollectionAssert.AreEqual(new byte[] { 5, 6 }, ReadAll(set.CurrentUser));
        Assert.IsNotNull(set.Pictures);
        Assert.AreEqual("Pictures", set.Pictures.Name);
        CollectionAssert.AreEqual(new byte[] { 7, 8, 9 }, ReadAll(set.Pictures));
        Assert.IsNotNull(set.SummaryInformation);
        Assert.AreEqual("\u0005SummaryInformation", set.SummaryInformation.Name);
        Assert.IsNotNull(set.DocumentSummaryInformation);
        Assert.AreEqual("\u0005DocumentSummaryInformation", set.DocumentSummaryInformation.Name);
        Assert.AreEqual(0, set.PreservedParts.Count);
        Assert.IsNull(set.MsoDataStore);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    public void OpenPictures_ReadsThePicturesStream()
    {
        using var opened = new Opened(BuildPresentation());
        var set = PptStreamSet.Open(opened.File, null, opened.Reporter);

        using Stream pictures = set.OpenPictures();
        using var copy = new MemoryStream();
        pictures.CopyTo(copy);

        CollectionAssert.AreEqual(new byte[] { 7, 8, 9 }, copy.ToArray());
    }

    [TestMethod]
    public void Open_FindsTheStreamsWithoutRegardToCase()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("POWERPOINT DOCUMENT").SetContent(new byte[] { 1 });
        file.Root.AddStream("current user").SetContent(new byte[] { 2 });
        file.Root.AddStream("PICTURES").SetContent(new byte[] { 3 });
        using var opened = new Opened(Save(file));

        var set = PptStreamSet.Open(opened.File, null, opened.Reporter);

        CollectionAssert.AreEqual(new byte[] { 1 }, ReadAll(set.PowerPointDocument));
        Assert.IsNotNull(set.CurrentUser);
        Assert.IsNotNull(set.Pictures);
        Assert.AreEqual(0, set.PreservedParts.Count);
    }

    // ---- Absent optional streams (FR-PPT-003) ----

    [TestMethod]
    public void Open_ToleratesAbsentPicturesAndPropertySetsWithoutADiagnostic()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1, 2 });
        file.Root.AddStream("Current User").SetContent(new byte[] { 3 });
        using var opened = new Opened(Save(file));

        var set = PptStreamSet.Open(opened.File, "deck.ppt", opened.Reporter);

        Assert.IsNull(set.Pictures);
        Assert.IsNull(set.SummaryInformation);
        Assert.IsNull(set.DocumentSummaryInformation);
        Assert.AreEqual(0, set.PreservedParts.Count);
        Assert.AreEqual(0, opened.Sink.Diagnostics.Count, "An absent optional stream is not reported.");
    }

    [TestMethod]
    public void OpenPictures_ReadsAsAnEmptyStreamWhenThereIsNoPicturesStream()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1, 2 });
        file.Root.AddStream("Current User").SetContent(new byte[] { 3 });
        using var opened = new Opened(Save(file));
        var set = PptStreamSet.Open(opened.File, null, opened.Reporter);

        using Stream pictures = set.OpenPictures();

        Assert.AreEqual(0, pictures.Length);
        Assert.AreEqual(-1, pictures.ReadByte(), "The stream is at its end.");
        Assert.AreEqual(0, opened.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Open_LeavesAMissingCurrentUserStreamToTheRecoveryOfTheUserEditReader()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1, 2 });
        using var opened = new Opened(Save(file));

        var set = PptStreamSet.Open(opened.File, null, opened.Reporter);

        Assert.IsNull(set.CurrentUser);
        Assert.AreEqual(0, opened.Sink.Diagnostics.Count, "PS2201 belongs to the recovery scan of FR-PPT-026, not to the stream set.");
    }

    [TestMethod]
    public void Open_TreatsAStorageWithAMappedNameAsAbsentAndPreservesIt()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1 });
        file.Root.AddStorage("Pictures").AddStream("Inner").SetContent(new byte[] { 9 });
        using var opened = new Opened(Save(file));

        var set = PptStreamSet.Open(opened.File, null, opened.Reporter);

        Assert.IsNull(set.Pictures);
        Assert.AreEqual(1, set.PreservedParts.Count);
        Assert.AreEqual("Pictures", set.PreservedParts[0].Name);
        Assert.IsTrue(set.PreservedParts[0].IsStorage);
    }

    // ---- A file that is no presentation ----

    [TestMethod]
    public void Open_FailsWithoutAPowerPointDocumentStream()
    {
        var file = CompoundFile.Create();
        file.Root.AddStream("Current User").SetContent(new byte[] { 1 });
        file.Root.AddStream("WordDocument").SetContent(new byte[] { 2 });
        using var opened = new Opened(Save(file));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => PptStreamSet.Open(opened.File, null, opened.Reporter));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("PowerPoint Document", exception.PartName);
        CollectionAssert.AreEqual(s_expectedFailureCodes, opened.Codes, "The failure is reported before it is thrown.");
    }

    [TestMethod]
    public void Open_FailsWhenThePowerPointDocumentIsAStorage()
    {
        var file = CompoundFile.Create();
        file.Root.AddStorage("PowerPoint Document").AddStream("Inner").SetContent(new byte[] { 1 });
        using var opened = new Opened(Save(file));

        Assert.ThrowsExactly<CorruptDocumentException>(() => PptStreamSet.Open(opened.File, null, opened.Reporter));
    }

    // ---- Preserved root entries (FR-PPT-004, FR-PPT-006) ----

    [TestMethod]
    public void Open_PreservesEveryUnmappedRootEntryWithItsClassIdInStorageOrder()
    {
        using var opened = new Opened(BuildPresentation(addUnmapped: true));

        var set = PptStreamSet.Open(opened.File, "deck.ppt", opened.Reporter);

        CollectionAssert.AreEqual(s_expectedPreservedNames, set.PreservedParts.Select(static p => p.Name).ToArray());
        PptPreservedPart signatures = set.PreservedParts[3];
        Assert.IsTrue(signatures.IsStorage);
        Assert.AreEqual(s_signatureClassId, signatures.ClassId);
        var signaturesStorage = (CfbStorage)signatures.Entry;
        CfbStreamEntry? signature = signaturesStorage.GetStream("Signature");
        Assert.IsNotNull(signature);
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB, 0xCC }, ReadAll(signature));

        PptPreservedPart dataStore = set.PreservedParts[2];
        Assert.IsTrue(dataStore.IsStorage);
        Assert.AreEqual(s_dataStoreClassId, dataStore.ClassId);
        Assert.AreSame(dataStore.Entry, set.MsoDataStore);

        PptPreservedPart legacy = set.PreservedParts[1];
        Assert.IsFalse(legacy.IsStorage);
        Assert.AreEqual(Guid.Empty, legacy.ClassId);
        CollectionAssert.AreEqual(new byte[] { 0x10, 0x20 }, ReadAll((CfbStreamEntry)legacy.Entry));

        Assert.IsFalse(set.PreservedParts[0].IsStorage);
        Assert.AreEqual(0, opened.Codes.Length);
    }

    [TestMethod]
    public void PreservedParts_SurviveASaveAndASecondOpenWithTheirStructureAndClassIds()
    {
        using var first = new Opened(BuildPresentation(addUnmapped: true));
        var set = PptStreamSet.Open(first.File, "deck.ppt", first.Reporter);

        // The writer of S22.xx re-emits the preserved entries; the compound file keeps the subtree, class ids and bytes of an opened file.
        byte[] saved = Save(first.File);
        using var second = new Opened(saved);
        var reread = PptStreamSet.Open(second.File, "deck.ppt", second.Reporter);

        CollectionAssert.AreEqual(s_expectedPreservedNames, reread.PreservedParts.Select(static p => p.Name).ToArray());
        Assert.AreEqual(s_signatureClassId, reread.PreservedParts[3].ClassId);
        Assert.AreEqual(s_dataStoreClassId, reread.PreservedParts[2].ClassId);
        var signatures = (CfbStorage)reread.PreservedParts[3].Entry;
        CollectionAssert.AreEqual(new byte[] { 0xAA, 0xBB, 0xCC }, ReadAll(signatures.GetStream("Signature")!));
        CfbStorage? nested = signatures.GetStorage("Nested");
        Assert.IsNotNull(nested);
        CollectionAssert.AreEqual(new byte[] { 0x01 }, ReadAll(nested.GetStream("Deep")!));
        Assert.AreEqual(set.PreservedParts.Count, reread.PreservedParts.Count);
        Assert.AreEqual(s_presentationClassId, reread.RootClassId);
    }

    // ---- Nothing is read (NFR-PPT-004) ----

    [TestMethod]
    [Requirement("NFR-PPT-004")]
    public void Open_ReadsNoStreamContent()
    {
        using var opened = new Opened(BuildPresentation(addUnmapped: true));
        int readsAfterCompoundFile = opened.Source.ReadCalls;
        long position = opened.Source.Position;

        _ = PptStreamSet.Open(opened.File, "deck.ppt", opened.Reporter);

        Assert.AreEqual(readsAfterCompoundFile, opened.Source.ReadCalls, "Building the set must not touch the source.");
        Assert.AreEqual(position, opened.Source.Position);
    }

    [TestMethod]
    public void Open_RejectsNullArguments()
    {
        using var opened = new Opened(BuildPresentation());

        Assert.ThrowsExactly<ArgumentNullException>(() => PptStreamSet.Open(null!, "deck.ppt", opened.Reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptStreamSet.Open(opened.File, "deck.ppt", null!));
    }

    // A presentation with the five mapped streams and, optionally, the root entries that chapter 22 does not map.
    private static byte[] BuildPresentation(bool addUnmapped = false)
    {
        var file = CompoundFile.Create();
        file.Root.ClassId = s_presentationClassId;
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1, 2, 3, 4 });
        file.Root.AddStream("Current User").SetContent(new byte[] { 5, 6 });
        file.Root.AddStream("Pictures").SetContent(new byte[] { 7, 8, 9 });
        file.Root.AddStream("\u0005SummaryInformation").SetContent(new byte[] { 10 });
        file.Root.AddStream("\u0005DocumentSummaryInformation").SetContent(new byte[] { 11 });
        if (addUnmapped)
        {
            CfbStorage signatures = file.Root.AddStorage("_xmlsignatures");
            signatures.ClassId = s_signatureClassId;
            signatures.AddStream("Signature").SetContent(new byte[] { 0xAA, 0xBB, 0xCC });
            signatures.AddStorage("Nested").AddStream("Deep").SetContent(new byte[] { 0x01 });

            CfbStorage dataStore = file.Root.AddStorage("MsoDataStore");
            dataStore.ClassId = s_dataStoreClassId;
            dataStore.AddStream("Item1").SetContent(new byte[] { 0x42 });

            file.Root.AddStream("_signatures").SetContent(new byte[] { 0x10, 0x20 });
            file.Root.AddStream("\u0005Extra").SetContent(new byte[] { 0x30 });
        }

        return Save(file);
    }

    private static byte[] Save(CompoundFile file)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static byte[] ReadAll(CfbStreamEntry stream)
    {
        using Stream input = stream.OpenRead();
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        return copy.ToArray();
    }
}
