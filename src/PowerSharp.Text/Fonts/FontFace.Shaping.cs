// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts;

/// <summary>The parts of a face that the shaping engine of <c>PowerSharp.Text.Shaping</c> reads (chapter 12 section 6.10).</summary>
public sealed partial class FontFace
{
    private readonly Lock _layoutLock = new();
    private LayoutTables? _layoutTables;
    private KernTableHolder? _kernTable;
    private BaseTableHolder? _baseTable;

    /// <summary>Gets the <c>GDEF</c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal GdefTable? Gdef => GetLayoutTables().Gdef;

    /// <summary>Gets the <c>GSUB</c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal GsubTable? Gsub => GetLayoutTables().Gsub;

    /// <summary>Gets the <c>GPOS</c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal GposTable? Gpos => GetLayoutTables().Gpos;

    /// <summary>
    /// Gets the legacy <c>kern</c> table, read on first use (chapter 12 section 6.10.1, step 6; FR-LYT-146); <see langword="null"/> when
    /// the face has none or it is unusable (PS1202).
    /// </summary>
    internal KernTable? Kern => GetKernTable();

    /// <summary>Gets the <c>BASE</c> table, read on first use (chapter 12 section 6.11.9); <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal BaseTable? Base => GetBaseTable();

    /// <summary>
    /// Gets the advance of a glyph in font units, the value <see cref="GetGlyphMetrics"/> gives, without computing the glyph bounds when
    /// the face has <c>hmtx</c> (chapter 12 section 6.10.1, step 6: positioning starts from the <c>hmtx</c> or <c>vmtx</c> advances).
    /// </summary>
    /// <param name="glyphId">The glyph ID, less than <see cref="GlyphCount"/>.</param>
    /// <param name="vertical"><see langword="true"/> for the advance height of vertical text.</param>
    /// <returns>The advance, zero or more.</returns>
    internal int GetAdvance(ushort glyphId, bool vertical)
    {
        if (!vertical && glyphId < GlyphCount && _hmtx.Value is { } hmtx)
        {
            int metricsGlyph = OutlineFormat == FontOutlineFormat.TrueType && _glyf.Value is { } glyf ? glyf.GetMetricsGlyphId(glyphId) : glyphId;
            int advance = hmtx.GetAdvance(metricsGlyph);
            return Math.Max(advance, 0);
        }

        return Math.Max(GetGlyphMetrics(glyphId, vertical: vertical).Advance, 0);
    }

    /// <summary>Gets the advance of a glyph at a variation instance (FR-LYT-332), in font units.</summary>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="vertical">Whether the advance is that of vertical text.</param>
    /// <param name="coordinates">The variation instance.</param>
    internal int GetAdvance(ushort glyphId, bool vertical, in VariationCoordinates coordinates)
    {
        return coordinates.IsDefault || Variations is null
            ? GetAdvance(glyphId, vertical)
            : Math.Max(GetGlyphMetrics(glyphId, coordinates, vertical).Advance, 0);
    }

    /// <summary>
    /// Reports PS1220 to the reporter of the face's load (FR-LYT-153): shaping text with the face exceeded <c>Shaping.MaxOperationsFactor</c>
    /// or <c>Shaping.MaxBufferFactor</c>, and the text is shaped without layout features. One report per face and kind of limit.
    /// </summary>
    /// <param name="bufferLimit"><see langword="true"/> for the buffer limit, <see langword="false"/> for the operation limit.</param>
    internal void ReportShapingLimitExceeded(bool bufferLimit)
    {
        TextLimits.ReportShapingLimitExceeded(_reporter, new DiagnosticLocation(PartName: _directory.Source.Name), bufferLimit);
    }

    /// <summary>Reports PS1202 to the reporter of the face's load: shaping met a fault of a layout table and repaired it.</summary>
    /// <param name="table">The table, such as <c>GSUB</c>.</param>
    /// <param name="fault">The fault and what was done, in one sentence without document text.</param>
    internal void ReportLayoutFault(string table, string fault)
    {
        FontFaults.ReportFault(_reporter, _directory.Source.Name, null, "face " + _directory.FaceIndex.ToString(CultureInfo.InvariantCulture) + "/" + table, fault);
    }

    private LayoutTables GetLayoutTables()
    {
        LayoutTables? tables = Volatile.Read(ref _layoutTables);
        if (tables is not null)
        {
            return tables;
        }

        lock (_layoutLock)
        {
            // Read under the lock, so that the faults of a damaged table are reported once.
            tables = _layoutTables;
            if (tables is null)
            {
                tables = new LayoutTables(
                    GdefTable.Load(Checked(SfntTag.Gdef), _reporter),
                    GsubTable.Load(Checked(SfntTag.Gsub), _reporter),
                    GposTable.Load(Checked(SfntTag.Gpos), _reporter));
                Volatile.Write(ref _layoutTables, tables);
            }

            return tables;
        }
    }

    private KernTable? GetKernTable()
    {
        KernTableHolder? holder = Volatile.Read(ref _kernTable);
        if (holder is not null)
        {
            return holder.Table;
        }

        lock (_layoutLock)
        {
            // Read under the lock, so that the faults of a damaged table are reported once.
            holder = _kernTable;
            if (holder is null)
            {
                holder = new KernTableHolder(_directory.Contains(KernTable.Tag) ? KernTable.Load(Checked(KernTable.Tag), _reporter) : null);
                Volatile.Write(ref _kernTable, holder);
            }

            return holder.Table;
        }
    }

    private BaseTable? GetBaseTable()
    {
        BaseTableHolder? holder = Volatile.Read(ref _baseTable);
        if (holder is not null)
        {
            return holder.Table;
        }

        lock (_layoutLock)
        {
            // Read under the lock, so that the faults of a damaged table are reported once.
            holder = _baseTable;
            if (holder is null)
            {
                holder = new BaseTableHolder(_directory.Contains(BaseTag.Table) ? BaseTable.Load(Checked(BaseTag.Table), _reporter) : null);
                Volatile.Write(ref _baseTable, holder);
            }

            return holder.Table;
        }
    }

    /// <summary>The OpenType layout tables of the face that shaping has read so far.</summary>
    private sealed record LayoutTables(GdefTable? Gdef, GsubTable? Gsub, GposTable? Gpos);

    /// <summary>The <c>BASE</c> table once read, <see langword="null"/> inside when the face has none.</summary>
    private sealed record BaseTableHolder(BaseTable? Table);

    /// <summary>The legacy <c>kern</c> table once read, <see langword="null"/> inside when the face has none.</summary>
    private sealed record KernTableHolder(KernTable? Table);
}
