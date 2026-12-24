// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>Decodes a VP8 key frame (RFC 6386) to its luma and chroma planes.</summary>
/// <remarks>
/// Damaged data never throws: the decode stops and <see cref="Error"/> names the cause. The caller checks the size against its limits
/// before <see cref="TryDecode"/>, which allocates the planes.
/// </remarks>
internal sealed class Vp8Decoder
{
    internal const int PredictDc = 0;
    internal const int PredictVertical = 1;
    internal const int PredictHorizontal = 2;
    internal const int PredictTrueMotion = 3;
    internal const int PredictSubblocks = 4;

    // The border of a plane: one column left of the frame, one row above it and room for the pixels above and to the right of a subblock.
    internal const int Margin = 8;

    internal static ReadOnlySpan<byte> Zigzag => [0, 1, 4, 8, 5, 2, 3, 6, 9, 12, 13, 10, 7, 11, 14, 15];

    internal static ReadOnlySpan<byte> Bands => [0, 1, 2, 3, 6, 4, 5, 6, 6, 6, 6, 6, 6, 6, 6, 7];

    private readonly byte[] _data;
    private readonly int _offset;
    private readonly int _length;
    private readonly CancellationToken _cancellationToken;

    private readonly byte[] _probabilities = new byte[4 * 8 * 3 * 11];
    private readonly byte[] _segmentProbabilities = [255, 255, 255];
    private readonly int[] _segmentQuantizer = new int[4];
    private readonly int[] _segmentFilter = new int[4];
    private readonly int[] _referenceDelta = new int[4];
    private readonly int[] _modeDelta = new int[4];
    private readonly short[] _coefficients = new short[25 * 16];
    private int _firstOffset;
    private int _firstLength;
    private bool _segmented;
    private bool _updateMap;
    private bool _segmentAbsolute;
    private bool _simpleFilter;
    private int _filterLevel;
    private int _sharpness;
    private bool _filterDeltas;
    private int _macroblocksWide;
    private int _macroblocksHigh;

    internal Vp8Decoder(byte[] data, int offset, int length, CancellationToken cancellationToken)
    {
        _data = data;
        _offset = offset;
        _length = length;
        _cancellationToken = cancellationToken;
    }

    internal string? Error { get; private set; }

    internal int Width { get; private set; }

    internal int Height { get; private set; }

    internal byte[] Luma { get; private set; } = [];

    internal byte[] ChromaBlue { get; private set; } = [];

    internal byte[] ChromaRed { get; private set; } = [];

    internal int LumaStride { get; private set; }

    internal int ChromaStride { get; private set; }

    /// <summary>Gets the index of the pixel (0, 0) in the luma plane.</summary>
    internal int LumaOrigin => LumaStride + Margin;

    /// <summary>Gets the index of the pixel (0, 0) in a chroma plane.</summary>
    internal int ChromaOrigin => ChromaStride + Margin;

    /// <summary>Reads the uncompressed data chunk of a key frame (RFC 6386, section 9.1).</summary>
    internal bool TryReadHeader()
    {
        ReadOnlySpan<byte> data = _data.AsSpan(_offset, _length);
        if (data.Length < 10)
        {
            return Fail("The frame ends inside its header.");
        }

        int tag = data[0] | (data[1] << 8) | (data[2] << 16);
        if ((tag & 1) != 0)
        {
            return Fail("The frame is not a key frame.");
        }

        if (((tag >> 1) & 7) > 3)
        {
            return Fail("The version of the frame is reserved.");
        }

        if (data[3] != 0x9D || data[4] != 0x01 || data[5] != 0x2A)
        {
            return Fail("The start code of the frame is missing.");
        }

        Width = (data[6] | (data[7] << 8)) & 0x3FFF;
        Height = (data[8] | (data[9] << 8)) & 0x3FFF;
        if (Width == 0 || Height == 0)
        {
            return Fail("The frame has no pixels.");
        }

        _firstOffset = _offset + 10;
        _firstLength = (tag >> 5) & 0x7FFFF;
        return _firstLength <= _length - 10 || Fail("The data ends inside the first partition.");
    }

    internal bool TryDecode()
    {
        var header = new BoolDecoder(_data, _firstOffset, _firstLength);
        header.Literal(2); // Color space and clamping: the pixels are clamped always, which changes nothing for a valid frame.
        _segmented = header.Literal(1) != 0;
        if (_segmented)
        {
            ReadSegmentation(ref header);
        }

        _simpleFilter = header.Literal(1) != 0;
        _filterLevel = header.Literal(6);
        _sharpness = header.Literal(3);
        _filterDeltas = header.Literal(1) != 0;
        if (_filterDeltas && header.Literal(1) != 0)
        {
            for (int i = 0; i < 4; i++)
            {
                _referenceDelta[i] = header.OptionalSigned(6);
            }

            for (int i = 0; i < 4; i++)
            {
                _modeDelta[i] = header.OptionalSigned(6);
            }
        }

        int partitionCount = 1 << header.Literal(2);
        if (!TryOpenPartitions(partitionCount, out BoolDecoder[] partitions))
        {
            return false;
        }

        int baseQuantizer = header.Literal(7);
        int lumaDcDelta = header.OptionalSigned(4);
        int secondDcDelta = header.OptionalSigned(4);
        int secondAcDelta = header.OptionalSigned(4);
        int chromaDcDelta = header.OptionalSigned(4);
        int chromaAcDelta = header.OptionalSigned(4);
        header.Literal(1); // Whether the probabilities last beyond this frame.

        Vp8Tables.DefaultCoefficientProbabilities.CopyTo(_probabilities);
        ReadOnlySpan<byte> updates = Vp8Tables.CoefficientUpdateProbabilities;
        for (int i = 0; i < _probabilities.Length; i++)
        {
            if (header.Read(updates[i]) != 0)
            {
                _probabilities[i] = (byte)header.Literal(8);
            }
        }

        bool hasSkip = header.Literal(1) != 0;
        int skipProbability = hasSkip ? header.Literal(8) : 0;

        Span<int> factors = stackalloc int[4 * 6];
        for (int segment = 0; segment < 4; segment++)
        {
            int q = !_segmented ? baseQuantizer : _segmentAbsolute ? _segmentQuantizer[segment] : baseQuantizer + _segmentQuantizer[segment];
            SetFactors(factors.Slice(segment * 6, 6), q, lumaDcDelta, secondDcDelta, secondAcDelta, chromaDcDelta, chromaAcDelta);
        }

        _macroblocksWide = (Width + 15) >> 4;
        _macroblocksHigh = (Height + 15) >> 4;
        LumaStride = (_macroblocksWide * 16) + (2 * Margin);
        ChromaStride = (_macroblocksWide * 8) + (2 * Margin);
        Luma = CreatePlane(LumaStride, _macroblocksHigh * 16);
        ChromaBlue = CreatePlane(ChromaStride, _macroblocksHigh * 8);
        ChromaRed = CreatePlane(ChromaStride, _macroblocksHigh * 8);

        // The contexts above: nine flags of nonzero blocks and four subblock modes for each macroblock column.
        byte[] aboveFlags = new byte[_macroblocksWide * 9];
        byte[] aboveModes = new byte[_macroblocksWide * 4];
        Span<byte> leftFlags = stackalloc byte[9];
        Span<byte> leftModes = stackalloc byte[4];
        Span<byte> modes = stackalloc byte[16];
        byte[] filterLevels = new byte[(long)_macroblocksWide * _macroblocksHigh];
        bool[] filterInner = new bool[filterLevels.Length];

        for (int row = 0; row < _macroblocksHigh; row++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            leftFlags.Clear();
            leftModes.Clear();
            ref BoolDecoder tokens = ref partitions[row % partitionCount];
            for (int column = 0; column < _macroblocksWide; column++)
            {
                int segment = 0;
                if (_updateMap)
                {
                    segment = header.Read(_segmentProbabilities[0]) == 0
                        ? header.Read(_segmentProbabilities[1])
                        : 2 + header.Read(_segmentProbabilities[2]);
                }

                bool skip = hasSkip && header.Read(skipProbability) != 0;
                int lumaMode = ReadLumaMode(ref header);
                Span<byte> above = aboveModes.AsSpan(column * 4, 4);
                if (lumaMode == PredictSubblocks)
                {
                    ReadSubblockModes(ref header, above, leftModes, modes);
                }
                else
                {
                    byte implied = ImpliedSubblockMode(lumaMode);
                    above.Fill(implied);
                    leftModes.Fill(implied);
                }

                int chromaMode = header.Read(142) == 0 ? PredictDc : header.Read(114) == 0 ? PredictVertical : header.Read(183) == 0 ? PredictHorizontal : PredictTrueMotion;

                Array.Clear(_coefficients);
                Span<byte> flags = aboveFlags.AsSpan(column * 9, 9);
                bool coded = false;
                if (!skip)
                {
                    coded = ReadResiduals(ref tokens, lumaMode != PredictSubblocks, flags, leftFlags, factors.Slice(segment * 6, 6));
                }
                else
                {
                    flags[..8].Clear();
                    leftFlags[..8].Clear();
                    if (lumaMode != PredictSubblocks)
                    {
                        flags[8] = 0;
                        leftFlags[8] = 0;
                    }
                }

                ReconstructLuma(column, row, lumaMode, modes);
                ReconstructChroma(ChromaBlue, column, row, chromaMode, 16);
                ReconstructChroma(ChromaRed, column, row, chromaMode, 20);

                int index = (row * _macroblocksWide) + column;
                filterLevels[index] = (byte)FilterLevel(segment, lumaMode == PredictSubblocks);
                filterInner[index] = coded || lumaMode == PredictSubblocks;
            }
        }

        bool truncated = header.Truncated;
        foreach (BoolDecoder partition in partitions)
        {
            truncated |= partition.Truncated;
        }

        if (truncated)
        {
            return Fail("The data of the frame ends early.");
        }

        if (_filterLevel != 0)
        {
            ApplyLoopFilter(filterLevels, filterInner);
        }

        return true;
    }

    // Section 14.1: luma DC and AC, second order DC and AC, chroma DC and AC.
    internal static void SetFactors(Span<int> factors, int q, int lumaDcDelta, int secondDcDelta, int secondAcDelta, int chromaDcDelta, int chromaAcDelta)
    {
        factors[0] = Dc(q + lumaDcDelta);
        factors[1] = Ac(q);
        factors[2] = Dc(q + secondDcDelta) * 2;
        factors[3] = Math.Max(Ac(q + secondAcDelta) * 155 / 100, 8);
        factors[4] = Math.Min(Dc(q + chromaDcDelta), 132);
        factors[5] = Ac(q + chromaAcDelta);
    }

    // The subblock mode that a whole block mode stands for in the contexts.
    internal static byte ImpliedSubblockMode(int lumaMode)
    {
        return lumaMode switch { PredictVertical => 2, PredictHorizontal => 3, PredictTrueMotion => 1, _ => 0 };
    }

    // The places of the flags of a chroma block: 4 and 5 belong to U, 6 and 7 to V.
    internal static (int X, int Y) ChromaFlags(int block)
    {
        return (4 + (block & 1) + ((block >> 2) * 2), 4 + ((block >> 1) & 1) + ((block >> 2) * 2));
    }

    // The four pixels above and to the right of the macroblock; in the rightmost column the last pixel above it repeats.
    internal static void ReadBeyond(byte[] luma, int origin, int stride, int row, bool lastColumn, Span<byte> beyond)
    {
        if (row == 0)
        {
            beyond.Fill(127);
        }
        else if (lastColumn)
        {
            beyond.Fill(luma[origin - stride + 15]);
        }
        else
        {
            luma.AsSpan(origin - stride + 16, 4).CopyTo(beyond);
        }
    }

    private static int Dc(int index)
    {
        return Vp8Tables.DcQuantizers[Math.Clamp(index, 0, 127)];
    }

    private static int Ac(int index)
    {
        return Vp8Tables.AcQuantizers[Math.Clamp(index, 0, 127)];
    }

    internal static byte[] CreatePlane(int stride, int rows)
    {
        byte[] plane = new byte[(long)stride * (rows + 2)];

        // Above the frame every pixel is 127, left of it 129 (RFC 6386, section 12).
        plane.AsSpan(0, stride).Fill(127);
        for (int y = 1; y <= rows; y++)
        {
            plane[(y * stride) + Margin - 1] = 129;
        }

        return plane;
    }

    private bool Fail(string error)
    {
        Error ??= error;
        return false;
    }

    private void ReadSegmentation(ref BoolDecoder header)
    {
        _updateMap = header.Literal(1) != 0;
        bool updateData = header.Literal(1) != 0;
        if (updateData)
        {
            _segmentAbsolute = header.Literal(1) != 0;
            for (int i = 0; i < 4; i++)
            {
                _segmentQuantizer[i] = header.OptionalSigned(7);
            }

            for (int i = 0; i < 4; i++)
            {
                _segmentFilter[i] = header.OptionalSigned(6);
            }
        }

        if (_updateMap)
        {
            for (int i = 0; i < 3; i++)
            {
                _segmentProbabilities[i] = header.Literal(1) != 0 ? (byte)header.Literal(8) : (byte)255;
            }
        }
    }

    private bool TryOpenPartitions(int count, out BoolDecoder[] partitions)
    {
        partitions = new BoolDecoder[count];
        int sizes = _firstOffset + _firstLength;
        int end = _offset + _length;
        long position = sizes + (3L * (count - 1));
        if (position > end)
        {
            return Fail("The data ends inside the partition sizes.");
        }

        for (int i = 0; i < count; i++)
        {
            long size = i < count - 1 ? _data[sizes + (3 * i)] | (_data[sizes + (3 * i) + 1] << 8) | (_data[sizes + (3 * i) + 2] << 16) : end - position;
            if (position + size > end)
            {
                return Fail("The data ends inside a partition.");
            }

            partitions[i] = new BoolDecoder(_data, (int)position, (int)size);
            position += size;
        }

        return true;
    }

    private static int ReadLumaMode(ref BoolDecoder header)
    {
        if (header.Read(145) == 0)
        {
            return PredictSubblocks;
        }

        return header.Read(156) == 0
            ? header.Read(163) == 0 ? PredictDc : PredictVertical
            : header.Read(128) == 0 ? PredictHorizontal : PredictTrueMotion;
    }

    private static void ReadSubblockModes(ref BoolDecoder header, Span<byte> above, Span<byte> left, Span<byte> modes)
    {
        for (int i = 0; i < 16; i++)
        {
            int x = i & 3;
            int y = i >> 2;
            ReadOnlySpan<byte> p = Vp8Tables.KeyFrameSubblockModeProbabilities.Slice(((above[x] * 10) + left[y]) * 9, 9);
            int mode;
            if (header.Read(p[0]) == 0)
            {
                mode = 0;
            }
            else if (header.Read(p[1]) == 0)
            {
                mode = 1;
            }
            else if (header.Read(p[2]) == 0)
            {
                mode = 2;
            }
            else if (header.Read(p[3]) == 0)
            {
                mode = header.Read(p[4]) == 0 ? 3 : header.Read(p[5]) == 0 ? 5 : 6;
            }
            else if (header.Read(p[6]) == 0)
            {
                mode = 4;
            }
            else
            {
                mode = header.Read(p[7]) == 0 ? 7 : header.Read(p[8]) == 0 ? 8 : 9;
            }

            modes[i] = above[x] = left[y] = (byte)mode;
        }
    }

    // Reads the tokens of one macroblock (RFC 6386, section 13), dequantizes them and returns whether any block has tokens.
    private bool ReadResiduals(ref BoolDecoder tokens, bool hasSecondOrder, Span<byte> above, Span<byte> left, ReadOnlySpan<int> factors)
    {
        bool coded = false;
        int lumaType = 3;
        int lumaFirst = 0;
        if (hasSecondOrder)
        {
            Span<short> second = stackalloc short[16];
            second.Clear();
            bool any = ReadBlock(ref tokens, 1, 0, above[8] + left[8], factors[2], factors[3], second);
            above[8] = left[8] = any ? (byte)1 : (byte)0;
            coded |= any;
            InverseWalshHadamard(second, _coefficients);
            lumaType = 0;
            lumaFirst = 1;
        }

        for (int block = 0; block < 24; block++)
        {
            int type = block < 16 ? lumaType : 2;
            int first = block < 16 ? lumaFirst : 0;
            (int x, int y) = block < 16 ? (block & 3, block >> 2) : ChromaFlags(block - 16);
            bool any = ReadBlock(
                ref tokens,
                type,
                first,
                above[x] + left[y],
                factors[block < 16 ? 0 : 4],
                factors[block < 16 ? 1 : 5],
                _coefficients.AsSpan(block * 16, 16));
            above[x] = left[y] = any ? (byte)1 : (byte)0;
            coded |= any;
        }

        return coded;
    }

    private bool ReadBlock(ref BoolDecoder tokens, int type, int first, int context, int dcFactor, int acFactor, Span<short> block)
    {
        int position = first;
        bool afterZero = false;
        while (position < 16)
        {
            ReadOnlySpan<byte> p = _probabilities.AsSpan((((((type * 8) + Bands[position]) * 3) + context) * 11), 11);
            if (!afterZero && tokens.Read(p[0]) == 0)
            {
                break;
            }

            int value;
            if (tokens.Read(p[1]) == 0)
            {
                position++;
                context = 0;
                afterZero = true;
                continue;
            }

            if (tokens.Read(p[2]) == 0)
            {
                value = 1;
            }
            else if (tokens.Read(p[3]) == 0)
            {
                value = tokens.Read(p[4]) == 0 ? 2 : 3 + tokens.Read(p[5]);
            }
            else if (tokens.Read(p[6]) == 0)
            {
                value = tokens.Read(p[7]) == 0 ? 5 + tokens.Read(159) : 7 + Extra(ref tokens, [165, 145]);
            }
            else if (tokens.Read(p[8]) == 0)
            {
                value = tokens.Read(p[9]) == 0 ? 11 + Extra(ref tokens, [173, 148, 140]) : 19 + Extra(ref tokens, [176, 155, 140, 135]);
            }
            else
            {
                value = tokens.Read(p[10]) == 0
                    ? 35 + Extra(ref tokens, [180, 157, 141, 134, 130])
                    : 67 + Extra(ref tokens, [254, 254, 243, 230, 196, 177, 153, 140, 133, 130, 129]);
            }

            context = value == 1 ? 1 : 2;
            afterZero = false;
            if (tokens.Read(128) != 0)
            {
                value = -value;
            }

            int index = Zigzag[position++];
            block[index] = unchecked((short)(value * (index == 0 ? dcFactor : acFactor)));
        }

        return position > first;
    }

    private static int Extra(ref BoolDecoder tokens, ReadOnlySpan<byte> probabilities)
    {
        int value = 0;
        foreach (byte probability in probabilities)
        {
            value = (value << 1) + tokens.Read(probability);
        }

        return value;
    }

    // Section 14.3. The results are the DC coefficients of the sixteen luma blocks.
    internal static void InverseWalshHadamard(ReadOnlySpan<short> input, Span<short> coefficients)
    {
        Span<int> temporary = stackalloc int[16];
        for (int i = 0; i < 4; i++)
        {
            int a = input[i] + input[i + 12];
            int b = input[i + 4] + input[i + 8];
            int c = input[i + 4] - input[i + 8];
            int d = input[i] - input[i + 12];
            temporary[i] = a + b;
            temporary[i + 4] = c + d;
            temporary[i + 8] = a - b;
            temporary[i + 12] = d - c;
        }

        for (int i = 0; i < 4; i++)
        {
            int row = i * 4;
            int a = temporary[row] + temporary[row + 3];
            int b = temporary[row + 1] + temporary[row + 2];
            int c = temporary[row + 1] - temporary[row + 2];
            int d = temporary[row] - temporary[row + 3];
            coefficients[row * 16] = (short)((a + b + 3) >> 3);
            coefficients[(row + 1) * 16] = (short)((c + d + 3) >> 3);
            coefficients[(row + 2) * 16] = (short)((a - b + 3) >> 3);
            coefficients[(row + 3) * 16] = (short)((d - c + 3) >> 3);
        }
    }

    // Section 14.4, added to the prediction that is in the plane already (section 14.5).
    internal static void AddInverseTransform(ReadOnlySpan<short> input, byte[] plane, int position, int stride)
    {
        const int CosineMinusOne = 20091;
        const int Sine = 35468;
        Span<int> temporary = stackalloc int[16];
        for (int i = 0; i < 4; i++)
        {
            int a = input[i] + input[i + 8];
            int b = input[i] - input[i + 8];
            int c = ((input[i + 4] * Sine) >> 16) - (input[i + 12] + ((input[i + 12] * CosineMinusOne) >> 16));
            int d = input[i + 4] + ((input[i + 4] * CosineMinusOne) >> 16) + ((input[i + 12] * Sine) >> 16);
            temporary[i] = (short)(a + d);
            temporary[i + 12] = (short)(a - d);
            temporary[i + 4] = (short)(b + c);
            temporary[i + 8] = (short)(b - c);
        }

        for (int i = 0; i < 4; i++)
        {
            int row = i * 4;
            int a = temporary[row] + temporary[row + 2];
            int b = temporary[row] - temporary[row + 2];
            int c = ((temporary[row + 1] * Sine) >> 16) - (temporary[row + 3] + ((temporary[row + 3] * CosineMinusOne) >> 16));
            int d = temporary[row + 1] + ((temporary[row + 1] * CosineMinusOne) >> 16) + ((temporary[row + 3] * Sine) >> 16);
            int at = position + (i * stride);
            plane[at] = Clamp(plane[at] + ((a + d + 4) >> 3));
            plane[at + 1] = Clamp(plane[at + 1] + ((b + c + 4) >> 3));
            plane[at + 2] = Clamp(plane[at + 2] + ((b - c + 4) >> 3));
            plane[at + 3] = Clamp(plane[at + 3] + ((a - d + 4) >> 3));
        }
    }

    private static byte Clamp(int value)
    {
        return (byte)Math.Clamp(value, 0, 255);
    }

    // Sections 12.2 and 12.3: the whole block modes of a block of 1 << sizeBits pixels square.
    internal static void PredictBlock(byte[] plane, int position, int stride, int sizeBits, int mode, bool hasAbove, bool hasLeft)
    {
        int size = 1 << sizeBits;
        switch (mode)
        {
            case PredictVertical:
                for (int y = 0; y < size; y++)
                {
                    plane.AsSpan(position - stride, size).CopyTo(plane.AsSpan(position + (y * stride), size));
                }

                break;
            case PredictHorizontal:
                for (int y = 0; y < size; y++)
                {
                    plane.AsSpan(position + (y * stride), size).Fill(plane[position + (y * stride) - 1]);
                }

                break;
            case PredictTrueMotion:
                int corner = plane[position - stride - 1];
                for (int y = 0; y < size; y++)
                {
                    int left = plane[position + (y * stride) - 1];
                    for (int x = 0; x < size; x++)
                    {
                        plane[position + (y * stride) + x] = Clamp(left + plane[position - stride + x] - corner);
                    }
                }

                break;
            default:
                int sum = 0;
                int shift = sizeBits - 1;
                if (hasAbove)
                {
                    for (int x = 0; x < size; x++)
                    {
                        sum += plane[position - stride + x];
                    }

                    shift++;
                }

                if (hasLeft)
                {
                    for (int y = 0; y < size; y++)
                    {
                        sum += plane[position + (y * stride) - 1];
                    }

                    shift++;
                }

                byte value = hasAbove || hasLeft ? (byte)((sum + (1 << (shift - 1))) >> shift) : (byte)128;
                for (int y = 0; y < size; y++)
                {
                    plane.AsSpan(position + (y * stride), size).Fill(value);
                }

                break;
        }
    }

    // Section 12.3: the ten subblock modes.
    internal static void PredictSubblock(byte[] plane, int position, int stride, int mode, ReadOnlySpan<byte> above)
    {
        // The edge: the left pixels from the bottom up, the corner and the eight pixels above.
        Span<int> e = stackalloc int[13];
        for (int i = 0; i < 4; i++)
        {
            e[3 - i] = plane[position + (i * stride) - 1];
        }

        e[4] = plane[position - stride - 1];
        for (int i = 0; i < 8; i++)
        {
            e[5 + i] = above[i];
        }

        Span<byte> b = stackalloc byte[16];
        switch (mode)
        {
            case 0:
                int sum = 4;
                for (int i = 0; i < 4; i++)
                {
                    sum += e[i] + e[5 + i];
                }

                b.Fill((byte)(sum >> 3));
                break;
            case 1:
                for (int y = 0; y < 4; y++)
                {
                    for (int x = 0; x < 4; x++)
                    {
                        b[(y * 4) + x] = Clamp(e[3 - y] + e[5 + x] - e[4]);
                    }
                }

                break;
            case 2:
                for (int x = 0; x < 4; x++)
                {
                    b[x] = b[4 + x] = b[8 + x] = b[12 + x] = Three(e, 5 + x);
                }

                break;
            case 3:
                b[12..16].Fill((byte)((e[1] + e[0] + e[0] + e[0] + 2) >> 2));
                b[8..12].Fill(Three(e, 1));
                b[4..8].Fill(Three(e, 2));
                b[0..4].Fill(Three(e, 3));
                break;
            case 4:
                for (int y = 0; y < 4; y++)
                {
                    for (int x = 0; x < 4; x++)
                    {
                        // A[n] is e[5 + n].
                        b[(y * 4) + x] = x + y < 6 ? Three(e, 6 + x + y) : (byte)((e[11] + e[12] + e[12] + e[12] + 2) >> 2);
                    }
                }

                break;
            case 5:
                for (int y = 0; y < 4; y++)
                {
                    for (int x = 0; x < 4; x++)
                    {
                        b[(y * 4) + x] = Three(e, 4 + x - y);
                    }
                }

                break;
            case 6:
                b[12] = Three(e, 2);
                b[8] = Three(e, 3);
                b[13] = b[4] = Three(e, 4);
                b[9] = b[0] = Two(e, 4);
                b[14] = b[5] = Three(e, 5);
                b[10] = b[1] = Two(e, 5);
                b[15] = b[6] = Three(e, 6);
                b[11] = b[2] = Two(e, 6);
                b[7] = Three(e, 7);
                b[3] = Two(e, 7);
                break;
            case 7:
                b[0] = Two(e, 5);
                b[4] = Three(e, 6);
                b[8] = b[1] = Two(e, 6);
                b[5] = b[12] = Three(e, 7);
                b[9] = b[2] = Two(e, 7);
                b[13] = b[6] = Three(e, 8);
                b[10] = b[3] = Two(e, 8);
                b[14] = b[7] = Three(e, 9);
                b[11] = Three(e, 10);
                b[15] = Three(e, 11);
                break;
            case 8:
                b[12] = Two(e, 0);
                b[13] = Three(e, 1);
                b[8] = b[14] = Two(e, 1);
                b[9] = b[15] = Three(e, 2);
                b[10] = b[4] = Two(e, 2);
                b[11] = b[5] = Three(e, 3);
                b[6] = b[0] = Two(e, 3);
                b[7] = b[1] = Three(e, 4);
                b[2] = Three(e, 5);
                b[3] = Three(e, 6);
                break;
            default:
                // L[n] is e[3 - n].
                int l0 = e[3];
                int l1 = e[2];
                int l2 = e[1];
                int l3 = e[0];
                b[0] = (byte)((l0 + l1 + 1) >> 1);
                b[1] = (byte)((l0 + l1 + l1 + l2 + 2) >> 2);
                b[2] = b[4] = (byte)((l1 + l2 + 1) >> 1);
                b[3] = b[5] = (byte)((l1 + l2 + l2 + l3 + 2) >> 2);
                b[6] = b[8] = (byte)((l2 + l3 + 1) >> 1);
                b[7] = b[9] = (byte)((l2 + l3 + l3 + l3 + 2) >> 2);
                b[10] = b[11] = b[12] = b[13] = b[14] = b[15] = (byte)l3;
                break;
        }

        for (int y = 0; y < 4; y++)
        {
            b.Slice(y * 4, 4).CopyTo(plane.AsSpan(position + (y * stride), 4));
        }
    }

    private static byte Three(ReadOnlySpan<int> e, int center)
    {
        return (byte)((e[center - 1] + e[center] + e[center] + e[center + 1] + 2) >> 2);
    }

    private static byte Two(ReadOnlySpan<int> e, int first)
    {
        return (byte)((e[first] + e[first + 1] + 1) >> 1);
    }

    private void ReconstructLuma(int column, int row, int mode, ReadOnlySpan<byte> modes)
    {
        int stride = LumaStride;
        int origin = LumaOrigin + (row * 16 * stride) + (column * 16);
        if (mode != PredictSubblocks)
        {
            PredictBlock(Luma, origin, stride, 4, mode, row > 0, column > 0);
            for (int i = 0; i < 16; i++)
            {
                AddInverseTransform(_coefficients.AsSpan(i * 16, 16), Luma, origin + ((i >> 2) * 4 * stride) + ((i & 3) * 4), stride);
            }

            return;
        }

        Span<byte> beyond = stackalloc byte[4];
        ReadBeyond(Luma, origin, stride, row, column == _macroblocksWide - 1, beyond);
        Span<byte> above = stackalloc byte[8];
        for (int i = 0; i < 16; i++)
        {
            int x = i & 3;
            int y = i >> 2;
            int position = origin + (y * 4 * stride) + (x * 4);
            Luma.AsSpan(position - stride, 4).CopyTo(above);
            if (x == 3)
            {
                beyond.CopyTo(above[4..]);
            }
            else
            {
                Luma.AsSpan(position - stride + 4, 4).CopyTo(above[4..]);
            }

            PredictSubblock(Luma, position, stride, modes[i], above);
            AddInverseTransform(_coefficients.AsSpan(i * 16, 16), Luma, position, stride);
        }
    }

    private void ReconstructChroma(byte[] plane, int column, int row, int mode, int firstBlock)
    {
        int stride = ChromaStride;
        int origin = ChromaOrigin + (row * 8 * stride) + (column * 8);
        PredictBlock(plane, origin, stride, 3, mode, row > 0, column > 0);
        for (int i = 0; i < 4; i++)
        {
            AddInverseTransform(_coefficients.AsSpan((firstBlock + i) * 16, 16), plane, origin + ((i >> 1) * 4 * stride) + ((i & 1) * 4), stride);
        }
    }

    // Sections 9.3, 9.4 and 15.4: the filter level of a macroblock of a key frame.
    private int FilterLevel(int segment, bool subblocks)
    {
        int level = _filterLevel;
        if (_segmented)
        {
            level = Math.Clamp(_segmentAbsolute ? _segmentFilter[segment] : level + _segmentFilter[segment], 0, 63);
        }

        if (_filterDeltas)
        {
            // Index 0 of the reference deltas is the current frame, index 0 of the mode deltas the subblock mode.
            level += _referenceDelta[0] + (subblocks ? _modeDelta[0] : 0);
        }

        return Math.Clamp(level, 0, 63);
    }

    private void ApplyLoopFilter(byte[] levels, bool[] inner)
    {
        for (int row = 0; row < _macroblocksHigh; row++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            for (int column = 0; column < _macroblocksWide; column++)
            {
                int index = (row * _macroblocksWide) + column;
                int level = levels[index];
                if (level == 0)
                {
                    continue;
                }

                int interior = level;
                if (_sharpness != 0)
                {
                    interior >>= _sharpness > 4 ? 2 : 1;
                    interior = Math.Min(interior, 9 - _sharpness);
                }

                interior = Math.Max(interior, 1);
                int threshold = level >= 40 ? 2 : level >= 15 ? 1 : 0;
                var edge = new Edge(((level + 2) * 2) + interior, (level * 2) + interior, interior, threshold, _simpleFilter);

                int luma = LumaOrigin + (row * 16 * LumaStride) + (column * 16);
                int chroma = ChromaOrigin + (row * 8 * ChromaStride) + (column * 8);
                FilterEdges(Luma, luma, LumaStride, 16, column > 0, inner[index], edge, vertical: true);
                if (!_simpleFilter)
                {
                    FilterEdges(ChromaBlue, chroma, ChromaStride, 8, column > 0, inner[index], edge, vertical: true);
                    FilterEdges(ChromaRed, chroma, ChromaStride, 8, column > 0, inner[index], edge, vertical: true);
                }

                FilterEdges(Luma, luma, LumaStride, 16, row > 0, inner[index], edge, vertical: false);
                if (!_simpleFilter)
                {
                    FilterEdges(ChromaBlue, chroma, ChromaStride, 8, row > 0, inner[index], edge, vertical: false);
                    FilterEdges(ChromaRed, chroma, ChromaStride, 8, row > 0, inner[index], edge, vertical: false);
                }
            }
        }
    }

    private static void FilterEdges(byte[] plane, int origin, int stride, int size, bool outer, bool inner, in Edge edge, bool vertical)
    {
        // A vertical edge is crossed along the row, a horizontal one along the column.
        int across = vertical ? 1 : stride;
        int along = vertical ? stride : 1;
        if (outer)
        {
            for (int i = 0; i < size; i++)
            {
                FilterSegment(plane, origin + (i * along), across, edge, macroblockEdge: true);
            }
        }

        if (inner)
        {
            for (int at = 4; at < size; at += 4)
            {
                for (int i = 0; i < size; i++)
                {
                    FilterSegment(plane, origin + (at * across) + (i * along), across, edge, macroblockEdge: false);
                }
            }
        }
    }

    // Sections 15.2 and 15.3. position is the first pixel after the edge.
    private static void FilterSegment(byte[] plane, int position, int step, in Edge edge, bool macroblockEdge)
    {
        int p1 = plane[position - (2 * step)];
        int p0 = plane[position - step];
        int q0 = plane[position];
        int q1 = plane[position + step];
        int limit = macroblockEdge ? edge.MacroblockLimit : edge.SubblockLimit;
        if ((Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) / 2) > limit)
        {
            return;
        }

        if (edge.Simple)
        {
            CommonAdjust(plane, position, step, true);
            return;
        }

        int p3 = plane[position - (4 * step)];
        int p2 = plane[position - (3 * step)];
        int q2 = plane[position + (2 * step)];
        int q3 = plane[position + (3 * step)];
        int interior = edge.Interior;
        if (Math.Abs(p3 - p2) > interior || Math.Abs(p2 - p1) > interior || Math.Abs(p1 - p0) > interior
            || Math.Abs(q3 - q2) > interior || Math.Abs(q2 - q1) > interior || Math.Abs(q1 - q0) > interior)
        {
            return;
        }

        bool highVariance = Math.Abs(p1 - p0) > edge.Threshold || Math.Abs(q1 - q0) > edge.Threshold;
        if (!macroblockEdge)
        {
            int a = (CommonAdjust(plane, position, step, highVariance) + 1) >> 1;
            if (!highVariance)
            {
                plane[position + step] = Unsigned(q1 - 128 - a);
                plane[position - (2 * step)] = Unsigned(p1 - 128 + a);
            }

            return;
        }

        if (highVariance)
        {
            CommonAdjust(plane, position, step, true);
            return;
        }

        int w = Signed(Signed(p1 - q1) + (3 * (q0 - p0)));
        int adjust = Signed(((27 * w) + 63) >> 7);
        plane[position] = Unsigned(q0 - 128 - adjust);
        plane[position - step] = Unsigned(p0 - 128 + adjust);
        adjust = Signed(((18 * w) + 63) >> 7);
        plane[position + step] = Unsigned(q1 - 128 - adjust);
        plane[position - (2 * step)] = Unsigned(p1 - 128 + adjust);
        adjust = Signed(((9 * w) + 63) >> 7);
        plane[position + (2 * step)] = Unsigned(q2 - 128 - adjust);
        plane[position - (3 * step)] = Unsigned(p2 - 128 + adjust);
    }

    private static int CommonAdjust(byte[] plane, int position, int step, bool useOuterTaps)
    {
        int p1 = plane[position - (2 * step)] - 128;
        int p0 = plane[position - step] - 128;
        int q0 = plane[position] - 128;
        int q1 = plane[position + step] - 128;
        int a = Signed((useOuterTaps ? Signed(p1 - q1) : 0) + (3 * (q0 - p0)));
        int b = Signed(a + 3) >> 3;
        a = Signed(a + 4) >> 3;
        plane[position] = Unsigned(q0 - a);
        plane[position - step] = Unsigned(p0 + b);
        return a;
    }

    private static int Signed(int value)
    {
        return Math.Clamp(value, -128, 127);
    }

    private static byte Unsigned(int value)
    {
        return (byte)(Signed(value) + 128);
    }

    private readonly record struct Edge(int MacroblockLimit, int SubblockLimit, int Interior, int Threshold, bool Simple);

    // The boolean entropy decoder of section 7.
    private struct BoolDecoder
    {
        private readonly byte[] _data;
        private readonly int _end;
        private int _position;
        private int _missing;
        private uint _value;
        private uint _range;
        private int _bits;

        internal BoolDecoder(byte[] data, int offset, int length)
        {
            _data = data;
            _position = offset;
            _end = offset + length;
            _range = 255;
            _value = (uint)(Next() << 8);
            _value |= (uint)Next();
        }

        /// <summary>Gets a value that tells whether far more bytes were read than the data holds.</summary>
        internal readonly bool Truncated => _missing > 8;

        internal int Read(int probability)
        {
            uint split = 1 + (((_range - 1) * (uint)probability) >> 8);
            uint bigSplit = split << 8;
            int result;
            if (_value >= bigSplit)
            {
                result = 1;
                _range -= split;
                _value -= bigSplit;
            }
            else
            {
                result = 0;
                _range = split;
            }

            while (_range < 128)
            {
                _value <<= 1;
                _range <<= 1;
                if (++_bits == 8)
                {
                    _bits = 0;
                    _value |= (uint)Next();
                }
            }

            return result;
        }

        internal int Literal(int count)
        {
            int value = 0;
            while (count-- > 0)
            {
                value = (value << 1) + Read(128);
            }

            return value;
        }

        // A flag, and when it is set a magnitude followed by a sign.
        internal int OptionalSigned(int count)
        {
            if (Literal(1) == 0)
            {
                return 0;
            }

            int magnitude = Literal(count);
            return Literal(1) != 0 ? -magnitude : magnitude;
        }

        private int Next()
        {
            if (_position < _end)
            {
                return _data[_position++];
            }

            _missing++;
            return 0;
        }
    }
}
