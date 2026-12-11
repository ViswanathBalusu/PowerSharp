// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>One scan of a progressive scan script (ITU-T T.81 G.1.1.1).</summary>
/// <param name="Components">The indices of the components the scan codes; more than one only for DC scans.</param>
/// <param name="Start">The start of the spectral selection <c>Ss</c>.</param>
/// <param name="End">The end of the spectral selection <c>Se</c>.</param>
/// <param name="High">The successive approximation bit position high <c>Ah</c>.</param>
/// <param name="Low">The successive approximation bit position low <c>Al</c>.</param>
internal sealed record TestProgressiveScan(int[] Components, int Start, int End, int High, int Low);

/// <summary>What <see cref="TestProgressiveEncoder"/> wrote, for damaging the stream and building the expected decodes.</summary>
internal sealed class TestProgressiveImage
{
    /// <summary>Gets the JPEG stream.</summary>
    internal required byte[] Bytes { get; init; }

    /// <summary>Gets the byte offset of the SOS marker of every scan.</summary>
    internal required List<int> ScanOffsets { get; init; }

    /// <summary>Gets, per scan, the byte offset of the 0xFF of every restart marker.</summary>
    internal required List<List<int>> RestartOffsets { get; init; }

    /// <summary>Gets, per scan, per MCU, the components (index) and block positions it codes.</summary>
    internal required List<List<List<(int Component, int Column, int Row)>>> McuBlocks { get; init; }

    /// <summary>Gets the longest end-of-band run that an AC first scan coded.</summary>
    internal required int LongestFirstEobRun { get; init; }

    /// <summary>Gets the longest end-of-band run that an AC refinement scan coded.</summary>
    internal required int LongestRefinementEobRun { get; init; }
}

/// <summary>
/// A small progressive JPEG encoder for the decoder tests (ITU-T T.81 annex G.1.2, as an encoder): it codes the quantized coefficients
/// that <see cref="TestBaselineEncoder"/> recorded for an image with any scan script, so that the progressive stream and the baseline
/// stream are twins with the same coefficients. DC first scans code the coefficient shifted right arithmetically by <c>Al</c>; DC
/// refinement scans its bit <c>Al</c>; AC first scans the magnitude shifted right by <c>Al</c> with its sign, with ZRL and end-of-band
/// runs; AC refinement scans code new coefficients of magnitude 1 with their sign, correction bits for the coefficients that already have
/// a non-zero history (sent after the next symbol, or after the EOBn symbol for the bands that end in a run) and ZRL only before the last
/// new coefficient. It shares no code with the decoder.
/// </summary>
internal sealed class TestProgressiveEncoder
{
    private const int LongestEobRun = 0x7FFF;

    /// <summary>Gets or sets the baseline encoder whose frame, components and tables the stream uses.</summary>
    internal required TestBaselineEncoder Source { get; init; }

    /// <summary>Gets or sets what <see cref="Source"/> encoded: the coefficients.</summary>
    internal required TestEncodedImage Image { get; init; }

    /// <summary>Gets or sets the scans.</summary>
    internal required TestProgressiveScan[] Script { get; init; }

    /// <summary>Gets or sets the restart interval in MCUs, 0 for none.</summary>
    internal int RestartInterval { get; init; }

    /// <summary>
    /// The scan script of spec 14 section 6.4.8 for <paramref name="components"/> components (component 0 is Y, 1 Cb, 2 Cr); a fourth
    /// component is coded like Cb, after it. Grayscale uses the Y scans only.
    /// </summary>
    internal static TestProgressiveScan[] StandardScript(int components)
    {
        int[] all = [.. Enumerable.Range(0, components)];
        int[] chroma = components >= 3 ? [2, 1, .. Enumerable.Range(3, components - 3)] : [];
        var scans = new List<TestProgressiveScan> { new(all, 0, 0, 0, 1), new([0], 1, 5, 0, 2) };
        scans.AddRange(chroma.Select(static c => new TestProgressiveScan([c], 1, 63, 0, 1)));
        scans.Add(new([0], 6, 63, 0, 2));
        scans.Add(new([0], 1, 63, 2, 1));
        scans.Add(new(all, 0, 0, 1, 0));
        scans.AddRange(chroma.Select(static c => new TestProgressiveScan([c], 1, 63, 1, 0)));
        scans.Add(new([0], 1, 63, 1, 0));
        return [.. scans];
    }

    /// <summary>A script with spectral selection only: the DC of all components, then each component's AC in two bands.</summary>
    internal static TestProgressiveScan[] SpectralOnlyScript(int components)
    {
        var scans = new List<TestProgressiveScan> { new([.. Enumerable.Range(0, components)], 0, 0, 0, 0) };
        for (int c = 0; c < components; c++)
        {
            scans.Add(new([c], 1, 9, 0, 0));
            scans.Add(new([c], 10, 63, 0, 0));
        }

        return [.. scans];
    }

    /// <summary>
    /// A script with deep successive approximation: separate DC scans per component with <c>Al = 3</c> and three DC refinements, AC bands
    /// 1, 2–9 and 10–63 each coded at <c>Al = 3</c> and refined three times, the bands interleaved in time.
    /// </summary>
    internal static TestProgressiveScan[] DeepApproximationScript(int components)
    {
        var scans = new List<TestProgressiveScan>();
        for (int c = 0; c < components; c++)
        {
            scans.Add(new([c], 0, 0, 0, 3));
        }

        (int Start, int End)[] bands = [(1, 1), (2, 9), (10, 63)];
        for (int c = 0; c < components; c++)
        {
            foreach ((int start, int end) in bands)
            {
                scans.Add(new([c], start, end, 0, 3));
            }
        }

        for (int high = 3; high >= 1; high--)
        {
            scans.Add(new([.. Enumerable.Range(0, components)], 0, 0, high, high - 1));
            for (int c = components - 1; c >= 0; c--)
            {
                foreach ((int start, int end) in bands.Reverse())
                {
                    scans.Add(new([c], start, end, high, high - 1));
                }
            }
        }

        return [.. scans];
    }

    /// <summary>
    /// The coefficients that a decoder holds after the first <paramref name="scans"/> scans, as a <see cref="TestEncodedImage"/> for
    /// <see cref="TestBaselineEncoder.ReferencePlanes"/>: every block of the padded grid, each coefficient built up scan by scan as
    /// annex G describes (<see cref="Apply"/>), zero when no scan coded it.
    /// </summary>
    /// <param name="scans">The number of scans the decoder read.</param>
    /// <param name="skip">Tells for (scan, component, column, row) that the decoder did not get the data of the block in that scan.</param>
    internal TestEncodedImage Expected(int scans, Func<int, int, int, int, bool>? skip = null)
    {
        var blocks = new Dictionary<(int, int), int[]>[Image.Blocks.Length];
        for (int c = 0; c < blocks.Length; c++)
        {
            blocks[c] = [];
            (int columns, int rows) = Image.PlaneBlocks[c];
            (int coveredColumns, int coveredRows) = UnpaddedBlocks(c);
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int[] source = Coefficients(c, column, row);
                    int[] value = new int[64];
                    for (int s = 0; s < scans; s++)
                    {
                        TestProgressiveScan scan = Script[s];
                        bool covers = scan.Components.Length > 1 || (column < coveredColumns && row < coveredRows);
                        if (!scan.Components.Contains(c) || !covers || (skip is not null && skip(s, c, column, row)))
                        {
                            continue;
                        }

                        for (int k = scan.Start; k <= scan.End; k++)
                        {
                            value[k] = Apply(scan, k, source[k], value[k]);
                        }
                    }

                    blocks[c][(column, row)] = value;
                }
            }
        }

        return new TestEncodedImage
        {
            Bytes = [],
            Blocks = blocks,
            PlaneBlocks = Image.PlaneBlocks,
            Quantization = Image.Quantization,
            RestartOffsets = [],
            McuBytes = [],
            McuBlocks = [],
        };
    }

    // What a decoder holds for coefficient k after a scan, from what it held before: a first scan sets the value shifted by Al; a DC
    // refinement adds bit Al of the two's complement value; an AC refinement adds bit Al of the magnitude to a coefficient with a
    // non-zero history, or makes a zero coefficient ±2^Al when the magnitude shifted by Al is 1.
    private static int Apply(TestProgressiveScan scan, int k, int source, int held)
    {
        int bit = 1 << scan.Low;
        if (scan.High == 0)
        {
            return k == 0 ? (source >> scan.Low) << scan.Low : Math.Sign(source) * ((Math.Abs(source) >> scan.Low) << scan.Low);
        }

        if (k == 0)
        {
            return held | (source & bit);
        }

        int magnitude = Math.Abs(source) >> scan.Low;
        if (held != 0)
        {
            return (magnitude & 1) != 0 && (Math.Abs(held) & bit) == 0 ? held + (Math.Sign(held) * bit) : held;
        }

        return magnitude == 1 ? Math.Sign(source) * bit : 0;
    }
    /// <summary>Encodes the image.</summary>
    internal TestProgressiveImage Encode()
    {
        List<List<List<(int Component, int Column, int Row)>>> mcuBlocks = [.. Script.Select(Mcus)];
        long[,,] statistics = new long[2, 4, 257];
        var state = new EncodeState();
        EncodeScans(mcuBlocks, null, statistics, null, state);

        var tables = new (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes)?[2, 4];
        for (int tableClass = 0; tableClass < 2; tableClass++)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                if (Enumerable.Range(0, 256).Any(s => statistics[tableClass, slot, s] > 0))
                {
                    tables[tableClass, slot] = TestBaselineEncoder.BuildTable([.. Enumerable.Range(0, 256).Select(s => statistics[tableClass, slot, s])]);
                }
            }
        }

        var output = new List<byte> { 0xFF, 0xD8 };
        ushort[][] quantization = [.. Enumerable.Range(0, 4).Select(slot => Source.QuantizationTables[slot] ?? TestBaselineEncoder.DefaultTable())];
        foreach (int slot in Source.Components.Select(static c => c.QuantizationSlot).Distinct().Order())
        {
            List<byte> body = [(byte)(((Source.SixteenBitTables[slot] ? 1 : 0) << 4) | slot)];
            foreach (ushort value in quantization[slot])
            {
                if (Source.SixteenBitTables[slot])
                {
                    body.Add((byte)(value >> 8));
                }

                body.Add((byte)value);
            }

            Segment(output, 0xDB, [.. body]);
        }

        List<byte> frame = [8, (byte)(Source.Height >> 8), (byte)Source.Height, (byte)(Source.Width >> 8), (byte)Source.Width, (byte)Source.Components.Length];
        foreach (TestComponent component in Source.Components)
        {
            frame.AddRange([component.Id, (byte)((component.Horizontal << 4) | component.Vertical), (byte)component.QuantizationSlot]);
        }

        Segment(output, 0xC2, [.. frame]);
        for (int tableClass = 0; tableClass < 2; tableClass++)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                if (tables[tableClass, slot] is { } table)
                {
                    Segment(output, 0xC4, [(byte)((tableClass << 4) | slot), .. table.Counts, .. table.Symbols]);
                }
            }
        }

        if (RestartInterval > 0)
        {
            Segment(output, 0xDD, (byte)(RestartInterval >> 8), (byte)RestartInterval);
        }

        var written = new EncodeState();
        EncodeScans(mcuBlocks, tables, null, output, written);
        output.AddRange([0xFF, 0xD9]);
        return new TestProgressiveImage
        {
            Bytes = [.. output],
            ScanOffsets = written.ScanOffsets,
            RestartOffsets = written.RestartOffsets,
            McuBlocks = mcuBlocks,
            LongestFirstEobRun = written.LongestFirstEobRun,
            LongestRefinementEobRun = written.LongestRefinementEobRun,
        };
    }

    private static void Segment(List<byte> output, byte marker, params byte[] body)
    {
        output.AddRange([0xFF, marker, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2)]);
        output.AddRange(body);
    }

    private (int Columns, int Rows) UnpaddedBlocks(int component)
    {
        int maxH = Source.Components.Max(static c => c.Horizontal);
        int maxV = Source.Components.Max(static c => c.Vertical);
        int width = ((Source.Width * Source.Components[component].Horizontal) + maxH - 1) / maxH;
        int height = ((Source.Height * Source.Components[component].Vertical) + maxV - 1) / maxV;
        return ((width + 7) / 8, (height + 7) / 8);
    }

    private int[] Coefficients(int component, int column, int row)
    {
        return Image.Blocks[component].TryGetValue((column, row), out int[]? block) ? block : new int[64];
    }

    private List<List<(int Component, int Column, int Row)>> Mcus(TestProgressiveScan scan)
    {
        var mcus = new List<List<(int, int, int)>>();
        if (scan.Components.Length == 1)
        {
            int c = scan.Components[0];
            (int columns, int rows) = UnpaddedBlocks(c);
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    mcus.Add([(c, column, row)]);
                }
            }

            return mcus;
        }

        int maxH = Source.Components.Max(static c => c.Horizontal);
        int maxV = Source.Components.Max(static c => c.Vertical);
        int mcusPerLine = (Source.Width + (8 * maxH) - 1) / (8 * maxH);
        int mcusPerColumn = (Source.Height + (8 * maxV) - 1) / (8 * maxV);
        for (int mcuRow = 0; mcuRow < mcusPerColumn; mcuRow++)
        {
            for (int mcuColumn = 0; mcuColumn < mcusPerLine; mcuColumn++)
            {
                var list = new List<(int, int, int)>();
                foreach (int c in scan.Components)
                {
                    TestComponent component = Source.Components[c];
                    for (int by = 0; by < component.Vertical; by++)
                    {
                        for (int bx = 0; bx < component.Horizontal; bx++)
                        {
                            list.Add((c, (mcuColumn * component.Horizontal) + bx, (mcuRow * component.Vertical) + by));
                        }
                    }
                }

                mcus.Add(list);
            }
        }

        return mcus;
    }

    private void EncodeScans(
        List<List<List<(int Component, int Column, int Row)>>> mcuBlocks,
        (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes)?[,]? tables,
        long[,,]? statistics,
        List<byte>? output,
        EncodeState state)
    {
        for (int s = 0; s < Script.Length; s++)
        {
            TestProgressiveScan scan = Script[s];
            bool dc = scan.Start == 0;
            if (output is not null)
            {
                state.ScanOffsets.Add(output.Count);
                List<byte> header = [(byte)scan.Components.Length];
                foreach (int c in scan.Components)
                {
                    TestComponent component = Source.Components[c];
                    header.AddRange([component.Id, (byte)(dc ? component.DcSlot << 4 : component.AcSlot)]);
                }

                header.AddRange([(byte)scan.Start, (byte)scan.End, (byte)((scan.High << 4) | scan.Low)]);
                Segment(output, 0xDA, [.. header]);
            }

            var restarts = new List<int>();
            state.RestartOffsets.Add(restarts);
            var writer = new TestBaselineEncoder.BitWriter(output);
            var scanState = new ScanState(this, scan, writer, tables, statistics, state);
            List<List<(int Component, int Column, int Row)>> mcus = mcuBlocks[s];
            for (int m = 0; m < mcus.Count; m++)
            {
                if (RestartInterval > 0 && m > 0 && m % RestartInterval == 0)
                {
                    scanState.EmitEobRun();
                    writer.Flush();
                    restarts.Add(output?.Count ?? 0);
                    output?.AddRange([0xFF, (byte)(0xD0 + (restarts.Count - 1) % 8)]);
                    scanState.Reset();
                }

                foreach ((int c, int column, int row) in mcus[m])
                {
                    scanState.EncodeBlock(c, Coefficients(c, column, row));
                }
            }

            scanState.EmitEobRun();
            writer.Flush();
        }
    }

    private sealed class EncodeState
    {
        internal List<int> ScanOffsets { get; } = [];

        internal List<List<int>> RestartOffsets { get; } = [];

        internal int LongestFirstEobRun { get; set; }

        internal int LongestRefinementEobRun { get; set; }
    }

    // The state of one scan: DC predictors, the EOB run and the correction bits that wait for the EOBn symbol.
    private sealed class ScanState(
        TestProgressiveEncoder encoder,
        TestProgressiveScan scan,
        TestBaselineEncoder.BitWriter writer,
        (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes)?[,]? tables,
        long[,,]? statistics,
        EncodeState state)
    {
        private readonly int[] _predictors = new int[encoder.Source.Components.Length];
        private readonly List<int> _pendingBits = [];
        private int _eobRun;

        internal void Reset()
        {
            Array.Clear(_predictors);
            _eobRun = 0;
            _pendingBits.Clear();
        }

        internal void EncodeBlock(int component, int[] coefficients)
        {
            TestComponent definition = encoder.Source.Components[component];
            if (scan.Start == 0)
            {
                if (scan.High == 0)
                {
                    int value = coefficients[0] >> scan.Low;
                    int difference = value - _predictors[component];
                    _predictors[component] = value;
                    int category = TestBaselineEncoder.Category(difference);
                    Symbol(0, definition.DcSlot, category);
                    writer.Write(TestBaselineEncoder.Bits(difference, category), category);
                }
                else
                {
                    writer.Write((coefficients[0] >> scan.Low) & 1, 1);
                }

                return;
            }

            if (scan.High == 0)
            {
                EncodeAcFirst(definition.AcSlot, coefficients);
            }
            else
            {
                EncodeAcRefinement(definition.AcSlot, coefficients);
            }
        }

        internal void EmitEobRun()
        {
            if (_eobRun == 0)
            {
                return;
            }

            int bits = 0;
            while ((_eobRun >> (bits + 1)) != 0)
            {
                bits++;
            }

            Symbol(1, encoder.Source.Components[scan.Components[0]].AcSlot, bits << 4);
            writer.Write(_eobRun - (1 << bits), bits);
            if (scan.High == 0)
            {
                state.LongestFirstEobRun = Math.Max(state.LongestFirstEobRun, _eobRun);
            }
            else
            {
                state.LongestRefinementEobRun = Math.Max(state.LongestRefinementEobRun, _eobRun);
            }

            _eobRun = 0;
            foreach (int bit in _pendingBits)
            {
                writer.Write(bit, 1);
            }

            _pendingBits.Clear();
        }

        private void Symbol(int tableClass, int slot, int symbol)
        {
            if (statistics is not null)
            {
                statistics[tableClass, slot, symbol]++;
                return;
            }

            (int code, int length) = tables![tableClass, slot]!.Value.Codes[symbol];
            writer.Write(code, length);
        }

        private void EncodeAcFirst(int slot, int[] coefficients)
        {
            int run = 0;
            for (int k = scan.Start; k <= scan.End; k++)
            {
                int magnitude = Math.Abs(coefficients[k]) >> scan.Low;
                if (magnitude == 0)
                {
                    run++;
                    continue;
                }

                EmitEobRun();
                while (run > 15)
                {
                    Symbol(1, slot, 0xF0);
                    run -= 16;
                }

                int value = coefficients[k] < 0 ? -magnitude : magnitude;
                int size = TestBaselineEncoder.Category(value);
                Symbol(1, slot, (run << 4) | size);
                writer.Write(TestBaselineEncoder.Bits(value, size), size);
                run = 0;
            }

            if (run > 0 && ++_eobRun == LongestEobRun)
            {
                EmitEobRun();
            }
        }

        private void EncodeAcRefinement(int slot, int[] coefficients)
        {
            int[] magnitudes = new int[64];
            int lastNew = -1;
            for (int k = scan.Start; k <= scan.End; k++)
            {
                magnitudes[k] = Math.Abs(coefficients[k]) >> scan.Low;
                if (magnitudes[k] == 1)
                {
                    lastNew = k;
                }
            }

            int run = 0;
            var corrections = new List<int>();
            for (int k = scan.Start; k <= scan.End; k++)
            {
                int magnitude = magnitudes[k];
                if (magnitude == 0)
                {
                    run++;
                    continue;
                }

                while (run > 15 && k <= lastNew)
                {
                    EmitEobRun();
                    Symbol(1, slot, 0xF0);
                    run -= 16;
                    WriteBits(corrections);
                }

                if (magnitude > 1)
                {
                    // A coefficient with a non-zero history: its correction bit goes after the next symbol.
                    corrections.Add(magnitude & 1);
                    continue;
                }

                EmitEobRun();
                Symbol(1, slot, (run << 4) | 1);
                writer.Write(coefficients[k] < 0 ? 0 : 1, 1);
                WriteBits(corrections);
                run = 0;
            }

            if (run > 0 || corrections.Count > 0)
            {
                _eobRun++;
                _pendingBits.AddRange(corrections);
                if (_eobRun == LongestEobRun)
                {
                    EmitEobRun();
                }
            }
        }

        private void WriteBits(List<int> bits)
        {
            foreach (int bit in bits)
            {
                writer.Write(bit, 1);
            }

            bits.Clear();
        }
    }
}
