// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Imaging.Codecs.WebP;

/// <summary>Writes a VP8 key frame (RFC 6386): every prediction mode, one quantizer, probabilities fitted to the frame and the normal loop filter.</summary>
/// <remarks>Integer arithmetic only, so the same planes and quality give the same bytes on every platform.</remarks>
internal sealed class Vp8Encoder
{
    private const int WholeModes = 4;
    private const int SubblockModes = 10;
    private const int LevelsPerMacroblock = 25 * 16;
    private const int SecondOrder = 24;
    private const int MaximumLevel = 2048;

    // The size of the first partition has 19 bits (section 9.1).
    private const int MaximumFirstPartition = (1 << 19) - 1;

    // The cost of an event of probability i / 256 in 1/256 bit.
    private static readonly int[] s_costs = CreateCosts();

    private readonly int _width;
    private readonly int _height;
    private readonly int _wide;
    private readonly int _high;
    private readonly byte[] _luma;
    private readonly byte[] _blue;
    private readonly byte[] _red;
    private readonly CancellationToken _cancellationToken;

    private readonly int _lumaStride;
    private readonly int _chromaStride;
    private readonly int _quantizer;
    private readonly int[] _factors = new int[6];
    private readonly int _modeWeight;
    private readonly Macroblock[] _blocks;
    private readonly byte[] _subblockModes;
    private readonly short[] _levels;
    private readonly byte[] _probabilities = new byte[4 * 8 * 3 * 11];
    private byte[] _reconstructedLuma = [];
    private byte[] _reconstructedBlue = [];
    private byte[] _reconstructedRed = [];

    /// <summary>Creates an encoder of three planes that are padded to whole macroblocks, without any space between their rows.</summary>
    internal Vp8Encoder(byte[] luma, byte[] blue, byte[] red, int width, int height, int quality, CancellationToken cancellationToken)
    {
        _luma = luma;
        _blue = blue;
        _red = red;
        _width = width;
        _height = height;
        _wide = (width + 15) >> 4;
        _high = (height + 15) >> 4;
        _cancellationToken = cancellationToken;
        _lumaStride = (_wide * 16) + (2 * Vp8Decoder.Margin);
        _chromaStride = (_wide * 8) + (2 * Vp8Decoder.Margin);
        _quantizer = QuantizerOf(quality);
        Vp8Decoder.SetFactors(_factors, _quantizer, 0, 0, 0, 0, 0);
        _modeWeight = Math.Max(1, _factors[1] * 2 / 5);
        long count = (long)_wide * _high;
        _blocks = new Macroblock[count];
        _subblockModes = new byte[count * 16];
        _levels = new short[count * LevelsPerMacroblock];
    }

    /// <summary>The index of the quantizer tables for a quality from 0 to 100: 127 × x × √x with x = 1 − quality ÷ 100.</summary>
    internal static int QuantizerOf(int quality)
    {
        double x = (100 - quality) / 100.0;
        return (int)((127 * x * Math.Sqrt(x)) + 0.5);
    }

    /// <summary>Encodes the frame. An image with very many macroblocks uses fewer modes, because the partition of the modes is limited in size.</summary>
    internal byte[] Encode()
    {
        byte[] first = [];
        for (Effort effort = Effort.AllModes; effort <= Effort.OneMode; effort++)
        {
            Analyze(effort);
            FitProbabilities();
            first = WriteFirstPartition(effort != Effort.OneMode);
            if (first.Length <= MaximumFirstPartition)
            {
                break;
            }
        }

        var tokens = new Vp8BoolEncoder();
        CodeTokens(tokens, null);
        byte[] second = tokens.Finish();
        byte[] frame = new byte[10L + first.Length + second.Length];
        int tag = (1 << 4) | (first.Length << 5); // A key frame of version 0 that is shown.
        frame[0] = (byte)tag;
        frame[1] = (byte)(tag >> 8);
        frame[2] = (byte)(tag >> 16);
        frame[3] = 0x9D;
        frame[4] = 0x01;
        frame[5] = 0x2A;
        frame[6] = (byte)_width;
        frame[7] = (byte)(_width >> 8);
        frame[8] = (byte)_height;
        frame[9] = (byte)(_height >> 8);
        first.CopyTo(frame, 10);
        second.CopyTo(frame, 10 + first.Length);
        return frame;
    }

    private static int[] CreateCosts()
    {
        int[] costs = new int[257];
        for (int i = 1; i <= 256; i++)
        {
            // The logarithm of i to the base 2 with 8 bits of fraction, by squaring.
            int whole = int.Log2(i);
            ulong x = (ulong)i << (30 - whole);
            int result = whole;
            for (int bit = 0; bit < 8; bit++)
            {
                x = (x * x) >> 30;
                result <<= 1;
                if (x >= 1UL << 31)
                {
                    x >>= 1;
                    result |= 1;
                }
            }

            costs[i] = (8 << 8) - result;
        }

        costs[0] = 9 << 8;
        return costs;
    }

    private static int Cost(int bit, int probability)
    {
        return s_costs[bit == 0 ? probability : 256 - probability];
    }

    private void Analyze(Effort effort)
    {
        _reconstructedLuma = Vp8Decoder.CreatePlane(_lumaStride, _high * 16);
        _reconstructedBlue = Vp8Decoder.CreatePlane(_chromaStride, _high * 8);
        _reconstructedRed = Vp8Decoder.CreatePlane(_chromaStride, _high * 8);
        Array.Clear(_levels);
        byte[] aboveModes = new byte[_wide * 4];
        Span<byte> leftModes = stackalloc byte[4];
        for (int row = 0; row < _high; row++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            leftModes.Clear();
            for (int column = 0; column < _wide; column++)
            {
                AnalyzeMacroblock(column, row, effort, aboveModes.AsSpan(column * 4, 4), leftModes);
            }
        }
    }

    private void AnalyzeMacroblock(int column, int row, Effort effort, Span<byte> aboveModes, Span<byte> leftModes)
    {
        int index = (row * _wide) + column;
        Span<short> levels = _levels.AsSpan(index * LevelsPerMacroblock, LevelsPerMacroblock);
        Span<byte> modes = _subblockModes.AsSpan(index * 16, 16);
        int target = Vp8Decoder.Margin + _lumaStride + (row * 16 * _lumaStride) + (column * 16);
        int source = (row * 16 * _wide * 16) + (column * 16);
        int mode = Vp8Decoder.PredictDc;
        if (effort != Effort.OneMode)
        {
            long best = long.MaxValue;
            for (int candidate = 0; candidate < WholeModes; candidate++)
            {
                Vp8Decoder.PredictBlock(_reconstructedLuma, target, _lumaStride, 4, candidate, row > 0, column > 0);
                long score = (256L * Difference(_luma, source, _wide * 16, _reconstructedLuma, target, _lumaStride, 16)) + (_modeWeight * (long)WholeModeCost(candidate));
                if (score < best)
                {
                    best = score;
                    mode = candidate;
                }
            }

            if (effort == Effort.AllModes && TrySubblocks(column, row, best, source, target, aboveModes, leftModes, modes, levels))
            {
                mode = Vp8Decoder.PredictSubblocks;
            }
        }

        if (mode != Vp8Decoder.PredictSubblocks)
        {
            byte implied = Vp8Decoder.ImpliedSubblockMode(mode);
            aboveModes.Fill(implied);
            leftModes.Fill(implied);
            Vp8Decoder.PredictBlock(_reconstructedLuma, target, _lumaStride, 4, mode, row > 0, column > 0);
            EncodeWholeLuma(source, target, levels);
        }
        else
        {
            modes[12..].CopyTo(aboveModes);
            for (int y = 0; y < 4; y++)
            {
                leftModes[y] = modes[(y * 4) + 3];
            }
        }

        int chromaTarget = Vp8Decoder.Margin + _chromaStride + (row * 8 * _chromaStride) + (column * 8);
        int chromaSource = (row * 8 * _wide * 8) + (column * 8);
        int chromaMode = Vp8Decoder.PredictDc;
        if (effort != Effort.OneMode)
        {
            long best = long.MaxValue;
            for (int candidate = 0; candidate < WholeModes; candidate++)
            {
                Vp8Decoder.PredictBlock(_reconstructedBlue, chromaTarget, _chromaStride, 3, candidate, row > 0, column > 0);
                Vp8Decoder.PredictBlock(_reconstructedRed, chromaTarget, _chromaStride, 3, candidate, row > 0, column > 0);
                long difference = (long)Difference(_blue, chromaSource, _wide * 8, _reconstructedBlue, chromaTarget, _chromaStride, 8)
                    + Difference(_red, chromaSource, _wide * 8, _reconstructedRed, chromaTarget, _chromaStride, 8);
                long score = (256 * difference) + (_modeWeight * (long)ChromaModeCost(candidate));
                if (score < best)
                {
                    best = score;
                    chromaMode = candidate;
                }
            }
        }

        EncodeChroma(_blue, chromaSource, _reconstructedBlue, chromaTarget, chromaMode, column, row, levels[(16 * 16)..]);
        EncodeChroma(_red, chromaSource, _reconstructedRed, chromaTarget, chromaMode, column, row, levels[(20 * 16)..]);
        _blocks[index] = new Macroblock((byte)mode, (byte)chromaMode, !levels.ContainsAnyExcept((short)0));
    }

    // Codes the macroblock with a mode for each subblock, and stops when that is not better than one mode for all.
    private bool TrySubblocks(
        int column,
        int row,
        long limit,
        int source,
        int target,
        ReadOnlySpan<byte> aboveModes,
        ReadOnlySpan<byte> leftModes,
        Span<byte> modes,
        Span<short> levels)
    {
        Span<byte> beyond = stackalloc byte[4];
        Vp8Decoder.ReadBeyond(_reconstructedLuma, target, _lumaStride, row, column == _wide - 1, beyond);
        Span<byte> above = stackalloc byte[8];
        Span<short> coefficients = stackalloc short[16];
        long total = _modeWeight * (long)Cost(0, 145);
        for (int i = 0; i < 16; i++)
        {
            int x = i & 3;
            int y = i >> 2;
            int position = target + (y * 4 * _lumaStride) + (x * 4);
            int from = source + (y * 4 * _wide * 16) + (x * 4);
            _reconstructedLuma.AsSpan(position - _lumaStride, 4).CopyTo(above);
            if (x == 3)
            {
                beyond.CopyTo(above[4..]);
            }
            else
            {
                _reconstructedLuma.AsSpan(position - _lumaStride + 4, 4).CopyTo(above[4..]);
            }

            int aboveMode = y == 0 ? aboveModes[x] : modes[i - 4];
            int leftMode = x == 0 ? leftModes[y] : modes[i - 1];
            long best = long.MaxValue;
            for (int candidate = 0; candidate < SubblockModes; candidate++)
            {
                Vp8Decoder.PredictSubblock(_reconstructedLuma, position, _lumaStride, candidate, above);
                long score = (256L * Difference(_luma, from, _wide * 16, _reconstructedLuma, position, _lumaStride, 4))
                    + (_modeWeight * (long)SubblockModeCost(candidate, aboveMode, leftMode));
                if (score < best)
                {
                    best = score;
                    modes[i] = (byte)candidate;
                }
            }

            total += best;
            if (total >= limit)
            {
                levels[..(16 * 16)].Clear();
                return false;
            }

            Vp8Decoder.PredictSubblock(_reconstructedLuma, position, _lumaStride, modes[i], above);
            Transform(_luma, from, _wide * 16, _reconstructedLuma, position, _lumaStride, coefficients);
            Quantize(coefficients, levels.Slice(i * 16, 16), 0, _factors[0], _factors[1]);
            Vp8Decoder.AddInverseTransform(coefficients, _reconstructedLuma, position, _lumaStride);
        }

        return true;
    }

    private void EncodeWholeLuma(int source, int target, Span<short> levels)
    {
        Span<short> coefficients = stackalloc short[16 * 16];
        Span<short> second = stackalloc short[16];
        for (int i = 0; i < 16; i++)
        {
            Span<short> block = coefficients.Slice(i * 16, 16);
            Transform(_luma, source + ((i >> 2) * 4 * _wide * 16) + ((i & 3) * 4), _wide * 16, _reconstructedLuma, target + ((i >> 2) * 4 * _lumaStride) + ((i & 3) * 4), _lumaStride, block);
            second[i] = block[0];
            Quantize(block, levels.Slice(i * 16, 16), 1, _factors[0], _factors[1]);
        }

        WalshHadamard(second);
        Quantize(second, levels.Slice(SecondOrder * 16, 16), 0, _factors[2], _factors[3]);
        Vp8Decoder.InverseWalshHadamard(second, coefficients);
        for (int i = 0; i < 16; i++)
        {
            Vp8Decoder.AddInverseTransform(coefficients.Slice(i * 16, 16), _reconstructedLuma, target + ((i >> 2) * 4 * _lumaStride) + ((i & 3) * 4), _lumaStride);
        }
    }

    private void EncodeChroma(byte[] plane, int source, byte[] reconstructed, int target, int mode, int column, int row, Span<short> levels)
    {
        Span<short> coefficients = stackalloc short[16];
        Vp8Decoder.PredictBlock(reconstructed, target, _chromaStride, 3, mode, row > 0, column > 0);
        for (int i = 0; i < 4; i++)
        {
            int position = target + ((i >> 1) * 4 * _chromaStride) + ((i & 1) * 4);
            Transform(plane, source + ((i >> 1) * 4 * _wide * 8) + ((i & 1) * 4), _wide * 8, reconstructed, position, _chromaStride, coefficients);
            Quantize(coefficients, levels.Slice(i * 16, 16), 0, _factors[4], _factors[5]);
            Vp8Decoder.AddInverseTransform(coefficients, reconstructed, position, _chromaStride);
        }
    }

    // The sum of the magnitudes of the 4 × 4 Hadamard transforms of the difference, which follows the bits of a residual well.
    private static int Difference(byte[] source, int from, int sourceStride, byte[] target, int position, int stride, int size)
    {
        Span<int> t = stackalloc int[16];
        int sum = 0;
        for (int top = 0; top < size; top += 4)
        {
            for (int left = 0; left < size; left += 4)
            {
                for (int y = 0; y < 4; y++)
                {
                    ReadOnlySpan<byte> a = source.AsSpan(from + ((top + y) * sourceStride) + left, 4);
                    ReadOnlySpan<byte> b = target.AsSpan(position + ((top + y) * stride) + left, 4);
                    int d0 = a[0] - b[0];
                    int d1 = a[1] - b[1];
                    int d2 = a[2] - b[2];
                    int d3 = a[3] - b[3];
                    t[y * 4] = d0 + d1 + d2 + d3;
                    t[(y * 4) + 1] = d0 + d1 - d2 - d3;
                    t[(y * 4) + 2] = d0 - d1 - d2 + d3;
                    t[(y * 4) + 3] = d0 - d1 + d2 - d3;
                }

                for (int x = 0; x < 4; x++)
                {
                    int s0 = t[x] + t[x + 4];
                    int s1 = t[x] - t[x + 4];
                    int s2 = t[x + 8] + t[x + 12];
                    int s3 = t[x + 8] - t[x + 12];
                    sum += Math.Abs(s0 + s2) + Math.Abs(s0 - s2) + Math.Abs(s1 + s3) + Math.Abs(s1 - s3);
                }
            }
        }

        return sum;
    }

    // The transform that the inverse of section 14.4 undoes: its rows are orthogonal and each has a squared length of 4, so a coefficient is
    // half of the product of the difference with its two rows. 5352 and 2217 are √2 cos(π/8) and √2 sin(π/8) with 12 bits of fraction.
    private static void Transform(byte[] source, int from, int sourceStride, byte[] prediction, int position, int stride, Span<short> output)
    {
        const int Cosine = 5352;
        const int Sine = 2217;
        Span<int> t = stackalloc int[16];
        for (int y = 0; y < 4; y++)
        {
            ReadOnlySpan<byte> a = source.AsSpan(from + (y * sourceStride), 4);
            ReadOnlySpan<byte> b = prediction.AsSpan(position + (y * stride), 4);
            int d0 = a[0] - b[0];
            int d1 = a[1] - b[1];
            int d2 = a[2] - b[2];
            int d3 = a[3] - b[3];
            t[y * 4] = (d0 + d1 + d2 + d3) << 3;
            t[(y * 4) + 1] = (((d0 - d3) * Cosine) + ((d1 - d2) * Sine) + 256) >> 9;
            t[(y * 4) + 2] = (d0 - d1 - d2 + d3) << 3;
            t[(y * 4) + 3] = (((d0 - d3) * Sine) - ((d1 - d2) * Cosine) + 256) >> 9;
        }

        for (int x = 0; x < 4; x++)
        {
            int outer = t[x] - t[x + 12];
            int inner = t[x + 4] - t[x + 8];
            output[x] = (short)((t[x] + t[x + 4] + t[x + 8] + t[x + 12] + 8) >> 4);
            output[x + 4] = (short)(((outer * Cosine) + (inner * Sine) + 32768) >> 16);
            output[x + 8] = (short)((t[x] - t[x + 4] - t[x + 8] + t[x + 12] + 8) >> 4);
            output[x + 12] = (short)(((outer * Sine) - (inner * Cosine) + 32768) >> 16);
        }
    }

    // The matrix of section 14.3 is symmetric and its square is 16, so the same sums, halved, go the other way.
    private static void WalshHadamard(Span<short> block)
    {
        Span<int> t = stackalloc int[16];
        for (int i = 0; i < 4; i++)
        {
            int a = block[i] + block[i + 12];
            int b = block[i + 4] + block[i + 8];
            int c = block[i + 4] - block[i + 8];
            int d = block[i] - block[i + 12];
            t[i] = a + b;
            t[i + 4] = c + d;
            t[i + 8] = a - b;
            t[i + 12] = d - c;
        }

        for (int i = 0; i < 16; i += 4)
        {
            int a = t[i] + t[i + 3];
            int b = t[i + 1] + t[i + 2];
            int c = t[i + 1] - t[i + 2];
            int d = t[i] - t[i + 3];
            block[i] = (short)((a + b + 1) >> 1);
            block[i + 1] = (short)((c + d + 1) >> 1);
            block[i + 2] = (short)((a - b + 1) >> 1);
            block[i + 3] = (short)((d - c + 1) >> 1);
        }
    }

    // Writes the levels in zigzag order and replaces the coefficients by what a decoder will have. A third of the step is added before the
    // division, and half of it for the first coefficient, so weak detail gives zeros.
    private static void Quantize(Span<short> coefficients, Span<short> levels, int first, int dcFactor, int acFactor)
    {
        ReadOnlySpan<byte> zigzag = Vp8Decoder.Zigzag;
        if (first != 0)
        {
            coefficients[0] = 0;
        }

        for (int i = first; i < 16; i++)
        {
            int at = zigzag[i];
            int factor = at == 0 ? dcFactor : acFactor;
            int value = coefficients[at];
            int level = Math.Min((Math.Abs(value) + (at == 0 ? factor / 2 : factor / 3)) / factor, MaximumLevel);
            level = Math.Min(level, short.MaxValue / factor);
            level = value < 0 ? -level : level;
            levels[i] = (short)level;
            coefficients[at] = (short)(level * factor);
        }
    }

    private static int WholeModeCost(int mode)
    {
        return Cost(1, 145) + mode switch
        {
            Vp8Decoder.PredictDc => Cost(0, 156) + Cost(0, 163),
            Vp8Decoder.PredictVertical => Cost(0, 156) + Cost(1, 163),
            Vp8Decoder.PredictHorizontal => Cost(1, 156) + Cost(0, 128),
            _ => Cost(1, 156) + Cost(1, 128),
        };
    }

    private static int ChromaModeCost(int mode)
    {
        return mode switch
        {
            Vp8Decoder.PredictDc => Cost(0, 142),
            Vp8Decoder.PredictVertical => Cost(1, 142) + Cost(0, 114),
            Vp8Decoder.PredictHorizontal => Cost(1, 142) + Cost(1, 114) + Cost(0, 183),
            _ => Cost(1, 142) + Cost(1, 114) + Cost(1, 183),
        };
    }

    // The path of each mode through the tree of section 11.2: pairs of a node and a bit.
    private static ReadOnlySpan<byte> SubblockPath(int mode)
    {
        return mode switch
        {
            0 => [0, 0],
            1 => [0, 1, 1, 0],
            2 => [0, 1, 1, 1, 2, 0],
            3 => [0, 1, 1, 1, 2, 1, 3, 0, 4, 0],
            5 => [0, 1, 1, 1, 2, 1, 3, 0, 4, 1, 5, 0],
            6 => [0, 1, 1, 1, 2, 1, 3, 0, 4, 1, 5, 1],
            4 => [0, 1, 1, 1, 2, 1, 3, 1, 6, 0],
            7 => [0, 1, 1, 1, 2, 1, 3, 1, 6, 1, 7, 0],
            8 => [0, 1, 1, 1, 2, 1, 3, 1, 6, 1, 7, 1, 8, 0],
            _ => [0, 1, 1, 1, 2, 1, 3, 1, 6, 1, 7, 1, 8, 1],
        };
    }

    private static ReadOnlySpan<byte> SubblockProbabilities(int above, int left)
    {
        return Vp8Tables.KeyFrameSubblockModeProbabilities.Slice(((above * 10) + left) * 9, 9);
    }

    private static int SubblockModeCost(int mode, int above, int left)
    {
        ReadOnlySpan<byte> probabilities = SubblockProbabilities(above, left);
        ReadOnlySpan<byte> path = SubblockPath(mode);
        int cost = 0;
        for (int i = 0; i < path.Length; i += 2)
        {
            cost += Cost(path[i + 1], probabilities[path[i]]);
        }

        return cost;
    }

    // Replaces each probability of the defaults for which that saves more bits than naming the new one takes (section 13.4).
    private void FitProbabilities()
    {
        long[] counts = new long[_probabilities.Length * 2];
        CodeTokens(null, counts);
        ReadOnlySpan<byte> defaults = Vp8Tables.DefaultCoefficientProbabilities;
        ReadOnlySpan<byte> updates = Vp8Tables.CoefficientUpdateProbabilities;
        for (int i = 0; i < _probabilities.Length; i++)
        {
            long zeros = counts[i * 2];
            long ones = counts[(i * 2) + 1];
            int old = defaults[i];
            _probabilities[i] = (byte)old;
            if (zeros + ones == 0)
            {
                continue;
            }

            int fitted = (int)Math.Clamp(((zeros * 256) + ((zeros + ones) / 2)) / (zeros + ones), 1, 255);
            long before = (zeros * Cost(0, old)) + (ones * Cost(1, old)) + Cost(0, updates[i]);
            long after = (zeros * Cost(0, fitted)) + (ones * Cost(1, fitted)) + Cost(1, updates[i]) + (8 * 256);
            if (after < before)
            {
                _probabilities[i] = (byte)fitted;
            }
        }
    }

    private byte[] WriteFirstPartition(bool useSkip)
    {
        var writer = new Vp8BoolEncoder();
        writer.Literal(0, 2); // The color space, and that a decoder has to clamp.
        writer.Literal(0, 1); // No segments.
        writer.Literal(0, 1); // The normal loop filter.
        writer.Literal(Math.Min(_factors[1] / 6, 63), 6);
        writer.Literal(0, 3); // The sharpness.
        writer.Literal(0, 1); // No deltas of the filter level.
        writer.Literal(0, 2); // One partition of tokens.
        writer.Literal(_quantizer, 7);
        writer.Literal(0, 5); // No deltas of the quantizer.
        writer.Literal(0, 1); // The probabilities last for this frame.
        ReadOnlySpan<byte> defaults = Vp8Tables.DefaultCoefficientProbabilities;
        ReadOnlySpan<byte> updates = Vp8Tables.CoefficientUpdateProbabilities;
        for (int i = 0; i < _probabilities.Length; i++)
        {
            bool changed = _probabilities[i] != defaults[i];
            writer.Write(changed ? 1 : 0, updates[i]);
            if (changed)
            {
                writer.Literal(_probabilities[i], 8);
            }
        }

        long skipped = 0;
        for (int i = 0; i < _blocks.Length; i++)
        {
            skipped += useSkip && _blocks[i].Empty ? 1 : 0;
            _blocks[i] = _blocks[i] with { Skipped = useSkip && _blocks[i].Empty };
        }

        writer.Literal(useSkip ? 1 : 0, 1);
        int skipProbability = (int)Math.Clamp((_blocks.Length - skipped) * 256 / _blocks.Length, 1, 255);
        if (useSkip)
        {
            writer.Literal(skipProbability, 8);
        }

        byte[] aboveModes = new byte[_wide * 4];
        Span<byte> leftModes = stackalloc byte[4];
        for (int index = 0; index < _blocks.Length; index++)
        {
            int column = index % _wide;
            if (column == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                leftModes.Clear();
            }

            Macroblock block = _blocks[index];
            if (useSkip)
            {
                writer.Write(block.Skipped ? 1 : 0, skipProbability);
            }

            Span<byte> above = aboveModes.AsSpan(column * 4, 4);
            if (block.LumaMode == Vp8Decoder.PredictSubblocks)
            {
                writer.Write(0, 145);
                for (int i = 0; i < 16; i++)
                {
                    int mode = _subblockModes[(index * 16) + i];
                    ReadOnlySpan<byte> probabilities = SubblockProbabilities(above[i & 3], leftModes[i >> 2]);
                    ReadOnlySpan<byte> path = SubblockPath(mode);
                    for (int step = 0; step < path.Length; step += 2)
                    {
                        writer.Write(path[step + 1], probabilities[path[step]]);
                    }

                    above[i & 3] = leftModes[i >> 2] = (byte)mode;
                }
            }
            else
            {
                byte implied = Vp8Decoder.ImpliedSubblockMode(block.LumaMode);
                above.Fill(implied);
                leftModes.Fill(implied);
                writer.Write(1, 145);
                bool second = block.LumaMode is Vp8Decoder.PredictHorizontal or Vp8Decoder.PredictTrueMotion;
                writer.Write(second ? 1 : 0, 156);
                writer.Write(block.LumaMode is Vp8Decoder.PredictVertical or Vp8Decoder.PredictTrueMotion ? 1 : 0, second ? 128 : 163);
            }

            writer.Write(block.ChromaMode == Vp8Decoder.PredictDc ? 0 : 1, 142);
            if (block.ChromaMode != Vp8Decoder.PredictDc)
            {
                writer.Write(block.ChromaMode == Vp8Decoder.PredictVertical ? 0 : 1, 114);
                if (block.ChromaMode != Vp8Decoder.PredictVertical)
                {
                    writer.Write(block.ChromaMode == Vp8Decoder.PredictHorizontal ? 0 : 1, 183);
                }
            }
        }

        return writer.Finish();
    }

    // Walks over the tokens of the frame (section 13): counts the outcomes of each probability, or writes them.
    private void CodeTokens(Vp8BoolEncoder? writer, long[]? counts)
    {
        byte[] aboveFlags = new byte[_wide * 9];
        Span<byte> left = stackalloc byte[9];
        for (int index = 0; index < _blocks.Length; index++)
        {
            int column = index % _wide;
            if (column == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                left.Clear();
            }

            Macroblock block = _blocks[index];
            Span<byte> above = aboveFlags.AsSpan(column * 9, 9);
            bool whole = block.LumaMode != Vp8Decoder.PredictSubblocks;
            if (writer is not null ? block.Skipped : block.Empty)
            {
                above[..8].Clear();
                left[..8].Clear();
                if (whole)
                {
                    above[8] = left[8] = 0;
                }

                continue;
            }

            ReadOnlySpan<short> levels = _levels.AsSpan(index * LevelsPerMacroblock, LevelsPerMacroblock);
            if (whole)
            {
                above[8] = left[8] = CodeBlock(writer, counts, 1, 0, above[8] + left[8], levels.Slice(SecondOrder * 16, 16));
            }

            for (int i = 0; i < 24; i++)
            {
                (int x, int y) = i < 16 ? (i & 3, i >> 2) : Vp8Decoder.ChromaFlags(i - 16);
                int type = i >= 16 ? 2 : whole ? 0 : 3;
                above[x] = left[y] = CodeBlock(writer, counts, type, type == 0 ? 1 : 0, above[x] + left[y], levels.Slice(i * 16, 16));
            }
        }
    }

    private byte CodeBlock(Vp8BoolEncoder? writer, long[]? counts, int type, int first, int context, ReadOnlySpan<short> levels)
    {
        int last = levels.LastIndexOfAnyExcept((short)0);
        bool afterZero = false;
        for (int position = first; position < 16; position++)
        {
            int p = (((type * 8) + Vp8Decoder.Bands[position]) * 3 * 11) + (context * 11);
            if (position > last)
            {
                Code(writer, counts, p, 0);
                break;
            }

            if (!afterZero)
            {
                Code(writer, counts, p, 1);
            }

            int value = Math.Abs((int)levels[position]);
            if (value == 0)
            {
                Code(writer, counts, p + 1, 0);
                context = 0;
                afterZero = true;
                continue;
            }

            afterZero = false;
            context = value == 1 ? 1 : 2;
            Code(writer, counts, p + 1, 1);
            Code(writer, counts, p + 2, value == 1 ? 0 : 1);
            if (value > 1)
            {
                Code(writer, counts, p + 3, value <= 4 ? 0 : 1);
                if (value <= 4)
                {
                    Code(writer, counts, p + 4, value == 2 ? 0 : 1);
                    if (value > 2)
                    {
                        Code(writer, counts, p + 5, value - 3);
                    }
                }
                else
                {
                    Code(writer, counts, p + 6, value <= 10 ? 0 : 1);
                    if (value <= 10)
                    {
                        Code(writer, counts, p + 7, value <= 6 ? 0 : 1);
                    }
                    else
                    {
                        Code(writer, counts, p + 8, value <= 34 ? 0 : 1);
                        Code(writer, counts, value <= 34 ? p + 9 : p + 10, value <= 34 ? (value <= 18 ? 0 : 1) : (value <= 66 ? 0 : 1));
                    }

                    if (writer is not null)
                    {
                        WriteExtra(writer, value);
                    }
                }
            }

            writer?.Write(levels[position] < 0 ? 1 : 0, 128);
        }

        return last >= first ? (byte)1 : (byte)0;
    }

    private void Code(Vp8BoolEncoder? writer, long[]? counts, int probability, int bit)
    {
        if (counts is not null)
        {
            counts[(probability * 2) + bit]++;
        }

        writer?.Write(bit, _probabilities[probability]);
    }

    // The extra bits of the six categories (section 13.2).
    private static void WriteExtra(Vp8BoolEncoder writer, int value)
    {
        (int start, byte[] probabilities) = value switch
        {
            <= 6 => (5, s_categories[0]),
            <= 10 => (7, s_categories[1]),
            <= 18 => (11, s_categories[2]),
            <= 34 => (19, s_categories[3]),
            <= 66 => (35, s_categories[4]),
            _ => (67, s_categories[5]),
        };
        value -= start;
        for (int i = 0; i < probabilities.Length; i++)
        {
            writer.Write((value >> (probabilities.Length - 1 - i)) & 1, probabilities[i]);
        }
    }

    private static readonly byte[][] s_categories =
    [
        [159],
        [165, 145],
        [173, 148, 140],
        [176, 155, 140, 135],
        [180, 157, 141, 134, 130],
        [254, 254, 243, 230, 196, 177, 153, 140, 133, 130, 129],
    ];

    private enum Effort
    {
        AllModes,
        WholeModes,
        OneMode,
    }

    private readonly record struct Macroblock(byte LumaMode, byte ChromaMode, bool Empty, bool Skipped = false);
}
