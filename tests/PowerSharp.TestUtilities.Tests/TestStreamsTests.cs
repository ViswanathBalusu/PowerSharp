// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The array overloads of ReadAsync and WriteAsync are exercised on purpose: a parser may use either one.
#pragma warning disable CA1835

namespace PowerSharp.Testing.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-024")]
public sealed class TestStreamsTests
{
    private static byte[] Bytes(int count)
    {
        byte[] bytes = new byte[count];
        for (int i = 0; i < count; i++)
        {
            bytes[i] = (byte)(i + 1);
        }

        return bytes;
    }

    private static MemoryStream Source(int count)
    {
        return new MemoryStream(Bytes(count));
    }

    /// <summary>The read paths of a stream, so every wrapper is proved through all of them.</summary>
    public enum ReadPath
    {
        Array,
        Span,
        ArrayAsync,
        MemoryAsync,
    }

    private static async Task<int> ReadOnceAsync(Stream stream, byte[] buffer, ReadPath path)
    {
        switch (path)
        {
            case ReadPath.Array:
                return stream.Read(buffer, 0, buffer.Length);
            case ReadPath.Span:
                return stream.Read(buffer.AsSpan());
            case ReadPath.ArrayAsync:
                return await stream.ReadAsync(buffer, 0, buffer.Length, CancellationToken.None);
            default:
                return await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None);
        }
    }

    // ----- NonSeekable -----

    [TestMethod]
    public void NonSeekable_Wrapper_ReportsNoSeekingButKeepsReadAndWrite()
    {
        using Stream stream = TestStreams.NonSeekable(new MemoryStream());

        Assert.IsFalse(stream.CanSeek);
        Assert.IsTrue(stream.CanRead);
        Assert.IsTrue(stream.CanWrite);
    }

    [TestMethod]
    public void NonSeekable_LengthPositionSeekAndSetLength_ThrowNotSupported()
    {
        using Stream stream = TestStreams.NonSeekable(Source(4));

        Assert.Throws<NotSupportedException>(() => _ = stream.Length);
        Assert.Throws<NotSupportedException>(() => _ = stream.Position);
        Assert.Throws<NotSupportedException>(() => stream.Position = 1);
        Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
    }

    [TestMethod]
    [DataRow(ReadPath.Array)]
    [DataRow(ReadPath.Span)]
    [DataRow(ReadPath.ArrayAsync)]
    [DataRow(ReadPath.MemoryAsync)]
    public async Task NonSeekable_Read_DeliversTheWrappedBytes(ReadPath path)
    {
        using Stream stream = TestStreams.NonSeekable(Source(10));
        byte[] buffer = new byte[10];

        int count = await ReadOnceAsync(stream, buffer, path);

        Assert.AreEqual(10, count);
        CollectionAssert.AreEqual(Bytes(10), buffer);
    }

    [TestMethod]
    public async Task NonSeekable_WriteOverloads_ReachTheWrappedStream()
    {
        var target = new MemoryStream();
        await using Stream stream = TestStreams.NonSeekable(target);

        stream.Write([1, 2], 0, 2);
        stream.Write(new ReadOnlySpan<byte>([3]));
        await stream.WriteAsync(new byte[] { 4 }, 0, 1);
        await stream.WriteAsync(new ReadOnlyMemory<byte>([5, 6]));
        stream.WriteByte(7);

        CollectionAssert.AreEqual(Bytes(7), target.ToArray());
    }

    [TestMethod]
    public void NonSeekable_CopyTo_CopiesEverything()
    {
        using Stream stream = TestStreams.NonSeekable(Source(100_000));
        using var target = new MemoryStream();

        stream.CopyTo(target);

        CollectionAssert.AreEqual(Bytes(100_000), target.ToArray());
    }

    [TestMethod]
    public void Dispose_Wrapper_DisposesTheWrappedStream()
    {
        var inner = new MemoryStream();

        TestStreams.NonSeekable(inner).Dispose();

        Assert.IsFalse(inner.CanRead);
    }

    // ----- Slow -----

    [TestMethod]
    [DataRow(ReadPath.Array)]
    [DataRow(ReadPath.Span)]
    [DataRow(ReadPath.ArrayAsync)]
    [DataRow(ReadPath.MemoryAsync)]
    public async Task Slow_LargeBuffer_ReturnsOnlyTheConfiguredBytesPerRead(ReadPath path)
    {
        using Stream stream = TestStreams.Slow(Source(20), bytesPerRead: 3);
        byte[] buffer = new byte[16];

        int first = await ReadOnceAsync(stream, buffer, path);
        int second = await ReadOnceAsync(stream, buffer, path);

        Assert.AreEqual(3, first);
        Assert.AreEqual(3, second);
        Assert.AreEqual(6, stream.Position);
    }

    [TestMethod]
    public void Slow_ReadToTheEnd_DeliversEveryByteAndThenZero()
    {
        using Stream stream = TestStreams.Slow(Source(10), bytesPerRead: 4);
        byte[] buffer = new byte[100];
        int total = 0;
        int count;
        int reads = 0;
        while ((count = stream.Read(buffer, total, buffer.Length - total)) > 0)
        {
            total += count;
            reads++;
        }

        Assert.AreEqual(10, total);
        Assert.AreEqual(3, reads);
        CollectionAssert.AreEqual(Bytes(10), buffer[..10]);
    }

    [TestMethod]
    public void Slow_SmallBuffer_IsNotEnlarged()
    {
        using Stream stream = TestStreams.Slow(Source(10), bytesPerRead: 8);
        byte[] buffer = new byte[2];

        Assert.AreEqual(2, stream.Read(buffer, 0, 2));
    }

    [TestMethod]
    public void Slow_EmptyBuffer_ReturnsZeroWithoutConsuming()
    {
        using Stream stream = TestStreams.Slow(Source(10), bytesPerRead: 8);

        Assert.AreEqual(0, stream.Read(Array.Empty<byte>(), 0, 0));
        Assert.AreEqual(0, stream.Position);
    }

    [TestMethod]
    public void Slow_ReadByte_ReadsOneByteAtATime()
    {
        using Stream stream = TestStreams.Slow(Source(3), bytesPerRead: 1);

        Assert.AreEqual(1, stream.ReadByte());
        Assert.AreEqual(2, stream.ReadByte());
        Assert.AreEqual(3, stream.ReadByte());
        Assert.AreEqual(-1, stream.ReadByte());
    }

    [TestMethod]
    public async Task Slow_CopyToAsync_StillCopiesEverything()
    {
        await using Stream stream = TestStreams.Slow(Source(5000), bytesPerRead: 7);
        using var target = new MemoryStream();

        await stream.CopyToAsync(target);

        CollectionAssert.AreEqual(Bytes(5000), target.ToArray());
    }

    [TestMethod]
    public void Slow_StaysSeekableWhenTheWrappedStreamIs()
    {
        using Stream stream = TestStreams.Slow(Source(10), bytesPerRead: 2);

        stream.Seek(5, SeekOrigin.Begin);

        Assert.IsTrue(stream.CanSeek);
        Assert.AreEqual(10, stream.Length);
        Assert.AreEqual(6, stream.ReadByte());
    }

    [TestMethod]
    public void Slow_BytesPerReadBelowOne_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TestStreams.Slow(Source(1), 0));
    }

    // ----- FailAfter -----

    [TestMethod]
    [DataRow(ReadPath.Array)]
    [DataRow(ReadPath.Span)]
    [DataRow(ReadPath.ArrayAsync)]
    [DataRow(ReadPath.MemoryAsync)]
    public async Task FailAfter_Read_DeliversTheFirstBytesThenFails(ReadPath path)
    {
        using Stream stream = TestStreams.FailAfter(Source(100), byteCount: 10);
        byte[] buffer = new byte[16];

        int first = await ReadOnceAsync(stream, buffer, path);
        IOException ex = await Assert.ThrowsAsync<IOException>(() => ReadOnceAsync(stream, buffer, path));

        Assert.AreEqual(10, first, "a read that crosses the limit returns the bytes up to it");
        CollectionAssert.AreEqual(Bytes(10), buffer[..10]);
        Assert.Contains("10 bytes", ex.Message);
    }

    [TestMethod]
    public void FailAfter_ReadsInPieces_FailsExactlyAtTheLimit()
    {
        using Stream stream = TestStreams.FailAfter(Source(100), byteCount: 5);
        byte[] buffer = new byte[2];

        Assert.AreEqual(2, stream.Read(buffer, 0, 2));
        Assert.AreEqual(2, stream.Read(buffer, 0, 2));
        Assert.AreEqual(1, stream.Read(buffer, 0, 2));
        Assert.Throws<IOException>(() => stream.Read(buffer, 0, 2));
    }

    [TestMethod]
    public void FailAfter_StreamEndsBeforeTheLimit_ReturnsZeroAtTheEnd()
    {
        using Stream stream = TestStreams.FailAfter(Source(3), byteCount: 50);
        byte[] buffer = new byte[10];

        Assert.AreEqual(3, stream.Read(buffer, 0, 10));
        Assert.AreEqual(0, stream.Read(buffer, 0, 10));
    }

    [TestMethod]
    public void FailAfter_ZeroBytes_FailsTheFirstRead()
    {
        using Stream stream = TestStreams.FailAfter(Source(10), byteCount: 0);

        Assert.Throws<IOException>(() => stream.ReadByte());
    }

    [TestMethod]
    public void FailAfter_CustomException_IsThrown()
    {
        var custom = new InvalidDataException("custom failure");
        using Stream stream = TestStreams.FailAfter(Source(10), byteCount: 1, custom);
        _ = stream.ReadByte();

        InvalidDataException ex = Assert.Throws<InvalidDataException>(() => stream.ReadByte());

        Assert.AreSame(custom, ex);
    }

    [TestMethod]
    public async Task FailAfter_AsyncRead_ReturnsAFaultedTaskInsteadOfThrowingSynchronously()
    {
        using Stream stream = TestStreams.FailAfter(Source(10), byteCount: 0);

        Task<int> task = stream.ReadAsync(new byte[4], 0, 4);

        Assert.IsFalse(task.IsCompletedSuccessfully);
        await Assert.ThrowsAsync<IOException>(() => task);
    }

    [TestMethod]
    public void FailAfter_Write_AcceptsTheFirstBytesThenFails()
    {
        var target = new MemoryStream();
        using Stream stream = TestStreams.FailAfter(target, byteCount: 5);

        Assert.Throws<IOException>(() => stream.Write(Bytes(8), 0, 8));
        Assert.Throws<IOException>(() => stream.Write(new ReadOnlySpan<byte>([9])));

        CollectionAssert.AreEqual(Bytes(5), target.ToArray());
    }

    [TestMethod]
    public async Task FailAfter_WriteAsync_AcceptsTheFirstBytesThenFails()
    {
        var target = new MemoryStream();
        await using Stream stream = TestStreams.FailAfter(target, byteCount: 4);

        await stream.WriteAsync(Bytes(3), 0, 3);
        await Assert.ThrowsAsync<IOException>(async () => await stream.WriteAsync(new ReadOnlyMemory<byte>(Bytes(3))));

        // The first write delivered 1, 2, 3; the second delivered its first byte (1) before the limit was reached.
        byte[] expected = [1, 2, 3, 1];
        CollectionAssert.AreEqual(expected, target.ToArray());
    }

    [TestMethod]
    public void FailAfter_ReadsAndWritesAreCountedSeparately()
    {
        var target = new MemoryStream(Bytes(10), writable: true);
        using Stream stream = TestStreams.FailAfter(target, byteCount: 2);

        Assert.AreEqual(2, stream.Read(new byte[2], 0, 2));
        stream.Write(new byte[] { 9, 9 }, 0, 2);
        Assert.Throws<IOException>(() => stream.ReadByte());
        Assert.Throws<IOException>(() => stream.WriteByte(1));
    }

    [TestMethod]
    public void FailAfter_NegativeCount_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TestStreams.FailAfter(Source(1), -1));
    }

    // ----- LengthChanging -----

    [TestMethod]
    public void LengthChanging_BeforeTheChange_ReportsTheInitialLength()
    {
        using Stream stream = TestStreams.LengthChanging(Source(100), initialLength: 100, changedLength: 40);

        Assert.AreEqual(100, stream.Length);
        Assert.AreEqual(100, stream.Length);
    }

    [TestMethod]
    [DataRow(ReadPath.Array)]
    [DataRow(ReadPath.Span)]
    [DataRow(ReadPath.ArrayAsync)]
    [DataRow(ReadPath.MemoryAsync)]
    public async Task LengthChanging_AfterTheFirstRead_ReportsTheChangedLength(ReadPath path)
    {
        using Stream stream = TestStreams.LengthChanging(Source(100), initialLength: 100, changedLength: 40);
        byte[] buffer = new byte[10];

        int count = await ReadOnceAsync(stream, buffer, path);

        Assert.AreEqual(10, count, "the data comes from the wrapped stream unchanged");
        Assert.AreEqual(40, stream.Length);
        Assert.AreEqual(10, stream.Position);
    }

    [TestMethod]
    public void LengthChanging_ChangeAfterThreeReads_ChangesOnTheThirdCompletedRead()
    {
        using Stream stream = TestStreams.LengthChanging(Source(100), 100, 500, changeAfterReads: 3);
        byte[] buffer = new byte[1];

        _ = stream.Read(buffer, 0, 1);
        _ = stream.Read(buffer, 0, 1);
        Assert.AreEqual(100, stream.Length);
        _ = stream.Read(buffer, 0, 1);
        Assert.AreEqual(500, stream.Length);
    }

    [TestMethod]
    public void LengthChanging_ChangeAfterZeroReads_ChangesAtOnce()
    {
        using Stream stream = TestStreams.LengthChanging(Source(10), 10, 99, changeAfterReads: 0);

        Assert.AreEqual(99, stream.Length);
    }

    [TestMethod]
    public void LengthChanging_Function_ReceivesTheCompletedReadCount()
    {
        using Stream stream = TestStreams.LengthChanging(Source(100), reads => 1000 + reads);
        byte[] buffer = new byte[1];

        Assert.AreEqual(1000, stream.Length);
        _ = stream.Read(buffer, 0, 1);
        _ = stream.ReadByte();
        Assert.AreEqual(1002, stream.Length);
    }

    [TestMethod]
    public void LengthChanging_NonSeekableInnerStream_StaysNonSeekable()
    {
        using Stream stream = TestStreams.LengthChanging(TestStreams.NonSeekable(Source(5)), 5, 6);

        Assert.IsFalse(stream.CanSeek);
        Assert.Throws<NotSupportedException>(() => _ = stream.Length);
    }

    [TestMethod]
    public void LengthChanging_Seek_PassesThroughToTheWrappedStream()
    {
        using Stream stream = TestStreams.LengthChanging(Source(10), 10, 3);

        stream.Position = 4;

        Assert.AreEqual(5, stream.ReadByte());
    }

    // ----- Argument checks -----

    [TestMethod]
    public void Factories_NullStream_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => TestStreams.NonSeekable(null!));
        Assert.Throws<ArgumentNullException>(() => TestStreams.Slow(null!, 1));
        Assert.Throws<ArgumentNullException>(() => TestStreams.FailAfter(null!, 1));
        Assert.Throws<ArgumentNullException>(() => TestStreams.LengthChanging(null!, 1, 2));
    }

    [TestMethod]
    public void Read_InvalidArrayRange_Throws()
    {
        using Stream stream = TestStreams.Slow(Source(10), 2);

        Assert.Throws<ArgumentOutOfRangeException>(() => stream.Read(new byte[4], 3, 4));
        Assert.Throws<ArgumentNullException>(() => stream.Read(null!, 0, 1));
    }
}
