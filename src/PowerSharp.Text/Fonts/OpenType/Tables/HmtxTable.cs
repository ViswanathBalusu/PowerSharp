// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>
/// The horizontal metrics <c>hmtx</c> or the vertical metrics <c>vmtx</c> (OpenType 1.9.1, "hmtx" and "vmtx"; chapter 12 section 4.1,
/// FR-LYT-005): the advance and the side bearing of every glyph. A glyph beyond the full metric records repeats the last advance and
/// has its own side bearing in the array that follows.
/// </summary>
/// <remarks>
/// <para>
/// The table keeps its bytes and reads a glyph on request, so that parsing allocates nothing for the 65,535 glyphs a font may have.
/// The counts are validated once. A short table is repaired (PS1202, FR-LYT-024): records that do not fit are dropped and glyphs
/// without data repeat the last advance with a side bearing of 0. A <c>numberOfHMetrics</c> above the glyph count is cut to the glyph
/// count. A <c>numberOfHMetrics</c> of 0 or a table without a single complete record is ignored (<see langword="null"/>); layout then
/// falls back to the advances of the rasterizer. The table is immutable and thread-safe.
/// </para>
/// <para>
/// The same type reads <c>vmtx</c>: the "advance" is then the advance height and the "side bearing" the top side bearing.
/// </para>
/// </remarks>
internal sealed class HmtxTable
{
    /// <summary>The tag <c>vmtx</c> of the vertical metrics.</summary>
    public const uint VerticalTag = 0x766D7478;

    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _extraBearingCount;

    private HmtxTable(ReadOnlyMemory<byte> data, int metricCount, int glyphCount, int extraBearingCount, bool isVertical)
    {
        _data = data;
        NumberOfMetrics = metricCount;
        GlyphCount = glyphCount;
        _extraBearingCount = extraBearingCount;
        IsVertical = isVertical;
    }

    /// <summary>Gets a value indicating whether this is the vertical table <c>vmtx</c>.</summary>
    public bool IsVertical { get; }

    /// <summary>Gets the number of full metric records that the table holds, after repairs.</summary>
    public int NumberOfMetrics { get; }

    /// <summary>Gets the number of glyphs the table answers for: <c>maxp.numGlyphs</c>.</summary>
    public int GlyphCount { get; }

    /// <summary>Reads the <c>hmtx</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="hhea">The horizontal header; without it the table is not read.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static HmtxTable? Load(SfntDirectory directory, DiagnosticsReporter reporter, HheaTable? hhea, int glyphCount)
    {
        if (hhea is null || !TableDiagnostics.TryOpen(directory, SfntTag.Hmtx, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics))
        {
            return null;
        }

        return Parse(data, hhea.NumberOfMetrics, glyphCount, diagnostics);
    }

    /// <summary>Reads the <c>vmtx</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="vhea">The vertical header; without it the table is not read.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static HmtxTable? LoadVertical(SfntDirectory directory, DiagnosticsReporter reporter, HheaTable? vhea, int glyphCount)
    {
        if (vhea is null || !TableDiagnostics.TryOpen(directory, VerticalTag, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics))
        {
            return null;
        }

        return Parse(data, vhea.NumberOfMetrics, glyphCount, diagnostics, vertical: true);
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table; the table keeps them.</param>
    /// <param name="numberOfMetrics"><c>numberOfHMetrics</c> of <c>hhea</c> (or <c>numOfLongVerMetrics</c> of <c>vhea</c>).</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <param name="vertical"><see langword="true"/> for <c>vmtx</c>; it changes only <see cref="IsVertical"/> and the text of diagnostics.</param>
    /// <returns>The table, or <see langword="null"/> when no complete metric record is available (PS1202).</returns>
    public static HmtxTable? Parse(ReadOnlyMemory<byte> data, int numberOfMetrics, int glyphCount, in TableDiagnostics diagnostics, bool vertical = false)
    {
        string name = vertical ? "vmtx" : "hmtx";
        if (numberOfMetrics <= 0 || glyphCount <= 0)
        {
            diagnostics.Fault(0, "The number of metric records of the header is 0; the " + name + " table is ignored.");
            return null;
        }

        int metricCount = numberOfMetrics;
        if (metricCount > glyphCount)
        {
            diagnostics.Fault(0, "The header lists more metric records than the font has glyphs; the count is cut to the glyph count.");
            metricCount = glyphCount;
        }

        int available = data.Length / 4;
        if (metricCount > available)
        {
            diagnostics.Fault(data.Length, "The " + name + " table is shorter than the metric records of the header; the records that are missing are dropped.");
            metricCount = available;
        }

        if (metricCount == 0)
        {
            diagnostics.Fault(0, "The " + name + " table has no complete metric record and is ignored.");
            return null;
        }

        int wanted = glyphCount - metricCount;
        int bearingsAvailable = (data.Length - (metricCount * 4)) / 2;
        int extra = Math.Min(wanted, bearingsAvailable);
        if (extra < wanted && metricCount == numberOfMetrics)
        {
            diagnostics.Fault(data.Length, "The " + name + " table lacks side bearings for the glyphs after the metric records; they get 0.");
        }

        return new HmtxTable(data, metricCount, glyphCount, extra, vertical);
    }

    /// <summary>Gets the advance of a glyph in font units: width, or height for <c>vmtx</c>.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The advance; for a glyph after the last full record the advance of the last record; 0 for a glyph ID outside the font.</returns>
    public ushort GetAdvance(int glyphId)
    {
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return 0;
        }

        int record = glyphId < NumberOfMetrics ? glyphId : NumberOfMetrics - 1;
        return BinaryPrimitives.ReadUInt16BigEndian(_data.Span.Slice(record * 4));
    }

    /// <summary>Gets the side bearing of a glyph in font units: left, or top for <c>vmtx</c>.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The side bearing; 0 for a glyph without data and for a glyph ID outside the font.</returns>
    public short GetSideBearing(int glyphId)
    {
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            return 0;
        }

        if (glyphId < NumberOfMetrics)
        {
            return BinaryPrimitives.ReadInt16BigEndian(_data.Span.Slice((glyphId * 4) + 2));
        }

        int index = glyphId - NumberOfMetrics;
        return index < _extraBearingCount
            ? BinaryPrimitives.ReadInt16BigEndian(_data.Span.Slice((NumberOfMetrics * 4) + (index * 2)))
            : (short)0;
    }

    /// <summary>Gets the advance and the side bearing of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="advance">The advance in font units.</param>
    /// <param name="sideBearing">The side bearing in font units.</param>
    /// <returns><see langword="true"/> when the glyph ID is a glyph of the font.</returns>
    public bool TryGetMetrics(int glyphId, out ushort advance, out short sideBearing)
    {
        if ((uint)glyphId >= (uint)GlyphCount)
        {
            advance = 0;
            sideBearing = 0;
            return false;
        }

        advance = GetAdvance(glyphId);
        sideBearing = GetSideBearing(glyphId);
        return true;
    }
}
