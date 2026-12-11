// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>Tests of the pooled byte buffer that the value serializer writes into (T27.01.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-038")]
public sealed class PooledBufferWriterTests
{
    [TestMethod]
    public void Write_FewerBytesThanTheFirstBuffer_KeepsThemInOrder()
    {
        using PooledBufferWriter writer = new();

        "abc"u8.CopyTo(writer.GetSpan(3));
        writer.Advance(3);
        "de"u8.CopyTo(writer.GetSpan(2));
        writer.Advance(2);

        Assert.AreEqual(5, writer.WrittenCount);
        CollectionAssert.AreEqual("abcde"u8.ToArray(), writer.WrittenSpan.ToArray());
    }

    [TestMethod]
    public void Write_MoreThanTheBuffer_GrowsAndKeepsEarlierBytes()
    {
        using PooledBufferWriter writer = new(initialCapacity: 4);
        byte[] expected = new byte[10_000];

        for (int index = 0; index < expected.Length; index++)
        {
            expected[index] = (byte)(index % 251);
            writer.GetSpan(1)[0] = expected[index];
            writer.Advance(1);
        }

        Assert.AreEqual(expected.Length, writer.WrittenCount);
        CollectionAssert.AreEqual(expected, writer.WrittenSpan.ToArray());
    }

    [TestMethod]
    public void GetSpan_LargeSizeHint_ReturnsAtLeastThatManyBytes()
    {
        using PooledBufferWriter writer = new(initialCapacity: 8);
        writer.GetSpan(5)[0] = 1;
        writer.Advance(5);

        Span<byte> span = writer.GetSpan(100_000);

        Assert.IsGreaterThanOrEqualTo(100_000, span.Length);
        Assert.IsGreaterThanOrEqualTo(100_000, writer.GetMemory(100_000).Length);
        Assert.AreEqual(5, writer.WrittenCount);
    }

    [TestMethod]
    public void GetSpan_ZeroHint_ReturnsSomeRoom()
    {
        using PooledBufferWriter writer = new(initialCapacity: 1);
        writer.GetSpan(1)[0] = 9;
        writer.Advance(1);

        Assert.IsGreaterThan(0, writer.GetSpan().Length);
        Assert.IsGreaterThan(0, writer.GetMemory().Length);
    }

    [TestMethod]
    public void Advance_BeyondTheBufferThatWasHandedOut_Throws()
    {
        using PooledBufferWriter writer = new(initialCapacity: 1);
        int room = writer.GetSpan(1).Length;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.Advance(room + 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.Advance(-1));
    }

    [TestMethod]
    public void Reset_AfterWriting_StartsOver()
    {
        using PooledBufferWriter writer = new();
        "abc"u8.CopyTo(writer.GetSpan(3));
        writer.Advance(3);

        writer.Reset();
        "z"u8.CopyTo(writer.GetSpan(1));
        writer.Advance(1);

        CollectionAssert.AreEqual("z"u8.ToArray(), writer.WrittenSpan.ToArray());
    }

    [TestMethod]
    public void Constructor_CapacityBelowOne_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => _ = new PooledBufferWriter(0));
    }

    [TestMethod]
    public void Dispose_Twice_IsAllowedAndFurtherUseThrows()
    {
        PooledBufferWriter writer = new();

        writer.Dispose();
        writer.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.GetSpan(1));
        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.GetMemory(1));
        Assert.ThrowsExactly<ObjectDisposedException>(() => writer.Advance(0));
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = writer.WrittenSpan);
        Assert.ThrowsExactly<ObjectDisposedException>(writer.Reset);
        Assert.AreEqual(0, writer.WrittenCount);
    }
}
