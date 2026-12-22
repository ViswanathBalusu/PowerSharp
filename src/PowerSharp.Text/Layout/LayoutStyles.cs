// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Lengths are float points and angles float degrees, the units that layout computes in (spec 12 section 3.4), not Length and Angle values.

#pragma warning disable CA1720 // Decimal, Single and Double are the member names of the text model (chapter 11 section 3.3), kept here so that the values map one to one.

/// <summary>The horizontal alignment of the lines of a paragraph (<c>algn</c>). The sides are absolute: left stays left in a right-to-left paragraph.</summary>
public enum LayoutAlignment
{
    /// <summary>Lines start at the left edge.</summary>
    Left = 0,

    /// <summary>Lines are centered.</summary>
    Center = 1,

    /// <summary>Lines end at the right edge.</summary>
    Right = 2,

    /// <summary>Lines but the last fill the width, by wider word spaces.</summary>
    Justify = 3,

    /// <summary>As <see cref="Justify"/>, with kashidas in Arabic text.</summary>
    JustifyLow = 4,

    /// <summary>Every line fills the width, by space between all characters.</summary>
    Distributed = 5,

    /// <summary>Every line fills the width, by space between Thai characters.</summary>
    ThaiDistributed = 6,
}

/// <summary>How text of different sizes is aligned on one line (<c>fontAlgn</c>).</summary>
public enum LayoutFontAlignment
{
    /// <summary>On the baseline.</summary>
    Auto = 0,

    /// <summary>At the top.</summary>
    Top = 1,

    /// <summary>At the center.</summary>
    Center = 2,

    /// <summary>On the baseline.</summary>
    Baseline = 3,

    /// <summary>At the bottom.</summary>
    Bottom = 4,
}

/// <summary>How text is aligned at a tab stop.</summary>
public enum LayoutTabAlignment
{
    /// <summary>The text starts at the stop.</summary>
    Left = 0,

    /// <summary>The text is centered at the stop.</summary>
    Center = 1,

    /// <summary>The text ends at the stop.</summary>
    Right = 2,

    /// <summary>The decimal separator is at the stop.</summary>
    Decimal = 3,
}

/// <summary>The capitalization of a run (<c>cap</c>).</summary>
public enum LayoutCaps
{
    /// <summary>As written.</summary>
    None = 0,

    /// <summary>Small capitals.</summary>
    Small = 1,

    /// <summary>All capitals.</summary>
    All = 2,
}

/// <summary>The 18 underline styles (<c>u</c>).</summary>
public enum UnderlineStyle
{
    /// <summary>No underline.</summary>
    None = 0,

    /// <summary>A single line under words only.</summary>
    Words = 1,

    /// <summary>A single line.</summary>
    Single = 2,

    /// <summary>Two lines.</summary>
    Double = 3,

    /// <summary>A thick line.</summary>
    Heavy = 4,

    /// <summary>A dotted line.</summary>
    Dotted = 5,

    /// <summary>A thick dotted line.</summary>
    DottedHeavy = 6,

    /// <summary>A dashed line.</summary>
    Dash = 7,

    /// <summary>A thick dashed line.</summary>
    DashHeavy = 8,

    /// <summary>A line of long dashes.</summary>
    DashLong = 9,

    /// <summary>A thick line of long dashes.</summary>
    DashLongHeavy = 10,

    /// <summary>Dots and dashes.</summary>
    DotDash = 11,

    /// <summary>Thick dots and dashes.</summary>
    DotDashHeavy = 12,

    /// <summary>Two dots and a dash.</summary>
    DotDotDash = 13,

    /// <summary>Two thick dots and a dash.</summary>
    DotDotDashHeavy = 14,

    /// <summary>A wavy line.</summary>
    Wavy = 15,

    /// <summary>A thick wavy line.</summary>
    WavyHeavy = 16,

    /// <summary>Two wavy lines.</summary>
    WavyDouble = 17,
}

/// <summary>The strike-through of a run (<c>strike</c>).</summary>
public enum StrikeStyle
{
    /// <summary>No line.</summary>
    None = 0,

    /// <summary>One line.</summary>
    Single = 1,

    /// <summary>Two lines.</summary>
    Double = 2,
}

/// <summary>The vertical anchor of the text in its box (<c>anchor</c>).</summary>
public enum LayoutAnchor
{
    /// <summary>At the top.</summary>
    Top = 0,

    /// <summary>In the middle.</summary>
    Center = 1,

    /// <summary>At the bottom.</summary>
    Bottom = 2,

    /// <summary>Justified over the height.</summary>
    Justified = 3,

    /// <summary>Distributed over the height.</summary>
    Distributed = 4,
}

/// <summary>The direction of the text of a box (<c>vert</c>).</summary>
public enum LayoutVerticalType
{
    /// <summary>Horizontal text.</summary>
    Horizontal = 0,

    /// <summary>Rotated by 90 degrees.</summary>
    Vertical = 1,

    /// <summary>Rotated by 270 degrees.</summary>
    Vertical270 = 2,

    /// <summary>Upright letters below each other, columns from left to right.</summary>
    WordArtVertical = 3,

    /// <summary>Upright East Asian characters, other text rotated by 90 degrees.</summary>
    EastAsianVertical = 4,

    /// <summary>As <see cref="EastAsianVertical"/>, with columns from left to right.</summary>
    MongolianVertical = 5,

    /// <summary>Upright letters below each other, columns from right to left.</summary>
    WordArtVerticalRtl = 6,
}

/// <summary>What happens to text that is too high for its box (<c>vertOverflow</c>).</summary>
public enum LayoutVerticalOverflow
{
    /// <summary>It leaves the box.</summary>
    Overflow = 0,

    /// <summary>It is cut after the last line that fits, which ends with an ellipsis.</summary>
    Ellipsis = 1,

    /// <summary>It is clipped.</summary>
    Clip = 2,
}

/// <summary>What happens to text that is too wide for its box (<c>horzOverflow</c>).</summary>
public enum LayoutHorizontalOverflow
{
    /// <summary>It leaves the box.</summary>
    Overflow = 0,

    /// <summary>It is clipped.</summary>
    Clip = 1,
}

/// <summary>How text and shape are fitted to each other.</summary>
public enum LayoutAutofitKind
{
    /// <summary>They are not.</summary>
    None = 0,

    /// <summary>The text shrinks.</summary>
    Normal = 1,

    /// <summary>The shape grows or shrinks.</summary>
    Shape = 2,
}

/// <summary>What a bullet is.</summary>
public enum LayoutBulletKind
{
    /// <summary>A character or an automatic number: <see cref="LayoutBullet.Text"/>.</summary>
    Text = 0,

    /// <summary>A picture: <see cref="LayoutBullet.PictureId"/>.</summary>
    Picture = 1,
}

#pragma warning restore CA1720

/// <summary>The typeface that a run asks for in one font slot (chapter 12 section 6.4.1).</summary>
/// <param name="Typeface">The typeface, with a theme reference already resolved; empty when the theme has none for the slot, which <paramref name="Scripts"/> or the default font of the slot then decides.</param>
/// <param name="Scripts">The script fonts of the theme font collection that the typeface came from (section 6.4.3), or <see langword="null"/> when it is not a theme font.</param>
public readonly record struct FontSlotRequest(string Typeface, ThemeScriptMap? Scripts = null);

/// <summary>The typefaces that a run asks for, by font slot.</summary>
/// <param name="Latin">The Latin slot.</param>
/// <param name="EastAsian">The East Asian slot.</param>
/// <param name="ComplexScript">The complex-script slot.</param>
/// <param name="Symbol">The symbol slot, or <see langword="null"/> when the run has no symbol typeface.</param>
public readonly record struct FontSlotRequests(FontSlotRequest Latin, FontSlotRequest EastAsian, FontSlotRequest ComplexScript, FontSlotRequest? Symbol = null);

/// <summary>
/// The formatting of a run, as far as layout needs it (chapter 12 section 3.4). What only paints (fill, outline, effects, highlight, the line of an underline, hyperlinks) stays
/// outside, behind <see cref="StyleKey"/>. Runs with the same formatting share one object.
/// </summary>
public sealed record LayoutRunStyle
{
    /// <summary>Gets the typefaces.</summary>
    public required FontSlotRequests Fonts { get; init; }

    /// <summary>Gets the font size in points, before autofit.</summary>
    public required float SizePt { get; init; }

    /// <summary>Gets a value indicating whether the text is bold.</summary>
    public bool Bold { get; init; }

    /// <summary>Gets a value indicating whether the text is italic.</summary>
    public bool Italic { get; init; }

    /// <summary>Gets the capitalization.</summary>
    public LayoutCaps Caps { get; init; }

    /// <summary>Gets the space added after every character, in points.</summary>
    public float SpacingPt { get; init; }

    /// <summary>Gets the font size in points from which kerning applies; 0 turns kerning off.</summary>
    public float KerningMinSizePt { get; init; }

    /// <summary>Gets the baseline offset as a fraction of the size: positive for superscript, negative for subscript.</summary>
    public float BaselineShift { get; init; }

    /// <summary>Gets the BCP 47 language tag.</summary>
    public required string Language { get; init; }

    /// <summary>Gets the alternate language, or <see langword="null"/>.</summary>
    public string? AlternateLanguage { get; init; }

    /// <summary>Gets the underline.</summary>
    public UnderlineStyle Underline { get; init; }

    /// <summary>Gets the strike-through.</summary>
    public StrikeStyle Strike { get; init; }

    /// <summary>Gets a value indicating whether the text runs from right to left.</summary>
    public bool RightToLeft { get; init; }

    /// <summary>Gets a value indicating whether numbers are horizontal in vertical text.</summary>
    public bool Kumimoji { get; init; }

    /// <summary>Gets a value indicating whether all glyphs get the same height.</summary>
    public bool NormalizeHeight { get; init; }

    /// <summary>
    /// Gets what stands for the highlight color: runs with the same color have the same value, and highlighted neighbours with it share
    /// one band. <see langword="null"/> when the text is not highlighted.
    /// </summary>
    public int? HighlightKey { get; init; }

    /// <summary>Gets the handle that whoever built the input maps to paints. Layout only passes it on.</summary>
    public int StyleKey { get; init; }
}

/// <summary>A line spacing, or a space before or after a paragraph.</summary>
/// <param name="IsPoints"><see langword="true"/> for points, <see langword="false"/> for a fraction of the line height.</param>
/// <param name="Value">The points, or the fraction (1 is a single line).</param>
public readonly record struct LayoutSpacing(bool IsPoints, float Value);

/// <summary>A tab stop.</summary>
/// <param name="PositionPt">The distance from the start edge of the text area, in points.</param>
/// <param name="Alignment">The alignment.</param>
public readonly record struct LayoutTabStop(float PositionPt, LayoutTabAlignment Alignment);

/// <summary>The formatting of a paragraph (chapter 12 section 3.4). Two styles are equal when their values are and they share the list of tab stops.</summary>
public sealed record LayoutParagraphStyle
{
    /// <summary>Gets the outline level, 0 to 8.</summary>
    public int Level { get; init; }

    /// <summary>Gets the margin at the start edge (<c>marL</c>), in points.</summary>
    public float MarginLeftPt { get; init; }

    /// <summary>Gets the margin at the end edge (<c>marR</c>), in points.</summary>
    public float MarginRightPt { get; init; }

    /// <summary>Gets the indent of the first line relative to <see cref="MarginLeftPt"/>, in points; negative for a hanging indent.</summary>
    public float IndentPt { get; init; }

    /// <summary>Gets the alignment.</summary>
    public LayoutAlignment Alignment { get; init; }

    /// <summary>Gets the distance of the default tab stops, in points.</summary>
    public float DefaultTabSizePt { get; init; } = 72;

    /// <summary>Gets a value indicating whether the paragraph runs from right to left.</summary>
    public bool RightToLeft { get; init; }

    /// <summary>Gets a value indicating whether East Asian words may be broken.</summary>
    public bool EastAsianLineBreak { get; init; } = true;

    /// <summary>Gets a value indicating whether Latin words may be broken.</summary>
    public bool LatinLineBreak { get; init; }

    /// <summary>Gets a value indicating whether punctuation may hang over the end edge.</summary>
    public bool HangingPunctuation { get; init; } = true;

    /// <summary>Gets the alignment of different sizes on a line.</summary>
    public LayoutFontAlignment FontAlignment { get; init; }

    /// <summary>Gets the line spacing.</summary>
    public LayoutSpacing LineSpacing { get; init; } = new(IsPoints: false, 1);

    /// <summary>Gets the space before the paragraph.</summary>
    public LayoutSpacing SpaceBefore { get; init; }

    /// <summary>Gets the space after the paragraph.</summary>
    public LayoutSpacing SpaceAfter { get; init; }

    /// <summary>Gets the tab stops in ascending order of their positions. Of several stops at one position the last counts.</summary>
    public IReadOnlyList<LayoutTabStop> TabStops { get; init; } = [];
}

/// <summary>The bullet of a paragraph (chapter 12 section 6.11.7). A paragraph that shows none has no object.</summary>
public sealed record LayoutBullet
{
    /// <summary>Gets what the bullet is.</summary>
    public required LayoutBulletKind Kind { get; init; }

    /// <summary>
    /// Gets the characters to draw: the bullet character, or the automatic number with its punctuation, in logical order; empty for a picture. They can be codes of a symbol font.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets the bullet as Unicode text, for the text that exporters attach to the glyphs. It differs from <see cref="Text"/> only for numbers that are drawn with a symbol font.</summary>
    public string LogicalText { get; init; } = string.Empty;

    /// <summary>Gets the formatting: that of the first run of the paragraph with the font, the size and the color of the bullet. Its size is the size of the bullet before autofit.</summary>
    public required LayoutRunStyle Style { get; init; }

    /// <summary>Gets the handle of the picture that whoever built the input maps to an image, or -1.</summary>
    public int PictureId { get; init; } = -1;

    /// <summary>Gets the width of the picture divided by its height; 1 when it is not known.</summary>
    public float PictureAspectRatio { get; init; } = 1;
}
