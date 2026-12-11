// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>A component of a <see cref="TestBaselineEncoder"/> image: its sampling, its tables and its samples at its own resolution.</summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Horizontal">The horizontal sampling factor, 1 to 4.</param>
/// <param name="Vertical">The vertical sampling factor, 1 to 4.</param>
/// <param name="QuantizationSlot">The quantization table, 0 to 3.</param>
/// <param name="DcSlot">The DC Huffman table, 0 to 3.</param>
/// <param name="AcSlot">The AC Huffman table, 0 to 3.</param>
/// <param name="Sample">The sample at (x, y) of the component, 0 to 255; coordinates outside the component are clamped to its edge before the call.</param>
internal sealed record TestComponent(byte Id, int Horizontal, int Vertical, int QuantizationSlot, int DcSlot, int AcSlot, Func<int, int, int> Sample);

/// <summary>What <see cref="TestBaselineEncoder"/> wrote, for building reference decodes and damaging the stream.</summary>
internal sealed class TestEncodedImage
{
    /// <summary>Gets the JPEG stream.</summary>
    internal required byte[] Bytes { get; init; }

    /// <summary>Gets, per component, the quantized coefficients of every coded block in zigzag order, keyed by (block column, block row).</summary>
    internal required Dictionary<(int Column, int Row), int[]>[] Blocks { get; init; }

    /// <summary>Gets, per component, the plane size in blocks that the decoder allocates (an interleaved scan's padded blocks).</summary>
    internal required (int Columns, int Rows)[] PlaneBlocks { get; init; }

    /// <summary>Gets the quantization tables in zigzag order, by slot.</summary>
    internal required ushort[]?[] Quantization { get; init; }

    /// <summary>Gets the byte offset of the 0xFF of every restart marker, in stream order.</summary>
    internal required List<int> RestartOffsets { get; init; }

    /// <summary>Gets, per scan, per MCU, the offset of the byte holding its first bit and the offset of the byte holding its last bit.</summary>
    internal required List<List<(int First, int Last)>> McuBytes { get; init; }

    /// <summary>Gets, per scan, per MCU, the components (index) and block positions it codes.</summary>
    internal required List<List<List<(int Component, int Column, int Row)>>> McuBlocks { get; init; }
}

/// <summary>
/// A small baseline JPEG encoder for the decoder tests (ITU-T T.81 annex F.1, annex K.2): a double-precision forward DCT, rounding
/// quantization, Huffman tables built from the statistics of the image (with the reserved all-ones code of K.2), byte stuffing, restart
/// markers and any grouping of the components into scans. It shares no code with the decoder and records what it coded, so that the tests
/// compute the expected samples independently with a floating-point IDCT.
/// </summary>
internal sealed class TestBaselineEncoder
{
    private static readonly int[] s_zigzag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];

    /// <summary>Gets or sets the width in pixels.</summary>
    internal int Width { get; init; }

    /// <summary>Gets or sets the height in pixels.</summary>
    internal int Height { get; init; }

    /// <summary>Gets or sets the SOF marker code: 0xC0 or 0xC1.</summary>
    internal byte Marker { get; init; } = 0xC0;

    /// <summary>Gets or sets the components.</summary>
    internal required TestComponent[] Components { get; init; }

    /// <summary>Gets or sets the scans as lists of component indices; <see langword="null"/> for one interleaved scan of all components.</summary>
    internal int[][]? Scans { get; init; }

    /// <summary>Gets or sets the restart interval in MCUs, 0 for none.</summary>
    internal int RestartInterval { get; init; }

    /// <summary>Gets or sets the quantization tables in zigzag order by slot; slots without one get <see cref="DefaultTable"/>.</summary>
    internal ushort[]?[] QuantizationTables { get; init; } = new ushort[]?[4];

    /// <summary>Gets or sets the slots whose DQT entry is written with 16-bit precision.</summary>
    internal bool[] SixteenBitTables { get; init; } = new bool[4];

    /// <summary>A quantization table in zigzag order growing from 2 to 65 with the frequency.</summary>
    internal static ushort[] DefaultTable(int scale = 1)
    {
        return [.. Enumerable.Range(0, 64).Select(k => (ushort)Math.Clamp((2 + k) * scale, 1, 255))];
    }

    /// <summary>The double-precision IDCT of T.81 A.3.3 of coefficients in natural order, level-shifted, rounded and clamped.</summary>
    internal static byte[] ReferenceSamples(double[] natural)
    {
        byte[] samples = new byte[64];
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                double sum = 0;
                for (int v = 0; v < 8; v++)
                {
                    for (int u = 0; u < 8; u++)
                    {
                        double cu = u == 0 ? Math.Sqrt(0.5) : 1.0;
                        double cv = v == 0 ? Math.Sqrt(0.5) : 1.0;
                        sum += cu * cv * natural[(v * 8) + u] * Math.Cos((2 * x + 1) * u * Math.PI / 16) * Math.Cos((2 * y + 1) * v * Math.PI / 16);
                    }
                }

                samples[(y * 8) + x] = (byte)Math.Clamp(Math.Round((sum / 4) + 128, MidpointRounding.AwayFromZero), 0, 255);
            }
        }

        return samples;
    }

    /// <summary>The expected planes of a decode: the reference IDCT of every coded block, 128 elsewhere.</summary>
    internal static byte[][] ReferencePlanes(TestEncodedImage image, Func<int, int, int, bool>? keep = null)
    {
        byte[][] planes = new byte[image.Blocks.Length][];
        for (int c = 0; c < planes.Length; c++)
        {
            (int columns, int rows) = image.PlaneBlocks[c];
            int width = columns * 8;
            planes[c] = new byte[width * rows * 8];
            Array.Fill(planes[c], (byte)128);
            ushort[] table = image.Quantization[c]!;
            foreach (((int column, int row), int[] zigzag) in image.Blocks[c])
            {
                if (keep is not null && !keep(c, column, row))
                {
                    continue;
                }

                double[] natural = new double[64];
                for (int k = 0; k < 64; k++)
                {
                    natural[s_zigzag[k]] = zigzag[k] * (double)table[k];
                }

                byte[] samples = ReferenceSamples(natural);
                for (int y = 0; y < 8; y++)
                {
                    Array.Copy(samples, y * 8, planes[c], ((row * 8) + y) * width + (column * 8), 8);
                }
            }
        }

        return planes;
    }

    /// <summary>Encodes the image.</summary>
    internal TestEncodedImage Encode()
    {
        int maxH = Components.Max(static c => c.Horizontal);
        int maxV = Components.Max(static c => c.Vertical);
        int mcusPerLine = (Width + (8 * maxH) - 1) / (8 * maxH);
        int mcusPerColumn = (Height + (8 * maxV) - 1) / (8 * maxV);
        int[][] scans = Scans ?? [Enumerable.Range(0, Components.Length).ToArray()];
        ushort[][] quantization = [.. Enumerable.Range(0, 4).Select(slot => QuantizationTables[slot] ?? DefaultTable())];

        // The quantized blocks of each component, over the padded block grid of an interleaved scan.
        var blocks = new Dictionary<(int, int), int[]>[Components.Length];
        var planeBlocks = new (int, int)[Components.Length];
        var componentSize = new (int Width, int Height)[Components.Length];
        for (int c = 0; c < Components.Length; c++)
        {
            TestComponent component = Components[c];
            int componentWidth = (Width * component.Horizontal + maxH - 1) / maxH;
            int componentHeight = (Height * component.Vertical + maxV - 1) / maxV;
            componentSize[c] = (componentWidth, componentHeight);
            planeBlocks[c] = (mcusPerLine * component.Horizontal, mcusPerColumn * component.Vertical);
            blocks[c] = [];
        }

        // Which blocks each scan codes, MCU by MCU.
        var mcuBlocks = new List<List<List<(int Component, int Column, int Row)>>>();
        foreach (int[] scan in scans)
        {
            var mcus = new List<List<(int, int, int)>>();
            if (scan.Length == 1)
            {
                int c = scan[0];
                int columns = (componentSize[c].Width + 7) / 8;
                int rows = (componentSize[c].Height + 7) / 8;
                for (int row = 0; row < rows; row++)
                {
                    for (int column = 0; column < columns; column++)
                    {
                        mcus.Add([(c, column, row)]);
                    }
                }
            }
            else
            {
                for (int mcuRow = 0; mcuRow < mcusPerColumn; mcuRow++)
                {
                    for (int mcuColumn = 0; mcuColumn < mcusPerLine; mcuColumn++)
                    {
                        var list = new List<(int, int, int)>();
                        foreach (int c in scan)
                        {
                            for (int by = 0; by < Components[c].Vertical; by++)
                            {
                                for (int bx = 0; bx < Components[c].Horizontal; bx++)
                                {
                                    list.Add((c, (mcuColumn * Components[c].Horizontal) + bx, (mcuRow * Components[c].Vertical) + by));
                                }
                            }
                        }

                        mcus.Add(list);
                    }
                }
            }

            foreach (List<(int Component, int Column, int Row)> mcu in mcus)
            {
                foreach ((int c, int column, int row) in mcu)
                {
                    blocks[c][(column, row)] = Quantize(ForwardDct(Components[c], componentSize[c], column, row), quantization[Components[c].QuantizationSlot]);
                }
            }

            mcuBlocks.Add(mcus);
        }

        // First pass: statistics for the Huffman tables; second pass: the stream.
        long[,,] statistics = new long[2, 4, 257];
        EncodeScans(scans, mcuBlocks, blocks, null, statistics, null, null, null);
        var tables = new (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes)?[2, 4];
        for (int tableClass = 0; tableClass < 2; tableClass++)
        {
            for (int slot = 0; slot < 4; slot++)
            {
                if (Enumerable.Range(0, 256).Any(s => statistics[tableClass, slot, s] > 0))
                {
                    tables[tableClass, slot] = BuildTable(Enumerable.Range(0, 256).Select(s => statistics[tableClass, slot, s]).ToArray());
                }
            }
        }

        var output = new List<byte> { 0xFF, 0xD8 };
        HashSet<int> usedQuantization = [.. Components.Select(static c => c.QuantizationSlot)];
        foreach (int slot in usedQuantization.Order())
        {
            List<byte> body = [(byte)(((SixteenBitTables[slot] ? 1 : 0) << 4) | slot)];
            foreach (ushort value in quantization[slot])
            {
                if (SixteenBitTables[slot])
                {
                    body.Add((byte)(value >> 8));
                }

                body.Add((byte)value);
            }

            Segment(output, 0xDB, [.. body]);
        }

        List<byte> frame = [8, (byte)(Height >> 8), (byte)Height, (byte)(Width >> 8), (byte)Width, (byte)Components.Length];
        foreach (TestComponent component in Components)
        {
            frame.AddRange([component.Id, (byte)((component.Horizontal << 4) | component.Vertical), (byte)component.QuantizationSlot]);
        }

        Segment(output, Marker, [.. frame]);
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

        var restartOffsets = new List<int>();
        var mcuBytes = new List<List<(int, int)>>();
        EncodeScans(scans, mcuBlocks, blocks, tables, null, output, restartOffsets, mcuBytes);
        output.AddRange([0xFF, 0xD9]);
        return new TestEncodedImage
        {
            Bytes = [.. output],
            Blocks = blocks,
            PlaneBlocks = planeBlocks,
            Quantization = [.. Components.Select(c => quantization[c.QuantizationSlot])],
            RestartOffsets = restartOffsets,
            McuBytes = mcuBytes,
            McuBlocks = mcuBlocks,
        };
    }

    private static void Segment(List<byte> output, byte marker, params byte[] body)
    {
        output.AddRange([0xFF, marker, (byte)((body.Length + 2) >> 8), (byte)(body.Length + 2)]);
        output.AddRange(body);
    }

    private void EncodeScans(
        int[][] scans,
        List<List<List<(int Component, int Column, int Row)>>> mcuBlocks,
        Dictionary<(int, int), int[]>[] blocks,
        (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes)?[,]? tables,
        long[,,]? statistics,
        List<byte>? output,
        List<int>? restartOffsets,
        List<List<(int, int)>>? mcuBytes)
    {
        for (int s = 0; s < scans.Length; s++)
        {
            int[] scan = scans[s];
            if (output is not null)
            {
                List<byte> header = [(byte)scan.Length];
                foreach (int c in scan)
                {
                    header.AddRange([Components[c].Id, (byte)((Components[c].DcSlot << 4) | Components[c].AcSlot)]);
                }

                header.AddRange([0, 63, 0]);
                Segment(output, 0xDA, [.. header]);
            }

            var writer = new BitWriter(output);
            int[] predictors = new int[Components.Length];
            var ranges = new List<(int, int)>();
            int restarts = 0;
            List<List<(int Component, int Column, int Row)>> mcus = mcuBlocks[s];
            for (int m = 0; m < mcus.Count; m++)
            {
                if (RestartInterval > 0 && m > 0 && m % RestartInterval == 0)
                {
                    writer.Flush();
                    restartOffsets?.Add(output!.Count);
                    output?.AddRange([0xFF, (byte)(0xD0 + (restarts % 8))]);
                    restarts++;
                    Array.Clear(predictors);
                }

                int first = writer.CurrentByteOffset;
                foreach ((int c, int column, int row) in mcus[m])
                {
                    EncodeBlock(writer, blocks[c][(column, row)], ref predictors[c], Components[c], tables, statistics);
                }

                ranges.Add((first, writer.LastBitByteOffset));
            }

            writer.Flush();
            mcuBytes?.Add(ranges);
        }
    }

    private static void EncodeBlock(
        BitWriter writer,
        int[] zigzag,
        ref int predictor,
        TestComponent component,
        (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes)?[,]? tables,
        long[,,]? statistics)
    {
        void Emit(int tableClass, int slot, int symbol, int extra, int extraBits)
        {
            if (statistics is not null)
            {
                statistics[tableClass, slot, symbol]++;
                return;
            }

            (int code, int length) = tables![tableClass, slot]!.Value.Codes[symbol];
            writer.Write(code, length);
            writer.Write(extra, extraBits);
        }

        int difference = zigzag[0] - predictor;
        predictor = zigzag[0];
        int category = Category(difference);
        Emit(0, component.DcSlot, category, Bits(difference, category), category);
        int run = 0;
        for (int k = 1; k < 64; k++)
        {
            int value = zigzag[k];
            if (value == 0)
            {
                run++;
                continue;
            }

            while (run > 15)
            {
                Emit(1, component.AcSlot, 0xF0, 0, 0);
                run -= 16;
            }

            int size = Category(value);
            Emit(1, component.AcSlot, (run << 4) | size, Bits(value, size), size);
            run = 0;
        }

        if (run > 0)
        {
            Emit(1, component.AcSlot, 0x00, 0, 0);
        }
    }

    internal static int Category(int value)
    {
        int magnitude = Math.Abs(value);
        int bits = 0;
        while (magnitude > 0)
        {
            bits++;
            magnitude >>= 1;
        }

        return bits;
    }

    internal static int Bits(int value, int size)
    {
        return value >= 0 ? value : (value - 1) & ((1 << size) - 1);
    }

    private static double[] ForwardDct(TestComponent component, (int Width, int Height) size, int column, int row)
    {
        double[] coefficients = new double[64];
        for (int v = 0; v < 8; v++)
        {
            for (int u = 0; u < 8; u++)
            {
                double sum = 0;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        int sx = Math.Min((column * 8) + x, size.Width - 1);
                        int sy = Math.Min((row * 8) + y, size.Height - 1);
                        sum += (component.Sample(sx, sy) - 128) * Math.Cos((2 * x + 1) * u * Math.PI / 16) * Math.Cos((2 * y + 1) * v * Math.PI / 16);
                    }
                }

                double cu = u == 0 ? Math.Sqrt(0.5) : 1.0;
                double cv = v == 0 ? Math.Sqrt(0.5) : 1.0;
                coefficients[(v * 8) + u] = cu * cv * sum / 4;
            }
        }

        return coefficients;
    }

    private static int[] Quantize(double[] natural, ushort[] zigzagTable)
    {
        int[] zigzag = new int[64];
        for (int k = 0; k < 64; k++)
        {
            int limit = k == 0 ? 2047 : 1023;
            zigzag[k] = (int)Math.Clamp(Math.Round(natural[s_zigzag[k]] / zigzagTable[k], MidpointRounding.AwayFromZero), -limit, limit);
        }

        return zigzag;
    }

    // Annex K.2: code lengths from the frequencies with a reserved symbol of frequency 1 (so that no code is all ones), limited to 16 bits
    // with the Adjust_BITS procedure of figure K.3, symbols ordered by code length.
    internal static (byte[] Counts, byte[] Symbols, Dictionary<int, (int Code, int Length)> Codes) BuildTable(long[] frequencies)
    {
        const int Reserved = 256;
        var nodes = new List<(long Frequency, List<int> Symbols)>();
        for (int symbol = 0; symbol < 256; symbol++)
        {
            if (frequencies[symbol] > 0)
            {
                nodes.Add((frequencies[symbol], [symbol]));
            }
        }

        nodes.Add((1, [Reserved]));
        int[] lengths = new int[257];
        while (nodes.Count > 1)
        {
            // Merge the two least frequent nodes; ties take the later node first, which keeps the result deterministic.
            nodes.Sort(static (a, b) => a.Frequency != b.Frequency ? a.Frequency.CompareTo(b.Frequency) : b.Symbols.Max().CompareTo(a.Symbols.Max()));
            (long f1, List<int> s1) = nodes[0];
            (long f2, List<int> s2) = nodes[1];
            nodes.RemoveRange(0, 2);
            foreach (int symbol in s1.Concat(s2))
            {
                lengths[symbol]++;
            }

            nodes.Add((f1 + f2, [.. s1, .. s2]));
        }

        int[] bits = new int[300];
        foreach (int length in lengths.Where(static l => l > 0))
        {
            bits[length]++;
        }

        for (int i = 299; i > 16; i--)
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

        int last = 16;
        while (bits[last] == 0)
        {
            last--;
        }

        bits[last]--;
        List<int> ordered = [.. Enumerable.Range(0, 257).Where(s => lengths[s] > 0).OrderBy(s => lengths[s]).ThenBy(static s => s)];
        ordered.Remove(Reserved);
        byte[] counts = [.. Enumerable.Range(1, 16).Select(l => (byte)bits[l])];
        var codes = new Dictionary<int, (int, int)>();
        int code = 0;
        int index = 0;
        for (int length = 1; length <= 16; length++)
        {
            for (int i = 0; i < counts[length - 1]; i++)
            {
                codes[ordered[index++]] = (code++, length);
            }

            code <<= 1;
        }

        return (counts, [.. ordered.Select(static s => (byte)s)], codes);
    }

    // Writes bits most significant first with byte stuffing; Flush pads with one bits (T.81 F.1.2.3).
    internal sealed class BitWriter(List<byte>? output)
    {
        private int _buffer;
        private int _count;
        private int _lastEmitted;

        internal int CurrentByteOffset => output?.Count ?? 0;

        internal int LastBitByteOffset => _count > 0 ? output?.Count ?? 0 : _lastEmitted;

        internal void Write(int value, int length)
        {
            for (int i = length - 1; i >= 0; i--)
            {
                _buffer = (_buffer << 1) | ((value >> i) & 1);
                if (++_count == 8)
                {
                    Emit();
                }
            }
        }

        internal void Flush()
        {
            while (_count != 0)
            {
                Write(1, 1);
            }
        }

        private void Emit()
        {
            byte value = (byte)_buffer;
            _lastEmitted = output?.Count ?? 0;
            output?.Add(value);
            if (value == 0xFF)
            {
                output?.Add(0);
            }

            _buffer = 0;
            _count = 0;
        }
    }
}
