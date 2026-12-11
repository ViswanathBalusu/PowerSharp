// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The Deflate writer and the checksum arithmetic of the bomb corpus (T05.13.01). This file is compiled into the file-based app of
// tools/bombs/GenerateBombs.cs with #:include and into tests/PowerSharp.Conformance, which regenerates the bombs in process.

using System.Buffers.Binary;

namespace PowerSharp.Bombs;

/// <summary>
/// Writes a raw Deflate stream (RFC 1951) for content that is mostly one long repetition, without ever holding that content in memory, and
/// without the runtime's zlib: the bytes, and so the hashes of the bombs, are the same on every platform and runtime version.
/// </summary>
/// <remarks>
/// <para>
/// Three kinds of block are written, all standard: fixed Huffman blocks (BTYPE 01) carry literals and matches of any distance up to 32,768; a
/// dynamic block (BTYPE 10) carries a run of one byte as matches of length 258 at distance 1, with a prefix code in which a match costs two bits, so
/// that 258 bytes cost 2 bits (a ratio of 1,032 to 1, the most Deflate can reach); the stream ends with an empty final block.
/// </para>
/// <para>
/// A match copies bytes that the match itself produces when its length exceeds its distance, which is how a pattern repeats: after one copy of a
/// pattern of <c>d</c> bytes, a match of distance <c>d</c> appends as many further bytes of the pattern as its length says.
/// </para>
/// </remarks>
internal sealed class BombDeflateWriter
{
    // RFC 1951 3.2.5: base value and extra bits of the length symbols 257 to 285 and of the 30 distance symbols.
    private static readonly int[] s_lengthBase = [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];
    private static readonly int[] s_lengthExtra = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];
    private static readonly int[] s_distanceBase = [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];
    private static readonly int[] s_distanceExtra = [0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13];

    private readonly List<byte> _output = [];
    private ulong _bits;
    private int _bitCount;
    private bool _fixedBlockOpen;

    /// <summary>The longest match of Deflate.</summary>
    public const int MaxMatchLength = 258;

    /// <summary>Gets the number of bytes that the stream produces so far when it is inflated.</summary>
    public long OutputLength { get; private set; }

    /// <summary>Appends bytes as literals.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>This writer.</returns>
    public BombDeflateWriter AppendLiterals(ReadOnlySpan<byte> data)
    {
        EnsureFixedBlock();
        foreach (byte value in data)
        {
            if (value <= 143)
            {
                WriteCode(0x30u + value, 8);
            }
            else
            {
                WriteCode(0x190u + (uint)(value - 144), 9);
            }
        }

        OutputLength += data.Length;
        return this;
    }

    /// <summary>
    /// Appends <paramref name="count"/> bytes that each equal the byte <paramref name="distance"/> positions before it, so that the last
    /// <paramref name="distance"/> bytes written repeat.
    /// </summary>
    /// <param name="distance">The distance, 1 to 32,768, and at most the number of bytes written so far.</param>
    /// <param name="count">The number of bytes to append: 0 or at least 3.</param>
    /// <returns>This writer.</returns>
    public BombDeflateWriter AppendRepeat(int distance, long count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(distance, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(distance, 32768);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(distance, OutputLength);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count is 1 or 2)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "A match has at least three bytes.");
        }

        EnsureFixedBlock();
        int distanceSymbol = FindSymbol(s_distanceBase, distance);
        long remaining = count;
        while (remaining > 0)
        {
            long length = Math.Min(MaxMatchLength, remaining);
            if (remaining - length is 1 or 2)
            {
                length = remaining - 3;
            }

            WriteFixedLength((int)length);
            WriteCode((uint)distanceSymbol, 5);
            WriteBits((uint)(distance - s_distanceBase[distanceSymbol]), s_distanceExtra[distanceSymbol]);
            remaining -= length;
        }

        OutputLength += count;
        return this;
    }

    /// <summary>
    /// Appends a run: <paramref name="matches"/> times 258 copies of the last byte written, in one dynamic block whose prefix code spends two
    /// bits on each match.
    /// </summary>
    /// <param name="matches">The number of matches; the run is 258 times as many bytes.</param>
    /// <returns>This writer.</returns>
    public BombDeflateWriter AppendByteRun(long matches)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(matches);
        if (OutputLength == 0)
        {
            throw new InvalidOperationException("A run repeats the last byte, so a byte must be written first.");
        }

        CloseFixedBlock();
        WriteBits(4, 3); // BFINAL 0, BTYPE 10 (dynamic Huffman)
        WriteBits(29, 5); // HLIT: 286 literal/length codes (0 to 285)
        WriteBits(0, 5); // HDIST: one distance code
        WriteBits(14, 4); // HCLEN: 18 code length code lengths follow

        // The code length alphabet needs two symbols, 1 (a code of one bit) and 18 (a run of zeros). Order of the lengths of RFC 1951 3.2.7:
        // 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1. Only 18 and 1 are used, each with a code of one bit: 1 is "0", 18 is "1".
        for (int index = 0; index < 18; index++)
        {
            WriteBits(index is 2 or 17 ? 1u : 0u, 3);
        }

        // The code lengths of the 286 literal/length codes and the one distance code: 256 zeros, 1 (the end of block), 28 zeros, 1 (symbol 285),
        // then 1 for the distance code. Symbols 256 and 285 get the codes "0" and "1"; the distance code is "0".
        WriteCode(1, 1);
        WriteBits(138 - 11, 7);
        WriteCode(1, 1);
        WriteBits(118 - 11, 7);
        WriteCode(0, 1);
        WriteCode(1, 1);
        WriteBits(28 - 11, 7);
        WriteCode(0, 1);
        WriteCode(0, 1);

        for (long i = 0; i < matches; i++)
        {
            WriteBits(1, 2); // length symbol 285 (258, no extra bits) is "1", distance symbol 0 (distance 1) is "0"
        }

        WriteCode(0, 1); // end of block
        OutputLength += matches * MaxMatchLength;
        return this;
    }

    /// <summary>Ends the stream with an empty final block and returns it.</summary>
    /// <returns>The raw Deflate stream.</returns>
    public byte[] Finish()
    {
        CloseFixedBlock();
        WriteBits(3, 3); // BFINAL 1, BTYPE 01
        WriteCode(0, 7); // end of block
        if (_bitCount > 0)
        {
            _output.Add((byte)_bits);
            _bits = 0;
            _bitCount = 0;
        }

        return _output.ToArray();
    }

    private static int FindSymbol(int[] bases, int value)
    {
        int symbol = bases.Length - 1;
        while (bases[symbol] > value)
        {
            symbol--;
        }

        return symbol;
    }

    private void EnsureFixedBlock()
    {
        if (!_fixedBlockOpen)
        {
            WriteBits(2, 3); // BFINAL 0, BTYPE 01 (fixed Huffman)
            _fixedBlockOpen = true;
        }
    }

    private void CloseFixedBlock()
    {
        if (_fixedBlockOpen)
        {
            WriteCode(0, 7); // end of block
            _fixedBlockOpen = false;
        }
    }

    private void WriteFixedLength(int length)
    {
        int index = FindSymbol(s_lengthBase, length);
        int symbol = 257 + index;
        if (symbol <= 279)
        {
            WriteCode((uint)(symbol - 256), 7);
        }
        else
        {
            WriteCode(0xC0u + (uint)(symbol - 280), 8);
        }

        WriteBits((uint)(length - s_lengthBase[index]), s_lengthExtra[index]);
    }

    // Prefix codes are written starting with their most significant bit; everything else starts with its least significant bit (RFC 1951 3.1.1).
    private void WriteCode(uint code, int length)
    {
        uint reversed = 0;
        for (int i = 0; i < length; i++)
        {
            reversed = (reversed << 1) | ((code >> i) & 1);
        }

        WriteBits(reversed, length);
    }

    private void WriteBits(uint value, int count)
    {
        _bits |= (ulong)value << _bitCount;
        _bitCount += count;
        while (_bitCount >= 8)
        {
            _output.Add((byte)_bits);
            _bits >>= 8;
            _bitCount -= 8;
        }
    }
}

/// <summary>CRC-32 and Adler-32 arithmetic for content that is described, not stored.</summary>
internal static class BombChecksums
{
    private const uint Polynomial = 0xEDB88320;

    /// <summary>
    /// Combines the CRC-32 of two byte sequences into the CRC-32 of their concatenation, by multiplying the first checksum with the effect of
    /// appending <paramref name="length2"/> zero bytes in GF(2) (the method of zlib's <c>crc32_combine</c>).
    /// </summary>
    /// <param name="crc1">The CRC-32 of the first sequence.</param>
    /// <param name="crc2">The CRC-32 of the second sequence.</param>
    /// <param name="length2">The length of the second sequence in bytes.</param>
    /// <returns>The CRC-32 of the first sequence followed by the second.</returns>
    public static uint CombineCrc32(uint crc1, uint crc2, long length2)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length2);
        if (length2 == 0)
        {
            return crc1;
        }

        uint[] even = new uint[32];
        uint[] odd = new uint[32];
        odd[0] = Polynomial;
        uint row = 1;
        for (int n = 1; n < 32; n++)
        {
            odd[n] = row;
            row <<= 1;
        }

        Square(even, odd); // the operator for two zero bits
        Square(odd, even); // four zero bits
        long remaining = length2;
        do
        {
            Square(even, odd); // the first round: eight zero bits, one zero byte
            if ((remaining & 1) != 0)
            {
                crc1 = Times(even, crc1);
            }

            remaining >>= 1;
            if (remaining == 0)
            {
                break;
            }

            Square(odd, even);
            if ((remaining & 1) != 0)
            {
                crc1 = Times(odd, crc1);
            }

            remaining >>= 1;
        }
        while (remaining != 0);

        return crc1 ^ crc2;
    }

    /// <summary>Returns the CRC-32 of a block repeated.</summary>
    /// <param name="blockCrc">The CRC-32 of the block.</param>
    /// <param name="blockLength">The length of the block in bytes.</param>
    /// <param name="times">How often the block repeats.</param>
    /// <returns>The CRC-32 of <paramref name="times"/> copies of the block, one after the other.</returns>
    public static uint RepeatCrc32(uint blockCrc, long blockLength, long times)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(times);
        uint result = 0;
        uint power = blockCrc;
        long powerLength = blockLength;
        long remaining = times;
        while (remaining > 0)
        {
            if ((remaining & 1) != 0)
            {
                result = CombineCrc32(result, power, powerLength);
            }

            remaining >>= 1;
            if (remaining > 0)
            {
                power = CombineCrc32(power, power, powerLength);
                powerLength *= 2;
            }
        }

        return result;
    }

    /// <summary>Computes the Adler-32 checksum of RFC 1950, the trailer of a zlib stream.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The checksum.</returns>
    public static uint Adler32(ReadOnlySpan<byte> data)
    {
        uint a = 1;
        uint b = 0;
        foreach (byte value in data)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        return (b << 16) | a;
    }

    /// <summary>Wraps a raw Deflate stream as a zlib stream (RFC 1950): header 78 01, the data, the big-endian Adler-32 of the content.</summary>
    /// <param name="deflate">The raw Deflate stream.</param>
    /// <param name="adler32">The Adler-32 of the uncompressed content.</param>
    /// <returns>The zlib stream.</returns>
    public static byte[] WrapZlib(byte[] deflate, uint adler32)
    {
        byte[] result = new byte[deflate.Length + 6];
        result[0] = 0x78;
        result[1] = 0x01;
        deflate.CopyTo(result, 2);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(2 + deflate.Length), adler32);
        return result;
    }

    private static uint Times(uint[] matrix, uint vector)
    {
        uint sum = 0;
        for (int i = 0; vector != 0; i++, vector >>= 1)
        {
            if ((vector & 1) != 0)
            {
                sum ^= matrix[i];
            }
        }

        return sum;
    }

    private static void Square(uint[] square, uint[] matrix)
    {
        for (int n = 0; n < 32; n++)
        {
            square[n] = Times(matrix, matrix[n]);
        }
    }
}
