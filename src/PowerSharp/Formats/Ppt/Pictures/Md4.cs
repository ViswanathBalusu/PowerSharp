// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>
/// The MD4 message digest of RFC 1320, <b>only as a name for pictures</b>: binary PowerPoint files identify a picture by the MD4 of its bytes ([MS-ODRAW] 2.2.32, FR-PPT-325).
/// </summary>
/// <remarks>
/// <para>
/// <b>Not for security.</b> MD4 is broken: anybody can make two inputs with one digest. Nothing may trust, sign, authenticate or protect anything with it, and code that looks for equal
/// content must compare the content or use the SHA-256 of the blob store.
/// </para>
/// <para>.NET has no MD4, which is why it is here.</para>
/// </remarks>
internal static class Md4
{
    /// <summary>The length of a digest in bytes.</summary>
    internal const int DigestSize = 16;

    private const int BlockSize = 64;
    private const int BufferSize = 64 * 1024;

    /// <summary>Computes the digest that names a content.</summary>
    /// <param name="content">The content.</param>
    /// <returns>The 16 bytes of the digest.</returns>
    internal static byte[] ComputeContentId(ReadOnlySpan<byte> content)
    {
        State state = State.Start;
        int whole = content.Length / BlockSize * BlockSize;
        state.Add(content[..whole]);
        return state.Finish(content[whole..], content.Length);
    }

    /// <summary>Computes the digest that names the content of a stream, which is read to its end.</summary>
    /// <param name="content">The stream.</param>
    /// <returns>The 16 bytes of the digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    internal static byte[] ComputeContentId(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            State state = State.Start;
            long length = 0;
            while (true)
            {
                // Only the last part may be no multiple of a block.
                int read = content.ReadAtLeast(buffer.AsSpan(0, BufferSize), BufferSize, throwOnEndOfStream: false);
                length += read;
                int whole = read / BlockSize * BlockSize;
                state.Add(buffer.AsSpan(0, whole));
                if (read < BufferSize)
                {
                    return state.Finish(buffer.AsSpan(whole, read - whole), length);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private struct State
    {
        private uint _a;
        private uint _b;
        private uint _c;
        private uint _d;

        // RFC 1320, section 3.3.
        internal static State Start => new() { _a = 0x67452301, _b = 0xEFCDAB89, _c = 0x98BADCFE, _d = 0x10325476 };

        internal void Add(ReadOnlySpan<byte> blocks)
        {
            Span<uint> x = stackalloc uint[BlockSize / sizeof(uint)];
            for (; !blocks.IsEmpty; blocks = blocks[BlockSize..])
            {
                for (int i = 0; i < x.Length; i++)
                {
                    x[i] = BinaryPrimitives.ReadUInt32LittleEndian(blocks[(i * sizeof(uint))..]);
                }

                AddBlock(x);
            }
        }

        // RFC 1320, sections 3.1 and 3.2: one bit, zeros up to 56 bytes of a block, and the length in bits.
        internal byte[] Finish(ReadOnlySpan<byte> rest, long length)
        {
            Span<byte> tail = stackalloc byte[2 * BlockSize];
            tail.Clear();
            rest.CopyTo(tail);
            tail[rest.Length] = 0x80;
            tail = tail[..(rest.Length < BlockSize - sizeof(ulong) ? BlockSize : 2 * BlockSize)];
            BinaryPrimitives.WriteUInt64LittleEndian(tail[^sizeof(ulong)..], unchecked((ulong)length * 8));
            Add(tail);
            byte[] digest = new byte[DigestSize];
            BinaryPrimitives.WriteUInt32LittleEndian(digest, _a);
            BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(4), _b);
            BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(8), _c);
            BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(12), _d);
            return digest;
        }

        // RFC 1320, section 3.4.
        private void AddBlock(ReadOnlySpan<uint> x)
        {
            (uint a, uint b, uint c, uint d) = (_a, _b, _c, _d);
            unchecked
            {
                for (int i = 0; i < 16; i += 4)
                {
                    a = BitOperations.RotateLeft(a + F(b, c, d) + x[i], 3);
                    d = BitOperations.RotateLeft(d + F(a, b, c) + x[i + 1], 7);
                    c = BitOperations.RotateLeft(c + F(d, a, b) + x[i + 2], 11);
                    b = BitOperations.RotateLeft(b + F(c, d, a) + x[i + 3], 19);
                }

                const uint Second = 0x5A827999;
                for (int i = 0; i < 4; i++)
                {
                    a = BitOperations.RotateLeft(a + G(b, c, d) + x[i] + Second, 3);
                    d = BitOperations.RotateLeft(d + G(a, b, c) + x[i + 4] + Second, 5);
                    c = BitOperations.RotateLeft(c + G(d, a, b) + x[i + 8] + Second, 9);
                    b = BitOperations.RotateLeft(b + G(c, d, a) + x[i + 12] + Second, 13);
                }

                const uint Third = 0x6ED9EBA1;
                ReadOnlySpan<int> order = [0, 2, 1, 3];
                foreach (int i in order)
                {
                    a = BitOperations.RotateLeft(a + (b ^ c ^ d) + x[i] + Third, 3);
                    d = BitOperations.RotateLeft(d + (a ^ b ^ c) + x[i + 8] + Third, 9);
                    c = BitOperations.RotateLeft(c + (d ^ a ^ b) + x[i + 4] + Third, 11);
                    b = BitOperations.RotateLeft(b + (c ^ d ^ a) + x[i + 12] + Third, 15);
                }

                _a += a;
                _b += b;
                _c += c;
                _d += d;
            }
        }

        private static uint F(uint x, uint y, uint z)
        {
            return (x & y) | (~x & z);
        }

        private static uint G(uint x, uint y, uint z)
        {
            return (x & y) | (x & z) | (y & z);
        }
    }
}
