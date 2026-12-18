// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of <see cref="LegacyPptDetector"/> (T22.24.01, FR-PPT-380, FR-PPT-381). The repository has no PowerPoint 95 or PowerPoint 97
/// corpus files yet, so the "three PowerPoint 95 samples and two PowerPoint 97 files" of the task are synthetic files built by
/// <see cref="SyntheticPpt"/> from the rules of the detector: a stream that starts with a document container and has no user edit and no
/// <c>Current User</c> stream is PowerPoint 95; a file with the <c>Current User</c> stream, or with a user edit that the scan finds, is
/// PowerPoint 97 or later. The expected classes are the literals of the spec, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-380")]
[Requirement("FR-PPT-381")]
public sealed class LegacyPptDetectorTests
{
    private static LegacyPptKind Classify(byte[] document, bool hasCurrentUser, CancellationToken token = default)
    {
        return LegacyPptDetector.Classify(hasCurrentUser, new ReadOnlySequence<byte>(document), null, token);
    }

    // ---- classification ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(40)]
    [DataRow(5000)]
    public void Classify_ThreePowerPoint95Samples_ArePowerPoint95(int bodyBytes)
    {
        Assert.AreEqual(LegacyPptKind.PowerPoint95, Classify(SyntheticPpt.PowerPoint95Stream(bodyBytes), hasCurrentUser: false));
    }

    [TestMethod]
    public void Classify_PowerPoint97WithCurrentUser_IsNotLegacy()
    {
        SyntheticPpt.Document single = SyntheticPpt.Presentation();
        SyntheticPpt.Document several = SyntheticPpt.Presentation(slides: 5);

        Assert.AreEqual(LegacyPptKind.None, Classify(single.Stream, hasCurrentUser: true));
        Assert.AreEqual(LegacyPptKind.None, Classify(several.Stream, hasCurrentUser: true));
    }

    [TestMethod]
    public void Classify_PowerPoint97WithoutCurrentUserButWithAReachableUserEdit_IsNotLegacy()
    {
        // The recovery scan of FR-PPT-026 finds the edit, so the file is a PowerPoint 97-2003 file that lost its Current User stream.
        Assert.AreEqual(LegacyPptKind.None, Classify(SyntheticPpt.Presentation(slides: 3).Stream, hasCurrentUser: false));
    }

    [TestMethod]
    public void Classify_DamagedPowerPoint97WithCurrentUser_IsNotLegacy()
    {
        // The Current User stream only exists from PowerPoint 97: damage to the document stream is corruption, not age.
        Assert.AreEqual(LegacyPptKind.None, Classify(new byte[64], hasCurrentUser: true));
    }

    [TestMethod]
    public void Classify_EditThatNamesNoDocumentContainer_WithoutCurrentUser_IsLegacy()
    {
        // The scan finds an edit whose directory does not resolve a document container, so it is no reachable user edit.
        SyntheticPpt.Document noContainer = SyntheticPpt.PresentationWithoutDocumentContainer();

        Assert.AreEqual(LegacyPptKind.PowerPoint4OrOlder, Classify(noContainer.Stream, hasCurrentUser: false));
    }

    [TestMethod]
    public void Classify_StreamWithoutAContainerStart_IsPowerPoint4OrOlder()
    {
        byte[] noise = [.. Enumerable.Range(1, 200).Select(static i => (byte)(i * 7))];
        byte[] overlong = SyntheticPpt.PowerPoint95Stream(10)[..12];

        Assert.AreEqual(LegacyPptKind.PowerPoint4OrOlder, Classify(noise, hasCurrentUser: false));
        Assert.AreEqual(LegacyPptKind.PowerPoint4OrOlder, Classify(overlong, hasCurrentUser: false), "the container is longer than the stream");
        Assert.AreEqual(LegacyPptKind.PowerPoint4OrOlder, Classify([], hasCurrentUser: false));
        Assert.AreEqual(LegacyPptKind.PowerPoint4OrOlder, Classify([1, 2, 3], hasCurrentUser: false));
    }

    [TestMethod]
    public void Classify_StreamThatStartsWithAnAtomOfTheDocumentType_IsNotPowerPoint95()
    {
        // recVer 0 (an atom) instead of the container version 0xF.
        var b = new SyntheticPpt.StreamBuilder();
        _ = b.Record(SyntheticPpt.DocumentType, 0, 0, new byte[8]);

        Assert.AreEqual(LegacyPptKind.PowerPoint4OrOlder, Classify(b.ToArray(), hasCurrentUser: false));
    }

    [TestMethod]
    public void Classify_CanceledToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => Classify(SyntheticPpt.PowerPoint95Stream(8), hasCurrentUser: false, cancellation.Token));
    }

    [TestMethod]
    public void Name_NamesTheKinds()
    {
        Assert.AreEqual("PowerPoint 95", LegacyPptDetector.Name(LegacyPptKind.PowerPoint95));
        Assert.AreEqual("PowerPoint 4.0 or older", LegacyPptDetector.Name(LegacyPptKind.PowerPoint4OrOlder));
        Assert.AreEqual(string.Empty, LegacyPptDetector.Name(LegacyPptKind.None));
    }

    // ---- rejection ----

    [TestMethod]
    public void Reject_PowerPoint95_ThrowsUnsupportedFormatWithPS2218AfterReportingIt()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => LegacyPptDetector.Reject(reporter, LegacyPptKind.PowerPoint95, PowerPoint95Handling.Reject));

        Assert.AreEqual("PS2218", exception.Code.Value);
        Assert.Contains("PowerPoint 95", exception.Message);
        Assert.AreEqual(DocumentFormat.Ppt, PptErrors.GetFormat(exception));
        Assert.AreEqual("PowerPoint Document", exception.Location!.PartName);
        Assert.AreEqual("DocumentContainer", exception.Location.RecordPath);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS2218", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Reject_PowerPoint4_NamesTheOlderFormat()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => LegacyPptDetector.Reject(reporter, LegacyPptKind.PowerPoint4OrOlder, PowerPoint95Handling.Reject));

        Assert.AreEqual("PS2218", exception.Code.Value);
        Assert.Contains("PowerPoint 4.0 or older", exception.Message);
    }

    [TestMethod]
    public void Reject_ReadBestEffort_FailsLikeRejectUntilTheBestEffortReadLands()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => LegacyPptDetector.Reject(reporter, LegacyPptKind.PowerPoint95, PowerPoint95Handling.ReadBestEffort));

        Assert.AreEqual("PS2218", exception.Code.Value);
        Assert.Contains("best-effort", exception.Message);
    }

    [TestMethod]
    public void Reject_None_DoesNothing()
    {
        var sink = new CollectingDiagnosticsSink();

        LegacyPptDetector.Reject(new DiagnosticsReporter(sink), LegacyPptKind.None, PowerPoint95Handling.Reject);

        Assert.AreEqual(0, sink.Count);
    }

    // ---- through the reader front and Inspect ----

    [TestMethod]
    public void PptReaderOpen_PowerPoint95File_IsRejectedWithPS2218()
    {
        byte[] file = SyntheticPpt.Cfb(SyntheticPpt.PowerPoint95Stream(100), currentUser: null);
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink sink);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptReader.Open(stream, "old.ppt", new PptLoadOptions(), scope));

        Assert.AreEqual("PS2218", exception.Code.Value);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS2218", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void PptReaderOpen_PowerPoint4File_IsRejectedWithPS2218_AlsoUnderReadBestEffort()
    {
        byte[] file = SyntheticPpt.Cfb(new byte[300], currentUser: null);
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out _);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => PptReader.Open(stream, null, new PptLoadOptions { PowerPoint95 = PowerPoint95Handling.ReadBestEffort }, scope));

        Assert.AreEqual("PS2218", exception.Code.Value);
    }

    [TestMethod]
    public void PptReaderOpen_PowerPoint97File_IsNotRejected()
    {
        SyntheticPpt.Document document = SyntheticPpt.Presentation(slides: 2);
        byte[] file = SyntheticPpt.Cfb(document.Stream, SyntheticPpt.CurrentUser(document.EditOffset));
        using var stream = new MemoryStream(file);
        using OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink sink);

        var reader = PptReader.Open(stream, "deck.ppt", new PptLoadOptions(), scope);

        Assert.AreEqual(document.DocumentOffset, reader.Directory.DocumentOffset);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Inspect_PowerPoint95File_ReportsTheFormatWithoutThrowing()
    {
        byte[] file = SyntheticPpt.Cfb(SyntheticPpt.PowerPoint95Stream(100), currentUser: null);
        using var stream = new MemoryStream(file);

        PresentationInfo info = Presentation.Inspect(stream);

        Assert.AreEqual(DocumentFormat.Ppt95, info.Format);
    }
}
