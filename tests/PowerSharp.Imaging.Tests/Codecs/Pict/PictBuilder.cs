// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Imaging.Tests.Codecs.Pict;

/// <summary>Writes version 2 pictures of QuickDraw for the tests, opcode by opcode.</summary>
internal sealed class PictBuilder
{
    private readonly List<byte> _bytes = [];
    private readonly int _versionOffset;

    /// <summary>Starts a picture with a frame and the version.</summary>
    internal PictBuilder(int width, int height, int left = 0, int top = 0, int prefix = 0, bool hasSize = true, (int Left, int Top, int Right, int Bottom)? source = null)
    {
        _bytes.AddRange(new byte[prefix]);
        if (hasSize)
        {
            _ = Words(0);
        }

        _ = Words(top, left, top + height, left + width);
        _versionOffset = _bytes.Count;
        _ = Words(0x0011, 0x02FF, 0x0C00);
        _ = source is { } s ? Words(-2, 0).Longs(144 << 16, 144 << 16).Words(s.Top, s.Left, s.Bottom, s.Right).Longs(0) : Longs(-1, 0, 0, 0, 0, 0);
    }

    /// <summary>Gets the offset of the next opcode.</summary>
    internal int Length => _bytes.Count;

    internal int VersionOffset => _versionOffset;

    internal PictBuilder Words(params ReadOnlySpan<int> values)
    {
        Span<byte> word = stackalloc byte[2];
        foreach (int value in values)
        {
            BinaryPrimitives.WriteUInt16BigEndian(word, (ushort)value);
            _bytes.AddRange(word);
        }

        return this;
    }

    internal PictBuilder Longs(params ReadOnlySpan<int> values)
    {
        foreach (int value in values)
        {
            _ = Words(value >> 16, value);
        }

        return this;
    }

    internal PictBuilder Bytes(params ReadOnlySpan<byte> values)
    {
        _bytes.AddRange(values);
        return this;
    }

    /// <summary>Starts an opcode at an even offset.</summary>
    internal PictBuilder Op(int opcode, params ReadOnlySpan<int> words)
    {
        if ((_bytes.Count & 1) != 0)
        {
            _bytes.Add(0);
        }

        return Words(opcode).Words(words);
    }

    /// <summary>Writes an opcode with a rectangle, which is given as left, top, right and bottom.</summary>
    internal PictBuilder Rect(int opcode, int left, int top, int right, int bottom)
    {
        return Op(opcode, top, left, bottom, right);
    }

    internal PictBuilder Foreground(int rgb)
    {
        return Op(0x1A, Component(rgb >> 16), Component(rgb >> 8), Component(rgb));
    }

    internal PictBuilder Background(int rgb)
    {
        return Op(0x1B, Component(rgb >> 16), Component(rgb >> 8), Component(rgb));
    }

    internal PictBuilder Text(int opcode, string text, params ReadOnlySpan<int> words)
    {
        _ = Op(opcode, words);
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        return Bytes((byte)bytes.Length).Bytes(bytes);
    }

    /// <summary>Writes the header of a pixel map after its opcode, without its color table.</summary>
    internal PictBuilder PixelMap(int width, int height, int rowBytes, int depth, int packing = 0, int components = 1)
    {
        return Words(0x8000 | rowBytes, 0, 0, height, width, 0, packing).Longs(0, 72 << 16, 72 << 16)
            .Words(depth >= 16 ? 16 : 0, depth, components, depth / components).Longs(0, 0, 0);
    }

    internal PictBuilder ColorTable(bool isDevice, params ReadOnlySpan<int> colors)
    {
        _ = Longs(0).Words(isDevice ? 0x8000 : 0, colors.Length - 1);
        for (int i = 0; i < colors.Length; i++)
        {
            _ = Words(isDevice ? 0 : i, Component(colors[i] >> 16), Component(colors[i] >> 8), Component(colors[i]));
        }

        return this;
    }

    /// <summary>Writes the two rectangles of a bitmap, the first from the origin, and the transfer mode.</summary>
    internal PictBuilder Transfer((int Left, int Top, int Right, int Bottom) from, (int Left, int Top, int Right, int Bottom) to, int mode = 0)
    {
        return Words(from.Top, from.Left, from.Bottom, from.Right, to.Top, to.Left, to.Bottom, to.Right, mode);
    }

    /// <summary>Writes the data of a compressed QuickTime image after its opcode, with a matrix that scales and moves it.</summary>
    internal PictBuilder Compressed(ReadOnlySpan<byte> file, int scaleX, int scaleY, int x, int y)
    {
        const int DescriptionBytes = 86;
        const int HeaderBytes = 2 + 36 + 4 + 8 + 2 + 8 + 4 + 4;
        return Longs(HeaderBytes + DescriptionBytes + file.Length).Words(0)
            .Longs(scaleX << 16, 0, 0, 0, scaleY << 16, 0, x << 16, y << 16, 1 << 30)
            .Longs(0).Words(0, 0, 0, 0, 0, 0, 0, 0, 0).Longs(0, 0)
            .Longs(DescriptionBytes).Bytes("jpeg"u8).Bytes(new byte[36]).Longs(file.Length).Bytes(new byte[DescriptionBytes - 48]).Bytes(file);
    }

    internal byte[] ToArray(bool hasEnd = true)
    {
        if (hasEnd)
        {
            _ = Op(0x00FF);
        }

        return [.. _bytes];
    }

    // Bytes are repeated, as the format does for colors of eight bits.
    private static int Component(int value)
    {
        return (value & 0xFF) * 0x101;
    }
}
