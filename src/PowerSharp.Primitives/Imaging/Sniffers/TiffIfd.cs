// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Primitives.Imaging.Sniffers;

/// <summary>Where an image file directory lives and how it is encoded (classic TIFF, BigTIFF, or the TIFF structure inside an Exif block).</summary>
internal readonly struct TiffContext
{
    internal TiffContext(bool bigEndian, bool bigTiff, long start, long end)
    {
        BigEndian = bigEndian;
        BigTiff = bigTiff;
        Start = start;
        End = end;
    }

    /// <summary>Gets a value that tells whether integers are stored most significant byte first.</summary>
    internal bool BigEndian { get; }

    /// <summary>Gets a value that tells whether the directory uses the 8-byte BigTIFF layout.</summary>
    internal bool BigTiff { get; }

    /// <summary>Gets the offset of the TIFF header; every offset stored in the directory is relative to it.</summary>
    internal long Start { get; }

    /// <summary>Gets the offset (exclusive) where the TIFF structure ends; nothing at or beyond it is read.</summary>
    internal long End { get; }

    internal int EntrySize => BigTiff ? 20 : 12;

    internal int InlineSize => BigTiff ? 8 : 4;
}

/// <summary>One directory entry; the value or the offset of the value is read on demand.</summary>
internal readonly struct TiffEntry
{
    internal TiffEntry(ushort tag, ushort type, ulong count, long valueField)
    {
        Tag = tag;
        Type = type;
        Count = count;
        ValueField = valueField;
    }

    internal ushort Tag { get; }

    internal ushort Type { get; }

    internal ulong Count { get; }

    /// <summary>Gets the offset of the 4 or 8 byte field that holds the value, or the offset of the value.</summary>
    internal long ValueField { get; }
}

/// <summary>Reads image file directories with bounds checks, for TIFF files and for the Exif blocks of other formats.</summary>
internal static class TiffIfd
{
    internal const ushort TypeByte = 1;
    internal const ushort TypeShort = 3;
    internal const ushort TypeLong = 4;
    internal const ushort TypeRational = 5;
    internal const ushort TypeFloat = 11;
    internal const ushort TypeIfd = 13;
    internal const ushort TypeLong8 = 16;
    internal const ushort TypeIfd8 = 18;

    /// <summary>Locates the entries of the directory at an offset.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="context">The directory encoding.</param>
    /// <param name="ifdOffset">The offset of the directory from the TIFF header.</param>
    /// <param name="maxEntries">The most entries accepted.</param>
    /// <param name="entriesPosition">The absolute offset of the first entry.</param>
    /// <param name="count">The number of entries.</param>
    /// <returns><see langword="false"/> when the directory is outside the structure, empty, too large or truncated.</returns>
    internal static bool TryReadHeader(ref SniffReader reader, in TiffContext context, ulong ifdOffset, int maxEntries, out long entriesPosition, out int count)
    {
        entriesPosition = 0;
        count = 0;
        if (ifdOffset < 8 || ifdOffset >= (ulong)(context.End - context.Start))
        {
            return false;
        }

        long position = context.Start + (long)ifdOffset;
        ulong entries;
        if (context.BigTiff)
        {
            if (!reader.TryReadUInt64(position, context.BigEndian, out entries))
            {
                return false;
            }

            entriesPosition = position + 8;
        }
        else
        {
            if (!reader.TryReadUInt16(position, context.BigEndian, out ushort small))
            {
                return false;
            }

            entries = small;
            entriesPosition = position + 2;
        }

        if (entries == 0 || entries > (ulong)maxEntries)
        {
            return false;
        }

        count = (int)entries;
        return true;
    }

    /// <summary>Reads the offset of the next directory that follows the entries of a directory.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="context">The directory encoding.</param>
    /// <param name="entriesPosition">The absolute offset of the first entry.</param>
    /// <param name="count">The number of entries.</param>
    /// <param name="next">The offset of the next directory from the TIFF header; 0 for the last one.</param>
    /// <returns><see langword="false"/> when the offset is truncated.</returns>
    internal static bool TryReadNext(ref SniffReader reader, in TiffContext context, long entriesPosition, int count, out ulong next)
    {
        long position = entriesPosition + ((long)count * context.EntrySize);
        if (context.BigTiff)
        {
            return reader.TryReadUInt64(position, context.BigEndian, out next);
        }

        bool ok = reader.TryReadUInt32(position, context.BigEndian, out uint small);
        next = small;
        return ok;
    }

    /// <summary>Reads the header fields of one entry.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="context">The directory encoding.</param>
    /// <param name="position">The absolute offset of the entry.</param>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="false"/> when the entry is truncated or outside the structure.</returns>
    internal static bool TryReadEntry(ref SniffReader reader, in TiffContext context, long position, out TiffEntry entry)
    {
        entry = default;
        if (position + context.EntrySize > context.End || !reader.TryRead(position, context.EntrySize, out ReadOnlySpan<byte> bytes))
        {
            return false;
        }

        ushort tag;
        ushort type;
        ulong count;
        if (context.BigEndian)
        {
            tag = BinaryPrimitives.ReadUInt16BigEndian(bytes);
            type = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(2));
            count = context.BigTiff ? BinaryPrimitives.ReadUInt64BigEndian(bytes.Slice(4)) : BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(4));
        }
        else
        {
            tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            type = BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(2));
            count = context.BigTiff ? BinaryPrimitives.ReadUInt64LittleEndian(bytes.Slice(4)) : BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(4));
        }

        entry = new TiffEntry(tag, type, count, position + (context.BigTiff ? 12 : 8));
        return true;
    }

    /// <summary>Reads the first value of an integer entry (BYTE, SHORT, LONG, LONG8, IFD, IFD8).</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="context">The directory encoding.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="value">The first value.</param>
    /// <returns><see langword="false"/> when the type is not an integer type, the count is zero or the value is out of reach.</returns>
    internal static bool TryReadUnsigned(ref SniffReader reader, in TiffContext context, in TiffEntry entry, out ulong value)
    {
        value = 0;
        int size = entry.Type switch
        {
            TypeByte => 1,
            TypeShort => 2,
            TypeLong or TypeIfd => 4,
            TypeLong8 or TypeIfd8 => 8,
            _ => 0,
        };

        if (size == 0 || entry.Count == 0 || !TryGetDataPosition(ref reader, context, entry, size, out long position))
        {
            return false;
        }

        switch (size)
        {
            case 1:
                if (!reader.TryReadByte(position, out byte one))
                {
                    return false;
                }

                value = one;
                return true;
            case 2:
                if (!reader.TryReadUInt16(position, context.BigEndian, out ushort two))
                {
                    return false;
                }

                value = two;
                return true;
            case 4:
                if (!reader.TryReadUInt32(position, context.BigEndian, out uint four))
                {
                    return false;
                }

                value = four;
                return true;
            default:
                return reader.TryReadUInt64(position, context.BigEndian, out value);
        }
    }

    /// <summary>Reads the first value of a RATIONAL entry as a number.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="context">The directory encoding.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="value">The numerator divided by the denominator.</param>
    /// <returns><see langword="false"/> when the entry is not a RATIONAL, the denominator is zero or the value is out of reach.</returns>
    internal static bool TryReadRational(ref SniffReader reader, in TiffContext context, in TiffEntry entry, out double value)
    {
        value = 0;
        if (entry.Type != TypeRational || entry.Count == 0 || !TryGetDataPosition(ref reader, context, entry, 8, out long position)
            || !reader.TryReadUInt32(position, context.BigEndian, out uint numerator)
            || !reader.TryReadUInt32(position + 4, context.BigEndian, out uint denominator)
            || denominator == 0)
        {
            return false;
        }

        value = numerator / (double)denominator;
        return true;
    }

    /// <summary>Reads the first value of a FLOAT entry.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="context">The directory encoding.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> when the entry is not a FLOAT or the value is out of reach.</returns>
    internal static bool TryReadFloat(ref SniffReader reader, in TiffContext context, in TiffEntry entry, out double value)
    {
        value = 0;
        if (entry.Type != TypeFloat || entry.Count == 0 || !TryGetDataPosition(ref reader, context, entry, 4, out long position)
            || !reader.TryReadUInt32(position, context.BigEndian, out uint bits))
        {
            return false;
        }

        value = BitConverter.UInt32BitsToSingle(bits);
        return true;
    }

    // The value of an entry sits in its value field when it fits there, else at the offset the field holds.
    private static bool TryGetDataPosition(ref SniffReader reader, in TiffContext context, in TiffEntry entry, int elementSize, out long position)
    {
        position = 0;
        if (entry.Count > (ulong)(long.MaxValue / elementSize))
        {
            return false;
        }

        ulong total = entry.Count * (ulong)elementSize;
        if (total <= (ulong)context.InlineSize)
        {
            position = entry.ValueField;
            return true;
        }

        ulong offset;
        if (context.BigTiff)
        {
            if (!reader.TryReadUInt64(entry.ValueField, context.BigEndian, out offset))
            {
                return false;
            }
        }
        else
        {
            if (!reader.TryReadUInt32(entry.ValueField, context.BigEndian, out uint small))
            {
                return false;
            }

            offset = small;
        }

        if (offset >= (ulong)(context.End - context.Start))
        {
            return false;
        }

        position = context.Start + (long)offset;
        return true;
    }
}
