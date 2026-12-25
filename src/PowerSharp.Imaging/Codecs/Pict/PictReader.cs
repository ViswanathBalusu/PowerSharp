// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Codecs.Pict;

/// <summary>
/// Reads the big-endian fields of a picture. A read past the end returns zero and sets <see cref="Failed"/>, so an opcode is read as a whole
/// and then checked once.
/// </summary>
internal ref struct PictReader
{
    /// <summary>The most rectangles that a region is split into.</summary>
    private const int MaxRegionRectangles = 16_384;

    /// <summary>The coordinate that ends a line of a region and the region itself.</summary>
    private const short RegionEnd = 0x7FFF;

    private readonly ReadOnlySpan<byte> _data;

    internal PictReader(ReadOnlySpan<byte> data, int position)
    {
        _data = data;
        Position = position;
    }

    internal bool Failed { get; private set; }

    internal int Position { get; private set; }

    internal readonly int Remaining => Failed ? 0 : _data.Length - Position;

    internal void Fail()
    {
        Failed = true;
    }

    internal ReadOnlySpan<byte> Take(long count)
    {
        if (Failed || count < 0 || count > _data.Length - Position)
        {
            Failed = true;
            return default;
        }

        ReadOnlySpan<byte> result = _data.Slice(Position, (int)count);
        Position += (int)count;
        return result;
    }

    internal void Skip(long count)
    {
        _ = Take(count);
    }

    internal byte U8()
    {
        ReadOnlySpan<byte> bytes = Take(1);
        return bytes.IsEmpty ? (byte)0 : bytes[0];
    }

    internal ushort U16()
    {
        ReadOnlySpan<byte> bytes = Take(2);
        return bytes.IsEmpty ? (ushort)0 : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    internal short I16()
    {
        return (short)U16();
    }

    internal uint U32()
    {
        ReadOnlySpan<byte> bytes = Take(4);
        return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    internal ulong U64()
    {
        ReadOnlySpan<byte> bytes = Take(8);
        return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadUInt64BigEndian(bytes);
    }

    /// <summary>Reads a number with 16 bits after the point.</summary>
    internal float Fixed()
    {
        return (int)U32() / 65536f;
    }

    /// <summary>Reads a point, whose vertical coordinate comes first.</summary>
    internal Vector2 Point()
    {
        float y = I16();
        return new Vector2(I16(), y);
    }

    /// <summary>Reads a rectangle: top, left, bottom and right.</summary>
    internal GdiBox Box()
    {
        Vector2 a = Point();
        Vector2 b = Point();
        return new GdiBox(a.X, a.Y, b.X, b.Y);
    }

    /// <summary>Reads a color of three 16-bit components as 0xBBGGRR.</summary>
    internal uint Color()
    {
        uint red = (uint)U16() >> 8;
        uint green = (uint)U16() >> 8;
        return red | (green << 8) | ((uint)U16() >> 8 << 16);
    }

    /// <summary>Reads a polygon: its size in bytes, its bounds and its points.</summary>
    internal Vector2[] Polygon()
    {
        const int HeaderBytes = 10;
        int size = U16();
        if (size < HeaderBytes)
        {
            Fail();
            return [];
        }

        var body = new PictReader(Take(size - 2), 0);
        _ = body.Box();
        var points = new Vector2[body.Remaining / 4];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = body.Point();
        }

        return points;
    }

    /// <summary>
    /// Reads a region: its size in bytes and its bounds, and for one that is no rectangle the places where it begins or ends. Each line of these
    /// is a vertical coordinate and the horizontal ones at which the inside changes from there down.
    /// </summary>
    internal ClipRegion Region()
    {
        const int HeaderBytes = 10;
        int size = U16();
        if (size < HeaderBytes)
        {
            Fail();
            return ClipRegion.Empty;
        }

        var body = new PictReader(Take(size - 2), 0);
        GdiBox bounds = body.Box();
        if (size == HeaderBytes || Failed)
        {
            return ClipRegion.FromRectangles([RectangleF.FromEdges(bounds.Left, bounds.Top, Math.Max(bounds.Left, bounds.Right), Math.Max(bounds.Top, bounds.Bottom))]);
        }

        var edges = new SortedSet<short>();
        var rectangles = new List<RectangleF>();
        short top = 0;
        while (true)
        {
            short y = body.I16();
            if (y == RegionEnd)
            {
                break;
            }

            Append(rectangles, edges, top, y);
            top = y;
            for (short x = body.I16(); x != RegionEnd && !body.Failed; x = body.I16())
            {
                if (!edges.Remove(x))
                {
                    _ = edges.Add(x);
                }
            }

            if (body.Failed || rectangles.Count > MaxRegionRectangles)
            {
                Fail();
                return ClipRegion.Empty;
            }
        }

        return ClipRegion.FromRectangles(rectangles.ToArray());
    }

    private static void Append(List<RectangleF> rectangles, SortedSet<short> edges, short top, short bottom)
    {
        if (bottom <= top)
        {
            return;
        }

        short? left = null;
        foreach (short edge in edges)
        {
            if (left is { } from)
            {
                rectangles.Add(RectangleF.FromEdges(from, top, edge, bottom));
                left = null;
            }
            else
            {
                left = edge;
            }
        }
    }
}
