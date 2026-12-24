// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Imaging;

namespace PowerSharp.Export.Web;

/// <summary>Finds what a frame changes on the screen (T30.23.04, FR-WEB-305). It compares the colors that are shown, so a file with these parts looks exactly like one with whole frames.</summary>
/// <param name="width">The width of the frames.</param>
/// <param name="height">The height of the frames.</param>
internal sealed class GifFrameOptimizer(int width, int height) : IDisposable
{
    private uint[]? _shown = ArrayPool<uint>.Shared.Rent(checked(width * height));
    private bool _isStarted;

    /// <summary>Gets the smallest rectangle with all pixels that change, and shows the frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The indices in the rectangle, where <see cref="IndexedImage.PaletteCount"/> stands for a pixel that stays; or <see langword="null"/> when nothing changes. The caller disposes them.</returns>
    public (RasterImage Indices, PixelPoint Offset, bool HasUnchanged)? Reduce(IndexedImage frame)
    {
        uint[] shown = _shown ?? throw new ObjectDisposedException(nameof(GifFrameOptimizer));
        Span<uint> colors = stackalloc uint[frame.PaletteCount];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = BinaryPrimitives.ReadUInt32BigEndian(frame.Palette.Span[(i * 4)..]);
        }

        (int left, int top, int right, int bottom) = _isStarted ? FindChange(frame, colors, shown) : (0, 0, width, height);
        if (left >= right)
        {
            return null;
        }

        var part = RasterImage.Create(right - left, bottom - top, PixelFormat.Indexed8);
        bool hasUnchanged = false;
        for (int y = top; y < bottom; y++)
        {
            ReadOnlySpan<byte> from = frame.Indices.GetRowSpan(y)[left..right];
            Span<uint> now = shown.AsSpan((y * width) + left, from.Length);
            Span<byte> to = part.GetRowSpan(y - top);
            for (int x = 0; x < from.Length; x++)
            {
                uint color = colors[from[x]];
                bool isUnchanged = _isStarted && now[x] == color;
                to[x] = isUnchanged ? (byte)colors.Length : from[x];
                now[x] = color;
                hasUnchanged |= isUnchanged;
            }
        }

        _isStarted = true;
        return (part, new PixelPoint(left, top), hasUnchanged);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_shown is { } shown)
        {
            _shown = null;
            ArrayPool<uint>.Shared.Return(shown);
        }
    }

    private (int Left, int Top, int Right, int Bottom) FindChange(IndexedImage frame, ReadOnlySpan<uint> colors, uint[] shown)
    {
        (int left, int top, int right, int bottom) = (width, height, 0, 0);
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> indices = frame.Indices.GetRowSpan(y);
            ReadOnlySpan<uint> now = shown.AsSpan(y * width, width);
            int first = 0;
            while (first < width && colors[indices[first]] == now[first])
            {
                first++;
            }

            if (first == width)
            {
                continue;
            }

            int last = width - 1;
            while (colors[indices[last]] == now[last])
            {
                last--;
            }

            (left, right) = (Math.Min(left, first), Math.Max(right, last + 1));
            (top, bottom) = (Math.Min(top, y), y + 1);
        }

        return (left, top, right, bottom);
    }
}
