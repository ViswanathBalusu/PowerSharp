// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The line and decoration metrics of a <see cref="FontFace"/> in font units (chapter 12 sections 3.3 and 6.1.3): the <c>hhea</c>
/// metrics, the typographic and Windows metrics of <c>OS/2</c>, x-height and cap height, underline, strikeout, subscript and
/// superscript, and the vertical line metrics.
/// </summary>
/// <remarks>
/// <para>
/// Every length is in font units (<see cref="UnitsPerEm"/> to the em) with y up: ascenders are positive above the baseline and
/// descenders negative below it, except <see cref="WinDescent"/>, which <c>OS/2</c> stores as a positive distance below the baseline.
/// Which pair of ascender and descender layout uses is a calibration choice of chapter 12 section 6.11.2; all of them are here.
/// </para>
/// <para>
/// Where a value comes from (section 6.1.3): x-height and cap height from <c>OS/2</c> version 2 or later, otherwise from the top of
/// the bounds of the glyphs of <c>x</c> and <c>H</c> (half and seven tenths of the em when the font lacks those glyphs); strikeout from
/// <c>OS/2</c>, otherwise at half the x-height with the underline thickness; underline from <c>post</c>, otherwise from the CFF Top
/// DICT, otherwise a tenth of the em below the baseline and a twentieth thick. A face without <c>hhea</c> takes its ascender, descender
/// and line gap from the typographic metrics of <c>OS/2</c>. Subscript and superscript values are those of <c>OS/2</c> (0 when the
/// font has no <c>OS/2</c> table). The vertical metrics come from <c>vhea</c>, or are centred on the vertical origin with the
/// typographic ascender minus descender as the column width (FR-LYT-016).
/// </para>
/// <para>The object is immutable and thread-safe.</para>
/// </remarks>
public sealed class FontMetrics
{
    internal FontMetrics()
    {
    }

    /// <summary>Gets the number of font units per em, 16 to 16384.</summary>
    public int UnitsPerEm { get; internal init; }

    /// <summary>Gets the ascender of <c>hhea</c>: the distance from the baseline to the top of a line.</summary>
    public int Ascender { get; internal init; }

    /// <summary>Gets the descender of <c>hhea</c>: the signed distance from the baseline to the bottom of a line, negative below it.</summary>
    public int Descender { get; internal init; }

    /// <summary>Gets the line gap of <c>hhea</c>.</summary>
    public int LineGap { get; internal init; }

    /// <summary>Gets <c>sTypoAscender</c> of <c>OS/2</c>.</summary>
    public int TypoAscender { get; internal init; }

    /// <summary>Gets <c>sTypoDescender</c> of <c>OS/2</c>, negative below the baseline.</summary>
    public int TypoDescender { get; internal init; }

    /// <summary>Gets <c>sTypoLineGap</c> of <c>OS/2</c>.</summary>
    public int TypoLineGap { get; internal init; }

    /// <summary>Gets a value indicating whether <c>OS/2</c> <c>fsSelection</c> bit 7 (<c>USE_TYPO_METRICS</c>) is set.</summary>
    public bool UseTypoMetrics { get; internal init; }

    /// <summary>Gets <c>usWinAscent</c> of <c>OS/2</c>: the distance above the baseline that Windows clips to.</summary>
    public int WinAscent { get; internal init; }

    /// <summary>Gets <c>usWinDescent</c> of <c>OS/2</c>: the distance below the baseline that Windows clips to, positive.</summary>
    public int WinDescent { get; internal init; }

    /// <summary>Gets the height of lower-case letters above the baseline.</summary>
    public int XHeight { get; internal init; }

    /// <summary>Gets the height of capital letters above the baseline.</summary>
    public int CapHeight { get; internal init; }

    /// <summary>Gets the position of the top of the underline, negative below the baseline.</summary>
    public int UnderlinePosition { get; internal init; }

    /// <summary>Gets the thickness of the underline.</summary>
    public int UnderlineThickness { get; internal init; }

    /// <summary>Gets the position of the bottom of the strikeout stroke above the baseline.</summary>
    public int StrikeoutPosition { get; internal init; }

    /// <summary>Gets the thickness of the strikeout stroke.</summary>
    public int StrikeoutSize { get; internal init; }

    /// <summary>Gets the horizontal size of subscript glyphs (<c>ySubscriptXSize</c>).</summary>
    public int SubscriptXSize { get; internal init; }

    /// <summary>Gets the vertical size of subscript glyphs (<c>ySubscriptYSize</c>).</summary>
    public int SubscriptYSize { get; internal init; }

    /// <summary>Gets the horizontal offset of subscript glyphs (<c>ySubscriptXOffset</c>).</summary>
    public int SubscriptXOffset { get; internal init; }

    /// <summary>Gets the offset of subscript glyphs below the baseline (<c>ySubscriptYOffset</c>, positive downwards).</summary>
    public int SubscriptYOffset { get; internal init; }

    /// <summary>Gets the horizontal size of superscript glyphs (<c>ySuperscriptXSize</c>).</summary>
    public int SuperscriptXSize { get; internal init; }

    /// <summary>Gets the vertical size of superscript glyphs (<c>ySuperscriptYSize</c>).</summary>
    public int SuperscriptYSize { get; internal init; }

    /// <summary>Gets the horizontal offset of superscript glyphs (<c>ySuperscriptXOffset</c>).</summary>
    public int SuperscriptXOffset { get; internal init; }

    /// <summary>Gets the offset of superscript glyphs above the baseline (<c>ySuperscriptYOffset</c>).</summary>
    public int SuperscriptYOffset { get; internal init; }

    /// <summary>Gets the italic angle counter-clockwise from the vertical (<c>post</c>, else the CFF Top DICT); negative for fonts that lean to the right.</summary>
    public Angle ItalicAngle { get; internal init; }

    /// <summary>Gets a value indicating whether every glyph has the same advance width (<c>post</c> <c>isFixedPitch</c>).</summary>
    public bool IsFixedPitch { get; internal init; }

    /// <summary>Gets a value indicating whether the face has usable <c>vhea</c> and <c>vmtx</c> tables; otherwise the vertical metrics are derived.</summary>
    public bool HasVerticalMetrics { get; internal init; }

    /// <summary>Gets the half-width of a vertical line on the leading side of the vertical origin (<c>vhea</c> <c>ascent</c>).</summary>
    public int VerticalAscender { get; internal init; }

    /// <summary>Gets the half-width of a vertical line on the trailing side of the vertical origin (<c>vhea</c> <c>descent</c>), negative.</summary>
    public int VerticalDescender { get; internal init; }

    /// <summary>Gets the gap between vertical lines (<c>vhea</c> <c>lineGap</c>).</summary>
    public int VerticalLineGap { get; internal init; }
}
