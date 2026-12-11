// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Fonts;

/// <summary>The parts of a face that the shaping engine of <c>PowerSharp.Text.Shaping</c> reads (chapter 12 section 6.10).</summary>
public sealed partial class FontFace
{
    private readonly Lock _layoutLock = new();
    private LayoutTables? _layoutTables;

    /// <summary>Gets the <c>GDEF</c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal GdefTable? Gdef => GetLayoutTables().Gdef;

    /// <summary>Gets the <c>GSUB</c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal GsubTable? Gsub => GetLayoutTables().Gsub;

    /// <summary>Gets the <c>GPOS</c> table, read on first use; <see langword="null"/> when the face has none or it is unusable (PS1202).</summary>
    internal GposTable? Gpos => GetLayoutTables().Gpos;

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

        return Math.Max(GetGlyphMetrics(glyphId, vertical).Advance, 0);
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

    /// <summary>The OpenType layout tables of the face that shaping has read so far.</summary>
    private sealed record LayoutTables(GdefTable? Gdef, GsubTable? Gsub, GposTable? Gpos);
}
