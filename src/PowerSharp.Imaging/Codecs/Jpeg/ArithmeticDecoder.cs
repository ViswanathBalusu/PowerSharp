// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// Decodes the scans of arithmetic-coded frames (SOF9 and SOF10, FR-IMG-264) into a coefficient buffer: the decoder of ITU-T T.81 annex D
/// with the statistical models of F.1.4 for sequential and G.1.3 for progressive scans, conditioned by the DAC segments.
/// </summary>
/// <remarks>
/// An arithmetic code has no invalid codes and an encoder may leave out zeros at the end, so data that ends early goes on as zeros. Only a
/// run past the band or a value past 15 bits shows that the data is corrupt; the rest of its restart interval is left out then.
/// </remarks>
internal ref struct ArithmeticDecoder
{
    private const int CoefficientLimit = 32767;
    private const int PredictorLimit = 1 << 20;
    private const int TableSlots = 4;
    private const int RestartMarkers = 8;

    // Table F.4 and the figures of F.1.4.4.2: the bins of one DC and one AC table.
    private const int DcBins = 49;
    private const int DcMagnitude = 20;
    private const int AcBins = 245;
    private const int AcLowMagnitude = 189;
    private const int AcHighMagnitude = 217;
    private const int MagnitudeBits = 14;

    // The highest magnitude category; a value past it does not fit 16 bits.
    private const int MagnitudeLimit = 0x8000;

    private readonly ReadOnlySpan<byte> _data;
    private readonly Span<byte> _statistics;
    private readonly JpegArithmeticConditioning _conditioning;
    private int _position;
    private bool _ended;
    private uint _code;
    private uint _interval;
    private int _shift;

    private ArithmeticDecoder(ReadOnlySpan<byte> data, Span<byte> statistics, JpegArithmeticConditioning conditioning)
    {
        _data = data;
        _statistics = statistics;
        _conditioning = conditioning;
        _position = 0;
        _ended = false;
        _code = 0;
        _interval = 0;
        _shift = 0;
    }

    // Table D.3: the probability of the less probable symbol, the next state after it and after the more probable one, and whether the
    // two change places (the top bit of the second number).
    private static ReadOnlySpan<ushort> States =>
    [
        0x5A1D, 0x8101, 0x2586, 0x0E02, 0x1114, 0x1003, 0x080B, 0x1204, 0x03D8, 0x1405, 0x01DA, 0x1706, 0x00E5, 0x1907, 0x006F, 0x1C08,
        0x0036, 0x1E09, 0x001A, 0x210A, 0x000D, 0x230B, 0x0006, 0x090C, 0x0003, 0x0A0D, 0x0001, 0x0C0D, 0x5A7F, 0x8F0F, 0x3F25, 0x2410,
        0x2CF2, 0x2611, 0x207C, 0x2712, 0x17B9, 0x2813, 0x1182, 0x2A14, 0x0CEF, 0x2B15, 0x09A1, 0x2D16, 0x072F, 0x2E17, 0x055C, 0x3018,
        0x0406, 0x3119, 0x0303, 0x331A, 0x0240, 0x341B, 0x01B1, 0x361C, 0x0144, 0x381D, 0x00F5, 0x391E, 0x00B7, 0x3B1F, 0x008A, 0x3C20,
        0x0068, 0x3E21, 0x004E, 0x3F22, 0x003B, 0x2023, 0x002C, 0x2109, 0x5AE1, 0xA525, 0x484C, 0x4026, 0x3A0D, 0x4127, 0x2EF1, 0x4328,
        0x261F, 0x4429, 0x1F33, 0x452A, 0x19A8, 0x462B, 0x1518, 0x482C, 0x1177, 0x492D, 0x0E74, 0x4A2E, 0x0BFB, 0x4B2F, 0x09F8, 0x4D30,
        0x0861, 0x4E31, 0x0706, 0x4F32, 0x05CD, 0x3033, 0x04DE, 0x3234, 0x040F, 0x3235, 0x0363, 0x3336, 0x02D4, 0x3437, 0x025C, 0x3538,
        0x01F8, 0x3639, 0x01A4, 0x373A, 0x0160, 0x383B, 0x0125, 0x393C, 0x00F6, 0x3A3D, 0x00CB, 0x3B3E, 0x00AB, 0x3D3F, 0x008F, 0x3D20,
        0x5B12, 0xC141, 0x4D04, 0x5042, 0x412C, 0x5143, 0x37D8, 0x5244, 0x2FE8, 0x5345, 0x293C, 0x5446, 0x2379, 0x5647, 0x1EDF, 0x5748,
        0x1AA9, 0x5749, 0x174E, 0x484A, 0x1424, 0x484B, 0x119C, 0x4A4C, 0x0F6B, 0x4A4D, 0x0D51, 0x4B4E, 0x0BB6, 0x4D4F, 0x0A40, 0x4D30,
        0x5832, 0xD051, 0x4D1C, 0x5852, 0x438E, 0x5953, 0x3BDD, 0x5A54, 0x34EE, 0x5B55, 0x2EAE, 0x5C56, 0x299A, 0x5D57, 0x2516, 0x5647,
        0x5570, 0xD859, 0x4CA9, 0x5F5A, 0x44D9, 0x605B, 0x3E22, 0x615C, 0x3824, 0x635D, 0x32B4, 0x635E, 0x2E17, 0x5D56, 0x56A8, 0xDF60,
        0x4F46, 0x6561, 0x47E5, 0x6662, 0x41CF, 0x6763, 0x3C3D, 0x6864, 0x375E, 0x635D, 0x5231, 0x6966, 0x4C0F, 0x6A67, 0x4639, 0x6B68,
        0x415E, 0x6763, 0x5627, 0xE96A, 0x50E7, 0x6C6B, 0x4B85, 0x6D67, 0x5597, 0x6E6D, 0x504F, 0x6F6B, 0x5A10, 0xEE6F, 0x5522, 0x706D,
        0x59EB, 0xF06F,
    ];

    /// <summary>Decodes one scan into the coefficients, which are in zigzag order.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="scan">The scan.</param>
    /// <param name="conditioning">The conditioning values in force for the scan.</param>
    /// <param name="coefficients">Receives the coefficients.</param>
    /// <param name="checkpoint">The checkpoint of the decode, passed once for each row of MCUs.</param>
    /// <param name="damage">Receives the first damage.</param>
    /// <returns>The number of blocks that were decoded.</returns>
    internal static long DecodeScan(
        ReadOnlySpan<byte> data,
        JpegScan scan,
        JpegArithmeticConditioning conditioning,
        CoefficientBuffer coefficients,
        ref CancellationCheckpoint checkpoint,
        ref JpegScanDecoder.DamageNote damage)
    {
        ReadOnlySpan<byte> entropy = data.Slice(scan.EntropyOffset, scan.EntropyLength);
        Span<byte> statistics = stackalloc byte[TableSlots * (DcBins + AcBins)];
        Span<int> predictors = stackalloc int[4];
        Span<int> contexts = stackalloc int[4];
        var decoder = new ArithmeticDecoder(entropy, statistics, conditioning);
        long total = (long)scan.McusPerLine * scan.McusPerColumn;
        int interval = scan.RestartInterval;
        int expected = 0;
        int start = 0;
        long mcu = 0;
        long written = 0;
        while (mcu < total)
        {
            long end = interval > 0 ? Math.Min(mcu + interval, total) : total;
            statistics.Clear();
            predictors.Clear();
            contexts.Clear();
            decoder.Start(start);
            bool corrupt = false;
            for (; mcu < end && !corrupt; mcu++)
            {
                corrupt = !decoder.DecodeMcu(scan, coefficients, mcu, predictors, contexts, ref written);
                if ((mcu + 1) % scan.McusPerLine == 0)
                {
                    checkpoint.Check();
                }
            }

            if (corrupt)
            {
                damage.Note("The entropy-coded data of a scan is corrupt or ends early.", scan.EntropyOffset + (long)decoder._position);
                mcu = end;
            }

            if (mcu >= total || interval == 0)
            {
                break;
            }

            // The decoder can be a byte before the marker at the end of an interval, so the search always looks ahead.
            var reader = new JpegBitReader(entropy, decoder._position);
            RestartResult result = RestartHandler.Resynchronize(ref reader, expected, corrupt: true);
            if (result.LostIntervals > 0 || result.EndOfData)
            {
                damage.Note("The restart markers of a scan are missing or out of sequence.", scan.EntropyOffset + (long)reader.Position);
            }

            if (result.EndOfData)
            {
                break;
            }

            start = reader.Position;
            mcu = Math.Min(mcu + ((long)result.LostIntervals * interval), total);
            expected = (expected + result.LostIntervals + 1) % RestartMarkers;
        }

        return written;
    }

    // D.2.2, the initialization: two bytes in the upper half of the code register.
    private void Start(int position)
    {
        _position = position;
        _ended = false;
        _interval = 0x10000;
        _code = (uint)NextByte() << 24;
        _code |= (uint)NextByte() << 16;
        _shift = 0;
    }

    // D.2.6: a zero after 0xFF is stuffed, and at a marker the data goes on as zeros.
    private int NextByte()
    {
        if (_ended || _position >= _data.Length)
        {
            _ended = true;
            return 0;
        }

        int value = _data[_position];
        if (value != 0xFF)
        {
            _position++;
            return value;
        }

        int code = _position + 1;
        while (code < _data.Length && _data[code] == 0xFF)
        {
            code++;
        }

        if (code >= _data.Length || _data[code] != 0)
        {
            _ended = true;
            return 0;
        }

        _position = code + 1;
        return 0xFF;
    }

    // Figure D.10 onwards: decodes one decision with a bin, whose value is the state and, in the top bit, the more probable symbol.
    private int Decode(scoped ref byte bin)
    {
        int symbol = bin >> 7;
        int state = bin & 127;
        uint estimate = States[state * 2];
        int next = States[(state * 2) + 1];
        _interval -= estimate;
        bool upper = _code >> 16 >= _interval;
        if (!upper && _interval >= 0x8000)
        {
            return symbol;
        }

        // Conditional exchange: the symbol of the smaller part of the interval is the less probable one.
        bool isLess = upper != _interval < estimate;
        if (upper)
        {
            _code -= _interval << 16;
            _interval = estimate;
        }

        int result = symbol;
        if (isLess)
        {
            result = 1 - symbol;
            bin = (byte)(((next >> 8) & 127) | (((next >> 15) ^ symbol) << 7));
        }
        else
        {
            bin = (byte)((next & 127) | (symbol << 7));
        }

        do
        {
            if (_shift == 0)
            {
                _code |= (uint)NextByte() << 8;
                _shift = 8;
            }

            _interval <<= 1;
            _code <<= 1;
            _shift--;
        }
        while (_interval < 0x8000);
        return result;
    }

    // A decision with the fixed estimate of 0x5A1D, which signs and correction bits of DC values have.
    private int DecodeFixed()
    {
        byte bin = 0;
        return Decode(ref bin);
    }

    private bool DecodeMcu(JpegScan scan, CoefficientBuffer coefficients, long mcu, scoped Span<int> predictors, scoped Span<int> contexts, scoped ref long written)
    {
        int mcuRow = (int)(mcu / scan.McusPerLine);
        int mcuColumn = (int)(mcu % scan.McusPerLine);
        ReadOnlySpan<JpegScanComponent> components = scan.Components;
        for (int c = 0; c < components.Length; c++)
        {
            JpegScanComponent component = components[c];
            int horizontal = scan.IsInterleaved ? component.Component.HorizontalSampling : 1;
            int vertical = scan.IsInterleaved ? component.Component.VerticalSampling : 1;
            for (int by = 0; by < vertical; by++)
            {
                for (int bx = 0; bx < horizontal; bx++)
                {
                    Span<short> block = coefficients.GetBlock(component.Component.Index, (mcuColumn * horizontal) + bx, (mcuRow * vertical) + by);
                    if (!DecodeBlock(scan, component, block, ref predictors[c], ref contexts[c]))
                    {
                        return false;
                    }

                    written++;
                }
            }
        }

        return true;
    }

    private bool DecodeBlock(JpegScan scan, in JpegScanComponent component, scoped Span<short> block, scoped ref int predictor, scoped ref int context)
    {
        int low = scan.ApproximationLow;
        Span<byte> ac = _statistics.Slice((TableSlots * DcBins) + (component.AcSelector * AcBins), AcBins);
        if (scan.ApproximationHigh != 0)
        {
            if (scan.SpectralStart != 0)
            {
                return RefineAc(scan, block, ac);
            }

            block[0] |= (short)(DecodeFixed() << low);
            return true;
        }

        if (scan.SpectralStart == 0)
        {
            Span<byte> dc = _statistics.Slice(component.DcSelector * DcBins, DcBins);
            if (!DecodeDc(dc, component.DcSelector, ref predictor, ref context))
            {
                return false;
            }

            block[0] = Saturate(predictor * (1L << low));
        }

        return scan.SpectralEnd == 0 || DecodeAc(scan, block, ac, _conditioning.AcKx[component.AcSelector]);
    }

    // F.1.4.4.1: whether the difference is zero, its sign and its magnitude less one, conditioned by the difference before it.
    private bool DecodeDc(scoped Span<byte> bins, int slot, scoped ref int predictor, scoped ref int context)
    {
        if (Decode(ref bins[context]) == 0)
        {
            context = 0;
            return true;
        }

        int sign = Decode(ref bins[context + 1]);
        int bin = context + 2 + sign;
        int magnitude = Decode(ref bins[bin]);
        if (magnitude != 0)
        {
            bin = DcMagnitude;
            while (Decode(ref bins[bin]) != 0)
            {
                magnitude <<= 1;
                if (magnitude == MagnitudeLimit)
                {
                    return false;
                }

                bin++;
            }
        }

        // The class of this difference for the next one: zero, small or large, and its sign (F.1.4.4.1.2).
        context = magnitude < (1 << _conditioning.DcLower[slot]) >> 1 ? 0
            : magnitude > (1 << _conditioning.DcUpper[slot]) >> 1 ? 12 + (sign * 4)
            : 4 + (sign * 4);
        int value = DecodeBits(bins, bin, magnitude) + 1;
        predictor = Math.Clamp(predictor + (sign != 0 ? -value : value), -PredictorLimit, PredictorLimit);
        return true;
    }

    // The bits of a magnitude below its first one, all with the bin of the category.
    private int DecodeBits(scoped Span<byte> bins, int bin, int magnitude)
    {
        int value = magnitude;
        for (int bit = magnitude >> 1; bit != 0; bit >>= 1)
        {
            if (Decode(ref bins[bin + MagnitudeBits]) != 0)
            {
                value |= bit;
            }
        }

        return value;
    }

    // F.1.4.4.2 and G.1.3.2: three bins for each coefficient say whether the block ends, whether the coefficient is zero, and its magnitude.
    private bool DecodeAc(JpegScan scan, scoped Span<short> block, scoped Span<byte> bins, int threshold)
    {
        int last = scan.SpectralEnd;
        int k = Math.Max(scan.SpectralStart, 1);
        while (k <= last)
        {
            int bin = 3 * (k - 1);
            if (Decode(ref bins[bin]) != 0)
            {
                return true;
            }

            while (Decode(ref bins[bin + 1]) == 0)
            {
                bin += 3;
                if (++k > last)
                {
                    return false;
                }
            }

            int sign = DecodeFixed();
            bin += 2;
            int magnitude = Decode(ref bins[bin]);
            if (magnitude != 0 && Decode(ref bins[bin]) != 0)
            {
                magnitude = 2;
                bin = k <= threshold ? AcLowMagnitude : AcHighMagnitude;
                while (Decode(ref bins[bin]) != 0)
                {
                    magnitude <<= 1;
                    if (magnitude == MagnitudeLimit)
                    {
                        return false;
                    }

                    bin++;
                }
            }

            long value = DecodeBits(bins, magnitude < 2 ? 0 : bin, magnitude) + 1L;
            block[k] = Saturate((sign != 0 ? -value : value) * (1L << scan.ApproximationLow));
            k++;
        }

        return true;
    }

    // G.1.3.3: a correction bit for each coefficient with a history, and new coefficients of one unit. The end of the block is only coded
    // after the last coefficient that has a history.
    private bool RefineAc(JpegScan scan, scoped Span<short> block, scoped Span<byte> bins)
    {
        int plus = 1 << scan.ApproximationLow;
        int last = scan.SpectralEnd;
        int history = last;
        while (history > 0 && block[history] == 0)
        {
            history--;
        }

        int k = scan.SpectralStart;
        while (k <= last)
        {
            int bin = 3 * (k - 1);
            if (k > history && Decode(ref bins[bin]) != 0)
            {
                return true;
            }

            while (true)
            {
                ref short coefficient = ref block[k];
                if (coefficient != 0)
                {
                    if (Decode(ref bins[bin + 2]) != 0)
                    {
                        coefficient = Saturate(coefficient < 0 ? coefficient - plus : coefficient + plus);
                    }

                    break;
                }

                if (Decode(ref bins[bin + 1]) != 0)
                {
                    coefficient = (short)(DecodeFixed() != 0 ? -plus : plus);
                    break;
                }

                bin += 3;
                if (++k > last)
                {
                    return false;
                }
            }

            k++;
        }

        return true;
    }

    private static short Saturate(long value)
    {
        return (short)Math.Clamp(value, -CoefficientLimit, CoefficientLimit);
    }
}
