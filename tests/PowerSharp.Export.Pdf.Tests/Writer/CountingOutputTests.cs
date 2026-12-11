// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>Tests of the forward-only counting output (T27.01.02, FR-PDF-038).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-038")]
public sealed class CountingOutputTests
{
    private static byte[] Sequence(int length)
    {
        byte[] data = new byte[length];
        for (int index = 0; index < length; index++)
        {
            data[index] = (byte)((index * 7) + 3);
        }

        return data;
    }

    [TestMethod]
    public void Position_AfterWrites_CountsBytesBeforeAndAfterTheyReachTheStream()
    {
        using MemoryStream sink = new();
        using CountingOutput output = new(sink, bufferSize: 16);

        output.Write("0123456789"u8);
        Assert.AreEqual(10, output.Position);
        Assert.AreEqual(0, sink.Length, "Ten bytes fit the 16-byte buffer and are still pending.");

        output.Write("abcdefghij"u8);
        Assert.AreEqual(20, output.Position);

        output.WriteByte((byte)'!');
        Assert.AreEqual(21, output.Position);

        output.Flush();
        Assert.AreEqual(21, output.Position);
        Assert.AreEqual("0123456789abcdefghij!", System.Text.Encoding.ASCII.GetString(sink.ToArray()));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(100)]
    public void Write_AroundTheBufferSize_KeepsOrderAndCount(int chunk)
    {
        byte[] expected = Sequence(1_000);
        using MemoryStream sink = new();
        using CountingOutput output = new(sink, bufferSize: 16);

        for (int offset = 0; offset < expected.Length; offset += chunk)
        {
            output.Write(expected.AsSpan(offset, Math.Min(chunk, expected.Length - offset)));
            Assert.AreEqual(Math.Min(offset + chunk, expected.Length), output.Position);
        }

        output.Flush();
        CollectionAssert.AreEqual(expected, sink.ToArray());
    }

    [TestMethod]
    public void Write_MoreThanTheBuffer_GoesStraightToTheStreamInOrder()
    {
        using MemoryStream sink = new();
        using CountingOutput output = new(sink, bufferSize: 16);
        output.Write("head"u8);

        byte[] large = Sequence(500);
        output.Write(large);
        output.Write("tail"u8);
        output.Flush();

        Assert.AreEqual(508, output.Position);
        byte[] expected = [.. "head"u8, .. large, .. "tail"u8];
        CollectionAssert.AreEqual(expected, sink.ToArray());
    }

    [TestMethod]
    public void GetSpanAndAdvance_ActAsABufferWriter()
    {
        using MemoryStream sink = new();
        using CountingOutput output = new(sink, bufferSize: 8);

        "abcde"u8.CopyTo(output.GetSpan(5));
        output.Advance(5);
        "fghijklmnopqrstuvwxyz"u8.CopyTo(output.GetSpan(21));
        output.Advance(21);
        Assert.AreEqual(26, output.Position);
        "!"u8.CopyTo(output.GetMemory(1).Span);
        output.Advance(1);
        output.Flush();

        Assert.AreEqual("abcdefghijklmnopqrstuvwxyz!", System.Text.Encoding.ASCII.GetString(sink.ToArray()));
    }

    [TestMethod]
    public void Advance_BeyondWhatWasHandedOut_Throws()
    {
        using CountingOutput output = new(new MemoryStream(), bufferSize: 4);
        int room = output.GetSpan(1).Length;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => output.Advance(room + 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => output.Advance(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => output.GetSpan(-1));
    }

    [TestMethod]
    public void Position_StartsAtZeroWhateverThePositionOfTheStreamIs()
    {
        using MemoryStream sink = new();
        sink.Write("existing"u8);
        using CountingOutput output = new(sink);

        output.Write("abc"u8);
        output.Flush();

        Assert.AreEqual(3, output.Position);
        Assert.AreEqual("existingabc", System.Text.Encoding.ASCII.GetString(sink.ToArray()));
    }

    [TestMethod]
    public void NonSeekableStream_IsWrittenForwardOnlyWithoutQueryingItsPosition()
    {
        using MemoryStream inner = new();
        using NonSeekableStream sink = new(inner);
        using CountingOutput output = new(sink, bufferSize: 32);
        byte[] data = Sequence(1_000);

        output.Write(data.AsSpan(0, 10));
        output.Write(data.AsSpan(10));
        output.Flush();

        Assert.AreEqual(1_000, output.Position);
        CollectionAssert.AreEqual(data, inner.ToArray());
        Assert.AreEqual(1, sink.FlushCalls);
    }

    [TestMethod]
    public async Task FlushAsync_WritesPendingBytesAndFlushesTheStream()
    {
        using MemoryStream inner = new();
        using NonSeekableStream sink = new(inner);
        using CountingOutput output = new(sink);
        output.Write("pending"u8);

        await output.FlushAsync();

        Assert.AreEqual("pending", System.Text.Encoding.ASCII.GetString(inner.ToArray()));
        Assert.AreEqual(7, output.Position);
        Assert.AreEqual(1, sink.FlushCalls);

        await output.FlushAsync();
        Assert.AreEqual(1, sink.WriteCalls, "Nothing was pending the second time.");
    }

    [TestMethod]
    public void Dispose_ReturnsTheBufferWithoutWritingOrClosingTheStream()
    {
        using MemoryStream sink = new();
        CountingOutput output = new(sink);
        output.Write("lost"u8);

        output.Dispose();
        output.Dispose();

        Assert.IsTrue(sink.CanWrite, "The stream belongs to the caller.");
        Assert.AreEqual(0, sink.Length);
        Assert.ThrowsExactly<ObjectDisposedException>(() => output.Write("x"u8));
        Assert.ThrowsExactly<ObjectDisposedException>(() => output.WriteByte(1));
        Assert.ThrowsExactly<ObjectDisposedException>(output.Flush);
        Assert.ThrowsExactly<ObjectDisposedException>(() => output.GetSpan(1));
    }

    [TestMethod]
    public void Constructor_InvalidArguments_Throw()
    {
        using MemoryStream sink = new();
        using MemoryStream readOnly = new([1, 2, 3], writable: false);

        Assert.ThrowsExactly<ArgumentNullException>(static () => _ = new CountingOutput(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new CountingOutput(sink, 0));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new CountingOutput(readOnly));
    }
}
