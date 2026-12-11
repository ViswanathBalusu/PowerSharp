// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>The vertical metrics of one glyph in font units, see <see cref="VerticalMetrics.GetMetrics"/>.</summary>
/// <param name="AdvanceHeight">The distance to the next glyph of a vertical line.</param>
/// <param name="TopSideBearing">The distance from the vertical origin to the top of the glyph's bounds (positive when the bounds lie below the origin).</param>
/// <param name="OriginY">The y coordinate of the vertical origin, in the coordinate system of the outline.</param>
/// <param name="IsFallback"><see langword="true"/> when the values were derived because the font has no vertical metrics.</param>
internal readonly record struct VerticalGlyphMetrics(int AdvanceHeight, int TopSideBearing, int OriginY, bool IsFallback);

/// <summary>
/// The vertical metrics of a face (chapter 12 section 4.1, FR-LYT-016), combined from <c>vhea</c>, <c>vmtx</c> and <c>VORG</c> with
/// the fallback for fonts that have none. The advance height and the top side bearing come from <c>vmtx</c>; the vertical origin
/// comes from <c>VORG</c> when the font has the table (fonts with CFF outlines), otherwise it is the top of the glyph's bounds plus
/// the top side bearing, as the specification of <c>vmtx</c> defines it.
/// </summary>
/// <remarks>
/// <para>
/// Without <c>vhea</c> and <c>vmtx</c> every glyph advances by the typographic ascender minus the descender, its vertical origin is
/// the typographic ascender and its top side bearing follows from the bounds of the glyph: ascender minus the top of the bounds.
/// A glyph without bounds (an empty outline) has the top side bearing 0. The glyph bounds are not known to this class (the outline
/// tables are read elsewhere), so the methods take the top of the bounds of the glyph, <c>yMax</c>, as an argument.
/// </para>
/// <para>
/// The line metrics <see cref="LineAscent"/>, <see cref="LineDescent"/> and <see cref="LineGap"/> are the <c>vhea</c> values: the
/// half-widths of a vertical line on each side of the vertical origin. Without <c>vhea</c> the specification gives no fallback; the
/// line is centred on the origin with the half of the fallback advance on each side (chapter 12 section 6.12.4). The type is immutable
/// and thread-safe.
/// </para>
/// </remarks>
internal sealed class VerticalMetrics
{
    private readonly HheaTable? _vhea;
    private readonly HmtxTable? _vmtx;
    private readonly VorgTable? _vorg;
    private readonly int _glyphCount;
    private readonly int _ascender;
    private readonly int _descender;
    private readonly int _fallbackAdvance;

    private VerticalMetrics(HheaTable? vhea, HmtxTable? vmtx, VorgTable? vorg, int glyphCount, int ascender, int descender)
    {
        _vhea = vhea;
        _vmtx = vmtx;
        _vorg = vorg;
        _glyphCount = glyphCount;
        _ascender = ascender;
        _descender = descender;
        _fallbackAdvance = Math.Clamp(ascender - descender, 0, ushort.MaxValue);
    }

    /// <summary>Gets a value indicating whether the face has usable <c>vhea</c> and <c>vmtx</c> tables; otherwise advances and bearings are derived.</summary>
    public bool HasVerticalMetrics => _vhea is not null && _vmtx is not null;

    /// <summary>Gets a value indicating whether the face has a usable <c>VORG</c> table.</summary>
    public bool HasVerticalOrigins => _vorg is not null;

    /// <summary>Gets the half-width of a vertical line on the leading side of the vertical origin (<c>vhea</c> <c>ascent</c>).</summary>
    public int LineAscent => _vhea is not null ? _vhea.Ascender : (_fallbackAdvance + 1) / 2;

    /// <summary>Gets the half-width of a vertical line on the trailing side of the vertical origin (<c>vhea</c> <c>descent</c>, negative).</summary>
    public int LineDescent => _vhea is not null ? _vhea.Descender : -(_fallbackAdvance / 2);

    /// <summary>Gets the gap between vertical lines (<c>vhea</c> <c>lineGap</c>); 0 without <c>vhea</c>.</summary>
    public int LineGap => _vhea?.LineGap ?? 0;

    /// <summary>Gets the typographic ascender used by the fallback.</summary>
    public int FallbackAscender => _ascender;

    /// <summary>Gets the typographic descender used by the fallback.</summary>
    public int FallbackDescender => _descender;

    /// <summary>Loads the vertical tables of a face and combines them.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="ascender">The typographic ascender of the font in font units, for the fallback (usually <c>hhea</c> or <c>OS/2</c>).</param>
    /// <param name="descender">The typographic descender of the font in font units (negative below the baseline), for the fallback.</param>
    /// <returns>The vertical metrics; never <see langword="null"/>, a face without vertical tables gets the fallback.</returns>
    public static VerticalMetrics Load(SfntDirectory directory, DiagnosticsReporter reporter, int glyphCount, int ascender, int descender)
    {
        HheaTable? vhea = VheaTable.Load(directory, reporter);
        HmtxTable? vmtx = VmtxTable.Load(directory, reporter, vhea, glyphCount);
        var vorg = VorgTable.Load(directory, reporter);
        return Create(vhea, vmtx, vorg, glyphCount, ascender, descender);
    }

    /// <summary>Combines vertical tables that were read already.</summary>
    /// <param name="vhea">The vertical header, or <see langword="null"/>.</param>
    /// <param name="vmtx">The vertical metrics, or <see langword="null"/>; ignored without <paramref name="vhea"/>.</param>
    /// <param name="vorg">The vertical origins, or <see langword="null"/>.</param>
    /// <param name="glyphCount">The glyph count of <c>maxp</c>.</param>
    /// <param name="ascender">The typographic ascender of the font in font units, for the fallback.</param>
    /// <param name="descender">The typographic descender of the font in font units, for the fallback.</param>
    /// <returns>The vertical metrics.</returns>
    public static VerticalMetrics Create(HheaTable? vhea, HmtxTable? vmtx, VorgTable? vorg, int glyphCount, int ascender, int descender)
    {
        // Metrics without their header cannot be trusted (the record count comes from the header), so they are dropped together.
        bool usable = vhea is { IsVertical: true } && vmtx is { IsVertical: true };
        return new VerticalMetrics(usable ? vhea : null, usable ? vmtx : null, vorg, Math.Max(glyphCount, 0), ascender, descender);
    }

    /// <summary>Gets the advance height of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <returns>The advance height in font units; for a face without vertical metrics the typographic ascender minus the descender; 0 for a glyph ID outside the font.</returns>
    public int GetAdvanceHeight(int glyphId)
    {
        if ((uint)glyphId >= (uint)_glyphCount)
        {
            return 0;
        }

        return _vmtx is not null ? _vmtx.GetAdvance(glyphId) : _fallbackAdvance;
    }

    /// <summary>Gets the top side bearing of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="glyphYMax">The top of the bounds of the glyph in font units, or <see langword="null"/> for a glyph without outline; needed only by the fallback.</param>
    /// <returns>The top side bearing in font units; for a face without vertical metrics the ascender minus <paramref name="glyphYMax"/>, or 0 for a glyph without bounds.</returns>
    public int GetTopSideBearing(int glyphId, int? glyphYMax)
    {
        if ((uint)glyphId >= (uint)_glyphCount)
        {
            return 0;
        }

        if (_vmtx is not null)
        {
            return _vmtx.GetSideBearing(glyphId);
        }

        return glyphYMax is int top ? _ascender - top : 0;
    }

    /// <summary>Gets the y coordinate of the vertical origin of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="glyphYMax">The top of the bounds of the glyph in font units, or <see langword="null"/> for a glyph without outline; needed when the origin follows from <c>vmtx</c>.</param>
    /// <returns>
    /// The <c>VORG</c> value (its default for a glyph without record) when the face has the table; otherwise the top of the bounds plus the
    /// top side bearing; the typographic ascender when the glyph has no bounds or the face has no vertical metrics.
    /// </returns>
    public int GetVerticalOriginY(int glyphId, int? glyphYMax)
    {
        if ((uint)glyphId >= (uint)_glyphCount)
        {
            return _ascender;
        }

        if (_vorg is not null)
        {
            return _vorg.GetVertOriginY(glyphId);
        }

        if (_vmtx is not null && glyphYMax is int top)
        {
            return top + _vmtx.GetSideBearing(glyphId);
        }

        return _ascender;
    }

    /// <summary>Gets the vertical metrics of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="glyphYMax">The top of the bounds of the glyph in font units, or <see langword="null"/> for a glyph without outline.</param>
    /// <returns>The advance height, top side bearing and vertical origin; see the single accessors for the rules.</returns>
    public VerticalGlyphMetrics GetMetrics(int glyphId, int? glyphYMax)
    {
        return new VerticalGlyphMetrics(
            GetAdvanceHeight(glyphId),
            GetTopSideBearing(glyphId, glyphYMax),
            GetVerticalOriginY(glyphId, glyphYMax),
            _vmtx is null);
    }
}
