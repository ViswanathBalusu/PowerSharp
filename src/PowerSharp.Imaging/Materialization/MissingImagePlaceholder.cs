// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging;

/// <summary>
/// The pixels of an image that cannot be decoded (spec 14 FR-IMG-635, RR-IMG-040): a #F2F2F2 fill, a one-pixel #A6A6A6 border and a
/// broken-picture icon in the centre, a quarter of the shorter side in size, without text.
/// </summary>
internal static class MissingImagePlaceholder
{
    internal const byte Background = 0xF2;
    internal const byte Line = 0xA6;

    // The most pixels of a side; a larger request gets a smaller placeholder of the same shape.
    private const int MaxSide = 4096;
    private const int Samples = 4;

    // The icon in its own unit square: the two halves of a broken frame, a mountain and a sun. None of the pieces overlap.
    private static readonly Vector2[] s_icon =
    [
        new(0f, 0f), new(0.6f, 0f), new(0.55f, 0.1f), new(0.1f, 0.1f), new(0.1f, 0.9f), new(0.35f, 0.9f), new(0.3f, 1f), new(0f, 1f),
        new(0.75f, 0f), new(1f, 0f), new(1f, 1f), new(0.45f, 1f), new(0.5f, 0.9f), new(0.9f, 0.9f), new(0.9f, 0.1f), new(0.7f, 0.1f),
        new(0.15f, 0.85f), new(0.35f, 0.5f), new(0.55f, 0.85f),
        new(0.7f, 0.2f), new(0.8f, 0.3f), new(0.7f, 0.4f), new(0.6f, 0.3f),
    ];

    private static readonly (int First, int Count)[] s_pieces = [(0, 8), (8, 8), (16, 3), (19, 4)];

    /// <summary>Gets the points of the icon in the unit square.</summary>
    internal static ReadOnlySpan<Vector2> Icon => s_icon;

    /// <summary>Gets the first point and the number of points of each closed piece of the icon.</summary>
    internal static ReadOnlySpan<(int First, int Count)> Pieces => s_pieces;

    /// <summary>Draws the placeholder.</summary>
    /// <param name="size">The requested size in pixels, at least 1 by 1.</param>
    /// <param name="budget">The budget that the pixels are charged to.</param>
    /// <returns>The placeholder, premultiplied RGBA; the caller disposes it.</returns>
    internal static MaterializedImage Create(Size2I size, ResourceBudget budget)
    {
        double shrink = Math.Min(1.0, (double)MaxSide / Math.Max(size.Width, size.Height));
        int width = Math.Max(1, (int)(size.Width * shrink));
        int height = Math.Max(1, (int)(size.Height * shrink));
        int stride = width * 4;
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(checked(stride * height));
        double side = Math.Min(width, height) / 4.0;
        double left = (width - side) / 2;
        double top = (height - side) / 2;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = buffer.Span.Slice(y * stride, stride);
            for (int x = 0; x < width; x++)
            {
                bool border = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                double coverage = border ? 1 : Coverage(x, y, left, top, side);
                byte gray = (byte)Math.Round(Background + ((Line - Background) * coverage), MidpointRounding.ToEven);
                row[x * 4] = gray;
                row[(x * 4) + 1] = gray;
                row[(x * 4) + 2] = gray;
                row[(x * 4) + 3] = 255;
            }
        }

        return new MaterializedImage(buffer, new Size2I(width, height), stride);
    }

    // The share of a pixel that the icon covers, from a grid of samples.
    private static double Coverage(int x, int y, double left, double top, double side)
    {
        if (x + 1 <= left || y + 1 <= top || x >= left + side || y >= top + side)
        {
            return 0;
        }

        int inside = 0;
        for (int i = 0; i < Samples * Samples; i++)
        {
            double u = (x + (((i % Samples) + 0.5) / Samples) - left) / side;
            double v = (y + (((i / Samples) + 0.5) / Samples) - top) / side;
            foreach ((int first, int count) in Pieces)
            {
                if (Contains(s_icon.AsSpan(first, count), u, v))
                {
                    inside++;
                    break;
                }
            }
        }

        return inside / (double)(Samples * Samples);
    }

    private static bool Contains(ReadOnlySpan<Vector2> polygon, double x, double y)
    {
        bool isInside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector2 a = polygon[i];
            Vector2 b = polygon[j];
            if (a.Y > y != b.Y > y && x < ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                isInside = !isInside;
            }
        }

        return isInside;
    }
}
