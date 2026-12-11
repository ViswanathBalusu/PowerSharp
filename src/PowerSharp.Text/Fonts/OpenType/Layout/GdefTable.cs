// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Layout;

/// <summary>The glyph classes of the GDEF glyph class definition (OpenType 1.9.1, "Glyph class definition table").</summary>
internal enum GlyphClass
{
    /// <summary>Not classified (class 0, or a class the specification does not define).</summary>
    Unassigned = 0,

    /// <summary>A base glyph: a single character, spacing glyph.</summary>
    Base = 1,

    /// <summary>A ligature glyph: multiple characters, spacing glyph.</summary>
    Ligature = 2,

    /// <summary>A mark glyph: a non-spacing combining glyph.</summary>
    Mark = 3,

    /// <summary>A component glyph: part of a single character, spacing glyph.</summary>
    Component = 4,
}

/// <summary>A ligature caret (OpenType 1.9.1, "Caret value tables"), formats 1 to 3.</summary>
/// <param name="Format">1: a coordinate; 2: a contour point; 3: a coordinate with a device or variation-index table.</param>
/// <param name="Coordinate">The caret position in font units along the text direction (formats 1 and 3).</param>
/// <param name="PointIndex">The contour point that gives the position (format 2), or -1.</param>
/// <param name="Device">The device or variation-index table of the coordinate (format 3).</param>
internal readonly record struct CaretValue(int Format, short Coordinate, int PointIndex, DeviceTable Device);

/// <summary>
/// The glyph definition table <c>GDEF</c>, versions 1.0, 1.2 and 1.3 (OpenType 1.9.1; chapter 12 FR-LYT-018): glyph classes,
/// attachment points, ligature carets, mark attachment classes, mark glyph sets (1.2) and the item variation store (1.3).
/// </summary>
/// <remarks>
/// <para>
/// The table is small and is validated as a whole when it is loaded; per-glyph data is read on demand from the table bytes. A fault
/// disables only the structure that holds it, with PS1202: a glyph class definition outside the table means no glyph classes, the
/// ligature caret list still works. A header shorter than its version says keeps the fields that fit.
/// </para>
/// <para>
/// The item variation store is checked (format 1, region list and data offsets inside the table) and exposed as a position in the
/// table; it is interpreted by the variation support of chapter 12 section 4.13 (T12.15.03).
/// </para>
/// </remarks>
internal sealed class GdefTable
{
    private readonly LayoutContext _context;
    private readonly CoverageTable? _attachCoverage;
    private readonly long _attachList;
    private readonly int _attachCount;
    private readonly CoverageTable? _caretCoverage;
    private readonly long _caretList;
    private readonly int _caretCount;
    private readonly CoverageTable?[] _markGlyphSets;

    private GdefTable(LayoutContext context, int major, int minor)
    {
        _context = context;
        MajorVersion = major;
        MinorVersion = minor;
        ReadOnlySpan<byte> data = context.Span;
        long headerLength = minor >= 3 ? 18 : minor >= 2 ? 14 : 12;
        bool fullHeader = LayoutData.Fits(data, 0, headerLength);
        if (!fullHeader)
        {
            context.Fault(0, string.Empty, "The header is shorter than its version needs; the fields that do not fit are ignored.");
        }

        GlyphClasses = ParseClasses(context, LayoutData.Offset16(data, 0, 4), "GlyphClassDef");
        (_attachCoverage, _attachList, _attachCount) = ParseAttachList(context, LayoutData.Offset16(data, 0, 6));
        (_caretCoverage, _caretList, _caretCount) = ParseCaretList(context, LayoutData.Offset16(data, 0, 8));
        MarkAttachmentClasses = ParseClasses(context, LayoutData.Offset16(data, 0, 10), "MarkAttachClassDef");
        _markGlyphSets = minor >= 2 && LayoutData.Fits(data, 0, 14) ? ParseMarkGlyphSets(context, LayoutData.Offset16(data, 0, 12)) : [];
        ItemVariationStorePosition = minor >= 3 && LayoutData.Fits(data, 0, 18) ? CheckVariationStore(context, LayoutData.Offset32(data, 0, 14)) : LayoutData.None;
    }

    /// <summary>Gets the major version, 1.</summary>
    public int MajorVersion { get; }

    /// <summary>Gets the minor version: 0, 2 or 3 (later minor versions are read as 3).</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the glyph class definition, or <see langword="null"/> when the table has none or it is invalid.</summary>
    public ClassDefinition? GlyphClasses { get; }

    /// <summary>Gets the mark attachment class definition, or <see langword="null"/> when the table has none or it is invalid.</summary>
    public ClassDefinition? MarkAttachmentClasses { get; }

    /// <summary>Gets the number of mark glyph sets (version 1.2 and later); invalid sets count and contain nothing.</summary>
    public int MarkGlyphSetCount => _markGlyphSets.Length;

    /// <summary>Gets the position of the item variation store (version 1.3), or <see cref="LayoutData.None"/>.</summary>
    public long ItemVariationStorePosition { get; }

    /// <summary>Gets the bytes of the table, which <see cref="ItemVariationStorePosition"/> indexes.</summary>
    public ReadOnlyMemory<byte> Data => _context.Data;

    /// <summary>Loads the <c>GDEF</c> table of a face.</summary>
    /// <param name="directory">The table directory of the face.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202 reported).</returns>
    public static GdefTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        var context = LayoutContext.ForTable(directory, SfntTag.Gdef, reporter);
        return context is null ? null : Parse(context);
    }

    /// <summary>Parses a <c>GDEF</c> table from its bytes.</summary>
    /// <param name="data">The table.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <param name="partName">The name of the font file for diagnostics.</param>
    /// <param name="tableOffset">The offset of the table in the file, for diagnostics.</param>
    /// <param name="structure">The name of the table in diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static GdefTable? Parse(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? partName = null, long tableOffset = 0, string structure = "GDEF")
    {
        return Parse(new LayoutContext(data, reporter, partName, tableOffset, structure));
    }

    /// <summary>Parses a <c>GDEF</c> table.</summary>
    /// <param name="context">The table data and diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static GdefTable? Parse(LayoutContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, 0, 4))
        {
            context.Fault(0, string.Empty, "The table is shorter than its version; it is ignored.");
            return null;
        }

        int major = LayoutData.U16(data, 0);
        int minor = LayoutData.U16(data, 2);
        if (major != 1)
        {
            context.Fault(0, string.Empty, "The major version " + major.ToString(CultureInfo.InvariantCulture) + " is not supported; the table is ignored.");
            return null;
        }

        return new GdefTable(context, major, minor);
    }

    /// <summary>Gets the class of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns>The class; <see cref="GlyphClass.Unassigned"/> without a glyph class definition.</returns>
    public GlyphClass GetGlyphClass(ushort glyph)
    {
        int value = GlyphClasses?.GetClass(glyph) ?? 0;
        return value is >= 1 and <= 4 ? (GlyphClass)value : GlyphClass.Unassigned;
    }

    /// <summary>Gets the mark attachment class of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns>The class; 0 without a mark attachment class definition.</returns>
    public int GetMarkAttachmentClass(ushort glyph)
    {
        return MarkAttachmentClasses?.GetClass(glyph) ?? 0;
    }

    /// <summary>Gets the attachment points (contour point indexes) of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns>The point indexes in increasing order; empty when the glyph has none.</returns>
    public UInt16Array GetAttachmentPoints(ushort glyph)
    {
        int index = _attachCoverage?.IndexOf(glyph) ?? -1;
        if (index < 0 || index >= _attachCount)
        {
            return UInt16Array.Empty;
        }

        ReadOnlySpan<byte> data = _context.Span;
        long point = LayoutData.Offset16(data, _attachList, _attachList + 4 + (index * 2L));
        return point == LayoutData.None ? UInt16Array.Empty : UInt16Array.At(_context.Data, point + 2, LayoutData.U16(data, point));
    }

    /// <summary>Counts the ligature carets of a glyph.</summary>
    /// <param name="glyph">The ligature glyph ID.</param>
    /// <returns>The number of carets (components minus one); 0 when the glyph has none.</returns>
    public int GetLigatureCaretCount(ushort glyph)
    {
        long ligature = LigatureGlyphPosition(glyph);
        return ligature == LayoutData.None ? 0 : LayoutData.U16(_context.Span, ligature);
    }

    /// <summary>Gets a ligature caret of a glyph.</summary>
    /// <param name="glyph">The ligature glyph ID.</param>
    /// <param name="index">The index of the caret, in increasing coordinate order.</param>
    /// <returns>The caret; format 0 when it was ignored as faulty.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public CaretValue GetLigatureCaret(ushort glyph, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, GetLigatureCaretCount(glyph));
        ReadOnlySpan<byte> data = _context.Span;
        long ligature = LigatureGlyphPosition(glyph);
        return ReadCaret(_context.Data, LayoutData.Offset16(data, ligature, ligature + 2 + (index * 2L)));
    }

    /// <summary>Gets a mark glyph set.</summary>
    /// <param name="index">The index of the set, as in the <c>markFilteringSet</c> of a lookup.</param>
    /// <returns>The coverage of the set, or <see langword="null"/> when it does not exist or is invalid.</returns>
    public CoverageTable? GetMarkGlyphSet(int index)
    {
        return index >= 0 && index < _markGlyphSets.Length ? _markGlyphSets[index] : null;
    }

    /// <summary>Tells whether a glyph belongs to a mark glyph set.</summary>
    /// <param name="index">The index of the set.</param>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns><see langword="true"/> when the set exists and covers the glyph.</returns>
    public bool IsInMarkGlyphSet(int index, ushort glyph)
    {
        return GetMarkGlyphSet(index)?.Contains(glyph) ?? false;
    }

    private static CaretValue ReadCaret(ReadOnlyMemory<byte> table, long position)
    {
        ReadOnlySpan<byte> data = table.Span;
        int format = position == LayoutData.None ? 0 : LayoutData.U16(data, position);
        if (!LayoutData.Fits(data, position, format == 3 ? 6 : 4))
        {
            return default;
        }

        return format switch
        {
            1 => new CaretValue(1, LayoutData.S16(data, position + 2), -1, default),
            2 => new CaretValue(2, 0, LayoutData.U16(data, position + 2), default),
            3 => new CaretValue(3, LayoutData.S16(data, position + 2), -1, DeviceTable.Read(table, LayoutData.Offset16(data, position, position + 4))),
            _ => default,
        };
    }

    private static ClassDefinition? ParseClasses(LayoutContext context, long position, string path)
    {
        return position == LayoutData.None ? null : ClassDefinition.Parse(context, position, path);
    }

    private static (CoverageTable? Coverage, long List, int Count) ParseAttachList(LayoutContext context, long position)
    {
        const string Path = "AttachList";
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return (null, LayoutData.None, 0);
        }

        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 2L))
        {
            context.Fault(position, Path, "The attachment point list lies outside the table or is truncated; it is ignored.");
            return (null, LayoutData.None, 0);
        }

        int count = LayoutData.U16(data, position + 2);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position), Path);
        if (coverage is null || !context.Charge(count, position, Path))
        {
            return (null, LayoutData.None, 0);
        }

        for (int i = 0; i < count; i++)
        {
            long point = LayoutData.Offset16(data, position, position + 4 + (i * 2L));
            if (point == LayoutData.None || !LayoutData.Fits(data, point, 2) || !LayoutData.Fits(data, point + 2, LayoutData.U16(data, point) * 2L))
            {
                context.Fault(point, Path + "/" + LayoutData.Indexed("AttachPoint", i), "An attachment point table is missing, lies outside the table or is truncated; the list is ignored.");
                return (null, LayoutData.None, 0);
            }
        }

        return (coverage, position, count);
    }

    private static (CoverageTable? Coverage, long List, int Count) ParseCaretList(LayoutContext context, long position)
    {
        const string Path = "LigCaretList";
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return (null, LayoutData.None, 0);
        }

        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 2L))
        {
            context.Fault(position, Path, "The ligature caret list lies outside the table or is truncated; it is ignored.");
            return (null, LayoutData.None, 0);
        }

        int count = LayoutData.U16(data, position + 2);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position), Path);
        if (coverage is null || !context.Charge(count, position, Path))
        {
            return (null, LayoutData.None, 0);
        }

        for (int i = 0; i < count; i++)
        {
            long ligature = LayoutData.Offset16(data, position, position + 4 + (i * 2L));
            string ligaturePath = Path + "/" + LayoutData.Indexed("LigGlyph", i);
            if (ligature == LayoutData.None || !LayoutData.Fits(data, ligature, 2) || !LayoutData.Fits(data, ligature + 2, LayoutData.U16(data, ligature) * 2L))
            {
                context.Fault(ligature, ligaturePath, "A ligature glyph table is missing, lies outside the table or is truncated; the list is ignored.");
                return (null, LayoutData.None, 0);
            }

            int carets = LayoutData.U16(data, ligature);
            if (!context.Charge(carets, ligature, ligaturePath))
            {
                return (null, LayoutData.None, 0);
            }

            for (int k = 0; k < carets; k++)
            {
                CheckCaret(context, LayoutData.Offset16(data, ligature, ligature + 2 + (k * 2L)), ligaturePath);
            }
        }

        return (coverage, position, count);
    }

    private static void CheckCaret(LayoutContext context, long position, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int format = position == LayoutData.None ? 0 : LayoutData.U16(data, position);
        if (format is < 1 or > 3 || !LayoutData.Fits(data, position, format == 3 ? 6 : 4))
        {
            context.Fault(position, path, "A caret value is missing, lies outside the table or has an unknown format; the caret is ignored.");
            return;
        }

        string? fault = format == 3 ? DeviceTable.Validate(data, LayoutData.Offset16(data, position, position + 4)) : null;
        if (fault is not null)
        {
            context.Fault(position, path, fault);
        }
    }

    private static CoverageTable?[] ParseMarkGlyphSets(LayoutContext context, long position)
    {
        const string Path = "MarkGlyphSetsDef";
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return [];
        }

        if (!LayoutData.Fits(data, position, 4) || !LayoutData.Fits(data, position + 4, LayoutData.U16(data, position + 2) * 4L))
        {
            context.Fault(position, Path, "The mark glyph sets lie outside the table or are truncated; they are ignored.");
            return [];
        }

        if (LayoutData.U16(data, position) != 1)
        {
            context.Fault(position, Path, "The mark glyph sets format is unknown; they are ignored.");
            return [];
        }

        int count = LayoutData.U16(data, position + 2);
        if (!context.Charge(count, position, Path))
        {
            return [];
        }

        var sets = new CoverageTable?[count];
        for (int i = 0; i < count; i++)
        {
            sets[i] = CoverageTable.Parse(context, LayoutData.Offset32(data, position, position + 4 + (i * 4L)), Path + "/" + LayoutData.Indexed("Set", i));
        }

        return sets;
    }

    private static long CheckVariationStore(LayoutContext context, long position)
    {
        const string Path = "ItemVarStore";
        ReadOnlySpan<byte> data = context.Span;
        if (position == LayoutData.None)
        {
            return LayoutData.None;
        }

        if (!LayoutData.Fits(data, position, 8) || !LayoutData.Fits(data, position + 8, LayoutData.U16(data, position + 6) * 4L))
        {
            context.Fault(position, Path, "The item variation store lies outside the table or is truncated; it is ignored.");
            return LayoutData.None;
        }

        if (LayoutData.U16(data, position) != 1)
        {
            context.Fault(position, Path, "The item variation store format is unknown; it is ignored.");
            return LayoutData.None;
        }

        long regions = LayoutData.Offset32(data, position, position + 2);
        if (regions == LayoutData.None || !LayoutData.Fits(data, regions, 4))
        {
            context.Fault(position, Path, "The variation region list lies outside the table; the item variation store is ignored.");
            return LayoutData.None;
        }

        int count = LayoutData.U16(data, position + 6);
        for (int i = 0; i < count; i++)
        {
            long itemData = LayoutData.Offset32(data, position, position + 8 + (i * 4L));
            if (itemData == LayoutData.None || !LayoutData.Fits(data, itemData, 6))
            {
                context.Fault(position, Path, "An item variation data table lies outside the table; the item variation store is ignored.");
                return LayoutData.None;
            }
        }

        return position;
    }

    private long LigatureGlyphPosition(ushort glyph)
    {
        int index = _caretCoverage?.IndexOf(glyph) ?? -1;
        return index < 0 || index >= _caretCount
            ? LayoutData.None
            : LayoutData.Offset16(_context.Span, _caretList, _caretList + 4 + (index * 2L));
    }
}
