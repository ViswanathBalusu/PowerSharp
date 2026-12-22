// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>Finds the documents of an <c>SVG</c> table (OpenType 1.9.1, "SVG — The SVG (Scalable Vector Graphics) table"; FR-LYT-336).</summary>
internal static class SvgTable
{
    /// <summary>Gets the document that has a glyph.</summary>
    /// <param name="table">The table.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <returns>The document, or <see langword="null"/> when no document has the glyph or it lies outside the table.</returns>
    public static ReadOnlyMemory<byte>? Read(ReadOnlyMemory<byte> table, ushort glyphId)
    {
        ReadOnlySpan<byte> data = table.Span;
        var header = new FontDataReader(data);
        _ = header.ReadUInt16();
        long list = header.ReadUInt32();
        if (header.IsFaulted || !FontDataReader.IsRangeValid(data.Length, list, 2))
        {
            return null;
        }

        int count = new FontDataReader(data[(int)list..]).ReadUInt16();
        if (!FontDataReader.IsRangeValid(data.Length, list + 2, 12L * count))
        {
            return null;
        }

        int low = 0;
        int high = count - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            var record = new FontDataReader(data.Slice((int)list + 2 + (12 * middle), 12));
            int start = record.ReadUInt16();
            int end = record.ReadUInt16();
            if (glyphId >= start && glyphId <= end)
            {
                long offset = list + record.ReadUInt32();
                uint length = record.ReadUInt32();
                return length > 0 && FontDataReader.IsRangeValid(data.Length, offset, length) ? table.Slice((int)offset, (int)length) : null;
            }

            (low, high) = glyphId > end ? (middle + 1, high) : (low, middle - 1);
        }

        return null;
    }
}
