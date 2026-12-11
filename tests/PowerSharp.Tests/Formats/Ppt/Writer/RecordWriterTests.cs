// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="RecordWriter"/> (T22.18.01, FR-PPT-313): the exact bytes of headers and lengths, the back-patching of nested
/// containers, the read-back through <see cref="RecordReader"/>, the bound of a persist object and the limits that keep the output
/// readable. Every expected byte is worked out by hand from the layout of [MS-PPT] 2.3.1 (a little-endian <c>uint16</c> of
/// <c>recVer</c> in the low 4 bits and <c>recInstance</c> in the high 12, then <c>recType</c>, then a <c>uint32</c> <c>recLen</c>), not
/// produced by the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-313")]
public sealed class RecordWriterTests
{
    private const long IntMax = int.MaxValue;

    private sealed class Run
    {
        public Run(PptLimits? limits = null, Stream? destination = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Destination = destination ?? new MemoryStream();
            Writer = new RecordWriter(Destination, new DiagnosticsReporter(Sink), limits: limits);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public Stream Destination { get; }

        public RecordWriter Writer { get; }

        public byte[] Bytes => ((MemoryStream)Destination).ToArray();

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    // A seekable blob that keeps only its length and the first 16 bytes, so that a persist object of 2 GiB can be written without memory.
    private sealed class DiscardingBlob : Stream
    {
        private long _position;

        public byte[] Head { get; } = new byte[16];

        public override bool CanRead => false;

        public override bool CanSeek => !Unseekable;

        public override bool CanWrite => true;

        public bool Unseekable { get; init; }

        public override long Length => Written;

        public long Written { get; private set; }

        public override long Position
        {
            get => _position;
            set => _position = value;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            for (int i = 0; i < buffer.Length && _position + i < Head.Length; i++)
            {
                Head[_position + i] = buffer[i];
            }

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

    private static void WriteZeros(RecordWriter writer, long count)
    {
        byte[] chunk = new byte[1 << 20];
        while (count > 0)
        {
            int part = (int)Math.Min(count, chunk.Length);
            writer.Write(chunk.AsSpan(0, part));
            count -= part;
        }
    }

    private static RecordEntry[] ReadAll(byte[] bytes, out string[] codes)
    {
        var sink = new CollectingDiagnosticsSink();
        var reader = new RecordReader(new ReadOnlySequence<byte>(bytes), new DiagnosticsReporter(sink));
        var entries = new List<RecordEntry>();
        Collect(reader, reader.Root(), entries);
        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        return [.. entries];
    }

    private static void Collect(RecordReader reader, RecordReader.RecordWalk walk, List<RecordEntry> entries)
    {
        foreach (RecordEntry record in walk)
        {
            entries.Add(record);
            if (record.Header.IsContainer)
            {
                Collect(reader, reader.Children(record), entries);
            }
        }
    }

    // ---- The bytes ----

    [TestMethod]
    public void WriteAtom_PacksVersionInstanceTypeAndLength()
    {
        var run = new Run();

        // recVer 3, recInstance 0x123: the first word is 0x123 << 4 | 3 = 0x1233. recType 0x03E8. recLen 3.
        run.Writer.WriteAtom(0x03E8, [0x01, 0x02, 0x03], version: 3, instance: 0x123);

        CollectionAssert.AreEqual(new byte[] { 0x33, 0x12, 0xE8, 0x03, 0x03, 0x00, 0x00, 0x00, 0x01, 0x02, 0x03 }, run.Bytes);
        Assert.AreEqual(11, run.Writer.Position);
        Assert.AreEqual(1, run.Writer.RecordCount);
    }

    [TestMethod]
    public void WriteAtom_EmptyBody_WritesOnlyTheHeaderWithLengthZero()
    {
        var run = new Run();

        run.Writer.WriteAtom(0x0FA3, []);

        CollectionAssert.AreEqual(new byte[] { 0x00, 0x00, 0xA3, 0x0F, 0x00, 0x00, 0x00, 0x00 }, run.Bytes);
    }

    [TestMethod]
    public void NestedContainers_GetExactLengthsBackPatched()
    {
        var run = new Run();
        RecordWriter writer = run.Writer;

        // C1 (type 0x03E8, instance 5) holds C2 (0x03E9) and A3 (0x03EC, body 09 09).
        // C2 holds A1 (0x03EA, version 2, instance 7, body 01..05, written piecewise) and A2 (0x03EB, empty).
        writer.BeginContainer(0x03E8, 5);
        writer.BeginContainer(0x03E9);
        writer.BeginAtom(0x03EA, version: 2, instance: 7);
        writer.WriteByte(0x01);
        writer.WriteUInt16(0x0302);
        writer.WriteUInt16(0x0504);
        writer.EndAtom();
        writer.BeginAtom(0x03EB);
        writer.EndAtom();
        writer.EndContainer();
        writer.WriteAtom(0x03EC, [0x09, 0x09]);
        writer.EndContainer();

        // Offsets: C1 0, C2 8, A1 16 (8 + 5 bytes, ends 29), A2 29 (ends 37), A3 37 (ends 47).
        // C2 body = 37 - 16 = 21 = 0x15; C1 body = 47 - 8 = 39 = 0x27.
        byte[] expected =
        [
            0x5F, 0x00, 0xE8, 0x03, 0x27, 0x00, 0x00, 0x00,
            0x0F, 0x00, 0xE9, 0x03, 0x15, 0x00, 0x00, 0x00,
            0x72, 0x00, 0xEA, 0x03, 0x05, 0x00, 0x00, 0x00, 0x01, 0x02, 0x03, 0x04, 0x05,
            0x00, 0x00, 0xEB, 0x03, 0x00, 0x00, 0x00, 0x00,
            0x00, 0x00, 0xEC, 0x03, 0x02, 0x00, 0x00, 0x00, 0x09, 0x09,
        ];
        CollectionAssert.AreEqual(expected, run.Bytes);
        Assert.AreEqual(47, writer.Position);
        Assert.AreEqual(5, writer.RecordCount);
        Assert.AreEqual(0, writer.OpenRecordCount);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void NestedContainers_ReadBackThroughRecordReaderWithTheSameTree()
    {
        var run = new Run();
        RecordWriter writer = run.Writer;
        writer.BeginContainer(0x03E8, 5);
        writer.BeginContainer(0x03E9);
        writer.WriteAtom(0x03EA, [1, 2, 3, 4, 5], version: 2, instance: 7);
        writer.WriteAtom(0x03EB, []);
        writer.EndContainer();
        writer.WriteAtom(0x03EC, [9, 9]);
        writer.EndContainer();
        writer.WriteAtom(0x03ED, [0xAA]);

        RecordEntry[] entries = ReadAll(run.Bytes, out string[] codes);

        Assert.IsEmpty(codes);
        (ushort Type, byte Version, ushort Instance, long Offset, uint Length, int Depth)[] actual =
        [
            .. entries.Select(static e => (e.Header.Type, e.Header.Version, e.Header.Instance, e.Offset, e.Header.Length, e.Depth)),
        ];
        (ushort, byte, ushort, long, uint, int)[] expected =
        [
            (0x03E8, 0xF, 5, 0, 39, 1),
            (0x03E9, 0xF, 0, 8, 21, 2),
            (0x03EA, 2, 7, 16, 5, 3),
            (0x03EB, 0, 0, 29, 0, 3),
            (0x03EC, 0, 0, 37, 2, 2),
            (0x03ED, 0, 0, 47, 1, 1),
        ];
        CollectionAssert.AreEqual(expected, actual);
        Assert.IsFalse(entries.Any(static e => e.IsClamped));
    }

    [TestMethod]
    public void EmptyContainer_HasLengthZero()
    {
        var run = new Run();

        run.Writer.BeginContainer(0x03E8);
        run.Writer.EndContainer();

        CollectionAssert.AreEqual(new byte[] { 0x0F, 0x00, 0xE8, 0x03, 0x00, 0x00, 0x00, 0x00 }, run.Bytes);
    }

    [TestMethod]
    public void TypedWrites_AreLittleEndian()
    {
        var run = new Run();

        run.Writer.BeginAtom(0x0001);
        run.Writer.WriteUInt16(0x1234);
        run.Writer.WriteInt16(-2);
        run.Writer.WriteUInt32(0xA1B2C3D4);
        run.Writer.WriteInt32(-2);
        run.Writer.EndAtom();

        byte[] expected =
        [
            0x00, 0x00, 0x01, 0x00, 0x0C, 0x00, 0x00, 0x00,
            0x34, 0x12, 0xFE, 0xFF, 0xD4, 0xC3, 0xB2, 0xA1, 0xFE, 0xFF, 0xFF, 0xFF,
        ];
        CollectionAssert.AreEqual(expected, run.Bytes);
    }

    [TestMethod]
    public void Writer_StartsAtTheCurrentPositionOfTheBlobAndOffsetsAreRelativeToIt()
    {
        var blob = new MemoryStream();
        blob.Write([0xEE, 0xEE, 0xEE]);
        var run = new Run(destination: blob);

        run.Writer.BeginContainer(0x03E8);
        run.Writer.WriteAtom(0x03E9, [0x07]);
        run.Writer.EndContainer();

        Assert.AreEqual(17, run.Writer.Position);
        byte[] expected =
        [
            0xEE, 0xEE, 0xEE,
            0x0F, 0x00, 0xE8, 0x03, 0x09, 0x00, 0x00, 0x00,
            0x00, 0x00, 0xE9, 0x03, 0x01, 0x00, 0x00, 0x00, 0x07,
        ];
        CollectionAssert.AreEqual(expected, run.Bytes);
        Assert.AreEqual(expected.Length, blob.Position);
    }

    [TestMethod]
    public void SameCalls_WriteTheSameBytes()
    {
        static byte[] Write()
        {
            var run = new Run();
            run.Writer.BeginContainer(0x03E8, 1);
            run.Writer.WriteAtom(0x03E9, [1, 2, 3]);
            run.Writer.EndContainer();
            return run.Bytes;
        }

        CollectionAssert.AreEqual(Write(), Write());
    }

    // ---- Misuse ----

    [TestMethod]
    public void Constructor_RejectsABlobThatCannotBeSoughtOrWritten()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentException>(() => new RecordWriter(new DiscardingBlob { Unseekable = true }, reporter));
        Assert.ThrowsExactly<ArgumentException>(() => new RecordWriter(new MemoryStream([], writable: false), reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordWriter(null!, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RecordWriter(new MemoryStream(), null!));
        ArgumentException invalid = Assert.ThrowsExactly<ArgumentException>(
            () => new RecordWriter(new MemoryStream(), reporter, limits: new PptLimits { MaxRecordDepth = 0 }));
        Assert.AreEqual("MaxRecordDepth", invalid.ParamName);
    }

    [TestMethod]
    public void WriteIntoAContainer_Throws()
    {
        var run = new Run();
        run.Writer.BeginContainer(0x03E8);

        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.WriteByte(1));
        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.Write([1, 2]));
        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.EndAtom());
    }

    [TestMethod]
    public void RecordInsideAnAtom_Throws()
    {
        var run = new Run();
        run.Writer.BeginAtom(0x03E8);

        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.BeginContainer(0x03E9));
        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.BeginAtom(0x03E9));
        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.WriteAtom(0x03E9, []));
        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.EndContainer());
    }

    [TestMethod]
    public void EndWithNothingOpen_Throws()
    {
        var run = new Run();

        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.EndContainer());
        Assert.ThrowsExactly<InvalidOperationException>(() => run.Writer.EndAtom());
    }

    [TestMethod]
    public void InstanceAndVersionOutOfRange_Throw_AndWriteNothing()
    {
        var run = new Run();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Writer.BeginContainer(0x03E8, 0x1000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Writer.WriteAtom(0x03E8, [], instance: 0x1000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Writer.BeginAtom(0x03E8, version: 0xF));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Writer.WriteAtom(0x03E8, [], version: 0xF));
        Assert.AreEqual(0, run.Writer.Position);
        Assert.IsEmpty(run.Bytes);

        run.Writer.WriteAtom(0x03E8, [], version: 14, instance: 0x0FFF);

        CollectionAssert.AreEqual(new byte[] { 0xFE, 0xFF, 0xE8, 0x03, 0x00, 0x00, 0x00, 0x00 }, run.Bytes);
    }

    // ---- Limits that keep the file readable ----

    [TestMethod]
    public void RecordDepth_AboveTheLimit_StopsBeforeTheRecordIsWritten()
    {
        var run = new Run(new PptLimits { MaxRecordDepth = 2 });
        run.Writer.BeginContainer(0x03E8);
        run.Writer.BeginContainer(0x03E9);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Writer.BeginContainer(0x03EA));

        Assert.AreEqual("MaxRecordDepth", exception.LimitId.Name);
        Assert.AreEqual(2, exception.ConfiguredValue);
        Assert.AreEqual(3, exception.ObservedValue);
        Assert.AreEqual(16, run.Writer.Position);
        Assert.AreEqual(16, run.Bytes.Length);
        Assert.AreEqual("PS0511", run.Codes.Single());
    }

    [TestMethod]
    public void RecordCount_AboveTheLimit_StopsBeforeTheRecordIsWritten()
    {
        var run = new Run(new PptLimits { MaxRecordCount = 3 });
        run.Writer.WriteAtom(0x03E8, []);
        run.Writer.WriteAtom(0x03E8, []);
        run.Writer.WriteAtom(0x03E8, []);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Writer.WriteAtom(0x03E8, []));

        Assert.AreEqual("MaxRecordCount", exception.LimitId.Name);
        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);
        Assert.AreEqual(24, run.Bytes.Length);
    }

    // ---- The bound of a persist object ----

    [TestMethod]
    public void PersistObject_OfExactlyIntMaxValueBytes_IsWrittenWithItsExactLength()
    {
        var blob = new DiscardingBlob();
        var run = new Run(destination: blob);

        run.Writer.BeginAtom(0x1234);
        WriteZeros(run.Writer, IntMax - RecordHeader.Size);
        run.Writer.EndAtom();

        Assert.AreEqual(IntMax, run.Writer.Position);
        Assert.AreEqual(IntMax, blob.Written);

        // recLen = 0x7FFFFFFF - 8 = 0x7FFFFFF7, back-patched into the header of the first record.
        CollectionAssert.AreEqual(new byte[] { 0x00, 0x00, 0x34, 0x12, 0xF7, 0xFF, 0xFF, 0x7F }, blob.Head[..8]);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void PersistObject_OneByteAboveIntMaxValue_FailsWithoutForwardingTheWrite()
    {
        var blob = new DiscardingBlob();
        var run = new Run(destination: blob);
        run.Writer.BeginAtom(0x1234);
        WriteZeros(run.Writer, IntMax - RecordHeader.Size);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Writer.WriteByte(0));

        Assert.AreEqual("MaxPersistObjectBytes", exception.LimitId.Name);
        Assert.AreEqual(IntMax, exception.ConfiguredValue);
        Assert.AreEqual(IntMax + 1, exception.ObservedValue);
        Assert.AreEqual(IntMax, blob.Written, "The write that passes the bound must not reach the blob.");
        Assert.AreEqual(IntMax, run.Writer.Position);
        Assert.AreEqual("PS0511", run.Codes.Single());
    }

    [TestMethod]
    public void PersistObject_AContainerWhoseChildrenPassTheBound_FailsAtTheFirstWriteThatPassesIt()
    {
        var blob = new DiscardingBlob();
        var run = new Run(destination: blob);
        run.Writer.BeginContainer(0x03E8);
        run.Writer.BeginAtom(0x03E9);
        WriteZeros(run.Writer, IntMax - 2 * RecordHeader.Size);

        // The container is full: its header, the atom header and the body make int.MaxValue bytes. A sibling atom cannot start.
        run.Writer.EndAtom();
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Writer.WriteAtom(0x03EA, []));

        Assert.AreEqual(IntMax + RecordHeader.Size, exception.ObservedValue);
        Assert.AreEqual(IntMax, blob.Written);
    }

    [TestMethod]
    public void PersistObject_AfterAFullOne_TheNextStartsANewBound()
    {
        var blob = new DiscardingBlob();
        var run = new Run(destination: blob);
        run.Writer.BeginAtom(0x1234);
        WriteZeros(run.Writer, IntMax - RecordHeader.Size);
        run.Writer.EndAtom();

        // A second persist object starts a new bound, so a small one after the full one is fine.
        run.Writer.WriteAtom(0x1235, [1, 2, 3]);

        Assert.AreEqual(IntMax + 11, run.Writer.Position);
        Assert.AreEqual(IntMax + 11, blob.Written);
    }

    [TestMethod]
    public void TheBoundIsPerPersistObject_NotPerStream()
    {
        var blob = new DiscardingBlob();
        var run = new Run(destination: blob);

        // Two persist objects of about 1.2 GiB each: the stream passes int.MaxValue, no object does.
        long body = 1_288_490_000;
        for (int i = 0; i < 2; i++)
        {
            run.Writer.BeginAtom(0x1234);
            WriteZeros(run.Writer, body);
            run.Writer.EndAtom();
        }

        Assert.AreEqual(2 * (body + RecordHeader.Size), run.Writer.Position);
        Assert.IsGreaterThan(IntMax, run.Writer.Position);
        Assert.IsEmpty(run.Codes);
    }
}
