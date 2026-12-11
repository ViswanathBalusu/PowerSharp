// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable CA1835 // The array overloads of ReadAsync are under test as well as the memory overloads.
#pragma warning disable CA2022 // Reads that fail or are cancelled have no result to check.

using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="LimitedReadStream"/> and <see cref="DecompressionMonitorStream"/> (T05.02.05, FR-DIA-164, FR-DIA-165, spec 05
/// section 6.3): exact-limit reads, one byte over, the 1 MiB ratio grace, a deflate stream and a one-kilobyte input that expands
/// without bound, charging of the cumulative total, synchronous, span and asynchronous reads, cancellation, and the absence of
/// allocations per read.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MonitoredStreamTests
{
    private const long Mebibyte = 1024 * 1024;

    private static readonly DiagnosticLocation s_location = new(PartName: "/ppt/media/image1.png");

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        var sink = new CollectingDiagnosticsSink();
        var budget = new ResourceBudget(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation);
        return (budget, sink);
    }

    /// <summary>Limits under which only the one limit that a test sets can fail: a huge ratio and a huge total.</summary>
    private static ResourceLimits Lenient(long entry = 1L << 40, long total = 1L << 41, double ratio = 1e12)
    {
        return ResourceLimits.Server with
        {
            MaxEntryUncompressedBytes = entry,
            MaxTotalUncompressedBytes = total,
            MaxCompressionRatio = ratio,
        };
    }

    private static (DecompressionMonitorStream Stream, CountingStream Input) Monitor(
        ResourceBudget budget,
        long outputLength,
        int inputLength = 1024,
        long? declaredSize = null)
    {
        var input = new CountingStream(new MemoryStream(new byte[inputLength]));
        var stream = new DecompressionMonitorStream(new FakeDecompressor(input, outputLength), input, budget, declaredSize, s_location);
        return (stream, input);
    }

    private static void AssertFailure(
        ResourceLimitExceededException exception,
        CollectingDiagnosticsSink sink,
        LimitId id,
        long configured,
        long observed)
    {
        Assert.AreEqual(id, exception.LimitId);
        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(configured, exception.ConfiguredValue);
        Assert.AreEqual(observed, exception.ObservedValue);
        Assert.AreEqual(s_location, exception.Location);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.Diagnostics[0].Severity);
        Assert.AreEqual(s_location, sink.Diagnostics[0].Location);
        Assert.Contains(id.Name, sink.Diagnostics[0].Message, StringComparison.Ordinal);
    }

    private static byte[] CompressZeros(long length)
    {
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            byte[] zeros = new byte[64 * 1024];
            for (long written = 0; written < length; written += zeros.Length)
            {
                deflate.Write(zeros, 0, (int)Math.Min(zeros.Length, length - written));
            }
        }

        return compressed.ToArray();
    }

    // ================================================================ LimitedReadStream (FR-DIA-164)

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_Constructor_RejectsBadArguments()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        using var stream = new MemoryStream();
        using var writeOnly = new WriteOnlyStream();
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => new LimitedReadStream(null!, 1, LimitIds.MaxInputBytes, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LimitedReadStream(stream, 1, LimitIds.MaxInputBytes, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LimitedReadStream(stream, -1, LimitIds.MaxInputBytes, reporter));
        Assert.Throws<ArgumentException>(() => new LimitedReadStream(stream, 1, default, reporter));
        Assert.ThrowsExactly<ArgumentException>(() => new LimitedReadStream(writeOnly, 1, LimitIds.MaxInputBytes, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LimitedReadStream(stream, null!, LimitIds.MaxInputBytes));
        Assert.ThrowsExactly<ArgumentException>(() => new LimitedReadStream(stream, budget, new LimitId("NoSuchLimit")));
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_BudgetConstructor_TakesTheLimitFromTheBudget()
    {
        (ResourceBudget budget, _) = Create(ResourceLimits.Server with { MaxInputBytes = 4096 });
        using var stream = new LimitedReadStream(new PatternStream(10), budget, LimitIds.MaxInputBytes, s_location);

        Assert.AreEqual(4096, stream.MaxBytes);
        Assert.AreEqual(LimitIds.MaxInputBytes, stream.LimitId);
        Assert.AreEqual(0, stream.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(10)]
    [DataRow(64)]
    public void Limited_InputExactlyAtTheLimit_ReturnsEveryByteThenZero(int bufferSize)
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        using var stream = new LimitedReadStream(new PatternStream(10), 10, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        using var received = new MemoryStream();
        byte[] buffer = new byte[bufferSize];

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            received.Write(buffer, 0, read);
        }

        Assert.AreEqual(10, received.Length);
        Assert.IsTrue(PatternStream.Matches(received.ToArray(), 0));
        Assert.AreEqual(10, stream.BytesRead);
        Assert.AreEqual(0, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_InputOneByteOverTheLimit_ReturnsTheLimitThenFailsWithoutTheExcess()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var inner = new PatternStream(11);
        using var stream = new LimitedReadStream(inner, 10, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        byte[] buffer = new byte[64];

        int first = stream.Read(buffer, 0, buffer.Length);
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, buffer.Length));

        Assert.AreEqual(10, first);
        Assert.IsTrue(PatternStream.Matches(buffer.AsSpan(0, first), 0));
        Assert.AreEqual(10, stream.BytesRead);
        AssertFailure(thrown, sink, LimitIds.MaxInputBytes, 10, 11);
        Assert.AreEqual(11, inner.Delivered, "Only the single probe byte was read beyond the limit.");
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_HugeInput_IsStoppedAtTheLimitAndNeverCopiedBeyondIt()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var inner = new PatternStream(100 * Mebibyte);
        using var stream = new LimitedReadStream(inner, 1000, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        using var destination = new MemoryStream();

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.CopyTo(destination));

        Assert.AreEqual(1000, destination.Length);
        Assert.AreEqual(1001, inner.Delivered);
        AssertFailure(thrown, sink, LimitIds.MaxInputBytes, 1000, 1001);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_AfterAFailure_EveryReadThrowsTheSameExceptionAndReportsOnce()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        using var stream = new LimitedReadStream(new PatternStream(50), 5, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        byte[] buffer = new byte[16];
        Assert.AreEqual(5, stream.Read(buffer, 0, buffer.Length));

        ResourceLimitExceededException first = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, buffer.Length));
        ResourceLimitExceededException second = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, buffer.Length));
        ResourceLimitExceededException viaByte = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.ReadByte());

        Assert.AreSame(first, second);
        Assert.AreSame(first, viaByte);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_ZeroLimit_AllowsAnEmptyInputAndFailsOnTheFirstByte()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        using var empty = new LimitedReadStream(new PatternStream(0), 0, LimitIds.MaxInputBytes, budget.Diagnostics);
        using var one = new LimitedReadStream(new PatternStream(1), 0, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);

        Assert.AreEqual(-1, empty.ReadByte());
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => one.ReadByte());

        AssertFailure(thrown, sink, LimitIds.MaxInputBytes, 0, 1);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_EmptyBuffer_ReturnsZeroWithoutReadingTheInner()
    {
        (ResourceBudget budget, _) = Create();
        var inner = new PatternStream(10);
        using var stream = new LimitedReadStream(inner, 10, LimitIds.MaxInputBytes, budget.Diagnostics);

        Assert.AreEqual(0, stream.Read(Span<byte>.Empty));
        Assert.AreEqual(0, stream.Read(new byte[4], 2, 0));
        Assert.AreEqual(0, inner.ReadCalls);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_ReadByteAndSpanReads_StopAtTheLimit()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        using var stream = new LimitedReadStream(new PatternStream(4), 3, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);

        Assert.AreEqual(0, stream.ReadByte());
        Span<byte> two = stackalloc byte[2];
        Assert.AreEqual(2, stream.Read(two));
        Assert.AreEqual(1, two[0]);
        Assert.AreEqual(2, two[1]);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.ReadByte());
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Async_ExactLimitSucceedsAndOneOverFails()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        await using var exact = new LimitedReadStream(new PatternStream(10), 10, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        byte[] buffer = new byte[64];

        Assert.AreEqual(10, await exact.ReadAsync(buffer.AsMemory()));
        Assert.AreEqual(0, await exact.ReadAsync(buffer.AsMemory()));
        Assert.AreEqual(0, await exact.ReadAsync(buffer, 0, buffer.Length, CancellationToken.None));
        Assert.AreEqual(0, sink.Count);

        await using var over = new LimitedReadStream(new PatternStream(11), 10, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        Assert.AreEqual(10, await over.ReadAsync(buffer, 0, buffer.Length, CancellationToken.None));
        ResourceLimitExceededException thrown = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () => await over.ReadAsync(buffer.AsMemory()));
        ResourceLimitExceededException again = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () => await over.ReadAsync(buffer.AsMemory()));

        AssertFailure(thrown, sink, LimitIds.MaxInputBytes, 10, 11);
        Assert.AreSame(thrown, again);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Async_CopyToAsyncStopsAtTheLimit()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        await using var stream = new LimitedReadStream(new PatternStream(10 * Mebibyte), 5000, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        using var destination = new MemoryStream();

        ResourceLimitExceededException thrown = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () => await stream.CopyToAsync(destination));

        Assert.AreEqual(5000, destination.Length);
        AssertFailure(thrown, sink, LimitIds.MaxInputBytes, 5000, 5001);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Async_CancelledTokenFailsBeforeReadingAndLeavesTheCountUnchanged()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var inner = new PatternStream(10);
        await using var stream = new LimitedReadStream(inner, 10, LimitIds.MaxInputBytes, budget.Diagnostics);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await stream.ReadAsync(new byte[4].AsMemory(), source.Token));

        Assert.AreEqual(0, stream.BytesRead);
        Assert.AreEqual(0, inner.ReadCalls);
        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(4, await stream.ReadAsync(new byte[4].AsMemory()), "A cancelled read does not fault the stream.");
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Async_CancellationWhileTheInnerReadWaitsPropagatesAndCountsNothing()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var inner = new GatedStream();
        await using var stream = new LimitedReadStream(inner, 100, LimitIds.MaxInputBytes, budget.Diagnostics);
        using var source = new CancellationTokenSource();
        byte[] buffer = new byte[16];

        ValueTask<int> pending = stream.ReadAsync(buffer.AsMemory(), source.Token);
        Assert.IsFalse(pending.IsCompleted);
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await pending);
        Assert.AreEqual(0, stream.BytesRead);
        Assert.AreEqual(0, sink.Count);

        ValueTask<int> next = stream.ReadAsync(buffer.AsMemory());
        inner.Release(5);
        Assert.AreEqual(5, await next);
        Assert.AreEqual(5, stream.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Async_ReadThatWaitsAndCompletesIsCountedAgainstTheLimit()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create();
        var inner = new GatedStream();
        await using var stream = new LimitedReadStream(inner, 8, LimitIds.MaxInputBytes, budget.Diagnostics, s_location);
        byte[] buffer = new byte[16];

        ValueTask<int> pending = stream.ReadAsync(buffer.AsMemory());
        Assert.IsFalse(pending.IsCompleted);
        inner.Release(16);

        Assert.AreEqual(8, await pending, "The read was shortened to the limit before it was issued.");
        ValueTask<int> probe = stream.ReadAsync(buffer.AsMemory());
        inner.Release(1);
        ResourceLimitExceededException thrown = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () => await probe);
        AssertFailure(thrown, sink, LimitIds.MaxInputBytes, 8, 9);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public void Limited_StreamShape_IsReadOnlyAndNotSeekable()
    {
        (ResourceBudget budget, _) = Create();
        using var stream = new LimitedReadStream(new PatternStream(1), 1, LimitIds.MaxInputBytes, budget.Diagnostics);

        Assert.IsTrue(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        stream.Flush();
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Dispose_ClosesTheInnerStreamUnlessToldToLeaveItOpen()
    {
        (ResourceBudget budget, _) = Create();
        var closed = new PatternStream(1);
        var open = new PatternStream(1);
        var asyncClosed = new PatternStream(1);

        new LimitedReadStream(closed, 1, LimitIds.MaxInputBytes, budget.Diagnostics).Dispose();
        new LimitedReadStream(open, 1, LimitIds.MaxInputBytes, budget.Diagnostics, leaveOpen: true).Dispose();
        await new LimitedReadStream(asyncClosed, 1, LimitIds.MaxInputBytes, budget.Diagnostics).DisposeAsync();

        Assert.IsTrue(closed.Disposed);
        Assert.IsFalse(open.Disposed);
        Assert.IsTrue(asyncClosed.Disposed);
        using var again = new LimitedReadStream(new PatternStream(1), 1, LimitIds.MaxInputBytes, budget.Diagnostics);
        again.Dispose();
        Assert.IsFalse(again.CanRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-164")]
    public async Task Limited_Reads_DoNotAllocate()
    {
        (ResourceBudget budget, _) = Create();
        using var stream = new LimitedReadStream(new PatternStream(long.MaxValue), long.MaxValue, LimitIds.MaxInputBytes, budget.Diagnostics);
        byte[] buffer = new byte[256];
        for (int i = 0; i < 100; i++)
        {
            _ = stream.Read(buffer.AsSpan());
            _ = await stream.ReadAsync(buffer.AsMemory());
        }

        // A real per-read allocation shows in every attempt; a one-off allocation of the runtime (tiered compilation under load) in one only.
        long allocated = long.MaxValue;
        for (int attempt = 0; attempt < 5 && allocated != 0; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5000; i++)
            {
                _ = stream.Read(buffer.AsSpan());
                _ = stream.ReadByte();
                _ = await stream.ReadAsync(buffer.AsMemory());
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.AreEqual(0, allocated);
    }

    // ================================================================ DecompressionMonitorStream (FR-DIA-165)

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_Constructor_RejectsBadArguments()
    {
        (ResourceBudget budget, _) = Create();
        using var input = new CountingStream(new MemoryStream());
        using var stream = new MemoryStream();
        using var writeOnly = new WriteOnlyStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => new DecompressionMonitorStream(null!, input, budget));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DecompressionMonitorStream(stream, null!, budget));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DecompressionMonitorStream(stream, input, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DecompressionMonitorStream(stream, input, budget, -1));
        Assert.ThrowsExactly<ArgumentException>(() => new DecompressionMonitorStream(writeOnly, input, budget));
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_EntryLimit_IsTheConfiguredLimitOrTheSmallerDeclaredSize()
    {
        (ResourceBudget budget, _) = Create(Lenient(entry: 1000));

        (DecompressionMonitorStream none, _) = Monitor(budget, 0);
        (DecompressionMonitorStream smaller, _) = Monitor(budget, 0, declaredSize: 400);
        (DecompressionMonitorStream larger, _) = Monitor(budget, 0, declaredSize: 5000);

        Assert.AreEqual(1000, none.EntryLimit);
        Assert.AreEqual(400, smaller.EntryLimit);
        Assert.AreEqual(1000, larger.EntryLimit);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(100)]
    [DataRow(4096)]
    public void Monitor_EntryExactlyAtTheLimit_ReturnsEveryByteThenZeroAndChargesTheTotal(int bufferSize)
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 300));
        (DecompressionMonitorStream stream, _) = Monitor(budget, 300);
        using DecompressionMonitorStream owned = stream;
        byte[] buffer = new byte[bufferSize];
        long total = 0;

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
        }

        Assert.AreEqual(300, total);
        Assert.AreEqual(300, stream.BytesProduced);
        Assert.AreEqual(300, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        Assert.AreEqual(0, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_EntryLargerThanTheLimit_FailsOnTheExcessByteWithoutReturningIt()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 300));
        (DecompressionMonitorStream stream, _) = Monitor(budget, 301);
        using DecompressionMonitorStream owned = stream;
        byte[] buffer = new byte[4096];

        int first = stream.Read(buffer, 0, buffer.Length);
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, buffer.Length));

        Assert.AreEqual(300, first);
        Assert.AreEqual(300, stream.BytesProduced);
        Assert.AreEqual(300, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        AssertFailure(thrown, sink, LimitIds.MaxEntryUncompressedBytes, 300, 301);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_UnboundedExpansionAgainstTheEntryLimit_StopsAtTheLimit()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 2 * Mebibyte));
        var input = new CountingStream(new MemoryStream(new byte[(int)Mebibyte]));
        var decompressor = new FakeDecompressor(input, 1L << 30);
        using var stream = new DecompressionMonitorStream(decompressor, input, budget, location: s_location);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.CopyTo(Stream.Null));

        AssertFailure(thrown, sink, LimitIds.MaxEntryUncompressedBytes, 2 * Mebibyte, (2 * Mebibyte) + 1);
        Assert.AreEqual((2 * Mebibyte) + 1, decompressor.Delivered, "Only the probe byte was produced beyond the limit.");
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_KilobyteInputExpandingToAGigabyte_FailsOnTheRatioAfterTheFirstMebibyte()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(ResourceLimits.Server);
        (DecompressionMonitorStream stream, CountingStream input) = Monitor(budget, 1L << 30, inputLength: 1024);
        using DecompressionMonitorStream owned = stream;
        byte[] buffer = new byte[64 * 1024];
        long returned = 0;

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                returned += read;
            }
        });

        Assert.AreEqual(1024, input.BytesRead);
        Assert.AreEqual(Mebibyte, returned, "Exactly the exempt first mebibyte was returned.");
        Assert.AreEqual(Mebibyte, stream.BytesProduced);
        long ratio = (long)Math.Ceiling((double)(Mebibyte + buffer.Length) / 1024);
        AssertFailure(thrown, sink, LimitIds.MaxCompressionRatio, 1000, ratio);
        Assert.AreEqual(Mebibyte, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_RatioIsNotCheckedForTheFirstMebibyteAndIsCheckedForTheNextByte()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(ratio: 100));
        (DecompressionMonitorStream stream, _) = Monitor(budget, Mebibyte + 1, inputLength: 1);
        using DecompressionMonitorStream owned = stream;
        byte[] buffer = new byte[(int)Mebibyte];

        Assert.AreEqual((int)Mebibyte, stream.Read(buffer, 0, buffer.Length), "A ratio of a million is exempt up to 1 MiB.");
        Assert.AreEqual(0, sink.Count);
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, 1));

        AssertFailure(thrown, sink, LimitIds.MaxCompressionRatio, 100, Mebibyte + 1);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_NothingConsumed_CountsAsOneByteForTheRatio()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(ratio: 4));
        var input = new CountingStream(new MemoryStream());
        var decompressor = new FakeDecompressor(input, (4 * Mebibyte) + 1);
        using var stream = new DecompressionMonitorStream(decompressor, input, budget, location: s_location);
        byte[] buffer = new byte[(int)Mebibyte];

        Assert.AreEqual((int)Mebibyte, stream.Read(buffer, 0, buffer.Length));
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, buffer.Length));

        AssertFailure(thrown, sink, LimitIds.MaxCompressionRatio, 4, 2 * Mebibyte);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_RatioBelowTheLimit_PassesPastTheFirstMebibyte()
    {
        // 4 MiB produced from a 1 MiB input is ratio 4, which is within ratio 4 (the limit itself is allowed).
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(ratio: 4));
        var input = new CountingStream(new MemoryStream(new byte[(int)Mebibyte]));
        using var stream = new DecompressionMonitorStream(new FakeDecompressor(input, 4 * Mebibyte), input, budget, location: s_location);
        long total = 0;
        byte[] buffer = new byte[64 * 1024];

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
        }

        Assert.AreEqual(4 * Mebibyte, total);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_DeflateBomb_FailsOnTheRatioNearTheFirstMebibyte()
    {
        // Deflate cannot expand by more than about 1032 times, so a one-kilobyte input yields at most about a megabyte; 8 MiB of zeros
        // from roughly 8 KiB is the physically possible form of the bomb, and the fake decompressor covers one kilobyte to a gigabyte.
        byte[] compressed = CompressZeros(8 * Mebibyte);
        Assert.IsLessThan(16 * 1024, compressed.Length);
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(ResourceLimits.Untrusted);
        var input = new CountingStream(new MemoryStream(compressed));
        using var stream = new DecompressionMonitorStream(new DeflateStream(input, CompressionMode.Decompress), input, budget, location: s_location);
        byte[] buffer = new byte[64 * 1024];

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            while (stream.Read(buffer, 0, buffer.Length) > 0)
            {
            }
        });

        Assert.AreEqual(LimitIds.MaxCompressionRatio, thrown.LimitId);
        Assert.AreEqual(100, thrown.ConfiguredValue);
        Assert.IsGreaterThan(100, thrown.ObservedValue);
        Assert.IsLessThanOrEqualTo(Mebibyte + buffer.Length, stream.BytesProduced);
        Assert.IsLessThanOrEqualTo(compressed.Length, stream.BytesConsumed);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_LegitimateDeflateEntry_ReadsBackIntactWithItsCountsAndCharges()
    {
        byte[] original = new byte[300_000];
        new Random(1234).NextBytes(original);
        using var compressedStream = new MemoryStream();
        using (var deflate = new DeflateStream(compressedStream, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(original, 0, original.Length);
        }

        byte[] compressed = compressedStream.ToArray();
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(ResourceLimits.Untrusted);
        var input = new CountingStream(new MemoryStream(compressed));
        using var stream = new DecompressionMonitorStream(new DeflateStream(input, CompressionMode.Decompress), input, budget, original.Length, s_location);
        using var result = new MemoryStream();

        stream.CopyTo(result);

        CollectionAssert.AreEqual(original, result.ToArray());
        Assert.AreEqual(original.Length, stream.BytesProduced);
        Assert.AreEqual(compressed.Length, stream.BytesConsumed);
        Assert.AreEqual(original.Length, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_DeclaredSize_IsTheEntryLimitWhenSmaller()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient());
        (DecompressionMonitorStream exact, _) = Monitor(budget, 100, declaredSize: 100);
        (DecompressionMonitorStream over, _) = Monitor(budget, 101, declaredSize: 100);
        using DecompressionMonitorStream ownedExact = exact;
        using DecompressionMonitorStream ownedOver = over;
        byte[] buffer = new byte[256];

        Assert.AreEqual(100, exact.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, exact.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(100, over.Read(buffer, 0, buffer.Length));
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => over.Read(buffer, 0, buffer.Length));

        AssertFailure(thrown, sink, LimitIds.MaxEntryUncompressedBytes, 100, 101);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_TotalUncompressedBytes_AreChargedCumulativelyAcrossEntriesOfOneBudget()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 600, total: 1000));
        (DecompressionMonitorStream first, _) = Monitor(budget, 600);
        (DecompressionMonitorStream second, _) = Monitor(budget, 600);
        using DecompressionMonitorStream ownedFirst = first;
        using DecompressionMonitorStream ownedSecond = second;
        byte[] buffer = new byte[100];

        int total = 0;
        int read;
        while ((read = first.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
        }

        Assert.AreEqual(600, total);
        Assert.AreEqual(600, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));

        total = 0;
        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            int chunk;
            while ((chunk = second.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += chunk;
            }
        });

        Assert.AreEqual(400, total, "Four chunks of the second entry fit into what is left of the total.");
        Assert.AreEqual(1000, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes), "The failed charge did not change the total.");
        AssertFailure(thrown, sink, LimitIds.MaxTotalUncompressedBytes, 1000, 1100);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_AfterAFailure_EveryReadThrowsTheSameExceptionAndReportsOnce()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 10));
        (DecompressionMonitorStream stream, _) = Monitor(budget, 100);
        using DecompressionMonitorStream owned = stream;
        byte[] buffer = new byte[64];
        Assert.AreEqual(10, stream.Read(buffer, 0, buffer.Length));

        ResourceLimitExceededException first = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.Read(buffer, 0, buffer.Length));
        ResourceLimitExceededException second = Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.ReadByte());

        Assert.AreSame(first, second);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_ReadByteAndSpanReads_AreMonitored()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 3));
        (DecompressionMonitorStream stream, _) = Monitor(budget, 4);
        using DecompressionMonitorStream owned = stream;

        Assert.AreEqual(0, stream.ReadByte());
        Span<byte> two = stackalloc byte[8];
        Assert.AreEqual(2, stream.Read(two));
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => stream.ReadByte());
        Assert.AreEqual(3, stream.BytesProduced);
        Assert.AreEqual(1, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Monitor_Async_EntryLimitRatioAndTotalAreEnforced()
    {
        // Entry limit.
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: 300));
        (DecompressionMonitorStream entry, _) = Monitor(budget, 301);
        await using DecompressionMonitorStream ownedEntry = entry;
        byte[] buffer = new byte[4096];
        Assert.AreEqual(300, await entry.ReadAsync(buffer.AsMemory()));
        ResourceLimitExceededException byEntry = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () => await entry.ReadAsync(buffer, 0, buffer.Length, CancellationToken.None));
        AssertFailure(byEntry, sink, LimitIds.MaxEntryUncompressedBytes, 300, 301);

        // Ratio.
        (ResourceBudget ratioBudget, CollectingDiagnosticsSink ratioSink) = Create(ResourceLimits.Server);
        (DecompressionMonitorStream ratio, _) = Monitor(ratioBudget, 1L << 30);
        await using DecompressionMonitorStream ownedRatio = ratio;
        byte[] big = new byte[64 * 1024];
        ResourceLimitExceededException byRatio = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () =>
        {
            while (await ratio.ReadAsync(big.AsMemory()) > 0)
            {
            }
        });
        AssertFailure(byRatio, ratioSink, LimitIds.MaxCompressionRatio, 1000, (long)Math.Ceiling((double)(Mebibyte + big.Length) / 1024));
        Assert.AreEqual(Mebibyte, ratio.BytesProduced);

        // Total.
        (ResourceBudget totalBudget, CollectingDiagnosticsSink totalSink) = Create(Lenient(entry: 600, total: 1000));
        (DecompressionMonitorStream a, _) = Monitor(totalBudget, 600);
        (DecompressionMonitorStream b, _) = Monitor(totalBudget, 600);
        await using DecompressionMonitorStream ownedA = a;
        await using DecompressionMonitorStream ownedB = b;
        Assert.AreEqual(600, await a.ReadAsync(new byte[600].AsMemory()));
        ResourceLimitExceededException byTotal = await Assert.ThrowsExactlyAsync<ResourceLimitExceededException>(async () => await b.ReadAsync(new byte[600].AsMemory()));
        AssertFailure(byTotal, totalSink, LimitIds.MaxTotalUncompressedBytes, 1000, 1200);
        Assert.AreEqual(600, totalBudget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Monitor_Async_ExactLimitSucceedsWithADeflateStream()
    {
        byte[] original = new byte[200_000];
        new Random(7).NextBytes(original);
        using var compressedStream = new MemoryStream();
        using (var deflate = new DeflateStream(compressedStream, CompressionLevel.Fastest, leaveOpen: true))
        {
            await deflate.WriteAsync(original);
        }

        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient(entry: original.Length));
        var input = new CountingStream(new MemoryStream(compressedStream.ToArray()));
        await using var stream = new DecompressionMonitorStream(new DeflateStream(input, CompressionMode.Decompress), input, budget, location: s_location);
        using var result = new MemoryStream();

        await stream.CopyToAsync(result);

        CollectionAssert.AreEqual(original, result.ToArray());
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Monitor_Async_CancellationWhileTheDecompressorWaits_CountsAndChargesNothing()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(Lenient());
        var gated = new GatedStream();
        using var input = new CountingStream(new MemoryStream());
        await using var stream = new DecompressionMonitorStream(gated, input, budget, location: s_location);
        using var source = new CancellationTokenSource();
        byte[] buffer = new byte[16];

        ValueTask<int> pending = stream.ReadAsync(buffer.AsMemory(), source.Token);
        Assert.IsFalse(pending.IsCompleted);
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await pending);
        Assert.AreEqual(0, stream.BytesProduced);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
        Assert.AreEqual(0, sink.Count);

        using var already = new CancellationTokenSource();
        await already.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await stream.ReadAsync(buffer.AsMemory(), already.Token));
        Assert.AreEqual(1, gated.ReadCalls, "The pre-cancelled read never reached the decompressor.");

        ValueTask<int> next = stream.ReadAsync(buffer.AsMemory());
        gated.Release(6);
        Assert.AreEqual(6, await next, "A cancelled read does not fault the stream.");
        Assert.AreEqual(6, budget.GetCharged(LimitIds.MaxTotalUncompressedBytes));
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Monitor_StreamShape_IsReadOnlyAndNotSeekable()
    {
        (ResourceBudget budget, _) = Create();
        (DecompressionMonitorStream stream, _) = Monitor(budget, 1);
        using DecompressionMonitorStream owned = stream;

        Assert.IsTrue(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        long grace = DecompressionMonitorStream.RatioGraceBytes;
        Assert.AreEqual(Mebibyte, grace);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        stream.Flush();
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Monitor_Dispose_ClosesTheDecompressorButNeverTheCountedInput()
    {
        (ResourceBudget budget, _) = Create();
        var decompressed = new PatternStream(1);
        var kept = new PatternStream(1);
        var asyncClosed = new PatternStream(1);
        var inputInner = new PatternStream(1);
        var input = new CountingStream(inputInner);

        new DecompressionMonitorStream(decompressed, input, budget).Dispose();
        new DecompressionMonitorStream(kept, input, budget, leaveOpen: true).Dispose();
        await new DecompressionMonitorStream(asyncClosed, input, budget).DisposeAsync();

        Assert.IsTrue(decompressed.Disposed);
        Assert.IsFalse(kept.Disposed);
        Assert.IsTrue(asyncClosed.Disposed);
        Assert.IsFalse(inputInner.Disposed);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Monitor_Reads_DoNotAllocate()
    {
        (ResourceBudget budget, _) = Create(Lenient(entry: long.MaxValue, total: long.MaxValue));
        var input = new CountingStream(new MemoryStream(new byte[16]));
        using var stream = new DecompressionMonitorStream(new FakeDecompressor(input, long.MaxValue), input, budget);
        byte[] buffer = new byte[256];
        for (int i = 0; i < 100; i++)
        {
            _ = stream.Read(buffer.AsSpan());
            _ = await stream.ReadAsync(buffer.AsMemory());
        }

        // A real per-read allocation shows in every attempt; a one-off allocation of the runtime (tiered compilation under load) in one only.
        long allocated = long.MaxValue;
        for (int attempt = 0; attempt < 5 && allocated != 0; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4000; i++)
            {
                _ = stream.Read(buffer.AsSpan());
                _ = stream.ReadByte();
                _ = await stream.ReadAsync(buffer.AsMemory());
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.AreEqual(0, allocated);
    }

    /// <summary>A stream that can only be written, to test the readable-stream argument check.</summary>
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
