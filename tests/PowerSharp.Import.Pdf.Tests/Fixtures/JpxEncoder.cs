// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>A component of a <see cref="JpxEncoder"/>.</summary>
internal sealed record JpxTestComponent(int Depth, bool Signed = false, int StepX = 1, int StepY = 1)
{
    /// <summary>The decomposition levels when they differ from those of the image (COC, QCC).</summary>
    public int? Levels { get; init; }
}

/// <summary>A progression order change of a <see cref="JpxEncoder"/>.</summary>
internal readonly record struct JpxTestVolume(int ResolutionStart, int ComponentStart, int LayerEnd, int ResolutionEnd, int ComponentEnd, int Order);

/// <summary>
/// A small JPEG 2000 encoder that follows the formulas of ITU-T T.800 word for word: it visits every point of the reference grid and computes every context
/// from the neighbours. It shares nothing with the decoder, but both were written from one reading of the standard.
/// </summary>
internal sealed class JpxEncoder
{
    public const int Bypass = 1;
    public const int Reset = 2;
    public const int TerminateAll = 4;
    public const int Causal = 8;
    public const int Predictable = 16;
    public const int Symbols = 32;

    private const int GuardBits = 2;

    public required int Right { get; init; }

    public required int Bottom { get; init; }

    public int Left { get; init; }

    public int Top { get; init; }

    public int TileWidth { get; init; } = 1 << 20;

    public int TileHeight { get; init; } = 1 << 20;

    public int TileLeft { get; init; }

    public int TileTop { get; init; }

    public JpxTestComponent[] Components { get; init; } = [new(8)];

    public int Levels { get; init; } = 2;

    public int BlockWidthBits { get; init; } = 4;

    public int BlockHeightBits { get; init; } = 4;

    public int Style { get; init; }

    public bool Reversible { get; init; } = true;

    /// <summary>The precinct size of each resolution level, width in the low four bits; empty for the largest.</summary>
    public byte[] Precincts { get; init; } = [];

    public int Order { get; init; }

    public JpxTestVolume[] Volumes { get; init; } = [];

    public bool VolumesInTile { get; init; }

    public int Layers { get; init; } = 1;

    public bool Transform { get; init; }

    public bool Markers { get; init; }

    /// <summary>Writes TLM and PLT segments.</summary>
    public bool Pointers { get; init; }

    /// <summary>0 for packet headers in the data, 1 for PPM and 2 for PPT.</summary>
    public int PackedHeaders { get; init; }

    public int TileParts { get; init; } = 1;

    /// <summary>The extra bits of the quantized coefficients of the 9-7 transformation, and the mantissa of the step.</summary>
    public int Precision { get; init; } = 4;

    public int Mantissa { get; init; } = 512;

    public bool Derived { get; init; }

    /// <summary>The shift of the region of interest, which every third diagonal of coefficients belongs to; 0 for none.</summary>
    public int RegionShift { get; init; }

    private int TilesWide => Ceil(Right - TileLeft, TileWidth);

    private int TilesHigh => Ceil(Bottom - TileTop, TileHeight);

    /// <summary>Encodes an image.</summary>
    /// <param name="sample">Gives the value of a sample by component, column and row in the coordinates of the component.</param>
    public byte[] Encode(Func<int, int, int, int> sample)
    {
        List<List<(byte[] Header, byte[] Body)>> tiles = [];
        for (int t = 0; t < TilesWide * TilesHigh; t++)
        {
            tiles.Add(EncodeTile(t, sample));
        }

        List<byte> parts = [];
        List<byte> packed = [];
        List<byte> lengths = [];
        for (int part = 0; part < TileParts; part++)
        {
            for (int t = 0; t < tiles.Count; t++)
            {
                (byte[] Header, byte[] Body)[] packets = [.. tiles[t].Where((_, i) => i * TileParts / tiles[t].Count == part)];
                byte[] headers = [.. packets.SelectMany(static packet => packet.Header)];
                List<byte> segments = [];
                if (part == 0 && VolumesInTile)
                {
                    segments.AddRange(VolumeSegment());
                }

                if (Pointers)
                {
                    segments.AddRange(Segment(0xFF58, [0, .. packets.SelectMany(packet => Groups(packet.Body.Length + (PackedHeaders == 0 ? packet.Header.Length : 0)))]));
                }

                if (PackedHeaders == 2)
                {
                    // Two segments, to have them joined again.
                    int half = headers.Length / 2;
                    segments.AddRange(Segment(0xFF61, [0, .. headers[..half]]));
                    segments.AddRange(Segment(0xFF61, [1, .. headers[half..]]));
                }

                byte[] data = [.. packets.SelectMany(packet => PackedHeaders == 0 ? Interleave(packet.Header, packet.Body) : packet.Body)];
                int length = 12 + segments.Count + 2 + data.Length;
                parts.AddRange([0xFF, 0x90, 0, 10, .. Word(t), .. Long(length), (byte)part, (byte)TileParts, .. segments, 0xFF, 0x93, .. data]);
                packed.AddRange([.. Long(headers.Length), .. headers]);
                lengths.AddRange([.. Word(t), .. Long(length)]);
            }
        }

        List<byte> main = [0xFF, 0x4F, .. SizeSegment(), .. CodingSegments()];
        if (Pointers)
        {
            main.AddRange(Segment(0xFF55, [0, 0x60, .. lengths]));
        }

        if (PackedHeaders == 1)
        {
            int half = packed.Count / 2;
            main.AddRange(Segment(0xFF60, [0, .. packed[..half]]));
            main.AddRange(Segment(0xFF60, [1, .. packed[half..]]));
        }

        return [.. main, .. parts, 0xFF, 0xD9];
    }

    /// <summary>Puts a codestream into a JP2 file.</summary>
    public static byte[] File(byte[] codestream, params byte[][] headerBoxes)
    {
        return
        [
            .. Box("jP\u0020\u0020", [0x0D, 0x0A, 0x87, 0x0A]),
            .. Box("ftyp", [.. "jp2 "u8, 0, 0, 0, 0, .. "jp2 "u8]),
            .. Box("jp2h", [.. headerBoxes.SelectMany(static box => box)]),
            .. Box("jp2c", codestream),
        ];
    }

    public static byte[] Box(string type, byte[] content)
    {
        return [.. Long(content.Length + 8), .. type.Select(static c => (byte)c), .. content];
    }

    public static byte[] Color(int enumerated)
    {
        return Box("colr", [1, 0, 0, .. Long(enumerated)]);
    }

    public static byte[] Segment(int marker, byte[] content)
    {
        return [.. Word(marker), .. Word(content.Length + 2), .. content];
    }

    /// <summary>Applies the forward transformation to an area and returns the coefficients of a sub-band by their own coordinates.</summary>
    /// <param name="samples">The samples by column and row.</param>
    /// <param name="area">The area: left, top, right and bottom.</param>
    /// <param name="levels">The number of levels.</param>
    /// <param name="reversible">Whether the 5-3 transformation is used.</param>
    /// <returns>The sub-bands by level and by kind: 0 LL (of the last level), 1 HL, 2 LH, 3 HH.</returns>
    public static Dictionary<(int Level, int Kind), Dictionary<(int U, int V), double>> Analyze(
        Func<int, int, double> samples,
        (int Left, int Top, int Right, int Bottom) area,
        int levels,
        bool reversible)
    {
        Dictionary<(int, int), double> low = [];
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                low[(x, y)] = samples(x, y);
            }
        }

        Dictionary<(int, int), Dictionary<(int, int), double>> bands = [];
        for (int level = 1; level <= levels; level++)
        {
            // Figure F.22: the columns first.
            foreach (int x in low.Keys.Select(static key => key.Item1).Distinct().ToArray())
            {
                Lift(low, area.Top, area.Bottom, i => (x, i), reversible);
            }

            foreach (int y in low.Keys.Select(static key => key.Item2).Distinct().ToArray())
            {
                Lift(low, area.Left, area.Right, i => (i, y), reversible);
            }

            Dictionary<(int, int), double>[] split = [[], [], [], []];
            foreach (((int x, int y), double value) in low)
            {
                split[(x & 1) + ((y & 1) * 2)][(x >> 1, y >> 1)] = value;
            }

            for (int kind = 1; kind < 4; kind++)
            {
                bands[(level, kind)] = split[kind];
            }

            low = split[0];
            area = (Ceil(area.Left, 2), Ceil(area.Top, 2), Ceil(area.Right, 2), Ceil(area.Bottom, 2));
        }

        bands[(levels, 0)] = low;
        return bands;
    }

    private static void Lift(Dictionary<(int, int), double> samples, int start, int end, Func<int, (int, int)> key, bool reversible)
    {
        if (end - start == 1)
        {
            // Section F.4.6.
            samples[key(start)] *= (start & 1) == 0 ? 1 : 2;
            return;
        }

        if (reversible)
        {
            Step(1, static (value, sum) => value - Math.Floor(sum / 2));
            Step(0, static (value, sum) => value + Math.Floor((sum + 2) / 4));
            return;
        }

        const double K = 1.230174104914001;
        Step(1, static (value, sum) => value + (-1.586134342059924 * sum));
        Step(0, static (value, sum) => value + (-0.052980118572961 * sum));
        Step(1, static (value, sum) => value + (0.882911075530934 * sum));
        Step(0, static (value, sum) => value + (0.443506852043971 * sum));
        Step(1, static (value, _) => value * K);
        Step(0, static (value, _) => value / K);

        void Step(int parity, Func<double, double, double> change)
        {
            for (int i = start; i < end; i++)
            {
                if ((i & 1) == parity)
                {
                    samples[key(i)] = change(samples[key(i)], samples[key(Mirror(i - 1))] + samples[key(Mirror(i + 1))]);
                }
            }
        }

        int Mirror(int i)
        {
            return i < start ? (2 * start) - i : i >= end ? (2 * (end - 1)) - i : i;
        }
    }

    private static int Ceil(int value, int divisor)
    {
        return (int)Math.Ceiling((double)value / divisor);
    }

    private static byte[] Word(int value)
    {
        return [(byte)(value >> 8), (byte)value];
    }

    private static byte[] Long(int value)
    {
        return [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    private static byte[] Groups(int value)
    {
        List<byte> groups = [(byte)(value & 0x7F)];
        while ((value >>= 7) != 0)
        {
            groups.Insert(0, (byte)(value | 0x80));
        }

        return [.. groups];
    }

    // A marker SOP in front of the header stays with the data when the headers are packed.
    private static byte[] Interleave(byte[] header, byte[] body)
    {
        return body.Length >= 6 && body[0] == 0xFF && body[1] == 0x91 ? [.. body[..6], .. header, .. body[6..]] : [.. header, .. body];
    }

    private byte[] SizeSegment()
    {
        return Segment(
            0xFF51,
            [
                0, 0, .. Long(Right), .. Long(Bottom), .. Long(Left), .. Long(Top), .. Long(TileWidth), .. Long(TileHeight), .. Long(TileLeft), .. Long(TileTop),
                .. Word(Components.Length),
                .. Components.SelectMany(static c => new[] { (byte)((c.Depth - 1) | (c.Signed ? 0x80 : 0)), (byte)c.StepX, (byte)c.StepY }),
            ]);
    }

    private byte[] CodingSegments()
    {
        List<byte> result =
        [
            .. Segment(0xFF52, [(byte)((Precincts.Length > 0 ? 1 : 0) | (Markers ? 6 : 0)), (byte)Order, .. Word(Layers), (byte)(Transform ? 1 : 0), .. Coding(Levels)]),
            .. Segment(0xFF5C, Quantization(Components[0].Depth, Levels)),
        ];
        for (int c = 0; c < Components.Length; c++)
        {
            if (Components[c].Levels is { } levels)
            {
                result.AddRange(Segment(0xFF53, [(byte)c, (byte)(Precincts.Length > 0 ? 1 : 0), .. Coding(levels)]));
            }

            if (c > 0)
            {
                result.AddRange(Segment(0xFF5D, [(byte)c, .. Quantization(Components[c].Depth, Components[c].Levels ?? Levels)]));
            }

            if (RegionShift > 0)
            {
                result.AddRange(Segment(0xFF5E, [(byte)c, 0, (byte)RegionShift]));
            }
        }

        if (Volumes.Length > 0 && !VolumesInTile)
        {
            result.AddRange(VolumeSegment());
        }

        return [.. result, .. Segment(0xFF64, [0, 1, .. "test"u8])];
    }

    private byte[] Coding(int levels)
    {
        return [(byte)levels, (byte)(BlockWidthBits - 2), (byte)(BlockHeightBits - 2), (byte)Style, (byte)(Reversible ? 1 : 0), .. PrecinctsOf(levels)];
    }

    private IEnumerable<byte> PrecinctsOf(int levels)
    {
        return Precincts.Length == 0 ? [] : Enumerable.Range(0, levels + 1).Select(r => Precincts[Math.Min(r, Precincts.Length - 1)]);
    }

    private byte[] VolumeSegment()
    {
        return Segment(
            0xFF5F,
            [
                .. Volumes.SelectMany(static v => new byte[]
                {
                    (byte)v.ResolutionStart, (byte)v.ComponentStart, (byte)(v.LayerEnd >> 8), (byte)v.LayerEnd, (byte)v.ResolutionEnd, (byte)v.ComponentEnd, (byte)v.Order,
                }),
            ]);
    }

    private byte[] Quantization(int depth, int levels)
    {
        List<byte> result = [(byte)((GuardBits << 5) | (Reversible ? 0 : Derived ? 1 : 2))];
        for (int level = levels, kind = 0; level > 0 || kind == 0; kind++)
        {
            (int exponent, int mantissa) = StepOf(depth, levels, level, kind);
            result.AddRange(Reversible ? [(byte)(exponent << 3)] : Word((exponent << 11) | mantissa));
            if (Derived || (kind == 0 && level == 0))
            {
                break;
            }

            if (kind == 3)
            {
                level--;
                kind = 0;
            }
        }

        return [.. result];
    }

    // The exponent and mantissa of a sub-band.
    private (int Exponent, int Mantissa) StepOf(int depth, int levels, int level, int kind)
    {
        int gain = kind == 0 ? 0 : kind == 3 ? 2 : 1;
        return Reversible ? (depth + gain + (Transform ? 1 : 0), 0)
            : Derived ? (depth + Precision + level, Mantissa)
            : (depth + gain + Precision, Mantissa);
    }

    private List<(byte[] Header, byte[] Body)> EncodeTile(int index, Func<int, int, int, int> sample)
    {
        int left = Math.Max(TileLeft + (index % TilesWide * TileWidth), Left);
        int top = Math.Max(TileTop + (index / TilesWide * TileHeight), Top);
        int right = Math.Min(TileLeft + (((index % TilesWide) + 1) * TileWidth), Right);
        int bottom = Math.Min(TileTop + (((index / TilesWide) + 1) * TileHeight), Bottom);
        var precincts = new List<(int U, int V, List<BlockGrid> Bands)>[Components.Length][];
        var areas = new (int Left, int Top, int Right, int Bottom)[Components.Length][];
        for (int c = 0; c < Components.Length; c++)
        {
            JpxTestComponent component = Components[c];
            int levels = component.Levels ?? Levels;
            (int Left, int Top, int Right, int Bottom) area =
                (Ceil(left, component.StepX), Ceil(top, component.StepY), Ceil(right, component.StepX), Ceil(bottom, component.StepY));
            Dictionary<(int Level, int Kind), Dictionary<(int U, int V), double>> bands = Analyze((x, y) => Shifted(sample, c, x, y), area, levels, Reversible);
            precincts[c] = new List<(int, int, List<BlockGrid>)>[levels + 1];
            areas[c] = new (int, int, int, int)[levels + 1];
            for (int r = 0; r <= levels; r++)
            {
                int scale = 1 << (levels - r);
                areas[c][r] = (Ceil(area.Left, scale), Ceil(area.Top, scale), Ceil(area.Right, scale), Ceil(area.Bottom, scale));
                precincts[c][r] = Precinct(bands, areas[c][r], component.Depth, levels, r);
            }
        }

        List<(byte[], byte[])> packets = [];
        HashSet<(int, int, int, int)> done = [];
        foreach (JpxTestVolume volume in Volumes.Length > 0 ? Volumes : [new JpxTestVolume(0, 0, Layers, 33, Components.Length, Order)])
        {
            foreach ((int c, int r, int k, int l) in Packets(volume, (left, top, right, bottom), areas, precincts))
            {
                if (done.Add((c, r, k, l)))
                {
                    packets.Add(EncodePacket(precincts[c][r][k].Bands, l, packets.Count));
                }
            }
        }

        return packets;
    }

    // The level shift and the transformation between components (annex G).
    private double Shifted(Func<int, int, int, int> sample, int c, int x, int y)
    {
        if (!Transform || c > 2)
        {
            return Value(c);
        }

        (double red, double green, double blue) = (Value(0), Value(1), Value(2));
        return (Reversible, c) switch
        {
            (true, 0) => Math.Floor((red + (2 * green) + blue) / 4),
            (true, 1) => blue - green,
            (true, _) => red - green,
            (false, 0) => (0.299 * red) + (0.587 * green) + (0.114 * blue),
            (false, 1) => (-0.16875 * red) - (0.33126 * green) + (0.5 * blue),
            (false, _) => (0.5 * red) - (0.41869 * green) - (0.08131 * blue),
        };

        double Value(int component)
        {
            return sample(component, x, y) - (Components[component].Signed ? 0 : 1 << (Components[component].Depth - 1));
        }
    }

    // The precincts of a resolution level in rows, each with the code-blocks of its sub-bands.
    private List<(int U, int V, List<BlockGrid> Bands)> Precinct(
        Dictionary<(int Level, int Kind), Dictionary<(int U, int V), double>> bands,
        (int Left, int Top, int Right, int Bottom) area,
        int depth,
        int levels,
        int r)
    {
        List<(int, int, List<BlockGrid>)> result = [];
        if (area.Left >= area.Right || area.Top >= area.Bottom)
        {
            return result;
        }

        (int widthBits, int heightBits) = PrecinctBits(r);
        for (int v = area.Top >> heightBits; v < Ceil(area.Bottom, 1 << heightBits); v++)
        {
            for (int u = area.Left >> widthBits; u < Ceil(area.Right, 1 << widthBits); u++)
            {
                List<BlockGrid> grids = [];
                int half = r == 0 ? 0 : 1;
                int level = r == 0 ? levels : levels - r + 1;
                foreach (int kind in r == 0 ? (int[])[0] : [1, 2, 3])
                {
                    (int exponent, int mantissa) = StepOf(depth, levels, level, kind);
                    int gain = kind == 0 ? 0 : kind == 3 ? 2 : 1;
                    double step = Reversible ? 1 : Math.Pow(2, depth + gain - exponent) * (1 + (mantissa / 2048.0));
                    int planes = GuardBits + exponent - 1;
                    int blockWidth = Math.Min(BlockWidthBits, widthBits - half);
                    int blockHeight = Math.Min(BlockHeightBits, heightBits - half);
                    ILookup<(int, int), KeyValuePair<(int U, int V), double>> blocks = bands[(level, kind)]
                        .Where(pair => pair.Key.U >> (widthBits - half) == u && pair.Key.V >> (heightBits - half) == v)
                        .ToLookup(pair => (pair.Key.V >> blockHeight, pair.Key.U >> blockWidth));
                    int[] rows = [.. blocks.Select(static block => block.Key.Item1).Distinct().Order()];
                    int[] columns = [.. blocks.Select(static block => block.Key.Item2).Distinct().Order()];
                    var grid = new BlockGrid(columns.Length, rows.Length);
                    for (int i = 0; i < rows.Length * columns.Length; i++)
                    {
                        grid.Blocks[i] = EncodeBlock([.. blocks[(rows[i / columns.Length], columns[i % columns.Length])]], kind, step, planes, i % Layers);
                    }

                    grid.Prepare();
                    grids.Add(grid);
                }

                result.Add((u, v, grids));
            }
        }

        return result;
    }

    private (int Width, int Height) PrecinctBits(int r)
    {
        int size = Precincts.Length == 0 ? 0xFF : Precincts[Math.Min(r, Precincts.Length - 1)];
        return (size & 15, size >> 4);
    }

    // Section B.12.1, point by point.
    private IEnumerable<(int C, int R, int K, int L)> Packets(
        JpxTestVolume volume,
        (int Left, int Top, int Right, int Bottom) tile,
        (int Left, int Top, int Right, int Bottom)[][] areas,
        List<(int U, int V, List<BlockGrid> Bands)>[][] precincts)
    {
        int[] layers = [.. Enumerable.Range(0, Math.Min(volume.LayerEnd, Layers))];
        int most = Math.Min(volume.ResolutionEnd, areas.Max(static area => area.Length));
        int[] resolutions = [.. Enumerable.Range(volume.ResolutionStart, most - volume.ResolutionStart)];
        int[] components = [.. Enumerable.Range(volume.ComponentStart, Math.Min(volume.ComponentEnd, Components.Length) - volume.ComponentStart)];
        (int X, int Y)[] points = [.. Enumerable.Range(tile.Top, tile.Bottom - tile.Top).SelectMany(y => Enumerable.Range(tile.Left, tile.Right - tile.Left).Select(x => (x, y)))];
        return volume.Order switch
        {
            0 => from l in layers from r in resolutions from c in components from k in All(c, r) select (c, r, k, l),
            1 => from r in resolutions from l in layers from c in components from k in All(c, r) select (c, r, k, l),
            2 => from r in resolutions from p in points from c in components from k in At(c, r, p.X, p.Y) from l in layers select (c, r, k, l),
            3 => from p in points from c in components from r in resolutions from k in At(c, r, p.X, p.Y) from l in layers select (c, r, k, l),
            _ => from c in components from p in points from r in resolutions from k in At(c, r, p.X, p.Y) from l in layers select (c, r, k, l),
        };

        IEnumerable<int> All(int c, int r)
        {
            return r < precincts[c].Length ? Enumerable.Range(0, precincts[c][r].Count) : [];
        }

        int[] At(int c, int r, int x, int y)
        {
            if (r >= precincts[c].Length || precincts[c][r].Count == 0)
            {
                return [];
            }

            (int widthBits, int heightBits) = PrecinctBits(r);
            int scale = 1 << (precincts[c].Length - 1 - r);
            (int Left, int Top, int Right, int Bottom) area = areas[c][r];
            long stepX = (long)Components[c].StepX * scale << widthBits;
            long stepY = (long)Components[c].StepY * scale << heightBits;
            if (!((y % stepY == 0 || (y == tile.Top && (long)area.Top * scale % ((long)scale << heightBits) != 0))
                && (x % stepX == 0 || (x == tile.Left && (long)area.Left * scale % ((long)scale << widthBits) != 0))))
            {
                return [];
            }

            int u = Ceil(x, Components[c].StepX * scale) >> widthBits;
            int v = Ceil(y, Components[c].StepY * scale) >> heightBits;
            int k = precincts[c][r].FindIndex(precinct => precinct.U == u && precinct.V == v);
            return k < 0 ? [] : [k];
        }
    }

    private Block EncodeBlock(KeyValuePair<(int U, int V), double>[] coefficients, int kind, double step, int planes, int firstLayer)
    {
        int left = coefficients.Min(static pair => pair.Key.U);
        int top = coefficients.Min(static pair => pair.Key.V);
        int width = coefficients.Max(static pair => pair.Key.U) - left + 1;
        int height = coefficients.Max(static pair => pair.Key.V) - top + 1;
        long[] values = new long[width * height];
        foreach (((int u, int v), double value) in coefficients)
        {
            long quantized = (long)Math.Floor(Math.Abs(value) / step);
            if (RegionShift > 0 && (u + v) % 3 == 0)
            {
                quantized <<= RegionShift;
            }

            values[((v - top) * width) + u - left] = value < 0 ? -quantized : quantized;
        }

        List<(int Passes, byte[] Data)> segments = Tier1Encoder.Encode(values, width, height, kind, Style, out int used);
        return new Block(planes + RegionShift - used, segments, firstLayer, Layers);
    }

    // Section B.10.
    private (byte[] Header, byte[] Body) EncodePacket(List<BlockGrid> bands, int layer, int number)
    {
        var header = new HeaderWriter();
        List<byte> body = [];
        if (Markers)
        {
            body.AddRange([0xFF, 0x91, 0, 4, .. Word(number & 0xFFFF)]);
        }

        // A packet without data has a header of one zero bit.
        bool isEmpty = bands.All(grid => grid.Blocks.All(block => block.PassesIn(layer) == 0));
        header.Bit(isEmpty ? 0 : 1);
        foreach (BlockGrid grid in isEmpty ? [] : bands)
        {
            for (int i = 0; i < grid.Blocks.Length; i++)
            {
                Block block = grid.Blocks[i];
                int passes = block.PassesIn(layer);
                bool first = block.Done == 0;
                if (first)
                {
                    grid.Inclusion!.Encode(header, i % grid.Width, i / grid.Width, layer + 1);
                }
                else
                {
                    header.Bit(passes > 0 ? 1 : 0);
                }

                if (passes == 0)
                {
                    continue;
                }

                if (first)
                {
                    for (int threshold = 1; threshold <= block.ZeroPlanes + 1; threshold++)
                    {
                        grid.ZeroPlanes!.Encode(header, i % grid.Width, i / grid.Width, threshold);
                    }
                }

                header.Bits(PassesCode(passes));
                (int Passes, byte[] Data)[] portions = [.. block.Take(passes)];
                int grow = Math.Max(0, portions.Max(portion => BitLength(portion.Data.Length) - BitOperations.Log2((uint)portion.Passes)) - block.LengthBits);
                block.LengthBits += grow;
                header.Bits(new string('1', grow) + "0");
                foreach ((int count, byte[] data) in portions)
                {
                    header.Bits(Convert.ToString(data.Length, 2).PadLeft(block.LengthBits + BitOperations.Log2((uint)count), '0'));
                    body.AddRange(data);
                }
            }
        }

        return ([.. header.Finish(), .. Markers ? (byte[])[0xFF, 0x92] : []], [.. body]);
    }

    private static int BitLength(int value)
    {
        return 32 - BitOperations.LeadingZeroCount((uint)value);
    }

    // Table B.4.
    private static string PassesCode(int passes)
    {
        return passes switch
        {
            1 => "0",
            2 => "10",
            <= 5 => "11" + Convert.ToString(passes - 3, 2).PadLeft(2, '0'),
            <= 36 => "1111" + Convert.ToString(passes - 6, 2).PadLeft(5, '0'),
            _ => "111111111" + Convert.ToString(passes - 37, 2).PadLeft(7, '0'),
        };
    }

    private sealed class BlockGrid(int width, int height)
    {
        public int Width => width;

        public Block[] Blocks { get; } = new Block[width * height];

        public TagTreeEncoder? Inclusion { get; private set; }

        public TagTreeEncoder? ZeroPlanes { get; private set; }

        public void Prepare()
        {
            Inclusion = new TagTreeEncoder(width, height, [.. Blocks.Select(static block => block.FirstLayer)]);
            ZeroPlanes = new TagTreeEncoder(width, height, [.. Blocks.Select(static block => block.ZeroPlanes)]);
        }
    }

    // The passes of a block from its first layer on in equal shares; the bytes of a segment that spans layers are shared alike.
    private sealed class Block
    {
        private readonly List<(int Passes, byte[] Data)> _segments;
        private readonly int _total;
        private readonly int _layers;

        public Block(int zeroPlanes, List<(int Passes, byte[] Data)> segments, int firstLayer, int layers)
        {
            _segments = segments;
            _total = segments.Sum(static segment => segment.Passes);
            _layers = layers;
            ZeroPlanes = zeroPlanes;
            FirstLayer = firstLayer;
            FirstLayer = _total == 0 ? layers : Enumerable.Range(0, layers).First(layer => PassesIn(layer) > 0);
        }

        public int ZeroPlanes { get; }

        public int FirstLayer { get; }

        public int LengthBits { get; set; } = 3;

        public int Done { get; private set; }

        public int PassesIn(int layer)
        {
            return layer < FirstLayer || _total == 0 ? 0 : Until(layer) - Until(layer - 1);
        }

        public IEnumerable<(int Passes, byte[] Data)> Take(int passes)
        {
            int start = 0;
            int end = Done + passes;
            foreach ((int count, byte[] data) in _segments)
            {
                int from = Math.Max(Done, start) - start;
                int to = Math.Min(end, start + count) - start;
                if (to > from)
                {
                    yield return (to - from, data[(data.Length * from / count)..(data.Length * to / count)]);
                }

                start += count;
            }

            Done = end;
        }

        private int Until(int layer)
        {
            return layer < FirstLayer ? 0 : _total * (layer - FirstLayer + 1) / (_layers - FirstLayer);
        }
    }
}

/// <summary>Writes the bits of packet headers and raw passes with bit stuffing.</summary>
internal sealed class HeaderWriter
{
    private readonly List<byte> _bytes = [];
    private int _bits;
    private int _free = 8;

    public void Bit(int bit)
    {
        _free--;
        _bits |= bit << _free;
        if (_free == 0)
        {
            _bytes.Add((byte)_bits);
            _free = _bits == 0xFF ? 7 : 8;
            _bits = 0;
        }
    }

    public void Bits(string bits)
    {
        foreach (char bit in bits.Where(static bit => bit != ' '))
        {
            Bit(bit - '0');
        }
    }

    /// <summary>Pads with zeros. After 0xFF there is always one more byte, so the last is never 0xFF.</summary>
    public byte[] Finish()
    {
        if (_free < 8)
        {
            _bytes.Add((byte)_bits);
        }

        return [.. _bytes];
    }
}

/// <summary>Writes a tag tree (ITU-T T.800 section B.10.2).</summary>
internal sealed class TagTreeEncoder
{
    private readonly List<(int Width, int[] Values, int[] Low, bool[] Known)> _levels = [];

    public TagTreeEncoder(int width, int height, int[] values)
    {
        while (values.Length > 0)
        {
            _levels.Add((width, values, new int[values.Length], new bool[values.Length]));
            if (values.Length == 1)
            {
                break;
            }

            int parentWidth = (width + 1) / 2;
            int[] parents = [.. Enumerable.Repeat(int.MaxValue, parentWidth * ((height + 1) / 2))];
            for (int i = 0; i < values.Length; i++)
            {
                int parent = (i / width / 2 * parentWidth) + (i % width / 2);
                parents[parent] = Math.Min(parents[parent], values[i]);
            }

            (width, height, values) = (parentWidth, (height + 1) / 2, parents);
        }
    }

    public void Encode(HeaderWriter writer, int x, int y, int threshold)
    {
        int low = 0;
        for (int level = _levels.Count - 1; level >= 0; level--)
        {
            (int width, int[] values, int[] lows, bool[] known) = _levels[level];
            int node = ((y >> level) * width) + (x >> level);
            low = Math.Max(low, lows[node]);
            while (low < threshold && !known[node])
            {
                if (low < values[node])
                {
                    writer.Bit(0);
                    low++;
                }
                else
                {
                    writer.Bit(1);
                    known[node] = true;
                }
            }

            lows[node] = low;
        }
    }
}

/// <summary>Codes the bit-planes of a code-block (ITU-T T.800 annex D).</summary>
internal sealed class Tier1Encoder
{
    private const int RunLength = 17;
    private const int Uniform = 18;

    private readonly long[] _values;
    private readonly int _width;
    private readonly int _height;
    private readonly int _kind;
    private readonly bool _causal;
    private readonly bool[] _significant;
    private readonly bool[] _visited;
    private readonly bool[] _refined;
    private MqContext[] _contexts = [];
    private MqEncoder? _coder;
    private HeaderWriter? _raw;
    private int _plane;

    private Tier1Encoder(long[] values, int width, int height, int kind, bool causal)
    {
        _values = values;
        _width = width;
        _height = height;
        _kind = kind;
        _causal = causal;
        _significant = new bool[values.Length];
        _visited = new bool[values.Length];
        _refined = new bool[values.Length];
    }

    /// <summary>Codes a block.</summary>
    /// <param name="values">The quantized coefficients in rows.</param>
    /// <param name="width">The width of the block.</param>
    /// <param name="height">The height of the block.</param>
    /// <param name="kind">0 LL, 1 HL, 2 LH, 3 HH.</param>
    /// <param name="style">The style of the code-block.</param>
    /// <param name="planes">The number of bit-planes that are not zero.</param>
    /// <returns>The codeword segments.</returns>
    public static List<(int Passes, byte[] Data)> Encode(long[] values, int width, int height, int kind, int style, out int planes)
    {
        planes = 64 - BitOperations.LeadingZeroCount((ulong)values.Max(static value => Math.Abs(value)));
        var encoder = new Tier1Encoder(values, width, height, kind, (style & JpxEncoder.Causal) != 0);
        encoder.ResetContexts();
        List<(int, byte[])> segments = [];
        int total = (3 * planes) - 2;
        int inSegment = 0;
        encoder._plane = planes - 1;
        for (int pass = 0; pass < total; pass++)
        {
            // Pass 0 is a cleanup pass; then come significance propagation, refinement and cleanup for each plane.
            int type = pass % 3;
            bool raw = (style & JpxEncoder.Bypass) != 0 && pass >= 10 && type != 0;
            if (type == 1)
            {
                encoder._plane--;
            }

            if (inSegment == 0)
            {
                encoder._coder = raw ? null : new MqEncoder();
                encoder._raw = raw ? new HeaderWriter() : null;
            }

            switch (type)
            {
                case 0:
                    encoder.Cleanup();
                    if ((style & JpxEncoder.Symbols) != 0)
                    {
                        foreach (int bit in (int[])[1, 0, 1, 0])
                        {
                            encoder.Bit(Uniform, bit);
                        }
                    }

                    break;
                case 1:
                    encoder.Propagate();
                    break;
                default:
                    encoder.Refine();
                    break;
            }

            inSegment++;
            if ((style & JpxEncoder.Reset) != 0)
            {
                encoder.ResetContexts();
            }

            bool ends = pass == total - 1
                || (style & JpxEncoder.TerminateAll) != 0
                || ((style & JpxEncoder.Bypass) != 0 && pass >= 9 && type != 1);
            if (ends)
            {
                segments.Add((inSegment, encoder._coder?.Finish(marker: false) ?? encoder._raw!.Finish()));
                inSegment = 0;
            }
        }

        return segments;
    }

    private void ResetContexts()
    {
        _contexts = [.. Enumerable.Range(0, 19).Select(static i => new MqContext { Index = i switch { 0 => 4, RunLength => 3, Uniform => 46, _ => 0 } })];
    }

    private void Bit(int context, int bit)
    {
        if (_coder is null)
        {
            _raw!.Bit(bit);
        }
        else
        {
            _coder.Encode(_contexts[context], bit);
        }
    }

    // The coefficients in the order of the scan (figure D.1).
    private IEnumerable<(int X, int Y)> Scan()
    {
        for (int top = 0; top < _height; top += 4)
        {
            for (int x = 0; x < _width; x++)
            {
                for (int y = top; y < Math.Min(top + 4, _height); y++)
                {
                    yield return (x, y);
                }
            }
        }
    }

    // The sign of a significant neighbour, or 0. "stripe" is that of the coefficient that asks.
    private int Neighbour(int x, int y, int stripe)
    {
        bool outside = x < 0 || y < 0 || x >= _width || y >= _height || (_causal && y / 4 > stripe);
        return outside || !_significant[(y * _width) + x] ? 0 : _values[(y * _width) + x] < 0 ? -1 : 1;
    }

    private (int H, int V, int D) Counts(int x, int y)
    {
        int s = y / 4;
        return (
            Math.Abs(Neighbour(x - 1, y, s)) + Math.Abs(Neighbour(x + 1, y, s)),
            Math.Abs(Neighbour(x, y - 1, s)) + Math.Abs(Neighbour(x, y + 1, s)),
            Math.Abs(Neighbour(x - 1, y - 1, s)) + Math.Abs(Neighbour(x + 1, y - 1, s)) + Math.Abs(Neighbour(x - 1, y + 1, s)) + Math.Abs(Neighbour(x + 1, y + 1, s)));
    }

    // Table D.1.
    private int SignificanceContext(int x, int y)
    {
        (int h, int v, int d) = Counts(x, y);
        if (_kind == 1)
        {
            (h, v) = (v, h);
        }

        return _kind == 3
            ? (h + v, d) switch
            {
                (_, >= 3) => 8,
                ( >= 1, 2) => 7,
                (0, 2) => 6,
                ( >= 2, 1) => 5,
                (1, 1) => 4,
                (0, 1) => 3,
                ( >= 2, 0) => 2,
                (1, 0) => 1,
                _ => 0,
            }
            : (h, v, d) switch
            {
                (2, _, _) => 8,
                (1, >= 1, _) => 7,
                (1, 0, >= 1) => 6,
                (1, 0, 0) => 5,
                (0, 2, _) => 4,
                (0, 1, _) => 3,
                (0, 0, >= 2) => 2,
                (0, 0, 1) => 1,
                _ => 0,
            };
    }

    private int PlaneBit(int index)
    {
        return (int)((Math.Abs(_values[index]) >> _plane) & 1);
    }

    private void Sign(int x, int y)
    {
        int index = (y * _width) + x;
        int sign = _values[index] < 0 ? 1 : 0;
        int s = y / 4;
        int h = Math.Clamp(Neighbour(x - 1, y, s) + Neighbour(x + 1, y, s), -1, 1);
        int v = Math.Clamp(Neighbour(x, y - 1, s) + Neighbour(x, y + 1, s), -1, 1);

        // Table D.3.
        (int context, int flip) = (h, v) switch
        {
            (1, 1) => (13, 0),
            (1, 0) => (12, 0),
            (1, -1) => (11, 0),
            (0, 1) => (10, 0),
            (0, 0) => (9, 0),
            (0, -1) => (10, 1),
            (-1, 1) => (11, 1),
            (-1, 0) => (12, 1),
            _ => (13, 1),
        };
        Bit(context, _coder is null ? sign : sign ^ flip);
        _significant[index] = true;
    }

    private void Propagate()
    {
        foreach ((int x, int y) in Scan())
        {
            int index = (y * _width) + x;
            if (!_significant[index] && Counts(x, y) != (0, 0, 0))
            {
                Bit(SignificanceContext(x, y), PlaneBit(index));
                _visited[index] = true;
                if (PlaneBit(index) != 0)
                {
                    Sign(x, y);
                }
            }
        }
    }

    private void Refine()
    {
        foreach ((int x, int y) in Scan())
        {
            int index = (y * _width) + x;
            if (_significant[index] && !_visited[index])
            {
                Bit(_refined[index] ? 16 : Counts(x, y) != (0, 0, 0) ? 15 : 14, PlaneBit(index));
                _refined[index] = true;
            }
        }
    }

    private void Cleanup()
    {
        for (int top = 0; top < _height; top += 4)
        {
            for (int x = 0; x < _width; x++)
            {
                int y = top;
                int column = x;
                bool runs = top + 4 <= _height
                    && Enumerable.Range(top, 4).All(row => !_significant[(row * _width) + column] && !_visited[(row * _width) + column] && Counts(column, row) == (0, 0, 0));
                if (runs)
                {
                    int first = Enumerable.Range(0, 4).FirstOrDefault(i => PlaneBit(((top + i) * _width) + column) != 0, -1);
                    Bit(RunLength, first < 0 ? 0 : 1);
                    if (first < 0)
                    {
                        continue;
                    }

                    Bit(Uniform, first >> 1);
                    Bit(Uniform, first & 1);
                    Sign(x, top + first);
                    y = top + first + 1;
                }

                for (; y < Math.Min(top + 4, _height); y++)
                {
                    int index = (y * _width) + x;
                    if (_significant[index] || _visited[index])
                    {
                        continue;
                    }

                    Bit(SignificanceContext(x, y), PlaneBit(index));
                    if (PlaneBit(index) != 0)
                    {
                        Sign(x, y);
                    }
                }
            }
        }

        Array.Clear(_visited);
    }
}
