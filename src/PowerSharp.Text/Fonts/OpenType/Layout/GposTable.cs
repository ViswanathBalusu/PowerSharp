// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Layout;

/// <summary>The lookup types of GPOS (OpenType 1.9.1, "GPOS — Glyph positioning table").</summary>
internal enum GposLookupType
{
    /// <summary>Type 1: adjust the position of one glyph.</summary>
    Single = 1,

    /// <summary>Type 2: adjust the positions of a pair.</summary>
    Pair = 2,

    /// <summary>Type 3: cursive attachment.</summary>
    Cursive = 3,

    /// <summary>Type 4: attach a mark to a base glyph.</summary>
    MarkToBase = 4,

    /// <summary>Type 5: attach a mark to a ligature component.</summary>
    MarkToLigature = 5,

    /// <summary>Type 6: attach a mark to another mark.</summary>
    MarkToMark = 6,

    /// <summary>Type 7: sequence context.</summary>
    Context = 7,

    /// <summary>Type 8: chained sequence context.</summary>
    ChainedContext = 8,

    /// <summary>Type 9: extension (resolved while parsing; never the type of a parsed subtable).</summary>
    Extension = 9,
}

/// <summary>The <c>valueFormat</c> bits that say which fields a value record has.</summary>
[Flags]
internal enum ValueFormat : ushort
{
    /// <summary>No field.</summary>
    None = 0,

    /// <summary>Horizontal placement.</summary>
    XPlacement = 0x0001,

    /// <summary>Vertical placement.</summary>
    YPlacement = 0x0002,

    /// <summary>Horizontal advance.</summary>
    XAdvance = 0x0004,

    /// <summary>Vertical advance.</summary>
    YAdvance = 0x0008,

    /// <summary>Device or variation-index table for the horizontal placement.</summary>
    XPlacementDevice = 0x0010,

    /// <summary>Device or variation-index table for the vertical placement.</summary>
    YPlacementDevice = 0x0020,

    /// <summary>Device or variation-index table for the horizontal advance.</summary>
    XAdvanceDevice = 0x0040,

    /// <summary>Device or variation-index table for the vertical advance.</summary>
    YAdvanceDevice = 0x0080,
}

/// <summary>A value record (OpenType 1.9.1, "Value record"): placement and advance adjustments with their device tables.</summary>
internal readonly struct ValueRecord
{
    private const int DefinedBits = 0xFF;

    private ValueRecord(ValueFormat format, short xPlacement, short yPlacement, short xAdvance, short yAdvance, DeviceTable xPlacementDevice, DeviceTable yPlacementDevice, DeviceTable xAdvanceDevice, DeviceTable yAdvanceDevice)
    {
        Format = format;
        XPlacement = xPlacement;
        YPlacement = yPlacement;
        XAdvance = xAdvance;
        YAdvance = yAdvance;
        XPlacementDevice = xPlacementDevice;
        YPlacementDevice = yPlacementDevice;
        XAdvanceDevice = xAdvanceDevice;
        YAdvanceDevice = yAdvanceDevice;
    }

    /// <summary>Gets which fields the record has.</summary>
    public ValueFormat Format { get; }

    /// <summary>Gets the horizontal placement in font units.</summary>
    public short XPlacement { get; }

    /// <summary>Gets the vertical placement in font units.</summary>
    public short YPlacement { get; }

    /// <summary>Gets the horizontal advance adjustment in font units.</summary>
    public short XAdvance { get; }

    /// <summary>Gets the vertical advance adjustment in font units.</summary>
    public short YAdvance { get; }

    /// <summary>Gets the device table of the horizontal placement.</summary>
    public DeviceTable XPlacementDevice { get; }

    /// <summary>Gets the device table of the vertical placement.</summary>
    public DeviceTable YPlacementDevice { get; }

    /// <summary>Gets the device table of the horizontal advance.</summary>
    public DeviceTable XAdvanceDevice { get; }

    /// <summary>Gets the device table of the vertical advance.</summary>
    public DeviceTable YAdvanceDevice { get; }

    /// <summary>Gets the size in bytes of a record of a format; reserved bits count for nothing.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The size.</returns>
    public static int SizeOf(ValueFormat format)
    {
        return BitOperations.PopCount((uint)format & DefinedBits) * 2;
    }

    /// <summary>Reads a value record. A device table that is faulty reads as <see cref="DeviceTableKind.None"/>.</summary>
    /// <param name="table">The table data.</param>
    /// <param name="position">The position of the record.</param>
    /// <param name="format">The format of the record.</param>
    /// <param name="parentPosition">The structure the device offsets count from.</param>
    /// <returns>The record.</returns>
    public static ValueRecord Read(ReadOnlyMemory<byte> table, long position, ValueFormat format, long parentPosition)
    {
        ReadOnlySpan<byte> data = table.Span;
        long cursor = position;
        short xPlacement = NextValue(data, format, ValueFormat.XPlacement, ref cursor);
        short yPlacement = NextValue(data, format, ValueFormat.YPlacement, ref cursor);
        short xAdvance = NextValue(data, format, ValueFormat.XAdvance, ref cursor);
        short yAdvance = NextValue(data, format, ValueFormat.YAdvance, ref cursor);
        DeviceTable xPlacementDevice = NextDevice(table, format, ValueFormat.XPlacementDevice, parentPosition, ref cursor);
        DeviceTable yPlacementDevice = NextDevice(table, format, ValueFormat.YPlacementDevice, parentPosition, ref cursor);
        DeviceTable xAdvanceDevice = NextDevice(table, format, ValueFormat.XAdvanceDevice, parentPosition, ref cursor);
        DeviceTable yAdvanceDevice = NextDevice(table, format, ValueFormat.YAdvanceDevice, parentPosition, ref cursor);
        return new ValueRecord(format, xPlacement, yPlacement, xAdvance, yAdvance, xPlacementDevice, yPlacementDevice, xAdvanceDevice, yAdvanceDevice);
    }

    /// <summary>Checks the device tables of a value record whose bytes are known to fit; faulty ones are reported and read as absent.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position of the record.</param>
    /// <param name="format">The format of the record.</param>
    /// <param name="parentPosition">The structure the device offsets count from.</param>
    /// <param name="path">The path for diagnostics.</param>
    public static void CheckDevices(LayoutContext context, long position, ValueFormat format, long parentPosition, string path)
    {
        if (((int)format & 0xF0) == 0)
        {
            return;
        }

        ReadOnlySpan<byte> data = context.Span;
        long cursor = position + (BitOperations.PopCount((uint)format & 0x0F) * 2);
        for (int bit = 4; bit < 8; bit++)
        {
            if (((int)format & (1 << bit)) != 0)
            {
                string? fault = DeviceTable.Validate(data, LayoutData.Offset16(data, parentPosition, cursor));
                if (fault is not null)
                {
                    context.Fault(position, path, fault);
                }

                cursor += 2;
            }
        }
    }

    private static short NextValue(ReadOnlySpan<byte> data, ValueFormat format, ValueFormat field, ref long cursor)
    {
        if ((format & field) == 0)
        {
            return 0;
        }

        short value = LayoutData.S16(data, cursor);
        cursor += 2;
        return value;
    }

    private static DeviceTable NextDevice(ReadOnlyMemory<byte> table, ValueFormat format, ValueFormat field, long parentPosition, ref long cursor)
    {
        if ((format & field) == 0)
        {
            return default;
        }

        var device = DeviceTable.Read(table, LayoutData.Offset16(table.Span, parentPosition, cursor));
        cursor += 2;
        return device;
    }
}

/// <summary>An anchor table (OpenType 1.9.1, "Anchor tables"), formats 1 to 3.</summary>
internal readonly struct AnchorTable
{
    private AnchorTable(int format, short x, short y, int anchorPoint, DeviceTable xDevice, DeviceTable yDevice)
    {
        Format = format;
        X = x;
        Y = y;
        AnchorPoint = anchorPoint;
        XDevice = xDevice;
        YDevice = yDevice;
    }

    /// <summary>Gets a value indicating whether the anchor exists (a null offset or a faulty table gives an absent anchor).</summary>
    public bool IsPresent => Format != 0;

    /// <summary>Gets the format: 1, 2 or 3; 0 when absent.</summary>
    public int Format { get; }

    /// <summary>Gets the horizontal coordinate in font units.</summary>
    public short X { get; }

    /// <summary>Gets the vertical coordinate in font units.</summary>
    public short Y { get; }

    /// <summary>Gets the index of the contour point (format 2), or -1.</summary>
    public int AnchorPoint { get; }

    /// <summary>Gets the device table of the horizontal coordinate (format 3).</summary>
    public DeviceTable XDevice { get; }

    /// <summary>Gets the device table of the vertical coordinate (format 3).</summary>
    public DeviceTable YDevice { get; }

    /// <summary>Reads an anchor; a null offset, an unknown format or a truncated table gives an absent anchor.</summary>
    /// <param name="table">The table data.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/>.</param>
    /// <returns>The anchor.</returns>
    public static AnchorTable Read(ReadOnlyMemory<byte> table, long position)
    {
        ReadOnlySpan<byte> data = table.Span;
        int format = position == LayoutData.None ? 0 : LayoutData.U16(data, position);
        if (format is < 1 or > 3 || !LayoutData.Fits(data, position, Length(format)))
        {
            return default;
        }

        short x = LayoutData.S16(data, position + 2);
        short y = LayoutData.S16(data, position + 4);
        return format switch
        {
            2 => new AnchorTable(2, x, y, LayoutData.U16(data, position + 6), default, default),
            3 => new AnchorTable(3, x, y, -1, DeviceTable.Read(table, LayoutData.Offset16(data, position, position + 6)), DeviceTable.Read(table, LayoutData.Offset16(data, position, position + 8))),
            _ => new AnchorTable(1, x, y, -1, default, default),
        };
    }

    /// <summary>Checks an anchor and reports what is faulty; a faulty anchor reads as absent, a faulty device table as none.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> (valid).</param>
    /// <param name="path">The path for diagnostics.</param>
    public static void Check(LayoutContext context, long position, string path)
    {
        if (position == LayoutData.None)
        {
            return;
        }

        ReadOnlySpan<byte> data = context.Span;
        int format = LayoutData.U16(data, position);
        if (!LayoutData.Fits(data, position, 2) || format is < 1 or > 3 || !LayoutData.Fits(data, position, Length(format)))
        {
            context.Fault(position, path, "An anchor table lies outside the table, is truncated or has an unknown format; the anchor is ignored.");
            return;
        }

        if (format == 3)
        {
            string? fault = DeviceTable.Validate(data, LayoutData.Offset16(data, position, position + 6)) ?? DeviceTable.Validate(data, LayoutData.Offset16(data, position, position + 8));
            if (fault is not null)
            {
                context.Fault(position, path, fault);
            }
        }
    }

    private static int Length(int format)
    {
        return format switch { 2 => 8, 3 => 10, _ => 6 };
    }
}

/// <summary>A mark array (OpenType 1.9.1, "Mark array table"): the class and anchor of each mark, by mark coverage index.</summary>
internal readonly struct MarkArray
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    private MarkArray(ReadOnlyMemory<byte> data, int position, int count)
    {
        _data = data;
        _position = position;
        Count = count;
    }

    /// <summary>Gets the number of mark records.</summary>
    public int Count { get; }

    /// <summary>Gets the class and anchor of a mark.</summary>
    /// <param name="index">The mark coverage index.</param>
    /// <param name="markClass">The mark class.</param>
    /// <param name="anchor">The anchor of the mark.</param>
    /// <returns><see langword="true"/> when the record exists.</returns>
    public bool TryGetMark(int index, out int markClass, out AnchorTable anchor)
    {
        if (index < 0 || index >= Count)
        {
            markClass = 0;
            anchor = default;
            return false;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long record = _position + 2 + (index * 4L);
        markClass = LayoutData.U16(data, record);
        anchor = AnchorTable.Read(_data, LayoutData.Offset16(data, _position, record + 2));
        return true;
    }

    /// <summary>Parses and checks a mark array.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> (a fault).</param>
    /// <param name="markClassCount">The number of mark classes of the subtable.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <param name="array">The array.</param>
    /// <returns><see langword="true"/> when the array fits; otherwise the subtable must be ignored (PS1202 reported).</returns>
    internal static bool TryParse(LayoutContext context, long position, int markClassCount, string path, out MarkArray array)
    {
        array = default;
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None || !LayoutData.Fits(data, position, 2) || !LayoutData.Fits(data, position + 2, LayoutData.U16(data, position) * 4L))
        {
            context.Fault(position, path, "The mark array is missing, lies outside the table or is truncated; the subtable is ignored.");
            return false;
        }

        int count = LayoutData.U16(data, position);
        if (!context.Charge(count, position, path))
        {
            return false;
        }

        bool classFault = false;
        for (int i = 0; i < count; i++)
        {
            long record = position + 2 + (i * 4L);
            classFault |= LayoutData.U16(data, record) >= markClassCount;
            AnchorTable.Check(context, LayoutData.Offset16(data, position, record + 2), path + "/" + LayoutData.Indexed("Mark", i));
        }

        if (classFault)
        {
            context.Fault(position, path, "Some marks have a class beyond the mark class count; they attach to nothing.");
        }

        array = new MarkArray(context.Data, (int)position, count);
        return true;
    }
}

/// <summary>
/// The anchors of a base array, a mark-2 array or a ligature attach table: <see cref="Rows"/> records of <see cref="Columns"/>
/// anchor offsets (one per mark class), counted from the start of the array. Null offsets are absent anchors.
/// </summary>
internal readonly struct AnchorMatrix
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _position;

    private AnchorMatrix(ReadOnlyMemory<byte> data, int position, int rows, int columns)
    {
        _data = data;
        _position = position;
        Rows = rows;
        Columns = columns;
    }

    /// <summary>Gets the number of records (bases, marks or ligature components).</summary>
    public int Rows { get; }

    /// <summary>Gets the number of anchors per record (the mark class count).</summary>
    public int Columns { get; }

    /// <summary>Gets an anchor.</summary>
    /// <param name="row">The record (base or mark-2 coverage index, or ligature component).</param>
    /// <param name="column">The mark class.</param>
    /// <returns>The anchor; absent outside the matrix or for a null offset.</returns>
    public AnchorTable GetAnchor(int row, int column)
    {
        if (row < 0 || row >= Rows || column < 0 || column >= Columns)
        {
            return default;
        }

        long field = _position + 2 + ((((long)row * Columns) + column) * 2);
        return AnchorTable.Read(_data, LayoutData.Offset16(_data.Span, _position, field));
    }

    /// <summary>Makes a matrix over a table that <see cref="TryParse"/> accepted; a range outside the data gives an empty matrix.</summary>
    /// <param name="data">The table data.</param>
    /// <param name="position">The position of the array.</param>
    /// <param name="columns">The mark class count.</param>
    /// <returns>The matrix.</returns>
    internal static AnchorMatrix At(ReadOnlyMemory<byte> data, long position, int columns)
    {
        ReadOnlySpan<byte> span = data.Span;
        int rows = LayoutData.U16(span, position);
        return LayoutData.Fits(span, position, 2 + ((long)rows * columns * 2)) ? new AnchorMatrix(data, (int)position, rows, columns) : default;
    }

    /// <summary>Parses and checks an anchor matrix.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position, or <see cref="LayoutData.None"/> (a fault).</param>
    /// <param name="columns">The mark class count.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <param name="matrix">The matrix.</param>
    /// <returns><see langword="true"/> when the matrix fits; otherwise the subtable must be ignored (PS1202 reported).</returns>
    internal static bool TryParse(LayoutContext context, long position, int columns, string path, out AnchorMatrix matrix)
    {
        matrix = default;
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None || !LayoutData.Fits(data, position, 2) || !LayoutData.Fits(data, position + 2, (long)LayoutData.U16(data, position) * columns * 2))
        {
            context.Fault(position, path, "An anchor array is missing, lies outside the table or is truncated; the subtable is ignored.");
            return false;
        }

        int rows = LayoutData.U16(data, position);
        long cells = (long)rows * columns;
        if (!context.Charge(cells, position, path))
        {
            return false;
        }

        for (long i = 0; i < cells; i++)
        {
            long anchor = LayoutData.Offset16(data, position, position + 2 + (i * 2));
            if (anchor != LayoutData.None)
            {
                AnchorTable.Check(context, anchor, path);
            }
        }

        matrix = new AnchorMatrix(context.Data, (int)position, rows, columns);
        return true;
    }
}

/// <summary>
/// The glyph positioning table <c>GPOS</c> (OpenType 1.9.1; chapter 12 FR-LYT-019): the common lists of
/// <see cref="OpenTypeLayoutTable"/> and the subtables of lookup types 1 to 9, parsed into validated structures. Nothing is applied
/// here; shaping is chapter 12 section 4.5.
/// </summary>
internal sealed class GposTable : OpenTypeLayoutTable
{
    private GposTable(LayoutContext context, LayoutHeader header)
        : base(context, header)
    {
    }

    /// <inheritdoc/>
    public override int ExtensionLookupType => (int)GposLookupType.Extension;

    /// <inheritdoc/>
    public override int MaxLookupType => (int)GposLookupType.Extension;

    /// <summary>Loads the <c>GPOS</c> table of a face; the table data is read now, its structures on first use.</summary>
    /// <param name="directory">The table directory of the face.</param>
    /// <param name="reporter">The reporter for PS1202, kept for the structures parsed later.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202 reported).</returns>
    public static GposTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        var context = LayoutContext.ForTable(directory, SfntTag.Gpos, reporter);
        return context is null ? null : Parse(context);
    }

    /// <summary>Parses a <c>GPOS</c> table from its bytes.</summary>
    /// <param name="data">The table.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <param name="partName">The name of the font file for diagnostics.</param>
    /// <param name="tableOffset">The offset of the table in the file, for diagnostics.</param>
    /// <param name="structure">The name of the table in diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static GposTable? Parse(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? partName = null, long tableOffset = 0, string structure = "GPOS")
    {
        return Parse(new LayoutContext(data, reporter, partName, tableOffset, structure));
    }

    /// <summary>Parses a <c>GPOS</c> table.</summary>
    /// <param name="context">The table data and diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static GposTable? Parse(LayoutContext context)
    {
        return TryParseHeader(context, out LayoutHeader header) ? new GposTable(context, header) : null;
    }

    /// <inheritdoc/>
    internal override LookupSubtable? ParseSubtable(int lookupType, int position, string path)
    {
        LayoutContext context = Context;
        return (GposLookupType)lookupType switch
        {
            GposLookupType.Single => SinglePositioningSubtable.Parse(context, position, path),
            GposLookupType.Pair => PairPositioningSubtable.Parse(context, position, path),
            GposLookupType.Cursive => CursivePositioningSubtable.Parse(context, position, path),
            GposLookupType.MarkToBase => MarkAttachmentSubtable.Parse(context, lookupType, position, path),
            GposLookupType.MarkToLigature => MarkLigatureSubtable.Parse(context, position, path),
            GposLookupType.MarkToMark => MarkAttachmentSubtable.Parse(context, lookupType, position, path),
            GposLookupType.Context => SequenceContextSubtable.Parse(context, lookupType, position, false, LookupCount, path),
            GposLookupType.ChainedContext => SequenceContextSubtable.Parse(context, lookupType, position, true, LookupCount, path),
            _ => null,
        };
    }
}

/// <summary>A single adjustment subtable, GPOS type 1 formats 1 (one value for all glyphs) and 2 (one value per coverage index).</summary>
internal sealed class SinglePositioningSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;

    private SinglePositioningSubtable(LayoutContext context, int format, int position, CoverageTable coverage, ValueFormat valueFormat, int valueCount)
        : base((int)GposLookupType.Single, format, position, coverage)
    {
        _data = context.Data;
        ValueFormat = valueFormat;
        ValueCount = valueCount;
    }

    /// <summary>Gets the format of the value records.</summary>
    public ValueFormat ValueFormat { get; }

    /// <summary>Gets the number of value records: 1 for format 1.</summary>
    public int ValueCount { get; }

    /// <summary>Finds the adjustment of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="value">The adjustment.</param>
    /// <returns><see langword="true"/> when the glyph is covered and has a value.</returns>
    public bool TryGetValue(ushort glyph, out ValueRecord value)
    {
        int index = Coverage.IndexOf(glyph);
        if (index < 0 || (Format == 2 && index >= ValueCount))
        {
            value = default;
            return false;
        }

        long record = Format == 1 ? Position + 6 : Position + 8 + ((long)index * ValueRecord.SizeOf(ValueFormat));
        value = ValueRecord.Read(_data, record, ValueFormat, Position);
        return true;
    }

    /// <summary>Parses the subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid.</returns>
    internal static LookupSubtable? Parse(LayoutContext context, int position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int format = LayoutData.U16(data, position);
        if (format is not 1 and not 2)
        {
            return SubtableParsing.UnknownFormat(context, position, path);
        }

        var valueFormat = (ValueFormat)LayoutData.U16(data, position + 4);
        int size = ValueRecord.SizeOf(valueFormat);
        int count = format == 1 ? 1 : LayoutData.U16(data, position + 6);
        long first = format == 1 ? position + 6 : position + 8;
        if (!LayoutData.Fits(data, position, format == 1 ? 6 : 8) || !LayoutData.Fits(data, first, (long)count * size))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        if (coverage is null || !context.Charge(count, position, path))
        {
            return null;
        }

        for (int i = 0; i < count; i++)
        {
            ValueRecord.CheckDevices(context, first + ((long)i * size), valueFormat, position, path);
        }

        return new SinglePositioningSubtable(context, format, position, coverage, valueFormat, count);
    }
}

/// <summary>A pair adjustment subtable, GPOS type 2 formats 1 (pair sets by glyph) and 2 (class pairs).</summary>
internal sealed class PairPositioningSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly bool _pairSetsSorted;

    private PairPositioningSubtable(
        LayoutContext context,
        int format,
        int position,
        CoverageTable coverage,
        ValueFormat first,
        ValueFormat second,
        int count,
        bool pairSetsSorted,
        ClassDefinition firstClasses,
        ClassDefinition secondClasses,
        int class1Count,
        int class2Count)
        : base((int)GposLookupType.Pair, format, position, coverage)
    {
        _data = context.Data;
        FirstValueFormat = first;
        SecondValueFormat = second;
        PairSetCount = count;
        _pairSetsSorted = pairSetsSorted;
        FirstClasses = firstClasses;
        SecondClasses = secondClasses;
        Class1Count = class1Count;
        Class2Count = class2Count;
    }

    /// <summary>Gets the format of the value records of the first glyph.</summary>
    public ValueFormat FirstValueFormat { get; }

    /// <summary>Gets the format of the value records of the second glyph.</summary>
    public ValueFormat SecondValueFormat { get; }

    /// <summary>Gets the number of pair sets (format 1).</summary>
    public int PairSetCount { get; }

    /// <summary>Gets the classes of first glyphs (format 2).</summary>
    public ClassDefinition FirstClasses { get; }

    /// <summary>Gets the classes of second glyphs (format 2).</summary>
    public ClassDefinition SecondClasses { get; }

    /// <summary>Gets the number of first-glyph classes (format 2).</summary>
    public int Class1Count { get; }

    /// <summary>Gets the number of second-glyph classes (format 2).</summary>
    public int Class2Count { get; }

    /// <summary>Finds the adjustments of a pair. Pair sets are searched in O(log n) when they are sorted, as they must be.</summary>
    /// <param name="first">The first glyph.</param>
    /// <param name="second">The second glyph.</param>
    /// <param name="firstValue">The adjustment of the first glyph.</param>
    /// <param name="secondValue">The adjustment of the second glyph.</param>
    /// <returns><see langword="true"/> when the subtable has a value for the pair.</returns>
    public bool TryGetPair(ushort first, ushort second, out ValueRecord firstValue, out ValueRecord secondValue)
    {
        firstValue = default;
        secondValue = default;
        int index = Coverage.IndexOf(first);
        if (index < 0)
        {
            return false;
        }

        int size1 = ValueRecord.SizeOf(FirstValueFormat);
        int size2 = ValueRecord.SizeOf(SecondValueFormat);
        long record;
        long parent;
        if (Format == 1)
        {
            if (index >= PairSetCount)
            {
                return false;
            }

            parent = LayoutData.Offset16(_data.Span, Position, Position + 10 + (index * 2L));
            record = FindInPairSet(parent, second, 2 + size1 + size2);
            if (record == LayoutData.None)
            {
                return false;
            }

            record += 2;
        }
        else
        {
            int class1 = FirstClasses.GetClass(first);
            int class2 = SecondClasses.GetClass(second);
            if (class1 >= Class1Count || class2 >= Class2Count)
            {
                return false;
            }

            parent = Position;
            record = Position + 16 + ((((long)class1 * Class2Count) + class2) * (size1 + size2));
        }

        firstValue = ValueRecord.Read(_data, record, FirstValueFormat, parent);
        secondValue = ValueRecord.Read(_data, record + size1, SecondValueFormat, parent);
        return true;
    }

    /// <summary>Parses the subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid.</returns>
    internal static LookupSubtable? Parse(LayoutContext context, int position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int format = LayoutData.U16(data, position);
        if (format is not 1 and not 2)
        {
            return SubtableParsing.UnknownFormat(context, position, path);
        }

        if (!LayoutData.Fits(data, position, format == 1 ? 10 : 16))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        var first = (ValueFormat)LayoutData.U16(data, position + 4);
        var second = (ValueFormat)LayoutData.U16(data, position + 6);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        if (coverage is null)
        {
            return null;
        }

        return format == 1 ? ParseFormat1(context, position, coverage, first, second, path) : ParseFormat2(context, position, coverage, first, second, path);
    }

    private static PairPositioningSubtable? ParseFormat1(LayoutContext context, int position, CoverageTable coverage, ValueFormat first, ValueFormat second, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int count = LayoutData.U16(data, position + 8);
        int size1 = ValueRecord.SizeOf(first);
        int recordSize = 2 + size1 + ValueRecord.SizeOf(second);
        if (!SubtableParsing.CheckCountedArrays(context, position, position + 10, count, recordSize, path))
        {
            return null;
        }

        bool sorted = true;
        for (int i = 0; i < count; i++)
        {
            long set = LayoutData.Offset16(data, position, position + 10 + (i * 2L));
            int pairs = LayoutData.U16(data, set);
            int previous = -1;
            for (int k = 0; k < pairs; k++)
            {
                long record = set + 2 + ((long)k * recordSize);
                int glyph = LayoutData.U16(data, record);
                sorted &= glyph > previous;
                previous = glyph;
                ValueRecord.CheckDevices(context, record + 2, first, set, path);
                ValueRecord.CheckDevices(context, record + 2 + size1, second, set, path);
            }
        }

        if (!sorted)
        {
            context.Fault(position, path, "The pair value records of a pair set are not sorted by second glyph; the sets are searched linearly.");
        }

        return new PairPositioningSubtable(context, 1, position, coverage, first, second, count, sorted, ClassDefinition.Empty, ClassDefinition.Empty, 0, 0);
    }

    private static PairPositioningSubtable? ParseFormat2(LayoutContext context, int position, CoverageTable coverage, ValueFormat first, ValueFormat second, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        var classes1 = ClassDefinition.Parse(context, LayoutData.Offset16(data, position, position + 8), path);
        ClassDefinition? classes2 = classes1 is null ? null : ClassDefinition.Parse(context, LayoutData.Offset16(data, position, position + 10), path);
        if (classes1 is null || classes2 is null)
        {
            return null;
        }

        int class1Count = LayoutData.U16(data, position + 12);
        int class2Count = LayoutData.U16(data, position + 14);
        int size1 = ValueRecord.SizeOf(first);
        int recordSize = size1 + ValueRecord.SizeOf(second);
        long records = (long)class1Count * class2Count;
        if (!LayoutData.Fits(data, position + 16, records * recordSize))
        {
            SubtableParsing.Truncated(context, position, path);
            return null;
        }

        if (((int)(first | second) & 0xF0) != 0)
        {
            if (!context.Charge(records, position, path))
            {
                return null;
            }

            for (long i = 0; i < records; i++)
            {
                long record = position + 16 + (i * recordSize);
                ValueRecord.CheckDevices(context, record, first, position, path);
                ValueRecord.CheckDevices(context, record + size1, second, position, path);
            }
        }

        return new PairPositioningSubtable(context, 2, position, coverage, first, second, 0, true, classes1, classes2, class1Count, class2Count);
    }

    private long FindInPairSet(long set, ushort second, int recordSize)
    {
        ReadOnlySpan<byte> data = _data.Span;
        int count = LayoutData.U16(data, set);
        if (!_pairSetsSorted)
        {
            for (int i = 0; i < count; i++)
            {
                long record = set + 2 + ((long)i * recordSize);
                if (LayoutData.U16(data, record) == second)
                {
                    return record;
                }
            }

            return LayoutData.None;
        }

        int low = 0;
        int high = count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >> 1);
            long record = set + 2 + ((long)middle * recordSize);
            ushort glyph = LayoutData.U16(data, record);
            if (second < glyph)
            {
                high = middle - 1;
            }
            else if (second > glyph)
            {
                low = middle + 1;
            }
            else
            {
                return record;
            }
        }

        return LayoutData.None;
    }
}

/// <summary>A cursive attachment subtable, GPOS type 3 format 1: the entry and exit anchors of each covered glyph.</summary>
internal sealed class CursivePositioningSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;

    private CursivePositioningSubtable(LayoutContext context, int position, CoverageTable coverage, int count)
        : base((int)GposLookupType.Cursive, 1, position, coverage)
    {
        _data = context.Data;
        EntryExitCount = count;
    }

    /// <summary>Gets the number of entry-exit records.</summary>
    public int EntryExitCount { get; }

    /// <summary>Finds the anchors of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="entry">The entry anchor; absent when the glyph has none.</param>
    /// <param name="exit">The exit anchor; absent when the glyph has none.</param>
    /// <returns><see langword="true"/> when the glyph is covered and has a record.</returns>
    public bool TryGetAnchors(ushort glyph, out AnchorTable entry, out AnchorTable exit)
    {
        int index = Coverage.IndexOf(glyph);
        if (index < 0 || index >= EntryExitCount)
        {
            entry = default;
            exit = default;
            return false;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long record = Position + 6 + (index * 4L);
        entry = AnchorTable.Read(_data, LayoutData.Offset16(data, Position, record));
        exit = AnchorTable.Read(_data, LayoutData.Offset16(data, Position, record + 2));
        return true;
    }

    /// <summary>Parses the subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid.</returns>
    internal static LookupSubtable? Parse(LayoutContext context, int position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (LayoutData.U16(data, position) != 1)
        {
            return SubtableParsing.UnknownFormat(context, position, path);
        }

        int count = LayoutData.U16(data, position + 4);
        if (!LayoutData.Fits(data, position, 6 + (count * 4L)))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        if (coverage is null || !context.Charge(count, position, path))
        {
            return null;
        }

        for (int i = 0; i < count * 2; i++)
        {
            AnchorTable.Check(context, LayoutData.Offset16(data, position, position + 6 + (i * 2L)), path);
        }

        return new CursivePositioningSubtable(context, position, coverage, count);
    }
}

/// <summary>
/// A mark-to-base subtable (GPOS type 4) or mark-to-mark subtable (GPOS type 6), format 1. Both have the same structure: marks of
/// <see cref="LookupSubtable.Coverage"/> attach to the glyphs of <see cref="BaseCoverage"/> (bases, or mark-2 glyphs).
/// </summary>
internal sealed class MarkAttachmentSubtable : LookupSubtable
{
    private MarkAttachmentSubtable(int lookupType, int position, CoverageTable markCoverage, CoverageTable baseCoverage, int markClassCount, MarkArray marks, AnchorMatrix bases)
        : base(lookupType, 1, position, markCoverage)
    {
        BaseCoverage = baseCoverage;
        MarkClassCount = markClassCount;
        Marks = marks;
        Bases = bases;
    }

    /// <summary>Gets the coverage of base glyphs (type 4) or of mark-2 glyphs (type 6).</summary>
    public CoverageTable BaseCoverage { get; }

    /// <summary>Gets the number of mark classes.</summary>
    public int MarkClassCount { get; }

    /// <summary>Gets the classes and anchors of the marks, by mark coverage index.</summary>
    public MarkArray Marks { get; }

    /// <summary>Gets the anchors of the bases (or mark-2 glyphs), by base coverage index and mark class.</summary>
    public AnchorMatrix Bases { get; }

    /// <summary>Parses the subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="lookupType">4 or 6.</param>
    /// <param name="position">The position.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid.</returns>
    internal static LookupSubtable? Parse(LayoutContext context, int lookupType, int position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (LayoutData.U16(data, position) != 1)
        {
            return SubtableParsing.UnknownFormat(context, position, path);
        }

        if (!LayoutData.Fits(data, position, 12))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        int classCount = LayoutData.U16(data, position + 6);
        var marks = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path + "/Mark");
        CoverageTable? bases = marks is null ? null : CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 4), path + "/Base");
        if (marks is null || bases is null
            || !MarkArray.TryParse(context, LayoutData.Offset16(data, position, position + 8), classCount, path + "/MarkArray", out MarkArray markArray)
            || !AnchorMatrix.TryParse(context, LayoutData.Offset16(data, position, position + 10), classCount, path + "/BaseArray", out AnchorMatrix baseArray))
        {
            return null;
        }

        return new MarkAttachmentSubtable(lookupType, position, marks, bases, classCount, markArray, baseArray);
    }
}

/// <summary>A mark-to-ligature subtable, GPOS type 5 format 1: marks attach to a component of a ligature.</summary>
internal sealed class MarkLigatureSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _ligatureArrayPosition;

    private MarkLigatureSubtable(LayoutContext context, int position, CoverageTable markCoverage, CoverageTable ligatureCoverage, int markClassCount, MarkArray marks, int ligatureArrayPosition, int ligatureCount)
        : base((int)GposLookupType.MarkToLigature, 1, position, markCoverage)
    {
        _data = context.Data;
        LigatureCoverage = ligatureCoverage;
        MarkClassCount = markClassCount;
        Marks = marks;
        _ligatureArrayPosition = ligatureArrayPosition;
        LigatureCount = ligatureCount;
    }

    /// <summary>Gets the coverage of ligatures.</summary>
    public CoverageTable LigatureCoverage { get; }

    /// <summary>Gets the number of mark classes.</summary>
    public int MarkClassCount { get; }

    /// <summary>Gets the classes and anchors of the marks, by mark coverage index.</summary>
    public MarkArray Marks { get; }

    /// <summary>Gets the number of ligature attach tables.</summary>
    public int LigatureCount { get; }

    /// <summary>Gets the anchors of a ligature, by component and mark class.</summary>
    /// <param name="ligatureIndex">The ligature coverage index.</param>
    /// <returns>The anchors; an empty matrix for an index without a ligature attach table.</returns>
    public AnchorMatrix GetLigatureAnchors(int ligatureIndex)
    {
        if (ligatureIndex < 0 || ligatureIndex >= LigatureCount)
        {
            return default;
        }

        long attach = LayoutData.Offset16(_data.Span, _ligatureArrayPosition, _ligatureArrayPosition + 2 + (ligatureIndex * 2L));
        return attach == LayoutData.None ? default : AnchorMatrix.At(_data, attach, MarkClassCount);
    }

    /// <summary>Parses the subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>The subtable, or <see langword="null"/> when it is invalid.</returns>
    internal static LookupSubtable? Parse(LayoutContext context, int position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (LayoutData.U16(data, position) != 1)
        {
            return SubtableParsing.UnknownFormat(context, position, path);
        }

        if (!LayoutData.Fits(data, position, 12))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        int classCount = LayoutData.U16(data, position + 6);
        var marks = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path + "/Mark");
        CoverageTable? ligatures = marks is null ? null : CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 4), path + "/Ligature");
        if (marks is null || ligatures is null
            || !MarkArray.TryParse(context, LayoutData.Offset16(data, position, position + 8), classCount, path + "/MarkArray", out MarkArray markArray))
        {
            return null;
        }

        long array = LayoutData.Offset16(data, position, position + 10);
        string arrayPath = path + "/LigatureArray";
        if (array == LayoutData.None || !LayoutData.Fits(data, array, 2) || !LayoutData.Fits(data, array + 2, LayoutData.U16(data, array) * 2L))
        {
            return SubtableParsing.Truncated(context, array, arrayPath);
        }

        int count = LayoutData.U16(data, array);
        if (!context.Charge(count, array, arrayPath))
        {
            return null;
        }

        for (int i = 0; i < count; i++)
        {
            long attach = LayoutData.Offset16(data, array, array + 2 + (i * 2L));
            string attachPath = arrayPath + "/" + LayoutData.Indexed("LigatureAttach", i);
            if (attach == LayoutData.None)
            {
                context.Fault(array, attachPath, "The ligature attach offset is null; marks do not attach to that ligature.");
                continue;
            }

            if (!AnchorMatrix.TryParse(context, attach, classCount, attachPath, out _))
            {
                return null;
            }
        }

        return new MarkLigatureSubtable(context, position, marks, ligatures, classCount, markArray, (int)array, count);
    }
}
