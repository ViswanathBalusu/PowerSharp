// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// The property tables of one shape (<c>OfficeArtFOPT</c>, <c>OfficeArtSecondaryFOPT</c> and <c>OfficeArtTertiaryFOPT</c>) as one property bag
/// (FR-PPT-137, FR-PPT-138, FR-PPT-155). The values are views on the bytes of the file;
/// nothing is copied except a preserved table.
/// </summary>
internal sealed class OfficeArtProperties
{
    /// <summary>The bytes of one property entry: the identifier with its two flags and the value or the length of the complex data.</summary>
    internal const int EntrySize = 6;

    /// <summary>The bytes of the header of an <c>IMsoArray</c>: <c>nElems</c>, <c>nElemsAlloc</c> and <c>cbElem</c>.</summary>
    internal const int ArrayHeaderSize = 6;

    private const ushort IdMask = 0x3FFF;
    private const ushort ComplexFlag = 0x8000;
    private const ushort TruncatedElement = 0xFFF0;

    // The Boolean properties of a property set are its last property, and each set has 64.
    private const ushort BooleanGroupMask = 0x3F;

    private readonly Dictionary<ushort, Entry> _entries;
    private readonly DiagnosticsReporter? _reporter;

    private OfficeArtProperties(Dictionary<ushort, Entry> entries, DiagnosticsReporter? reporter)
    {
        _entries = entries;
        _reporter = reporter;
    }

    /// <summary>A bag without properties.</summary>
    internal static OfficeArtProperties Empty { get; } = new([], null);

    /// <summary>The number of properties that the shape itself has.</summary>
    internal int Count => _entries.Count;

    /// <summary>Reads the property tables among the children of a shape container or of the drawing group container.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="container">The <c>OfficeArtSpContainer</c> or the <c>OfficeArtDggContainer</c>.</param>
    /// <param name="reporter">Receives PS2206 for a duplicate and PS2204 for complex data that runs over the table.</param>
    /// <returns>The merged tables: primary, then secondary, then tertiary, wherever they stand in the container.</returns>
    internal static OfficeArtProperties Read(RecordReader reader, in RecordEntry container, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        RecordEntry? primary = null;
        RecordEntry? secondary = null;
        RecordEntry? tertiary = null;
        foreach (RecordEntry child in reader.Children(container))
        {
            switch ((RecordType)child.Header.Type)
            {
                case RecordType.OfficeArtFOPT:
                    primary = child;
                    break;
                case RecordType.OfficeArtSecondaryFOPT:
                    secondary = child;
                    break;
                case RecordType.OfficeArtTertiaryFOPT:
                    tertiary = child;
                    break;
                default:
                    break;
            }
        }

        return Read(reader, primary, secondary, tertiary, reporter);
    }

    /// <summary>Merges the three tables of one shape in the order of FR-PPT-137.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="primary">The <c>OfficeArtFOPT</c>, or <see langword="null"/>.</param>
    /// <param name="secondary">The <c>OfficeArtSecondaryFOPT</c>, or <see langword="null"/>.</param>
    /// <param name="tertiary">The <c>OfficeArtTertiaryFOPT</c>, or <see langword="null"/>.</param>
    /// <param name="reporter">Receives PS2206 and PS2204.</param>
    /// <returns>The merged bag.</returns>
    internal static OfficeArtProperties Read(RecordReader reader, RecordEntry? primary, RecordEntry? secondary, RecordEntry? tertiary, DiagnosticsReporter reporter)
    {
        if (primary is null && secondary is null && tertiary is null)
        {
            return Empty;
        }

        var entries = new Dictionary<ushort, Entry>();
        ReadTable(reader, primary, entries, reporter);
        ReadTable(reader, secondary, entries, reporter);
        ReadTable(reader, tertiary, entries, reporter);
        return new OfficeArtProperties(entries, reporter);
    }

    /// <summary>Tells whether the shape has a property.</summary>
    /// <param name="id">The property.</param>
    /// <returns><see langword="true"/> when the property is there.</returns>
    internal bool Has(ushort id)
    {
        return _entries.ContainsKey(id);
    }

    /// <summary>Tells whether the shape itself has one of the properties of a range.</summary>
    /// <param name="first">The first identifier.</param>
    /// <param name="last">The last identifier.</param>
    /// <returns><see langword="true"/> when one is there.</returns>
    internal bool HasOwnIn(ushort first, ushort last)
    {
        foreach (ushort id in _entries.Keys)
        {
            if (id >= first && id <= last)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the value of a property that is no complex property.</summary>
    /// <param name="id">The property.</param>
    /// <param name="value">The 32 bits of the entry; for a complex property the length of its data.</param>
    /// <returns><see langword="true"/> when the property is there.</returns>
    internal bool TryGet(ushort id, out uint value)
    {
        if (TryFind(id, out Entry entry))
        {
            value = entry.Value;
            return true;
        }

        value = 0;
        return false;
    }

    /// <summary>Gets a signed value, or the default.</summary>
    /// <param name="id">The property.</param>
    /// <param name="fallback">The value of a missing property.</param>
    /// <returns>The value.</returns>
    internal int GetInt32(ushort id, int fallback)
    {
        return TryGet(id, out uint value) ? unchecked((int)value) : fallback;
    }

    /// <summary>Gets an unsigned value, or the default.</summary>
    /// <param name="id">The property.</param>
    /// <param name="fallback">The value of a missing property.</param>
    /// <returns>The value.</returns>
    internal uint GetUInt32(ushort id, uint fallback)
    {
        return TryGet(id, out uint value) ? value : fallback;
    }

    /// <summary>
    /// Gets one bit of a Boolean property group: the bit counts only when its <c>fUse</c> bit, 16 places higher, is set (FR-PPT-138).
    /// </summary>
    /// <param name="group">The Boolean property group.</param>
    /// <param name="bit">The place of the value bit, 0 to 15.</param>
    /// <returns>The value, or <see langword="null"/> when the shape does not say it.</returns>
    internal bool? GetBoolean(ushort group, int bit)
    {
        if (_entries.TryGetValue(group, out Entry entry) && (entry.Value & (0x10000u << bit)) != 0)
        {
            return (entry.Value & (1u << bit)) != 0;
        }

        return null;
    }

    /// <summary>Gets the complex data of a property.</summary>
    /// <param name="id">The property.</param>
    /// <param name="data">The bytes, a view on the file.</param>
    /// <returns><see langword="true"/> when the property is there and is complex with data.</returns>
    internal bool TryGetComplex(ushort id, out ReadOnlyMemory<byte> data)
    {
        if (TryFind(id, out Entry entry) && entry.IsComplex && !entry.Data.IsEmpty)
        {
            data = entry.Data;
            return true;
        }

        data = default;
        return false;
    }

    /// <summary>Gets a string property: UTF-16LE that ends at the first NUL.</summary>
    /// <param name="id">The property.</param>
    /// <returns>The string, or <see langword="null"/> when the property is missing or empty.</returns>
    internal string? GetString(ushort id)
    {
        if (!TryGetComplex(id, out ReadOnlyMemory<byte> data))
        {
            return null;
        }

        string text = Encoding.Unicode.GetString(data.Span[..(data.Length & ~1)]);
        int end = text.IndexOf('\0', StringComparison.Ordinal);
        text = end < 0 ? text : text[..end];
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// Gets an <c>IMsoArray</c> property. The element count and the element size are checked against the bytes that exist before anything is made
    /// of them; an array that does not fit is ignored with PS2204 (FR-PPT-155).
    /// </summary>
    /// <param name="id">The property.</param>
    /// <param name="elementSize">The size that the elements must have, in bytes, after the 0xFFF0 form is resolved; 0 accepts any size.</param>
    /// <param name="array">The array.</param>
    /// <returns><see langword="true"/> when the array is there and is consistent.</returns>
    internal bool TryGetArray(ushort id, int elementSize, out OfficeArtArray array)
    {
        array = default;
        if (!TryFind(id, out Entry entry) || !entry.IsComplex || entry.Value == 0)
        {
            return false;
        }

        ReadOnlySpan<byte> data = entry.Data.Span;
        if (data.Length >= ArrayHeaderSize)
        {
            int count = BinaryPrimitives.ReadUInt16LittleEndian(data);
            ushort stated = BinaryPrimitives.ReadUInt16LittleEndian(data[4..]);
            bool truncated = stated == TruncatedElement;
            int size = truncated ? 4 : stated;
            if (size > 0 && (elementSize == 0 || size == elementSize || truncated) && ((long)count * size) + ArrayHeaderSize <= data.Length)
            {
                array = new OfficeArtArray(entry.Data.Slice(ArrayHeaderSize, count * size), count, size, truncated);
                return true;
            }
        }

        if (_reporter is not null)
        {
            Report(_reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, entry.Offset, id);
        }

        return false;
    }

    /// <summary>
    /// Writes the properties of the shape that the model does not hold as one <c>OfficeArtFOPT</c> record, in ascending order, with their complex
    /// data (FR-PPT-154).
    /// </summary>
    /// <returns>The record with its header, or an empty array when everything is mapped.</returns>
    internal byte[] EncodeUnmapped()
    {
        var ids = new List<ushort>();
        long complex = 0;
        foreach ((ushort id, Entry entry) in _entries)
        {
            if (!PropertyIds.IsMapped(id))
            {
                ids.Add(id);
                complex += entry.IsComplex ? entry.Data.Length : 0;
            }
        }

        if (ids.Count == 0)
        {
            return [];
        }

        ids.Sort();
        int table = ids.Count * EntrySize;
        byte[] bytes = new byte[checked(RecordHeader.Size + table + (int)complex)];
        Span<byte> span = bytes;
        BinaryPrimitives.WriteUInt16LittleEndian(span, (ushort)(3 | ((ids.Count & RecordHeader.MaxInstance) << 4)));
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], (ushort)RecordType.OfficeArtFOPT);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)(bytes.Length - RecordHeader.Size));
        Span<byte> entries = span.Slice(RecordHeader.Size, table);
        Span<byte> data = span[(RecordHeader.Size + table)..];
        foreach (ushort id in ids)
        {
            Entry entry = _entries[id];
            BinaryPrimitives.WriteUInt16LittleEndian(entries, entry.RawId);
            BinaryPrimitives.WriteUInt32LittleEndian(entries[2..], entry.IsComplex ? (uint)entry.Data.Length : entry.Value);
            entries = entries[EntrySize..];
            if (entry.IsComplex)
            {
                entry.Data.Span.CopyTo(data);
                data = data[entry.Data.Length..];
            }
        }

        return bytes;
    }

    private static void ReadTable(RecordReader reader, RecordEntry? record, Dictionary<ushort, Entry> entries, DiagnosticsReporter reporter)
    {
        if (record is not RecordEntry table)
        {
            return;
        }

        ReadOnlySequence<byte> body = reader.Body(table);
        ReadOnlyMemory<byte> bytes = body.IsSingleSegment ? body.First : body.ToArray();
        int count = Math.Min((int)table.Header.Instance, bytes.Length / EntrySize);
        if (count < table.Header.Instance)
        {
            Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, table.Offset, 0);
        }

        // The complex data of the properties stands behind the table, in the order of the table.
        int position = count * EntrySize;
        var seen = new HashSet<ushort>(count);
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = bytes.Span.Slice(i * EntrySize, EntrySize);
            ushort raw = BinaryPrimitives.ReadUInt16LittleEndian(entry);
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(entry[2..]);
            ushort id = (ushort)(raw & IdMask);
            long offset = table.BodyOffset + (i * EntrySize);
            ReadOnlyMemory<byte> data = default;
            if ((raw & ComplexFlag) != 0)
            {
                int length = (int)Math.Min(value, (uint)(bytes.Length - position));
                if (length < value)
                {
                    Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, offset, id);
                }

                if (IsWithoutHeader(id, bytes.Span[position..], length))
                {
                    length += ArrayHeaderSize;
                }

                data = bytes.Slice(position, length);
                position += length;
            }

            if (!seen.Add(id))
            {
                Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, offset, id);
            }
            else if ((id & BooleanGroupMask) == BooleanGroupMask && entries.TryGetValue(id, out Entry earlier))
            {
                // PowerPoint spreads the Booleans of one group over the tables; each table states the bits with their fUse bit.
                uint stated = value & 0xFFFF0000;
                stated |= stated >> 16;
                value = (earlier.Value & ~stated) | (value & stated);
            }

            entries[id] = new Entry(raw, value, data, offset);
        }
    }

    // PowerPoint writes some arrays with the size of the elements alone as the length; the six bytes of the header are there but not counted.
    private static bool IsWithoutHeader(ushort id, ReadOnlySpan<byte> rest, int length)
    {
        if (!PropertyIds.IsArray(id) || length == 0 || rest.Length - length < ArrayHeaderSize)
        {
            return false;
        }

        int count = BinaryPrimitives.ReadUInt16LittleEndian(rest);
        ushort stated = BinaryPrimitives.ReadUInt16LittleEndian(rest[4..]);
        return (long)count * (stated == TruncatedElement ? 4 : stated) == length;
    }

    private static void Report(DiagnosticsReporter reporter, DiagnosticDescriptor descriptor, long offset, ushort id)
    {
        DocumentReports.Report(reporter, descriptor, offset, "OfficeArtFOPT/" + id.ToString("X4", CultureInfo.InvariantCulture));
    }

    private bool TryFind(ushort id, out Entry entry)
    {
        return _entries.TryGetValue(id, out entry);
    }

    private readonly record struct Entry(ushort RawId, uint Value, ReadOnlyMemory<byte> Data, long Offset)
    {
        internal bool IsComplex => (RawId & ComplexFlag) != 0;
    }
}

/// <summary>The checked elements of an <c>IMsoArray</c>.</summary>
/// <param name="Data">The bytes of the elements.</param>
/// <param name="Count">The number of elements.</param>
/// <param name="ElementSize">The bytes of one element.</param>
/// <param name="IsTruncated">Whether <c>cbElem</c> was 0xFFF0: 8-byte elements stored as their low 16-bit halves.</param>
internal readonly record struct OfficeArtArray(ReadOnlyMemory<byte> Data, int Count, int ElementSize, bool IsTruncated)
{
    /// <summary>Gets the bytes of one element.</summary>
    /// <param name="index">The index, below <see cref="Count"/>.</param>
    /// <returns>The bytes.</returns>
    internal ReadOnlySpan<byte> this[int index] => Data.Span.Slice(index * ElementSize, ElementSize);

    /// <summary>Reads an element that is one pair of coordinates: two <c>int32</c>, or two <c>int16</c> in the truncated form.</summary>
    /// <param name="index">The index, below <see cref="Count"/>.</param>
    /// <returns>The pair.</returns>
    internal (int X, int Y) GetPoint(int index)
    {
        ReadOnlySpan<byte> element = this[index];
        return element.Length < 8
            ? (BinaryPrimitives.ReadInt16LittleEndian(element), BinaryPrimitives.ReadInt16LittleEndian(element[2..]))
            : (BinaryPrimitives.ReadInt32LittleEndian(element), BinaryPrimitives.ReadInt32LittleEndian(element[4..]));
    }
}
