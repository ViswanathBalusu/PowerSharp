// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Binary;

/// <summary>The section kinds of the PSDL binary format (docs/formats/psdl.md section 4); the numeric values are the bytes of the file.</summary>
internal enum PsdlSectionKind : uint
{
    Page = 1,
    Commands = 2,
    SubLists = 3,
    StringIndex = 4,
    StringBytes = 5,
    Paths = 6,
    PathVerbs = 7,
    PathPoints = 8,
    Strokes = 9,
    Dashes = 10,
    Paints = 11,
    GradientStops = 12,
    Images = 13,
    ImageEffects = 14,
    GlyphOutlines = 15,
    GlyphRuns = 16,
    Glyphs = 17,
    Layers = 18,
    Effects = 19,
    Masks = 20,
    Links = 21,
    Tags = 22,
    Elements = 23,
    Bounds = 24,
    RunInfo = 25,
    GlyphInfo = 26,
    RunText = 27,
    AssociatedContent = 28,
    ContentBytes = 29,
}

/// <summary>
/// Writes the bytes of a PSDL file to an <see cref="IBufferWriter{T}"/>: little-endian primitives with <see cref="BinaryPrimitives"/>, the
/// array header of a section (docs/formats/psdl.md section 2.4) and the zero padding that aligns every section to 8 bytes (section 2.3).
/// </summary>
/// <remarks>
/// <para>
/// The writer asks the destination for spans of at least <see cref="ChunkLength"/> bytes and advances it only by what it has written, so a
/// file of any size is written without building it in memory first, and a destination that hands out small spans still gets every byte
/// in order. <see cref="Position"/> counts every byte written since the writer was created; the encoder uses it to check that each section
/// starts at the offset its section-table entry states.
/// </para>
/// <para>
/// Floats are written as their exact bit patterns (<c>-0</c> stays <c>-0</c>, FR-DLS-083). Call <see cref="Flush"/> once at the end; a writer
/// that is abandoned before <see cref="Flush"/> has not advanced the destination over its last chunk.
/// </para>
/// </remarks>
internal ref struct PsdlSectionWriter
{
    /// <summary>The size of the file header in bytes (docs/formats/psdl.md section 2.1).</summary>
    internal const int HeaderLength = 16;

    /// <summary>The size of one section-table entry in bytes (docs/formats/psdl.md section 2.2).</summary>
    internal const int TableEntryLength = 24;

    /// <summary>The size of the array header (count and stride) at the start of every section (docs/formats/psdl.md section 2.4).</summary>
    internal const int ArrayHeaderLength = 8;

    /// <summary>The alignment of every section and of the end of the file.</summary>
    internal const int Alignment = 8;

    /// <summary>The <c>u32</c> value NONE: "no entry" in an index field (docs/formats/psdl.md section 3.1).</summary>
    internal const uint None = uint.MaxValue;

    /// <summary>The smallest span the writer asks the destination for.</summary>
    internal const int ChunkLength = 4096;

    private readonly IBufferWriter<byte> _output;
    private Span<byte> _span;
    private int _used;
    private long _flushed;

    /// <summary>Creates a writer that appends to a destination.</summary>
    /// <param name="output">The destination; the writer advances it as it fills the spans it gets.</param>
    internal PsdlSectionWriter(IBufferWriter<byte> output)
    {
        _output = output;
        _span = default;
        _used = 0;
        _flushed = 0;
    }

    /// <summary>Gets the number of bytes written so far, which is the file offset of the next byte.</summary>
    internal readonly long Position => _flushed + _used;

    /// <summary>Rounds a byte count up to the next multiple of 8.</summary>
    /// <param name="value">A non-negative byte count or offset.</param>
    /// <returns>The smallest multiple of 8 that is at least <paramref name="value"/>.</returns>
    internal static long Align(long value)
    {
        return (value + (Alignment - 1)) & ~(long)(Alignment - 1);
    }

    /// <summary>Writes one byte.</summary>
    /// <param name="value">The byte.</param>
    internal void WriteU8(byte value)
    {
        Reserve(1)[0] = value;
        _used += 1;
    }

    /// <summary>Writes a <see cref="bool"/> as the byte 0 or 1.</summary>
    /// <param name="value">The value.</param>
    internal void WriteBool(bool value)
    {
        WriteU8(value ? (byte)1 : (byte)0);
    }

    /// <summary>Writes a little-endian <c>u16</c>.</summary>
    /// <param name="value">The value.</param>
    internal void WriteU16(ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(Reserve(sizeof(ushort)), value);
        _used += sizeof(ushort);
    }

    /// <summary>Writes a little-endian <c>u32</c>.</summary>
    /// <param name="value">The value.</param>
    internal void WriteU32(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Reserve(sizeof(uint)), value);
        _used += sizeof(uint);
    }

    /// <summary>Writes a little-endian <c>u64</c>.</summary>
    /// <param name="value">The value.</param>
    internal void WriteU64(ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(Reserve(sizeof(ulong)), value);
        _used += sizeof(ulong);
    }

    /// <summary>Writes a little-endian IEEE 754 binary32 with the exact bit pattern of <paramref name="value"/>.</summary>
    /// <param name="value">The value.</param>
    internal void WriteF32(float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(Reserve(sizeof(float)), value);
        _used += sizeof(float);
    }

    /// <summary>Writes a <c>point</c>: x, then y (docs/formats/psdl.md section 3.1).</summary>
    /// <param name="value">The point.</param>
    internal void WritePoint(PointF value)
    {
        WriteF32(value.X);
        WriteF32(value.Y);
    }

    /// <summary>Writes a <c>rect</c>: x, y, width, height (docs/formats/psdl.md section 3.1).</summary>
    /// <param name="value">The rectangle.</param>
    internal void WriteRect(RectangleF value)
    {
        WriteF32(value.X);
        WriteF32(value.Y);
        WriteF32(value.Width);
        WriteF32(value.Height);
    }

    /// <summary>Writes a <c>color</c>: red, green, blue, alpha (docs/formats/psdl.md section 3.1).</summary>
    /// <param name="value">The color.</param>
    internal void WriteColor(ColorF value)
    {
        WriteF32(value.R);
        WriteF32(value.G);
        WriteF32(value.B);
        WriteF32(value.A);
    }

    /// <summary>Writes a <c>matrix</c>: M11, M12, M21, M22, M31, M32 (docs/formats/psdl.md section 3.1).</summary>
    /// <param name="value">The matrix.</param>
    internal void WriteMatrix(Matrix3x2 value)
    {
        WriteF32(value.M11);
        WriteF32(value.M12);
        WriteF32(value.M21);
        WriteF32(value.M22);
        WriteF32(value.M31);
        WriteF32(value.M32);
    }

    /// <summary>Writes a <c>blob id</c>: the 32 bytes of the SHA-256 digest in the order of its hexadecimal text (docs/formats/psdl.md section 3.1).</summary>
    /// <param name="value">The blob identity.</param>
    internal void WriteBlob(BlobId value)
    {
        Span<byte> digest = stackalloc byte[BlobId.ByteLength];
        value.CopyTo(digest);
        WriteBytes(digest);
    }

    /// <summary>Writes bytes as they are, in chunks when they are longer than the span the destination hands out.</summary>
    /// <param name="bytes">The bytes.</param>
    internal void WriteBytes(scoped ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            Span<byte> span = Reserve(1);
            int length = Math.Min(span.Length, bytes.Length);
            bytes[..length].CopyTo(span);
            _used += length;
            bytes = bytes[length..];
        }
    }

    /// <summary>Writes zero bytes: reserved fields, unused fields and padding.</summary>
    /// <param name="count">The number of bytes; not negative.</param>
    internal void WriteZeros(int count)
    {
        while (count > 0)
        {
            Span<byte> span = Reserve(1);
            int length = Math.Min(span.Length, count);
            span[..length].Clear();
            _used += length;
            count -= length;
        }
    }

    /// <summary>Writes the array header of a section: the record count and the stride (docs/formats/psdl.md section 2.4).</summary>
    /// <param name="count">The number of records.</param>
    /// <param name="stride">The number of bytes of one record.</param>
    internal void WriteArrayHeader(uint count, uint stride)
    {
        WriteU32(count);
        WriteU32(stride);
    }

    /// <summary>Writes zero bytes up to the next multiple of 8 of <see cref="Position"/>; nothing when it is already aligned.</summary>
    internal void PadToAlignment()
    {
        long position = Position;
        WriteZeros((int)(Align(position) - position));
    }

    /// <summary>Advances the destination over the bytes written into the current span.</summary>
    internal void Flush()
    {
        if (_used != 0)
        {
            _output.Advance(_used);
            _flushed += _used;
        }

        _used = 0;
        _span = default;
    }

    // Returns the free part of the current span, getting a new span from the destination when fewer than `size` bytes are left. The
    // contract of IBufferWriter is that GetSpan returns at least the size asked for; a destination that breaks it is reported rather
    // than written past.
    private Span<byte> Reserve(int size)
    {
        if (_span.Length - _used < size)
        {
            Flush();
            _span = _output.GetSpan(Math.Max(size, ChunkLength));
            if (_span.Length < size)
            {
                throw new InvalidOperationException("The buffer writer returned a span shorter than the size asked for.");
            }
        }

        return _span[_used..];
    }
}
