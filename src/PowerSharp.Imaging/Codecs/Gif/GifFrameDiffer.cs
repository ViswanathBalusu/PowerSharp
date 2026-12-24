// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Imaging.Processing;

namespace PowerSharp.Imaging.Codecs.Gif;

/// <summary>
/// Finds what a frame of an animation changes (FR-IMG-302): the smallest rectangle around the pixels that differ from the canvas, with the
/// other pixels of it transparent. The canvas holds the colours of the source, so a pixel that stays the same is not sent again although
/// the quantizer would give it another colour in every frame.
/// </summary>
internal sealed class GifFrameDiffer
{
    // 0xRRGGBBAA with an alpha of 0 or 255; 0 is a transparent pixel.
    private readonly uint[] _canvas;
    private readonly int _width;
    private readonly byte _alphaThreshold;

    internal GifFrameDiffer(PixelSize canvas, byte alphaThreshold)
    {
        _canvas = new uint[(long)canvas.Width * canvas.Height];
        _width = canvas.Width;
        _alphaThreshold = alphaThreshold;
    }

    /// <summary>Draws a frame on the canvas and gives the pixels that have to be written for it.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="offset">Where it is; receives the place of the result.</param>
    /// <param name="disposal">What happens to it before the next frame. A frame that is cleared keeps its rectangle, because that is what is cleared.</param>
    /// <param name="maxColors">The most colours of a frame, the transparent one included.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    /// <returns>The pixels, in <see cref="PixelFormat.Rgba32"/>.</returns>
    internal RasterImage Reduce(RasterImage frame, ref PixelPoint offset, GifDisposal disposal, int maxColors, CancellationToken cancellationToken)
    {
        int width = frame.Width;
        int height = frame.Height;
        int left = width;
        int right = -1;
        int top = height;
        int bottom = -1;
        var drawn = RasterImage.Create(width, height, PixelFormat.Rgba32);
        RasterImage? result = null;
        try
        {
            for (int y = 0; y < height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Span<byte> row = drawn.GetRowSpan(y);
                PixelConverter.ConvertRow(frame.GetRowSpan(y), frame.PixelFormat, row, PixelFormat.Rgba32, width);
                ReadOnlySpan<uint> canvas = _canvas.AsSpan(At(offset, y), width);
                for (int x = 0; x < width; x++)
                {
                    Span<byte> pixel = row.Slice(x * 4, 4);
                    uint color = pixel[3] < _alphaThreshold ? 0 : BinaryPrimitives.ReadUInt32BigEndian(pixel) | 255;
                    BinaryPrimitives.WriteUInt32BigEndian(pixel, color);
                    if (color != 0 && color != canvas[x])
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                        top = Math.Min(top, y);
                        bottom = y;
                    }
                }
            }

            if (disposal == GifDisposal.RestoreBackground)
            {
                (left, top, right, bottom) = (0, 0, width - 1, height - 1);
            }
            else if (right < 0)
            {
                // Nothing changes: one transparent pixel carries the delay.
                (left, top, right, bottom) = (0, 0, 0, 0);
            }

            result = Cut(drawn, offset, left, top, right - left + 1, bottom - top + 1, maxColors, cancellationToken);
            Draw(drawn, offset, disposal);
            offset = new PixelPoint(offset.X + left, offset.Y + top);
            return result;
        }
        catch
        {
            result?.Dispose();
            throw;
        }
        finally
        {
            drawn.Dispose();
        }
    }

    private int At(PixelPoint offset, int y)
    {
        return ((offset.Y + y) * _width) + offset.X;
    }

    private RasterImage Cut(RasterImage drawn, PixelPoint offset, int left, int top, int width, int height, int maxColors, CancellationToken cancellationToken)
    {
        // The transparent index takes the place of a colour. When that is the one that makes a frame lossy, unchanged pixels stay as they are.
        bool keepAll = CountColors(drawn, offset, left, top, width, height, changedOnly: true, maxColors) >= maxColors
            && CountColors(drawn, offset, left, top, width, height, changedOnly: false, maxColors) <= maxColors;
        var result = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                result.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
            }

            ReadOnlySpan<byte> source = drawn.GetRowSpan(top + y).Slice(left * 4, width * 4);
            Span<byte> target = result.GetRowSpan(y)[..(width * 4)];
            source.CopyTo(target);
            if (keepAll)
            {
                continue;
            }

            ReadOnlySpan<uint> canvas = _canvas.AsSpan(At(offset, top + y) + left, width);
            for (int x = 0; x < width; x++)
            {
                if (BinaryPrimitives.ReadUInt32BigEndian(source[(x * 4)..]) == canvas[x])
                {
                    target.Slice(x * 4, 4).Clear();
                }
            }
        }

        return result;
    }

    // The number of colours, a transparent one included, or one more than the limit when there are more.
    private int CountColors(RasterImage drawn, PixelPoint offset, int left, int top, int width, int height, bool changedOnly, int limit)
    {
        var colors = new HashSet<uint>();
        for (int y = top; y < top + height; y++)
        {
            ReadOnlySpan<byte> row = drawn.GetRowSpan(y);
            ReadOnlySpan<uint> canvas = _canvas.AsSpan(At(offset, y), drawn.Width);
            for (int x = left; x < left + width; x++)
            {
                uint color = BinaryPrimitives.ReadUInt32BigEndian(row[(x * 4)..]);
                if (changedOnly && color == canvas[x])
                {
                    continue;
                }

                if (colors.Add(color) && colors.Count > limit)
                {
                    return colors.Count;
                }
            }
        }

        return colors.Count;
    }

    private void Draw(RasterImage drawn, PixelPoint offset, GifDisposal disposal)
    {
        if (disposal == GifDisposal.RestorePrevious)
        {
            return;
        }

        for (int y = 0; y < drawn.Height; y++)
        {
            Span<uint> canvas = _canvas.AsSpan(At(offset, y), drawn.Width);
            if (disposal == GifDisposal.RestoreBackground)
            {
                canvas.Clear();
                continue;
            }

            ReadOnlySpan<byte> row = drawn.GetRowSpan(y);
            for (int x = 0; x < canvas.Length; x++)
            {
                uint color = BinaryPrimitives.ReadUInt32BigEndian(row[(x * 4)..]);
                if (color != 0)
                {
                    canvas[x] = color;
                }
            }
        }
    }
}
