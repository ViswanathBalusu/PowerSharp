// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="PersistWriter"/> (T22.18.02, FR-PPT-311, FR-PPT-312, FR-PPT-314, SR-PPT-009): the allocation order of the persist
/// identifiers, the exact bytes of the persist directory, the user edit and the <c>Current User</c> stream (laid out by hand from
/// [MS-PPT] 2.3.2, 2.4.14 and 2.4.15), the runs of at most 4095 entries for thousands of objects, the identical output of two runs, the
/// source of the user name and the 32-bit bound of every offset. The expected bytes and the directory decoder in the tests are written
/// independently of the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-311")]
[Requirement("FR-PPT-312")]
[Requirement("FR-PPT-314")]
public sealed class PersistWriterTests
{
    private const long IntMax = int.MaxValue;
    private const ushort SlideType = 0x03EE;

    private sealed class Run
    {
        public Run(PptLimits? limits = null, Stream? destination = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Destination = destination ?? new MemoryStream();
            var reporter = new DiagnosticsReporter(Sink);
            Records = new RecordWriter(Destination, reporter, limits: limits);
            Persist = new PersistWriter(Records, reporter, limits);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public Stream Destination { get; }

        public RecordWriter Records { get; }

        public PersistWriter Persist { get; }

        public byte[] Bytes => ((MemoryStream)Destination).ToArray();

        // Allocates the identifier for the kind and writes an 8-byte empty record as its persist object.
        public uint Add(PersistObjectKind kind)
        {
            uint id = Persist.Allocate(kind);
            return id;
        }

        public void WriteEmptyObject(uint id)
        {
            _ = Persist.BeginObject(id);
            Records.WriteAtom(SlideType, []);
        }
    }

    // A seekable blob that keeps only its length and the first bytes, so that persist objects of 2 GiB can be written without memory.
    private sealed class DiscardingBlob : Stream
    {
        private long _position;

        public override bool CanRead => false;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => Written;

        public long Written { get; private set; }

        public override long Position
        {
            get => _position;
            set => _position = value;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _position += buffer.Length;
            Written = Math.Max(Written, _position);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            _position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                _ => throw new NotSupportedException(),
            };
            return _position;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }

    private static void WriteBigObject(Run run, uint id, long totalBytes)
    {
        _ = run.Persist.BeginObject(id);
        run.Records.BeginAtom(SlideType);
        byte[] chunk = new byte[1 << 20];
        long left = totalBytes - RecordHeader.Size;
        while (left > 0)
        {
            int part = (int)Math.Min(left, chunk.Length);
            run.Records.Write(chunk.AsSpan(0, part));
            left -= part;
        }

        run.Records.EndAtom();
    }

    // Writes a document container and (count - 1) empty slide records, then the directory and the user edit; returns the stream.
    private static (byte[] Bytes, PersistWriteResult Result) WriteObjects(int count)
    {
        var run = new Run();
        if (count >= 2)
        {
            _ = run.Add(PersistObjectKind.Master);
        }

        for (int i = 3; i <= count; i++)
        {
            _ = run.Add(PersistObjectKind.Slide);
        }

        for (uint id = 1; id <= (uint)count; id++)
        {
            run.WriteEmptyObject(id);
        }

        PersistWriteResult result = run.Persist.Complete(256, 1);
        return (run.Bytes, result);
    }

    // The persist directory as the reader of [MS-PPT] 2.4.15 reads it: groups of (persistId low 20 bits, cPersist high 12 bits), then offsets.
    private static List<(uint Id, uint Count)> DecodeDirectory(byte[] bytes, uint offset, Dictionary<uint, uint> map)
    {
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)offset + 4));
        Assert.AreEqual((ushort)0x1772, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)offset + 2)));
        var groups = new List<(uint, uint)>();
        int cursor = (int)offset + 8;
        int end = cursor + (int)length;
        while (cursor < end)
        {
            uint packed = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(cursor));
            cursor += 4;
            uint id = packed & 0xFFFFF;
            uint count = packed >> 20;
            groups.Add((id, count));
            for (uint i = 0; i < count; i++)
            {
                map[id + i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(cursor));
                cursor += 4;
            }
        }

        Assert.AreEqual(end, cursor);
        return groups;
    }

    // ---- Identifier allocation (FR-PPT-312) ----

    [TestMethod]
    public void Allocate_FollowsTheOrderOfFr312()
    {
        var run = new Run();

        // The document container is 1; masters 2 and 3; notes master 4; handout master 5; slides 6 to 8; notes 9 and 10;
        // external object storages 11 and 12; VBA storage 13; encryption session 14.
        uint[] ids =
        [
            run.Persist.Allocate(PersistObjectKind.Master),
            run.Persist.Allocate(PersistObjectKind.Master),
            run.Persist.Allocate(PersistObjectKind.NotesMaster),
            run.Persist.Allocate(PersistObjectKind.HandoutMaster),
            run.Persist.Allocate(PersistObjectKind.Slide),
            run.Persist.Allocate(PersistObjectKind.Slide),
            run.Persist.Allocate(PersistObjectKind.Slide),
            run.Persist.Allocate(PersistObjectKind.Notes),
            run.Persist.Allocate(PersistObjectKind.Notes),
            run.Persist.Allocate(PersistObjectKind.ExternalObjectStorage),
            run.Persist.Allocate(PersistObjectKind.ExternalObjectStorage),
            run.Persist.Allocate(PersistObjectKind.VbaStorage),
            run.Persist.Allocate(PersistObjectKind.EncryptionSession),
        ];

        Assert.AreEqual(1u, PersistWriter.DocumentPersistId);
        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 }, ids);
        Assert.AreEqual(14, run.Persist.AllocatedCount);
    }

    [TestMethod]
    public void Allocate_SameCallsTwice_GiveTheSameIdentifiers()
    {
        CollectionAssert.AreEqual(Sequence(new Run()), Sequence(new Run()));

        static uint[] Sequence(Run run)
        {
            return
            [
                run.Persist.Allocate(PersistObjectKind.Master),
                run.Persist.Allocate(PersistObjectKind.Slide),
                run.Persist.Allocate(PersistObjectKind.Slide),
                run.Persist.Allocate(PersistObjectKind.Notes),
            ];
        }
    }

    [TestMethod]
    public void Allocate_AKindBeforeOneAlreadyAllocated_Throws()
    {
        var run = new Run();
        _ = run.Persist.Allocate(PersistObjectKind.Slide);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Allocate(PersistObjectKind.Master));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Allocate(PersistObjectKind.NotesMaster));
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(7)]
    [DataRow(8)]
    public void Allocate_ASingleInstanceKindTwice_Throws(int value)
    {
        var kind = (PersistObjectKind)value;
        var run = new Run();
        _ = run.Persist.Allocate(kind);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Allocate(kind));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    public void Allocate_AMultiInstanceKindTwice_Succeeds(int value)
    {
        var kind = (PersistObjectKind)value;
        var run = new Run();

        Assert.AreEqual(2u, run.Persist.Allocate(kind));
        Assert.AreEqual(3u, run.Persist.Allocate(kind));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(9)]
    public void Allocate_AnUndefinedKind_Throws(int kind)
    {
        var run = new Run();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Persist.Allocate((PersistObjectKind)kind));
    }

    [TestMethod]
    public void Allocate_PastMaxPersistObjects_FailsNamingTheLimit()
    {
        var run = new Run(PptLimits.Default with { MaxPersistObjects = 3 });
        _ = run.Persist.Allocate(PersistObjectKind.Slide);
        _ = run.Persist.Allocate(PersistObjectKind.Slide);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Persist.Allocate(PersistObjectKind.Slide));

        Assert.AreEqual("MaxPersistObjects", exception.LimitId.Name);
        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);
        Assert.AreEqual("PS0511", run.Sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Allocate_ALimitAboveTheTwentyBitIdentifier_IsClampedToIt()
    {
        var run = new Run(PptLimits.Default with { MaxPersistObjects = int.MaxValue });
        for (int i = 2; i <= 1_048_575; i++)
        {
            _ = run.Persist.Allocate(PersistObjectKind.Slide);
        }

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Persist.Allocate(PersistObjectKind.Slide));

        Assert.AreEqual(1_048_575, exception.ConfiguredValue);
        Assert.AreEqual(1_048_576, exception.ObservedValue);
    }

    // ---- The bytes of the directory, the user edit and the Current User stream ----

    [TestMethod]
    public void Complete_ADocumentAndASlide_WritesTheExactDirectoryAndUserEdit()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);

        // Object 1 (the document) is a container of 20 bytes after its header: 28 bytes at 0. Object 2 (a slide) is a container of 10
        // bytes after its header: 18 bytes at 0x1C. The directory therefore starts at 0x2E and the user edit at 0x2E + 8 + 12 = 0x42.
        Assert.AreEqual(0L, run.Persist.BeginObject(1));
        run.Records.BeginContainer(0x03E8);
        run.Records.WriteAtom(0x03E9, new byte[4], version: 1);
        run.Records.WriteAtom(0x03EA, []);
        run.Records.EndContainer();
        Assert.AreEqual(0x1CL, run.Persist.BeginObject(2));
        run.Records.BeginContainer(0x03EE);
        run.Records.WriteAtom(0x03EF, new byte[2], version: 2);
        run.Records.EndContainer();

        PersistWriteResult result = run.Persist.Complete(lastSlideIdRef: 256, lastView: 1);

        Assert.AreEqual(0x2Eu, result.PersistDirectoryOffset);
        Assert.AreEqual(0x42u, result.UserEditOffset);
        Assert.AreEqual(3u, result.PersistIdSeed);
        Assert.AreEqual(2, result.PersistObjectCount);
        Assert.AreEqual(1, result.RunCount);
        byte[] expected =
        [
            // RT_PersistDirectoryAtom (0x1772), recLen 12: one run of persistId 1 with cPersist 2 (1 | 2 << 20 = 0x00200001), offsets 0 and 0x1C.
            0x00, 0x00, 0x72, 0x17, 0x0C, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x20, 0x00,
            0x00, 0x00, 0x00, 0x00,
            0x1C, 0x00, 0x00, 0x00,

            // RT_UserEditAtom (0x0FF5), recLen 0x1C: lastSlideIdRef 256, version 0, minorVersion 0, majorVersion 3, offsetLastEdit 0,
            // offsetPersistDirectory 0x2E, docPersistIdRef 1, persistIdSeed 3, lastView 1, unused 0.
            0x00, 0x00, 0xF5, 0x0F, 0x1C, 0x00, 0x00, 0x00,
            0x00, 0x01, 0x00, 0x00,
            0x00, 0x00, 0x00, 0x03,
            0x00, 0x00, 0x00, 0x00,
            0x2E, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00,
            0x03, 0x00, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00,
        ];
        CollectionAssert.AreEqual(expected, run.Bytes[0x2E..]);
        Assert.AreEqual(0x42 + 8 + 0x1C, run.Bytes.Length);
        Assert.AreEqual(run.Bytes.Length, run.Records.Position);
        Assert.IsEmpty(run.Sink.Diagnostics);
    }

    [TestMethod]
    public void Complete_AnEncryptedPresentation_WritesTheLongUserEditWithTheSession()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);
        uint session = run.Add(PersistObjectKind.EncryptionSession);
        run.WriteEmptyObject(1);
        run.WriteEmptyObject(2);
        run.WriteEmptyObject(3);

        PersistWriteResult result = run.Persist.Complete(0, 1);

        Assert.AreEqual(3u, session);
        byte[] userEdit = run.Bytes[(int)result.UserEditOffset..];
        Assert.AreEqual(8 + 0x20, userEdit.Length);
        Assert.AreEqual(0x20u, BinaryPrimitives.ReadUInt32LittleEndian(userEdit.AsSpan(4)));
        Assert.AreEqual(3u, BinaryPrimitives.ReadUInt32LittleEndian(userEdit.AsSpan(8 + 28)));
        Assert.AreEqual(4u, BinaryPrimitives.ReadUInt32LittleEndian(userEdit.AsSpan(8 + 20)), "persistIdSeed is the largest identifier plus one");
    }

    [TestMethod]
    public void Complete_WritesLastSlideIdRefAndLastView()
    {
        var run = new Run();
        run.WriteEmptyObject(1);

        PersistWriteResult result = run.Persist.Complete(lastSlideIdRef: 0x0000_0123, lastView: 7);

        ReadOnlySpan<byte> userEdit = run.Bytes.AsSpan((int)result.UserEditOffset + 8);
        Assert.AreEqual(0x123u, BinaryPrimitives.ReadUInt32LittleEndian(userEdit));
        Assert.AreEqual((ushort)7, BinaryPrimitives.ReadUInt16LittleEndian(userEdit[24..]));
        Assert.AreEqual(2u, BinaryPrimitives.ReadUInt32LittleEndian(userEdit[20..]));
        Assert.AreEqual(1u, BinaryPrimitives.ReadUInt32LittleEndian(userEdit[16..]));
    }

    [TestMethod]
    public void Complete_5000Objects_WritesRunsOf4095AndTheRest()
    {
        (byte[] bytes, PersistWriteResult result) = WriteObjects(5000);

        // Every object is an 8-byte record, so object k starts at 8 * (k - 1); the directory follows the 5,000 objects.
        Assert.AreEqual(40_000u, result.PersistDirectoryOffset);
        Assert.AreEqual(2, result.RunCount);
        Assert.AreEqual(5001u, result.PersistIdSeed);

        // recLen = 4 bytes per run header * 2 + 4 bytes per offset * 5000.
        Assert.AreEqual(20_008u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40_004)));
        Assert.AreEqual(40_000u + 8 + 20_008, result.UserEditOffset);
        var map = new Dictionary<uint, uint>();
        List<(uint Id, uint Count)> groups = DecodeDirectory(bytes, result.PersistDirectoryOffset, map);

        // 4095 << 20 | 1 = 0xFFF00001, and 905 << 20 | 4096 = 0x38901000.
        CollectionAssert.AreEqual(new[] { (1u, 4095u), (4096u, 905u) }, groups);
        Assert.AreEqual(0xFFF00001u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40_008)));
        Assert.AreEqual(0x38901000u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(40_008 + 4 + (4095 * 4))));
        Assert.HasCount(5000, map);
        for (uint id = 1; id <= 5000; id++)
        {
            Assert.AreEqual(8 * (id - 1), map[id], $"persist id {id}");
        }
    }

    [TestMethod]
    [DataRow(1, 1, new[] { 1 })]
    [DataRow(4095, 1, new[] { 4095 })]
    [DataRow(4096, 2, new[] { 4095, 1 })]
    [DataRow(8190, 2, new[] { 4095, 4095 })]
    [DataRow(8191, 3, new[] { 4095, 4095, 1 })]
    public void Complete_SplitsRunsAtExactly4095Entries(int objects, int runs, int[] counts)
    {
        (byte[] bytes, PersistWriteResult result) = WriteObjects(objects);

        var map = new Dictionary<uint, uint>();
        List<(uint Id, uint Count)> groups = DecodeDirectory(bytes, result.PersistDirectoryOffset, map);

        Assert.AreEqual(runs, result.RunCount);
        CollectionAssert.AreEqual(counts, groups.Select(static g => (int)g.Count).ToArray());
        Assert.HasCount(objects, map);
        Assert.AreEqual((uint)objects + 1, result.PersistIdSeed);
    }

    [TestMethod]
    public void Complete_TheWholeStream_ReadsBackThroughTheRecordReaderWithoutDiagnostics()
    {
        (byte[] bytes, PersistWriteResult result) = WriteObjects(10);

        var sink = new CollectingDiagnosticsSink();
        var reader = new RecordReader(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(sink));
        var top = new List<RecordEntry>();
        foreach (RecordEntry record in reader.Root())
        {
            top.Add(record);
        }

        Assert.HasCount(12, top);
        Assert.AreEqual((ushort)RecordType.PersistDirectoryAtom, top[10].Header.Type);
        Assert.AreEqual((ushort)RecordType.UserEditAtom, top[11].Header.Type);
        Assert.AreEqual(result.PersistDirectoryOffset, (uint)top[10].Offset);
        Assert.AreEqual(result.UserEditOffset, (uint)top[11].Offset);
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ---- Determinism (FR-PPT-314) ----

    [TestMethod]
    public void TwoRunsOverTheSameModel_ProduceIdenticalBytes()
    {
        CollectionAssert.AreEqual(Everything(), Everything());

        static byte[] Everything()
        {
            var run = new Run();
            _ = run.Add(PersistObjectKind.Master);
            _ = run.Add(PersistObjectKind.Slide);
            _ = run.Add(PersistObjectKind.Slide);
            for (uint id = 1; id <= 4; id++)
            {
                run.WriteEmptyObject(id);
            }

            PersistWriteResult result = run.Persist.Complete(257, 1);
            byte[] currentUser = PersistWriter.BuildCurrentUser("Ada Lovelace", result.UserEditOffset);
            return [.. run.Bytes, .. currentUser];
        }
    }

    // ---- The Current User stream (FR-PPT-311, FR-PPT-314, SR-PPT-009) ----

    [TestMethod]
    public void BuildCurrentUser_NamedTest_HasTheExactBytes()
    {
        byte[] bytes = PersistWriter.BuildCurrentUser("Test", 0x42);

        byte[] expected =
        [
            // rh: recVer 0, recInstance 0, recType 0x0FF6, recLen 36 = 20 fixed + 4 ANSI + 4 relVersion + 8 Unicode
            0x00, 0x00, 0xF6, 0x0F, 0x24, 0x00, 0x00, 0x00,
            0x14, 0x00, 0x00, 0x00,
            0x5F, 0xC0, 0x91, 0xE3,
            0x42, 0x00, 0x00, 0x00,
            0x04, 0x00,
            0xF4, 0x03,
            0x03, 0x00, 0x00, 0x00,
            0x54, 0x65, 0x73, 0x74,
            0x08, 0x00, 0x00, 0x00,
            0x54, 0x00, 0x65, 0x00, 0x73, 0x00, 0x74, 0x00,
        ];
        CollectionAssert.AreEqual(expected, bytes);
    }

    [TestMethod]
    public void BuildCurrentUser_ReadsBackThroughCurrentUserAtom()
    {
        byte[] bytes = PersistWriter.BuildCurrentUser("Ada Lovelace", 0x0001_2B4C);

        var sink = new CollectingDiagnosticsSink();
        bool parsed = CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(sink), out CurrentUserAtom? atom, out CurrentUserParseError error);

        Assert.IsTrue(parsed);
        Assert.AreEqual(CurrentUserParseError.None, error);
        Assert.AreEqual(0x0001_2B4Cu, atom!.OffsetToCurrentEdit);
        Assert.AreEqual("Ada Lovelace", atom.AnsiUserName);
        Assert.AreEqual("Ada Lovelace", atom.UnicodeUserName);
        Assert.AreEqual(CurrentUserAtom.PlainHeaderToken, atom.HeaderToken);
        Assert.IsFalse(atom.IsEncrypted);
        Assert.AreEqual(8u, atom.RelVersion);
        Assert.IsEmpty(sink.Diagnostics, "the values that the reader expects are all written as [MS-PPT] fixes them");
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void BuildCurrentUser_WithoutLastModifiedBy_HasAnEmptyNameAndNoUnicodeCopy(string? name)
    {
        byte[] bytes = PersistWriter.BuildCurrentUser(name, 0x10);

        // 8 header + 20 fixed + 0 name + 4 relVersion.
        Assert.HasCount(32, bytes);
        Assert.AreEqual(24u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)));
        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)));
        Assert.AreEqual(8u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(28)));
        Assert.IsTrue(CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(new CollectingDiagnosticsSink()), out CurrentUserAtom? atom, out _));
        Assert.AreEqual(string.Empty, atom.AnsiUserName);
        Assert.IsNull(atom.UnicodeUserName);
    }

    [TestMethod]
    public void BuildCurrentUser_TheNameComesFromTheArgumentAndNeverFromTheEnvironment()
    {
        Assert.IsFalse(string.IsNullOrEmpty(Environment.UserName), "the test is only meaningful on a machine with a user name");

        byte[] bytes = PersistWriter.BuildCurrentUser(null, 0);
        byte[] named = PersistWriter.BuildCurrentUser("Somebody Else", 0);

        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)));
        Assert.AreEqual(13, BinaryPrimitives.ReadUInt16LittleEndian(named.AsSpan(20)));
        Assert.AreEqual("Somebody Else", Encoding.Latin1.GetString(named, 28, 13));
    }

    [TestMethod]
    public void BuildCurrentUser_UnrepresentableCharacters_BecomeQuestionMarksInTheAnsiNameOnly()
    {
        // 'A', EURO SIGN (0x80 in code page 1252, U+20AC) and GREEK CAPITAL LETTER OMEGA (U+03A9, not in code page 1252), then
        // U+1F600 as a surrogate pair (two characters, so two '?' in the ANSI name; lenUserName counts 5).
        byte[] bytes = PersistWriter.BuildCurrentUser("A€Ω\U0001F600", 0);

        Assert.AreEqual((ushort)5, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)));
        CollectionAssert.AreEqual(new byte[] { 0x41, 0x80, 0x3F, 0x3F, 0x3F }, bytes[28..33]);
        CollectionAssert.AreEqual(new byte[] { 0x08, 0x00, 0x00, 0x00 }, bytes[33..37]);
        CollectionAssert.AreEqual(
            new byte[] { 0x41, 0x00, 0xAC, 0x20, 0xA9, 0x03, 0x3D, 0xD8, 0x00, 0xDE },
            bytes[37..47]);
        Assert.AreEqual(39u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)), "recLen = 20 + 5 + 4 + 10");
        Assert.IsTrue(CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(new CollectingDiagnosticsSink()), out CurrentUserAtom? atom, out _));
        Assert.AreEqual("A€???", atom.AnsiUserName);
        Assert.AreEqual("A€Ω\U0001F600", atom.UnicodeUserName);
    }

    [TestMethod]
    public void BuildCurrentUser_ALongName_IsCutAt255Characters()
    {
        byte[] bytes = PersistWriter.BuildCurrentUser(new string('x', 300), 0);

        Assert.AreEqual((ushort)255, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)));
        Assert.HasCount(8 + 20 + 255 + 4 + 510, bytes);
        Assert.IsTrue(CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(new CollectingDiagnosticsSink()), out CurrentUserAtom? atom, out _));
        Assert.AreEqual(new string('x', 255), atom.UnicodeUserName);
    }

    [TestMethod]
    public void BuildCurrentUser_ACutThroughASurrogatePair_KeepsNeitherHalf()
    {
        // 254 characters, then a surrogate pair that would end at character 256: the cut at 255 would split it, so the pair is dropped.
        string name = new string('y', 254) + "\U0001F600" + "zz";

        byte[] bytes = PersistWriter.BuildCurrentUser(name, 0);

        Assert.AreEqual((ushort)254, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)));
        Assert.IsTrue(CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(new CollectingDiagnosticsSink()), out CurrentUserAtom? atom, out _));
        Assert.AreEqual(new string('y', 254), atom.UnicodeUserName);
    }

    [TestMethod]
    public void BuildCurrentUser_Encrypted_WritesTheEncryptedHeaderToken()
    {
        byte[] bytes = PersistWriter.BuildCurrentUser("A", 0x20, encrypted: true);

        CollectionAssert.AreEqual(new byte[] { 0xDF, 0xC4, 0xD1, 0xF3 }, bytes[12..16]);
        Assert.IsTrue(CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(new CollectingDiagnosticsSink()), out CurrentUserAtom? atom, out _));
        Assert.IsTrue(atom.IsEncrypted);
    }

    [TestMethod]
    public void CurrentUser_PointsAtTheUserEditThatCompleteWrote()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);
        run.WriteEmptyObject(1);
        run.WriteEmptyObject(2);
        PersistWriteResult result = run.Persist.Complete(256, 1);

        byte[] currentUser = PersistWriter.BuildCurrentUser("Grace", result.UserEditOffset);

        Assert.IsTrue(CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(currentUser), new DiagnosticsReporter(new CollectingDiagnosticsSink()), out CurrentUserAtom? atom, out _));
        ushort typeAtOffset = BinaryPrimitives.ReadUInt16LittleEndian(run.Bytes.AsSpan((int)atom.OffsetToCurrentEdit + 2));
        Assert.AreEqual((ushort)RecordType.UserEditAtom, typeAtOffset);
    }

    // ---- The 32-bit bound of every offset ----

    [TestMethod]
    public void BeginObject_StartingExactlyAtUInt32MaxValue_IsAccepted()
    {
        var run = new Run(destination: new DiscardingBlob());
        for (int i = 0; i < 3; i++)
        {
            _ = run.Add(PersistObjectKind.Slide);
        }

        // 2,147,483,647 + 2,147,483,639 + 9 = 4,294,967,295 = uint.MaxValue.
        WriteBigObject(run, 1, IntMax);
        WriteBigObject(run, 2, IntMax - 8);
        WriteBigObject(run, 3, 9);

        long offset = run.Persist.BeginObject(4);

        Assert.AreEqual((long)uint.MaxValue, offset);
    }

    [TestMethod]
    public void BeginObject_StartingAboveUInt32MaxValue_FailsNamingTheOffsetLimit()
    {
        var run = new Run(destination: new DiscardingBlob());
        for (int i = 0; i < 3; i++)
        {
            _ = run.Add(PersistObjectKind.Slide);
        }

        WriteBigObject(run, 1, IntMax);
        WriteBigObject(run, 2, IntMax - 8);
        WriteBigObject(run, 3, 10);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Persist.BeginObject(4));

        Assert.AreEqual("MaxPersistOffset", exception.LimitId.Name);
        Assert.AreEqual(uint.MaxValue, exception.ConfiguredValue);
        Assert.AreEqual(uint.MaxValue + 1L, exception.ObservedValue);
        Assert.AreEqual("PS0511", run.Sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Complete_TheDirectoryAtUInt32MaxValueIsAcceptedAndTheUserEditAboveItFails()
    {
        var run = new Run(destination: new DiscardingBlob());
        _ = run.Add(PersistObjectKind.Slide);
        _ = run.Add(PersistObjectKind.Slide);
        WriteBigObject(run, 1, IntMax);
        WriteBigObject(run, 2, IntMax - 8);
        WriteBigObject(run, 3, 9);
        Assert.AreEqual((long)uint.MaxValue, run.Records.Position);

        // The directory starts at uint.MaxValue, which fits; it is 8 + 4 * (1 run + 3 offsets) = 24 bytes, so the user edit would start
        // at 4,294,967,319 and fails.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Persist.Complete(256, 1));

        Assert.AreEqual("MaxPersistOffset", exception.LimitId.Name);
        Assert.AreEqual(uint.MaxValue + 24L, exception.ObservedValue);
    }

    [TestMethod]
    public void Complete_TheDirectoryAboveUInt32MaxValue_Fails()
    {
        var run = new Run(destination: new DiscardingBlob());
        _ = run.Add(PersistObjectKind.Slide);
        _ = run.Add(PersistObjectKind.Slide);
        WriteBigObject(run, 1, IntMax);
        WriteBigObject(run, 2, IntMax);
        WriteBigObject(run, 3, 9);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Persist.Complete(256, 1));

        Assert.AreEqual("MaxPersistOffset", exception.LimitId.Name);
        Assert.AreEqual(IntMax + IntMax + 9, exception.ObservedValue);
    }

    // ---- Misuse ----

    [TestMethod]
    public void BeginObject_OutOfOrder_Throws()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.BeginObject(2));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.BeginObject(0));
    }

    [TestMethod]
    public void BeginObject_BeforeTheIdentifierWasAllocated_Throws()
    {
        var run = new Run();
        run.WriteEmptyObject(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.BeginObject(2));
    }

    [TestMethod]
    public void BeginObject_AfterAnObjectThatWroteNothing_Throws()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);
        _ = run.Persist.BeginObject(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.BeginObject(2));
    }

    [TestMethod]
    public void BeginObject_WhileARecordIsOpen_Throws()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);
        run.WriteEmptyObject(1);
        run.Records.BeginContainer(SlideType);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.BeginObject(2));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Complete(256, 1));
    }

    [TestMethod]
    public void Complete_WithAnIdentifierNotWritten_Throws()
    {
        var run = new Run();
        _ = run.Add(PersistObjectKind.Slide);
        run.WriteEmptyObject(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Complete(256, 1));
    }

    [TestMethod]
    public void Complete_AfterTheLastObjectWroteNothing_Throws()
    {
        var run = new Run();
        _ = run.Persist.BeginObject(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Complete(256, 1));
    }

    [TestMethod]
    public void Complete_Twice_ThrowsAndAllocateAfterwardsThrows()
    {
        var run = new Run();
        run.WriteEmptyObject(1);
        _ = run.Persist.Complete(256, 1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Complete(256, 1));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Allocate(PersistObjectKind.Slide));
    }

    [TestMethod]
    public void Allocate_AfterTheFirstObjectWasWritten_Throws()
    {
        var run = new Run();
        run.WriteEmptyObject(1);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => run.Persist.Allocate(PersistObjectKind.Slide));
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var records = new RecordWriter(new MemoryStream(), reporter);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new PersistWriter(null!, reporter));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new PersistWriter(records, null!));
    }
}
