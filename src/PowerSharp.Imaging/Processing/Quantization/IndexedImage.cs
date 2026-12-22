// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

/// <summary>
/// An image reduced to a palette of at most 256 colours: one palette index per pixel and the colours of the indices (spec 14 section
/// 6.11.3).
/// </summary>
public sealed class IndexedImage : IDisposable
{
    private readonly byte[] _palette;

    internal IndexedImage(RasterImage indices, byte[] palette)
    {
        Indices = indices;
        _palette = palette;
    }

    /// <summary>Gets the indices, one byte per pixel, in an image of <see cref="PixelFormat.Indexed8"/> that has the size and resolution of the source.</summary>
    public RasterImage Indices { get; }

    /// <summary>Gets the number of palette entries, from 1 to 256.</summary>
    public int PaletteCount => _palette.Length / 4;

    /// <summary>Gets the palette, four bytes per entry (<c>R, G, B, A</c>, straight alpha), which is the form that <see cref="Processing.AlphaFlatten"/> and the converters read.</summary>
    public ReadOnlyMemory<byte> Palette => _palette;

    /// <summary>Gets one palette entry.</summary>
    /// <param name="index">The entry, from 0 to <see cref="PaletteCount"/> minus 1.</param>
    /// <returns>The colour of the entry, with straight alpha.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an entry of the palette.</exception>
    public Rgba32 GetColor(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PaletteCount);
        ReadOnlySpan<byte> entry = _palette.AsSpan(index * 4, 4);
        return new Rgba32(entry[0], entry[1], entry[2], entry[3]);
    }

    /// <summary>Returns the buffer of <see cref="Indices"/>.</summary>
    public void Dispose()
    {
        Indices.Dispose();
    }
}
