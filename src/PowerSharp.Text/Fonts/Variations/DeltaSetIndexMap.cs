// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts.Variations;

/// <summary>
/// A delta-set index map (OpenType 1.9.1, "OpenType Font Variations Common Table Formats", "DeltaSetIndexMap"; chapter 12 FR-LYT-332):
/// the outer and inner index into an <see cref="ItemVariationStore"/> of each item, such as a glyph of <c>HVAR</c> or an axis of
/// <c>avar</c> version 2.
/// </summary>
/// <remarks>
/// <para>
/// Format 0 has a 16-bit and format 1 a 32-bit entry count. Each entry is 1 to 4 bytes (<c>MAP_ENTRY_SIZE_MASK</c> 0x30 of
/// <c>entryFormat</c>, plus one); its low 1 to 16 bits (<c>INNER_INDEX_BIT_COUNT_MASK</c> 0x0F, plus one) are the inner index and the
/// bits above them the outer index. An item at or beyond the entry count uses the last entry; a map without entries maps every item to
/// no variation. The default value is the missing map, which <see cref="Map"/> treats as the identity of the tables that allow it:
/// outer index 0 and the item as the inner index.
/// </para>
/// <para>The map keeps the bytes of its table, checked when it is made; it is immutable and thread-safe.</para>
/// </remarks>
internal readonly struct DeltaSetIndexMap
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _entries;
    private readonly long _count;
    private readonly int _entrySize;
    private readonly int _innerBits;

    private DeltaSetIndexMap(ReadOnlyMemory<byte> data, int entries, long count, int entrySize, int innerBits)
    {
        _data = data;
        _entries = entries;
        _count = count;
        _entrySize = entrySize;
        _innerBits = innerBits;
    }

    /// <summary>Gets a value indicating whether the map was read from a table; the default value is the missing map.</summary>
    public bool IsPresent => _entrySize != 0;

    /// <summary>Reads a map.</summary>
    /// <param name="data">The bytes of the table that holds the map; the map keeps them.</param>
    /// <param name="position">The position of the map from the start of <paramref name="data"/>.</param>
    /// <param name="map">The map; the missing map when the result is <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the header is format 0 or 1 and every entry fits in the table.</returns>
    public static bool TryParse(ReadOnlyMemory<byte> data, long position, out DeltaSetIndexMap map)
    {
        map = default;
        var reader = new FontDataReader(data.Span);
        if (!reader.Seek(position))
        {
            return false;
        }

        int format = reader.ReadByte();
        int entryFormat = reader.ReadByte();
        long count = format switch
        {
            0 => reader.ReadUInt16(),
            1 => reader.ReadUInt32(),
            _ => -1,
        };

        int entrySize = ((entryFormat >> 4) & 3) + 1;
        int innerBits = (entryFormat & 0x0F) + 1;
        if (reader.IsFaulted || count < 0 || !reader.CheckCount(count, entrySize))
        {
            return false;
        }

        map = new DeltaSetIndexMap(data, reader.Position, count, entrySize, innerBits);
        return true;
    }

    /// <summary>Maps an item to its delta set.</summary>
    /// <param name="index">The item, such as a glyph ID or an axis index; not negative.</param>
    /// <returns>
    /// The outer and inner index: the entry of the item, the last entry for an item at or beyond the entry count, no variation
    /// (<see cref="ItemVariationStore.NoVariation"/> twice) for a map without entries, and outer index 0 with the item as the inner index
    /// for the missing map.
    /// </returns>
    public (int Outer, int Inner) Map(int index)
    {
        if (_entrySize == 0)
        {
            return (0, index);
        }

        if (_count == 0)
        {
            return (ItemVariationStore.NoVariation, ItemVariationStore.NoVariation);
        }

        long entry = Math.Clamp(index, 0, _count - 1);
        ReadOnlySpan<byte> data = _data.Span;
        long position = _entries + (entry * _entrySize);
        uint value = 0;
        for (int i = 0; i < _entrySize; i++)
        {
            value = (value << 8) | data[(int)(position + i)];
        }

        uint mask = (1u << _innerBits) - 1;
        return ((int)(value >> _innerBits), (int)(value & mask));
    }
}
