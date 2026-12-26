// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// Writes standalone sfnt font programs (OpenType 1.9.1, "Table directory" and "Calculating checksums"; chapter 12 FR-LYT-025): the
/// offset table, the table records sorted by tag, the tables at 4-byte boundaries padded with zeros, every table checksum and the
/// <c>checkSumAdjustment</c> of <c>head</c>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Extract"/> builds the program of one face of a collection from the tables that face lists, so that the result is a
/// single font that any sfnt reader opens. A <c>DSIG</c> table is left out: its signature covers the original file and would not
/// verify. The table bytes are copied as they are; only the checksums and <c>checkSumAdjustment</c> are computed anew. The output
/// depends only on the input tables (C8).
/// </para>
/// </remarks>
internal static class FontProgramBuilder
{
    /// <summary>The value that the checksum of a whole font plus <c>checkSumAdjustment</c> equals.</summary>
    public const uint ChecksumMagic = 0xB1B0AFBA;

    /// <summary>Builds the standalone program of the face of a directory from the tables it lists, without <c>DSIG</c>.</summary>
    /// <param name="directory">The directory of the face, of a single font or of a face of a collection.</param>
    /// <param name="reporter">The reporter that receives PS1201 when the program would exceed <c>Font.MaxFileSize</c>.</param>
    /// <returns>The bytes of the program.</returns>
    /// <exception cref="CorruptDocumentException">The tables together are larger than <c>Font.MaxFileSize</c> (PS1201, reported first).</exception>
    public static byte[] Extract(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reporter);
        var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>(directory.Count);
        long total = 0;
        foreach (SfntTableRecord record in directory.Records)
        {
            if (record.Tag == SfntTag.Dsig)
            {
                continue;
            }

            total += (record.Length + 3L) & ~3L;
            if (total > TableSource.MaxFileSize)
            {
                FontFaults.ThrowUnusable(reporter, directory.Source.Name, null, "The standalone font of the face would be larger than Font.MaxFileSize (512 MiB).");
            }

            ReadOnlyMemory<byte> data = directory.Source.TryGetTable(record, out ReadOnlyMemory<byte> table) ? table : ReadOnlyMemory<byte>.Empty;
            tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(record.Tag, data));
        }

        return Build(directory.SfntVersion, tables);
    }

    /// <summary>Builds an sfnt font program from tables.</summary>
    /// <param name="sfntVersion">The <c>sfntVersion</c>: <c>0x00010000</c>, <c>true</c> or <c>OTTO</c>.</param>
    /// <param name="tables">The tables by tag; at most <see cref="SfntDirectory.MaxTables"/>, each tag once. Their order does not matter.</param>
    /// <returns>The bytes of the program.</returns>
    /// <exception cref="ArgumentException">There are no tables or more than <see cref="SfntDirectory.MaxTables"/>, a tag repeats, or the program would be larger than <c>Font.MaxFileSize</c>.</exception>
    public static byte[] Build(uint sfntVersion, IReadOnlyList<KeyValuePair<uint, ReadOnlyMemory<byte>>> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        int count = tables.Count;
        if (count is 0 or > SfntDirectory.MaxTables)
        {
            throw new ArgumentException("A font program has 1 to 512 tables.", nameof(tables));
        }

        var sorted = new KeyValuePair<uint, ReadOnlyMemory<byte>>[count];
        for (int i = 0; i < count; i++)
        {
            sorted[i] = tables[i];
        }

        Array.Sort(sorted, static (left, right) => left.Key.CompareTo(right.Key));
        long length = SfntDirectory.OffsetTableLength + ((long)count * SfntDirectory.TableRecordLength);
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && sorted[i].Key == sorted[i - 1].Key)
            {
                throw new ArgumentException("A tag is listed twice.", nameof(tables));
            }

            length += (sorted[i].Value.Length + 3L) & ~3L;
        }

        if (length > TableSource.MaxFileSize)
        {
            throw new ArgumentException("The font program would be larger than Font.MaxFileSize (512 MiB).", nameof(tables));
        }

        byte[] output = new byte[length];
        Span<byte> span = output;
        int entrySelector = BitOperations.Log2((uint)count);
        int searchRange = (1 << entrySelector) * SfntDirectory.TableRecordLength;
        BinaryPrimitives.WriteUInt32BigEndian(span, sfntVersion);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(6), (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(8), (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(10), (ushort)((count * SfntDirectory.TableRecordLength) - searchRange));

        int position = SfntDirectory.OffsetTableLength + (count * SfntDirectory.TableRecordLength);
        int headAdjustment = -1;
        uint tableSum = 0;
        for (int i = 0; i < count; i++)
        {
            (uint tag, ReadOnlyMemory<byte> data) = sorted[i];
            Span<byte> table = span.Slice(position, data.Length);
            data.Span.CopyTo(table);
            if (tag == SfntTag.Head && data.Length >= 12)
            {
                table.Slice(8, 4).Clear();
                headAdjustment = position + 8;
            }

            Span<byte> record = span.Slice(SfntDirectory.OffsetTableLength + (i * SfntDirectory.TableRecordLength), SfntDirectory.TableRecordLength);
            BinaryPrimitives.WriteUInt32BigEndian(record, tag);
            uint checksum = SfntDirectory.ComputeChecksum(table);
            tableSum = unchecked(tableSum + checksum);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(4), checksum);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(8), (uint)position);
            BinaryPrimitives.WriteUInt32BigEndian(record.Slice(12), (uint)data.Length);
            position += (data.Length + 3) & ~3;
        }

        if (headAdjustment >= 0)
        {
            // The tables start at multiples of 4 bytes, so the checksum of the font is the sum of theirs and that of the directory.
            uint directorySum = SfntDirectory.ComputeChecksum(span.Slice(0, SfntDirectory.OffsetTableLength + (count * SfntDirectory.TableRecordLength)));
            BinaryPrimitives.WriteUInt32BigEndian(span.Slice(headAdjustment), unchecked(ChecksumMagic - directorySum - tableSum));
        }

        return output;
    }
}
