// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>
/// Reads cross-reference streams (ISO 32000-2 section 7.5.8, spec 31 FR-IMP-043) for the <see cref="TrailerChain"/>, also those that <c>/XRefStm</c> names in
/// hybrid-reference files (FR-IMP-044).
/// </summary>
/// <remarks>
/// <para>
/// A row holds the fields that <c>/W</c> gives the widths of, each 0 to 8 bytes; a field of width 0 has its default: type 1, and 0 for the others. Fields
/// after the third are skipped. <c>/Index</c> is <c>[0 Size]</c> when it is absent. An object listed twice takes its later row, as in a table.
/// </para>
/// <para>
/// Tolerated with one PS3104 for the section: a row whose type the standard does not define, whose offset is 0 or whose numbers are out of range (read as
/// free), and rows that <c>/Index</c> does not name. The stream is damaged, and the file is then repaired by scanning, when it is not a stream of
/// <c>/Type /XRef</c>, when <c>/W</c> or <c>/Index</c> cannot be used, or when it holds fewer rows than <c>/Index</c> says. The rows are counted before
/// anything is allocated for them.
/// </para>
/// </remarks>
internal sealed class XrefStreamReader : IXrefStreamReader
{
    private const int MaxFieldBytes = 8;

    // The standard defines three fields; a few more can be skipped.
    private const int MaxFields = 16;

    /// <summary>Gets the reader, which has no state.</summary>
    public static XrefStreamReader Instance { get; } = new();

    /// <inheritdoc />
    public bool TryRead(ReadOnlySpan<byte> file, long offset, PdfNameTable names, LimitGuard guard, PdfImportLimits limits, out XrefStreamSection? section)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(limits);
        section = null;
        if (offset < 0 || offset >= file.Length)
        {
            return false;
        }

        var parser = new PdfObjectParser(file, names, guard, limits);
        parser.Seek((int)offset);
        if (!parser.TryReadIndirectObject(out PdfIndirectObject indirect)
            || indirect.Value is not PdfStream stream
            || stream.Dictionary.Get("Type"u8)?.AsName() is not { } type
            || !type.Equals("XRef"u8)
            || !TryReadWidths(stream.Dictionary, out int[] widths, out int rowLength))
        {
            return false;
        }

        // The data is not encrypted (section 7.5.8.2), and the values of the dictionary are direct objects.
        byte[] encoded = file.Slice((int)stream.DataOffset, (int)stream.DataLength).ToArray();
        ReadOnlySpan<byte> data = new FilterPipeline(guard, limits).Decode(stream.Dictionary, encoded).Data.Span;
        long rows = data.Length / rowLength;
        if (!TryReadIndex(stream.Dictionary, rows, out List<(int First, int Count)> ranges, out long listed) || listed > rows)
        {
            return false;
        }

        _ = guard.Check(limits[PdfLimitKind.MaxObjects], listed);
        int tolerated = listed < rows ? 1 : 0;
        var entries = new SortedDictionary<int, PdfXrefEntry>();
        int position = 0;
        foreach ((int first, int count) in ranges)
        {
            for (int i = 0; i < count; i++)
            {
                guard.Tick();
                PdfXrefEntry entry = ReadRow(data.Slice(position, rowLength), widths, ref tolerated);
                position += rowLength;
                if (first + i > 0)
                {
                    entries[first + i] = entry;
                }
            }
        }

        if (tolerated > 0)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered, count: tolerated);
        }

        var result = new XrefStreamEntry[entries.Count];
        int next = 0;
        foreach (KeyValuePair<int, PdfXrefEntry> entry in entries)
        {
            result[next++] = new XrefStreamEntry(entry.Key, entry.Value);
        }

        section = new XrefStreamSection(offset, stream.Dictionary, result);
        return true;
    }

    private static bool TryReadWidths(PdfDictionary dictionary, out int[] widths, out int rowLength)
    {
        widths = [];
        rowLength = 0;
        if (dictionary.Get("W"u8)?.AsArray() is not { Count: >= 3 and <= MaxFields } array)
        {
            return false;
        }

        widths = new int[array.Count];
        for (int i = 0; i < widths.Length; i++)
        {
            if (array.Items[i].AsInteger() is not { } width || width is < 0 or > MaxFieldBytes)
            {
                return false;
            }

            widths[i] = (int)width;
            rowLength += (int)width;
        }

        return rowLength > 0;
    }

    private static bool TryReadIndex(PdfDictionary dictionary, long rows, out List<(int First, int Count)> ranges, out long listed)
    {
        ranges = [];
        listed = 0;
        if (dictionary.Get("Index"u8) is not { } index)
        {
            // Without /Size too, the rows themselves say how many there are; the chain corrects /Size.
            long size = dictionary.Get("Size"u8)?.AsInteger() ?? rows;
            if (size is < 0 or > int.MaxValue)
            {
                return false;
            }

            ranges.Add((0, (int)size));
            listed = size;
            return true;
        }

        if (index.AsArray() is not { } array || array.Count % 2 != 0)
        {
            return false;
        }

        for (int i = 0; i < array.Count; i += 2)
        {
            if (array.Items[i].AsInteger() is not { } first || array.Items[i + 1].AsInteger() is not { } count
                || first < 0 || count < 0 || first > int.MaxValue || count > int.MaxValue || first + count > int.MaxValue)
            {
                return false;
            }

            ranges.Add(((int)first, (int)count));
            listed += count;
        }

        return true;
    }

    private static PdfXrefEntry ReadRow(ReadOnlySpan<byte> row, ReadOnlySpan<int> widths, ref int tolerated)
    {
        ulong type = widths[0] == 0 ? 1 : ReadField(row, widths[0]);
        ulong second = ReadField(row[widths[0]..], widths[1]);
        ulong third = ReadField(row[(widths[0] + widths[1])..], widths[2]);
        switch (type)
        {
            case 0:
                return PdfXrefEntry.Free;

            // Nothing can be at offset 0, where the header is.
            case 1 when second is > 0 and <= long.MaxValue && third <= int.MaxValue:
                return PdfXrefEntry.InUse((long)second, (int)third);

            case 2 when second is > 0 and <= int.MaxValue && third <= int.MaxValue:
                return PdfXrefEntry.Compressed((int)second, (int)third);

            default:
                // Section 7.5.8.3: a reference to an entry of another type is a reference to the null object.
                tolerated++;
                return PdfXrefEntry.Free;
        }
    }

    private static ulong ReadField(ReadOnlySpan<byte> bytes, int width)
    {
        ulong value = 0;
        foreach (byte part in bytes[..width])
        {
            value = (value << 8) | part;
        }

        return value;
    }
}
