// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Records;

/// <summary>
/// Tests of <see cref="RecordHeader"/> and <see cref="RecordReader"/> (T22.01.01, FR-PPT-010, FR-PPT-013, FR-PPT-014): the bit layout of the
/// header, the walk of nested containers, the clamping of an overlong child, the skipping of a truncated atom and the diagnostics each case
/// emits. Every stream is written byte by byte in the tests; the expected offsets, lengths and codes are literals worked out from the
/// layout in [MS-PPT] 2.3.1 (RecordHeader), not computed by the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-010")]
[Requirement("FR-PPT-013")]
[Requirement("FR-PPT-014")]
public sealed class RecordReaderTests
{
    // recVer 3, recInstance 0x123, recType 0x03E8, recLen 0x12345678: the first word is 0x123 << 4 | 3 = 0x1233, stored little-endian.
    private static readonly byte[] s_mixedHeader = [0x33, 0x12, 0xE8, 0x03, 0x78, 0x56, 0x34, 0x12];

    private sealed class Run
    {
        public Run(ReadOnlySequence<byte> source)
        {
            Sink = new CollectingDiagnosticsSink();
            Reader = new RecordReader(source, new DiagnosticsReporter(Sink));
        }

        public Run(byte[] source)
            : this(new ReadOnlySequence<byte>(source))
        {
        }

        public CollectingDiagnosticsSink Sink { get; }

        public RecordReader Reader { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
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

    // The header of a record: recVer and recInstance share the first little-endian word, then recType and recLen.
    private static byte[] Header(int version, int instance, int type, uint length)
    {
        int word = (instance << 4) | version;
        return
        [
            (byte)word, (byte)(word >> 8),
            (byte)type, (byte)(type >> 8),
            (byte)length, (byte)(length >> 8), (byte)(length >> 16), (byte)(length >> 24),
        ];
    }

    private static byte[] Atom(int type, params byte[] body)
    {
        return [.. Header(0, 0, type, (uint)body.Length), .. body];
    }

    private static byte[] Container(int type, params byte[][] children)
    {
        byte[] body = [.. children.SelectMany(static c => c)];
        return [.. Header(0xF, 0, type, (uint)body.Length), .. body];
    }

    private static byte[] Concat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static c => c)];
    }

    private static RecordEntry[] Collect(RecordReader.RecordWalk walk)
    {
        var all = new List<RecordEntry>();
        foreach (RecordEntry entry in walk)
        {
            all.Add(entry);
        }

        return [.. all];
    }

    [TestMethod]
    public void Header_DecodesTheBitLayoutLittleEndian()
    {
        Assert.IsTrue(RecordHeader.TryRead(s_mixedHeader, out RecordHeader header));

        Assert.AreEqual(3, header.Version);
        Assert.AreEqual(0x123, header.Instance);
        Assert.AreEqual(0x03E8, header.Type);
        Assert.AreEqual(0x12345678u, header.Length);
        Assert.IsFalse(header.IsContainer);
    }

    [TestMethod]
    public void Header_DecodesTheLargestValuesOfEveryField()
    {
        byte[] bytes = [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xAA];

        Assert.IsTrue(RecordHeader.TryRead(bytes, out RecordHeader header));

        Assert.AreEqual(0xF, header.Version);
        Assert.AreEqual(0xFFF, header.Instance);
        Assert.AreEqual(0xFFFF, header.Type);
        Assert.AreEqual(uint.MaxValue, header.Length);
        Assert.IsTrue(header.IsContainer);
    }

    [TestMethod]
    public void Header_OnlyTheVersionNibbleMakesAContainer()
    {
        // recVer 0xE with a full instance, and recVer 0xF with instance 0: only the second is a container.
        Assert.IsTrue(RecordHeader.TryRead(new byte[] { 0xFE, 0xFF, 0, 0, 0, 0, 0, 0 }, out RecordHeader almost));
        Assert.IsTrue(RecordHeader.TryRead(new byte[] { 0x0F, 0x00, 0, 0, 0, 0, 0, 0 }, out RecordHeader container));

        Assert.AreEqual(0xE, almost.Version);
        Assert.AreEqual(0xFFF, almost.Instance);
        Assert.IsFalse(almost.IsContainer);
        Assert.AreEqual(0xF, container.Version);
        Assert.AreEqual(0, container.Instance);
        Assert.IsTrue(container.IsContainer);
    }

    [TestMethod]
    public void Header_ShorterThanEightBytesIsNotRead()
    {
        Assert.IsFalse(RecordHeader.TryRead(s_mixedHeader.AsSpan(0, 7), out RecordHeader header));
        Assert.AreEqual(default, header);
        Assert.IsFalse(RecordHeader.TryRead([], out _));
    }

    [TestMethod]
    public void Walk_ReadsNestedContainersInsideTheirParents()
    {
        // Offsets: outer header 0..8; atom A 8..20 (4 body bytes); inner container B 20..38 holding atom C 28..38 (2 body bytes);
        // atom D 38..49 (3 body bytes). The outer container ends at 49 and its sibling E, an empty atom, spans 49..57.
        byte[] outer = Container(
            0x03E8,
            Atom(0x0FA0, 1, 2, 3, 4),
            Container(0x03EE, Atom(0x0FA1, 9, 8)),
            Atom(0x0FA2, 7, 7, 7));
        byte[] stream = Concat(outer, Atom(0x0FA3));
        var run = new Run(stream);

        var seen = new List<(int Type, long Offset, long BodyLength, int Depth)>();
        foreach (RecordEntry top in run.Reader.Root())
        {
            seen.Add((top.Header.Type, top.Offset, top.BodyLength, 0));
            foreach (RecordEntry child in run.Reader.Children(top))
            {
                seen.Add((child.Header.Type, child.Offset, child.BodyLength, 1));
                foreach (RecordEntry grandChild in run.Reader.Children(child))
                {
                    seen.Add((grandChild.Header.Type, grandChild.Offset, grandChild.BodyLength, 2));
                }
            }
        }

        (int, long, long, int)[] expected =
        [
            (0x03E8, 0, 41, 0),
            (0x0FA0, 8, 4, 1),
            (0x03EE, 20, 10, 1),
            (0x0FA1, 28, 2, 2),
            (0x0FA2, 38, 3, 1),
            (0x0FA3, 49, 0, 0),
        ];
        Assert.AreEqual(57, stream.Length);
        CollectionAssert.AreEqual(expected, seen);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void Body_IsTheSliceInsideTheRecord()
    {
        var run = new Run(Concat(Atom(0x0FA0, 0xDE, 0xAD, 0xBE, 0xEF), Atom(0x0FA1, 0x01)));
        RecordReader.RecordWalk walk = run.Reader.Root();

        Assert.IsTrue(walk.MoveNext());
        RecordEntry first = walk.Current;
        Assert.IsTrue(run.Reader.TryGetBody(first, 4, out ReadOnlySequence<byte> body));
        Assert.IsTrue(walk.MoveNext());
        RecordEntry second = walk.Current;

        CollectionAssert.AreEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, body.ToArray());
        CollectionAssert.AreEqual(new byte[] { 0x01 }, run.Reader.Body(second).ToArray());
        Assert.AreEqual(8L, first.BodyOffset);
        Assert.AreEqual(12L, first.EndOffset);
        Assert.IsFalse(walk.MoveNext());
    }

    [TestMethod]
    public void Children_OfAnAtomAreEmpty()
    {
        // The atom's body looks like a record, but recVer is not 0xF, so it must not be walked.
        var run = new Run(Atom(0x0FA0, [.. Atom(0x0FA1, 5)]));

        foreach (RecordEntry top in run.Reader.Root())
        {
            Assert.IsFalse(run.Reader.Children(top).MoveNext());
        }

        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void Walk_ClampsAnOverlongChildToItsParentAndKeepsTheParentsSiblings()
    {
        // Container X (0..28) holds atom A (8..20, ok) and atom B whose header at 20 claims 1000 bytes but only 0 are left in X.
        // Atom B's header is the last 8 bytes of X, so its body clamps to 0. X's sibling E (28..36) must still be found.
        byte[] a = Atom(0x0FA0, 1, 2, 3, 4);
        byte[] b = Header(0, 0, 0x0FA1, 1000);
        byte[] x = [.. Header(0xF, 0, 0x03E8, (uint)(a.Length + b.Length)), .. a, .. b];
        var run = new Run(Concat(x, Atom(0x0FA2, 6)));

        var seen = new List<(int Type, long Offset, long BodyLength, bool Clamped)>();
        foreach (RecordEntry top in run.Reader.Root())
        {
            seen.Add((top.Header.Type, top.Offset, top.BodyLength, top.IsClamped));
            foreach (RecordEntry child in run.Reader.Children(top))
            {
                seen.Add((child.Header.Type, child.Offset, child.BodyLength, child.IsClamped));
            }
        }

        (int, long, long, bool)[] expected =
        [
            (0x03E8, 0, 20, false),
            (0x0FA0, 8, 4, false),
            (0x0FA1, 20, 0, true),
            (0x0FA2, 28, 1, false),
        ];
        CollectionAssert.AreEqual(expected, seen);
        Assert.AreEqual(1, run.Sink.Count);
        Diagnostic diagnostic = run.Sink.Diagnostics[0];
        Assert.AreEqual("PS2204", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(20L, diagnostic.Location?.ByteOffset);
        Assert.AreEqual("PowerPoint Document", diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Walk_ClampsAnOverlongContainerAndItsChildrenToTheEndOfTheStream()
    {
        // Container header at 0 claims 500 bytes; the stream ends 20 bytes later. Its atom child at 8 also claims 500 and clamps to 4.
        byte[] stream = Concat(Header(0xF, 0, 0x03E8, 500), Header(0, 0, 0x0FA0, 500), [1, 2, 3, 4]);
        var run = new Run(stream);

        RecordEntry[] top = Collect(run.Reader.Root());
        RecordEntry[] children = Collect(run.Reader.Children(top[0]));

        Assert.HasCount(1, top);
        Assert.AreEqual(12L, top[0].BodyLength);
        Assert.IsTrue(top[0].IsClamped);
        Assert.HasCount(1, children);
        Assert.AreEqual(4L, children[0].BodyLength);
        Assert.IsTrue(children[0].IsClamped);
        Assert.AreEqual("PS2204,PS2204", string.Join(",", run.Codes));
        CollectionAssert.AreEqual(new long?[] { 0, 8 }, run.Sink.Diagnostics.Select(static d => d.Location?.ByteOffset).ToArray());
    }

    [TestMethod]
    public void Walk_StopsAtTrailingBytesTooShortForAHeader()
    {
        // One whole atom (a header and 1 body byte: 9 bytes), then 5 stray bytes that cannot hold a header.
        var run = new Run(Concat(Atom(0x0FA0, 0x42), [1, 2, 3, 4, 5]));

        RecordEntry[] records = Collect(run.Reader.Root());

        Assert.HasCount(1, records);
        Assert.AreEqual(0x0FA0, records[0].Header.Type);
        Assert.AreEqual("PS2204", string.Join(",", run.Codes));
        Assert.AreEqual(9L, run.Sink.Diagnostics[0].Location?.ByteOffset);
    }

    [TestMethod]
    public void TryGetBody_SkipsAnAtomShorterThanItsFixedStructure()
    {
        // The atom states and holds 4 bytes; its structure needs 6 (for example a UserEditAtom prefix).
        var run = new Run(Atom(0x0FF5, 1, 2, 3, 4));
        RecordEntry atom = Collect(run.Reader.Root())[0];

        bool ok = run.Reader.TryGetBody(atom, 6, out ReadOnlySequence<byte> body);

        Assert.IsFalse(ok);
        Assert.IsTrue(body.IsEmpty);
        Assert.AreEqual("PS2204", string.Join(",", run.Codes));
        Assert.AreEqual(0L, run.Sink.Diagnostics[0].Location?.ByteOffset);
        Assert.IsTrue(run.Reader.TryGetBody(atom, 4, out _));
        Assert.AreEqual(1, run.Sink.Count);
    }

    [TestMethod]
    public void TryGetBody_ForAClampedAtomReportsTheSameRecordOnce()
    {
        // The atom claims 100 bytes, holds 2, and needs 3: the clamp and the short structure are one problem at one offset.
        var run = new Run(Concat(Header(0, 0, 0x0FA0, 100), [1, 2]));
        RecordEntry atom = Collect(run.Reader.Root())[0];

        Assert.IsFalse(run.Reader.TryGetBody(atom, 3, out _));

        Assert.AreEqual("PS2204", string.Join(",", run.Codes));
        Assert.AreEqual(1, run.Sink.Count);
    }

    [TestMethod]
    public void CheckVersionAndInstance_AcceptsTheExpectedValuesQuietly()
    {
        var run = new Run(Concat(Header(2, 7, 0x0FA0, 0)));
        RecordEntry atom = Collect(run.Reader.Root())[0];

        Assert.IsTrue(run.Reader.CheckVersionAndInstance(atom, 2, 7));
        Assert.IsTrue(run.Reader.CheckVersionAndInstance(atom, 2));
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void CheckVersionAndInstance_ReportsUnexpectedValuesAndStillReadsTheRecord()
    {
        // The atom has recVer 1 and recInstance 5; the specification would require recVer 0 and recInstance 0.
        byte[] stream = Concat(Header(1, 5, 0x0FA0, 2), [0xAB, 0xCD], Atom(0x0FA1, 9));
        var run = new Run(stream);
        RecordReader.RecordWalk walk = run.Reader.Root();
        Assert.IsTrue(walk.MoveNext());
        RecordEntry first = walk.Current;

        bool matches = run.Reader.CheckVersionAndInstance(first, 0, 0);
        bool versionOnly = run.Reader.CheckVersionAndInstance(first, 1);
        bool instanceOnly = run.Reader.CheckVersionAndInstance(first, 1, 0);

        Assert.IsFalse(matches);
        Assert.IsTrue(versionOnly);
        Assert.IsFalse(instanceOnly);
        CollectionAssert.AreEqual(new byte[] { 0xAB, 0xCD }, run.Reader.Body(first).ToArray());
        Assert.IsTrue(walk.MoveNext());
        Assert.AreEqual(0x0FA1, walk.Current.Header.Type);
        Assert.AreEqual("PS2206", string.Join(",", run.Codes));
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual(0L, run.Sink.Diagnostics[0].Location?.ByteOffset);
    }

    [TestMethod]
    public void Walk_ReadsAHeaderThatSpansSequenceSegments()
    {
        // The same stream split inside the first header (3 + 5 bytes) and inside the second body.
        byte[] stream = Concat(Atom(0x0FA0, 1, 2, 3), Atom(0x0FA1, 4, 5));
        var first = new Segment(stream[..3], 0);
        Segment middle = first.Append(stream[3..14]);
        Segment last = middle.Append(stream[14..]);
        var sequence = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
        var run = new Run(sequence);

        RecordEntry[] records = Collect(run.Reader.Root());

        Assert.HasCount(2, records);
        Assert.AreEqual(0x0FA0, records[0].Header.Type);
        Assert.AreEqual(3L, records[0].BodyLength);
        Assert.AreEqual(0x0FA1, records[1].Header.Type);
        Assert.AreEqual(11L, records[1].Offset);
        CollectionAssert.AreEqual(new byte[] { 4, 5 }, run.Reader.Body(records[1]).ToArray());
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void Walk_OfAnEmptySourceHasNoRecordsAndNoDiagnostics()
    {
        var run = new Run(new ReadOnlySequence<byte>([]));

        Assert.IsFalse(run.Reader.Root().MoveNext());
        Assert.AreEqual(0, run.Sink.Count);
        Assert.AreEqual(0L, run.Reader.Length);
    }

    [TestMethod]
    public void Walk_OverARangeStartsAtTheStartAndStopsAtTheEnd()
    {
        // Three atoms of 9 bytes; the range covers only the middle one (9..18), so the others are not read.
        byte[] stream = Concat(Atom(0x0FA0, 1), Atom(0x0FA1, 2), Atom(0x0FA2, 3));
        var run = new Run(stream);

        RecordEntry[] records = Collect(run.Reader.Walk(9, 18));

        Assert.HasCount(1, records);
        Assert.AreEqual(0x0FA1, records[0].Header.Type);
        Assert.AreEqual(9L, records[0].Offset);
    }

    [TestMethod]
    public void Walk_RejectsARangeOutsideTheSource()
    {
        var run = new Run(Atom(0x0FA0, 1));

        Assert.Throws<ArgumentOutOfRangeException>(() => run.Reader.Walk(-1, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Reader.Walk(5, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Reader.Walk(0, 10));
        Assert.Throws<ArgumentNullException>(() => new RecordReader(default, null!));
    }
}
