// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// Reads the fields of one record. A read past the end returns zero and sets <see cref="Failed"/>, so a record is read as a whole and then
/// checked once; nothing outside the span is ever touched and an array is only allocated when its elements are in the data.
/// </summary>
internal ref struct MetafileCursor
{
    /// <summary>The largest magnitude of a coordinate; larger ones are clamped, so that products of transforms stay finite.</summary>
    internal const float MaxCoordinate = 1e9f;

    private readonly ReadOnlySpan<byte> _data;

    internal MetafileCursor(ReadOnlySpan<byte> data, int position = 0)
    {
        _data = data;
        Position = position;
        Failed = position < 0 || position > data.Length;
    }

    /// <summary>Gets a value that tells whether a read ran past the end or met a number that is not finite.</summary>
    internal bool Failed { get; private set; }

    internal int Position { get; private set; }

    internal readonly int Remaining => Failed ? 0 : _data.Length - Position;

    internal void Fail()
    {
        Failed = true;
    }

    internal void Skip(int count)
    {
        _ = Take(count);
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

    /// <summary>Gets a part of the record by offset, without moving. A part that is not inside fails the record.</summary>
    internal ReadOnlySpan<byte> At(uint offset, uint length)
    {
        if (Failed || (ulong)offset + length > (ulong)_data.Length)
        {
            Failed = true;
            return default;
        }

        return _data.Slice((int)offset, (int)length);
    }

    internal byte U8()
    {
        ReadOnlySpan<byte> bytes = Take(1);
        return bytes.IsEmpty ? (byte)0 : bytes[0];
    }

    internal ushort U16()
    {
        ReadOnlySpan<byte> bytes = Take(2);
        return bytes.IsEmpty ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(bytes);
    }

    internal short I16()
    {
        return (short)U16();
    }

    internal uint U32()
    {
        ReadOnlySpan<byte> bytes = Take(4);
        return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    }

    internal int I32()
    {
        return (int)U32();
    }

    internal float F32()
    {
        float value = BitConverter.UInt32BitsToSingle(U32());
        if (!float.IsFinite(value))
        {
            Failed = true;
            return 0f;
        }

        return Math.Clamp(value, -MaxCoordinate, MaxCoordinate);
    }

    /// <summary>Reads a point of two 32-bit integers.</summary>
    internal Vector2 PointL()
    {
        float x = Math.Clamp(I32(), -(int)MaxCoordinate, (int)MaxCoordinate);
        return new Vector2(x, Math.Clamp(I32(), -(int)MaxCoordinate, (int)MaxCoordinate));
    }

    /// <summary>Reads a point of two 16-bit integers.</summary>
    internal Vector2 PointS()
    {
        float x = I16();
        return new Vector2(x, I16());
    }

    internal Vector2 PointF()
    {
        float x = F32();
        return new Vector2(x, F32());
    }

    /// <summary>Reads left, top, right and bottom as 32-bit integers.</summary>
    internal GdiBox BoxL()
    {
        Vector2 a = PointL();
        Vector2 b = PointL();
        return new GdiBox(a.X, a.Y, b.X, b.Y);
    }

    /// <summary>Reads left, top, right and bottom as 16-bit integers.</summary>
    internal GdiBox BoxS()
    {
        Vector2 a = PointS();
        Vector2 b = PointS();
        return new GdiBox(a.X, a.Y, b.X, b.Y);
    }

    /// <summary>Reads an array of points. The count is checked against the data before the array is allocated.</summary>
    internal Vector2[] Points(uint count, bool wide)
    {
        if (Failed || (ulong)count * (wide ? 8u : 4u) > (ulong)Remaining)
        {
            Failed = true;
            return [];
        }

        var points = new Vector2[count];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = wide ? PointL() : PointS();
        }

        return points;
    }

    /// <summary>Reads the six numbers of an affine matrix that is applied to row vectors.</summary>
    internal Matrix3x2 Matrix()
    {
        float m11 = F32();
        float m12 = F32();
        float m21 = F32();
        float m22 = F32();
        float dx = F32();
        return new Matrix3x2(m11, m12, m21, m22, dx, F32());
    }
}

/// <summary>A rectangle as the records store it: two corners in any order.</summary>
internal readonly record struct GdiBox(float Left, float Top, float Right, float Bottom)
{
    internal float Width => Right - Left;

    internal float Height => Bottom - Top;

    internal Vector2 Center => new((Left + Right) / 2f, (Top + Bottom) / 2f);

    internal GdiBox Inset(float amount)
    {
        float x = Math.Min(amount, Math.Abs(Width) / 2f) * Math.Sign(Width);
        float y = Math.Min(amount, Math.Abs(Height) / 2f) * Math.Sign(Height);
        return new GdiBox(Left + x, Top + y, Right - x, Bottom - y);
    }
}
