// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>A component of an image (ITU-T T.800 section A.5.1).</summary>
/// <param name="Precision">The number of bits of a sample.</param>
/// <param name="IsSigned">Whether the samples are signed.</param>
/// <param name="StepX">The columns of the reference grid from one sample to the next.</param>
/// <param name="StepY">The rows of the reference grid from one sample to the next.</param>
internal sealed record JpxComponent(int Precision, bool IsSigned, int StepX, int StepY);

/// <summary>The style of the coding passes of a code-block (ITU-T T.800 table A.19).</summary>
[Flags]
internal enum JpxBlockStyle
{
    /// <summary>All passes in one codeword segment of the arithmetic coder.</summary>
    None = 0,

    /// <summary>Selective arithmetic coding bypass.</summary>
    Bypass = 1,

    /// <summary>The contexts are reset after each pass.</summary>
    Reset = 2,

    /// <summary>Each pass is a codeword segment.</summary>
    TerminateAll = 4,

    /// <summary>The contexts do not look at the next stripe.</summary>
    VerticallyCausal = 8,

    /// <summary>Predictable termination, which a decoder may ignore.</summary>
    PredictableTermination = 16,

    /// <summary>A symbol ends each bit-plane.</summary>
    SegmentationSymbols = 32,
}

/// <summary>How a tile-component is coded (ITU-T T.800 table A.20).</summary>
/// <param name="Levels">The number of decomposition levels.</param>
/// <param name="BlockWidthBits">The logarithm of the width of a code-block.</param>
/// <param name="BlockHeightBits">The logarithm of the height of a code-block.</param>
/// <param name="Style">The style of the coding passes.</param>
/// <param name="IsReversible">Whether the 5-3 transformation is used and not the 9-7 one.</param>
/// <param name="Precincts">The logarithms of the width (low four bits) and height of the precincts of each resolution level, or nothing for the largest.</param>
internal sealed record JpxCodingStyle(int Levels, int BlockWidthBits, int BlockHeightBits, JpxBlockStyle Style, bool IsReversible, byte[] Precincts);

/// <summary>The coding of a tile (ITU-T T.800 table A.14).</summary>
/// <param name="Order">The progression order.</param>
/// <param name="Layers">The number of layers.</param>
/// <param name="HasComponentTransform">Whether the first three components are transformed.</param>
/// <param name="Style">The coding of the components that have none of their own.</param>
internal sealed record JpxCodingDefault(JpxProgressionOrder Order, int Layers, bool HasComponentTransform, JpxCodingStyle Style);

/// <summary>The quantization of a tile-component (ITU-T T.800 section A.6.4).</summary>
/// <param name="GuardBits">The number of guard bits.</param>
/// <param name="IsDerived">Whether there is one step for all sub-bands.</param>
/// <param name="Steps">The exponent and mantissa of each sub-band.</param>
internal sealed record JpxQuantization(int GuardBits, bool IsDerived, (int Exponent, int Mantissa)[] Steps);

/// <summary>The order of the packets of a tile (ITU-T T.800 table A.16).</summary>
internal enum JpxProgressionOrder
{
    /// <summary>Layer, resolution level, component, position.</summary>
    LayerResolutionComponentPosition = 0,

    /// <summary>Resolution level, layer, component, position.</summary>
    ResolutionLayerComponentPosition = 1,

    /// <summary>Resolution level, position, component, layer.</summary>
    ResolutionPositionComponentLayer = 2,

    /// <summary>Position, component, resolution level, layer.</summary>
    PositionComponentResolutionLayer = 3,

    /// <summary>Component, position, resolution level, layer.</summary>
    ComponentPositionResolutionLayer = 4,
}

/// <summary>A part of the packets in an order of its own (ITU-T T.800 section A.6.6). The ends are behind the last value.</summary>
/// <param name="ResolutionStart">The first resolution level.</param>
/// <param name="ComponentStart">The first component.</param>
/// <param name="LayerEnd">The end of the layers.</param>
/// <param name="ResolutionEnd">The end of the resolution levels.</param>
/// <param name="ComponentEnd">The end of the components.</param>
/// <param name="Order">The order.</param>
internal sealed record JpxProgressionVolume(int ResolutionStart, int ComponentStart, int LayerEnd, int ResolutionEnd, int ComponentEnd, JpxProgressionOrder Order);

/// <summary>The coding parameters of the main header or of the headers of a tile.</summary>
internal sealed class JpxParameters
{
    /// <summary>Gets or sets the coding default (COD), or <see langword="null"/>.</summary>
    public JpxCodingDefault? Default { get; set; }

    /// <summary>Gets the coding styles of components (COC).</summary>
    public Dictionary<int, JpxCodingStyle> Styles { get; } = [];

    /// <summary>Gets or sets the quantization default (QCD), or <see langword="null"/>.</summary>
    public JpxQuantization? DefaultQuantization { get; set; }

    /// <summary>Gets the quantizations of components (QCC).</summary>
    public Dictionary<int, JpxQuantization> Quantizations { get; } = [];

    /// <summary>Gets the shifts of regions of interest by component (RGN).</summary>
    public Dictionary<int, int> RegionShifts { get; } = [];

    /// <summary>Gets the progression order changes (POC).</summary>
    public List<JpxProgressionVolume> Volumes { get; } = [];
}

/// <summary>A tile: its parameters and its data from all its tile-parts.</summary>
/// <param name="index">The index of the tile.</param>
internal sealed class JpxTile(int index)
{
    /// <summary>Gets the index of the tile.</summary>
    public int Index { get; } = index;

    /// <summary>Gets the parameters of the headers of the tile-parts.</summary>
    public JpxParameters Parameters { get; } = new();

    /// <summary>Gets the data of the tile-parts.</summary>
    public List<ReadOnlyMemory<byte>> Parts { get; } = [];

    /// <summary>Gets the packet headers of each tile-part when they are not in the data (PPM or PPT), one entry for each of <see cref="Parts"/>.</summary>
    public List<ReadOnlyMemory<byte>> PackedHeaders { get; } = [];

    /// <summary>Gets the lengths of the packets that PLT segments tell. The decoder does not need them.</summary>
    public List<long> PacketLengths { get; } = [];
}

/// <summary>The headers of a JPEG 2000 codestream (ITU-T T.800 annex A) and the places of the data of its tiles.</summary>
internal sealed class CodestreamHeader
{
    private const int MaxLevels = 32;
    private const int MaxTiles = 65535;
    private const int MaxComponents = 16384;

    private readonly JpxWork _work;
    private readonly SortedDictionary<int, JpxTile> _tiles = [];
    private readonly List<(int Index, ReadOnlyMemory<byte> Data)> _packedMain = [];
    private Queue<ReadOnlyMemory<byte>>? _packedParts;

    private CodestreamHeader(JpxWork work)
    {
        _work = work;
    }

    private enum Marker
    {
        Start = 0xFF4F,
        Capabilities = 0xFF50,
        Size = 0xFF51,
        CodingDefault = 0xFF52,
        CodingComponent = 0xFF53,
        TileLengths = 0xFF55,
        PacketLengths = 0xFF58,
        QuantizationDefault = 0xFF5C,
        QuantizationComponent = 0xFF5D,
        Region = 0xFF5E,
        ProgressionChange = 0xFF5F,
        PackedMain = 0xFF60,
        PackedTile = 0xFF61,
        StartOfTile = 0xFF90,
        StartOfData = 0xFF93,
        End = 0xFFD9,
    }

    /// <summary>Gets the image area on the reference grid.</summary>
    public JpxRectangle Image { get; private set; }

    /// <summary>Gets the first tile on the reference grid; it may begin before the image.</summary>
    public JpxRectangle FirstTile { get; private set; }

    /// <summary>Gets the number of tiles in a row.</summary>
    public int TilesWide { get; private set; }

    /// <summary>Gets the number of rows of tiles.</summary>
    public int TilesHigh { get; private set; }

    /// <summary>Gets the components.</summary>
    public IReadOnlyList<JpxComponent> Components { get; private set; } = [];

    /// <summary>Gets the parameters of the main header.</summary>
    public JpxParameters Parameters { get; } = new();

    /// <summary>Gets the tiles that have data, by index.</summary>
    public IReadOnlyCollection<JpxTile> Tiles => _tiles.Values;

    /// <summary>Gets the indices and lengths of the tile-parts that TLM segments tell. The decoder does not need them.</summary>
    public List<(int Tile, long Length)> TileLengths { get; } = [];

    /// <summary>Gets a value that tells whether something after the main header was invalid or missing.</summary>
    public bool IsDamaged { get; private set; }

    /// <summary>Reads the headers of a codestream.</summary>
    /// <param name="data">The codestream.</param>
    /// <param name="work">Pays for the tiles.</param>
    /// <returns>The headers, or <see langword="null"/> when the main header is invalid or needs extensions of part 2 or later of JPEG 2000.</returns>
    public static CodestreamHeader? Read(ReadOnlyMemory<byte> data, JpxWork work)
    {
        var header = new CodestreamHeader(work);
        var reader = new JpxReader(data);
        if (reader.Word() != (int)Marker.Start || reader.Word() != (int)Marker.Size || !header.ReadSize(Segment(reader)))
        {
            return null;
        }

        if (!header.ReadSegments(reader, header.Parameters, null, Marker.StartOfTile) || header.Parameters.Default is null)
        {
            return null;
        }

        header.SplitPackedHeaders();
        header.ReadTileParts(reader, data);
        return header;
    }

    /// <summary>Gets the coding style of a component in a tile, by the precedence of sections A.6.1 and A.6.2.</summary>
    /// <param name="tile">The tile, or <see langword="null"/> for the main header alone.</param>
    /// <param name="component">The index of the component.</param>
    /// <returns>The style.</returns>
    public JpxCodingStyle StyleOf(JpxTile? tile, int component)
    {
        return tile?.Parameters.Styles.GetValueOrDefault(component)
            ?? tile?.Parameters.Default?.Style
            ?? Parameters.Styles.GetValueOrDefault(component)
            ?? Parameters.Default!.Style;
    }

    /// <summary>Gets the quantization of a component in a tile.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="component">The index of the component.</param>
    /// <returns>The quantization, or <see langword="null"/> when the headers have none.</returns>
    public JpxQuantization? QuantizationOf(JpxTile tile, int component)
    {
        return tile.Parameters.Quantizations.GetValueOrDefault(component)
            ?? tile.Parameters.DefaultQuantization
            ?? Parameters.Quantizations.GetValueOrDefault(component)
            ?? Parameters.DefaultQuantization;
    }

    /// <summary>Gets the shift of the regions of interest of a component in a tile.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="component">The index of the component.</param>
    /// <returns>The shift; 0 without a region.</returns>
    public int RegionShiftOf(JpxTile tile, int component)
    {
        return tile.Parameters.RegionShifts.TryGetValue(component, out int shift) ? shift : Parameters.RegionShifts.GetValueOrDefault(component);
    }

    /// <summary>Gets the area of a tile on the reference grid (equations B-7 to B-10).</summary>
    /// <param name="index">The index of the tile.</param>
    /// <returns>The area.</returns>
    public JpxRectangle AreaOf(int index)
    {
        long left = FirstTile.X0 + (index % TilesWide * FirstTile.Width);
        long top = FirstTile.Y0 + (index / TilesWide * FirstTile.Height);
        return new JpxRectangle(
            Math.Max(left, Image.X0),
            Math.Max(top, Image.Y0),
            Math.Min(left + FirstTile.Width, Image.X1),
            Math.Min(top + FirstTile.Height, Image.Y1));
    }

    // The parameters of a marker segment, whose length counts itself.
    private static JpxReader Segment(JpxReader reader)
    {
        return new JpxReader(reader.Take(reader.Word() - 2L));
    }

    private bool ReadSize(JpxReader reader)
    {
        // The highest bit of the capabilities stands for the extensions of part 2.
        int capabilities = reader.Word();
        long right = reader.Long();
        long bottom = reader.Long();
        long left = reader.Long();
        long top = reader.Long();
        long tileWidth = reader.Long();
        long tileHeight = reader.Long();
        long tileLeft = reader.Long();
        long tileTop = reader.Long();
        int count = reader.Word();
        Image = new JpxRectangle(left, top, right, bottom);
        FirstTile = new JpxRectangle(tileLeft, tileTop, tileLeft + tileWidth, tileTop + tileHeight);
        if (reader.HasFailed
            || (capabilities & 0x8000) != 0
            || Image.IsEmpty
            || FirstTile.IsEmpty
            || tileLeft > left
            || tileTop > top
            || FirstTile.X1 <= left
            || FirstTile.Y1 <= top
            || count is 0 or > MaxComponents
            || reader.Remaining < count * 3)
        {
            return false;
        }

        long wide = JpxRectangle.Divide(right - tileLeft, tileWidth);
        long high = JpxRectangle.Divide(bottom - tileTop, tileHeight);
        if (wide > MaxTiles || high > MaxTiles || wide * high > MaxTiles)
        {
            return false;
        }

        TilesWide = (int)wide;
        TilesHigh = (int)high;
        var components = new JpxComponent[count];
        for (int i = 0; i < count; i++)
        {
            int depth = reader.Byte();
            components[i] = new JpxComponent((depth & 0x7F) + 1, (depth & 0x80) != 0, reader.Byte(), reader.Byte());
            if (components[i].StepX == 0 || components[i].StepY == 0)
            {
                return false;
            }
        }

        Components = components;
        return true;
    }

    // Reads the segments of a header up to a marker, which is consumed.
    private bool ReadSegments(JpxReader reader, JpxParameters parameters, JpxTile? tile, Marker end)
    {
        List<(int Index, ReadOnlyMemory<byte> Data)> packed = [];
        while (true)
        {
            var marker = (Marker)reader.Word();
            if (marker == end)
            {
                if (packed.Count > 0)
                {
                    tile!.PackedHeaders.Add(Concatenate(packed));
                }

                return true;
            }

            if (reader.HasFailed || (int)marker < 0xFF00)
            {
                return false;
            }

            if ((int)marker is >= 0xFF30 and <= 0xFF3F)
            {
                // Markers without parameters.
                continue;
            }

            JpxReader segment = Segment(reader);
            if (reader.HasFailed || !_work.Pay(JpxWork.ObjectPrice))
            {
                return false;
            }

            bool valid = marker switch
            {
                // High-throughput JPEG 2000 and other parts announce themselves here.
                Marker.Capabilities => false,
                Marker.CodingDefault => ReadDefault(segment, parameters),
                Marker.CodingComponent => ReadStyle(segment, parameters),
                Marker.QuantizationDefault => (parameters.DefaultQuantization = ReadQuantization(segment)) is not null,
                Marker.QuantizationComponent => ReadComponentQuantization(segment, parameters),
                Marker.Region => ReadRegion(segment, parameters),
                Marker.ProgressionChange => ReadVolumes(segment, parameters),
                _ => true,
            };
            if (!valid)
            {
                return false;
            }

            if (marker == Marker.PackedMain && tile is null)
            {
                _packedMain.Add((segment.Byte(), segment.Take(segment.Remaining)));
            }
            else if (marker == Marker.PackedTile && tile is not null)
            {
                packed.Add((segment.Byte(), segment.Take(segment.Remaining)));
            }
            else if (marker == Marker.TileLengths && tile is null)
            {
                ReadTileLengths(segment);
            }
            else if (marker == Marker.PacketLengths && tile is not null)
            {
                ReadPacketLengths(segment, tile);
            }
        }
    }

    private static bool ReadDefault(JpxReader reader, JpxParameters parameters)
    {
        int style = reader.Byte();
        int order = reader.Byte();
        int layers = reader.Word();
        int transform = reader.Byte();
        JpxCodingStyle? coding = ReadStyle(reader, (style & 1) != 0);
        if (coding is null || order > (int)JpxProgressionOrder.ComponentPositionResolutionLayer || layers == 0 || transform > 1)
        {
            return false;
        }

        parameters.Default = new JpxCodingDefault((JpxProgressionOrder)order, layers, transform == 1, coding);
        return true;
    }

    private bool ReadStyle(JpxReader reader, JpxParameters parameters)
    {
        int component = ReadComponent(reader);
        bool precincts = (reader.Byte() & 1) != 0;
        if (ReadStyle(reader, precincts) is not { } style)
        {
            return false;
        }

        parameters.Styles[component] = style;
        return true;
    }

    private static JpxCodingStyle? ReadStyle(JpxReader reader, bool hasPrecincts)
    {
        const int MaxBlockBits = 10;
        const int MaxBlockArea = 12;
        const int KnownStyles = 63;
        int levels = reader.Byte();
        int width = reader.Byte() + 2;
        int height = reader.Byte() + 2;
        int style = reader.Byte();
        int transform = reader.Byte();
        if (levels > MaxLevels || width > MaxBlockBits || height > MaxBlockBits || width + height > MaxBlockArea || style > KnownStyles || transform > 1)
        {
            return null;
        }

        byte[] precincts = hasPrecincts ? reader.Take(levels + 1).ToArray() : [];
        for (int i = 1; i < precincts.Length; i++)
        {
            // Only the lowest level can have precincts of one sample, because the others are split into sub-bands (section B.6).
            if ((precincts[i] & 15) == 0 || precincts[i] >> 4 == 0)
            {
                return null;
            }
        }

        return reader.HasFailed ? null : new JpxCodingStyle(levels, width, height, (JpxBlockStyle)style, transform == 1, precincts);
    }

    private static JpxQuantization? ReadQuantization(JpxReader reader)
    {
        int style = reader.Byte();
        int kind = style & 31;
        if (reader.HasFailed || kind > 2)
        {
            return null;
        }

        var steps = new (int, int)[kind == 0 ? reader.Remaining : kind == 1 ? 1 : reader.Remaining / 2];
        for (int i = 0; i < steps.Length; i++)
        {
            int value = kind == 0 ? reader.Byte() << 8 : reader.Word();
            steps[i] = (value >> 11, value & 0x7FF);
        }

        return reader.HasFailed || steps.Length == 0 ? null : new JpxQuantization(style >> 5, kind == 1, steps);
    }

    private bool ReadComponentQuantization(JpxReader reader, JpxParameters parameters)
    {
        int component = ReadComponent(reader);
        if (ReadQuantization(reader) is not { } quantization)
        {
            return false;
        }

        parameters.Quantizations[component] = quantization;
        return true;
    }

    private bool ReadRegion(JpxReader reader, JpxParameters parameters)
    {
        int component = ReadComponent(reader);
        int style = reader.Byte();
        int shift = reader.Byte();
        parameters.RegionShifts[component] = shift;
        return !reader.HasFailed && style == 0;
    }

    private bool ReadVolumes(JpxReader reader, JpxParameters parameters)
    {
        int size = Components.Count < 257 ? 7 : 9;
        for (int left = reader.Remaining / size; left > 0; left--)
        {
            int resolutionStart = reader.Byte();
            int componentStart = ReadComponent(reader);
            int layerEnd = reader.Word();
            int resolutionEnd = reader.Byte();
            int componentEnd = ReadComponent(reader);
            int order = reader.Byte();
            if (order > (int)JpxProgressionOrder.ComponentPositionResolutionLayer)
            {
                return false;
            }

            // 0 stands for 256 components, because 256 does not fit into a byte.
            componentEnd = componentEnd == 0 ? Components.Count : Math.Min(componentEnd, Components.Count);
            parameters.Volumes.Add(
                new JpxProgressionVolume(
                    resolutionStart,
                    componentStart,
                    layerEnd,
                    Math.Min(resolutionEnd, MaxLevels + 1),
                    componentEnd,
                    (JpxProgressionOrder)order));
        }

        return true;
    }

    private int ReadComponent(JpxReader reader)
    {
        return Components.Count < 257 ? reader.Byte() : reader.Word();
    }

    // Section A.7.1.
    private void ReadTileLengths(JpxReader reader)
    {
        _ = reader.Byte();
        int style = reader.Byte();
        int indexSize = (style >> 4) & 3;
        int lengthSize = (style & 0x40) != 0 ? 4 : 2;
        while (reader.Remaining >= indexSize + lengthSize)
        {
            int index = indexSize switch { 0 => TileLengths.Count, 1 => reader.Byte(), _ => reader.Word() };
            TileLengths.Add((index, lengthSize == 4 ? reader.Long() : reader.Word()));
        }
    }

    // Section A.7.3: seven bits in a byte, the highest bit for one that follows.
    private static void ReadPacketLengths(JpxReader reader, JpxTile tile)
    {
        _ = reader.Byte();
        long length = 0;
        while (reader.Remaining > 0)
        {
            int value = reader.Byte();
            length = ((length << 7) | (uint)(value & 0x7F)) & uint.MaxValue;
            if ((value & 0x80) == 0)
            {
                tile.PacketLengths.Add(length);
                length = 0;
            }
        }
    }

    private static ReadOnlyMemory<byte> Concatenate(List<(int Index, ReadOnlyMemory<byte> Data)> segments)
    {
        return segments.Count == 1 ? segments[0].Data : (byte[])[.. segments.OrderBy(static segment => segment.Index).SelectMany(static segment => segment.Data.ToArray())];
    }

    // Section A.7.4: the packet headers of each tile-part with their length in front, which may run over the ends of the segments.
    private void SplitPackedHeaders()
    {
        if (_packedMain.Count == 0)
        {
            return;
        }

        _packedParts = new Queue<ReadOnlyMemory<byte>>();
        var reader = new JpxReader(Concatenate(_packedMain));
        while (reader.Remaining > 0 && _work.Pay(JpxWork.ObjectPrice))
        {
            _packedParts.Enqueue(reader.Take(reader.Long()));
        }

        IsDamaged |= reader.HasFailed;
    }

    // The marker of the first tile-part is consumed.
    private void ReadTileParts(JpxReader reader, ReadOnlyMemory<byte> data)
    {
        while (true)
        {
            int start = reader.Position - 2;
            JpxReader segment = Segment(reader);
            int index = segment.Word();
            long length = segment.Long();
            _ = segment.Word();
            if (segment.HasFailed || index >= TilesWide * TilesHigh || !_work.Pay(JpxWork.ObjectPrice))
            {
                IsDamaged = true;
                return;
            }

            if (!_tiles.TryGetValue(index, out JpxTile? tile))
            {
                _tiles.Add(index, tile = new JpxTile(index));
            }

            if (!ReadSegments(reader, tile.Parameters, tile, Marker.StartOfData))
            {
                IsDamaged = true;
                return;
            }

            // A length of zero stands for everything up to the end of the codestream.
            long end = length == 0 ? data.Length : start + length;
            if (length == 0 && data.Length >= 2 && data.Span[^2] == 0xFF && data.Span[^1] == ((int)Marker.End & 0xFF))
            {
                end -= 2;
            }

            if (end < reader.Position || end > data.Length)
            {
                IsDamaged = true;
                end = data.Length;
            }

            tile.Parts.Add(reader.Take(end - reader.Position));
            if (_packedParts is not null)
            {
                tile.PackedHeaders.Add(_packedParts.TryDequeue(out ReadOnlyMemory<byte> headers) ? headers : default);
            }

            // An end that is missing after complete tiles does no harm.
            var marker = (Marker)reader.Word();
            if (marker != Marker.StartOfTile)
            {
                IsDamaged |= marker != Marker.End && !reader.HasFailed;
                return;
            }
        }
    }
}
