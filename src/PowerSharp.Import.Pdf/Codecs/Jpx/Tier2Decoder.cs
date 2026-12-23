// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>Reads the bits of packet headers, with the bit that is stuffed after 0xFF (ITU-T T.800 section B.10.1).</summary>
/// <param name="data">The bytes; the header begins at <see cref="Position"/>.</param>
internal sealed class PacketBitReader(ReadOnlyMemory<byte> data)
{
    private int _bits;
    private int _count;

    /// <summary>Gets the index of the next byte.</summary>
    public int Position { get; private set; }

    /// <summary>Gets the number of bytes that are left.</summary>
    public int Remaining => data.Length - Position;

    /// <summary>Gets a value that tells whether a bit past the end was read.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Reads a bit.</summary>
    /// <returns>0 or 1; 0 past the end.</returns>
    public int Bit()
    {
        if (_count == 0)
        {
            if (Position >= data.Length)
            {
                HasFailed = true;
                return 0;
            }

            _count = _bits == 0xFF ? 7 : 8;
            _bits = data.Span[Position++];
        }

        _count--;
        return (_bits >> _count) & 1;
    }

    /// <summary>Reads a number.</summary>
    /// <param name="count">The number of bits, at most 31.</param>
    /// <returns>The number.</returns>
    public int Bits(int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
        {
            value = (value << 1) | Bit();
        }

        return value;
    }

    /// <summary>Ends a header: goes to the next byte, which follows a stuffed one when the last is 0xFF.</summary>
    public void Align()
    {
        if (_bits == 0xFF)
        {
            Position = Math.Min(Position + 1, data.Length);
        }

        _bits = 0;
        _count = 0;
    }

    /// <summary>Skips a marker and its parameters when it is the next thing.</summary>
    /// <param name="marker">The marker.</param>
    /// <param name="length">The number of bytes with the marker.</param>
    public void Skip(int marker, int length)
    {
        if (Remaining >= 2 && data.Span[Position] == marker >> 8 && data.Span[Position + 1] == (marker & 0xFF))
        {
            Position = Math.Min(Position + length, data.Length);
        }
    }

    /// <summary>Takes bytes.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes; fewer when the data ends earlier.</returns>
    public ReadOnlyMemory<byte> Take(int count)
    {
        ReadOnlyMemory<byte> bytes = data.Slice(Position, Math.Min(count, Remaining));
        Position += bytes.Length;
        return bytes;
    }
}

/// <summary>A tag tree (ITU-T T.800 section B.10.2): numbers of a grid that are read bit by bit, as far as a question needs them.</summary>
internal sealed class TagTree
{
    private readonly (int Offset, int Width)[] _levels;
    private readonly int[] _values;
    private readonly bool[] _known;

    /// <summary>Initializes a tree.</summary>
    /// <param name="width">The number of numbers in a row.</param>
    /// <param name="height">The number of rows.</param>
    public TagTree(int width, int height)
    {
        List<(int, int)> levels = [];
        int count = 0;
        if (width > 0 && height > 0)
        {
            while (true)
            {
                levels.Add((count, width));
                count += width * height;
                if (width == 1 && height == 1)
                {
                    break;
                }

                width = (width + 1) / 2;
                height = (height + 1) / 2;
            }
        }

        _levels = [.. levels];
        _values = new int[count];
        _known = new bool[count];
    }

    /// <summary>Reads as much as tells whether a number is below a threshold.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="x">The column of the number.</param>
    /// <param name="y">The row of the number.</param>
    /// <param name="threshold">The threshold.</param>
    /// <returns>The number, or <see langword="null"/> when it is the threshold or above.</returns>
    public int? Decode(PacketBitReader reader, int x, int y, int threshold)
    {
        int minimum = 0;
        for (int level = _levels.Length - 1; level >= 0; level--)
        {
            (int offset, int width) = _levels[level];
            int node = offset + ((y >> level) * width) + (x >> level);
            int value = Math.Max(_values[node], minimum);
            while (value < threshold && !_known[node])
            {
                if (reader.Bit() != 0)
                {
                    _known[node] = true;
                }
                else
                {
                    value++;
                }
            }

            _values[node] = value;
            if (!_known[node] || value >= threshold)
            {
                return null;
            }

            minimum = value;
        }

        return minimum;
    }
}

/// <summary>
/// Reads the packets of a tile (ITU-T T.800 sections B.9 and B.10): which code-blocks they have data of, how many coding passes, and where the bytes are. The
/// data is not copied.
/// </summary>
internal sealed class Tier2Decoder
{
    private const int StartOfPacket = 0xFF91;
    private const int StartOfPacketLength = 6;
    private const int EndOfHeader = 0xFF92;

    private readonly TileLayout _layout;
    private readonly JpxTile _tile;
    private readonly JpxWork _work;
    private readonly List<(JpxCodeBlock Block, JpxBlockStyle Style, int Passes, int Length)> _contributions = [];
    private int _part = -1;
    private bool _hasEnded;
    private PacketBitReader _body = new(default);
    private PacketBitReader _headers = new(default);

    private Tier2Decoder(TileLayout layout, JpxTile tile, JpxWork work)
    {
        _layout = layout;
        _tile = tile;
        _work = work;
    }

    /// <summary>Reads the packets of a tile into its code-blocks.</summary>
    /// <param name="layout">The partition of the tile.</param>
    /// <param name="tile">The data.</param>
    /// <param name="volumes">The order of the packets.</param>
    /// <param name="reduction">The number of resolution levels that are not decoded; their data is skipped.</param>
    /// <param name="work">Pays for the packets.</param>
    /// <returns><see langword="false"/> when a packet is invalid or incomplete, or the budget is used up.</returns>
    public static bool Read(TileLayout layout, JpxTile tile, IReadOnlyList<JpxProgressionVolume> volumes, int reduction, JpxWork work)
    {
        var decoder = new Tier2Decoder(layout, tile, work);
        foreach (JpxProgressionVolume volume in Progression.Needed(layout, volumes, reduction))
        {
            if (!Progression.Visit(layout, volume, work, (component, resolution, precinct, layer) =>
                decoder.ReadPacket(component, resolution, precinct, layer, keep: resolution.Index <= component.Target(reduction))))
            {
                return decoder._hasEnded;
            }
        }

        return true;
    }

    private bool ReadPacket(JpxTileComponent component, JpxResolution resolution, long index, int layer, bool keep)
    {
        if (resolution.Precinct(index, _work) is not { } precinct)
        {
            return false;
        }

        if (layer < precinct.Layers)
        {
            // An earlier volume had this packet (section B.12.2).
            return true;
        }

        while (_headers.Remaining == 0)
        {
            // A tile-part has whole packets, and the last packets of a tile may be missing (section B.11).
            if (++_part >= _tile.Parts.Count)
            {
                _hasEnded = true;
                return false;
            }

            _body = new PacketBitReader(_tile.Parts[_part]);
            _headers = _part < _tile.PackedHeaders.Count ? new PacketBitReader(_tile.PackedHeaders[_part]) : _body;
        }

        precinct.Layers = layer + 1;
        _body.Skip(StartOfPacket, StartOfPacketLength);
        _contributions.Clear();
        if (_headers.Bit() != 0)
        {
            foreach (JpxPrecinctBand band in precinct.Bands)
            {
                if (!_work.Pay(band.Blocks.Length))
                {
                    return false;
                }

                for (int i = 0; i < band.Blocks.Length; i++)
                {
                    if (!ReadBlock(band, i, layer, component.Style.Style))
                    {
                        return false;
                    }
                }
            }
        }

        bool complete = !_headers.HasFailed;
        _headers.Align();
        _headers.Skip(EndOfHeader, 2);
        if (!complete)
        {
            return false;
        }

        foreach ((JpxCodeBlock block, JpxBlockStyle style, int passes, int length) in _contributions)
        {
            ReadOnlyMemory<byte> bytes = _body.Take(length);
            complete &= bytes.Length == length;
            if (keep)
            {
                Add(block, style, passes, bytes, bytes.Length < length);
            }

            block.Passes += passes;
        }

        return complete;
    }

    private bool ReadBlock(JpxPrecinctBand band, int index, int layer, JpxBlockStyle style)
    {
        // More bit-planes than a sub-band can have, and more bits than a length in a file of two gibibytes needs.
        const int MaxZeroPlanes = 74;
        const int MaxLengthBits = 31;
        JpxCodeBlock block = band.Blocks[index];
        int x = index % band.Width;
        int y = index / band.Width;
        if (block.IsIncluded)
        {
            if (_headers.Bit() == 0)
            {
                return true;
            }
        }
        else
        {
            if (band.Inclusion.Decode(_headers, x, y, layer + 1) is null)
            {
                return !_headers.HasFailed;
            }

            int? planes = null;
            for (int threshold = 1; threshold <= MaxZeroPlanes && planes is null; threshold++)
            {
                planes = band.ZeroPlanes.Decode(_headers, x, y, threshold);
            }

            if (planes is null)
            {
                return false;
            }

            block.IsIncluded = true;
            block.ZeroPlanes = planes.Value;
        }

        int passes = ReadPasses();
        while (_headers.Bit() != 0)
        {
            block.LengthBits++;
        }

        // Section B.10.7.2: a length for each codeword segment that the passes belong to.
        int first = block.Passes;
        while (passes > 0)
        {
            int run = Math.Min(passes, RunLength(first, style));
            int bits = block.LengthBits + BitOperations.Log2((uint)run);
            if (bits > MaxLengthBits || _headers.HasFailed)
            {
                return false;
            }

            _contributions.Add((block, style, run, _headers.Bits(bits)));
            first += run;
            passes -= run;
        }

        return true;
    }

    // Table B.4.
    private int ReadPasses()
    {
        if (_headers.Bit() == 0)
        {
            return 1;
        }

        if (_headers.Bit() == 0)
        {
            return 2;
        }

        int value = _headers.Bits(2);
        if (value < 3)
        {
            return 3 + value;
        }

        value = _headers.Bits(5);
        return value < 31 ? 6 + value : 37 + _headers.Bits(7);
    }

    private static void Add(JpxCodeBlock block, JpxBlockStyle style, int passes, ReadOnlyMemory<byte> bytes, bool truncated)
    {
        if (block.Passes == 0 || EndsBefore(block.Passes, style))
        {
            block.Segments.Add(new JpxCodewordSegment());
        }

        JpxCodewordSegment segment = block.Segments[^1];
        segment.Passes += passes;
        segment.IsTruncated |= truncated;
        if (!bytes.IsEmpty)
        {
            segment.Chunks.Add(bytes);
        }
    }

    // The passes are numbered from the first cleanup pass on, which is 0. With bypass the coder is terminated after pass 9, the fourth cleanup pass, and then
    // after each pair of raw passes and after each cleanup pass (table D.9).
    private static int RunLength(int pass, JpxBlockStyle style)
    {
        return (style & JpxBlockStyle.TerminateAll) != 0 ? 1
            : (style & JpxBlockStyle.Bypass) == 0 ? int.MaxValue
            : pass < Tier1Decoder.FirstRawPass ? Tier1Decoder.FirstRawPass - pass
            : (pass - Tier1Decoder.FirstRawPass) % 3 == 0 ? 2
            : 1;
    }

    private static bool EndsBefore(int pass, JpxBlockStyle style)
    {
        return RunLength(pass - 1, style) == 1;
    }
}
