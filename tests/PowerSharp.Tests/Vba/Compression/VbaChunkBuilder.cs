// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Tests.Vba.Compression;

/// <summary>
/// Builds [MS-OVBA] 2.4.1 containers token by token for the decompressor tests. The packing follows the Pack
/// CopyToken and CopyToken Help pseudocode (2.4.1.3.19.1 and 2.4.1.3.19.3) and computes the bit count with a
/// loop, so it does not share the arithmetic of the code under test.
/// </summary>
internal static class VbaChunkBuilder
{
    /// <summary>A literal byte.</summary>
    internal static Token Lit(byte value)
    {
        return new Token(value, 0, 0);
    }

    /// <summary>A copy of <paramref name="length"/> bytes from <paramref name="offset"/> bytes back.</summary>
    internal static Token Copy(int offset, int length)
    {
        return new Token(0, offset, length);
    }

    /// <summary>Literals for every byte of <paramref name="text"/> (ASCII).</summary>
    internal static IEnumerable<Token> Literals(string text)
    {
        return text.Select(c => Lit((byte)c));
    }

    /// <summary>Encodes tokens as the data of one compressed chunk (flag bytes and tokens, no header).</summary>
    internal static byte[] ChunkData(IEnumerable<Token> tokens)
    {
        var data = new List<byte>();
        var group = new List<byte>();
        byte flags = 0;
        int count = 0;
        int written = 0;

        void Flush()
        {
            if (count > 0)
            {
                data.Add(flags);
                data.AddRange(group);
                group.Clear();
                flags = 0;
                count = 0;
            }
        }

        foreach (Token token in tokens)
        {
            if (token.IsCopy)
            {
                flags |= (byte)(1 << count);
                int bitCount = 4;
                while ((1 << bitCount) < written)
                {
                    bitCount++;
                }

                int packed = ((token.Offset - 1) << (16 - bitCount)) | (token.Length - 3);
                group.Add((byte)(packed & 0xFF));
                group.Add((byte)(packed >> 8));
                written += token.Length;
            }
            else
            {
                group.Add(token.Literal);
                written++;
            }

            if (++count == 8)
            {
                Flush();
            }
        }

        Flush();
        return data.ToArray();
    }

    /// <summary>Wraps chunk data in a header: compressed flag set, signature 0b011.</summary>
    internal static byte[] CompressedChunk(byte[] data)
    {
        return Chunk(data, compressed: true);
    }

    /// <summary>Wraps data in a header with the compressed flag clear (a stored chunk).</summary>
    internal static byte[] StoredChunk(byte[] data)
    {
        return Chunk(data, compressed: false);
    }

    /// <summary>Builds a container: the signature byte and the chunks.</summary>
    internal static byte[] Container(params byte[][] chunks)
    {
        var bytes = new List<byte> { 0x01 };
        foreach (byte[] chunk in chunks)
        {
            bytes.AddRange(chunk);
        }

        return bytes.ToArray();
    }

    /// <summary>Parses a hex dump with spaces, as printed in the specification.</summary>
    internal static byte[] Hex(string text)
    {
        return Convert.FromHexString(string.Concat(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }

    private static byte[] Chunk(byte[] data, bool compressed)
    {
        ushort header = (ushort)((data.Length - 1) | 0x3000 | (compressed ? 0x8000 : 0));
        byte[] chunk = new byte[2 + data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(chunk, header);
        data.CopyTo(chunk, 2);
        return chunk;
    }

    /// <summary>One token of a compressed chunk: a literal byte or a copy.</summary>
    internal readonly record struct Token(byte Literal, int Offset, int Length)
    {
        internal bool IsCopy => Length > 0;
    }
}
