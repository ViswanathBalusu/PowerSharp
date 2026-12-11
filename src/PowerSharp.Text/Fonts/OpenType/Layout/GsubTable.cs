// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Layout;

/// <summary>The lookup types of GSUB (OpenType 1.9.1, "GSUB — Glyph substitution table").</summary>
internal enum GsubLookupType
{
    /// <summary>Type 1: replace one glyph with one glyph.</summary>
    Single = 1,

    /// <summary>Type 2: replace one glyph with a sequence.</summary>
    Multiple = 2,

    /// <summary>Type 3: replace one glyph with one of its alternates.</summary>
    Alternate = 3,

    /// <summary>Type 4: replace a sequence with a ligature.</summary>
    Ligature = 4,

    /// <summary>Type 5: sequence context.</summary>
    Context = 5,

    /// <summary>Type 6: chained sequence context.</summary>
    ChainedContext = 6,

    /// <summary>Type 7: extension (resolved while parsing; never the type of a parsed subtable).</summary>
    Extension = 7,

    /// <summary>Type 8: reverse chained single substitution.</summary>
    ReverseChainedSingle = 8,
}

/// <summary>
/// The glyph substitution table <c>GSUB</c> (OpenType 1.9.1; chapter 12 FR-LYT-019): the common lists of
/// <see cref="OpenTypeLayoutTable"/> and the subtables of lookup types 1 to 8, parsed into validated structures. Nothing is applied
/// here; shaping is chapter 12 section 4.5.
/// </summary>
internal sealed class GsubTable : OpenTypeLayoutTable
{
    private GsubTable(LayoutContext context, LayoutHeader header)
        : base(context, header)
    {
    }

    /// <inheritdoc/>
    public override int ExtensionLookupType => (int)GsubLookupType.Extension;

    /// <inheritdoc/>
    public override int MaxLookupType => (int)GsubLookupType.ReverseChainedSingle;

    /// <summary>Loads the <c>GSUB</c> table of a face; the table data is read now, its structures on first use.</summary>
    /// <param name="directory">The table directory of the face.</param>
    /// <param name="reporter">The reporter for PS1202, kept for the structures parsed later.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202 reported).</returns>
    public static GsubTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        var context = LayoutContext.ForTable(directory, SfntTag.Gsub, reporter);
        return context is null ? null : Parse(context);
    }

    /// <summary>Parses a <c>GSUB</c> table from its bytes.</summary>
    /// <param name="data">The table.</param>
    /// <param name="reporter">The reporter for PS1202.</param>
    /// <param name="partName">The name of the font file for diagnostics.</param>
    /// <param name="tableOffset">The offset of the table in the file, for diagnostics.</param>
    /// <param name="structure">The name of the table in diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static GsubTable? Parse(ReadOnlyMemory<byte> data, DiagnosticsReporter reporter, string? partName = null, long tableOffset = 0, string structure = "GSUB")
    {
        return Parse(new LayoutContext(data, reporter, partName, tableOffset, structure));
    }

    /// <summary>Parses a <c>GSUB</c> table.</summary>
    /// <param name="context">The table data and diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when it is unusable (PS1202 reported).</returns>
    public static GsubTable? Parse(LayoutContext context)
    {
        return TryParseHeader(context, out LayoutHeader header) ? new GsubTable(context, header) : null;
    }

    /// <inheritdoc/>
    internal override LookupSubtable? ParseSubtable(int lookupType, int position, string path)
    {
        LayoutContext context = Context;
        return (GsubLookupType)lookupType switch
        {
            GsubLookupType.Single => SingleSubstitutionSubtable.Parse(context, position, path),
            GsubLookupType.Multiple => SequenceSubstitutionSubtable.Parse(context, lookupType, position, path),
            GsubLookupType.Alternate => SequenceSubstitutionSubtable.Parse(context, lookupType, position, path),
            GsubLookupType.Ligature => LigatureSubstitutionSubtable.Parse(context, position, path),
            GsubLookupType.Context => SequenceContextSubtable.Parse(context, lookupType, position, false, LookupCount, path),
            GsubLookupType.ChainedContext => SequenceContextSubtable.Parse(context, lookupType, position, true, LookupCount, path),
            GsubLookupType.ReverseChainedSingle => ReverseChainSubstitutionSubtable.Parse(context, position, path),
            _ => null,
        };
    }
}

/// <summary>Helpers shared by the subtable parsers of GSUB and GPOS.</summary>
internal static class SubtableParsing
{
    /// <summary>Reports a subtable whose format is unknown.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position of the subtable.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>Always <see langword="null"/>.</returns>
    public static LookupSubtable? UnknownFormat(LayoutContext context, int position, string path)
    {
        context.Fault(position, path, "The subtable format " + LayoutData.U16(context.Span, position).ToString(CultureInfo.InvariantCulture) + " is unknown; the subtable is ignored.");
        return null;
    }

    /// <summary>Reports a subtable that is truncated or has an offset outside the table.</summary>
    /// <param name="context">The table.</param>
    /// <param name="position">The position of the faulty structure.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns>Always <see langword="null"/>.</returns>
    public static LookupSubtable? Truncated(LayoutContext context, long position, string path)
    {
        context.Fault(position, path, "The subtable is truncated or has an offset outside the table; it is ignored.");
        return null;
    }

    /// <summary>
    /// Checks an array of offsets to structures made of a <c>uint16</c> count and <paramref name="elementSize"/> bytes per element
    /// (sequences, alternate sets, ligature sets, pair sets): every offset must be non-null and the structure must fit.
    /// </summary>
    /// <param name="context">The table.</param>
    /// <param name="basePosition">The structure the offsets count from.</param>
    /// <param name="offsetsPosition">The position of the first offset.</param>
    /// <param name="count">The number of offsets.</param>
    /// <param name="elementSize">The size of an element of the target structures.</param>
    /// <param name="path">The path for diagnostics.</param>
    /// <returns><see langword="true"/> when every target fits.</returns>
    public static bool CheckCountedArrays(LayoutContext context, long basePosition, long offsetsPosition, int count, int elementSize, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        if (!LayoutData.Fits(data, offsetsPosition, count * 2L))
        {
            Truncated(context, basePosition, path);
            return false;
        }

        if (!context.Charge(count, basePosition, path))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            long target = LayoutData.Offset16(data, basePosition, offsetsPosition + (i * 2L));
            if (target == LayoutData.None || !LayoutData.Fits(data, target, 2) || !LayoutData.Fits(data, target + 2, LayoutData.U16(data, target) * (long)elementSize))
            {
                Truncated(context, target, path + "/" + LayoutData.Indexed("Set", i));
                return false;
            }

            if (!context.Charge(LayoutData.U16(data, target), target, path))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>A single substitution subtable, GSUB type 1 formats 1 (delta) and 2 (array).</summary>
internal sealed class SingleSubstitutionSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;

    private SingleSubstitutionSubtable(LayoutContext context, int format, int position, CoverageTable coverage, short delta, int substituteCount)
        : base((int)GsubLookupType.Single, format, position, coverage)
    {
        _data = context.Data;
        DeltaGlyphId = delta;
        Substitutes = format == 2 ? UInt16Array.At(_data, position + 6, substituteCount) : UInt16Array.Empty;
    }

    /// <summary>Gets the delta added to covered glyph IDs, modulo 65536 (format 1).</summary>
    public short DeltaGlyphId { get; }

    /// <summary>Gets the substitutes by coverage index (format 2).</summary>
    public UInt16Array Substitutes { get; }

    /// <summary>Finds the substitute of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="substitute">The substitute.</param>
    /// <returns><see langword="true"/> when the glyph is covered and has a substitute.</returns>
    public bool TrySubstitute(ushort glyph, out ushort substitute)
    {
        int index = Coverage.IndexOf(glyph);
        if (index >= 0 && Format == 1)
        {
            substitute = unchecked((ushort)(glyph + DeltaGlyphId));
            return true;
        }

        if (index >= 0 && index < Substitutes.Count)
        {
            substitute = Substitutes[index];
            return true;
        }

        substitute = 0;
        return false;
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

        int count = format == 2 ? LayoutData.U16(data, position + 4) : 0;
        if (!LayoutData.Fits(data, position, 6 + (count * 2L)))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        return coverage is null ? null : new SingleSubstitutionSubtable(context, format, position, coverage, LayoutData.S16(data, position + 4), count);
    }
}

/// <summary>
/// A multiple substitution subtable (GSUB type 2) or alternate substitution subtable (GSUB type 3), format 1: per coverage index, a
/// sequence that replaces the glyph (type 2) or the alternates to choose from (type 3).
/// </summary>
internal sealed class SequenceSubstitutionSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;

    private SequenceSubstitutionSubtable(LayoutContext context, int lookupType, int position, CoverageTable coverage, int count)
        : base(lookupType, 1, position, coverage)
    {
        _data = context.Data;
        Count = count;
    }

    /// <summary>Gets the number of sequences or alternate sets.</summary>
    public int Count { get; }

    /// <summary>Gets the sequence or alternate set of a coverage index.</summary>
    /// <param name="coverageIndex">The coverage index.</param>
    /// <returns>The glyphs; empty for an index without a sequence (an empty multiple substitution sequence deletes the glyph).</returns>
    public UInt16Array GetGlyphs(int coverageIndex)
    {
        if (coverageIndex < 0 || coverageIndex >= Count)
        {
            return UInt16Array.Empty;
        }

        ReadOnlySpan<byte> data = _data.Span;
        long target = LayoutData.Offset16(data, Position, Position + 6 + (coverageIndex * 2L));
        return target == LayoutData.None ? UInt16Array.Empty : UInt16Array.At(_data, target + 2, LayoutData.U16(data, target));
    }

    /// <summary>Finds the sequence or alternate set of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="glyphs">The glyphs.</param>
    /// <returns><see langword="true"/> when the glyph is covered and has a sequence or set.</returns>
    public bool TryGetGlyphs(ushort glyph, out UInt16Array glyphs)
    {
        int index = Coverage.IndexOf(glyph);
        glyphs = GetGlyphs(index);
        return index >= 0 && index < Count;
    }

    /// <summary>Parses the subtable.</summary>
    /// <param name="context">The table.</param>
    /// <param name="lookupType">2 or 3.</param>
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

        if (!LayoutData.Fits(data, position, 6))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        int count = LayoutData.U16(data, position + 4);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        if (coverage is null || !SubtableParsing.CheckCountedArrays(context, position, position + 6, count, 2, path))
        {
            return null;
        }

        return new SequenceSubstitutionSubtable(context, lookupType, position, coverage, count);
    }
}

/// <summary>One ligature of a ligature set: the ligature glyph and the components after the first.</summary>
internal readonly struct LigatureRecord
{
    /// <summary>Initializes a ligature.</summary>
    /// <param name="glyph">The ligature glyph.</param>
    /// <param name="components">The components from the second.</param>
    public LigatureRecord(ushort glyph, UInt16Array components)
    {
        Glyph = glyph;
        Components = components;
    }

    /// <summary>Gets the ligature glyph.</summary>
    public ushort Glyph { get; }

    /// <summary>Gets the components from the second; the first is the covered glyph.</summary>
    public UInt16Array Components { get; }

    /// <summary>Gets the number of components, including the first.</summary>
    public int ComponentCount => Components.Count + 1;
}

/// <summary>A ligature substitution subtable, GSUB type 4 format 1: per coverage index, the ligatures in order of preference.</summary>
internal sealed class LigatureSubstitutionSubtable : LookupSubtable
{
    private readonly ReadOnlyMemory<byte> _data;

    private LigatureSubstitutionSubtable(LayoutContext context, int position, CoverageTable coverage, int count)
        : base((int)GsubLookupType.Ligature, 1, position, coverage)
    {
        _data = context.Data;
        LigatureSetCount = count;
    }

    /// <summary>Gets the number of ligature sets.</summary>
    public int LigatureSetCount { get; }

    /// <summary>Counts the ligatures of the set of a coverage index.</summary>
    /// <param name="coverageIndex">The coverage index of the first component.</param>
    /// <returns>The number of ligatures; 0 for an index without a set.</returns>
    public int GetLigatureCount(int coverageIndex)
    {
        long set = SetPosition(coverageIndex);
        return set == LayoutData.None ? 0 : LayoutData.U16(_data.Span, set);
    }

    /// <summary>Gets a ligature of the set of a coverage index.</summary>
    /// <param name="coverageIndex">The coverage index of the first component.</param>
    /// <param name="index">The index of the ligature in its set.</param>
    /// <returns>The ligature.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ligature does not exist.</exception>
    public LigatureRecord GetLigature(int coverageIndex, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, GetLigatureCount(coverageIndex));
        ReadOnlySpan<byte> data = _data.Span;
        long set = SetPosition(coverageIndex);
        long ligature = LayoutData.Offset16(data, set, set + 2 + (index * 2L));
        int componentCount = LayoutData.U16(data, ligature + 2);
        return new LigatureRecord(LayoutData.U16(data, ligature), UInt16Array.At(_data, ligature + 4, componentCount - 1));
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

        if (!LayoutData.Fits(data, position, 6))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        int count = LayoutData.U16(data, position + 4);
        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        if (coverage is null || !SubtableParsing.CheckCountedArrays(context, position, position + 6, count, 2, path))
        {
            return null;
        }

        for (int i = 0; i < count; i++)
        {
            long set = LayoutData.Offset16(data, position, position + 6 + (i * 2L));
            int ligatures = LayoutData.U16(data, set);
            for (int k = 0; k < ligatures; k++)
            {
                long ligature = LayoutData.Offset16(data, set, set + 2 + (k * 2L));
                int components = LayoutData.U16(data, ligature + 2);
                if (ligature == LayoutData.None || !LayoutData.Fits(data, ligature, 4) || components == 0 || !LayoutData.Fits(data, ligature + 4, (components - 1) * 2L))
                {
                    return SubtableParsing.Truncated(context, ligature, path + "/" + LayoutData.Indexed("LigatureSet", i) + "/" + LayoutData.Indexed("Ligature", k));
                }
            }
        }

        return new LigatureSubstitutionSubtable(context, position, coverage, count);
    }

    private long SetPosition(int coverageIndex)
    {
        return coverageIndex < 0 || coverageIndex >= LigatureSetCount
            ? LayoutData.None
            : LayoutData.Offset16(_data.Span, Position, Position + 6 + (coverageIndex * 2L));
    }
}

/// <summary>A reverse chained single substitution subtable, GSUB type 8 format 1.</summary>
internal sealed class ReverseChainSubstitutionSubtable : LookupSubtable
{
    private ReverseChainSubstitutionSubtable(int position, CoverageTable coverage, CoverageTable[] backtrack, CoverageTable[] lookahead, UInt16Array substitutes)
        : base((int)GsubLookupType.ReverseChainedSingle, 1, position, coverage)
    {
        BacktrackCoverages = backtrack;
        LookaheadCoverages = lookahead;
        Substitutes = substitutes;
    }

    /// <summary>Gets the backtrack coverages, nearest glyph first.</summary>
    public IReadOnlyList<CoverageTable> BacktrackCoverages { get; }

    /// <summary>Gets the lookahead coverages.</summary>
    public IReadOnlyList<CoverageTable> LookaheadCoverages { get; }

    /// <summary>Gets the substitutes by coverage index.</summary>
    public UInt16Array Substitutes { get; }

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

        if (!LayoutData.Fits(data, position, 6))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, position + 2), path);
        long cursor = position + 4;
        CoverageTable[]? backtrack = ParseCoverages(context, position, ref cursor, path + "/Backtrack");
        CoverageTable[]? lookahead = backtrack is null ? null : ParseCoverages(context, position, ref cursor, path + "/Lookahead");
        if (coverage is null || backtrack is null || lookahead is null)
        {
            return null;
        }

        int count = LayoutData.U16(data, cursor);
        if (!LayoutData.Fits(data, cursor, 2 + (count * 2L)))
        {
            return SubtableParsing.Truncated(context, position, path);
        }

        return new ReverseChainSubstitutionSubtable(position, coverage, backtrack, lookahead, UInt16Array.At(context.Data, cursor + 2, count));
    }

    private static CoverageTable[]? ParseCoverages(LayoutContext context, int position, ref long cursor, string path)
    {
        ReadOnlySpan<byte> data = context.Span;
        int count = LayoutData.U16(data, cursor);
        if (!LayoutData.Fits(data, cursor, 2 + (count * 2L) + 2))
        {
            context.Fault(position, path, "The coverage offsets are truncated; the subtable is ignored.");
            return null;
        }

        if (!context.Charge(count, position, path))
        {
            return null;
        }

        var coverages = new CoverageTable[count];
        for (int i = 0; i < count; i++)
        {
            var coverage = CoverageTable.Parse(context, LayoutData.Offset16(data, position, cursor + 2 + (i * 2L)), path);
            if (coverage is null)
            {
                return null;
            }

            coverages[i] = coverage;
        }

        cursor += 2 + (count * 2L);
        return coverages;
    }
}
