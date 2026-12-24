// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Tiff;

/// <summary>Where the values of one IFD entry are. The values are read from the data when they are asked for.</summary>
/// <param name="Type">The field type.</param>
/// <param name="Count">The number of values, all of which lie inside the data.</param>
/// <param name="Offset">Where the first value is.</param>
internal readonly record struct TiffField(int Type, int Count, int Offset);

/// <summary>
/// The structure of a TIFF file (TIFF 6.0 section 2 and the BigTIFF design): byte order, classic or 8-byte offsets, and the chain of
/// image file directories, followed with loop detection (spec 14 FR-IMG-330, FR-IMG-331).
/// </summary>
internal readonly ref struct TiffReader
{
    private readonly ReadOnlySpan<byte> _data;

    private TiffReader(ReadOnlySpan<byte> data, bool bigEndian, bool big)
    {
        _data = data;
        BigEndian = bigEndian;
        Big = big;
    }

    internal bool BigEndian { get; }

    internal bool Big { get; }

    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Tiff));

    /// <summary>Reads the header; returns the offset of the first IFD.</summary>
    internal static TiffReader Open(ReadOnlySpan<byte> data, DecodeRequest request, out long firstDirectory)
    {
        if (data.Length >= 8 && ((data[0] == 'I' && data[1] == 'I') || (data[0] == 'M' && data[1] == 'M')))
        {
            bool bigEndian = data[0] == 'M';
            var classic = new TiffReader(data, bigEndian, false);
            int version = classic.U16(2);
            if (version == 42)
            {
                firstDirectory = classic.U32(4);
                return classic;
            }

            if (version == 43 && data.Length >= 16 && classic.U16(4) == 8 && classic.U16(6) == 0)
            {
                var big = new TiffReader(data, bigEndian, true);
                firstDirectory = big.U64(8);
                return big;
            }
        }

        firstDirectory = 0;
        request.Fail(ImageFormat.Tiff, "The data is not a TIFF file or ends inside its header.", data.Length);
        return default;
    }

    /// <summary>
    /// The pages: the directories of the chain without the reduced-resolution ones (FR-IMG-339), or all of them when there is no
    /// other.
    /// </summary>
    internal List<Dictionary<int, TiffField>> ReadPages(long offset, DecodeRequest request)
    {
        var pages = new List<Dictionary<int, TiffField>>();
        var reduced = new List<Dictionary<int, TiffField>>();
        var visited = new HashSet<long>();
        int countBytes = Big ? 8 : 2;
        int entryBytes = Big ? 20 : 12;
        while (offset != 0)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            if (offset < 8 || offset > _data.Length - countBytes || !visited.Add(offset))
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location, deduplicationKey: "ifd-chain");
                break;
            }

            if (visited.Count > request.Limits.MaxTiffPages)
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location, deduplicationKey: "pages");
                break;
            }

            int at = (int)offset;
            long declared = Big ? U64(at) : U16(at);
            at += countBytes;
            long present = Math.Min(declared, (_data.Length - at) / entryBytes);
            if (present > request.Limits.MaxIfdEntries)
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, Location, deduplicationKey: "entries");
                present = request.Limits.MaxIfdEntries;
            }

            var entries = new Dictionary<int, TiffField>((int)present);
            for (int i = 0; i < present; i++)
            {
                ReadEntry(at + (i * entryBytes), entries, request);
            }

            bool isReduced = entries.TryGetValue(TiffTags.NewSubfileType, out TiffField kind) && (Value(kind, 0) & 1) != 0;
            (isReduced ? reduced : pages).Add(entries);

            long nextAt = at + (declared > (_data.Length - at) / entryBytes ? _data.Length : declared * entryBytes);
            int nextBytes = Big ? 8 : 4;
            if (nextAt > _data.Length - nextBytes)
            {
                request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location, deduplicationKey: "ifd-chain");
                break;
            }

            offset = Big ? U64((int)nextAt) : U32((int)nextAt);
        }

        return pages.Count > 0 ? pages : reduced;
    }

    /// <summary>One value of an integer field; values that do not fit in a <see cref="long"/> become its maximum.</summary>
    internal long Value(TiffField field, int index)
    {
        int at = field.Offset + (index * Size(field.Type));
        return field.Type switch
        {
            1 or 2 or 6 or 7 => _data[at],
            3 or 8 => U16(at),
            4 or 9 or 13 => U32(at),
            16 or 17 or 18 => U64(at),
            _ => 0,
        };
    }

    /// <summary>One value of a RATIONAL field, or of an integer field.</summary>
    internal double Rational(TiffField field, int index)
    {
        if (field.Type is not (5 or 10))
        {
            return Value(field, index);
        }

        int at = field.Offset + (index * 8);
        long numerator = field.Type == 5 ? U32(at) : (int)U32(at);
        long denominator = field.Type == 5 ? U32(at + 4) : (int)U32(at + 4);
        return denominator == 0 ? 0 : (double)numerator / denominator;
    }

    /// <summary>One value of a field of any numeric type, signed and floating-point ones included.</summary>
    internal double Number(TiffField field, int index)
    {
        int at = field.Offset + (index * Size(field.Type));
        return field.Type switch
        {
            6 => (sbyte)_data[at],
            8 => (short)U16(at),
            9 => (int)U32(at),
            11 => BitConverter.UInt32BitsToSingle(U32(at)),
            12 => BigEndian ? BinaryPrimitives.ReadDoubleBigEndian(_data[at..]) : BinaryPrimitives.ReadDoubleLittleEndian(_data[at..]),
            17 => BigEndian ? BinaryPrimitives.ReadInt64BigEndian(_data[at..]) : BinaryPrimitives.ReadInt64LittleEndian(_data[at..]),
            _ => Rational(field, index),
        };
    }

    /// <summary>The bytes of a field whose values are bytes.</summary>
    internal ReadOnlySpan<byte> Bytes(TiffField field)
    {
        return Size(field.Type) == 1 ? _data.Slice(field.Offset, field.Count) : default;
    }

    internal ushort U16(int at)
    {
        return BigEndian ? BinaryPrimitives.ReadUInt16BigEndian(_data[at..]) : BinaryPrimitives.ReadUInt16LittleEndian(_data[at..]);
    }

    private static int Size(int type)
    {
        return type switch
        {
            1 or 2 or 6 or 7 => 1,
            3 or 8 => 2,
            4 or 9 or 11 or 13 => 4,
            5 or 10 or 12 or 16 or 17 or 18 => 8,
            _ => 0,
        };
    }

    private uint U32(int at)
    {
        return BigEndian ? BinaryPrimitives.ReadUInt32BigEndian(_data[at..]) : BinaryPrimitives.ReadUInt32LittleEndian(_data[at..]);
    }

    private long U64(int at)
    {
        ulong value = BigEndian ? BinaryPrimitives.ReadUInt64BigEndian(_data[at..]) : BinaryPrimitives.ReadUInt64LittleEndian(_data[at..]);
        return value > long.MaxValue ? long.MaxValue : (long)value;
    }

    private void ReadEntry(int at, Dictionary<int, TiffField> entries, DecodeRequest request)
    {
        int tag = U16(at);
        int type = U16(at + 2);
        int size = Size(type);
        if (size == 0)
        {
            // An unknown type: readers skip the entry (TIFF 6.0 section 2).
            return;
        }

        long count = Big ? U64(at + 4) : U32(at + 4);
        int valueAt = at + (Big ? 12 : 8);
        long offset = valueAt;
        if (count > (Big ? 8 : 4) / size)
        {
            offset = Big ? U64(valueAt) : U32(valueAt);
        }

        if (count < 1 || offset < 0 || offset > _data.Length || count > (_data.Length - offset) / size)
        {
            request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location, deduplicationKey: "ifd-entry");
            return;
        }

        entries[tag] = new TiffField(type, (int)count, (int)offset);
    }
}
