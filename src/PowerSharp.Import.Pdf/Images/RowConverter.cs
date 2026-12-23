// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Color;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>Turns the rows of an image into 8-bit sRGB through its <c>/Decode</c> array and its color space (spec 31 FR-IMP-160).</summary>
/// <remarks>One component goes through a table, RGB through a table for each channel or the ICC transform, and everything else pixel by pixel with a small cache.</remarks>
internal sealed class RowConverter
{
    // A power of two. Neighboring pixels repeat, so a small direct-mapped cache is enough.
    private const int CacheSize = 4096;

    private readonly PdfColorSpace _space;
    private readonly int _width;
    private readonly int _stride;
    private readonly int _bits;
    private readonly int _components;
    private readonly double[] _low;
    private readonly double[] _scale;
    private readonly bool _isDefaultDecode;
    private readonly byte[] _bytes;
    private readonly ushort[] _words;
    private readonly PdfRgb[]? _table;
    private readonly byte[]? _channels;
    private readonly ulong[]? _cachedKeys;
    private readonly PdfRgb[]? _cachedColors;

    /// <summary>Initializes a converter.</summary>
    /// <param name="space">The color space.</param>
    /// <param name="width">The pixels of a row.</param>
    /// <param name="stride">The components that the data has for each pixel; those after the ones of the space are left out.</param>
    /// <param name="bits">The bits of a component.</param>
    /// <param name="decode">The <c>/Decode</c> array, or <see langword="null"/> for the default.</param>
    public RowConverter(PdfColorSpace space, int width, int stride, int bits, double[]? decode)
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, space.Components);
        _space = space;
        _width = width;
        _stride = stride;
        _bits = bits;
        _components = space.Components;
        double highest = (1 << bits) - 1;
        _low = new double[_components];
        _scale = new double[_components];
        _isDefaultDecode = true;
        for (int i = 0; i < _components; i++)
        {
            (double low, double high) = space.Kind == PdfColorSpaceKind.Indexed ? (0, highest) : space.RangeOf(i);
            if (decode is not null)
            {
                _isDefaultDecode &= decode[2 * i] == low && decode[(2 * i) + 1] == high;
                (low, high) = (decode[2 * i], decode[(2 * i) + 1]);
            }

            _low[i] = low;
            _scale[i] = (high - low) / highest;
        }

        int samples = checked(width * stride);
        _bytes = bits == 16 ? [] : new byte[samples];
        _words = bits == 16 ? new ushort[samples] : [];
        if (bits <= 8 && _components == 1)
        {
            _table = new PdfRgb[1 << bits];
            for (int i = 0; i < _table.Length; i++)
            {
                _table[i] = Convert([(ushort)i]);
            }
        }
        else if (bits <= 8 && IsRgb(space))
        {
            _channels = new byte[3 << bits];
            for (int c = 0; c < 3; c++)
            {
                for (int i = 0; i < 1 << bits; i++)
                {
                    double value = _low[c] + (i * _scale[c]);
                    _channels[(c << bits) + i] = PdfRgb.From(value, 0, 0).R;
                }
            }
        }
        else if (_components * bits <= 64)
        {
            _cachedKeys = new ulong[CacheSize];
            _cachedColors = new PdfRgb[CacheSize];
            Array.Fill(_cachedKeys, ulong.MaxValue);
        }
    }

    /// <summary>Gets the samples of the last row as they are stored, for a color-key mask.</summary>
    /// <param name="index">The index of the sample.</param>
    /// <returns>The sample.</returns>
    public int Sample(int index)
    {
        return _bits == 16 ? _words[index] : _bytes[index];
    }

    /// <summary>Converts a row.</summary>
    /// <param name="row">The packed row; missing samples are 0.</param>
    /// <param name="rgb">Receives three bytes for each pixel.</param>
    public void Convert(ReadOnlySpan<byte> row, Span<byte> rgb)
    {
        if (_bits == 16)
        {
            SampleReader.Unpack16(row, _words);
        }
        else
        {
            SampleReader.Unpack(row, _bits, _bytes);
        }

        if (_table is not null)
        {
            ConvertByTable(rgb);
        }
        else if (_channels is not null)
        {
            ConvertByChannel(rgb);
        }
        else if (_bits == 8 && _stride == 3 && _isDefaultDecode && _space is IccBasedSpace { Transform: { } transform, Components: 3 })
        {
            transform.ConvertPixels(_bytes, PixelFormat.Rgb24, rgb, PixelFormat.Rgb24, _width);
        }
        else
        {
            ConvertByPixel(rgb);
        }
    }

    private static bool IsRgb(PdfColorSpace space)
    {
        return space is DeviceRgbSpace or IccBasedSpace { Components: 3, IsDeviceEquivalent: true };
    }

    private void ConvertByTable(Span<byte> rgb)
    {
        for (int x = 0; x < _width; x++)
        {
            Store(_table![_bytes[x * _stride]], rgb, x);
        }
    }

    private void ConvertByChannel(Span<byte> rgb)
    {
        if (_bits == 8 && _stride == 3 && _isDefaultDecode)
        {
            _bytes.CopyTo(rgb);
            return;
        }

        for (int x = 0; x < _width; x++)
        {
            for (int c = 0; c < 3; c++)
            {
                rgb[(3 * x) + c] = _channels![(c << _bits) + _bytes[(x * _stride) + c]];
            }
        }
    }

    private void ConvertByPixel(Span<byte> rgb)
    {
        Span<ushort> pixel = stackalloc ushort[_components];
        for (int x = 0; x < _width; x++)
        {
            ulong key = 0;
            for (int c = 0; c < pixel.Length; c++)
            {
                pixel[c] = (ushort)Sample((x * _stride) + c);
                key = (key << _bits) | pixel[c];
            }

            if (_cachedKeys is null || key == ulong.MaxValue)
            {
                // The key that marks an empty entry is not cached.
                Store(Convert(pixel), rgb, x);
                continue;
            }

            int slot = (int)((key * 0x9E3779B97F4A7C15) >> 52);
            if (_cachedKeys[slot] != key)
            {
                _cachedKeys[slot] = key;
                _cachedColors![slot] = Convert(pixel);
            }

            Store(_cachedColors![slot], rgb, x);
        }
    }

    private PdfRgb Convert(ReadOnlySpan<ushort> samples)
    {
        Span<double> color = stackalloc double[PdfColorSpace.MaxComponents];
        color = color[.._components];
        for (int c = 0; c < color.Length; c++)
        {
            color[c] = _low[c] + (samples[c] * _scale[c]);
        }

        _space.Clamp(color);
        return _space.ToRgb(color);
    }

    private static void Store(PdfRgb color, Span<byte> rgb, int x)
    {
        rgb[3 * x] = color.R;
        rgb[(3 * x) + 1] = color.G;
        rgb[(3 * x) + 2] = color.B;
    }
}
