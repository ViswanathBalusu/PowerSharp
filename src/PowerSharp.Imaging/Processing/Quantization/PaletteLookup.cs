// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Threading;
using PowerSharp.Imaging.Processing.Dithering;

namespace PowerSharp.Imaging.Processing.Quantization;

/// <summary>
/// Finds the nearest palette entry by squared RGB distance, ties to the lower index, and writes the indices of an image (spec 14
/// section 6.11.3). Entries of alpha 0 are for transparent pixels and for them only, as long as the palette has entries of both kinds.
/// </summary>
internal sealed class PaletteLookup
{
    private const int CacheBits = 16;

    private readonly byte[] _palette;
    private readonly bool _alphaBreaksTies;

    // A direct-mapped cache from colour to index; an empty slot has index -1.
    private readonly uint[] _keys = new uint[1 << CacheBits];
    private readonly short[] _values = new short[1 << CacheBits];

    /// <summary>Initializes a new instance.</summary>
    /// <param name="palette">The palette, four bytes per entry (R, G, B, A).</param>
    /// <param name="alphaBreaksTies">Whether entries of the same RGB distance are told apart by alpha before the index.</param>
    internal PaletteLookup(byte[] palette, bool alphaBreaksTies)
    {
        _palette = palette;
        _alphaBreaksTies = alphaBreaksTies;
        Array.Fill(_values, (short)-1);
    }

    /// <summary>Gets the palette.</summary>
    internal ReadOnlySpan<byte> Palette => _palette;

    /// <summary>Returns the entry of a colour packed as R, G, B, A from the most significant byte.</summary>
    internal int Find(uint colour)
    {
        int slot = (int)((colour * 2654435761u) >> (32 - CacheBits));
        if (_values[slot] < 0 || _keys[slot] != colour)
        {
            _keys[slot] = colour;
            _values[slot] = (short)Nearest(colour);
        }

        return _values[slot];
    }

    /// <summary>Writes the indices of an image into an image of <see cref="PixelFormat.Indexed8"/> of the same size.</summary>
    /// <param name="source">The image.</param>
    /// <param name="row">A scratch buffer of four bytes per pixel of a row.</param>
    /// <param name="alphaThreshold">The alpha from which a pixel is opaque, or <see langword="null"/>.</param>
    /// <param name="ignoreAlpha">Whether every pixel counts as opaque, for a palette that cannot express transparency.</param>
    /// <param name="dither">The dithering.</param>
    /// <param name="indices">Receives the indices.</param>
    /// <param name="cancellationToken">The token that stops the work, checked once per row.</param>
    internal void Map(RasterImage source, byte[] row, byte? alphaThreshold, bool ignoreAlpha, DitherKind dither, RasterImage indices, CancellationToken cancellationToken)
    {
        FloydSteinberg? diffusion = dither == DitherKind.FloydSteinberg ? new FloydSteinberg(source.Width) : null;
        int levels = dither == DitherKind.Bayer8x8 ? BayerDither.Levels(_palette) : 0;
        for (int y = 0; y < source.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Span<byte> rgba = PixelRows.Load(source, y, row, alphaThreshold, ignoreAlpha);
            Span<byte> output = indices.GetRowSpan(y);
            if (diffusion is not null)
            {
                diffusion.MapRow(rgba, output, this);
                continue;
            }

            if (levels > 0)
            {
                BayerDither.Apply(rgba, y, levels);
            }

            for (int x = 0; x < output.Length; x++)
            {
                output[x] = (byte)Find(BinaryPrimitives.ReadUInt32BigEndian(rgba[(x * 4)..]));
            }
        }
    }

    private int Nearest(uint colour)
    {
        int r = (int)(colour >> 24);
        int g = (int)((colour >> 16) & 255);
        int b = (int)((colour >> 8) & 255);
        int a = (int)(colour & 255);
        int best = -1;
        int any = 0;
        long bestDistance = long.MaxValue;
        long anyDistance = long.MaxValue;
        for (int i = 0; i * 4 < _palette.Length; i++)
        {
            int entry = i * 4;
            int dr = r - _palette[entry];
            int dg = g - _palette[entry + 1];
            int db = b - _palette[entry + 2];
            int da = _alphaBreaksTies ? a - _palette[entry + 3] : 0;
            long distance = (((long)(dr * dr) + (dg * dg) + (db * db)) << 17) + (da * da);
            if (distance < anyDistance)
            {
                (any, anyDistance) = (i, distance);
            }

            if ((_palette[entry + 3] == 0) == (a == 0) && distance < bestDistance)
            {
                (best, bestDistance) = (i, distance);
            }
        }

        return best < 0 ? any : best;
    }
}
