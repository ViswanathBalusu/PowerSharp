// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Imaging;

/// <summary>
/// Inflates the first bytes of a gzip stream into a caller-owned buffer, for recognizing SVGZ (FR-IMG-174). The
/// decoder reads only the supplied span, stops when the output buffer is full or the input ends or is invalid,
/// keeps whatever it has decoded, uses no heap memory and never throws. The CRC and length trailer are not read.
/// </summary>
internal static class GzipPrefix
{
    private const int MaxCodeBits = 15;
    private const int LengthSymbols = 288;
    private const int DistanceSymbols = 30;
    private const int MaxLengthCodes = 286;
    private const int EndOfBlock = 256;

    // Layout of the stack-allocated work area, in shorts.
    private const int LengthCountOffset = 0;
    private const int LengthSymbolOffset = LengthCountOffset + 16;
    private const int DistanceCountOffset = LengthSymbolOffset + LengthSymbols;
    private const int DistanceSymbolOffset = DistanceCountOffset + 16;
    private const int CodeLengthOffset = DistanceSymbolOffset + 32;
    private const int WorkShorts = CodeLengthOffset + 320;

    private static ReadOnlySpan<short> LengthBase => [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];

    private static ReadOnlySpan<byte> LengthExtraBits => [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];

    private static ReadOnlySpan<short> DistanceBase => [1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577];

    private static ReadOnlySpan<byte> DistanceExtraBits => [0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13];

    private static ReadOnlySpan<byte> CodeLengthOrder => [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15];

    /// <summary>Inflates the start of a gzip stream.</summary>
    /// <param name="gzip">The start of the gzip stream, beginning with the <c>1F 8B</c> signature.</param>
    /// <param name="output">Receives the decompressed bytes; decoding stops when it is full.</param>
    /// <returns>The number of bytes written to <paramref name="output"/>, or -1 when the gzip header is invalid.</returns>
    internal static int Inflate(ReadOnlySpan<byte> gzip, Span<byte> output)
    {
        int headerLength = ReadHeaderLength(gzip);
        if (headerLength < 0)
        {
            return -1;
        }

        Span<short> work = stackalloc short[WorkShorts];
        work.Clear();
        Inflater inflater = new(gzip.Slice(headerLength), output, work);
        inflater.Run();
        return inflater.Written;
    }

    // Returns the offset of the deflate data, or -1 when the header is malformed or incomplete (RFC 1952 section 2.3).
    private static int ReadHeaderLength(ReadOnlySpan<byte> gzip)
    {
        if (gzip.Length < 10 || gzip[0] != 0x1F || gzip[1] != 0x8B || gzip[2] != 8)
        {
            return -1;
        }

        int flags = gzip[3];
        if ((flags & 0xE0) != 0)
        {
            return -1;
        }

        int position = 10;
        if ((flags & 4) != 0)
        {
            if (position + 2 > gzip.Length)
            {
                return -1;
            }

            position += 2 + (gzip[position] | (gzip[position + 1] << 8));
        }

        if ((flags & 8) != 0)
        {
            position = SkipZeroTerminated(gzip, position);
        }

        if ((flags & 16) != 0)
        {
            position = SkipZeroTerminated(gzip, position);
        }

        if ((flags & 2) != 0 && position >= 0)
        {
            position += 2;
        }

        return position >= 0 && position <= gzip.Length ? position : -1;
    }

    private static int SkipZeroTerminated(ReadOnlySpan<byte> gzip, int position)
    {
        if (position < 0 || position > gzip.Length)
        {
            return -1;
        }

        int terminator = gzip.Slice(position).IndexOf((byte)0);
        return terminator < 0 ? -1 : position + terminator + 1;
    }

    // Builds the canonical Huffman decoding tables of a code described by the lengths of its symbols. Returns a
    // negative value for an over-subscribed code, 0 for a complete one and a positive value for an incomplete one.
    private static int Construct(Span<short> count, Span<short> symbol, ReadOnlySpan<short> lengths)
    {
        count.Slice(0, MaxCodeBits + 1).Clear();
        for (int i = 0; i < lengths.Length; i++)
        {
            count[lengths[i]]++;
        }

        if (count[0] == lengths.Length)
        {
            return 0;
        }

        int left = 1;
        for (int length = 1; length <= MaxCodeBits; length++)
        {
            left <<= 1;
            left -= count[length];
            if (left < 0)
            {
                return left;
            }
        }

        Span<short> offsets = stackalloc short[MaxCodeBits + 1];
        offsets[1] = 0;
        for (int length = 1; length < MaxCodeBits; length++)
        {
            offsets[length + 1] = (short)(offsets[length] + count[length]);
        }

        for (int i = 0; i < lengths.Length; i++)
        {
            if (lengths[i] != 0)
            {
                symbol[offsets[lengths[i]]++] = (short)i;
            }
        }

        return left;
    }

    private ref struct Inflater
    {
        private readonly ReadOnlySpan<byte> _input;
        private readonly Span<byte> _output;
        private readonly Span<short> _work;
        private int _inputPosition;
        private uint _bitBuffer;
        private int _bitCount;
        private bool _stopped;

        public Inflater(ReadOnlySpan<byte> input, Span<byte> output, Span<short> work)
        {
            _input = input;
            _output = output;
            _work = work;
            _inputPosition = 0;
            _bitBuffer = 0;
            _bitCount = 0;
            Written = 0;
            _stopped = false;
        }

        public int Written { get; private set; }

        public void Run()
        {
            bool last = false;
            while (!last && !_stopped)
            {
                last = Bits(1) == 1;
                int type = Bits(2);
                if (_stopped)
                {
                    return;
                }

                switch (type)
                {
                    case 0:
                        Stored();
                        break;
                    case 1:
                        FixedCodes();
                        break;
                    case 2:
                        DynamicCodes();
                        break;
                    default:
                        _stopped = true;
                        break;
                }
            }
        }

        // Reads need (at most 16) bits, least significant first. At the end of the input it stops the decoder and returns 0.
        private int Bits(int need)
        {
            while (_bitCount < need)
            {
                if (_inputPosition >= _input.Length)
                {
                    _stopped = true;
                    return 0;
                }

                _bitBuffer |= (uint)_input[_inputPosition++] << _bitCount;
                _bitCount += 8;
            }

            int value = (int)(_bitBuffer & ((1u << need) - 1));
            _bitBuffer >>= need;
            _bitCount -= need;
            return value;
        }

        private void Stored()
        {
            // The bit buffer holds fewer than eight bits here: drop them to reach the byte boundary.
            _bitBuffer = 0;
            _bitCount = 0;
            if (_inputPosition + 4 > _input.Length)
            {
                _stopped = true;
                return;
            }

            int length = _input[_inputPosition] | (_input[_inputPosition + 1] << 8);
            int complement = _input[_inputPosition + 2] | (_input[_inputPosition + 3] << 8);
            _inputPosition += 4;
            if ((length ^ 0xFFFF) != complement)
            {
                _stopped = true;
                return;
            }

            int count = Math.Min(length, Math.Min(_input.Length - _inputPosition, _output.Length - Written));
            _input.Slice(_inputPosition, count).CopyTo(_output.Slice(Written));
            _inputPosition += count;
            Written += count;
            if (count < length)
            {
                _stopped = true;
            }
        }

        private void FixedCodes()
        {
            Span<short> lengths = _work.Slice(CodeLengthOffset, 320);
            for (int i = 0; i < LengthSymbols; i++)
            {
                lengths[i] = (short)(i < 144 ? 8 : i < 256 ? 9 : i < 280 ? 7 : 8);
            }

            Construct(_work.Slice(LengthCountOffset, 16), _work.Slice(LengthSymbolOffset, LengthSymbols), lengths.Slice(0, LengthSymbols));
            for (int i = 0; i < DistanceSymbols; i++)
            {
                lengths[i] = 5;
            }

            Construct(_work.Slice(DistanceCountOffset, 16), _work.Slice(DistanceSymbolOffset, 32), lengths.Slice(0, DistanceSymbols));
            Codes();
        }

        private void DynamicCodes()
        {
            int lengthCodes = Bits(5) + 257;
            int distanceCodes = Bits(5) + 1;
            int codeLengthCodes = Bits(4) + 4;
            if (_stopped || lengthCodes > MaxLengthCodes || distanceCodes > DistanceSymbols)
            {
                _stopped = true;
                return;
            }

            Span<short> lengths = _work.Slice(CodeLengthOffset, 320);
            lengths.Clear();
            ReadOnlySpan<byte> order = CodeLengthOrder;
            for (int i = 0; i < codeLengthCodes; i++)
            {
                lengths[order[i]] = (short)Bits(3);
            }

            Span<short> lengthCount = _work.Slice(LengthCountOffset, 16);
            Span<short> lengthSymbol = _work.Slice(LengthSymbolOffset, LengthSymbols);
            if (_stopped || Construct(lengthCount, lengthSymbol, lengths.Slice(0, 19)) < 0)
            {
                _stopped = true;
                return;
            }

            int total = lengthCodes + distanceCodes;
            int index = 0;
            lengths.Clear();
            while (index < total)
            {
                int symbol = Decode(lengthCount, lengthSymbol);
                if (symbol < 0)
                {
                    _stopped = true;
                    return;
                }

                if (symbol < 16)
                {
                    lengths[index++] = (short)symbol;
                    continue;
                }

                short value = 0;
                int repeat;
                if (symbol == 16)
                {
                    if (index == 0)
                    {
                        _stopped = true;
                        return;
                    }

                    value = lengths[index - 1];
                    repeat = 3 + Bits(2);
                }
                else if (symbol == 17)
                {
                    repeat = 3 + Bits(3);
                }
                else
                {
                    repeat = 11 + Bits(7);
                }

                if (_stopped || index + repeat > total)
                {
                    _stopped = true;
                    return;
                }

                while (repeat-- > 0)
                {
                    lengths[index++] = value;
                }
            }

            if (lengths[EndOfBlock] == 0
                || Construct(lengthCount, lengthSymbol, lengths.Slice(0, lengthCodes)) < 0
                || Construct(_work.Slice(DistanceCountOffset, 16), _work.Slice(DistanceSymbolOffset, 32), lengths.Slice(lengthCodes, distanceCodes)) < 0)
            {
                _stopped = true;
                return;
            }

            Codes();
        }

        // Decodes the symbols of one block with the tables in the work area.
        private void Codes()
        {
            Span<short> lengthCount = _work.Slice(LengthCountOffset, 16);
            Span<short> lengthSymbol = _work.Slice(LengthSymbolOffset, LengthSymbols);
            Span<short> distanceCount = _work.Slice(DistanceCountOffset, 16);
            Span<short> distanceSymbol = _work.Slice(DistanceSymbolOffset, 32);
            while (!_stopped)
            {
                int symbol = Decode(lengthCount, lengthSymbol);
                if (symbol < 0)
                {
                    _stopped = true;
                    return;
                }

                if (symbol < EndOfBlock)
                {
                    if (Written >= _output.Length)
                    {
                        _stopped = true;
                        return;
                    }

                    _output[Written++] = (byte)symbol;
                    continue;
                }

                if (symbol == EndOfBlock)
                {
                    return;
                }

                symbol -= EndOfBlock + 1;
                if (symbol >= LengthBase.Length)
                {
                    _stopped = true;
                    return;
                }

                int length = LengthBase[symbol] + Bits(LengthExtraBits[symbol]);
                int distanceSymbolValue = Decode(distanceCount, distanceSymbol);
                if (distanceSymbolValue < 0 || distanceSymbolValue >= DistanceSymbols)
                {
                    _stopped = true;
                    return;
                }

                int distance = DistanceBase[distanceSymbolValue] + Bits(DistanceExtraBits[distanceSymbolValue]);
                if (_stopped || distance > Written)
                {
                    _stopped = true;
                    return;
                }

                int count = Math.Min(length, _output.Length - Written);
                for (int i = 0; i < count; i++)
                {
                    _output[Written] = _output[Written - distance];
                    Written++;
                }

                if (count < length)
                {
                    _stopped = true;
                }
            }
        }

        // Decodes one symbol bit by bit; returns -1 for an invalid code or the end of the input.
        private int Decode(ReadOnlySpan<short> count, ReadOnlySpan<short> symbol)
        {
            int code = 0;
            int first = 0;
            int index = 0;
            for (int length = 1; length <= MaxCodeBits; length++)
            {
                code |= Bits(1);
                if (_stopped)
                {
                    return -1;
                }

                int codesOfLength = count[length];
                if (code - codesOfLength < first)
                {
                    return symbol[index + (code - first)];
                }

                index += codesOfLength;
                first += codesOfLength;
                first <<= 1;
                code <<= 1;
            }

            return -1;
        }
    }
}
