// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// Walks the extra field area of a ZIP header: a sequence of fields with a 16-bit header id, a 16-bit data size and the data (APPNOTE 4.5.1
/// and 4.5.2).
/// </summary>
/// <remarks>
/// The walk is lenient on purpose. A field that is cut off by the end of the area ends the walk, and the bytes after it are not a field:
/// writers pad the area or write garbage, and the unknown fields of the area are not the pre-scan's business. Whoever needs a particular
/// field treats its absence as the rule of its own requirement says.
/// </remarks>
internal static class ZipExtraFields
{
    /// <summary>The length of a field header: the id and the data size.</summary>
    public const int HeaderLength = 4;

    /// <summary>
    /// Finds the first field with an id.
    /// </summary>
    /// <param name="area">The extra field area of a header.</param>
    /// <param name="id">The header id to look for.</param>
    /// <param name="data">The data of the field, without its header; empty when the field is not found.</param>
    /// <returns><see langword="true"/> when a complete field with the id exists in the area.</returns>
    public static bool TryFind(ReadOnlySpan<byte> area, ushort id, out ReadOnlySpan<byte> data)
    {
        return TryFind(area, id, 0, out data, out _);
    }

    /// <summary>
    /// Finds the first field with an id at or after a position, so that the caller can go on to the next field with the same id.
    /// </summary>
    /// <param name="area">The extra field area of a header.</param>
    /// <param name="id">The header id to look for.</param>
    /// <param name="start">The position in <paramref name="area"/> where the walk starts; it must be the start of a field.</param>
    /// <param name="data">The data of the field, without its header; empty when the field is not found.</param>
    /// <param name="next">The position after the field that was found; the end of the area when no field was found.</param>
    /// <returns><see langword="true"/> when a complete field with the id exists from <paramref name="start"/> on.</returns>
    public static bool TryFind(ReadOnlySpan<byte> area, ushort id, int start, out ReadOnlySpan<byte> data, out int next)
    {
        int position = start;
        while (area.Length - position >= HeaderLength)
        {
            ushort fieldId = BinaryPrimitives.ReadUInt16LittleEndian(area[position..]);
            int size = BinaryPrimitives.ReadUInt16LittleEndian(area[(position + 2)..]);
            int dataStart = position + HeaderLength;
            if (size > area.Length - dataStart)
            {
                break;
            }

            position = dataStart + size;
            if (fieldId == id)
            {
                data = area.Slice(dataStart, size);
                next = position;
                return true;
            }
        }

        data = default;
        next = area.Length;
        return false;
    }
}
