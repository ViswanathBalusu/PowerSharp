// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable CA1835 // The array overloads of ReadAsync and WriteAsync are under test as well as the memory overloads.

using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Tests.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.IO;

/// <summary>
/// Tests of <see cref="CountingStream"/> (T05.02.05, spec 05 section 6.3): the counts of every read and write path, forwarding of
/// the stream shape and of seeking, disposal, and the absence of allocations.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CountingStreamTests
{
    private static byte[] Data(int length)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = (byte)(i % 251);
        }

        return data;
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Constructor_NullStream_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CountingStream(null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Read_EveryOverload_CountsTheBytesReturned()
    {
        using var stream = new CountingStream(new MemoryStream(Data(100)));
        byte[] buffer = new byte[40];

        Assert.AreEqual(40, stream.Read(buffer, 0, 40));
        Assert.AreEqual(40, stream.BytesRead);
        Assert.AreEqual(20, stream.Read(buffer.AsSpan(0, 20)));
        Assert.AreEqual(60, stream.BytesRead);
        Assert.AreEqual(60, stream.ReadByte());
        Assert.AreEqual(61, stream.BytesRead);
        Assert.AreEqual(39, stream.Read(buffer, 0, 40));
        Assert.AreEqual(100, stream.BytesRead);
        Assert.AreEqual(0, stream.BytesWritten);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Read_AtTheEnd_CountsNothing()
    {
        using var stream = new CountingStream(new MemoryStream(Data(3)));
        byte[] buffer = new byte[8];

        Assert.AreEqual(3, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(-1, stream.ReadByte());
        Assert.AreEqual(3, stream.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task ReadAsync_EveryOverload_CountsTheBytesReturned()
    {
        await using var stream = new CountingStream(new MemoryStream(Data(100)));
        byte[] buffer = new byte[40];

        Assert.AreEqual(40, await stream.ReadAsync(buffer.AsMemory()));
        Assert.AreEqual(40, stream.BytesRead);
        Assert.AreEqual(40, await stream.ReadAsync(buffer, 0, 40, CancellationToken.None));
        Assert.AreEqual(80, stream.BytesRead);
        Assert.AreEqual(20, await stream.ReadAsync(buffer.AsMemory()));
        Assert.AreEqual(100, stream.BytesRead);
        Assert.AreEqual(0, await stream.ReadAsync(buffer.AsMemory()));
        Assert.AreEqual(100, stream.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task ReadAsync_CancelledOrWaiting_CountsNothingUntilTheReadCompletes()
    {
        var gated = new GatedStream();
        await using var stream = new CountingStream(gated);
        using var source = new CancellationTokenSource();
        byte[] buffer = new byte[16];

        ValueTask<int> pending = stream.ReadAsync(buffer.AsMemory(), source.Token);
        Assert.IsFalse(pending.IsCompleted);
        Assert.AreEqual(0, stream.BytesRead);
        await source.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await pending);
        Assert.AreEqual(0, stream.BytesRead);

        ValueTask<int> next = stream.ReadAsync(buffer.AsMemory());
        gated.Release(9);
        Assert.AreEqual(9, await next);
        Assert.AreEqual(9, stream.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void Write_EveryOverload_CountsTheBytesWritten()
    {
        var target = new MemoryStream();
        using var stream = new CountingStream(target);

        stream.Write(Data(10), 0, 10);
        stream.Write(Data(5).AsSpan());
        stream.WriteByte(1);

        Assert.AreEqual(16, stream.BytesWritten);
        Assert.AreEqual(16, target.Length);
        Assert.AreEqual(0, stream.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task WriteAsync_EveryOverload_CountsTheBytesWritten()
    {
        var target = new MemoryStream();
        await using var stream = new CountingStream(target);

        await stream.WriteAsync(Data(10).AsMemory());
        await stream.WriteAsync(Data(7), 0, 7, CancellationToken.None);
        await stream.FlushAsync();

        Assert.AreEqual(17, stream.BytesWritten);
        Assert.AreEqual(17, target.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void StreamShapeAndSeeking_AreForwardedAndRereadBytesCountAgain()
    {
        using var stream = new CountingStream(new MemoryStream(Data(50)));
        byte[] buffer = new byte[10];

        Assert.IsTrue(stream.CanRead);
        Assert.IsTrue(stream.CanSeek);
        Assert.IsTrue(stream.CanWrite);
        Assert.AreEqual(50, stream.Length);
        Assert.AreEqual(0, stream.Position);
        _ = stream.Read(buffer, 0, buffer.Length);
        Assert.AreEqual(10, stream.Position);
        Assert.AreEqual(0, stream.Seek(0, SeekOrigin.Begin));
        _ = stream.Read(buffer, 0, buffer.Length);
        stream.Position = 40;
        stream.SetLength(45);
        stream.Flush();

        Assert.AreEqual(20, stream.BytesRead, "Bytes that are read twice are counted twice.");
        Assert.AreEqual(45, stream.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public void StreamShape_ForANonSeekableReadOnlyStream_IsForwarded()
    {
        using var stream = new CountingStream(new PatternStream(5));

        Assert.IsTrue(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.IsFalse(stream.CanTimeout);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Dispose_ClosesTheWrappedStreamUnlessToldToLeaveItOpen()
    {
        var closed = new PatternStream(1);
        var open = new PatternStream(1);
        var asyncClosed = new PatternStream(1);
        var asyncOpen = new PatternStream(1);

        new CountingStream(closed).Dispose();
        new CountingStream(open, leaveOpen: true).Dispose();
        await new CountingStream(asyncClosed).DisposeAsync();
        await new CountingStream(asyncOpen, leaveOpen: true).DisposeAsync();

        Assert.IsTrue(closed.Disposed);
        Assert.IsFalse(open.Disposed);
        Assert.IsTrue(asyncClosed.Disposed);
        Assert.IsFalse(asyncOpen.Disposed);
    }

    [TestMethod]
    [Requirement("FR-DIA-165")]
    public async Task Reads_DoNotAllocate()
    {
        using var stream = new CountingStream(new PatternStream(long.MaxValue));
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
}
