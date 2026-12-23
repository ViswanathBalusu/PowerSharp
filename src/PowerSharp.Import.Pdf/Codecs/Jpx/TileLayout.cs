// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>The kinds of sub-bands (ITU-T T.800 section B.5).</summary>
internal enum JpxBandKind
{
    /// <summary>Low-pass in both directions.</summary>
    LowLow = 0,

    /// <summary>Horizontal high-pass.</summary>
    HighLow = 1,

    /// <summary>Vertical high-pass.</summary>
    LowHigh = 2,

    /// <summary>High-pass in both directions.</summary>
    HighHigh = 3,
}

/// <summary>A codeword segment of a code-block: passes that one run of a coder codes, whose bytes may come from several packets.</summary>
internal sealed class JpxCodewordSegment
{
    /// <summary>Gets or sets the number of passes.</summary>
    public int Passes { get; set; }

    /// <summary>Gets the bytes.</summary>
    public List<ReadOnlyMemory<byte>> Chunks { get; } = [];

    /// <summary>Gets or sets a value that tells whether bytes are missing at the end.</summary>
    public bool IsTruncated { get; set; }
}

/// <summary>A code-block and what the packets so far told about it.</summary>
/// <param name="Area">The area in the sub-band.</param>
internal sealed record JpxCodeBlock(JpxRectangle Area)
{
    /// <summary>Gets or sets a value that tells whether a packet had data of the block.</summary>
    public bool IsIncluded { get; set; }

    /// <summary>Gets or sets the number of bit-planes that are zero.</summary>
    public int ZeroPlanes { get; set; }

    /// <summary>Gets or sets the number of coding passes.</summary>
    public int Passes { get; set; }

    /// <summary>Gets or sets the state variable Lblock of section B.10.7.</summary>
    public int LengthBits { get; set; } = 3;

    /// <summary>Gets the codeword segments.</summary>
    public List<JpxCodewordSegment> Segments { get; } = [];
}

/// <summary>The code-blocks of one sub-band in a precinct, in rows, with their tag trees.</summary>
/// <param name="Width">The number of blocks in a row.</param>
/// <param name="Height">The number of rows.</param>
/// <param name="Blocks">The blocks.</param>
internal sealed record JpxPrecinctBand(int Width, int Height, JpxCodeBlock[] Blocks)
{
    /// <summary>Gets the tree of the layers that first include the blocks.</summary>
    public TagTree Inclusion { get; } = new(Width, Height);

    /// <summary>Gets the tree of the numbers of zero bit-planes.</summary>
    public TagTree ZeroPlanes { get; } = new(Width, Height);
}

/// <summary>A precinct of a resolution level: the code-blocks of its sub-bands.</summary>
/// <param name="Bands">The blocks of each sub-band.</param>
internal sealed record JpxPrecinct(JpxPrecinctBand[] Bands)
{
    /// <summary>Gets or sets the number of layers that were read, which is the next layer.</summary>
    public int Layers { get; set; }
}

/// <summary>A sub-band.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Area">The area in its own coordinates.</param>
/// <param name="BitPlanes">The number of magnitude bit-planes (M_b) without the shift of a region of interest.</param>
/// <param name="StepSize">The quantization step; 1 for the reversible transformation.</param>
internal sealed record JpxBand(JpxBandKind Kind, JpxRectangle Area, int BitPlanes, float StepSize)
{
    /// <summary>Gets the precincts that packets were read for; their entry of <see cref="JpxPrecinct.Bands"/> has the index of the band.</summary>
    public List<JpxPrecinctBand> Precincts { get; } = [];
}

/// <summary>A resolution level of a tile-component with its precincts.</summary>
internal sealed class JpxResolution
{
    private readonly Dictionary<long, JpxPrecinct> _precincts = [];
    private readonly int _blockWidthBits;
    private readonly int _blockHeightBits;

    /// <summary>Initializes a level.</summary>
    /// <param name="index">The index of the level; 0 is the lowest.</param>
    /// <param name="area">The area.</param>
    /// <param name="bands">The sub-bands that the level adds.</param>
    /// <param name="style">The coding style.</param>
    public JpxResolution(int index, JpxRectangle area, JpxBand[] bands, JpxCodingStyle style)
    {
        const int LargestPrecinct = 0xFF;
        int precinct = style.Precincts.Length == 0 ? LargestPrecinct : style.Precincts[index];
        Index = index;
        Area = area;
        Bands = bands;
        PrecinctWidthBits = precinct & 15;
        PrecinctHeightBits = precinct >> 4;

        // The precincts of the sub-bands have half the size, except at the lowest level (section B.7).
        _blockWidthBits = Math.Min(style.BlockWidthBits, PrecinctWidthBits - (index > 0 ? 1 : 0));
        _blockHeightBits = Math.Min(style.BlockHeightBits, PrecinctHeightBits - (index > 0 ? 1 : 0));
        PrecinctsWide = area.IsEmpty ? 0 : ((area.X1 + (1L << PrecinctWidthBits) - 1) >> PrecinctWidthBits) - (area.X0 >> PrecinctWidthBits);
        PrecinctsHigh = area.IsEmpty ? 0 : ((area.Y1 + (1L << PrecinctHeightBits) - 1) >> PrecinctHeightBits) - (area.Y0 >> PrecinctHeightBits);
    }

    /// <summary>Gets the index of the level.</summary>
    public int Index { get; }

    /// <summary>Gets the area.</summary>
    public JpxRectangle Area { get; }

    /// <summary>Gets the sub-bands that the level adds to the one below: LL for the lowest, or HL, LH and HH.</summary>
    public JpxBand[] Bands { get; }

    /// <summary>Gets the logarithm of the width of a precinct.</summary>
    public int PrecinctWidthBits { get; }

    /// <summary>Gets the logarithm of the height of a precinct.</summary>
    public int PrecinctHeightBits { get; }

    /// <summary>Gets the number of precincts in a row.</summary>
    public long PrecinctsWide { get; }

    /// <summary>Gets the number of rows of precincts.</summary>
    public long PrecinctsHigh { get; }

    /// <summary>Gets a precinct and makes it when a packet is read for it the first time.</summary>
    /// <param name="index">The index of the precinct.</param>
    /// <param name="work">Pays for the code-blocks.</param>
    /// <returns>The precinct, or <see langword="null"/> when the budget is used up.</returns>
    public JpxPrecinct? Precinct(long index, JpxWork work)
    {
        if (_precincts.TryGetValue(index, out JpxPrecinct? precinct))
        {
            return precinct;
        }

        long column = (Area.X0 >> PrecinctWidthBits) + (index % PrecinctsWide);
        long row = (Area.Y0 >> PrecinctHeightBits) + (index / PrecinctsWide);
        int halve = Index > 0 ? 1 : 0;
        int widthBits = PrecinctWidthBits - halve;
        int heightBits = PrecinctHeightBits - halve;
        var bands = new JpxPrecinctBand[Bands.Length];
        for (int i = 0; i < bands.Length; i++)
        {
            JpxRectangle area = Bands[i].Area.Intersect(
                new JpxRectangle(column << widthBits, row << heightBits, (column + 1) << widthBits, (row + 1) << heightBits));
            long left = area.X0 >> _blockWidthBits;
            long top = area.Y0 >> _blockHeightBits;
            int width = area.IsEmpty ? 0 : (int)(((area.X1 - 1) >> _blockWidthBits) - left + 1);
            int height = area.IsEmpty ? 0 : (int)(((area.Y1 - 1) >> _blockHeightBits) - top + 1);
            if (!work.Pay(((long)width * height * JpxWork.ObjectPrice) + JpxWork.ObjectPrice))
            {
                return null;
            }

            var blocks = new JpxCodeBlock[width * height];
            for (int j = 0; j < blocks.Length; j++)
            {
                long x = left + (j % width);
                long y = top + (j / width);
                blocks[j] = new JpxCodeBlock(
                    area.Intersect(new JpxRectangle(x << _blockWidthBits, y << _blockHeightBits, (x + 1) << _blockWidthBits, (y + 1) << _blockHeightBits)));
            }

            bands[i] = new JpxPrecinctBand(width, height, blocks);
            Bands[i].Precincts.Add(bands[i]);
        }

        precinct = new JpxPrecinct(bands);
        _precincts.Add(index, precinct);
        return precinct;
    }
}

/// <summary>A tile-component: a component inside a tile.</summary>
/// <param name="Component">The component.</param>
/// <param name="Style">The coding style.</param>
/// <param name="RegionShift">The shift of the regions of interest.</param>
/// <param name="Resolutions">The resolution levels, one more than there are decomposition levels.</param>
internal sealed record JpxTileComponent(JpxComponent Component, JpxCodingStyle Style, int RegionShift, JpxResolution[] Resolutions)
{
    /// <summary>Gets the highest resolution level that is decoded.</summary>
    /// <param name="reduction">The number of levels that are left out.</param>
    /// <returns>The index of the level.</returns>
    public int Target(int reduction)
    {
        return Style.Levels - reduction;
    }
}

/// <summary>The partition of a tile (ITU-T T.800 annex B).</summary>
/// <param name="Area">The area on the reference grid.</param>
/// <param name="Layers">The number of layers.</param>
/// <param name="HasComponentTransform">Whether the first three components are transformed.</param>
/// <param name="Components">The components.</param>
internal sealed record TileLayout(JpxRectangle Area, int Layers, bool HasComponentTransform, JpxTileComponent[] Components)
{
    private const int MaxBitPlanes = 62;

    /// <summary>Makes the partition of a tile.</summary>
    /// <param name="header">The headers.</param>
    /// <param name="tile">The tile.</param>
    /// <param name="work">Pays for the resolution levels.</param>
    /// <returns>The partition, or <see langword="null"/> when the headers of the tile do not fit together or the budget is used up.</returns>
    public static TileLayout? Create(CodestreamHeader header, JpxTile tile, JpxWork work)
    {
        JpxCodingDefault coding = tile.Parameters.Default ?? header.Parameters.Default!;
        JpxRectangle area = header.AreaOf(tile.Index);
        var components = new JpxTileComponent[header.Components.Count];
        for (int i = 0; i < components.Length; i++)
        {
            JpxComponent component = header.Components[i];
            JpxCodingStyle style = header.StyleOf(tile, i);
            int shift = header.RegionShiftOf(tile, i);
            if (header.QuantizationOf(tile, i) is not { } quantization || !work.Pay((style.Levels + 1L) * JpxWork.ObjectPrice * 3))
            {
                return null;
            }

            JpxRectangle samples = area.Divide(component.StepX, component.StepY);
            var resolutions = new JpxResolution[style.Levels + 1];
            for (int r = 0; r < resolutions.Length; r++)
            {
                int level = r == 0 ? style.Levels : style.Levels - r + 1;
                var bands = new JpxBand[r == 0 ? 1 : 3];
                for (int b = 0; b < bands.Length; b++)
                {
                    JpxBandKind kind = r == 0 ? JpxBandKind.LowLow : (JpxBandKind)(b + 1);
                    if (Band(kind, samples, level, r == 0 ? 0 : (3 * r) - 2 + b, component, style, quantization) is not { } band || band.BitPlanes + shift > MaxBitPlanes)
                    {
                        return null;
                    }

                    bands[b] = band;
                }

                resolutions[r] = new JpxResolution(r, samples.Reduce(style.Levels - r), bands, style);
            }

            components[i] = new JpxTileComponent(component, style, shift, resolutions);
        }

        return new TileLayout(area, coding.Layers, coding.HasComponentTransform, components);
    }

    // The area (equation B-15), the bit-planes (E-2) and the step (E-3 to E-5) of a sub-band.
    private static JpxBand? Band(
        JpxBandKind kind,
        JpxRectangle samples,
        int level,
        int index,
        JpxComponent component,
        JpxCodingStyle style,
        JpxQuantization quantization)
    {
        const float MantissaRange = 2048;
        if (!quantization.IsDerived && index >= quantization.Steps.Length)
        {
            return null;
        }

        (int exponent, int mantissa) = quantization.Steps[quantization.IsDerived ? 0 : index];
        if (quantization.IsDerived)
        {
            exponent += level - style.Levels;
        }

        if (exponent < 0)
        {
            return null;
        }

        int gain = kind == JpxBandKind.LowLow ? 0 : kind == JpxBandKind.HighHigh ? 2 : 1;
        float step = style.IsReversible ? 1 : MathF.ScaleB(1 + (mantissa / MantissaRange), component.Precision + gain - exponent);
        return new JpxBand(
            kind,
            samples.Reduce(level, (int)kind & 1, (int)kind >> 1),
            Math.Max(0, quantization.GuardBits + exponent - 1),
            step);
    }
}
