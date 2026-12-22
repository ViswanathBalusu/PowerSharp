// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>How a texel index outside its range is brought back into it.</summary>
internal enum TexelAddressMode
{
    /// <summary>The edge texels repeat (<c>DrawImage</c>).</summary>
    Clamp,

    /// <summary>The range repeats (image paints).</summary>
    Wrap,

    /// <summary>The range repeats, every other time reversed (image paints).</summary>
    Mirror,
}

/// <summary>The addressing of one axis of an image: a range of texels and the rule for indices outside it (FR-RAS-174, T25.04.02).</summary>
/// <param name="First">The first texel of the range.</param>
/// <param name="Last">The last texel of the range, at least <paramref name="First"/>.</param>
/// <param name="Mode">The rule.</param>
internal readonly record struct TexelAddressing(int First, int Last, TexelAddressMode Mode)
{
    /// <summary>Brings an index into the range.</summary>
    /// <param name="index">Any texel index.</param>
    /// <returns>An index in [<see cref="First"/>, <see cref="Last"/>].</returns>
    internal int Resolve(int index)
    {
        if (index >= First && index <= Last)
        {
            return index;
        }

        if (Mode == TexelAddressMode.Clamp)
        {
            return index < First ? First : Last;
        }

        long count = (long)Last - First + 1;
        long period = Mode == TexelAddressMode.Mirror ? count * 2 : count;
        long offset = ((long)index - First) % period;
        if (offset < 0)
        {
            offset += period;
        }

        if (offset >= count)
        {
            offset = period - 1 - offset;
        }

        return (int)(First + offset);
    }
}

/// <summary>Premultiplied RGBA8 texels with the addressing of both axes.</summary>
internal readonly ref struct TexelGrid
{
    private readonly ReadOnlySpan<byte> _pixels;
    private readonly int _stride;

    internal TexelGrid(ReadOnlySpan<byte> pixels, int stride, TexelAddressing columns, TexelAddressing rows)
    {
        _pixels = pixels;
        _stride = stride;
        Columns = columns;
        Rows = rows;
    }

    internal TexelAddressing Columns { get; }

    internal TexelAddressing Rows { get; }

    /// <summary>Gets the four bytes of the texel at an index of any value, addressed by the rules of both axes.</summary>
    internal ReadOnlySpan<byte> Texel(int column, int row)
    {
        return _pixels.Slice((Rows.Resolve(row) * _stride) + (Columns.Resolve(column) * 4), 4);
    }
}
