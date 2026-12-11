// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Detection;

/// <summary>
/// Tests of the core of <see cref="FormatDetector"/> (T06.06.01, FR-PKG-400 to FR-PKG-403, FR-PKG-409): the empty and the random input,
/// the 64 KiB bound, the position of a seekable stream, the replay stream of one that cannot seek, the extension rule with PS0680 and the
/// dispatch to container classifiers. The classifiers of ZIP, CFB and XML are later tasks; stubs stand in for them here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-400")]
public sealed class DetectorCoreTests
{
    private const string PresentationMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";

    private static readonly byte[] s_zipSignature = [0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0, 0, 0];

    private static readonly byte[] s_cfbSignature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0];

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    private static byte[] WithTail(byte[] head, int totalLength)
    {
        byte[] data = new byte[totalLength];
        Random random = TestRandom.Create();
        random.NextBytes(data);
        head.CopyTo(data, 0);
        return data;
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, CancellationToken cancellation = default)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation);
    }

    private static bool HasCode(CollectingDiagnosticsSink sink, string code)
    {
        return sink.Diagnostics.Any(diagnostic => diagnostic.Code.Value == code);
    }

    private static bool HasEvidence(DetectionResult result, string part)
    {
        return result.Evidence.Any(fact => fact.Contains(part, StringComparison.Ordinal));
    }

    private static StubClassifier ZipAs(DetectedFormat format, string? mainPart = null)
    {
        return new StubClassifier(ContainerKind.Zip, context => context.Result(format, ContainerKind.Zip, DetectionConfidence.Certain, mainPartContentType: mainPart));
    }

    private static StubClassifier CfbAs(DetectedFormat format, bool encrypted = false)
    {
        return new StubClassifier(ContainerKind.Cfb, context => context.Result(format, ContainerKind.Cfb, DetectionConfidence.Certain, isEncrypted: encrypted));
    }

    // ------------------------------------------------------------------ never throws, evidence

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_EmptySpan_IsUnknownWithEvidence()
    {
        DetectionResult result = FormatDetector.Detect([]);

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
        Assert.AreEqual(ContainerKind.None, result.Container);
        Assert.AreEqual(DetectionConfidence.None, result.Confidence);
        Assert.IsFalse(result.IsEncrypted);
        Assert.IsNull(result.Replay);
        Assert.IsNull(result.MediaType);
        Assert.IsNull(result.MainPartContentType);
        Assert.HasCount(1, result.Evidence);
        Assert.Contains("empty", result.Evidence[0]);
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_EmptySeekableStream_IsUnknownWithNoReplay()
    {
        using var stream = new MemoryStream();

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
        Assert.IsNull(result.Replay);
        Assert.Contains("empty", result.Evidence[0]);
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_EmptyNonSeekableStream_IsUnknownAndReplaysNothing()
    {
        using Stream stream = TestStreams.NonSeekable(new MemoryStream());

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
        Assert.IsNotNull(result.Replay);
        using Stream replay = result.Replay;
        Assert.AreEqual(-1, replay.ReadByte());
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_RandomBytes_NeverThrowsAndAlwaysSaysWhatItSaw()
    {
        Random random = TestRandom.Create();
        byte[] buffer = new byte[3000];
        for (int round = 0; round < 300; round++)
        {
            random.NextBytes(buffer);
            int length = random.Next(0, buffer.Length + 1);

            DetectionResult fromSpan = FormatDetector.Detect(buffer.AsSpan(0, length), "deck.pptx");
            using Stream stream = TestStreams.NonSeekable(new MemoryStream(buffer, 0, length));
            DetectionResult fromStream = FormatDetector.Detect(stream, "deck.pptx");

            Assert.IsNotEmpty(fromSpan.Evidence);
            Assert.AreEqual(fromSpan.Format, fromStream.Format);
            Assert.AreEqual(fromSpan.Container, fromStream.Container);
            fromStream.Replay?.Dispose();
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_BytesWithNoSignature_AreUnknownWithEvidence()
    {
        DetectionResult result = FormatDetector.Detect("Just some plain words with no signature at all."u8);

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
        Assert.AreEqual(ContainerKind.None, result.Container);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
        Assert.IsNotEmpty(result.Evidence);
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_UnreadableStream_IsUnknownAndDoesNotThrow()
    {
        using var write = new WriteOnlyStream();

        DetectionResult result = FormatDetector.Detect(write);

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
        Assert.IsTrue(HasEvidence(result, "could not be read"));
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_StreamThatFailsAfterSomeBytes_ClassifiesWhatItGot()
    {
        using Stream stream = TestStreams.NonSeekable(TestStreams.FailAfter(new MemoryStream(WithTail(s_png, 4000)), 100));

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.Image, result.Format);
        Assert.AreEqual("image/png", result.MediaType);
        Assert.IsTrue(HasEvidence(result, "could not be read"));
        Assert.IsNotNull(result.Replay);
        result.Replay.Dispose();
    }

    [TestMethod]
    public void Detect_NullStream_IsAnArgumentError()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FormatDetector.Detect((Stream)null!));
    }

    [TestMethod]
    public void Detect_CancelledScope_Cancels()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), cts.Token);
        using var stream = new MemoryStream(s_png);

        Assert.ThrowsExactly<OperationCanceledException>(() => FormatDetector.Detect(stream, null, scope));
        Assert.AreEqual(0, stream.Position);
    }

    // ------------------------------------------------------------------ signature dispatch without classifiers

    [TestMethod]
    public void Detect_ZipSignatureWithoutClassifier_IsOtherZipWithLowConfidence()
    {
        DetectionResult result = FormatDetector.Detect(s_zipSignature);

        Assert.AreEqual(DetectedFormat.OtherZip, result.Format);
        Assert.AreEqual(ContainerKind.Zip, result.Container);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
        Assert.IsFalse(result.IsEncrypted);
        Assert.IsTrue(HasEvidence(result, "application/zip"));
    }

    [TestMethod]
    public void Detect_CfbSignatureWithoutClassifier_IsOtherCfb()
    {
        DetectionResult result = FormatDetector.Detect(s_cfbSignature);

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.AreEqual(ContainerKind.Cfb, result.Container);
    }

    [TestMethod]
    public void Detect_PdfAndRtf_AreRecognizedByTheirPrefix()
    {
        DetectionResult pdf = FormatDetector.Detect("%PDF-1.7\n%binary"u8);
        DetectionResult rtf = FormatDetector.Detect("{\\rtf1\\ansi text}"u8);

        Assert.AreEqual(DetectedFormat.Pdf, pdf.Format);
        Assert.AreEqual(ContainerKind.Pdf, pdf.Container);
        Assert.AreEqual(DetectedFormat.Rtf, rtf.Format);
        Assert.AreEqual(ContainerKind.Text, rtf.Container);
    }

    [TestMethod]
    public void Detect_MediaFile_IsImageWithItsMediaType()
    {
        DetectionResult png = FormatDetector.Detect(s_png);
        DetectionResult flac = FormatDetector.Detect("fLaC\0\0\0\"padding"u8);

        Assert.AreEqual(DetectedFormat.Image, png.Format);
        Assert.AreEqual(ContainerKind.Image, png.Container);
        Assert.AreEqual("image/png", png.MediaType);
        Assert.AreEqual(DetectionConfidence.Certain, png.Confidence);
        Assert.AreEqual("audio/flac", flac.MediaType);
    }

    // ------------------------------------------------------------------ classifier dispatch

    [TestMethod]
    public void Detect_ZipClassifier_ReceivesThePrefixAndDecidesTheFormat()
    {
        int seen = -1;
        var classifier = new StubClassifier(ContainerKind.Zip, context =>
        {
            seen = context.Prefix.Length;
            context.AddEvidence("stub looked at the package");
            return context.Result(DetectedFormat.Pptx, ContainerKind.Zip, DetectionConfidence.Certain, mainPartContentType: "application/x");
        });

        DetectionResult result = FormatDetector.Detect(s_zipSignature, null, [classifier]);

        Assert.AreEqual(s_zipSignature.Length, seen);
        Assert.AreEqual(DetectedFormat.Pptx, result.Format);
        Assert.AreEqual("application/x", result.MainPartContentType);
        Assert.Contains("application/zip", result.Evidence[0], "the signature fact comes first");
        Assert.AreEqual("stub looked at the package", result.Evidence[^1]);
    }

    [TestMethod]
    public void Detect_ClassifierWithNoOpinion_FallsBackToTheGenericContainer()
    {
        var classifier = new StubClassifier(ContainerKind.Zip, static _ => null);

        DetectionResult result = FormatDetector.Detect(s_zipSignature, null, [classifier]);

        Assert.AreEqual(DetectedFormat.OtherZip, result.Format);
    }

    [TestMethod]
    [Requirement("FR-PKG-403")]
    public void Detect_ClassifierThatThrows_FallsBackAndRecordsIt()
    {
        var classifier = new StubClassifier(ContainerKind.Cfb, static _ => throw new InvalidDataException("hostile directory"));

        DetectionResult result = FormatDetector.Detect(s_cfbSignature, null, [classifier]);

        Assert.AreEqual(DetectedFormat.OtherCfb, result.Format);
        Assert.IsTrue(HasEvidence(result, "classifier failed (InvalidDataException)"));
    }

    [TestMethod]
    public void Detect_ClassifierThatIsCancelled_Propagates()
    {
        var classifier = new StubClassifier(ContainerKind.Zip, static _ => throw new OperationCanceledException());

        Assert.ThrowsExactly<OperationCanceledException>(() => FormatDetector.Detect(s_zipSignature, null, [classifier]));
    }

    [TestMethod]
    public void Detect_OnlyTheClassifierOfTheContainerIsCalled()
    {
        bool zipCalled = false;
        var zip = new StubClassifier(ContainerKind.Zip, _ =>
        {
            zipCalled = true;
            return null;
        });

        DetectionResult result = FormatDetector.Detect(s_cfbSignature, null, [zip, CfbAs(DetectedFormat.Ppt)]);

        Assert.IsFalse(zipCalled);
        Assert.AreEqual(DetectedFormat.Ppt, result.Format);
    }

    [TestMethod]
    public void Detect_TextWithAByteOrderMark_GoesToTheXmlClassifierBeforeTheMediaSniffer()
    {
        // FF FE 20 00 is also a plausible MPEG audio frame header; the byte order mark settles it as text.
        byte[] utf16 = [0xFF, 0xFE, 0x20, 0x00, 0x3C, 0x00, 0x68, 0x00, 0x74, 0x00, 0x6D, 0x00, 0x6C, 0x00, 0x3E, 0x00];
        var xml = new StubClassifier(ContainerKind.Xml, context => context.Result(DetectedFormat.Html, ContainerKind.Xml, DetectionConfidence.High));

        DetectionResult result = FormatDetector.Detect(utf16, null, [xml]);

        Assert.AreEqual(DetectedFormat.Html, result.Format);
    }

    [TestMethod]
    public void Detect_TextWithAByteOrderMarkThatTheXmlClassifierDeclines_ContinuesWithTheSniffer()
    {
        byte[] svg = [.. new byte[] { 0xEF, 0xBB, 0xBF }, .. "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray()];
        var xml = new StubClassifier(ContainerKind.Xml, static _ => null);

        DetectionResult result = FormatDetector.Detect(svg, null, [xml]);

        Assert.AreEqual(DetectedFormat.Image, result.Format);
        Assert.AreEqual("image/svg+xml", result.MediaType);
    }

    [TestMethod]
    public void Detect_TextWithoutSignature_GoesToTheXmlClassifier()
    {
        var xml = new StubClassifier(ContainerKind.Xml, context => context.Result(DetectedFormat.Fodp, ContainerKind.Xml, DetectionConfidence.High));

        DetectionResult result = FormatDetector.Detect("<?xml version=\"1.0\"?><office:document/>"u8, null, [xml]);

        Assert.AreEqual(DetectedFormat.Fodp, result.Format);
    }

    [TestMethod]
    public void Detect_SeekableStream_GivesTheClassifierTheStreamAndTheOrigin()
    {
        Stream? source = null;
        long origin = -1;
        var classifier = new StubClassifier(ContainerKind.Zip, context =>
        {
            source = context.Source;
            origin = context.Origin;
            context.Source!.Position = 1;
            return null;
        });
        using var stream = new MemoryStream([.. new byte[7], .. s_zipSignature]);
        stream.Position = 7;

        _ = FormatDetector.Detect(stream, null, null, [classifier]);

        Assert.AreSame(stream, source);
        Assert.AreEqual(7, origin);
        Assert.AreEqual(7, stream.Position, "the position is restored even when a classifier moved it");
    }

    [TestMethod]
    public void Detect_NonSeekableStream_GivesTheClassifierNoSource()
    {
        bool sawSource = true;
        var classifier = new StubClassifier(ContainerKind.Zip, context =>
        {
            sawSource = context.Source is not null;
            return null;
        });
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(s_zipSignature));

        DetectionResult result = FormatDetector.Detect(stream, null, null, [classifier]);
        result.Replay?.Dispose();

        Assert.IsFalse(sawSource);
    }

    // ------------------------------------------------------------------ 64 KiB, position, replay

    [TestMethod]
    [Requirement("FR-PKG-401")]
    public void Detect_LargeNonSeekableInput_ReadsExactlyTheFirst64KiB()
    {
        byte[] data = WithTail(s_png, 1_000_000);
        using var inner = new MemoryStream(data);
        using Stream stream = TestStreams.NonSeekable(inner);

        DetectionResult result = FormatDetector.Detect(stream);
        result.Replay?.Dispose();

        Assert.AreEqual(FormatDetector.MaxPrefixBytes, inner.Position);
        Assert.AreEqual(65_536, FormatDetector.MaxPrefixBytes);
    }

    [TestMethod]
    [Requirement("FR-PKG-401")]
    public void Detect_ClassifierSees_AtMost64KiBOfPrefix()
    {
        int seen = 0;
        var classifier = new StubClassifier(ContainerKind.Zip, context =>
        {
            seen = context.Prefix.Length;
            return null;
        });
        byte[] data = WithTail(s_zipSignature, 300_000);

        _ = FormatDetector.Detect(data, null, [classifier]);

        Assert.AreEqual(65_536, seen);
    }

    [TestMethod]
    [Requirement("FR-PKG-401")]
    public void Detect_SlowStream_StillFillsThePrefix()
    {
        byte[] data = WithTail(s_png, 200_000);
        using Stream stream = TestStreams.NonSeekable(TestStreams.Slow(new MemoryStream(data), 7));

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual("image/png", result.MediaType);
        using Stream replay = result.Replay!;
        using var copy = new MemoryStream();
        replay.CopyTo(copy);
        CollectionAssert.AreEqual(data, copy.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PKG-402")]
    public void Detect_SeekableStream_RestoresThePositionAndReturnsNoReplay()
    {
        byte[] data = [.. new byte[10], .. WithTail(s_png, 5000)];
        using var stream = new MemoryStream(data) { Position = 10 };

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual("image/png", result.MediaType, "detection starts at the current position");
        Assert.AreEqual(10, stream.Position);
        Assert.IsNull(result.Replay);
    }

    [TestMethod]
    [Requirement("FR-PKG-402")]
    public void Detect_SeekableStream_IsNotClosed()
    {
        using var stream = new MemoryStream(s_png);

        _ = FormatDetector.Detect(stream);

        Assert.IsTrue(stream.CanRead);
    }

    [TestMethod]
    [Requirement("FR-PKG-402")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(12)]
    [DataRow(4096)]
    [DataRow(65_535)]
    [DataRow(65_536)]
    [DataRow(65_537)]
    [DataRow(200_000)]
    public void Detect_NonSeekableStream_ReplaysEveryByte(int length)
    {
        byte[] data = WithTail(s_png, Math.Max(length, 12))[..length];
        using var inner = new MemoryStream(data);
        using Stream stream = TestStreams.NonSeekable(inner);

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.IsNotNull(result.Replay);
        using Stream replay = result.Replay;
        Assert.IsFalse(replay.CanSeek);
        Assert.IsTrue(replay.CanRead);
        using var copy = new MemoryStream();
        replay.CopyTo(copy);
        CollectionAssert.AreEqual(data, copy.ToArray());
        Assert.AreEqual(length, replay.Position);
    }

    [TestMethod]
    [Requirement("FR-PKG-402")]
    public async Task Detect_NonSeekableStream_ReplaysEveryByteAsynchronously()
    {
        byte[] data = WithTail(s_png, 150_000);
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(data));

        DetectionResult result = FormatDetector.Detect(stream);

        await using Stream replay = result.Replay!;
        using var copy = new MemoryStream();
        await replay.CopyToAsync(copy);
        CollectionAssert.AreEqual(data, copy.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PKG-402")]
    public void Detect_ClosingTheReplay_LeavesTheInputOpen()
    {
        using var inner = new MemoryStream(WithTail(s_png, 100));
        using Stream stream = TestStreams.NonSeekable(inner);

        DetectionResult result = FormatDetector.Detect(stream);
        result.Replay!.Dispose();

        Assert.IsTrue(inner.CanRead);
        Assert.IsTrue(stream.CanRead);
    }

    // ------------------------------------------------------------------ the extension rule

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_PptExtensionOnAPptx_ReportsPS0680AndTheContentWins()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(s_zipSignature);

        DetectionResult result = FormatDetector.Detect(stream, "C:\\decks\\Quarterly.PPT", scope, [ZipAs(DetectedFormat.Pptx, PresentationMain)]);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format);
        Assert.AreEqual(PresentationMain, result.MainPartContentType);
        Assert.IsTrue(HasCode(sink, "PS0680"));
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics.Single(static d => d.Code.Value == "PS0680").Severity);
        Assert.IsTrue(HasEvidence(result, ".ppt names Ppt but the content is Pptx"));
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_MatchingExtension_ReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(s_zipSignature);

        DetectionResult result = FormatDetector.Detect(stream, "deck.pptx", scope, [ZipAs(DetectedFormat.Pptx)]);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format);
        Assert.IsFalse(HasCode(sink, "PS0680"));
        Assert.IsFalse(HasEvidence(result, "content wins"));
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_ExtensionMismatchWithoutScope_IsRecordedInTheEvidence()
    {
        DetectionResult result = FormatDetector.Detect(s_zipSignature, "deck.odp", [ZipAs(DetectedFormat.Pptx)]);

        Assert.AreEqual(DetectedFormat.Pptx, result.Format);
        Assert.IsTrue(HasEvidence(result, ".odp names Odp but the content is Pptx"));
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    [DataRow("show.pps", DetectedFormat.Pps)]
    [DataRow("template.POT", DetectedFormat.Pot)]
    [DataRow("deck.ppt", DetectedFormat.Ppt)]
    [DataRow("deck.bin", DetectedFormat.Ppt)]
    [DataRow("deck", DetectedFormat.Ppt)]
    [DataRow(null, DetectedFormat.Ppt)]
    public void Detect_BinaryPowerPoint_ExtensionSeparatesPptPpsAndPotWithoutADiagnostic(string? fileName, DetectedFormat expected)
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(s_cfbSignature);

        DetectionResult result = FormatDetector.Detect(stream, fileName, scope, [CfbAs(DetectedFormat.Ppt)]);

        Assert.AreEqual(expected, result.Format);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_PpsExtensionOnPpt95_IsNotAMismatch()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(s_cfbSignature);

        DetectionResult result = FormatDetector.Detect(stream, "old.pps", scope, [CfbAs(DetectedFormat.Ppt95)]);

        Assert.AreEqual(DetectedFormat.Ppt95, result.Format);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    [DataRow("secret.pptx")]
    [DataRow("secret.xlsx")]
    [DataRow("secret.docx")]
    public void Detect_EncryptedOoxml_FitsTheExtensionOfAnOoxmlFile(string fileName)
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(s_cfbSignature);

        DetectionResult result = FormatDetector.Detect(stream, fileName, scope, [CfbAs(DetectedFormat.EncryptedOoxml, encrypted: true)]);

        Assert.AreEqual(DetectedFormat.EncryptedOoxml, result.Format);
        Assert.IsTrue(result.IsEncrypted);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_EncryptedOoxmlUnderAPptExtension_IsAMismatch()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(s_cfbSignature);

        _ = FormatDetector.Detect(stream, "secret.ppt", scope, [CfbAs(DetectedFormat.EncryptedOoxml, encrypted: true)]);

        Assert.IsTrue(HasCode(sink, "PS0680"));
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_UnknownContent_NeverContradictsAnExtension()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var stream = new MemoryStream(WithTail([0x01, 0x02, 0x03, 0x04, 0x05, 0x06], 200));

        DetectionResult result = FormatDetector.Detect(stream, "broken.pptx", scope);

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_ExtensionOfAnotherKind_IsNoOpinionAtAll()
    {
        // Detection has no view on what ".dat" or ".png" should hold; only the extensions of document formats are checked.
        DetectionResult result = FormatDetector.Detect(s_zipSignature, "archive.dat", [ZipAs(DetectedFormat.Pptx)]);

        Assert.IsFalse(HasEvidence(result, "content wins"));
    }

    [TestMethod]
    [Requirement("FR-PKG-409")]
    public void Detect_ExtensionRule_WorksForSpanAndStreamAlike()
    {
        using var stream = new MemoryStream(s_png);

        DetectionResult fromStream = FormatDetector.Detect(stream, "picture.pdf");
        DetectionResult fromSpan = FormatDetector.Detect(s_png, "picture.pdf");

        Assert.AreEqual(DetectedFormat.Image, fromStream.Format);
        Assert.IsTrue(HasEvidence(fromStream, ".pdf names Pdf but the content is Image"));
        CollectionAssert.AreEqual(fromSpan.Evidence.ToList(), fromStream.Evidence.ToList());
    }

    [TestMethod]
    [DataRow("a.PPTX", "pptx")]
    [DataRow("dir.d\\file", "")]
    [DataRow("dir.d/file", "")]
    [DataRow("C:\\x\\y.pps", "pps")]
    [DataRow("file.", "")]
    [DataRow(".ppt", "ppt")]
    [DataRow("noextension", "")]
    [DataRow("", "")]
    [DataRow(null, "")]
    [DataRow("a.b.potx", "potx")]
    [DataRow("a.verylongextension", "")]
    public void GetExtension_FileNameOrPath_IsLowerCaseWithoutDotOrEmpty(string? fileName, string expected)
    {
        Assert.AreEqual(expected, FormatDetector.GetExtension(fileName));
    }

    // ------------------------------------------------------------------ the replay stream

    [TestMethod]
    [Requirement("FR-PKG-402")]
    public void ReplayStream_ReturnsTheHeadThenTheInnerStream()
    {
        using var inner = new MemoryStream([4, 5, 6, 7]);
        using var replay = new ReplayStream([1, 2, 3, 99, 99], 3, inner, pooled: false);

        byte[] buffer = new byte[2];
        Assert.AreEqual(2, replay.Read(buffer, 0, 2));
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, buffer);
        Assert.AreEqual(1, replay.Read(buffer, 0, 2), "a read does not span the head and the inner stream");
        Assert.AreEqual(3, buffer[0]);
        Assert.AreEqual(2, replay.Read(buffer, 0, 2));
        CollectionAssert.AreEqual(new byte[] { 4, 5 }, buffer);
        Assert.AreEqual(5, replay.Position);
        Assert.AreEqual(2, replay.Read(buffer, 0, 2));
        Assert.AreEqual(0, replay.Read(buffer, 0, 2));
        Assert.AreEqual(7, replay.Position);
    }

    [TestMethod]
    public void ReplayStream_IsForwardOnlyAndReadOnly()
    {
        using var replay = new ReplayStream([1], 1, new MemoryStream(), pooled: false);

        Assert.IsFalse(replay.CanSeek);
        Assert.IsFalse(replay.CanWrite);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = replay.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => replay.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => replay.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => replay.SetLength(0));
        Assert.ThrowsExactly<NotSupportedException>(() => replay.Write([1], 0, 1));
        replay.Flush();
    }

    [TestMethod]
    public void ReplayStream_AfterDispose_CannotBeRead()
    {
        using var inner = new MemoryStream([1, 2, 3]);
        var replay = new ReplayStream([1], 1, inner, pooled: false);

        replay.Dispose();

        Assert.IsFalse(replay.CanRead);
        Assert.ThrowsExactly<ObjectDisposedException>(() => replay.ReadByte());
        Assert.IsTrue(inner.CanRead);
    }

    [TestMethod]
    public void ReplayStream_EmptyBuffer_ReadsNothingAndKeepsTheBytes()
    {
        using var replay = new ReplayStream([1, 2], 2, new MemoryStream([3]), pooled: false);

        Assert.AreEqual(0, replay.Read(Span<byte>.Empty));
        Assert.AreEqual(1, replay.ReadByte());
    }

    [TestMethod]
    public void ReplayStream_InvalidArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ReplayStream(null!, 0, new MemoryStream(), false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ReplayStream([], 0, null!, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ReplayStream([1], 2, new MemoryStream(), false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ReplayStream([1], -1, new MemoryStream(), false));
    }

    private sealed class StubClassifier : IContainerClassifier
    {
        private readonly Func<DetectionContext, DetectionResult?> _classify;

        internal StubClassifier(ContainerKind container, Func<DetectionContext, DetectionResult?> classify)
        {
            Container = container;
            _classify = classify;
        }

        public ContainerKind Container { get; }

        public DetectionResult? Classify(DetectionContext context)
        {
            return _classify(context);
        }
    }

    private sealed class WriteOnlyStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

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
            throw new NotSupportedException();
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
        }
    }
}
