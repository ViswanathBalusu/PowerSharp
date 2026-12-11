// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Layout;

/// <summary>
/// Bounds-safe big-endian reads at absolute positions of a table (OpenType 1.9.1, "Data types"). A read outside the data returns
/// zero, so that accessors of validated structures never throw even when they are called with indexes the font does not have.
/// </summary>
internal static class LayoutData
{
    /// <summary>The value of a null <c>Offset16</c> or <c>Offset32</c>, and of a position that does not exist.</summary>
    public const int None = -1;

    /// <summary>Reads a <c>uint16</c>.</summary>
    /// <param name="data">The table.</param>
    /// <param name="position">The position from the start of the table.</param>
    /// <returns>The value, or 0 outside the data.</returns>
    public static ushort U16(ReadOnlySpan<byte> data, long position)
    {
        return FontDataReader.IsRangeValid(data.Length, position, 2) ? BinaryPrimitives.ReadUInt16BigEndian(data.Slice((int)position)) : (ushort)0;
    }

    /// <summary>Reads an <c>int16</c> (also <c>FWORD</c> and <c>F2DOT14</c> in raw form).</summary>
    /// <param name="data">The table.</param>
    /// <param name="position">The position from the start of the table.</param>
    /// <returns>The value, or 0 outside the data.</returns>
    public static short S16(ReadOnlySpan<byte> data, long position)
    {
        return unchecked((short)U16(data, position));
    }

    /// <summary>Reads a <c>uint32</c> (also <c>Offset32</c> and <c>Tag</c>).</summary>
    /// <param name="data">The table.</param>
    /// <param name="position">The position from the start of the table.</param>
    /// <returns>The value, or 0 outside the data.</returns>
    public static uint U32(ReadOnlySpan<byte> data, long position)
    {
        return FontDataReader.IsRangeValid(data.Length, position, 4) ? BinaryPrimitives.ReadUInt32BigEndian(data.Slice((int)position)) : 0u;
    }

    /// <summary>Tells whether <paramref name="length"/> bytes at <paramref name="position"/> lie inside the data.</summary>
    /// <param name="data">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="length">The number of bytes.</param>
    /// <returns><see langword="true"/> when the range is inside the data.</returns>
    public static bool Fits(ReadOnlySpan<byte> data, long position, long length)
    {
        return FontDataReader.IsRangeValid(data.Length, position, length);
    }

    /// <summary>Resolves an <c>Offset16</c> field: the field is read at <paramref name="fieldPosition"/> and counts from <paramref name="basePosition"/>.</summary>
    /// <param name="data">The table.</param>
    /// <param name="basePosition">The start of the structure the offset counts from.</param>
    /// <param name="fieldPosition">The position of the field.</param>
    /// <returns>The absolute position, <see cref="None"/> for a null offset; the target is not checked.</returns>
    public static long Offset16(ReadOnlySpan<byte> data, long basePosition, long fieldPosition)
    {
        ushort offset = U16(data, fieldPosition);
        return offset == 0 ? None : basePosition + offset;
    }

    /// <summary>Resolves an <c>Offset32</c> field; see <see cref="Offset16"/>.</summary>
    /// <param name="data">The table.</param>
    /// <param name="basePosition">The start of the structure the offset counts from.</param>
    /// <param name="fieldPosition">The position of the field.</param>
    /// <returns>The absolute position, <see cref="None"/> for a null offset; the target is not checked.</returns>
    public static long Offset32(ReadOnlySpan<byte> data, long basePosition, long fieldPosition)
    {
        uint offset = U32(data, fieldPosition);
        return offset == 0 ? None : basePosition + offset;
    }

    /// <summary>Formats an index for a structure path.</summary>
    /// <param name="name">The name of the structure.</param>
    /// <param name="index">The index.</param>
    /// <returns>A text such as <c>Lookup[3]</c>.</returns>
    public static string Indexed(string name, int index)
    {
        return name + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
    }
}

/// <summary>
/// The data of one layout table (<c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c>, <c>MATH</c>) and where its faults are reported: PS1202 with
/// the file offset and a structure path such as <c>face 0/GSUB/LookupList/Lookup[3]/Subtable[0]</c> (chapter 12 section 6.1.1).
/// </summary>
/// <remarks>
/// <para>
/// The context also holds the validation budget of the table. Offsets let many structures share bytes, so walking every structure
/// can cost far more than the size of the table (thousands of lookups that all point at one large subtable). Each validation step
/// charges the budget; when it is spent, the structure being validated and every later one are ignored with PS1202. The budget is
/// <see cref="OperationsPerByte"/> operations per byte of the table and at least <see cref="MinimumOperations"/>, which no
/// well-formed font approaches. Chapter 12 section 8.2 catalogues no limit for this; the constants stand in for one.
/// </para>
/// <para>The context is thread-safe: lazily parsed structures report through it from any thread.</para>
/// </remarks>
internal sealed class LayoutContext
{
    /// <summary>The validation operations allowed per byte of the table.</summary>
    public const long OperationsPerByte = 64;

    /// <summary>The validation operations allowed for any table, however small.</summary>
    public const long MinimumOperations = 1L << 20;

    private long _operations;

    /// <summary>Initializes a context.</summary>
    /// <param name="data">The table data.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <param name="partName">The name of the font file for diagnostics, or <see langword="null"/>.</param>
    /// <param name="tableOffset">The offset of the table in the file, added to positions in diagnostics.</param>
    /// <param name="structure">The name of the table in diagnostics, such as <c>face 0/GSUB</c>.</param>
    public LayoutContext(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? partName, long tableOffset, string structure)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(structure);
        Data = data;
        Reporter = reporter;
        PartName = partName;
        TableOffset = tableOffset;
        Structure = structure;
        _operations = Math.Max(MinimumOperations, data.Length * OperationsPerByte);
    }

    /// <summary>Makes the context of a table of a face, reading the table on first use (FR-LYT-003).</summary>
    /// <param name="directory">The table directory of the face.</param>
    /// <param name="tag">The table tag.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <returns>The context, or <see langword="null"/> when the face has no such table or it is empty.</returns>
    public static LayoutContext? ForTable(SfntDirectory directory, uint tag, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!directory.TryGetRecord(tag, out SfntTableRecord record) || !directory.Source.TryGetTable(record, out ReadOnlyMemory<byte> data) || data.IsEmpty)
        {
            return null;
        }

        string structure = "face " + directory.FaceIndex.ToString(CultureInfo.InvariantCulture) + "/" + record.TagText;
        return new LayoutContext(data, reporter, directory.Source.Name, record.Offset, structure);
    }

    /// <summary>Gets the table data.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the table data as a span.</summary>
    public ReadOnlySpan<byte> Span => Data.Span;

    /// <summary>Gets the length of the table.</summary>
    public int Length => Data.Length;

    /// <summary>Gets the reporter.</summary>
    public DiagnosticsReporter Reporter { get; }

    /// <summary>Gets the name of the font file for diagnostics, or <see langword="null"/>.</summary>
    public string? PartName { get; }

    /// <summary>Gets the offset of the table in the file.</summary>
    public long TableOffset { get; }

    /// <summary>Gets the name of the table in diagnostics.</summary>
    public string Structure { get; }

    /// <summary>Gets a value indicating whether the validation budget is spent.</summary>
    public bool IsBudgetSpent => Interlocked.Read(ref _operations) < 0;

    /// <summary>Charges the validation budget; reports PS1202 when the budget is spent.</summary>
    /// <param name="operations">The cost of the step, usually the number of records it visits.</param>
    /// <param name="position">The position of the structure being validated.</param>
    /// <param name="path">The path of the structure below the table.</param>
    /// <returns><see langword="true"/> when the step may go on; <see langword="false"/> when the structure must be ignored.</returns>
    public bool Charge(long operations, long position, string path)
    {
        if (Interlocked.Add(ref _operations, -Math.Max(operations, 1)) >= 0)
        {
            return true;
        }

        Fault(position, path, "The validation budget of the table is spent; the structure is ignored.");
        return false;
    }

    /// <summary>Reports PS1202 for a structure of the table.</summary>
    /// <param name="position">The position of the faulty structure in the table.</param>
    /// <param name="path">The path of the structure below the table, or empty for the table itself.</param>
    /// <param name="fault">The fault and what was done, in one sentence.</param>
    public void Fault(long position, string path, string fault)
    {
        string structure = path.Length == 0 ? Structure : Structure + "/" + path;
        FontFaults.ReportFault(Reporter, PartName, position >= 0 ? TableOffset + position : null, structure, fault);
    }
}

/// <summary>An array of big-endian <c>uint16</c> values inside a table: glyph IDs, classes or indexes. It does not allocate.</summary>
internal readonly struct UInt16Array
{
    private readonly ReadOnlyMemory<byte> _data;

    /// <summary>Initializes an array over the bytes of its elements.</summary>
    /// <param name="data">The bytes, two per element.</param>
    public UInt16Array(ReadOnlyMemory<byte> data)
    {
        _data = data.Slice(0, data.Length & ~1);
    }

    /// <summary>Gets the empty array.</summary>
    public static UInt16Array Empty => default;

    /// <summary>Gets the number of elements.</summary>
    public int Count => _data.Length / 2;

    /// <summary>Gets an element.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public ushort this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return BinaryPrimitives.ReadUInt16BigEndian(_data.Span.Slice(index * 2));
        }
    }

    /// <summary>Makes an array over a range of a table; empty when the range is outside the table.</summary>
    /// <param name="table">The table.</param>
    /// <param name="position">The position of the first element.</param>
    /// <param name="count">The number of elements.</param>
    /// <returns>The array.</returns>
    public static UInt16Array At(ReadOnlyMemory<byte> table, long position, long count)
    {
        return count > 0 && LayoutData.Fits(table.Span, position, count * 2) ? new UInt16Array(table.Slice((int)position, (int)(count * 2))) : default;
    }

    /// <summary>Copies the elements.</summary>
    /// <returns>A new array.</returns>
    public ushort[] ToArray()
    {
        ushort[] values = new ushort[Count];
        ReadOnlySpan<byte> span = _data.Span;
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(i * 2));
        }

        return values;
    }
}

/// <summary>A range of a repaired coverage table: glyphs <see cref="Start"/> to <see cref="End"/> have the coverage indexes from <see cref="StartIndex"/>.</summary>
/// <param name="Start">The first glyph.</param>
/// <param name="End">The last glyph.</param>
/// <param name="StartIndex">The coverage index of <see cref="Start"/>.</param>
internal readonly record struct CoverageRange(ushort Start, ushort End, int StartIndex);

/// <summary>
/// A coverage table, formats 1 and 2 (OpenType 1.9.1, "Coverage table"): the glyphs a subtable applies to and their coverage indexes.
/// <see cref="IndexOf"/> is a binary search, O(log n).
/// </summary>
/// <remarks>
/// Format 1 lists glyphs in increasing order, format 2 lists ranges in increasing order that do not overlap. A table that breaks the
/// order is repaired with PS1202 (FR-LYT-024): its entries are sorted by glyph into an array bounded by the data, a later duplicate
/// glyph and a range that overlaps an earlier one are dropped, and so is a range whose end is before its start.
/// </remarks>
internal sealed class CoverageTable
{
    private const string StructureName = "Coverage";

    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _arrayPosition;
    private readonly int _entryCount;
    private readonly CoverageRange[]? _repaired;

    private CoverageTable(ReadOnlyMemory<byte> data, int format, int arrayPosition, int entryCount, int glyphCount, CoverageRange[]? repaired)
    {
        _data = data;
        Format = format;
        _arrayPosition = arrayPosition;
        _entryCount = entryCount;
        GlyphCount = glyphCount;
        _repaired = repaired;
    }

    /// <summary>Gets the format, 1 or 2.</summary>
    public int Format { get; }

    /// <summary>Gets the number of glyphs covered.</summary>
    public int GlyphCount { get; }

    /// <summary>Gets a value indicating whether the table broke the order rules and was repaired.</summary>
    public bool IsRepaired => _repaired is not null;

    /// <summary>Parses and validates a coverage table.</summary>
    /// <param name="context">The table that contains it.</param>
    /// <param name="position">The position of the coverage table; <see cref="LayoutData.None"/> for a null offset (a fault).</param>
    /// <param name="path">The path of the structure that refers to it, for diagnostics.</param>
    /// <returns>The coverage, or <see langword="null"/> when it is missing or invalid (PS1202 reported).</returns>
    public static CoverageTable? Parse(LayoutContext context, long position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        string where = path.Length == 0 ? StructureName : path + "/" + StructureName;
        if (position == LayoutData.None)
        {
            context.Fault(position, where, "A required coverage table is missing; the structure that needs it is ignored.");
            return null;
        }

        if (!LayoutData.Fits(data, position, 4))
        {
            context.Fault(position, where, "The coverage table lies outside the table; the structure that needs it is ignored.");
            return null;
        }

        int format = LayoutData.U16(data, position);
        int count = LayoutData.U16(data, position + 2);
        int arrayPosition = (int)position + 4;
        switch (format)
        {
            case 1:
                if (!LayoutData.Fits(data, arrayPosition, count * 2L))
                {
                    context.Fault(position, where, "The glyph array of the coverage table is truncated; the structure that needs it is ignored.");
                    return null;
                }

                return context.Charge(count, position, where) ? ParseFormat1(context, (int)position, arrayPosition, count, where) : null;

            case 2:
                if (!LayoutData.Fits(data, arrayPosition, count * 6L))
                {
                    context.Fault(position, where, "The range records of the coverage table are truncated; the structure that needs it is ignored.");
                    return null;
                }

                return context.Charge(count, position, where) ? ParseFormat2(context, (int)position, arrayPosition, count, where) : null;

            default:
                context.Fault(position, where, "The coverage format " + format.ToString(CultureInfo.InvariantCulture) + " is unknown; the structure that needs it is ignored.");
                return null;
        }
    }

    /// <summary>Finds the coverage index of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns>The coverage index, or -1 when the glyph is not covered.</returns>
    public int IndexOf(ushort glyph)
    {
        if (_repaired is not null)
        {
            return IndexInRanges(_repaired, glyph);
        }

        ReadOnlySpan<byte> data = _data.Span;
        int low = 0;
        int high = _entryCount - 1;
        if (Format == 1)
        {
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                ushort value = LayoutData.U16(data, _arrayPosition + (middle * 2));
                if (glyph < value)
                {
                    high = middle - 1;
                }
                else if (glyph > value)
                {
                    low = middle + 1;
                }
                else
                {
                    return middle;
                }
            }

            return -1;
        }

        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            int record = _arrayPosition + (middle * 6);
            ushort start = LayoutData.U16(data, record);
            ushort end = LayoutData.U16(data, record + 2);
            if (glyph < start)
            {
                high = middle - 1;
            }
            else if (glyph > end)
            {
                low = middle + 1;
            }
            else
            {
                return LayoutData.U16(data, record + 4) + (glyph - start);
            }
        }

        return -1;
    }

    /// <summary>Tells whether a glyph is covered.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns><see langword="true"/> when the glyph is covered.</returns>
    public bool Contains(ushort glyph)
    {
        return IndexOf(glyph) >= 0;
    }

    /// <summary>Lists the covered glyphs in increasing order (which is the order of the coverage indexes of a well-formed table).</summary>
    /// <returns>A new array of <see cref="GlyphCount"/> glyph IDs.</returns>
    public ushort[] GetGlyphs()
    {
        ushort[] glyphs = new ushort[GlyphCount];
        int next = 0;
        if (_repaired is not null)
        {
            foreach (CoverageRange range in _repaired)
            {
                for (int glyph = range.Start; glyph <= range.End; glyph++)
                {
                    glyphs[next++] = (ushort)glyph;
                }
            }

            return glyphs;
        }

        ReadOnlySpan<byte> data = _data.Span;
        for (int i = 0; i < _entryCount; i++)
        {
            if (Format == 1)
            {
                glyphs[next++] = LayoutData.U16(data, _arrayPosition + (i * 2));
                continue;
            }

            int record = _arrayPosition + (i * 6);
            int end = LayoutData.U16(data, record + 2);
            for (int glyph = LayoutData.U16(data, record); glyph <= end; glyph++)
            {
                glyphs[next++] = (ushort)glyph;
            }
        }

        return glyphs;
    }

    private static CoverageTable ParseFormat1(LayoutContext context, int position, int arrayPosition, int count, string where)
    {
        ReadOnlySpan<byte> data = context.Span;
        bool ordered = true;
        for (int i = 1; i < count && ordered; i++)
        {
            ordered = LayoutData.U16(data, arrayPosition + (i * 2)) > LayoutData.U16(data, arrayPosition + ((i - 1) * 2));
        }

        if (ordered)
        {
            return new CoverageTable(context.Data, 1, arrayPosition, count, count, null);
        }

        context.Fault(position, where, "The glyphs of the coverage table are not in increasing order; they are sorted and duplicates are dropped.");
        var ranges = new CoverageRange[count];
        for (int i = 0; i < count; i++)
        {
            ushort glyph = LayoutData.U16(data, arrayPosition + (i * 2));
            ranges[i] = new CoverageRange(glyph, glyph, i);
        }

        CoverageRange[] repaired = SortAndDropOverlaps(ranges, ranges.Length, out int glyphCount);
        return new CoverageTable(context.Data, 1, arrayPosition, count, glyphCount, repaired);
    }

    private static CoverageTable ParseFormat2(LayoutContext context, int position, int arrayPosition, int count, string where)
    {
        ReadOnlySpan<byte> data = context.Span;
        bool valid = true;
        int glyphCount = 0;
        int previousEnd = -1;
        for (int i = 0; i < count; i++)
        {
            int record = arrayPosition + (i * 6);
            int start = LayoutData.U16(data, record);
            int end = LayoutData.U16(data, record + 2);
            if (start > end || start <= previousEnd)
            {
                valid = false;
                break;
            }

            glyphCount += end - start + 1;
            previousEnd = end;
        }

        if (valid)
        {
            return new CoverageTable(context.Data, 2, arrayPosition, count, glyphCount, null);
        }

        context.Fault(position, where, "The ranges of the coverage table are out of order, reversed or overlapping; they are sorted and the faulty ones dropped.");
        var ranges = new CoverageRange[count];
        int kept = 0;
        for (int i = 0; i < count; i++)
        {
            int record = arrayPosition + (i * 6);
            ushort start = LayoutData.U16(data, record);
            ushort end = LayoutData.U16(data, record + 2);
            if (start <= end)
            {
                ranges[kept++] = new CoverageRange(start, end, LayoutData.U16(data, record + 4));
            }
        }

        CoverageRange[] repaired = SortAndDropOverlaps(ranges, kept, out glyphCount);
        return new CoverageTable(context.Data, 2, arrayPosition, count, glyphCount, repaired);
    }

    private static CoverageRange[] SortAndDropOverlaps(CoverageRange[] ranges, int count, out int glyphCount)
    {
        // A stable sort by start glyph (the file order breaks ties), then a range that starts inside an earlier one is dropped.
        long[] keys = new long[count];
        for (int i = 0; i < count; i++)
        {
            keys[i] = ((long)ranges[i].Start << 32) | (uint)i;
        }

        Array.Sort(keys);
        var result = new List<CoverageRange>(count);
        int previousEnd = -1;
        glyphCount = 0;
        foreach (long key in keys)
        {
            CoverageRange range = ranges[(int)(key & 0xFFFFFFFF)];
            if (range.Start <= previousEnd)
            {
                continue;
            }

            result.Add(range);
            glyphCount += range.End - range.Start + 1;
            previousEnd = range.End;
        }

        return [.. result];
    }

    private static int IndexInRanges(CoverageRange[] ranges, ushort glyph)
    {
        int low = 0;
        int high = ranges.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            CoverageRange range = ranges[middle];
            if (glyph < range.Start)
            {
                high = middle - 1;
            }
            else if (glyph > range.End)
            {
                low = middle + 1;
            }
            else
            {
                return range.StartIndex + (glyph - range.Start);
            }
        }

        return -1;
    }
}

/// <summary>A range of a repaired class definition table: glyphs <see cref="Start"/> to <see cref="End"/> are in <see cref="Class"/>.</summary>
/// <param name="Start">The first glyph.</param>
/// <param name="End">The last glyph.</param>
/// <param name="Class">The class.</param>
internal readonly record struct ClassRange(ushort Start, ushort End, ushort Class);

/// <summary>
/// A class definition table, formats 1 and 2 (OpenType 1.9.1, "Class definition table"): the class of each glyph, 0 for glyphs it
/// does not list. <see cref="GetClass"/> is O(1) for format 1 and a binary search, O(log n), for format 2.
/// </summary>
/// <remarks>
/// Format 2 ranges must be in increasing order and must not overlap. A table that breaks the rule is repaired with PS1202: the
/// ranges are sorted, reversed ones are dropped, and a range that overlaps an earlier one is dropped.
/// </remarks>
internal sealed class ClassDefinition
{
    private const string StructureName = "ClassDef";

    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _startGlyph;
    private readonly int _arrayPosition;
    private readonly int _entryCount;
    private readonly ClassRange[]? _repaired;

    private ClassDefinition(ReadOnlyMemory<byte> data, int format, int startGlyph, int arrayPosition, int entryCount, int maxClass, ClassRange[]? repaired)
    {
        _data = data;
        Format = format;
        _startGlyph = startGlyph;
        _arrayPosition = arrayPosition;
        _entryCount = entryCount;
        MaxClass = maxClass;
        _repaired = repaired;
    }

    /// <summary>Gets the class definition of a null offset: every glyph is in class 0.</summary>
    public static ClassDefinition Empty { get; } = new(ReadOnlyMemory<byte>.Empty, 0, 0, 0, 0, 0, null);

    /// <summary>Gets the format: 1, 2, or 0 for <see cref="Empty"/>.</summary>
    public int Format { get; }

    /// <summary>Gets the highest class the table assigns.</summary>
    public int MaxClass { get; }

    /// <summary>Gets a value indicating whether the table broke the order rules and was repaired.</summary>
    public bool IsRepaired => _repaired is not null;

    /// <summary>Parses and validates a class definition table. A null offset is <see cref="Empty"/>.</summary>
    /// <param name="context">The table that contains it.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> for a null offset.</param>
    /// <param name="path">The path of the structure that refers to it, for diagnostics.</param>
    /// <returns>The class definition, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    public static ClassDefinition? Parse(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return Empty;
        }

        ReadOnlySpan<byte> data = context.Span;
        string where = path.Length == 0 ? StructureName : path + "/" + StructureName;
        if (!LayoutData.Fits(data, position, 4))
        {
            context.Fault(position, where, "The class definition table lies outside the table; the structure that needs it is ignored.");
            return null;
        }

        int format = LayoutData.U16(data, position);
        if (format == 1)
        {
            int startGlyph = LayoutData.U16(data, position + 2);
            int count = LayoutData.U16(data, position + 4);
            int arrayPosition = (int)position + 6;
            if (!LayoutData.Fits(data, arrayPosition, count * 2L))
            {
                context.Fault(position, where, "The class array of the class definition table is truncated; the structure that needs it is ignored.");
                return null;
            }

            if (!context.Charge(count, position, where))
            {
                return null;
            }

            int maxClass = 0;
            for (int i = 0; i < count; i++)
            {
                maxClass = Math.Max(maxClass, LayoutData.U16(data, arrayPosition + (i * 2)));
            }

            return new ClassDefinition(context.Data, 1, startGlyph, arrayPosition, count, maxClass, null);
        }

        if (format == 2)
        {
            int count = LayoutData.U16(data, position + 2);
            int arrayPosition = (int)position + 4;
            if (!LayoutData.Fits(data, arrayPosition, count * 6L))
            {
                context.Fault(position, where, "The range records of the class definition table are truncated; the structure that needs it is ignored.");
                return null;
            }

            return context.Charge(count, position, where) ? ParseFormat2(context, (int)position, arrayPosition, count, where) : null;
        }

        context.Fault(position, where, "The class definition format " + format.ToString(CultureInfo.InvariantCulture) + " is unknown; the structure that needs it is ignored.");
        return null;
    }

    /// <summary>Gets the class of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns>The class; 0 for a glyph the table does not list.</returns>
    public int GetClass(ushort glyph)
    {
        if (Format == 1)
        {
            int index = glyph - _startGlyph;
            return index >= 0 && index < _entryCount ? LayoutData.U16(_data.Span, _arrayPosition + (index * 2)) : 0;
        }

        if (_repaired is not null)
        {
            int low = 0;
            int high = _repaired.Length - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                ClassRange range = _repaired[middle];
                if (glyph < range.Start)
                {
                    high = middle - 1;
                }
                else if (glyph > range.End)
                {
                    low = middle + 1;
                }
                else
                {
                    return range.Class;
                }
            }

            return 0;
        }

        if (Format == 2)
        {
            ReadOnlySpan<byte> data = _data.Span;
            int low = 0;
            int high = _entryCount - 1;
            while (low <= high)
            {
                int middle = low + ((high - low) >> 1);
                int record = _arrayPosition + (middle * 6);
                if (glyph < LayoutData.U16(data, record))
                {
                    high = middle - 1;
                }
                else if (glyph > LayoutData.U16(data, record + 2))
                {
                    low = middle + 1;
                }
                else
                {
                    return LayoutData.U16(data, record + 4);
                }
            }
        }

        return 0;
    }

    private static ClassDefinition ParseFormat2(LayoutContext context, int position, int arrayPosition, int count, string where)
    {
        ReadOnlySpan<byte> data = context.Span;
        bool valid = true;
        int previousEnd = -1;
        int maxClass = 0;
        for (int i = 0; i < count; i++)
        {
            int record = arrayPosition + (i * 6);
            int start = LayoutData.U16(data, record);
            int end = LayoutData.U16(data, record + 2);
            maxClass = Math.Max(maxClass, LayoutData.U16(data, record + 4));
            if (start > end || start <= previousEnd)
            {
                valid = false;
            }

            previousEnd = Math.Max(previousEnd, end);
        }

        if (valid)
        {
            return new ClassDefinition(context.Data, 2, 0, arrayPosition, count, maxClass, null);
        }

        context.Fault(position, where, "The ranges of the class definition table are out of order, reversed or overlapping; they are sorted and the faulty ones dropped.");
        var keys = new List<long>(count);
        for (int i = 0; i < count; i++)
        {
            int record = arrayPosition + (i * 6);
            if (LayoutData.U16(data, record) <= LayoutData.U16(data, record + 2))
            {
                keys.Add(((long)LayoutData.U16(data, record) << 32) | (uint)i);
            }
        }

        keys.Sort();
        var ranges = new List<ClassRange>(keys.Count);
        int lastEnd = -1;
        maxClass = 0;
        foreach (long key in keys)
        {
            int record = arrayPosition + ((int)(key & 0xFFFFFFFF) * 6);
            var range = new ClassRange(LayoutData.U16(data, record), LayoutData.U16(data, record + 2), LayoutData.U16(data, record + 4));
            if (range.Start <= lastEnd)
            {
                continue;
            }

            ranges.Add(range);
            maxClass = Math.Max(maxClass, range.Class);
            lastEnd = range.End;
        }

        return new ClassDefinition(context.Data, 2, 0, arrayPosition, count, maxClass, [.. ranges]);
    }
}

/// <summary>What a device or variation-index table is (OpenType 1.9.1, "Device and VariationIndex tables").</summary>
internal enum DeviceTableKind
{
    /// <summary>No table: a null offset, or a table that was ignored as faulty.</summary>
    None,

    /// <summary>A device table with 2-, 4- or 8-bit pixel deltas (delta formats 1 to 3).</summary>
    Device,

    /// <summary>A variation-index table (delta format <c>0x8000</c>) that refers to a delta set of the item variation store.</summary>
    VariationIndex,
}

/// <summary>
/// A device table (pixel-size adjustments, delta formats 1 to 3) or a variation-index table (delta format <c>0x8000</c>) of OpenType
/// 1.9.1, read from a table on demand. Formats <c>0x0004</c> to <c>0x7FFF</c> are reserved and are ignored with PS1202 when validated.
/// </summary>
internal readonly struct DeviceTable
{
    /// <summary>The delta format of a variation-index table.</summary>
    public const int VariationIndexFormat = 0x8000;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    private DeviceTable(ReadOnlyMemory<byte> data, int position, DeviceTableKind kind, ushort first, ushort second, ushort deltaFormat)
    {
        _data = data;
        _position = position;
        Kind = kind;
        StartSize = first;
        EndSize = second;
        DeltaFormat = deltaFormat;
    }

    /// <summary>Gets what the table is.</summary>
    public DeviceTableKind Kind { get; }

    /// <summary>Gets the smallest ppem of a device table, or the outer index (<c>deltaSetOuterIndex</c>) of a variation-index table.</summary>
    public ushort StartSize { get; }

    /// <summary>Gets the largest ppem of a device table, or the inner index (<c>deltaSetInnerIndex</c>) of a variation-index table.</summary>
    public ushort EndSize { get; }

    /// <summary>Gets the delta format: 1, 2 or 3 for a device table, <see cref="VariationIndexFormat"/> for a variation-index table.</summary>
    public ushort DeltaFormat { get; }

    /// <summary>Gets the outer index of the delta set of a variation-index table.</summary>
    public ushort OuterIndex => StartSize;

    /// <summary>Gets the inner index of the delta set of a variation-index table.</summary>
    public ushort InnerIndex => EndSize;

    /// <summary>Reads a device or variation-index table; any fault gives <see cref="DeviceTableKind.None"/>.</summary>
    /// <param name="table">The table data.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> for a null offset.</param>
    /// <returns>The table.</returns>
    public static DeviceTable Read(ReadOnlyMemory<byte> table, long position)
    {
        return Validate(table.Span, position) is null && position != LayoutData.None
            ? Create(table, (int)position)
            : default;
    }

    /// <summary>Checks a device or variation-index table.</summary>
    /// <param name="table">The table data.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> for a null offset (which is valid).</param>
    /// <returns>A sentence that describes the fault, or <see langword="null"/> when the table is valid or absent.</returns>
    public static string? Validate(ReadOnlySpan<byte> table, long position)
    {
        if (position == LayoutData.None)
        {
            return null;
        }

        if (!LayoutData.Fits(table, position, 6))
        {
            return "A device table lies outside the table; it is ignored.";
        }

        int first = LayoutData.U16(table, position);
        int second = LayoutData.U16(table, position + 2);
        int format = LayoutData.U16(table, position + 4);
        if (format == VariationIndexFormat)
        {
            return null;
        }

        if (format is < 1 or > 3)
        {
            return "The device table format " + format.ToString(CultureInfo.InvariantCulture) + " is reserved; the table is ignored.";
        }

        if (first > second)
        {
            return "The device table ends before it starts; it is ignored.";
        }

        return LayoutData.Fits(table, position + 6, DeltaWords(first, second, format) * 2L) ? null : "The deltas of a device table are truncated; the table is ignored.";
    }

    /// <summary>Gets the pixel adjustment of a device table for a size.</summary>
    /// <param name="ppem">The size in pixels per em.</param>
    /// <returns>The delta in pixels; 0 outside the sizes of the table and for a variation-index table.</returns>
    public int GetDelta(int ppem)
    {
        if (Kind != DeviceTableKind.Device || ppem < StartSize || ppem > EndSize)
        {
            return 0;
        }

        int bits = 1 << DeltaFormat;
        int perWord = 16 / bits;
        int index = ppem - StartSize;
        int word = LayoutData.U16(_data.Span, _position + 6 + ((index / perWord) * 2));
        int shift = 16 - (bits * ((index % perWord) + 1));
        int mask = (1 << bits) - 1;
        int value = (word >> shift) & mask;
        return value >= 1 << (bits - 1) ? value - (1 << bits) : value;
    }

    private static DeviceTable Create(ReadOnlyMemory<byte> table, int position)
    {
        ReadOnlySpan<byte> data = table.Span;
        ushort first = LayoutData.U16(data, position);
        ushort second = LayoutData.U16(data, position + 2);
        ushort format = LayoutData.U16(data, position + 4);
        DeviceTableKind kind = format == VariationIndexFormat ? DeviceTableKind.VariationIndex : DeviceTableKind.Device;
        return new DeviceTable(table, position, kind, first, second, format);
    }

    private static long DeltaWords(int startSize, int endSize, int format)
    {
        long values = endSize - startSize + 1;
        int bits = 1 << format;
        return ((values * bits) + 15) / 16;
    }
}

/// <summary>The bits of the <c>lookupFlag</c> field of a lookup table (OpenType 1.9.1, "Lookup table").</summary>
[Flags]
internal enum LayoutLookupFlags : ushort
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary>Cursive attachment: the last glyph of a sequence is the one positioned on the baseline (GPOS type 3 only).</summary>
    RightToLeft = 0x0001,

    /// <summary>Skip base glyphs.</summary>
    IgnoreBaseGlyphs = 0x0002,

    /// <summary>Skip ligatures.</summary>
    IgnoreLigatures = 0x0004,

    /// <summary>Skip all combining marks.</summary>
    IgnoreMarks = 0x0008,

    /// <summary>The lookup has a <c>markFilteringSet</c> field: skip marks that are not in that mark glyph set of GDEF.</summary>
    UseMarkFilteringSet = 0x0010,

    /// <summary>The high byte: when not 0, skip marks whose mark attachment class (GDEF) differs.</summary>
    MarkAttachmentClassMask = 0xFF00,
}

/// <summary>One <c>SequenceLookupRecord</c>: apply a lookup at a position of the matched input sequence.</summary>
/// <param name="SequenceIndex">The index into the input sequence, from 0.</param>
/// <param name="LookupListIndex">The index of the lookup in the lookup list.</param>
internal readonly record struct SequenceLookupRecord(ushort SequenceIndex, ushort LookupListIndex);

/// <summary>The <c>SequenceLookupRecord</c> array of a rule, read on demand.</summary>
internal readonly struct SequenceLookupRecords
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    /// <summary>Initializes the array.</summary>
    /// <param name="data">The table data.</param>
    /// <param name="position">The position of the first record.</param>
    /// <param name="count">The number of records.</param>
    public SequenceLookupRecords(ReadOnlyMemory<byte> data, int position, int count)
    {
        _data = data;
        _position = position;
        Count = count;
    }

    /// <summary>Gets the number of records.</summary>
    public int Count { get; }

    /// <summary>Gets a record.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The record.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public SequenceLookupRecord this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            ReadOnlySpan<byte> data = _data.Span;
            int record = _position + (index * 4);
            return new SequenceLookupRecord(LayoutData.U16(data, record), LayoutData.U16(data, record + 2));
        }
    }
}

/// <summary>
/// One rule of a sequence context or chained sequence context subtable, formats 1 and 2: the glyphs (format 1) or classes (format
/// 2) to match and the lookups to apply. <see cref="Input"/> excludes the first input glyph, which the coverage or rule set selects.
/// </summary>
internal readonly struct SequenceRule
{
    /// <summary>Initializes a rule.</summary>
    /// <param name="backtrack">The backtrack sequence, nearest glyph first; empty for an unchained rule.</param>
    /// <param name="input">The input sequence from its second glyph.</param>
    /// <param name="lookahead">The lookahead sequence; empty for an unchained rule.</param>
    /// <param name="lookupRecords">The lookups to apply.</param>
    public SequenceRule(UInt16Array backtrack, UInt16Array input, UInt16Array lookahead, SequenceLookupRecords lookupRecords)
    {
        Backtrack = backtrack;
        Input = input;
        Lookahead = lookahead;
        LookupRecords = lookupRecords;
    }

    /// <summary>Gets the backtrack sequence, in reverse logical order as stored.</summary>
    public UInt16Array Backtrack { get; }

    /// <summary>Gets the input sequence after its first glyph.</summary>
    public UInt16Array Input { get; }

    /// <summary>Gets the lookahead sequence.</summary>
    public UInt16Array Lookahead { get; }

    /// <summary>Gets the number of glyphs of the input sequence, including the first.</summary>
    public int InputLength => Input.Count + 1;

    /// <summary>Gets the lookups to apply.</summary>
    public SequenceLookupRecords LookupRecords { get; }
}

/// <summary>Which form a sequence context subtable has.</summary>
internal enum SequenceContextFormat
{
    /// <summary>Format 1: rules match glyph sequences.</summary>
    Glyphs = 1,

    /// <summary>Format 2: rules match class sequences.</summary>
    Classes = 2,

    /// <summary>Format 3: one rule with a coverage table per position.</summary>
    Coverages = 3,
}

/// <summary>The base of every lookup subtable: its lookup type (after extension lookups are resolved), format and main coverage.</summary>
internal abstract class LookupSubtable
{
    /// <summary>Initializes the subtable.</summary>
    /// <param name="lookupType">The lookup type.</param>
    /// <param name="format">The subtable format.</param>
    /// <param name="position">The position of the subtable in the table.</param>
    /// <param name="coverage">The coverage that selects the glyphs the subtable applies to.</param>
    protected LookupSubtable(int lookupType, int format, int position, CoverageTable coverage)
    {
        LookupType = lookupType;
        Format = format;
        Position = position;
        Coverage = coverage;
    }

    /// <summary>Gets the lookup type; never the extension type.</summary>
    public int LookupType { get; }

    /// <summary>Gets the format of the subtable.</summary>
    public int Format { get; }

    /// <summary>Gets the position of the subtable in the table (the target of an extension subtable).</summary>
    public int Position { get; }

    /// <summary>Gets the coverage of the first glyph the subtable matches.</summary>
    public CoverageTable Coverage { get; }
}

/// <summary>
/// A sequence context subtable (GSUB type 5, GPOS type 7) or chained sequence context subtable (GSUB type 6, GPOS type 8), formats 1
/// to 3 (OpenType 1.9.1, "Sequence context" and "Chained sequence context"). Rules are read on demand; every offset and count was
/// validated when the subtable was parsed.
/// </summary>
internal sealed class SequenceContextSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _ruleSetCount;
    private readonly int _ruleSetOffsetsPosition;
    private readonly int _lookupRecordsPosition;
    private readonly int _lookupRecordCount;

    private SequenceContextSubtable(
        LayoutContext context,
        int lookupType,
        int format,
        int position,
        bool chained,
        CoverageTable coverage,
        int ruleSetCount,
        int ruleSetOffsetsPosition,
        ClassDefinition[] classes,
        CoverageTable[][] coverages,
        int lookupRecordsPosition,
        int lookupRecordCount)
        : base(lookupType, format, position, coverage)
    {
        _data = context.Data;
        IsChained = chained;
        _ruleSetCount = ruleSetCount;
        _ruleSetOffsetsPosition = ruleSetOffsetsPosition;
        BacktrackClasses = classes[0];
        InputClasses = classes[1];
        LookaheadClasses = classes[2];
        BacktrackCoverages = coverages[0];
        InputCoverages = coverages[1];
        LookaheadCoverages = coverages[2];
        _lookupRecordsPosition = lookupRecordsPosition;
        _lookupRecordCount = lookupRecordCount;
    }

    /// <summary>Gets a value indicating whether this is a chained context (with backtrack and lookahead).</summary>
    public bool IsChained { get; }

    /// <summary>Gets the form of the subtable.</summary>
    public SequenceContextFormat ContextFormat => (SequenceContextFormat)Format;

    /// <summary>Gets the number of rule sets (formats 1 and 2): indexed by coverage index (format 1) or input class (format 2).</summary>
    public int RuleSetCount => _ruleSetCount;

    /// <summary>Gets the backtrack class definition (chained format 2); <see cref="ClassDefinition.Empty"/> otherwise.</summary>
    public ClassDefinition BacktrackClasses { get; }

    /// <summary>Gets the input class definition (format 2); <see cref="ClassDefinition.Empty"/> otherwise.</summary>
    public ClassDefinition InputClasses { get; }

    /// <summary>Gets the lookahead class definition (chained format 2); <see cref="ClassDefinition.Empty"/> otherwise.</summary>
    public ClassDefinition LookaheadClasses { get; }

    /// <summary>Gets the backtrack coverages, nearest glyph first (chained format 3); empty otherwise.</summary>
    public IReadOnlyList<CoverageTable> BacktrackCoverages { get; }

    /// <summary>Gets the input coverages (format 3), at least one; empty otherwise.</summary>
    public IReadOnlyList<CoverageTable> InputCoverages { get; }

    /// <summary>Gets the lookahead coverages (chained format 3); empty otherwise.</summary>
    public IReadOnlyList<CoverageTable> LookaheadCoverages { get; }

    /// <summary>Gets the lookups of the single rule of format 3; empty otherwise.</summary>
    public SequenceLookupRecords LookupRecords => new(_data, _lookupRecordsPosition, _lookupRecordCount);

    /// <summary>Counts the rules of a rule set (formats 1 and 2).</summary>
    /// <param name="ruleSetIndex">The coverage index (format 1) or input class (format 2).</param>
    /// <returns>The number of rules; 0 for a rule set that is absent or out of range.</returns>
    public int GetRuleCount(int ruleSetIndex)
    {
        long ruleSet = RuleSetPosition(ruleSetIndex);
        return ruleSet == LayoutData.None ? 0 : LayoutData.U16(_data.Span, ruleSet);
    }

    /// <summary>Gets a rule of a rule set (formats 1 and 2).</summary>
    /// <param name="ruleSetIndex">The coverage index (format 1) or input class (format 2).</param>
    /// <param name="ruleIndex">The index of the rule in the set, in the order of preference.</param>
    /// <returns>The rule.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The rule does not exist.</exception>
    public SequenceRule GetRule(int ruleSetIndex, int ruleIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ruleIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(ruleIndex, GetRuleCount(ruleSetIndex));
        ReadOnlySpan<byte> data = _data.Span;
        long ruleSet = RuleSetPosition(ruleSetIndex);
        long rule = LayoutData.Offset16(data, ruleSet, ruleSet + 2 + (ruleIndex * 2L));
        return ReadRule(_data, rule, IsChained);
    }

    /// <summary>Parses and validates a context subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="lookupType">The lookup type.</param>
    /// <param name="position">The position of the subtable.</param>
    /// <param name="chained">Whether the subtable is a chained context.</param>
    /// <param name="lookupCount">The number of lookups of the lookup list, to check lookup indexes.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid (PS1202 reported).</returns>
    public static SequenceContextSubtable? Parse(LayoutContext context, int lookupType, int position, bool chained, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int format = LayoutData.U16(data, position);
        return format switch
        {
            1 or 2 => ParseRuleSets(context, lookupType, format, position, chained, lookupCount, path),
            3 => ParseCoverages(context, lookupType, position, chained, lookupCount, path),
            _ => Unknown(context, position, format, path),
        };
    }

    /// <summary>Reads a rule at a position; the rule must have been validated.</summary>
    private static SequenceRule ReadRule(ReadOnlyMemory<byte> table, long rule, bool chained)
    {
        ReadOnlySpan<byte> data = table.Span;
        long cursor = rule;
        UInt16Array backtrack = default;
        UInt16Array lookahead = default;
        if (chained)
        {
            int backtrackCount = LayoutData.U16(data, cursor);
            backtrack = UInt16Array.At(table, cursor + 2, backtrackCount);
            cursor += 2 + (backtrackCount * 2L);
        }

        int inputCount = LayoutData.U16(data, cursor);
        int lookupCount = chained ? 0 : LayoutData.U16(data, cursor + 2);
        cursor += chained ? 2 : 4;
        var input = UInt16Array.At(table, cursor, Math.Max(inputCount - 1, 0));
        cursor += Math.Max(inputCount - 1, 0) * 2L;
        if (chained)
        {
            int lookaheadCount = LayoutData.U16(data, cursor);
            lookahead = UInt16Array.At(table, cursor + 2, lookaheadCount);
            cursor += 2 + (lookaheadCount * 2L);
            lookupCount = LayoutData.U16(data, cursor);
            cursor += 2;
        }

        return new SequenceRule(backtrack, input, lookahead, new SequenceLookupRecords(table, (int)cursor, lookupCount));
    }

    private static SequenceContextSubtable? Unknown(LayoutContext context, int position, int format, string path)
    {
        context.Fault(position, path, "The context subtable format " + format.ToString(CultureInfo.InvariantCulture) + " is unknown; the subtable is ignored.");
        return null;
    }

    private long RuleSetPosition(int ruleSetIndex)
    {
        if (ruleSetIndex < 0 || ruleSetIndex >= _ruleSetCount)
        {
            return LayoutData.None;
        }

        return LayoutData.Offset16(_data.Span, Position, _ruleSetOffsetsPosition + (ruleSetIndex * 2L));
    }

    private static SequenceContextSubtable? ParseRuleSets(LayoutContext context, int lookupType, int format, int position, bool chained, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int classDefCount = format == 2 ? (chained ? 3 : 1) : 0;
        int headerLength = 4 + (classDefCount * 2) + 2;
        if (!LayoutData.Fits(data, position, headerLength))
        {
            context.Fault(position, path, "The context subtable is truncated; it is ignored.");
            return null;
        }

        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        if (coverage is null)
        {
            return null;
        }

        ClassDefinition[] classes = [ClassDefinition.Empty, ClassDefinition.Empty, ClassDefinition.Empty];
        for (int i = 0; i < classDefCount; i++)
        {
            var parsed = ClassDefinition.Parse(context, LayoutData.Offset16(data, position, position + 4 + (i * 2)), path);
            if (parsed is null)
            {
                return null;
            }

            classes[chained ? i : 1] = parsed;
        }

        int countPosition = position + 4 + (classDefCount * 2);
        int ruleSetCount = LayoutData.U16(data, countPosition);
        int offsetsPosition = countPosition + 2;
        if (!LayoutData.Fits(data, offsetsPosition, ruleSetCount * 2L))
        {
            context.Fault(position, path, "The rule set offsets of the context subtable are truncated; the subtable is ignored.");
            return null;
        }

        if (!context.Charge(ruleSetCount, position, path))
        {
            return null;
        }

        for (int i = 0; i < ruleSetCount; i++)
        {
            long ruleSet = LayoutData.Offset16(data, position, offsetsPosition + (i * 2L));
            if (ruleSet != LayoutData.None && !ValidateRuleSet(context, ruleSet, chained, lookupCount, path + "/" + LayoutData.Indexed("RuleSet", i)))
            {
                return null;
            }
        }

        return new SequenceContextSubtable(context, lookupType, format, position, chained, coverage, ruleSetCount, offsetsPosition, classes, [[], [], []], 0, 0);
    }

    private static bool ValidateRuleSet(LayoutContext context, long ruleSet, bool chained, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, ruleSet, 2) || !LayoutData.Fits(data, ruleSet + 2, LayoutData.U16(data, ruleSet) * 2L))
        {
            context.Fault(ruleSet, path, "The rule set lies outside the table or is truncated; the subtable is ignored.");
            return false;
        }

        int ruleCount = LayoutData.U16(data, ruleSet);
        if (!context.Charge(ruleCount, ruleSet, path))
        {
            return false;
        }

        for (int i = 0; i < ruleCount; i++)
        {
            long rule = LayoutData.Offset16(data, ruleSet, ruleSet + 2 + (i * 2L));
            string rulePath = path + "/" + LayoutData.Indexed("Rule", i);
            if (rule == LayoutData.None)
            {
                context.Fault(ruleSet, rulePath, "A rule offset is null; the subtable is ignored.");
                return false;
            }

            if (!ValidateRule(context, rule, chained, lookupCount, rulePath))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ValidateRule(LayoutContext context, long rule, bool chained, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        long cursor = rule;
        int backtrackCount = 0;
        int lookaheadCount = 0;
        if (chained)
        {
            backtrackCount = LayoutData.U16(data, cursor);
            if (!LayoutData.Fits(data, cursor, 2 + (backtrackCount * 2L)))
            {
                return Truncated(context, rule, path);
            }

            cursor += 2 + (backtrackCount * 2L);
        }

        if (!LayoutData.Fits(data, cursor, chained ? 2 : 4))
        {
            return Truncated(context, rule, path);
        }

        int inputCount = LayoutData.U16(data, cursor);
        int recordCount = chained ? 0 : LayoutData.U16(data, cursor + 2);
        if (inputCount == 0)
        {
            context.Fault(rule, path, "A rule has an empty input sequence; the subtable is ignored.");
            return false;
        }

        cursor += (chained ? 2 : 4) + ((inputCount - 1) * 2L);
        if (chained)
        {
            if (!LayoutData.Fits(data, cursor, 2))
            {
                return Truncated(context, rule, path);
            }

            lookaheadCount = LayoutData.U16(data, cursor);
            cursor += 2 + (lookaheadCount * 2L);
            if (!LayoutData.Fits(data, cursor, 2))
            {
                return Truncated(context, rule, path);
            }

            recordCount = LayoutData.U16(data, cursor);
            cursor += 2;
        }

        if (!LayoutData.Fits(data, cursor, recordCount * 4L))
        {
            return Truncated(context, rule, path);
        }

        if (!context.Charge(backtrackCount + inputCount + lookaheadCount + recordCount, rule, path))
        {
            return false;
        }

        CheckLookupRecords(context, (int)cursor, recordCount, inputCount, lookupCount, path);
        return true;
    }

    private static SequenceContextSubtable? ParseCoverages(LayoutContext context, int lookupType, int position, bool chained, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        long cursor = position + 2;
        var coverages = new CoverageTable[][] { [], [], [] };
        int recordCount;
        if (chained)
        {
            for (int part = 0; part < 3; part++)
            {
                if (!LayoutData.Fits(data, cursor, 2))
                {
                    return TruncatedSubtable(context, position, path);
                }

                int count = LayoutData.U16(data, cursor);
                CoverageTable[]? parsed = ParseCoverageArray(context, position, cursor + 2, count, path, part);
                if (parsed is null)
                {
                    return null;
                }

                coverages[part] = parsed;
                cursor += 2 + (count * 2L);
            }

            if (!LayoutData.Fits(data, cursor, 2))
            {
                return TruncatedSubtable(context, position, path);
            }

            recordCount = LayoutData.U16(data, cursor);
            cursor += 2;
        }
        else
        {
            if (!LayoutData.Fits(data, cursor, 4))
            {
                return TruncatedSubtable(context, position, path);
            }

            int count = LayoutData.U16(data, cursor);
            recordCount = LayoutData.U16(data, cursor + 2);
            CoverageTable[]? parsed = ParseCoverageArray(context, position, cursor + 4, count, path, 1);
            if (parsed is null)
            {
                return null;
            }

            coverages[1] = parsed;
            cursor += 4 + (count * 2L);
        }

        if (coverages[1].Length == 0)
        {
            context.Fault(position, path, "The context subtable has no input coverage; it is ignored.");
            return null;
        }

        if (!LayoutData.Fits(data, cursor, recordCount * 4L))
        {
            return TruncatedSubtable(context, position, path);
        }

        CheckLookupRecords(context, (int)cursor, recordCount, coverages[1].Length, lookupCount, path);
        ClassDefinition[] classes = [ClassDefinition.Empty, ClassDefinition.Empty, ClassDefinition.Empty];
        return new SequenceContextSubtable(context, lookupType, 3, position, chained, coverages[1][0], 0, 0, classes, coverages, (int)cursor, recordCount);
    }

    private static CoverageTable[]? ParseCoverageArray(LayoutContext context, int position, long arrayPosition, int count, string path, int part)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, arrayPosition, count * 2L))
        {
            return TruncatedArray(context, position, path);
        }

        if (!context.Charge(count, position, path))
        {
            return null;
        }

        string name = part switch { 0 => "Backtrack", 1 => "Input", _ => "Lookahead" };
        var result = new CoverageTable[count];
        for (int i = 0; i < count; i++)
        {
            var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, arrayPosition + (i * 2L)), path + "/" + LayoutData.Indexed(name, i));
            if (coverage is null)
            {
                return null;
            }

            result[i] = coverage;
        }

        return result;
    }

    private static void CheckLookupRecords(LayoutContext context, int position, int count, int inputLength, int lookupCount, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        for (int i = 0; i < count; i++)
        {
            int sequenceIndex = LayoutData.U16(data, position + (i * 4));
            int lookupIndex = LayoutData.U16(data, position + (i * 4) + 2);
            if (sequenceIndex >= inputLength || lookupIndex >= lookupCount)
            {
                context.Fault(position + (i * 4), path, "A sequence lookup record refers to a position or lookup that does not exist; the record has no effect.");
            }
        }
    }

    private static bool Truncated(LayoutContext context, long rule, string path)
    {
        context.Fault(rule, path, "A rule lies outside the table or is truncated; the subtable is ignored.");
        return false;
    }

    private static SequenceContextSubtable? TruncatedSubtable(LayoutContext context, int position, string path)
    {
        context.Fault(position, path, "The context subtable is truncated; it is ignored.");
        return null;
    }

    private static CoverageTable[]? TruncatedArray(LayoutContext context, int position, string path)
    {
        context.Fault(position, path, "The coverage offsets of the context subtable are truncated; the subtable is ignored.");
        return null;
    }
}
