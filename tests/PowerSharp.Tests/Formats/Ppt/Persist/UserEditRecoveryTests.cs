// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Persist;

/// <summary>
/// Tests of <see cref="UserEditRecovery"/> (T22.02.04, FR-PPT-026): the scan of the <c>PowerPoint Document</c> stream for the newest
/// <c>UserEditAtom</c> when the <c>Current User</c> stream is missing or leads nowhere. The streams are synthetic and are written record by
/// record by <see cref="StreamBuilder"/>, which returns the offset of every record it writes; the expected offsets are those positions,
/// worked out by the builder and never by the code under test. The corpus of the task text does not exist yet, so "the intact load" is the
/// directory that <see cref="PersistDirectory.TryBuild"/> builds from the <c>Current User</c> offset of the same stream.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-026")]
public sealed class UserEditRecoveryTests
{
    private const ushort DocumentType = 0x03E8;
    private const ushort SlideType = 0x03EE;
    private const ushort NotesType = 0x03F0;
    private const ushort MainMasterType = 0x03F8;
    private const ushort UserEditType = 0x0FF5;
    private const ushort PersistDirectoryType = 0x1772;

    private static readonly string[] s_ps2201 = ["PS2201"];
    private static readonly string[] s_ps2202 = ["PS2202"];

    /// <summary>Writes a <c>PowerPoint Document</c> stream record by record; every method returns the offset of the record it wrote.</summary>
    private sealed class StreamBuilder
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public int Record(ushort type, byte version, ushort instance, byte[] body, uint? recLen = null)
        {
            int at = Position;
            byte[] header = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)(version | (instance << 4)));
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), recLen ?? (uint)body.Length);
            _bytes.AddRange(header);
            _bytes.AddRange(body);
            return at;
        }

        // An empty container stands for a persist object: only its header is looked at by the directory.
        public int Container(ushort type)
        {
            return Record(type, 0xF, 0, []);
        }

        public int Bytes(params byte[] bytes)
        {
            int at = Position;
            _bytes.AddRange(bytes);
            return at;
        }

        public int Directory(params (uint PersistId, int[] Offsets)[] entries)
        {
            var body = new List<byte>();
            foreach ((uint persistId, int[] offsets) in entries)
            {
                body.AddRange(UInt32(persistId | ((uint)offsets.Length << 20)));
                foreach (int offset in offsets)
                {
                    body.AddRange(UInt32((uint)offset));
                }
            }

            return Record(PersistDirectoryType, 0, 0, [.. body]);
        }

        public int UserEdit(int offsetLastEdit, int offsetPersistDirectory, uint docPersistIdRef = 1, uint? encryptSession = null, uint persistIdSeed = 10)
        {
            return Record(UserEditType, 0, 0, UserEditBody(offsetLastEdit, offsetPersistDirectory, docPersistIdRef, encryptSession, persistIdSeed));
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }

        public static byte[] UserEditBody(int offsetLastEdit, int offsetPersistDirectory, uint docPersistIdRef, uint? encryptSession, uint persistIdSeed)
        {
            byte[] body = new byte[encryptSession is null ? 0x1C : 0x20];
            Span<byte> span = body;
            BinaryPrimitives.WriteUInt32LittleEndian(span, 0x100);
            span[7] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)offsetLastEdit);
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], docPersistIdRef);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], persistIdSeed);
            BinaryPrimitives.WriteUInt16LittleEndian(span[24..], 1);
            if (encryptSession is uint session)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[28..], session);
            }

            return body;
        }

        private static byte[] UInt32(uint value)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            return bytes;
        }
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(byte[] memory, long runningIndex)
        {
            Memory = memory;
            RunningIndex = runningIndex;
        }

        public Segment Append(byte[] memory)
        {
            var next = new Segment(memory, RunningIndex + Memory.Length);
            Next = next;
            return next;
        }
    }

    // The stream of three saves. Save 1 stores the document (1), a slide (2) and a master (4); save 2 replaces the slide; save 3 replaces it
    // again and adds notes (3).
    private sealed record ThreeEdits(byte[] Stream, int Document, int SlideA, int Master, int SlideB, int SlideC, int Notes, int Edit1, int Edit2, int Edit3);

    private static ThreeEdits BuildThreeEdits()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slideA = b.Container(SlideType);
        int master = b.Container(MainMasterType);
        int directory1 = b.Directory((1, [document]), (2, [slideA]), (4, [master]));
        int edit1 = b.UserEdit(0, directory1, persistIdSeed: 4);

        int slideB = b.Container(SlideType);
        int directory2 = b.Directory((2, [slideB]));
        int edit2 = b.UserEdit(edit1, directory2, persistIdSeed: 4);

        int slideC = b.Container(SlideType);
        int notes = b.Container(NotesType);
        int directory3 = b.Directory((2, [slideC, notes]));
        int edit3 = b.UserEdit(edit2, directory3, persistIdSeed: 5);
        return new ThreeEdits(b.ToArray(), document, slideA, master, slideB, slideC, notes, edit1, edit2, edit3);
    }

    private static CurrentUserAtom CurrentUser(long offset, bool encrypted = false)
    {
        return new CurrentUserAtom(
            encrypted ? CurrentUserAtom.EncryptedHeaderToken : CurrentUserAtom.PlainHeaderToken,
            (uint)offset,
            string.Empty,
            null,
            CurrentUserAtom.ExpectedDocFinalVersion,
            CurrentUserAtom.ExpectedMajorVersion,
            CurrentUserAtom.ExpectedMinorVersion,
            8);
    }

    private sealed class Run
    {
        public Run(
            ReadOnlySequence<byte> stream,
            CurrentUserAtom? currentUser,
            bool recover = true,
            PptLimits? limits = null,
            CancellationToken cancellationToken = default)
        {
            Sink = new CollectingDiagnosticsSink();
            var reporter = new DiagnosticsReporter(Sink);
            try
            {
                Directory = UserEditRecovery.Open(stream, currentUser, recover, reporter, limits, cancellationToken);
            }
            catch (CorruptDocumentException exception)
            {
                Failure = exception;
            }
        }

        public Run(byte[] stream, CurrentUserAtom? currentUser, bool recover = true, PptLimits? limits = null, CancellationToken cancellationToken = default)
            : this(new ReadOnlySequence<byte>(stream), currentUser, recover, limits, cancellationToken)
        {
        }

        public CollectingDiagnosticsSink Sink { get; }

        public PersistDirectory? Directory { get; }

        public CorruptDocumentException? Failure { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public long OffsetOf(uint persistId)
        {
            Assert.IsTrue(Directory!.TryGetOffset(persistId, out long offset), $"persist id {persistId}");
            return offset;
        }
    }

    // The directory that a regular load builds from the offset the Current User stream states.
    private static PersistDirectory Intact(ThreeEdits file)
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var reader = new RecordReader(new ReadOnlySequence<byte>(file.Stream), reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(PersistDirectory.TryBuild(reader, file.Edit3, false, reporter, null, CancellationToken.None, out PersistDirectory? directory, out _));
        return directory;
    }

    private static void AssertSameDirectory(PersistDirectory expected, PersistDirectory actual)
    {
        CollectionAssert.AreEqual(expected.PersistIds.ToArray(), actual.PersistIds.ToArray());
        foreach (uint id in expected.PersistIds)
        {
            Assert.IsTrue(expected.TryGetOffset(id, out long expectedOffset));
            Assert.IsTrue(actual.TryGetOffset(id, out long actualOffset));
            Assert.AreEqual(expectedOffset, actualOffset, $"persist id {id}");
        }

        Assert.AreEqual(expected.CurrentEdit, actual.CurrentEdit);
        Assert.AreEqual(expected.UserEditCount, actual.UserEditCount);
        Assert.AreEqual(expected.DocumentPersistId, actual.DocumentPersistId);
        Assert.AreEqual(expected.DocumentOffset, actual.DocumentOffset);
        Assert.AreEqual(expected.IsEncrypted, actual.IsEncrypted);
    }

    // ------------------------------------------------------------------ Current User present and usable

    [TestMethod]
    public void Open_UsableCurrentUser_BuildsTheDirectoryWithoutScanning()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, CurrentUser(file.Edit3), recover: false);

        Assert.IsNull(run.Failure);
        AssertSameDirectory(Intact(file), run.Directory!);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void Open_UsableCurrentUserThatNamesAnOlderEdit_IsTrustedAndNotReplacedByTheNewest()
    {
        // The Current User stream wins over the scan: it names edit 2, so the notes of edit 3 are not in the directory.
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, CurrentUser(file.Edit2));

        Assert.AreEqual(file.SlideB, run.OffsetOf(2));
        Assert.IsFalse(run.Directory!.TryGetOffset(3, out _));
        Assert.AreEqual(0, run.Sink.Count);
    }

    // ------------------------------------------------------------------ the scan

    [TestMethod]
    public void Open_MissingCurrentUser_RecoversTheNewestEditAndReportsPS2201()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, null);

        Assert.IsNull(run.Failure);
        AssertSameDirectory(Intact(file), run.Directory!);
        Assert.AreEqual(file.Edit3, run.Directory!.CurrentEdit.Offset);
        Assert.AreEqual(file.SlideC, run.OffsetOf(2));
        Assert.AreEqual(file.Notes, run.OffsetOf(3));
        Assert.AreEqual(file.Master, run.OffsetOf(4));
        CollectionAssert.AreEqual(s_ps2201, run.Codes);
        Diagnostic report = run.Sink.Diagnostics[0];
        Assert.AreEqual(DiagnosticSeverity.Warning, report.Severity);
        Assert.AreEqual(PptStreamSet.PowerPointDocumentName, report.Location!.PartName);
        Assert.AreEqual(file.Edit3, report.Location.ByteOffset);
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(-1L)]
    [DataRow(0x7FFF_0000L)]
    public void Open_CurrentUserWithAnOffsetThatLeadsNowhere_RecoversWithPS2201(long offset)
    {
        // FR-PPT-026: "or its offset is invalid". The offset is not a header, is outside the stream, or is 0.
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, CurrentUser(offset));

        Assert.IsNull(run.Failure);
        AssertSameDirectory(Intact(file), run.Directory!);
        CollectionAssert.AreEqual(s_ps2201, run.Codes);
    }

    [TestMethod]
    public void Open_CurrentUserWithAnOffsetAtAnotherRecord_RecoversWithPS2201()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, CurrentUser(file.SlideA));

        Assert.IsNull(run.Failure);
        AssertSameDirectory(Intact(file), run.Directory!);
        CollectionAssert.AreEqual(s_ps2201, run.Codes);
    }

    [TestMethod]
    public void Open_CurrentUserNamingAnEditWhoseDocumentIsMissing_RecoversFromTheNextEditDown()
    {
        // Edit 3 has docPersistIdRef 9, which no directory holds. Its own candidate fails the same way, so the scan goes on to edit 2, which
        // resolves the document through the entry of edit 1.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slideA = b.Container(SlideType);
        int edit1 = b.UserEdit(0, b.Directory((1, [document]), (2, [slideA])));
        int slideB = b.Container(SlideType);
        int edit2 = b.UserEdit(edit1, b.Directory((2, [slideB])));
        int edit3 = b.UserEdit(edit2, b.Directory((3, [slideA])), docPersistIdRef: 9);

        var run = new Run(b.ToArray(), CurrentUser(edit3));

        Assert.IsNull(run.Failure);
        Assert.AreEqual(edit2, run.Directory!.CurrentEdit.Offset);
        Assert.AreEqual(slideB, run.OffsetOf(2));
        Assert.AreEqual(document, run.Directory.DocumentOffset);
        Assert.IsFalse(run.Directory.TryGetOffset(3, out _));
        Assert.AreEqual("PS2201", run.Sink.Diagnostics[^1].Code.Value);
        Assert.AreEqual(edit2, run.Sink.Diagnostics[^1].Location!.ByteOffset);
    }

    [TestMethod]
    public void Open_NewestEditWithoutAUsableDirectory_TakesTheHighestEditThatValidates()
    {
        // FR-PPT-026: "the one at the highest offset" whose persist directory validates. Edit 3 points at nothing, so edit 2 is used.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slideA = b.Container(SlideType);
        int edit1 = b.UserEdit(0, b.Directory((1, [document]), (2, [slideA])));
        int slideB = b.Container(SlideType);
        int edit2 = b.UserEdit(edit1, b.Directory((2, [slideB])));
        _ = b.UserEdit(edit2, 0x7FFF_0000);

        var run = new Run(b.ToArray(), null);

        Assert.IsNull(run.Failure);
        Assert.AreEqual(edit2, run.Directory!.CurrentEdit.Offset);
        Assert.AreEqual(slideB, run.OffsetOf(2));
        Assert.AreEqual(2, run.Directory.UserEditCount);
        CollectionAssert.AreEqual(s_ps2201, run.Codes);
        Assert.AreEqual(edit2, run.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void Open_DecoyEditInsideAPayload_IsSkippedWithoutDiagnosticsOfItsOwn()
    {
        // The highest candidate is the bytes of a UserEditAtom inside a record body, with a recLen of 0x1C, a directory offset that is no
        // directory and a version that would raise PS2206 if the failed trial were reported. The real edit at the lower offset wins, and
        // the only diagnostic is PS2201.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int edit = b.UserEdit(0, b.Directory((1, [document])));
        byte[] decoy = [.. new byte[3], 0x00, 0x00, 0xF5, 0x0F, 0x1C, 0x00, 0x00, 0x00, .. StreamBuilder.UserEditBody(0, 0, 1, null, 1)];
        decoy[15] = 9; // version 9 at body offset 4 of the decoy atom, whose header starts at byte 3
        _ = b.Record(0x1234, 0, 0, decoy);
        byte[] stream = b.ToArray();

        var run = new Run(stream, null);

        Assert.IsNull(run.Failure);
        Assert.AreEqual(edit, run.Directory!.CurrentEdit.Offset);
        CollectionAssert.AreEqual(s_ps2201, run.Codes);
    }

    [TestMethod]
    public void Open_EditsWithRecLen0x20_AreCandidatesAndMarkTheFileEncrypted()
    {
        // An encrypted file: both edits carry encryptSessionPersistIdRef (recLen 0x20), and the headers of the persist objects are
        // encrypted, so the document offset points at bytes that are no record header. No Current User stream tells the token.
        var b = new StreamBuilder();
        int document = b.Bytes(0xA1, 0xB2, 0xC3, 0xD4, 0xE5, 0xF6, 0x07, 0x18);
        int session = b.Container(0x2F02);
        int edit1 = b.UserEdit(0, b.Directory((1, [document]), (2, [session])), encryptSession: 2);
        int edit2 = b.UserEdit(edit1, b.Directory((3, [session])), encryptSession: 2);

        var run = new Run(b.ToArray(), null);

        Assert.IsNull(run.Failure);
        Assert.AreEqual(edit2, run.Directory!.CurrentEdit.Offset);
        Assert.IsTrue(run.Directory.IsEncrypted);
        Assert.AreEqual(2u, run.Directory.CurrentEdit.EncryptSessionPersistIdRef);
        Assert.AreEqual(document, run.Directory.DocumentOffset);
        Assert.AreEqual(2, run.Directory.UserEditCount);
    }

    [TestMethod]
    public void Open_EncryptedCurrentUserWithABadOffset_ScansAsAnEncryptedFile()
    {
        var b = new StreamBuilder();
        int document = b.Bytes(0xA1, 0xB2, 0xC3, 0xD4, 0xE5, 0xF6, 0x07, 0x18);
        _ = b.UserEdit(0, b.Directory((1, [document])));

        var run = new Run(b.ToArray(), CurrentUser(3, encrypted: true));

        Assert.IsNull(run.Failure);
        Assert.IsTrue(run.Directory!.IsEncrypted);
        Assert.AreEqual(document, run.Directory.DocumentOffset);
    }

    [TestMethod]
    [DataRow(0x18u)]
    [DataRow(0x24u)]
    [DataRow(0u)]
    public void Open_RecordsOfTypeUserEditWithAnotherRecLen_AreNoCandidates(uint recLen)
    {
        // FR-PPT-026 names recLen 0x1C and 0x20 only.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int directory = b.Directory((1, [document]));
        _ = b.Record(UserEditType, 0, 0, [.. StreamBuilder.UserEditBody(0, directory, 1, null, 1), .. new byte[8]], recLen: recLen);

        var run = new Run(b.ToArray(), null);

        Assert.IsNotNull(run.Failure);
    }

    [TestMethod]
    public void Open_CandidateWhoseRecordRunsPastTheEndOfTheStream_IsNoCandidate()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int directory = b.Directory((1, [document]));
        _ = b.Record(UserEditType, 0, 0, StreamBuilder.UserEditBody(0, directory, 1, null, 1)[..0x1B], recLen: 0x1C);

        var run = new Run(b.ToArray(), null);

        Assert.IsNotNull(run.Failure);
    }

    [TestMethod]
    public void Open_PatternAtTheStartOfTheStream_IsNoCandidate()
    {
        // The header would start 2 bytes before the stream; nothing may be read there.
        byte[] stream = [0xF5, 0x0F, 0x1C, 0x00, 0x00, 0x00, .. new byte[0x1C]];

        var run = new Run(stream, null);

        Assert.IsNotNull(run.Failure);
    }

    [TestMethod]
    public void Open_PatternAcrossASegmentBoundary_IsFound()
    {
        // The two type bytes and the first bytes of recLen lie in different segments; the scan must not miss the candidate.
        ThreeEdits file = BuildThreeEdits();
        for (int split = file.Edit3 + 1; split <= file.Edit3 + 12; split++)
        {
            byte[] first = file.Stream[..split];
            byte[] second = file.Stream[split..];
            var head = new Segment(first, 0);
            Segment tail = head.Append(second);
            var sequence = new ReadOnlySequence<byte>(head, 0, tail, second.Length);

            var run = new Run(sequence, null);

            Assert.IsNull(run.Failure, $"split at {split}");
            Assert.AreEqual(file.Edit3, run.Directory!.CurrentEdit.Offset, $"split at {split}");
            AssertSameDirectory(Intact(file), run.Directory);
        }
    }

    // ------------------------------------------------------------------ failure

    [TestMethod]
    public void Open_MissingCurrentUserWithRecoveryOff_ThrowsCorruptDocument()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, null, recover: false);

        Assert.IsNull(run.Directory);
        Assert.IsNotNull(run.Failure);
        Assert.AreEqual("PS2201", run.Failure.Code.Value);
        Assert.AreEqual(PptStreamSet.PowerPointDocumentName, run.Failure.PartName);
        Assert.Contains("Current User", run.Failure.Reason);
        Assert.Contains("off", run.Failure.Reason);

        // The failure is reported before it is thrown, as an error.
        Assert.AreEqual(1, run.Sink.Count);
        Diagnostic reported = run.Sink.Diagnostics[0];
        Assert.AreEqual("PS2201", reported.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
    }

    [TestMethod]
    public void Open_CurrentUserWithABadOffsetAndRecoveryOff_ThrowsCorruptDocumentAndDoesNotScan()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, CurrentUser(file.SlideA), recover: false);

        Assert.IsNull(run.Directory);
        Assert.IsNotNull(run.Failure);
        Assert.AreEqual("PS2201", run.Failure.Code.Value);
        Assert.IsFalse(run.Codes.Any(static code => code != "PS2201"), string.Join(",", run.Codes));
        Assert.AreEqual(DiagnosticSeverity.Error, run.Sink.Diagnostics[^1].Severity);
    }

    [TestMethod]
    public void Open_NoCandidateValidates_ThrowsCorruptDocumentWithoutAnyOtherDiagnostic()
    {
        // Two edits that look right but whose directories point nowhere: the scan finds nothing and the failed trials stay silent.
        var b = new StreamBuilder();
        _ = b.Container(DocumentType);
        int edit1 = b.UserEdit(0, 0x7FFF_0000);
        _ = b.UserEdit(edit1, 0x7FFF_0004);

        var run = new Run(b.ToArray(), null);

        Assert.IsNull(run.Directory);
        Assert.IsNotNull(run.Failure);
        Assert.Contains("no user edit", run.Failure.Reason);
        CollectionAssert.AreEqual(s_ps2201, run.Codes);
        Assert.AreEqual(DiagnosticSeverity.Error, run.Sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Open_EmptyStream_ThrowsCorruptDocument()
    {
        var run = new Run(Array.Empty<byte>(), null);

        Assert.IsNotNull(run.Failure);
        Assert.IsNull(run.Directory);
    }

    [TestMethod]
    public void Open_FuzzedStreams_YieldNoFalseCandidate()
    {
        // 200 deterministic pseudo-random streams, a third of them seeded with candidate headers (the type, a valid recLen and a body of
        // random bytes). A candidate is a false one unless its directory resolves a DocumentContainer, which random bytes do not do.
        var random = new Random(220204);
        for (int round = 0; round < 200; round++)
        {
            byte[] stream = new byte[random.Next(0, 4096)];
            random.NextBytes(stream);
            if (round % 3 == 0)
            {
                for (int at = 0; at + 40 <= stream.Length; at += random.Next(8, 300))
                {
                    stream[at + 2] = 0xF5;
                    stream[at + 3] = 0x0F;
                    stream[at + 4] = (byte)(random.Next(2) == 0 ? 0x1C : 0x20);
                    stream[at + 5] = 0;
                    stream[at + 6] = 0;
                    stream[at + 7] = 0;
                }
            }

            var sink = new CollectingDiagnosticsSink();
            bool found = UserEditRecovery.TryRecover(
                new ReadOnlySequence<byte>(stream),
                false,
                -1,
                new DiagnosticsReporter(sink),
                null,
                CancellationToken.None,
                out PersistDirectory? directory);

            Assert.IsFalse(found, $"round {round}");
            Assert.IsNull(directory);
            Assert.AreEqual(0, sink.Count, $"round {round}");
        }
    }

    [TestMethod]
    public void TryRecover_MoreCandidatesThanTheEditLimit_TriesTheHighestOnesAndReportsPS2202()
    {
        // Three candidates and a limit of two: the lowest (the only valid one) is left out, so the scan fails and says why.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int edit1 = b.UserEdit(0, b.Directory((1, [document])));
        int edit2 = b.UserEdit(0, 0x7FFF_0000);
        _ = b.UserEdit(0, 0x7FFF_0004);
        var sink = new CollectingDiagnosticsSink();

        bool found = UserEditRecovery.TryRecover(
            new ReadOnlySequence<byte>(b.ToArray()),
            false,
            -1,
            new DiagnosticsReporter(sink),
            PptLimits.Default with { MaxUserEdits = 2 },
            CancellationToken.None,
            out PersistDirectory? directory);

        Assert.IsFalse(found);
        Assert.IsNull(directory);
        CollectionAssert.AreEqual(s_ps2202, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        Assert.AreEqual(edit2, sink.Diagnostics[0].Location!.ByteOffset);
        Assert.AreNotEqual(edit1, sink.Diagnostics[0].Location!.ByteOffset);

        // With room for three candidates the same stream recovers edit 1.
        var wide = new CollectingDiagnosticsSink();
        Assert.IsTrue(UserEditRecovery.TryRecover(
            new ReadOnlySequence<byte>(b.ToArray()),
            false,
            -1,
            new DiagnosticsReporter(wide),
            PptLimits.Default with { MaxUserEdits = 3 },
            CancellationToken.None,
            out PersistDirectory? recovered));
        Assert.AreEqual(edit1, recovered.CurrentEdit.Offset);
        CollectionAssert.AreEqual(s_ps2201, wide.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void TryRecover_SkipOffset_IsNotACandidate()
    {
        ThreeEdits file = BuildThreeEdits();

        Assert.IsTrue(UserEditRecovery.TryRecover(
            new ReadOnlySequence<byte>(file.Stream),
            false,
            file.Edit3,
            new DiagnosticsReporter(new CollectingDiagnosticsSink()),
            null,
            CancellationToken.None,
            out PersistDirectory? directory));
        Assert.AreEqual(file.Edit2, directory.CurrentEdit.Offset);
    }

    [TestMethod]
    public void TryRecover_LimitExceededByACandidate_IsRaisedOnTheReporterOfTheLoad()
    {
        // The edit's directory holds 3 identifiers and the limit is 2: the trial reporter must not swallow the failure.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slide = b.Container(SlideType);
        _ = b.UserEdit(0, b.Directory((1, [document, slide, slide])));
        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => UserEditRecovery.TryRecover(
            new ReadOnlySequence<byte>(b.ToArray()),
            false,
            -1,
            new DiagnosticsReporter(sink),
            PptLimits.Default with { MaxPersistObjects = 2 },
            CancellationToken.None,
            out _));

        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS0511"));
    }

    [TestMethod]
    public void Open_CanceledToken_ThrowsOperationCanceled()
    {
        ThreeEdits file = BuildThreeEdits();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<OperationCanceledException>(() => UserEditRecovery.Open(new ReadOnlySequence<byte>(file.Stream), null, true, reporter, null, cancellation.Token));
    }

    [TestMethod]
    public void Open_NullReporter_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UserEditRecovery.Open(ReadOnlySequence<byte>.Empty, null, true, null!, null, CancellationToken.None));
    }

    [TestMethod]
    public void Open_InvalidLimits_Throw()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentException>(() => UserEditRecovery.Open(ReadOnlySequence<byte>.Empty, null, true, reporter, PptLimits.Default with { MaxUserEdits = 0 }, CancellationToken.None));
    }
}
