// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Packaging.Tests.Detection;

/// <summary>
/// Tests of the compound-file classifier of <see cref="FormatDetector"/> (T06.06.03, FR-PKG-401, FR-PKG-403, FR-PKG-406): PPT by
/// <c>PowerPoint Document</c> and <c>Current User</c> with the header token, PowerPoint 95, encrypted OOXML with its version, Word and
/// Excel, other compound files, the three input paths, the read budget and damaged files.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-406")]
[Requirement("FR-PKG-401")]
[Requirement("FR-PKG-403")]
public sealed class CfbClassifierTests
{
    private const uint PlainToken = 0xE391C05F;
    private const uint EncryptedToken = 0xF3D1C4DF;

    private static byte[] Filler(int length, int seed = 1)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 13) + seed) % 251);
        }

        return bytes;
    }

    // A CurrentUserAtom: record header (type 0x0FF6), size 0x14, header token, then the rest of the atom.
    private static byte[] CurrentUser(uint token, int length = 40)
    {
        byte[] bytes = new byte[length];
        if (length >= 8)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0FF6);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(length - 8));
        }

        if (length >= 12)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0x14);
        }

        if (length >= 16)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), token);
        }

        return bytes;
    }

    private static byte[] EncryptionInfo(ushort major, ushort minor, int length = 64)
    {
        byte[] bytes = new byte[length];
        if (length >= 2)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, major);
        }

        if (length >= 4)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), minor);
        }

        return bytes;
    }

    private static byte[] Ppt(uint token, bool version4 = false)
    {
        var builder = new CfbBuilder(version4 ? CfbVersion.V4 : CfbVersion.V3);
        builder.Root.AddStream("PowerPoint Document", Filler(6000));
        builder.Root.AddStream("Current User", CurrentUser(token));
        builder.Root.AddStream("\u0005SummaryInformation", Filler(300, 5));
        return builder.Build();
    }

    private static DetectionResult Detect(byte[] bytes, string? fileName = null, OperationScope? scope = null)
    {
        using var stream = new MemoryStream(bytes);
        return FormatDetector.Detect(stream, fileName, scope);
    }

    private static bool HasEvidence(DetectionResult result, string part)
    {
        return result.Evidence.Any(fact => fact.Contains(part, StringComparison.Ordinal));
    }

    // The span, the seekable stream and the stream that cannot seek (a small file lies inside the prefix) agree.
    private static DetectionResult DetectOnEveryPath(byte[] bytes)
    {
        DetectionResult fromSpan = FormatDetector.Detect(bytes);
        DetectionResult fromStream = Detect(bytes);
        using Stream nonSeekable = TestStreams.NonSeekable(new MemoryStream(bytes));
        DetectionResult fromForward = FormatDetector.Detect(nonSeekable);

        Assert.AreEqual(fromStream.Format, fromSpan.Format, "span: " + string.Join("; ", fromSpan.Evidence));
        Assert.AreEqual(fromStream.Format, fromForward.Format, "non-seekable: " + string.Join("; ", fromForward.Evidence));
        Assert.AreEqual(fromStream.IsEncrypted, fromSpan.IsEncrypted);
        Assert.AreEqual(fromStream.IsEncrypted, fromForward.IsEncrypted);
        Assert.AreEqual(fromStream.Confidence, fromSpan.Confidence);
        Assert.AreEqual(fromStream.Confidence, fromForward.Confidence);
        return fromStream;
    }

    // ------------------------------------------------------------------ PowerPoint

    [TestMethod]
    public void Detect_PptWithThePlainToken_IsAPlainPpt()
    {
        DetectionResult result = DetectOnEveryPath(Ppt(PlainToken));

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.IsFalse(result.IsEncrypted);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "0xE391C05F"), string.Join("; ", result.Evidence));
        Assert.IsTrue(HasEvidence(result, "'PowerPoint Document' and 'Current User'"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_PptWithTheEncryptedToken_IsAnEncryptedPpt()
    {
        DetectionResult result = DetectOnEveryPath(Ppt(EncryptedToken));

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.IsTrue(result.IsEncrypted);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "0xF3D1C4DF"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Detect_PptInEitherVersion_IsClassified(bool version4)
    {
        DetectionResult plain = DetectOnEveryPath(Ppt(PlainToken, version4));
        DetectionResult encrypted = DetectOnEveryPath(Ppt(EncryptedToken, version4));

        Assert.AreEqual(DetectedFormat.Ppt, plain.Format);
        Assert.AreEqual(DetectedFormat.EncryptedPpt, encrypted.Format);
    }

    [TestMethod]
    public void Detect_PowerPointDocumentWithoutCurrentUser_IsPowerPoint95()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", Filler(5000));
        builder.Root.AddStream("\u0005SummaryInformation", Filler(100));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.Ppt95, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.IsFalse(result.IsEncrypted);
        Assert.IsTrue(HasEvidence(result, "without a 'Current User'"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_CurrentUserWithoutPowerPointDocument_IsNotAPresentation()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Current User", CurrentUser(PlainToken));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
    }

    [TestMethod]
    public void Detect_UnknownHeaderToken_IsAPptWithHighConfidenceAndSaysSo()
    {
        DetectionResult result = DetectOnEveryPath(Ppt(0x12345678));

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
        Assert.IsFalse(result.IsEncrypted);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "0x12345678"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(8)]
    [DataRow(15)]
    public void Detect_CurrentUserTooShortForTheToken_IsAPptWithHighConfidence(int length)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", Filler(500));
        builder.Root.AddStream("Current User", CurrentUser(EncryptedToken, length));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "could not be read"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_StreamNamesDifferInCase_AreStillRecognized()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("POWERPOINT DOCUMENT", Filler(500));
        builder.Root.AddStream("current user", CurrentUser(EncryptedToken));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format);
    }

    [TestMethod]
    public void Detect_StorageNamedLikeAStream_IsNotThatStream()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStorage("PowerPoint Document").AddStream("Inner", Filler(10));
        builder.Root.AddStream("Current User", CurrentUser(PlainToken));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
    }

    [TestMethod]
    public void Detect_StreamsOfTheRootOnly_NamesBelowAStorageDoNotCount()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec storage = builder.Root.AddStorage("Dir");
        storage.AddStream("PowerPoint Document", Filler(100));
        storage.AddStream("Current User", CurrentUser(PlainToken));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(4095)]
    [DataRow(4096)]
    [DataRow(9000)]
    public void Detect_CurrentUserInTheMiniStreamAndInRegularSectors_IsRead(int length)
    {
        // A stream below 4,096 bytes is read from the mini stream, one of 4,096 bytes or more from regular sectors.
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", Filler(8000));
        builder.Root.AddStream("Current User", CurrentUser(EncryptedToken, length));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format, string.Join("; ", result.Evidence));
    }
    [TestMethod]
    public void Detect_CurrentUserDeepInAMultiSectorMiniStream_IsRead()
    {
        // The mini sector of "Current User" is far into the mini stream, so the chain of the root's stream has to be followed.
        var builder = new CfbBuilder();
        for (int i = 0; i < 120; i++)
        {
            builder.Root.AddStream("F" + i.ToString("D3", CultureInfo.InvariantCulture), Filler(100, i));
        }

        builder.Root.AddStream("PowerPoint Document", Filler(8000));
        builder.Root.AddStream("Current User", CurrentUser(EncryptedToken, 70));
        CfbLayout layout = builder.BuildLayout();
        Assert.IsGreaterThan(8, layout.MiniStreamSectors.Count, "The test wants a mini stream of many sectors.");

        DetectionResult result = DetectOnEveryPath(layout.ToArray());

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format);
    }

    [TestMethod]
    public void Detect_PptWithPpsExtension_IsAPps()
    {
        DetectionResult pps = Detect(Ppt(PlainToken), "show.pps");
        DetectionResult pot = Detect(Ppt(PlainToken), "template.POT");
        DetectionResult ppt = Detect(Ppt(PlainToken), "deck.ppt");

        Assert.AreEqual(DetectedFormat.Pps, pps.Format);
        Assert.AreEqual(DetectedFormat.Pot, pot.Format);
        Assert.AreEqual(DetectedFormat.Ppt, ppt.Format);
    }

    [TestMethod]
    public void Detect_PptNamedPptx_ReportsTheMismatchAndTheContentWins()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        DetectionResult result = Detect(Ppt(PlainToken), "deck.pptx", scope);

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
        sink.AssertCodes("PS0680");
    }

    // ------------------------------------------------------------------ encrypted OOXML

    [TestMethod]
    [DataRow(4, 4, "agile")]
    [DataRow(3, 2, "standard")]
    [DataRow(4, 2, "standard")]
    [DataRow(2, 2, "standard")]
    [DataRow(3, 3, "extensible")]
    [DataRow(4, 3, "extensible")]
    [DataRow(9, 9, "unrecognized")]
    [DataRow(0, 0, "unrecognized")]
    public void Detect_EncryptedPackage_IsEncryptedOoxmlWithItsVersion(int major, int minor, string kind)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo((ushort)major, (ushort)minor));
        builder.Root.AddStream("EncryptedPackage", Filler(9000));
        builder.Root.AddStream("\u0006DataSpaces", Filler(10));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.EncryptedOoxml, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.IsTrue(result.IsEncrypted);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        string expected = string.Create(CultureInfo.InvariantCulture, $"EncryptionInfo version {major}.{minor} ({kind})");
        Assert.IsTrue(HasEvidence(result, expected), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_EncryptedPackageInVersion4File_IsClassified()
    {
        var builder = new CfbBuilder(CfbVersion.V4);
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(4, 4));
        builder.Root.AddStream("EncryptedPackage", Filler(9000));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.EncryptedOoxml, result.Format);
        Assert.IsTrue(HasEvidence(result, "(agile)"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    public void Detect_EncryptionInfoTooShortForItsVersion_IsEncryptedOoxmlWithHighConfidence(int length)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(4, 4, length));
        builder.Root.AddStream("EncryptedPackage", Filler(100));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.EncryptedOoxml, result.Format);
        Assert.IsTrue(result.IsEncrypted);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    public void Detect_EncryptionInfoWithoutEncryptedPackage_IsNotEncryptedOoxml()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(4, 4));
        builder.Root.AddStream("Other", Filler(100));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.IsFalse(result.IsEncrypted);
    }

    [TestMethod]
    public void Detect_EncryptedOoxmlUnderAnOoxmlExtension_IsNotAMismatch()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var builder = new CfbBuilder();
        builder.Root.AddStream("EncryptionInfo", EncryptionInfo(4, 4));
        builder.Root.AddStream("EncryptedPackage", Filler(100));

        DetectionResult result = Detect(builder.Build(), "deck.pptx", scope);

        Assert.AreEqual(DetectedFormat.EncryptedOoxml, result.Format);
        sink.AssertNone();
    }

    // ------------------------------------------------------------------ Word, Excel and other compound files

    [TestMethod]
    public void Detect_WordDocumentStream_IsADoc()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", Filler(5000));
        builder.Root.AddStream("1Table", Filler(1000));
        builder.Root.AddStream("\u0005SummaryInformation", Filler(100));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.Doc, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.IsFalse(result.IsEncrypted);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
    }

    [TestMethod]
    [DataRow("Workbook")]
    [DataRow("Book")]
    [DataRow("WORKBOOK")]
    public void Detect_WorkbookOrBookStream_IsAnXls(string name)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream(name, Filler(5000));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.Xls, result.Format);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
    }

    [TestMethod]
    public void Detect_CompoundFileOfAnotherKind_IsOtherCfbWithHighConfidence()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("VisioDocument", Filler(5000));
        builder.Root.AddStream("\u0005SummaryInformation", Filler(100));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    public void Detect_CompoundFileWithoutEntries_IsOtherCfb()
    {
        DetectionResult result = DetectOnEveryPath(new CfbBuilder().Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    public void Detect_PresentationWinsOverEncryptionAndDocumentStreams()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", Filler(100));
        builder.Root.AddStream("Workbook", Filler(100));
        builder.Root.AddStream("PowerPoint Document", Filler(100));
        builder.Root.AddStream("Current User", CurrentUser(PlainToken));

        DetectionResult result = DetectOnEveryPath(builder.Build());

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
    }

    // ------------------------------------------------------------------ input paths

    [TestMethod]
    public void Detect_SeekableStream_IsLeftWhereItWas()
    {
        byte[] file = Ppt(EncryptedToken);
        byte[] bytes = [.. Filler(100), .. file];
        using var stream = new MemoryStream(bytes) { Position = 100 };

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format, string.Join("; ", result.Evidence));
        Assert.AreEqual(100, stream.Position);
    }

    [TestMethod]
    public void Detect_FileThatStartsAfterOtherBytes_UsesTheOriginForEverySector()
    {
        // The stream is positioned at the start of the compound file, which is not the start of the stream.
        var builder = new CfbBuilder();
        builder.Root.AddStream("Filler", Filler(200_000));
        builder.Root.AddStream("PowerPoint Document", Filler(8000));
        builder.Root.AddStream("Current User", CurrentUser(EncryptedToken, 5000));
        byte[] bytes = [.. Filler(777), .. builder.Build()];
        using var stream = new MemoryStream(bytes) { Position = 777 };

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format, string.Join("; ", result.Evidence));
        Assert.AreEqual(777, stream.Position);
    }

    [TestMethod]
    public void Detect_NonSeekableStream_ReplaysTheWholeFile()
    {
        byte[] bytes = Ppt(PlainToken);
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(bytes));

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
        Assert.IsNotNull(result.Replay);
        using var copy = new MemoryStream();
        result.Replay.CopyTo(copy);
        CollectionAssert.AreEqual(bytes, copy.ToArray());
    }

    [TestMethod]
    public void Detect_StreamThatReturnsTinyReads_IsClassified()
    {
        byte[] bytes = Ppt(EncryptedToken);
        using Stream stream = TestStreams.Slow(new MemoryStream(bytes), 5);

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format);
    }

    // ------------------------------------------------------------------ the read budget and the prefix

    private static byte[] PptWithTheCurrentUserFarAway(uint token)
    {
        // "A" sorts first, so its 200,000 bytes come before "Current User" in the sectors, which then lies beyond the 64 KiB prefix.
        var builder = new CfbBuilder();
        builder.Root.AddStream("A", Filler(200_000));
        builder.Root.AddStream("PowerPoint Document", Filler(8000));
        builder.Root.AddStream("Current User", CurrentUser(token, 5000));
        return builder.Build();
    }

    [TestMethod]
    public void Detect_TokenBeyondThePrefixOfASeekableStream_IsReadFromTheStream()
    {
        byte[] bytes = PptWithTheCurrentUserFarAway(EncryptedToken);
        using var counting = new CountingStream(new MemoryStream(bytes));

        DetectionResult result = FormatDetector.Detect(counting);

        Assert.AreEqual(DetectedFormat.EncryptedPpt, result.Format, string.Join("; ", result.Evidence));
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.IsLessThanOrEqualTo(FormatDetector.MaxPrefixBytes + CfbProbe.MaxExtraBytes, counting.BytesRead);
        Assert.IsLessThan(FormatDetector.MaxPrefixBytes + 8192, counting.BytesRead, "Only a few sectors beyond the prefix are needed.");
        Assert.AreEqual(0, counting.Position);
    }

    [TestMethod]
    public void Detect_TokenBeyondThePrefixOfAnInputWithoutAStream_IsAPptWithHighConfidence()
    {
        byte[] bytes = PptWithTheCurrentUserFarAway(EncryptedToken);

        DetectionResult fromSpan = FormatDetector.Detect(bytes);
        using Stream forward = TestStreams.NonSeekable(new MemoryStream(bytes));
        DetectionResult fromForward = FormatDetector.Detect(forward);

        foreach (DetectionResult result in new[] { fromSpan, fromForward })
        {
            Assert.AreEqual(DetectedFormat.Ppt, result.Format, string.Join("; ", result.Evidence));
            Assert.AreEqual(DetectionConfidence.High, result.Confidence);
            Assert.IsTrue(HasEvidence(result, "beyond the sniffed prefix"), string.Join("; ", result.Evidence));
        }
    }

    [TestMethod]
    public void Detect_DirectoryThatFillsTheBudget_IsClassifiedWithinOneMebibyteBeyondThePrefix()
    {
        var builder = new CfbBuilder();
        for (int i = 0; i < 7990; i++)
        {
            builder.Root.AddStream("S" + i.ToString("D5", CultureInfo.InvariantCulture), []);
        }

        builder.Root.AddStream("WordDocument", Filler(5000));
        using var counting = new CountingStream(new MemoryStream(builder.Build()));

        DetectionResult result = FormatDetector.Detect(counting);

        Assert.AreEqual(DetectedFormat.Doc, result.Format, string.Join("; ", result.Evidence));
        Assert.IsLessThanOrEqualTo(FormatDetector.MaxPrefixBytes + CfbProbe.MaxExtraBytes, counting.BytesRead);
        Assert.IsGreaterThan(900_000, counting.BytesRead);
    }

    [TestMethod]
    public void Detect_DirectoryLargerThanTheBudget_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        for (int i = 0; i < 8300; i++)
        {
            builder.Root.AddStream("S" + i.ToString("D5", CultureInfo.InvariantCulture), []);
        }

        builder.Root.AddStream("WordDocument", Filler(5000));
        using var counting = new CountingStream(new MemoryStream(builder.Build()));

        DetectionResult result = FormatDetector.Detect(counting);

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "longer than the detection budget"), string.Join("; ", result.Evidence));
        Assert.IsLessThanOrEqualTo(FormatDetector.MaxPrefixBytes + CfbProbe.MaxExtraBytes, counting.BytesRead);
    }

    [TestMethod]
    [DataRow(20_000u, 1)]
    [DataRow(38_000u, 2)]
    public void Detect_DirectoryBeyondTheFatSectorsOfTheHeader_IsFoundThroughTheDifat(uint directorySector, int difatSectors)
    {
        // The FAT of a 20 MB file has more than 109 sectors, so the FAT sector that covers a high sector number is named by the DIFAT.
        // The directory is moved to such a sector (the bytes of the data stream there are replaced by the directory).
        var builder = new CfbBuilder();
        builder.Root.AddStream("Big", Filler(20_000_000));
        builder.Root.AddStream("WordDocument", Filler(5000));
        builder.FatOverrides[directorySector] = CfbBuilder.EndOfChain;
        builder.FirstDirectorySector = directorySector;
        CfbLayout layout = builder.BuildLayout();
        Assert.IsGreaterThanOrEqualTo(difatSectors, layout.DifatSectors.Count, "The test wants a file with that many DIFAT sectors.");
        byte[] bytes = builder.Build();
        Array.Copy(bytes, layout.SectorOffset(layout.DirectorySectors[0]), bytes, layout.SectorOffset(directorySector), 512);

        DetectionResult result = Detect(bytes);

        Assert.AreEqual(DetectedFormat.Doc, result.Format, string.Join("; ", result.Evidence));
    }
    // ------------------------------------------------------------------ damage and hostile structure

    [TestMethod]
    public void Detect_DirectoryChainThatLoops_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        for (int i = 0; i < 40; i++)
        {
            builder.Root.AddStream("S" + i.ToString("D3", CultureInfo.InvariantCulture), Filler(10));
        }

        builder.Root.AddStream("WordDocument", Filler(100));
        CfbLayout layout = builder.BuildLayout();
        uint last = layout.DirectorySectors[^1];
        builder.FatOverrides[last] = layout.DirectorySectors[0];

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "could not be read"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_DirectoryTreeThatLoops_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec word = builder.Root.AddStream("WordDocument", Filler(100));
        word.LeftSibling = (uint)builder.GetDirectoryId(word);

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
        Assert.IsTrue(HasEvidence(result, "cycle"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_LinkToAnEntryThatDoesNotExist_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec word = builder.Root.AddStream("WordDocument", Filler(100));
        word.RightSibling = 5000;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Detect_FirstEntryThatIsNotTheRoot_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", Filler(100));
        builder.Root.ObjectType = 2;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Detect_HeaderThatIsNotValid_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", Filler(100));
        builder.MajorVersion = 9;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Detect_FileCutBeforeItsDirectory_IsOtherCfbWithLowConfidence()
    {
        byte[] bytes = Ppt(PlainToken);

        DetectionResult result = Detect(bytes[..700]);

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(100)]
    [DataRow(511)]
    public void Detect_SignatureWithoutAHeader_IsOtherCfbWithLowConfidence(int length)
    {
        byte[] bytes = Ppt(PlainToken)[..length];

        DetectionResult result = DetectOnEveryPath(bytes);

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Detect_FileEndingInsideItsLastSector_IsStillClassified()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", Filler(100));
        byte[] bytes = builder.Build();
        // Drop trailing zero padding of the last sector: the directory and the stream are intact.
        int end = bytes.Length;
        while (end > 0 && bytes[end - 1] == 0)
        {
            end--;
        }

        DetectionResult result = DetectOnEveryPath(bytes[..Math.Max(end, 1536)]);

        Assert.AreEqual(DetectedFormat.Doc, result.Format, string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_ChainThroughAnOutOfRangeSector_IsOtherCfbWithLowConfidence()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("WordDocument", Filler(100));
        CfbLayout layout = builder.BuildLayout();
        builder.FatOverrides[layout.DirectorySectors[0]] = 900_000;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Detect_StreamThatCannotBeRead_StillClassifiesByItsName()
    {
        // The root's mini stream starts outside the file, so "Current User" cannot be read; the format is still a PPT.
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", Filler(8000));
        builder.Root.AddStream("Current User", CurrentUser(EncryptedToken));
        builder.Root.StartSector = 900_000;

        DetectionResult result = Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.Ppt, result.Format, string.Join("; ", result.Evidence));
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    public void Detect_FileThatTheReaderWouldReport_ReportsNothingToTheCallersScope()
    {
        // A header with a non-standard minor version is PS0670 for the reader; detection is not the reader.
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var builder = new CfbBuilder { MinorVersion = 0x1234 };
        builder.Root.AddStream("PowerPoint Document", Filler(100));
        builder.Root.AddStream("Current User", CurrentUser(PlainToken));

        DetectionResult result = Detect(builder.Build(), "a.ppt", scope);

        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
        sink.AssertNone();
    }

    [TestMethod]
    public void Detect_CancelledScope_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()), cancellation: source.Token);

        _ = Assert.Throws<OperationCanceledException>(() => Detect(Ppt(PlainToken), null, scope));
    }

    [TestMethod]
    public void Detect_Random512ByteBlocksWithTheSignature_NeverThrow()
    {
        var random = new Random(20260101);
        for (int i = 0; i < 300; i++)
        {
            byte[] bytes = new byte[512 + random.Next(0, 4000)];
            random.NextBytes(bytes);
            byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
            signature.CopyTo(bytes, 0);
            // Make the header plausible so that the structure code is reached: version 3, little-endian, shift 9 and 6.
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 3);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 0xFFFE);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(30), 9);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), 6);

            DetectionResult result = Detect(bytes);

            Assert.AreEqual(ContainerKind.Cfb, result.Container, "case " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    // ------------------------------------------------------------------ helpers

    // A seekable stream that counts the bytes that were read from it.
    private sealed class CountingStream : Stream
    {
        private readonly Stream _inner;

        public CountingStream(Stream inner)
        {
            _inner = inner;
        }

        public long BytesRead { get; private set; }

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = _inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = _inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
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
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
