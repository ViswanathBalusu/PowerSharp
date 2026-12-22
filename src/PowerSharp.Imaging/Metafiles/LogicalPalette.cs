// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// A logical palette (FR-IMG-405). Entries are four bytes: red, green, blue and flags. That is the order of the PaletteEntry of
/// [MS-WMF] section 2.2.2.13; [MS-EMF] section 2.2.18 draws the same four bytes the other way round, and files written by GDI have
/// the order of [MS-WMF]. A palette is immutable: a record that changes one replaces it.
/// </summary>
internal sealed class LogicalPalette
{
    /// <summary>The most entries of a palette ([MS-EMF] section 2.3.8.4).</summary>
    internal const int MaxEntries = 1024;

    // The 20 colors of the default palette of Windows, as 0xBBGGRR.
    private static readonly uint[] s_default =
    [
        0x000000, 0x000080, 0x008000, 0x008080, 0x800000, 0x800080, 0x808000, 0xC0C0C0, 0xC0DCC0, 0xF0CAA6,
        0xF0FBFF, 0xA4A0A0, 0x808080, 0x0000FF, 0x00FF00, 0x00FFFF, 0xFF0000, 0xFF00FF, 0xFFFF00, 0xFFFFFF,
    ];

    private readonly uint[] _colors;

    private LogicalPalette(uint[] colors)
    {
        _colors = colors;
    }

    internal static LogicalPalette Default { get; } = new(s_default);

    internal int Count => _colors.Length;

    /// <summary>Gets the color of an index as 0xBBGGRR; an index outside gives black.</summary>
    internal uint this[int index] => (uint)index < (uint)_colors.Length ? _colors[index] : 0;

    /// <summary>Reads the entries of a palette.</summary>
    internal static LogicalPalette? Read(ReadOnlySpan<byte> entries, int count)
    {
        if (count is < 0 or > MaxEntries || count * 4 > entries.Length)
        {
            return null;
        }

        uint[] colors = new uint[count];
        for (int i = 0; i < count; i++)
        {
            colors[i] = BinaryPrimitives.ReadUInt32LittleEndian(entries[(i * 4)..]) & 0xFFFFFF;
        }

        return new LogicalPalette(colors);
    }

    /// <summary>Gets the palette with some entries replaced; entries outside the palette are left out.</summary>
    internal LogicalPalette With(int start, LogicalPalette entries)
    {
        uint[] colors = [.. _colors];
        for (int i = 0; i < entries.Count; i++)
        {
            if ((uint)(start + i) < (uint)colors.Length)
            {
                colors[start + i] = entries[i];
            }
        }

        return new LogicalPalette(colors);
    }

    /// <summary>Gets the palette with another number of entries; new ones are black.</summary>
    internal LogicalPalette? Resize(uint count)
    {
        if (count is 0 or > MaxEntries)
        {
            return null;
        }

        uint[] colors = new uint[count];
        _colors.AsSpan(0, Math.Min(_colors.Length, colors.Length)).CopyTo(colors);
        return new LogicalPalette(colors);
    }

    /// <summary>Resolves a color reference: red, green and blue, or an index of this palette when the high byte is 1.</summary>
    internal uint Resolve(uint colorRef)
    {
        return colorRef >> 24 == 1 ? this[(int)(colorRef & 0xFFFF)] : colorRef & 0xFFFFFF;
    }
}
