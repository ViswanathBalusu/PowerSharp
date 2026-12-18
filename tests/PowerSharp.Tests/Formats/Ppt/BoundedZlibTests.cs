// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.IO.Compression;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of <see cref="BoundedZlib"/> (T22.24.03, FR-PPT-432). The small payloads are made by <see cref="ZLibStream"/> of the framework, an
/// encoder independent of the code under test. The bombs are written bit by bit from RFC 1951 3.2.6 (fixed Huffman codes): one literal
/// zero, then matches of length 258 at distance 1, each of which is 13 bits (8 for length code 285, 5 for distance code 0) and inflates to 258
/// bytes, which is about 159 to 1. The sizes that the tests expect are those the bit writer counted, not those that the reader reports.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-432")]
[Requirement("FR-PPT-431")]
public sealed class BoundedZlibTests
{
    private const long OneGiB = 1L << 30;
    private const int MatchLength = 258;

    private static readonly DiagnosticLocation s_location = new(PartName: "Pictures", ByteOffset: 8);

    // ---- helpers ----

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>A ZLIB stream of one fixed-Huffman block that inflates to <paramref name="matches"/> * 258 + 1 zero bytes (no Adler-32 trailer: the bombs are cut before it).</summary>
    private static byte[] Bomb(long matches, out long inflatedBytes)
    {
        var bits = new BitWriter();
        bits.Write(0x78, 8);
        bits.Write(0x9C, 8);
        bits.Write(1, 1);   // BFINAL
        bits.Write(1, 2);   // BTYPE = fixed Huffman
        bits.WriteHuffman(0x30, 8); // literal 0: 00110000
        for (long i = 0; i < matches; i++)
        {
            bits.WriteHuffman(0xC5, 8); // length code 285 = 258: 11000101
            bits.WriteHuffman(0, 5);    // distance code 0 = 1
        }

        bits.WriteHuffman(0, 7);        // end of block
        inflatedBytes = 1 + (matches * MatchLength);
        return bits.ToArray();
    }

    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _current;
        private int _used;

        public void Write(int value, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Push((value >> i) & 1);
            }
        }

        // Huffman codes go most significant bit first.
        public void WriteHuffman(int code, int length)
        {
            for (int i = length - 1; i >= 0; i--)
            {
                Push((code >> i) & 1);
            }
        }

        public byte[] ToArray()
        {
            if (_used > 0)
            {
                _bytes.Add((byte)_current);
                _current = 0;
                _used = 0;
            }

            return [.. _bytes];
        }

        private void Push(int bit)
        {
            _current |= bit << _used;
            if (++_used == 8)
            {
                _bytes.Add((byte)_current);
                _current = 0;
                _used = 0;
            }
        }
    }

    private static DiagnosticsReporter Reporter(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new DiagnosticsReporter(sink);
    }

    private static long Drain(Stream stream)
    {
        byte[] buffer = new byte[64 * 1024];
        long total = 0;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
        }

        return total;
    }

    // ---- inflation that is within the limits ----

    [TestMethod]
    public void TryInflate_WithTheDeclaredSize_ReturnsExactlyThoseBytes()
    {
        byte[] data = [.. Enumerable.Range(0, 5000).Select(static i => (byte)((i * 31) ^ (i >> 3)))];
        byte[] compressed = Compress(data);
        DiagnosticsReporter reporter = Reporter(out CollectingDiagnosticsSink sink);

        ZlibInflateStatus status = BoundedZlib.TryInflate(new ReadOnlySequence<byte>(compressed), data.Length, PptLimits.Default, reporter, s_location, default, out byte[] output);

        Assert.AreEqual(ZlibInflateStatus.Ok, status);
        CollectionAssert.AreEqual(data, output);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void TryInflate_WithoutADeclaredSize_ReadsToTheEnd_AlsoFromASplitSequence()
    {
        byte[] data = [.. Enumerable.Repeat((byte)7, 40_000), .. Enumerable.Range(0, 300).Select(static i => (byte)i)];
        byte[] compressed = Compress(data);
        ReadOnlySequence<byte> sequence = Segment.Sequence(compressed.AsMemory(0, 10), compressed.AsMemory(10));
        DiagnosticsReporter reporter = Reporter(out _);

        ZlibInflateStatus status = BoundedZlib.TryInflate(sequence, -1, PptLimits.Default, reporter, s_location, default, out byte[] output);

        Assert.AreEqual(ZlibInflateStatus.Ok, status);
        CollectionAssert.AreEqual(data, output);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory)
        {
            Memory = memory;
        }

        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }

        public static ReadOnlySequence<byte> Sequence(ReadOnlyMemory<byte> first, ReadOnlyMemory<byte> second)
        {
            var head = new Segment(first);
            Segment tail = head.Append(second);
            return new ReadOnlySequence<byte>(head, 0, tail, second.Length);
        }
    }

    [TestMethod]
    public void RatioLimit_IsTheLargerOfTheGraceAndTheRatioTimesTheCompressedSize()
    {
        Assert.AreEqual(1024 * 1024, BoundedZlib.RatioLimit(PptLimits.Default, 10));
        Assert.AreEqual(5_000_000L * 1000, BoundedZlib.RatioLimit(PptLimits.Default, 5_000_000));
        Assert.AreEqual(long.MaxValue, BoundedZlib.RatioLimit(PptLimits.Default, long.MaxValue / 2));
    }

    // ---- the bombs ----

    [TestMethod]
    public void OpenRead_OneGibibyteBomb_StopsAtTheSizeLimitWithoutProducingMoreBytes()
    {
        // The bomb inflates to 1 GiB + 1 MiB: more than the default limit, with a ratio (about 159) below the default ratio limit.
        long matches = (OneGiB + (1024 * 1024)) / MatchLength;
        byte[] bomb = Bomb(matches, out long inflated);
        Assert.IsGreaterThan(OneGiB, inflated);
        DiagnosticsReporter reporter = Reporter(out CollectingDiagnosticsSink sink);
        using var source = new MemoryStream(bomb);
        using BoundedZlibStream stream = BoundedZlib.OpenRead(source, bomb.Length, PptLimits.Default, reporter, s_location);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Drain(stream));

        Assert.AreEqual(PptLimits.DecompressedBlobBytesId, exception.LimitId);
        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.IsLessThanOrEqualTo(OneGiB, stream.BytesProduced, "no byte beyond the limit is handed out");
        Assert.AreEqual(OneGiB, stream.Limit);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Drain(stream), "the stream stays faulted");
    }

    [TestMethod]
    public void TryInflate_Bomb_IsStoppedByTheSizeLimitAlsoWithoutADeclaredSize()
    {
        // A smaller limit keeps the test fast: 4 MiB of output against a 2 MiB limit, ratio about 159.
        long matches = (4L * 1024 * 1024) / MatchLength;
        byte[] bomb = Bomb(matches, out _);
        PptLimits limits = PptLimits.Default with { MaxDecompressedBlobBytes = 2L * 1024 * 1024 };
        DiagnosticsReporter reporter = Reporter(out _);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => BoundedZlib.TryInflate(new ReadOnlySequence<byte>(bomb), -1, limits, reporter, s_location, default, out _));

        Assert.AreEqual(PptLimits.DecompressedBlobBytesId, exception.LimitId);
    }

    [TestMethod]
    public void TryInflate_BombOverTheRatioLimit_IsStoppedByTheRatio()
    {
        // Ratio limit 20 with the 1 MiB grace: the output must stay within max(1 MiB, 20 * compressed size). The bomb produces 8 MiB.
        long matches = (8L * 1024 * 1024) / MatchLength;
        byte[] bomb = Bomb(matches, out long inflated);
        PptLimits limits = PptLimits.Default with { MaxZlibExpansionRatio = 20 };
        long allowed = Math.Max(1024 * 1024, 20L * bomb.Length);
        Assert.IsLessThan(inflated, allowed, "the fixture must exceed the ratio limit");
        DiagnosticsReporter reporter = Reporter(out _);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => BoundedZlib.TryInflate(new ReadOnlySequence<byte>(bomb), -1, limits, reporter, s_location, default, out _));

        Assert.AreEqual(PptLimits.ZlibExpansionRatioId, exception.LimitId);
    }

    [TestMethod]
    public void TryInflate_DeclaredSizeAboveTheSizeLimit_ThrowsBeforeAnythingIsAllocatedOrInflated()
    {
        byte[] compressed = Compress([1, 2, 3]);
        DiagnosticsReporter reporter = Reporter(out _);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => BoundedZlib.TryInflate(new ReadOnlySequence<byte>(compressed), 3L * OneGiB, PptLimits.Default, reporter, s_location, default, out _));

        Assert.AreEqual(PptLimits.DecompressedBlobBytesId, exception.LimitId);
    }

    [TestMethod]
    public void TryInflate_DeclaredSizeBeyondWhatTheRatioAllows_ThrowsTheRatioLimit()
    {
        byte[] compressed = Compress([1, 2, 3]);
        DiagnosticsReporter reporter = Reporter(out _);

        // 900 MiB is below the size limit, but a 11-byte payload may not claim it: max(1 MiB, 11 * 1000) is far below.
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => BoundedZlib.TryInflate(new ReadOnlySequence<byte>(compressed), 900L * 1024 * 1024, PptLimits.Default, reporter, s_location, default, out _));

        Assert.AreEqual(PptLimits.ZlibExpansionRatioId, exception.LimitId);
    }

    [TestMethod]
    public void TryInflate_ChargesTheTotalUncompressedBudget()
    {
        byte[] data = new byte[100_000];
        byte[] compressed = Compress(data);
        ResourceLimits limits = ResourceLimits.Server with { MaxTotalUncompressedBytes = 50_000 };
        using var scope = new OperationScope(limits, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => BoundedZlib.TryInflate(new ReadOnlySequence<byte>(compressed), data.Length, PptLimits.Default, scope.Diagnostics, s_location, default, out _, scope.Budget));

        Assert.AreEqual(LimitIds.MaxTotalUncompressedBytes, exception.LimitId);
    }

    // ---- damaged data ----

    [TestMethod]
    public void TryInflate_Garbage_ReportsPS2210AsAWarningAndReturnsCorrupt()
    {
        byte[] garbage = [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07];
        DiagnosticsReporter reporter = Reporter(out CollectingDiagnosticsSink sink);

        ZlibInflateStatus status = BoundedZlib.TryInflate(new ReadOnlySequence<byte>(garbage), 100, PptLimits.Default, reporter, s_location, default, out byte[] output);

        Assert.AreEqual(ZlibInflateStatus.Corrupt, status);
        Assert.AreEqual(0, output.Length);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS2210", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void TryInflate_EmptyInput_IsCorrupt()
    {
        DiagnosticsReporter reporter = Reporter(out CollectingDiagnosticsSink sink);

        ZlibInflateStatus status = BoundedZlib.TryInflate(ReadOnlySequence<byte>.Empty, -1, PptLimits.Default, reporter, s_location, default, out _);

        Assert.AreEqual(ZlibInflateStatus.Corrupt, status);
        Assert.AreEqual("PS2210", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    [DataRow(99)]
    [DataRow(101)]
    public void TryInflate_OutputOfAnotherSizeThanDeclared_ReportsPS2210AndReturnsSizeMismatch(int declared)
    {
        byte[] compressed = Compress(new byte[100]);
        DiagnosticsReporter reporter = Reporter(out CollectingDiagnosticsSink sink);

        ZlibInflateStatus status = BoundedZlib.TryInflate(new ReadOnlySequence<byte>(compressed), declared, PptLimits.Default, reporter, s_location, default, out byte[] output);

        Assert.AreEqual(ZlibInflateStatus.SizeMismatch, status);
        Assert.AreEqual(0, output.Length);
        Assert.AreEqual("PS2210", sink.Diagnostics[0].Code.Value);
    }

    // ---- cancellation ----

    [TestMethod]
    public void TryInflate_CanceledToken_Throws()
    {
        byte[] compressed = Compress(new byte[1000]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        DiagnosticsReporter reporter = Reporter(out _);

        _ = Assert.ThrowsExactly<OperationCanceledException>(
            () => BoundedZlib.TryInflate(new ReadOnlySequence<byte>(compressed), 1000, PptLimits.Default, reporter, s_location, cancellation.Token, out _));
    }

    [TestMethod]
    public void OpenRead_LeavesTheSourceOpenOnlyWhenAsked()
    {
        byte[] compressed = Compress(new byte[10]);
        DiagnosticsReporter reporter = Reporter(out _);
        var kept = new MemoryStream(compressed);
        var owned = new MemoryStream(compressed);

        BoundedZlib.OpenRead(kept, compressed.Length, PptLimits.Default, reporter, leaveOpen: true).Dispose();
        BoundedZlib.OpenRead(owned, compressed.Length, PptLimits.Default, reporter).Dispose();

        Assert.IsTrue(kept.CanRead);
        Assert.IsFalse(owned.CanRead);
        kept.Dispose();
    }
}
