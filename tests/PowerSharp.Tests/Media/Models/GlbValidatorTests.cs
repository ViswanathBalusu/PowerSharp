// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media.Models;

/// <summary>
/// The GLB validator (T15.13.01, FR-MED-201). The models are written here, byte by byte, from the binary layout of the glTF 2.0
/// specification.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-201")]
public sealed class GlbValidatorTests
{
    private const string Json = "{\"asset\":{\"version\":\"2.0\"}}";
    private const string JsonType = "JSON";
    private const string BinType = "BIN\0";

    // A chunk: length, type, data padded to 4 bytes with spaces (JSON) or zeros (binary).
    private static byte[] Chunk(string type, byte[] data, byte padding)
    {
        int length = (data.Length + 3) / 4 * 4;
        byte[] chunk = new byte[8 + length];
        BinaryPrimitives.WriteUInt32LittleEndian(chunk, (uint)length);
        Encoding.ASCII.GetBytes(type, chunk.AsSpan(4, 4));
        data.CopyTo(chunk, 8);
        chunk.AsSpan(8 + data.Length).Fill(padding);
        return chunk;
    }

    private static byte[] JsonChunk(string json = Json)
    {
        return Chunk(JsonType, Encoding.UTF8.GetBytes(json), 0x20);
    }

    private static byte[] Glb(params byte[][] chunks)
    {
        byte[] data = [.. "glTF"u8, 2, 0, 0, 0, 0, 0, 0, 0, .. chunks.SelectMany(c => c)];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), (uint)data.Length);
        return data;
    }

    private static byte[] Patch(byte[] data, int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        return data;
    }

    private static GlbValidationResult Validate(byte[] data, bool seekable)
    {
        using var stream = new TestStream(data, seekable);
        return GlbValidator.Validate(stream);
    }

    private static void AssertFails(byte[] data, GlbError error, long offset)
    {
        foreach (bool seekable in new[] { true, false })
        {
            GlbValidationResult result = Validate(data, seekable);
            Assert.AreEqual(error, result.Error, "seekable: " + seekable + ", " + result.Reason);
            Assert.AreEqual(offset, result.Offset, result.Reason);
            Assert.AreNotEqual(string.Empty, result.Reason);
        }
    }

    [TestMethod]
    public void JsonOnly_IsValid()
    {
        foreach (bool seekable in new[] { true, false })
        {
            GlbValidationResult result = Validate(Glb(JsonChunk()), seekable);
            Assert.IsTrue(result.IsValid, result.Reason);
            Assert.AreEqual(28, result.JsonLength);
            Assert.AreEqual(-1, result.BinaryOffset);
        }
    }

    [TestMethod]
    public void JsonBinaryAndAnUnknownChunk_IsValid_AndTheBinaryDataIsNotRead()
    {
        byte[] data = Glb(JsonChunk(), Chunk(BinType, new byte[1000], 0), Chunk("XTRA", [1, 2, 3, 4], 0));
        using var stream = new TestStream(data, seekable: true) { Forbidden = (56, 1056) };

        GlbValidationResult result = GlbValidator.Validate(stream);

        Assert.IsTrue(result.IsValid, result.Reason);
        Assert.AreEqual(56, result.BinaryOffset);
        Assert.AreEqual(1000, result.BinaryLength);
        Assert.IsTrue(Validate(data, seekable: false).IsValid);
    }

    [TestMethod]
    public void ModelThatStartsInsideAStream_IsValid()
    {
        using var stream = new MemoryStream([9, 9, 9, .. Glb(JsonChunk())]);
        stream.Position = 3;

        Assert.IsTrue(GlbValidator.Validate(stream).IsValid);
    }

    [TestMethod]
    public void HeaderFaults_AreReported()
    {
        AssertFails([], GlbError.Truncated, 0);
        AssertFails("glTF\u0002"u8.ToArray(), GlbError.Truncated, 5);
        AssertFails(Patch(Glb(JsonChunk()), 0, 0x12345678), GlbError.BadMagic, 0);
        AssertFails(Patch(Glb(JsonChunk()), 4, 1), GlbError.UnsupportedVersion, 4);
        AssertFails(Patch(Glb(JsonChunk()), 8, 4), GlbError.LengthMismatch, 8);
        AssertFails([.. Glb(JsonChunk()), 0, 0, 0, 0], GlbError.LengthMismatch, 8);
    }

    [TestMethod]
    public void TruncatedData_IsReported()
    {
        byte[] data = Glb(JsonChunk(), Chunk(BinType, new byte[16], 0));
        byte[] shortData = data[..^4];

        Assert.AreEqual(GlbError.LengthMismatch, Validate(shortData, seekable: true).Error);
        Assert.AreEqual(GlbError.Truncated, Validate(shortData, seekable: false).Error);
        Assert.AreEqual(GlbError.Truncated, Validate(data[..30], seekable: false).Error);
        Assert.AreEqual(GlbError.Truncated, Validate(data[..14], seekable: false).Error);
    }

    [TestMethod]
    public void ChunkFaults_AreReported()
    {
        AssertFails(Glb(), GlbError.JsonChunkNotFirst, 12);
        AssertFails(Glb(Chunk(BinType, new byte[4], 0), JsonChunk()), GlbError.JsonChunkNotFirst, 12);
        AssertFails(Glb(JsonChunk(), JsonChunk()), GlbError.JsonChunkNotFirst, 48);
        AssertFails(Patch(Glb(JsonChunk()), 12, 26), GlbError.Misaligned, 12);
        AssertFails(Patch(Glb(JsonChunk()), 12, 32), GlbError.ChunkOutOfRange, 12);
        AssertFails(Patch(Glb(JsonChunk()), 12, 0xFFFF_FFFC), GlbError.ChunkOutOfRange, 12);
        AssertFails(Glb(JsonChunk(), [0, 0, 0, 0]), GlbError.ChunkOutOfRange, 48);
    }

    [TestMethod]
    public void JsonFaults_AreReported()
    {
        AssertFails(Glb(JsonChunk("{\"asset\":")), GlbError.InvalidJson, 20);
        AssertFails(Glb(JsonChunk("[]")), GlbError.InvalidJson, 20);
        AssertFails(Glb(JsonChunk("")), GlbError.InvalidJson, 20);
        AssertFails(Glb(JsonChunk("{}")), GlbError.BadAssetVersion, 20);
        AssertFails(Glb(JsonChunk("{\"asset\":{\"version\":\"1.0\"}}")), GlbError.BadAssetVersion, 20);
        AssertFails(Glb(JsonChunk("{\"asset\":{\"version\":2.0}}")), GlbError.BadAssetVersion, 20);
        AssertFails(Glb(JsonChunk("{\"asset\":\"2.0\"}")), GlbError.BadAssetVersion, 20);
    }

    [TestMethod]
    public void JsonDepth_IsLimitedTo64()
    {
        // The root object is one level; the arrays in it are the others.
        static byte[] Nested(int arrays)
        {
            return Glb(JsonChunk("{\"asset\":{\"version\":\"2.0\"},\"extras\":" + new string('[', arrays) + new string(']', arrays) + "}"));
        }

        Assert.IsTrue(Validate(Nested(63), seekable: true).IsValid);
        AssertFails(Nested(64), GlbError.InvalidJson, 20);
    }

    [TestMethod]
    public void JsonLargerThanTheLimit_IsRejectedBeforeItIsRead()
    {
        using var stream = new TestStream(Glb(JsonChunk()), seekable: true) { Forbidden = (20, 48) };

        GlbValidationResult result = GlbValidator.Validate(stream, maxJsonBytes: 27);

        Assert.AreEqual(GlbError.JsonTooLarge, result.Error);
    }

    // A memory stream that can refuse to seek and fails a read inside a forbidden range.
    private sealed class TestStream(byte[] data, bool seekable) : MemoryStream(data, writable: false)
    {
        public (long Start, long End) Forbidden { get; init; }

        public override bool CanSeek => seekable;

        public override int Read(byte[] buffer, int offset, int count)
        {
            Check(count);
            return base.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            Check(buffer.Length);
            return base.Read(buffer);
        }

        private void Check(int count)
        {
            Assert.IsFalse(Position < Forbidden.End && Position + count > Forbidden.Start, "The validator read a range it must not load.");
        }
    }
}
