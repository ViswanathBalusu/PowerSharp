// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// A managed MD5 message digest (RFC 1321) that can be fed in pieces. The PDF writer uses it for the file identifier (spec 27 FR-PDF-029)
/// and for the revision 2 to 4 encryption algorithms (FR-PDF-363, FR-PDF-370) on platforms where
/// <see cref="System.Security.Cryptography.IncrementalHash"/> cannot create an MD5 hash: browser-wasm throws
/// <see cref="PlatformNotSupportedException"/>, and a FIPS-enforcing host refuses the algorithm (section 6.3 of spec 27).
/// </summary>
/// <remarks>
/// MD5 is broken as a security primitive. The file identifier only has to tell files apart and the encryption revisions that use it are
/// legacy, so this class makes no attempt at constant-time behaviour and is not meant for anything else. It allocates once, for the
/// 64-byte block buffer; <see cref="GetCurrentHash"/> does not allocate. An instance is not thread-safe.
/// </remarks>
internal sealed class ManagedMd5
{
    /// <summary>The length of an MD5 digest in bytes.</summary>
    public const int HashSize = 16;

    /// <summary>The size of the blocks the digest processes in bytes.</summary>
    public const int BlockSize = 64;

    private readonly uint[] _state = new uint[4];
    private readonly byte[] _block = new byte[BlockSize];
    private int _filled;
    private ulong _length;

    /// <summary>Creates a digest over zero bytes.</summary>
    public ManagedMd5()
    {
        Reset();
    }

    // The 64 additive constants of RFC 1321 section 3.4: the integer part of 2^32 times abs(sin(i + 1)), written out so that no
    // floating-point function decides the output.
    private static ReadOnlySpan<uint> Constants =>
    [
        0xd76aa478, 0xe8c7b756, 0x242070db, 0xc1bdceee, 0xf57c0faf, 0x4787c62a, 0xa8304613, 0xfd469501,
        0x698098d8, 0x8b44f7af, 0xffff5bb1, 0x895cd7be, 0x6b901122, 0xfd987193, 0xa679438e, 0x49b40821,
        0xf61e2562, 0xc040b340, 0x265e5a51, 0xe9b6c7aa, 0xd62f105d, 0x02441453, 0xd8a1e681, 0xe7d3fbc8,
        0x21e1cde6, 0xc33707d6, 0xf4d50d87, 0x455a14ed, 0xa9e3e905, 0xfcefa3f8, 0x676f02d9, 0x8d2a4c8a,
        0xfffa3942, 0x8771f681, 0x6d9d6122, 0xfde5380c, 0xa4beea44, 0x4bdecfa9, 0xf6bb4b60, 0xbebfbc70,
        0x289b7ec6, 0xeaa127fa, 0xd4ef3085, 0x04881d05, 0xd9d4d039, 0xe6db99e5, 0x1fa27cf8, 0xc4ac5665,
        0xf4292244, 0x432aff97, 0xab9423a7, 0xfc93a039, 0x655b59c3, 0x8f0ccc92, 0xffeff47d, 0x85845dd1,
        0x6fa87e4f, 0xfe2ce6e0, 0xa3014314, 0x4e0811a1, 0xf7537e82, 0xbd3af235, 0x2ad7d2bb, 0xeb86d391,
    ];

    // The left rotations of the four rounds: four values per round, repeated.
    private static ReadOnlySpan<byte> Rotations =>
    [
        7, 12, 17, 22,
        5, 9, 14, 20,
        4, 11, 16, 23,
        6, 10, 15, 21,
    ];

    /// <summary>Gets the number of bytes appended since the digest was created or reset.</summary>
    public long Length => (long)_length;

    /// <summary>Computes the digest of one block of data.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="destination">Receives <see cref="HashSize"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="HashSize"/>.</exception>
    public static void HashData(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        ManagedMd5 md5 = new();
        md5.Append(data);
        md5.GetCurrentHash(destination);
    }

    /// <summary>Starts again over zero bytes.</summary>
    public void Reset()
    {
        _state[0] = 0x67452301;
        _state[1] = 0xefcdab89;
        _state[2] = 0x98badcfe;
        _state[3] = 0x10325476;
        _filled = 0;
        _length = 0;
        Array.Clear(_block);
    }

    /// <summary>Appends bytes to the message.</summary>
    /// <param name="data">The bytes.</param>
    public void Append(ReadOnlySpan<byte> data)
    {
        _length += (ulong)data.Length;
        if (_filled > 0)
        {
            int take = Math.Min(BlockSize - _filled, data.Length);
            data[..take].CopyTo(_block.AsSpan(_filled));
            _filled += take;
            data = data[take..];
            if (_filled < BlockSize)
            {
                return;
            }

            Transform(_state, _block);
            _filled = 0;
        }

        while (data.Length >= BlockSize)
        {
            Transform(_state, data[..BlockSize]);
            data = data[BlockSize..];
        }

        data.CopyTo(_block);
        _filled = data.Length;
    }

    /// <summary>
    /// Gets the digest of everything appended so far without ending the message: more bytes can be appended afterwards and the next call
    /// then covers them too.
    /// </summary>
    /// <param name="destination">Receives <see cref="HashSize"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="HashSize"/>.</exception>
    public void GetCurrentHash(Span<byte> destination)
    {
        if (destination.Length < HashSize)
        {
            throw new ArgumentException("An MD5 digest needs 16 bytes.", nameof(destination));
        }

        Span<uint> state = stackalloc uint[4];
        _state.CopyTo(state);

        // Padding (RFC 1321 section 3.1 and 3.2): a 1 bit, zeros up to 56 mod 64, then the length in bits as 64 bits little-endian.
        Span<byte> tail = stackalloc byte[BlockSize * 2];
        tail.Clear();
        _block.AsSpan(0, _filled).CopyTo(tail);
        tail[_filled] = 0x80;
        int tailLength = _filled < BlockSize - 8 ? BlockSize : BlockSize * 2;
        BinaryPrimitives.WriteUInt64LittleEndian(tail[(tailLength - 8)..], _length * 8);
        for (int offset = 0; offset < tailLength; offset += BlockSize)
        {
            Transform(state, tail.Slice(offset, BlockSize));
        }

        for (int index = 0; index < 4; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[(index * 4)..], state[index]);
        }
    }

    // One application of the compression function to a 64-byte block (RFC 1321 section 3.4).
    private static void Transform(Span<uint> state, ReadOnlySpan<byte> block)
    {
        Span<uint> words = stackalloc uint[16];
        for (int index = 0; index < 16; index++)
        {
            words[index] = BinaryPrimitives.ReadUInt32LittleEndian(block[(index * 4)..]);
        }

        ReadOnlySpan<uint> constants = Constants;
        ReadOnlySpan<byte> rotations = Rotations;
        uint a = state[0];
        uint b = state[1];
        uint c = state[2];
        uint d = state[3];
        for (int step = 0; step < 64; step++)
        {
            uint mixed;
            int word;
            switch (step >> 4)
            {
                case 0:
                    mixed = (b & c) | (~b & d);
                    word = step;
                    break;
                case 1:
                    mixed = (d & b) | (~d & c);
                    word = ((5 * step) + 1) & 15;
                    break;
                case 2:
                    mixed = b ^ c ^ d;
                    word = ((3 * step) + 5) & 15;
                    break;
                default:
                    mixed = c ^ (b | ~d);
                    word = (7 * step) & 15;
                    break;
            }

            mixed += a + constants[step] + words[word];
            a = d;
            d = c;
            c = b;
            b += BitOperations.RotateLeft(mixed, rotations[((step >> 4) * 4) + (step & 3)]);
        }

        state[0] += a;
        state[1] += b;
        state[2] += c;
        state[3] += d;
    }
}
