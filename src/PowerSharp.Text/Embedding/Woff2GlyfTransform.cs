// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Rebuilds the standard <c>glyf</c> and <c>loca</c> tables from the transformed <c>glyf</c> table of WOFF 2.0 (W3C WOFF File Format
/// 2.0, "Transformed glyf table format"; chapter 12 section 6.18.1 step 3, FR-LYT-352): the contour counts, point counts, flags,
/// coordinate triplets, composite descriptions, bounding-box bitmap and values, instructions and the optional overlap bitmap.
/// </summary>
/// <remarks>
/// <para>
/// Simple glyphs are written with the usual compact encoding of OpenType: one flag byte per point with repeats, one-byte coordinate
/// deltas where they fit and no bytes for zero deltas. A simple glyph without an explicit bounding box gets the box of its points; a
/// composite glyph must have an explicit box and an empty glyph must not have one. Glyphs are padded to 4 bytes for the long
/// <c>loca</c> format and to 2 bytes for the short one, whose offsets must then stay below 131,072.
/// </para>
/// <para>
/// Every stream is read through a bounds-checked <see cref="FontDataReader"/>; arrays are sized from the stream lengths before they are
/// allocated, and the rebuilt table may not exceed the limit the caller gives. The <c>xMin</c> of every glyph (0 for an empty glyph) is
/// kept for the transformed <c>hmtx</c> table.
/// </para>
/// </remarks>
internal static class Woff2GlyfTransform
{
    /// <summary>The length of the header of the transformed table.</summary>
    public const int HeaderLength = 36;

    private const int StreamCount = 7;
    private const ushort OverlapSimpleBitmapOption = 0x0001;
    private const ushort ArgumentsAreWords = 0x0001;
    private const ushort HaveScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort HaveXAndYScale = 0x0040;
    private const ushort HaveTwoByTwo = 0x0080;
    private const ushort HaveInstructions = 0x0100;

    /// <summary>Rebuilds <c>glyf</c> and <c>loca</c> from a transformed <c>glyf</c> table.</summary>
    /// <param name="data">The transformed table.</param>
    /// <param name="maxOutput">The largest <c>glyf</c> table that may be built, in bytes.</param>
    /// <param name="result">The rebuilt tables, or <see langword="null"/> on failure.</param>
    /// <param name="error">What is wrong, in one sentence, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the table was rebuilt.</returns>
    public static bool TryReconstruct(ReadOnlySpan<byte> data, long maxOutput, [NotNullWhen(true)] out Result? result, [NotNullWhen(false)] out string? error)
    {
        result = null;
        var header = new FontDataReader(data);
        header.Skip(2); // reserved
        ushort options = header.ReadUInt16();
        int glyphCount = header.ReadUInt16();
        int indexFormat = header.ReadUInt16();
        Span<long> sizes = stackalloc long[StreamCount];
        for (int i = 0; i < StreamCount; i++)
        {
            sizes[i] = header.ReadUInt32();
        }

        if (header.IsFaulted)
        {
            error = "the header is truncated.";
            return false;
        }

        if (indexFormat > 1)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"the indexFormat {indexFormat} is neither 0 nor 1.");
            return false;
        }

        long offset = HeaderLength;
        long[] starts = new long[StreamCount];
        for (int i = 0; i < StreamCount; i++)
        {
            starts[i] = offset;
            offset += sizes[i];
        }

        bool hasOverlapBitmap = (options & OverlapSimpleBitmapOption) != 0;
        int overlapLength = hasOverlapBitmap ? (glyphCount + 7) >> 3 : 0;
        if (offset + overlapLength > data.Length)
        {
            error = "the streams extend past the end of the table.";
            return false;
        }

        var contours = new FontDataReader(data.Slice((int)starts[0], (int)sizes[0]));
        var points = new FontDataReader(data.Slice((int)starts[1], (int)sizes[1]));
        var flags = new FontDataReader(data.Slice((int)starts[2], (int)sizes[2]));
        var glyphs = new FontDataReader(data.Slice((int)starts[3], (int)sizes[3]));
        var composites = new FontDataReader(data.Slice((int)starts[4], (int)sizes[4]));
        var boxes = new FontDataReader(data.Slice((int)starts[5], (int)sizes[5]));
        var instructions = new FontDataReader(data.Slice((int)starts[6], (int)sizes[6]));
        ReadOnlySpan<byte> overlapBitmap = data.Slice((int)offset, overlapLength);

        int boxBitmapLength = ((glyphCount + 31) >> 5) << 2;
        ReadOnlySpan<byte> boxBitmap = boxes.ReadBytes(boxBitmapLength);
        if (boxes.IsFaulted || !contours.CheckCount(glyphCount, 2))
        {
            error = "the bounding-box bitmap or the contour count stream is truncated.";
            return false;
        }

        var builder = new Builder(glyphCount, indexFormat, maxOutput);
        var scratch = new Scratch();
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            builder.StartGlyph(glyph);
            int contourCount = contours.ReadInt16();
            bool hasBox = IsSet(boxBitmap, glyph);
            string? fault;
            if (contourCount == 0)
            {
                fault = hasBox ? "an empty glyph has an explicit bounding box." : null;
            }
            else if (contourCount > 0)
            {
                fault = ReadSimpleGlyph(contourCount, hasBox, IsSet(overlapBitmap, glyph), ref points, ref flags, ref glyphs, ref boxes, ref instructions, scratch, builder);
            }
            else if (contourCount == -1)
            {
                fault = hasBox ? ReadCompositeGlyph(ref composites, ref glyphs, ref boxes, ref instructions, builder) : "a composite glyph has no explicit bounding box.";
            }
            else
            {
                fault = "a glyph has a negative contour count other than -1.";
            }

            if (fault is null && builder.Overflowed)
            {
                fault = "the rebuilt table would exceed Font.MaxDecompressedSize.";
            }

            if (fault is not null)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"glyph {glyph}: {fault}");
                return false;
            }
        }

        if (!builder.TryFinish(out byte[]? glyf, out byte[]? loca))
        {
            error = "the rebuilt glyph data is too large for the short loca format.";
            return false;
        }

        result = new Result(glyf, loca, builder.XMins, indexFormat);
        error = null;
        return true;
    }

    private static bool IsSet(ReadOnlySpan<byte> bitmap, int index)
    {
        int byteIndex = index >> 3;
        return byteIndex < bitmap.Length && (bitmap[byteIndex] & (0x80 >> (index & 7))) != 0;
    }

    private static string? ReadSimpleGlyph(
        int contourCount,
        bool hasBox,
        bool overlaps,
        ref FontDataReader pointCounts,
        ref FontDataReader flagStream,
        ref FontDataReader glyphStream,
        ref FontDataReader boxStream,
        ref FontDataReader instructionStream,
        Scratch scratch,
        Builder builder)
    {
        // Each contour takes at least one byte of the point count stream, which bounds the end point array by the data.
        if (!pointCounts.CanRead(contourCount))
        {
            return "the point count stream is truncated.";
        }

        ushort[] ends = scratch.Ends(contourCount);
        int pointCount = 0;
        for (int c = 0; c < contourCount; c++)
        {
            int count = Woff2Decoder.Read255UInt16(ref pointCounts);
            if (pointCounts.IsFaulted || count == 0)
            {
                return "the point count stream is truncated or a contour has no points.";
            }

            pointCount += count;
            if (pointCount > ushort.MaxValue)
            {
                return "the glyph has more than 65,535 points.";
            }

            ends[c] = (ushort)(pointCount - 1);
        }

        // Every point takes one flag byte, which bounds the point arrays by the data.
        if (!flagStream.CanRead(pointCount))
        {
            return "the flag stream is truncated.";
        }

        TripletPoints decoded = scratch.Points;
        switch (decoded.Read(flagStream.ReadBytes(pointCount), ref glyphStream, overlaps))
        {
            case TripletFault.Truncated:
                return "the glyph stream ends inside the coordinates.";
            case TripletFault.OutOfRange:
                return "a coordinate is outside the 16-bit range.";
        }

        int xMin = decoded.XMin;
        int yMin = decoded.YMin;
        int xMax = decoded.XMax;
        int yMax = decoded.YMax;
        int instructionLength = Woff2Decoder.Read255UInt16(ref glyphStream);
        ReadOnlySpan<byte> code = instructionStream.ReadBytes(instructionLength);
        if (glyphStream.IsFaulted || instructionStream.IsFaulted)
        {
            return "the instruction length or the instructions are truncated.";
        }

        if (hasBox)
        {
            xMin = boxStream.ReadInt16();
            yMin = boxStream.ReadInt16();
            xMax = boxStream.ReadInt16();
            yMax = boxStream.ReadInt16();
            if (boxStream.IsFaulted)
            {
                return "the bounding-box stream is truncated.";
            }
        }

        // The size of the compact encoding: header, end points, instructions, then at most one flag and four coordinate bytes a point.
        long bound = 10 + (2L * contourCount) + 2 + code.Length + (5L * pointCount);
        Span<byte> glyph = builder.Reserve(bound);
        if (glyph.IsEmpty)
        {
            return null;
        }

        BinaryPrimitives.WriteInt16BigEndian(glyph, (short)contourCount);
        WriteBox(glyph.Slice(2), xMin, yMin, xMax, yMax);
        int position = 10;
        for (int c = 0; c < contourCount; c++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(glyph.Slice(position), ends[c]);
            position += 2;
        }

        BinaryPrimitives.WriteUInt16BigEndian(glyph.Slice(position), (ushort)code.Length);
        position += 2;
        code.CopyTo(glyph.Slice(position));
        position += code.Length;
        position = decoded.Write(glyph, position);
        builder.Commit(position, (short)xMin);
        return null;
    }

    private static string? ReadCompositeGlyph(
        ref FontDataReader compositeStream,
        ref FontDataReader glyphStream,
        ref FontDataReader boxStream,
        ref FontDataReader instructionStream,
        Builder builder)
    {
        int start = compositeStream.Position;
        bool hasInstructions = false;
        ushort flags;
        do
        {
            flags = compositeStream.ReadUInt16();
            compositeStream.Skip(2); // glyphIndex
            int arguments = (flags & ArgumentsAreWords) != 0 ? 4 : 2;
            int transform = (flags & HaveScale) != 0 ? 2 : (flags & HaveXAndYScale) != 0 ? 4 : (flags & HaveTwoByTwo) != 0 ? 8 : 0;
            compositeStream.Skip(arguments + transform);
            hasInstructions |= (flags & HaveInstructions) != 0;
        }
        while ((flags & MoreComponents) != 0 && !compositeStream.IsFaulted);

        if (compositeStream.IsFaulted)
        {
            return "the composite stream is truncated.";
        }

        ReadOnlySpan<byte> components = compositeStream.Data.Slice(start, compositeStream.Position - start);
        short xMin = boxStream.ReadInt16();
        short yMin = boxStream.ReadInt16();
        short xMax = boxStream.ReadInt16();
        short yMax = boxStream.ReadInt16();
        if (boxStream.IsFaulted)
        {
            return "the bounding-box stream is truncated.";
        }

        ReadOnlySpan<byte> code = default;
        if (hasInstructions)
        {
            int length = Woff2Decoder.Read255UInt16(ref glyphStream);
            code = instructionStream.ReadBytes(length);
            if (glyphStream.IsFaulted || instructionStream.IsFaulted)
            {
                return "the instruction length or the instructions are truncated.";
            }
        }

        long size = 10 + components.Length + (hasInstructions ? 2 + code.Length : 0);
        Span<byte> glyph = builder.Reserve(size);
        if (glyph.IsEmpty)
        {
            return null;
        }

        BinaryPrimitives.WriteInt16BigEndian(glyph, -1);
        WriteBox(glyph.Slice(2), xMin, yMin, xMax, yMax);
        components.CopyTo(glyph.Slice(10));
        if (hasInstructions)
        {
            BinaryPrimitives.WriteUInt16BigEndian(glyph.Slice(10 + components.Length), (ushort)code.Length);
            code.CopyTo(glyph.Slice(12 + components.Length));
        }

        builder.Commit((int)size, xMin);
        return null;
    }

    private static void WriteBox(Span<byte> span, int xMin, int yMin, int xMax, int yMax)
    {
        BinaryPrimitives.WriteInt16BigEndian(span, (short)xMin);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(2), (short)yMin);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(4), (short)xMax);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(6), (short)yMax);
    }

    /// <summary>The rebuilt tables.</summary>
    /// <param name="Glyf">The <c>glyf</c> table.</param>
    /// <param name="Loca">The <c>loca</c> table in the format of <paramref name="IndexFormat"/>.</param>
    /// <param name="XMins">The <c>xMin</c> of every glyph, 0 for an empty glyph; as many as the transformed table has glyphs.</param>
    /// <param name="IndexFormat">0 for short <c>loca</c> offsets, 1 for long ones.</param>
    internal sealed record Result(byte[] Glyf, byte[] Loca, short[] XMins, int IndexFormat);

    /// <summary>Reusable arrays for the points of one simple glyph, grown to the largest glyph seen.</summary>
    private sealed class Scratch
    {
        private ushort[] _ends = [];

        public TripletPoints Points { get; } = new();

        public ushort[] Ends(int count)
        {
            return _ends.Length >= count ? _ends : _ends = new ushort[count];
        }
    }

    /// <summary>Collects the rebuilt glyphs and their offsets, growing its buffer up to the size limit.</summary>
    private sealed class Builder
    {
        private readonly long _maxOutput;
        private readonly int _alignment;
        private readonly int _indexFormat;
        private readonly long[] _offsets;
        private byte[] _buffer = new byte[4096];
        private int _length;
        private int _glyph;

        public Builder(int glyphCount, int indexFormat, long maxOutput)
        {
            _maxOutput = maxOutput;
            _indexFormat = indexFormat;
            _alignment = indexFormat == 0 ? 2 : 4;
            _offsets = new long[glyphCount + 1];
            XMins = new short[glyphCount];
        }

        public short[] XMins { get; }

        public bool Overflowed { get; private set; }

        public void StartGlyph(int glyph)
        {
            _offsets[glyph] = _length;
            _glyph = glyph;
        }

        // Makes room for a glyph of at most `size` bytes plus padding; an empty span when the limit would be exceeded.
        public Span<byte> Reserve(long size)
        {
            long needed = _length + size + _alignment;
            if (needed > _maxOutput || needed > int.MaxValue)
            {
                Overflowed = true;
                return default;
            }

            if (needed > _buffer.Length)
            {
                long grown = Math.Min(Math.Max(needed, (long)_buffer.Length * 2), Math.Min(_maxOutput + _alignment, int.MaxValue));
                Array.Resize(ref _buffer, (int)Math.Max(grown, needed));
            }

            Span<byte> span = _buffer.AsSpan(_length, (int)size);
            span.Clear();
            return span;
        }

        public void Commit(int size, short xMin)
        {
            int padded = (size + _alignment - 1) & ~(_alignment - 1);
            _buffer.AsSpan(_length + size, padded - size).Clear();
            XMins[_glyph] = xMin;
            _length += padded;
        }

        public bool TryFinish([NotNullWhen(true)] out byte[]? glyf, [NotNullWhen(true)] out byte[]? loca)
        {
            int glyphCount = XMins.Length;
            _offsets[glyphCount] = _length;
            glyf = null;
            loca = null;
            if (_indexFormat == 0 && _length > 2 * ushort.MaxValue)
            {
                return false;
            }

            glyf = _buffer.AsSpan(0, _length).ToArray();
            loca = new byte[(glyphCount + 1) * (_indexFormat == 0 ? 2 : 4)];
            for (int i = 0; i <= glyphCount; i++)
            {
                if (_indexFormat == 0)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(2 * i), (ushort)(_offsets[i] / 2));
                }
                else
                {
                    BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(4 * i), (uint)_offsets[i]);
                }
            }

            return true;
        }
    }
}
