// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// The box-filtered levels of a rectangle of a materialized image, for <c>HighQuality</c> sampling (spec 25 section 4.8, FR-RAS-173,
/// T25.04.04). Level n has ⌈size of level n − 1 ÷ 2⌉ texels per axis; each is the rounded mean (a + b + c + d + 2) &gt;&gt; 2 of a 2 × 2
/// block of premultiplied channels, with the last row or column repeated for an odd size. Levels are built on demand.
/// </summary>
/// <remarks>Level 0 is the rectangle of the source itself and is not copied. The source must outlive the pyramid.</remarks>
internal sealed class MipPyramid : IDisposable
{
    private readonly BudgetedBufferPool _pool;
    private readonly MaterializedImage _source;
    private readonly int _column;
    private readonly int _row;
    private readonly int _width;
    private readonly int _height;
    private readonly List<(RentedBuffer<byte> Pixels, int Width, int Height)> _levels = [];

    internal MipPyramid(BudgetedBufferPool pool, MaterializedImage source, int column, int row, int width, int height)
    {
        _pool = pool;
        _source = source;
        _column = column;
        _row = row;
        _width = width;
        _height = height;
    }

    /// <summary>Gets the number of levels above level 0 that were built.</summary>
    internal int BuiltLevels => _levels.Count;

    /// <summary>
    /// Gets the level for a scale in destination pixels per source texel: 0 at 0.5 and above, otherwise ⌊log2(1 ÷ scale)⌋.
    /// </summary>
    internal static int LevelFor(double scale)
    {
        if (!(scale < 0.5) || !(scale > 0.0))
        {
            return 0;
        }

        int level = 0;
        while (level < 30 && scale * (2L << level) <= 1.0)
        {
            level++;
        }

        return level;
    }

    /// <summary>
    /// Gets the pixels of a level, building it and the ones below it first. A level above the 1 × 1 level is that level;
    /// <paramref name="level"/> receives the one that was taken.
    /// </summary>
    internal (ReadOnlyMemory<byte> Pixels, int Stride, int Width, int Height) Level(ref int level)
    {
        while (_levels.Count < level)
        {
            (ReadOnlyMemory<byte> below, int stride, int width, int height) = Built(_levels.Count);
            if (width == 1 && height == 1)
            {
                break;
            }

            _levels.Add(Halve(below.Span, stride, width, height));
        }

        level = Math.Min(level, _levels.Count);
        return Built(level);
    }

    public void Dispose()
    {
        foreach ((RentedBuffer<byte> pixels, _, _) in _levels)
        {
            pixels.Dispose();
        }

        _levels.Clear();
    }

    private (ReadOnlyMemory<byte> Pixels, int Stride, int Width, int Height) Built(int level)
    {
        if (level == 0)
        {
            return (_source.Memory[((_row * _source.Stride) + (_column * 4))..], _source.Stride, _width, _height);
        }

        (RentedBuffer<byte> pixels, int width, int height) = _levels[level - 1];
        return (pixels.Memory, width * 4, width, height);
    }

    private (RentedBuffer<byte> Pixels, int Width, int Height) Halve(ReadOnlySpan<byte> source, int stride, int width, int height)
    {
        int halfWidth = (width + 1) / 2;
        int halfHeight = (height + 1) / 2;
        RentedBuffer<byte> buffer = _pool.Rent<byte>(checked(halfWidth * halfHeight * 4));
        Span<byte> target = buffer.Span;
        for (int y = 0; y < halfHeight; y++)
        {
            int top = 2 * y * stride;
            int bottom = Math.Min((2 * y) + 1, height - 1) * stride;
            for (int x = 0; x < halfWidth; x++)
            {
                int left = 8 * x;
                int right = Math.Min((2 * x) + 1, width - 1) * 4;
                for (int c = 0; c < 4; c++)
                {
                    int sum = source[top + left + c] + source[top + right + c] + source[bottom + left + c] + source[bottom + right + c];
                    target[(((y * halfWidth) + x) * 4) + c] = (byte)((sum + 2) >> 2);
                }
            }
        }

        return (buffer, halfWidth, halfHeight);
    }
}
