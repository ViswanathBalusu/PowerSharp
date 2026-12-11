// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// One Huffman table of the JPEG encoder, built for encoding (ITU-T T.81 annex C, annex K.2, annex K.3; FR-IMG-272): the code and the length of
/// every symbol, and the counts and symbols that the DHT segment lists. The codes are the canonical codes of figure C.2.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="FromCounts"/> builds a table from the contents of a DHT segment (the standard tables of annex K.3 come this way);
/// <see cref="Optimize"/> builds the table for the symbol frequencies of an image with the procedure of annex K.2: the symbol of the
/// reserved code point (frequency 1) keeps the code of all one bits free, code lengths above 16 are shortened as in figure K.3, and the
/// reserved code is removed again. The procedure has no random choice: ties go to the larger symbol, so the table depends on the
/// frequencies only (NFR-IMG-010).
/// </para>
/// </remarks>
internal sealed class HuffmanEncoder
{
    /// <summary>The number of symbols a table has at most.</summary>
    internal const int MaxSymbols = 256;

    private const int MaxCodeLength = 16;

    // Code lengths of the procedure of annex K.2 reach 32 before the adjustment of figure K.3.
    private const int MaxRawLength = 32;

    private readonly byte[] _counts;
    private readonly byte[] _symbols;
    private readonly ushort[] _codes = new ushort[MaxSymbols];
    private readonly byte[] _lengths = new byte[MaxSymbols];

    private HuffmanEncoder(byte[] counts, byte[] symbols)
    {
        _counts = counts;
        _symbols = symbols;
        int code = 0;
        int index = 0;
        for (int length = 1; length <= MaxCodeLength; length++)
        {
            for (int i = 0; i < counts[length - 1]; i++)
            {
                byte symbol = symbols[index++];
                _codes[symbol] = (ushort)code;
                _lengths[symbol] = (byte)length;
                code++;
            }

            code <<= 1;
        }
    }

    /// <summary>Gets the 16 counts of the DHT segment: the number of codes of each length 1 to 16.</summary>
    internal ReadOnlySpan<byte> Counts => _counts;

    /// <summary>Gets the symbols in order of increasing code, as the DHT segment lists them.</summary>
    internal ReadOnlySpan<byte> Symbols => _symbols;

    /// <summary>Builds a table from the contents of a DHT segment.</summary>
    /// <param name="counts">The 16 counts; they describe a prefix code (no length has more codes than it has room for).</param>
    /// <param name="symbols">The symbols in code order, as many as the counts add up to.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">The counts and symbols do not describe a prefix code.</exception>
    internal static HuffmanEncoder FromCounts(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
    {
        if (counts.Length != MaxCodeLength)
        {
            throw new ArgumentException("A Huffman table has 16 code counts.", nameof(counts));
        }

        int total = 0;
        int available = 1;
        for (int length = 1; length <= MaxCodeLength; length++)
        {
            total += counts[length - 1];
            available = (available << 1) - counts[length - 1];
            if (available < 0)
            {
                throw new ArgumentException("The code counts describe more codes than a length can hold.", nameof(counts));
            }
        }

        if (total != symbols.Length || total > MaxSymbols)
        {
            throw new ArgumentException("The symbols do not match the code counts.", nameof(symbols));
        }

        return new HuffmanEncoder(counts.ToArray(), symbols.ToArray());
    }

    /// <summary>Builds the optimal table for the frequencies of the symbols (annex K.2).</summary>
    /// <param name="frequencies">The number of times each symbol 0 to 255 occurs; 256 values.</param>
    /// <returns>The table; symbols that do not occur have no code.</returns>
    /// <exception cref="ArgumentException"><paramref name="frequencies"/> does not hold 256 values.</exception>
    internal static HuffmanEncoder Optimize(ReadOnlySpan<long> frequencies)
    {
        if (frequencies.Length != MaxSymbols)
        {
            throw new ArgumentException("A table has 256 symbol frequencies.", nameof(frequencies));
        }

        // Figure K.1: the 257th symbol is the reserved code point, with frequency 1. Code lengths beyond 32 need frequencies that no image
        // has (they grow like Fibonacci numbers); a pathological input is flattened by halving until the lengths fit.
        long[] working = new long[MaxSymbols + 1];
        frequencies.CopyTo(working);
        int[] codeSize;
        while (!TryBuildCodeSizes(working, out codeSize))
        {
            for (int i = 0; i < MaxSymbols; i++)
            {
                if (working[i] > 1)
                {
                    working[i] = (working[i] + 1) / 2;
                }
            }
        }

        // Figure K.2: the number of codes of each length.
        int[] bits = new int[MaxRawLength + 2];
        for (int i = 0; i <= MaxSymbols; i++)
        {
            if (codeSize[i] > 0)
            {
                bits[codeSize[i]]++;
            }
        }

        // Figure K.3: no code is longer than 16 bits.
        for (int i = MaxRawLength; i > MaxCodeLength; i--)
        {
            while (bits[i] > 0)
            {
                int j = i - 2;
                while (bits[j] == 0)
                {
                    j--;
                }

                bits[i] -= 2;
                bits[i - 1]++;
                bits[j + 1] += 2;
                bits[j]--;
            }
        }

        // Remove the reserved code point: the longest code is its one.
        int longest = MaxCodeLength;
        while (longest > 0 && bits[longest] == 0)
        {
            longest--;
        }

        if (longest > 0)
        {
            bits[longest]--;
        }

        // Figure K.4: the symbols sorted by code length, then by value. The reserved symbol 256 never takes a slot.
        byte[] counts = new byte[MaxCodeLength];
        int symbolCount = 0;
        for (int length = 1; length <= MaxCodeLength; length++)
        {
            counts[length - 1] = (byte)bits[length];
            symbolCount += bits[length];
        }

        byte[] symbols = new byte[symbolCount];
        int next = 0;
        for (int length = 1; length <= MaxRawLength && next < symbolCount; length++)
        {
            for (int symbol = 0; symbol < MaxSymbols && next < symbolCount; symbol++)
            {
                if (codeSize[symbol] == length)
                {
                    symbols[next++] = (byte)symbol;
                }
            }
        }

        return new HuffmanEncoder(counts, symbols);
    }

    /// <summary>Writes the code of a symbol.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="symbol">The symbol; the table has a code for it.</param>
    internal void Write(JpegBitWriter writer, int symbol)
    {
        writer.PutBits(_codes[symbol], _lengths[symbol]);
    }

    /// <summary>Gets the length in bits of the code of a symbol, 0 when the table has none.</summary>
    /// <param name="symbol">The symbol, 0 to 255.</param>
    /// <returns>The length.</returns>
    internal int LengthOf(int symbol)
    {
        return _lengths[symbol];
    }

    /// <summary>Gets the code of a symbol, right-aligned.</summary>
    /// <param name="symbol">The symbol, 0 to 255.</param>
    /// <returns>The code; meaningful when <see cref="LengthOf"/> is not 0.</returns>
    internal int CodeOf(int symbol)
    {
        return _codes[symbol];
    }

    // Figure K.1: the code size of every symbol by repeated merging of the two least frequent. False when a size exceeds 32 bits.
    private static bool TryBuildCodeSizes(long[] frequencies, out int[] codeSize)
    {
        long[] freq = (long[])frequencies.Clone();
        freq[MaxSymbols] = 1;
        codeSize = new int[MaxSymbols + 1];
        int[] others = new int[MaxSymbols + 1];
        Array.Fill(others, -1);
        while (true)
        {
            int v1 = LeastFrequent(freq, exclude: -1);
            if (v1 < 0)
            {
                break;
            }

            int v2 = LeastFrequent(freq, exclude: v1);
            if (v2 < 0)
            {
                break;
            }

            freq[v1] += freq[v2];
            freq[v2] = 0;
            codeSize[v1]++;
            while (others[v1] >= 0)
            {
                v1 = others[v1];
                codeSize[v1]++;
            }

            others[v1] = v2;
            codeSize[v2]++;
            while (others[v2] >= 0)
            {
                v2 = others[v2];
                codeSize[v2]++;
            }
        }

        foreach (int size in codeSize)
        {
            if (size > MaxRawLength)
            {
                return false;
            }
        }

        return true;
    }

    // The symbol with the smallest nonzero frequency; the larger symbol wins a tie (figure K.1). -1 when none is left.
    private static int LeastFrequent(long[] freq, int exclude)
    {
        long best = long.MaxValue;
        int index = -1;
        for (int i = 0; i < freq.Length; i++)
        {
            if (i != exclude && freq[i] > 0 && freq[i] <= best)
            {
                best = freq[i];
                index = i;
            }
        }

        return index;
    }
}

/// <summary>
/// The entropy-coded bit stream of the JPEG encoder (ITU-T T.81 annex B.1.1.5, F.1.2): bits go in most significant first, a data byte of
/// 0xFF is followed by a 0x00 byte, and a segment ends at a restart marker or the end of the image with the missing bits of the last byte
/// set to one. Bytes collect in a buffer and go to the stream when it fills.
/// </summary>
internal sealed class JpegBitWriter
{
    private const int BufferLength = 16 * 1024;

    private readonly Stream _output;
    private readonly byte[] _buffer = new byte[BufferLength];
    private int _length;
    private ulong _accumulator;
    private int _bitCount;

    /// <summary>Initializes a writer.</summary>
    /// <param name="output">The stream that receives the bytes; the writer does not close it.</param>
    internal JpegBitWriter(Stream output)
    {
        _output = output;
    }

    /// <summary>Writes the low <paramref name="count"/> bits of a value, most significant first.</summary>
    /// <param name="value">The value; bits above <paramref name="count"/> must be zero.</param>
    /// <param name="count">The number of bits, 0 to 32.</param>
    internal void PutBits(uint value, int count)
    {
        if (count == 0)
        {
            return;
        }

        _accumulator = (_accumulator << count) | value;
        _bitCount += count;
        while (_bitCount >= 8)
        {
            _bitCount -= 8;
            WriteDataByte((byte)(_accumulator >> _bitCount));
        }
    }

    /// <summary>Pads the last byte with one bits, as the end of a segment demands.</summary>
    internal void AlignWithOnes()
    {
        if (_bitCount > 0)
        {
            PutBits((1u << (8 - _bitCount)) - 1, 8 - _bitCount);
        }

        _accumulator = 0;
        _bitCount = 0;
    }

    /// <summary>Writes a marker (0xFF and the code) directly; the bit stream must be byte aligned.</summary>
    /// <param name="marker">The second byte of the marker.</param>
    internal void WriteMarker(byte marker)
    {
        WriteRawByte(0xFF);
        WriteRawByte(marker);
    }

    /// <summary>Writes bytes directly, without stuffing; the bit stream must be byte aligned.</summary>
    /// <param name="bytes">The bytes of a marker segment.</param>
    internal void WriteRaw(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            WriteRawByte(value);
        }
    }

    /// <summary>Hands the buffered bytes to the stream.</summary>
    internal void Flush()
    {
        if (_length > 0)
        {
            _output.Write(_buffer, 0, _length);
            _length = 0;
        }
    }

    private void WriteDataByte(byte value)
    {
        WriteRawByte(value);
        if (value == 0xFF)
        {
            WriteRawByte(0x00);
        }
    }

    private void WriteRawByte(byte value)
    {
        if (_length == _buffer.Length)
        {
            Flush();
        }

        _buffer[_length++] = value;
    }
}
