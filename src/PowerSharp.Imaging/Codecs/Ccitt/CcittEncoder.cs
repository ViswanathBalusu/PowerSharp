// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.Ccitt;

/// <summary>
/// Encodes bilevel rows as a bare CCITT stream (FR-IMG-351): Group 4 (K &lt; 0, ITU-T T.6 MMR), Group 3 one-dimensional (K = 0, T.4 MH)
/// with EOLs and optional byte alignment or without EOLs, modified Huffman rows without EOL (TIFF compression 2), and Group 3
/// two-dimensional (K &gt; 0, T.4 MR). <see cref="CcittDecoder"/> with the same <see cref="CcittDecoderOptions"/> returns the same rows.
/// </summary>
/// <remarks>
/// <para>
/// The parameters have the meaning that they have for decoding. K selects the coding. <see cref="CcittDecoderOptions.EncodedByteAlign"/>
/// pads with zero bits so that every row starts on a byte boundary: for Group 4 and for rows without EOL before the row (and before its tag
/// bit), for rows with an EOL after the EOL (and its tag bit), as FR-IMG-347 says. With the alignment every EOL of the RTC is padded the
/// same way (and the first one preceded by fill bits when the rows have no EOL), because the decoder moves to a byte boundary at those
/// places. <see cref="CcittDecoderOptions.EndOfLine"/> puts an
/// EOL before every Group 3 row (Group 4 has none; a stream without it has none, except the EOLs of RTC, and for K above 0 the tag bit
/// stands alone before every row). <see cref="CcittDecoderOptions.EndOfBlock"/> ends the data with RTC (six EOLs, each with its tag bit
/// when K is above 0) or EOFB (two EOLs); false writes nothing after the last row. <see cref="CcittDecoderOptions.ByteAlignedRowsWithoutEol"/>
/// with K = 0 writes modified Huffman rows: every row padded to a byte boundary, no EOL and no RTC (<c>EndOfLine</c>, <c>EndOfBlock</c> and
/// <c>EncodedByteAlign</c> are not looked at). <see cref="CcittDecoderOptions.LeastSignificantBitFirst"/> writes the bits of each byte
/// from its least significant end (TIFF FillOrder 2). <see cref="CcittDecoderOptions.Rows"/> is not looked at: the number of rows is an
/// argument.
/// </para>
/// <para>
/// Modes. Every row after the first is coded against the row before it, the first against an imaginary white row (Group 4), and for
/// K above 0 the first row of every K rows is coded one-dimensionally and gets the tag bit 1, the others get 0. The mode is chosen by the
/// rules of T.6 section 2.2.1 (and T.4 section 4.2.1.3): pass mode when b2 lies left of a1, else a vertical mode when a1 is at most three
/// pixels from b1, else horizontal mode. A run of 64 pixels or more is written as make-up codes and one terminating code (T.4 section 4.1).
/// </para>
/// <para>
/// Bounds. The rows are read from the caller's buffer, which the encoder sizes against: it needs <c>(Columns + 7) / 8</c> bytes for each
/// row and reads no more. The work is linear in the size of the input and the output is at most a few bits for every changing element.
/// The bits of a row past <see cref="CcittDecoderOptions.Columns"/> are not looked at. The encoder checks cancellation every 64 rows.
/// </para>
/// </remarks>
internal static class CcittEncoder
{
    private const int CancellationInterval = 64;

    private const int InitialCapacity = 256;

    private const int EolLength = CcittCodes.EolLength;

    private const int RtcEols = 6;

    private const int EofbEols = 2;

    // Mode codes by CcittMode, parsed from the standard strings of CcittCodes so that the tables of the decoder and the encoder are one.
    private static readonly (uint Bits, int Length)[] s_modeCodes = BuildModeCodes();

    /// <summary>Encodes rows.</summary>
    /// <param name="rows">
    /// The rows, one after the other, each <c>(Columns + 7) / 8</c> bytes: one bit per pixel, 1 = black, most significant bit first; the bits
    /// past the width are ignored. Longer data than <paramref name="rowCount"/> rows is not looked at.
    /// </param>
    /// <param name="rowCount">The number of rows to encode, not negative.</param>
    /// <param name="options">The parameters of the stream, as for <see cref="CcittDecoder"/>.</param>
    /// <param name="cancellationToken">Checked every 64 rows.</param>
    /// <returns>The encoded bytes; the last byte is padded with zero bits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="CcittDecoderOptions.Columns"/> is below 1, <paramref name="rowCount"/> is negative, or <paramref name="rows"/> is shorter than <paramref name="rowCount"/> rows.</exception>
    /// <exception cref="InvalidOperationException">The encoded data would be larger than the largest array.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static byte[] Encode(ReadOnlySpan<byte> rows, int rowCount, CcittDecoderOptions options, CancellationToken cancellationToken = default)
    {
        int columns = options.Columns;
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        long rowBytes = ((long)columns + 7) / 8;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)rows.Length, rowBytes * rowCount, nameof(rows));

        int k = options.K;
        bool group4 = k < 0;
        bool withoutEol = options.ByteAlignedRowsWithoutEol && k == 0;
        bool eol = !group4 && !withoutEol && options.EndOfLine;
        bool align = withoutEol || options.EncodedByteAlign;

        BitWriter writer = new();
        CcittChangingElements reference = new();
        CcittChangingElements current = new();
        for (int row = 0; row < rowCount; row++)
        {
            if ((row & (CancellationInterval - 1)) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ReadOnlySpan<byte> pixels = rows.Slice((int)(row * rowBytes), (int)rowBytes);
            CollectChanges(pixels, columns, current);
            bool oneDimensional = true;
            if (group4)
            {
                if (align)
                {
                    writer.PadToByte();
                }

                oneDimensional = false;
            }
            else if (k > 0)
            {
                oneDimensional = row % k == 0;
                if (eol)
                {
                    writer.WriteEol();
                    writer.Write(oneDimensional ? 1u : 0u, 1);
                    if (align)
                    {
                        writer.PadToByte();
                    }
                }
                else
                {
                    if (align)
                    {
                        writer.PadToByte();
                    }

                    writer.Write(oneDimensional ? 1u : 0u, 1);
                }
            }
            else if (eol)
            {
                writer.WriteEol();
                if (align)
                {
                    writer.PadToByte();
                }
            }
            else if (align)
            {
                writer.PadToByte();
            }

            if (oneDimensional)
            {
                WriteRuns(writer, current, columns);
            }
            else
            {
                WriteTwoDimensional(writer, reference, current, columns);
            }

            (reference, current) = (current, reference);
        }

        if (group4)
        {
            if (options.EndOfBlock)
            {
                for (int i = 0; i < EofbEols; i++)
                {
                    writer.WriteEol();
                }
            }
        }
        else if (!withoutEol && options.EndOfBlock)
        {
            if (align && !eol)
            {
                // The decoder moves to a byte boundary before it looks for an EOL when the rows are aligned and have no EOL of their own,
                // and again after every EOL, so the fill bits go before the first EOL and every EOL is padded.
                writer.PadToByte();
            }

            for (int i = 0; i < RtcEols; i++)
            {
                writer.WriteEol();
                if (k > 0)
                {
                    writer.Write(1, 1);
                }

                if (align)
                {
                    writer.PadToByte();
                }
            }
        }

        return writer.ToArray(options.LeastSignificantBitFirst);
    }

    // Collects the changing elements of a row (T.4 section 4.2.1): the positions whose pixel differs from the one before, the pixel before
    // the first being white. Positions are strictly increasing and below the width.
    private static void CollectChanges(ReadOnlySpan<byte> row, int columns, CcittChangingElements changes)
    {
        changes.Clear();
        int lastByte = row.Length - 1;
        int usedInLast = columns & 7;
        uint previous = 0;
        for (int index = 0; index <= lastByte; index++)
        {
            uint value = row[index];
            uint validBits = 0xFF;
            if (index == lastByte && usedInLast != 0)
            {
                validBits = (0xFFu << (8 - usedInLast)) & 0xFF;
                value &= validBits;
            }

            // Bit 7 of the difference is the first pixel of the byte against the last pixel of the byte before.
            uint difference = (value ^ ((value >> 1) | (previous << 7))) & validBits;
            previous = value & 1;
            while (difference != 0)
            {
                int leading = BitOperations.LeadingZeroCount(difference) - 24;
                _ = changes.Add((index << 3) + leading);
                difference &= ~(0x80u >> leading);
            }
        }
    }

    // One-dimensional row: alternating white and black runs, white first (it may be 0 pixels), until the width.
    private static void WriteRuns(BitWriter writer, CcittChangingElements changes, int columns)
    {
        int position = 0;
        bool black = false;
        for (int i = 0; i < changes.Count; i++)
        {
            int next = changes[i];
            WriteRun(writer, black, next - position);
            position = next;
            black = !black;
        }

        WriteRun(writer, black, columns - position);
    }

    // A run: make-up codes for what it holds of 64 or more, then the terminating code (T.4 section 4.1).
    private static void WriteRun(BitWriter writer, bool black, int length)
    {
        int rest = length;
        while (rest > CcittCodes.MaxMakeUpRun)
        {
            WriteCode(writer, black, CcittCodes.MaxMakeUpRun);
            rest -= CcittCodes.MaxMakeUpRun;
        }

        if (rest > CcittCodes.MaxTerminatingRun)
        {
            int makeUp = rest & ~CcittCodes.MaxTerminatingRun;
            WriteCode(writer, black, makeUp);
            rest -= makeUp;
        }

        WriteCode(writer, black, rest);
    }

    private static void WriteCode(BitWriter writer, bool black, int run)
    {
        _ = CcittCodes.TryGetCode(black, run, out uint bits, out int length);
        writer.Write(bits, length);
    }

    private static void WriteMode(BitWriter writer, CcittMode mode)
    {
        (uint bits, int length) = s_modeCodes[(int)mode];
        writer.Write(bits, length);
    }

    // Two-dimensional row against a reference line (T.4 section 4.2.1, T.6 section 2.2.1): a0 starts on an imaginary white pixel before
    // the row, b1 is the first changing element of the reference line right of a0 whose colour is opposite to a0's, b2 the next one.
    private static void WriteTwoDimensional(BitWriter writer, CcittChangingElements reference, CcittChangingElements current, int columns)
    {
        int a0 = -1;
        bool black = false;
        int currentCursor = 0;
        int referenceCursor = 0;
        while (a0 < columns)
        {
            while (currentCursor < current.Count && current[currentCursor] <= a0)
            {
                currentCursor++;
            }

            while (referenceCursor < reference.Count && reference[referenceCursor] <= a0)
            {
                referenceCursor++;
            }

            int a1 = current.GetOrEnd(currentCursor, columns);
            int a2 = current.GetOrEnd(currentCursor + 1, columns);
            int index = referenceCursor + ((((referenceCursor & 1) == 1) == black) ? 0 : 1);
            int b1 = reference.GetOrEnd(index, columns);
            int b2 = reference.GetOrEnd(index + 1, columns);

            if (b2 < a1)
            {
                WriteMode(writer, CcittMode.Pass);
                a0 = b2;
            }
            else if (a1 - b1 is >= -3 and <= 3)
            {
                WriteMode(writer, GetVerticalMode(a1 - b1));
                a0 = a1;
                black = !black;
            }
            else
            {
                WriteMode(writer, CcittMode.Horizontal);
                WriteRun(writer, black, a1 - Math.Max(a0, 0));
                WriteRun(writer, !black, a2 - a1);
                a0 = a2;
            }
        }
    }

    private static CcittMode GetVerticalMode(int offset)
    {
        return offset switch
        {
            0 => CcittMode.Vertical0,
            1 => CcittMode.VerticalRight1,
            2 => CcittMode.VerticalRight2,
            3 => CcittMode.VerticalRight3,
            -1 => CcittMode.VerticalLeft1,
            -2 => CcittMode.VerticalLeft2,
            _ => CcittMode.VerticalLeft3,
        };
    }

    private static (uint Bits, int Length)[] BuildModeCodes()
    {
        var codes = new (uint Bits, int Length)[(int)CcittMode.Extension + 1];
        foreach ((CcittMode mode, string code) in CcittCodes.StandardCodes.Modes)
        {
            uint bits = 0;
            foreach (char bit in code)
            {
                bits = (bits << 1) | (bit == '1' ? 1u : 0u);
            }

            codes[(int)mode] = (bits, code.Length);
        }

        return codes;
    }

    /// <summary>Collects bits, most significant first, into bytes.</summary>
    private sealed class BitWriter
    {
        private byte[] _buffer;

        private int _length;

        private uint _pending;

        private int _pendingBits;

        internal BitWriter()
        {
            _buffer = new byte[InitialCapacity];
            _length = 0;
            _pending = 0;
            _pendingBits = 0;
        }

        // Appends the low <count> bits of bits (count at most 24), first bit first.
        internal void Write(uint bits, int count)
        {
            _pending = (_pending << count) | (bits & ((1u << count) - 1));
            _pendingBits += count;
            while (_pendingBits >= 8)
            {
                _pendingBits -= 8;
                Append((byte)(_pending >> _pendingBits));
            }

            _pending &= (1u << _pendingBits) - 1;
        }

        internal void WriteEol()
        {
            Write(1, EolLength);
        }

        internal void PadToByte()
        {
            if (_pendingBits != 0)
            {
                Write(0, 8 - _pendingBits);
            }
        }

        internal byte[] ToArray(bool leastSignificantBitFirst)
        {
            PadToByte();
            byte[] result = _buffer.AsSpan(0, _length).ToArray();
            if (leastSignificantBitFirst)
            {
                for (int i = 0; i < result.Length; i++)
                {
                    result[i] = Reverse(result[i]);
                }
            }

            return result;
        }

        private static byte Reverse(byte value)
        {
            uint v = value;
            v = ((v & 0xF0u) >> 4) | ((v & 0x0Fu) << 4);
            v = ((v & 0xCCu) >> 2) | ((v & 0x33u) << 2);
            v = ((v & 0xAAu) >> 1) | ((v & 0x55u) << 1);
            return (byte)v;
        }

        private void Append(byte value)
        {
            if (_length == _buffer.Length)
            {
                if (_buffer.Length >= Array.MaxLength)
                {
                    throw new InvalidOperationException("The encoded CCITT data would be larger than the largest array.");
                }

                Array.Resize(ref _buffer, (int)Math.Min((long)_buffer.Length * 2, Array.MaxLength));
            }

            _buffer[_length++] = value;
        }
    }
}
