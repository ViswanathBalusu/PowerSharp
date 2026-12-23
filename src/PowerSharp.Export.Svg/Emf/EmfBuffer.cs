// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>A growing buffer of little-endian values.</summary>
internal sealed class EmfBuffer
{
    private byte[] _bytes;
    private bool _isRented;

    /// <summary>Creates an empty buffer.</summary>
    /// <param name="capacity">The bytes to start with.</param>
    public EmfBuffer(int capacity = 256)
    {
        _bytes = new byte[capacity];
    }

    /// <summary>Gives memory that growing took from the pool back; the buffer is empty afterwards.</summary>
    public void Release()
    {
        byte[] old = _bytes;
        bool rented = _isRented;
        _bytes = [];
        _isRented = false;
        Length = 0;
        if (rented)
        {
            ArrayPool<byte>.Shared.Return(old);
        }
    }

    // A page grows its buffer over and over, and the next page does the same again.
    private void Grow(int needed)
    {
        byte[] grown = ArrayPool<byte>.Shared.Rent((int)Math.Min(Math.Max((long)_bytes.Length * 2, needed), Array.MaxLength));
        Written.CopyTo(grown);
        byte[] old = _bytes;
        bool rented = _isRented;
        _bytes = grown;
        _isRented = true;
        if (rented)
        {
            ArrayPool<byte>.Shared.Return(old);
        }
    }

    /// <summary>Gets the number of bytes written.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the bytes written.</summary>
    public ReadOnlySpan<byte> Written => _bytes.AsSpan(0, Length);

    /// <summary>Forgets the bytes and keeps the memory.</summary>
    public void Clear()
    {
        Length = 0;
    }

    /// <summary>Appends bytes, whose content is undefined until the caller writes it.</summary>
    /// <param name="count">The number.</param>
    /// <returns>The bytes, valid until the next append.</returns>
    public Span<byte> Append(int count)
    {
        int needed = checked(Length + count);
        if (needed > _bytes.Length)
        {
            Grow(needed);
        }

        Span<byte> added = _bytes.AsSpan(Length, count);
        Length = needed;
        return added;
    }

    /// <summary>Appends an unsigned byte.</summary>
    public void U8(byte value)
    {
        Append(1)[0] = value;
    }

    /// <summary>Appends an unsigned 16-bit integer.</summary>
    public void U16(ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(Append(2), value);
    }

    /// <summary>Appends an unsigned 32-bit integer.</summary>
    public void U32(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Append(4), value);
    }

    /// <summary>Appends a signed 32-bit integer.</summary>
    public void I32(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Append(4), value);
    }

    /// <summary>Appends a single-precision number.</summary>
    public void F32(float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(Append(4), value);
    }

    /// <summary>Appends a point of two single-precision numbers.</summary>
    public void Point(Vector2 point)
    {
        F32(point.X);
        F32(point.Y);
    }

    /// <summary>Appends the six numbers of a matrix: M11, M12, M21, M22, M31, M32, which is the order of XForm and of EmfPlusTransformMatrix.</summary>
    public void Matrix(Matrix3x2 matrix)
    {
        F32(matrix.M11);
        F32(matrix.M12);
        F32(matrix.M21);
        F32(matrix.M22);
        F32(matrix.M31);
        F32(matrix.M32);
    }

    /// <summary>Appends bytes.</summary>
    public void Bytes(ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(Append(bytes.Length));
    }

    /// <summary>Appends UTF-16LE text without a terminator.</summary>
    public void Text(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            U16(c);
        }
    }

    /// <summary>Appends zeros until the length since a position is a multiple of four.</summary>
    /// <param name="start">The position.</param>
    public void Align(int start = 0)
    {
        Append(-(Length - start) & 3).Clear();
    }

    /// <summary>Replaces 32 bits that were written before.</summary>
    /// <param name="position">Their position.</param>
    /// <param name="value">The value.</param>
    public void Patch(int position, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_bytes.AsSpan(0, Length).Slice(position, 4), value);
    }
}
