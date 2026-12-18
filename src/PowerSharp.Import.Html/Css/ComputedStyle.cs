// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>
/// Where the computed value of a property came from (FR-IMP-369): the converter declares a property on a run or paragraph only when the origin is
/// <see cref="UserAgentSemantic"/> or <see cref="Author"/>, so that the formatting of the target is inherited otherwise.
/// </summary>
internal enum StyleOrigin : byte
{
    /// <summary>Nobody set the property: its value is the initial value, or one inherited from an element that did not set it either.</summary>
    Initial = 0,

    /// <summary>A structural rule of the UA style sheet set it (display, the margins of <c>p</c>, <c>ul</c> and <c>ol</c>, table cell padding): never declared.</summary>
    UserAgent = 1,

    /// <summary>A semantic rule of the UA style sheet set it (headings, inline semantics, list indentation): declared.</summary>
    UserAgentSemantic = 2,

    /// <summary>Author CSS (a <c>&lt;style&gt;</c> rule or a <c>style</c> attribute) or a presentational attribute such as <c>&lt;font color&gt;</c> set it: declared.</summary>
    Author = 3,
}

/// <summary>
/// The longhand properties that the cascade computes. The first <see cref="CssProperties.InheritedCount"/> properties inherit (FR-IMP-354), the rest do not.
/// </summary>
internal enum CssProperty : byte
{
    Color = 0,
    FontFamily = 1,
    FontSize = 2,
    FontWeight = 3,
    FontStyle = 4,
    FontVariantCaps = 5,
    LineHeight = 6,
    TextAlign = 7,
    TextIndent = 8,
    LetterSpacing = 9,
    WhiteSpace = 10,
    Direction = 11,
    TextTransform = 12,
    ListStyleType = 13,
    Visibility = 14,
    Display = 15,
    BackgroundColor = 16,
    MarginTop = 17,
    MarginRight = 18,
    MarginBottom = 19,
    MarginLeft = 20,
    PaddingTop = 21,
    PaddingRight = 22,
    PaddingBottom = 23,
    PaddingLeft = 24,
    BorderTopWidth = 25,
    BorderRightWidth = 26,
    BorderBottomWidth = 27,
    BorderLeftWidth = 28,
    BorderTopStyle = 29,
    BorderRightStyle = 30,
    BorderBottomStyle = 31,
    BorderLeftStyle = 32,
    BorderTopColor = 33,
    BorderRightColor = 34,
    BorderBottomColor = 35,
    BorderLeftColor = 36,
    VerticalAlign = 37,
    TextDecorationLine = 38,
    TextDecorationStyle = 39,
    TextDecorationThickness = 40,
    Width = 41,
    Height = 42,
}

/// <summary>Facts about <see cref="CssProperty"/>.</summary>
internal static class CssProperties
{
    /// <summary>The number of inherited properties; they come first in <see cref="CssProperty"/>.</summary>
    public const int InheritedCount = 15;

    /// <summary>The number of properties.</summary>
    public const int Count = 43;

    /// <summary>Tells whether a property inherits (FR-IMP-354).</summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> for <c>color</c>, the <c>font-*</c> properties, <c>line-height</c>, <c>text-align</c>, <c>text-indent</c>, <c>letter-spacing</c>, <c>white-space</c>, <c>direction</c>, <c>text-transform</c>, <c>list-style-type</c> and <c>visibility</c>.</returns>
    public static bool IsInherited(CssProperty property)
    {
        return (int)property < InheritedCount;
    }
}

/// <summary>A side of a box.</summary>
internal enum BoxSide
{
    /// <summary>The top side.</summary>
    Top = 0,

    /// <summary>The right side.</summary>
    Right = 1,

    /// <summary>The bottom side.</summary>
    Bottom = 2,

    /// <summary>The left side.</summary>
    Left = 3,
}

/// <summary>The computed <c>font-style</c>.</summary>
internal enum FontStyleKind
{
    /// <summary><c>normal</c>.</summary>
    Normal = 0,

    /// <summary><c>italic</c>.</summary>
    Italic = 1,

    /// <summary><c>oblique</c>, with or without an angle.</summary>
    Oblique = 2,
}

/// <summary>The computed <c>font-variant-caps</c>.</summary>
internal enum FontVariantCapsKind
{
    /// <summary><c>normal</c>.</summary>
    Normal = 0,

    /// <summary><c>small-caps</c>.</summary>
    SmallCaps = 1,

    /// <summary><c>all-small-caps</c>.</summary>
    AllSmallCaps = 2,

    /// <summary><c>petite-caps</c>.</summary>
    PetiteCaps = 3,

    /// <summary><c>all-petite-caps</c>.</summary>
    AllPetiteCaps = 4,

    /// <summary><c>unicase</c>.</summary>
    Unicase = 5,

    /// <summary><c>titling-caps</c>.</summary>
    TitlingCaps = 6,
}

/// <summary>The computed <c>text-align</c>; <c>start</c> and <c>end</c> stay as written because the paragraph direction decides what they mean (SR-IMP-071).</summary>
internal enum TextAlignKind
{
    /// <summary><c>start</c>.</summary>
    Start = 0,

    /// <summary><c>end</c>.</summary>
    End = 1,

    /// <summary><c>left</c>.</summary>
    Left = 2,

    /// <summary><c>right</c>.</summary>
    Right = 3,

    /// <summary><c>center</c>.</summary>
    Center = 4,

    /// <summary><c>justify</c>.</summary>
    Justify = 5,
}

/// <summary>The computed <c>white-space</c> (FR-IMP-361).</summary>
internal enum WhiteSpaceKind
{
    /// <summary><c>normal</c>.</summary>
    Normal = 0,

    /// <summary><c>nowrap</c>.</summary>
    Nowrap = 1,

    /// <summary><c>pre</c>.</summary>
    Pre = 2,

    /// <summary><c>pre-wrap</c>.</summary>
    PreWrap = 3,

    /// <summary><c>pre-line</c>.</summary>
    PreLine = 4,

    /// <summary><c>break-spaces</c>.</summary>
    BreakSpaces = 5,
}

/// <summary>The computed <c>direction</c>.</summary>
internal enum TextDirection
{
    /// <summary><c>ltr</c>.</summary>
    Ltr = 0,

    /// <summary><c>rtl</c>.</summary>
    Rtl = 1,
}

/// <summary>The computed <c>text-transform</c>.</summary>
internal enum TextTransformKind
{
    /// <summary><c>none</c>.</summary>
    None = 0,

    /// <summary><c>capitalize</c>.</summary>
    Capitalize = 1,

    /// <summary><c>uppercase</c>.</summary>
    Uppercase = 2,

    /// <summary><c>lowercase</c>.</summary>
    Lowercase = 3,
}

/// <summary>The computed <c>visibility</c>.</summary>
internal enum VisibilityKind
{
    /// <summary><c>visible</c>.</summary>
    Visible = 0,

    /// <summary><c>hidden</c>.</summary>
    Hidden = 1,

    /// <summary><c>collapse</c>.</summary>
    Collapse = 2,
}

/// <summary>
/// The computed <c>display</c>. <c>flex</c>, <c>grid</c>, <c>flow-root</c> and <c>-webkit-box</c> are <see cref="Block"/>, <c>inline-flex</c> and <c>inline-grid</c>
/// are <see cref="InlineBlock"/>, because the importer has no other use for them.
/// </summary>
internal enum DisplayKind
{
    /// <summary><c>inline</c>, the initial value.</summary>
    Inline = 0,

    /// <summary><c>none</c>.</summary>
    None = 1,

    /// <summary><c>block</c>.</summary>
    Block = 2,

    /// <summary><c>inline-block</c>.</summary>
    InlineBlock = 3,

    /// <summary><c>list-item</c>.</summary>
    ListItem = 4,

    /// <summary><c>table</c>.</summary>
    Table = 5,

    /// <summary><c>inline-table</c>.</summary>
    InlineTable = 6,

    /// <summary><c>table-row</c>.</summary>
    TableRow = 7,

    /// <summary><c>table-cell</c>.</summary>
    TableCell = 8,

    /// <summary><c>table-row-group</c>.</summary>
    TableRowGroup = 9,

    /// <summary><c>table-header-group</c>.</summary>
    TableHeaderGroup = 10,

    /// <summary><c>table-footer-group</c>.</summary>
    TableFooterGroup = 11,

    /// <summary><c>table-column</c>.</summary>
    TableColumn = 12,

    /// <summary><c>table-column-group</c>.</summary>
    TableColumnGroup = 13,

    /// <summary><c>table-caption</c>.</summary>
    TableCaption = 14,

    /// <summary><c>contents</c>: the element makes no box but its children do.</summary>
    Contents = 15,
}

/// <summary>The computed style of a border (<c>border-*-style</c>).</summary>
internal enum BorderStyleKind
{
    /// <summary><c>none</c>, the initial value.</summary>
    None = 0,

    /// <summary><c>hidden</c>.</summary>
    Hidden = 1,

    /// <summary><c>dotted</c>.</summary>
    Dotted = 2,

    /// <summary><c>dashed</c>.</summary>
    Dashed = 3,

    /// <summary><c>solid</c>.</summary>
    Solid = 4,

    /// <summary><c>double</c>.</summary>
    Double = 5,

    /// <summary><c>groove</c>.</summary>
    Groove = 6,

    /// <summary><c>ridge</c>.</summary>
    Ridge = 7,

    /// <summary><c>inset</c>.</summary>
    Inset = 8,

    /// <summary><c>outset</c>.</summary>
    Outset = 9,
}

/// <summary>The lines of <c>text-decoration-line</c>.</summary>
[Flags]
internal enum TextDecorationLines
{
    /// <summary><c>none</c>.</summary>
    None = 0,

    /// <summary><c>underline</c>.</summary>
    Underline = 1,

    /// <summary><c>overline</c>.</summary>
    Overline = 2,

    /// <summary><c>line-through</c>.</summary>
    LineThrough = 4,

    /// <summary><c>blink</c>.</summary>
    Blink = 8,
}

/// <summary>The computed <c>text-decoration-style</c>.</summary>
internal enum TextDecorationStyleKind
{
    /// <summary><c>solid</c>, the initial value.</summary>
    Solid = 0,

    /// <summary><c>double</c>.</summary>
    Double = 1,

    /// <summary><c>dotted</c>.</summary>
    Dotted = 2,

    /// <summary><c>dashed</c>.</summary>
    Dashed = 3,

    /// <summary><c>wavy</c>.</summary>
    Wavy = 4,
}

/// <summary>The kind of a computed <c>line-height</c>.</summary>
internal enum LineHeightKind
{
    /// <summary><c>normal</c>.</summary>
    Normal = 0,

    /// <summary>A number: a multiple of the font size of the element (inherited as the number).</summary>
    Number = 1,

    /// <summary>A percentage, kept as a multiple of the font size (a deviation from CSS, whose computed value is a length; SR-IMP-072 treats it like a number).</summary>
    Percentage = 2,

    /// <summary>A length, in points.</summary>
    Length = 3,
}

/// <summary>A computed <c>line-height</c>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Value">The multiple of the font size for <see cref="LineHeightKind.Number"/> and <see cref="LineHeightKind.Percentage"/> (1.5 for <c>150%</c>), the length in points for <see cref="LineHeightKind.Length"/>, else 0.</param>
internal readonly record struct LineHeightValue(LineHeightKind Kind, double Value);

/// <summary>The kind of a computed <c>width</c> or <c>height</c>.</summary>
internal enum CssSizeKind
{
    /// <summary><c>auto</c>.</summary>
    Auto = 0,

    /// <summary>A length, in points.</summary>
    Points = 1,

    /// <summary>A percentage of the containing block, kept as a ratio.</summary>
    Percentage = 2,
}

/// <summary>A computed <c>width</c> or <c>height</c>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Value">The length in points or the ratio (0.5 for <c>50%</c>), else 0.</param>
internal readonly record struct CssSize(CssSizeKind Kind, double Value);

/// <summary>The kind of a computed <c>vertical-align</c>.</summary>
internal enum VerticalAlignKind
{
    /// <summary><c>baseline</c>.</summary>
    Baseline = 0,

    /// <summary><c>sub</c>.</summary>
    Sub = 1,

    /// <summary><c>super</c>.</summary>
    Super = 2,

    /// <summary><c>top</c>.</summary>
    Top = 3,

    /// <summary><c>text-top</c>.</summary>
    TextTop = 4,

    /// <summary><c>middle</c>.</summary>
    Middle = 5,

    /// <summary><c>bottom</c>.</summary>
    Bottom = 6,

    /// <summary><c>text-bottom</c>.</summary>
    TextBottom = 7,

    /// <summary>A length, in points, raising (positive) or lowering the box.</summary>
    Length = 8,

    /// <summary>A percentage of the line height, kept as a ratio (SR-IMP-064 converts it to a percentage of the font size).</summary>
    Percentage = 9,
}

/// <summary>A computed <c>vertical-align</c>.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Value">The length in points or the ratio for <see cref="VerticalAlignKind.Length"/> and <see cref="VerticalAlignKind.Percentage"/>, else 0.</param>
internal readonly record struct VerticalAlignValue(VerticalAlignKind Kind, double Value);

/// <summary>A family of a computed <c>font-family</c>.</summary>
/// <param name="Name">The family name: a quoted string as it was, a run of identifiers joined by single spaces, or the lowercase generic keyword.</param>
/// <param name="IsGeneric">Whether <paramref name="Name"/> is an unquoted generic family keyword such as <c>serif</c>, <c>monospace</c> or <c>sans-serif</c>.</param>
internal readonly record struct FontFamilyName(string Name, bool IsGeneric);

/// <summary>One border of a computed style.</summary>
/// <param name="SpecifiedWidthPoints">The width of the border, in points, as if the style were not <c>none</c>.</param>
/// <param name="Style">The style.</param>
/// <param name="Color">The color, or <see langword="null"/> for <c>currentcolor</c>, which is the color of the element (<see cref="ComputedStyle.BorderColor"/> resolves it).</param>
internal readonly record struct BorderSide(double SpecifiedWidthPoints, BorderStyleKind Style, CssColor? Color)
{
    /// <summary>The width of <c>medium</c>, the initial border width: 3 px.</summary>
    public const double MediumWidthPoints = 2.25;

    /// <summary>Gets the initial border: <c>medium none currentcolor</c>.</summary>
    public static BorderSide Initial => new(MediumWidthPoints, BorderStyleKind.None, null);

    /// <summary>Gets the computed width, in points: 0 when the style is <c>none</c> or <c>hidden</c> (CSS Backgrounds and Borders Level 3, section 4.2).</summary>
    public double WidthPoints => Style is BorderStyleKind.None or BorderStyleKind.Hidden ? 0 : SpecifiedWidthPoints;
}

/// <summary>
/// The computed values of the properties that inherit (FR-IMP-354). A style is shared by every element that sets none of them, so an object is never changed
/// once the cascade has handed it out.
/// </summary>
internal sealed class InheritedStyle
{
    private ulong _origins;

    /// <summary>Gets the color of the text; <c>currentcolor</c> is already resolved.</summary>
    public CssColor Color { get; internal set; } = new(new PowerSharp.Primitives.Colors.Rgb24(0, 0, 0), 1.0, false);

    /// <summary>Gets the font families in order of preference; empty when none was set (the font of the target applies).</summary>
    public IReadOnlyList<FontFamilyName> FontFamily { get; internal set; } = [];

    /// <summary>Gets the font size in points.</summary>
    public double FontSizePoints { get; internal set; }

    /// <summary>Gets the font weight, 1 to 1000 (400 is <c>normal</c>, 700 <c>bold</c>).</summary>
    public int FontWeight { get; internal set; } = 400;

    /// <summary>Gets the font style.</summary>
    public FontStyleKind FontStyle { get; internal set; }

    /// <summary>Gets the capitals variant.</summary>
    public FontVariantCapsKind FontVariantCaps { get; internal set; }

    /// <summary>Gets the line height.</summary>
    public LineHeightValue LineHeight { get; internal set; }

    /// <summary>Gets the alignment of text.</summary>
    public TextAlignKind TextAlign { get; internal set; }

    /// <summary>Gets the indent of the first line, in points.</summary>
    public double TextIndentPoints { get; internal set; }

    /// <summary>Gets the spacing between characters, in points (<c>normal</c> is 0).</summary>
    public double LetterSpacingPoints { get; internal set; }

    /// <summary>Gets the white-space processing.</summary>
    public WhiteSpaceKind WhiteSpace { get; internal set; }

    /// <summary>Gets the direction of text.</summary>
    public TextDirection Direction { get; internal set; }

    /// <summary>Gets the case transformation.</summary>
    public TextTransformKind TextTransform { get; internal set; }

    /// <summary>Gets the list marker style as an identifier in lowercase (<c>disc</c>, <c>decimal</c>, <c>none</c>, ...).</summary>
    public string ListStyleType { get; internal set; } = "disc";

    /// <summary>Gets the visibility.</summary>
    public VisibilityKind Visibility { get; internal set; }

    /// <summary>Gets where the computed value of a property came from.</summary>
    /// <param name="property">An inherited property.</param>
    /// <returns>The origin.</returns>
    public StyleOrigin GetOrigin(CssProperty property)
    {
        return (StyleOrigin)((_origins >> (2 * (int)property)) & 3UL);
    }

    internal void SetOrigin(CssProperty property, StyleOrigin origin)
    {
        int shift = 2 * (int)property;
        _origins = (_origins & ~(3UL << shift)) | ((ulong)origin << shift);
    }

    internal InheritedStyle Clone()
    {
        return (InheritedStyle)MemberwiseClone();
    }
}

/// <summary>
/// The computed values of the properties that do not inherit, and the text decoration that propagates to descendants. Like <see cref="InheritedStyle"/> it is
/// shared and never changed after it was handed out.
/// </summary>
internal sealed class BoxStyle
{
    private ulong _origins;
    private BoxStyle? _childBox;
    private bool _isPlain;

    private BoxStyle()
    {
    }

    /// <summary>Gets the style with every non-inherited property at its initial value and nothing propagated.</summary>
    public static BoxStyle Initial { get; } = new();

    /// <summary>Gets the display type.</summary>
    public DisplayKind Display { get; internal set; }

    /// <summary>Gets the background color; <c>currentcolor</c> is already resolved. Transparent when unset.</summary>
    public CssColor BackgroundColor { get; internal set; } = CssColor.Transparent;

    /// <summary>Gets the top margin, in points (<c>auto</c> is 0).</summary>
    public double MarginTopPoints { get; internal set; }

    /// <summary>Gets the right margin, in points (<c>auto</c> is 0).</summary>
    public double MarginRightPoints { get; internal set; }

    /// <summary>Gets the bottom margin, in points (<c>auto</c> is 0).</summary>
    public double MarginBottomPoints { get; internal set; }

    /// <summary>Gets the left margin, in points (<c>auto</c> is 0).</summary>
    public double MarginLeftPoints { get; internal set; }

    /// <summary>Gets the top padding, in points.</summary>
    public double PaddingTopPoints { get; internal set; }

    /// <summary>Gets the right padding, in points.</summary>
    public double PaddingRightPoints { get; internal set; }

    /// <summary>Gets the bottom padding, in points.</summary>
    public double PaddingBottomPoints { get; internal set; }

    /// <summary>Gets the left padding, in points.</summary>
    public double PaddingLeftPoints { get; internal set; }

    /// <summary>Gets the top border.</summary>
    public BorderSide BorderTop { get; internal set; } = BorderSide.Initial;

    /// <summary>Gets the right border.</summary>
    public BorderSide BorderRight { get; internal set; } = BorderSide.Initial;

    /// <summary>Gets the bottom border.</summary>
    public BorderSide BorderBottom { get; internal set; } = BorderSide.Initial;

    /// <summary>Gets the left border.</summary>
    public BorderSide BorderLeft { get; internal set; } = BorderSide.Initial;

    /// <summary>Gets the vertical alignment.</summary>
    public VerticalAlignValue VerticalAlign { get; internal set; }

    /// <summary>Gets the lines that the element itself declares (<c>text-decoration-line</c>).</summary>
    public TextDecorationLines TextDecorationLine { get; internal set; }

    /// <summary>Gets the style of the lines.</summary>
    public TextDecorationStyleKind TextDecorationStyle { get; internal set; }

    /// <summary>Gets the thickness of the lines in points, or <see langword="null"/> for <c>auto</c> and <c>from-font</c>.</summary>
    public double? TextDecorationThicknessPoints { get; internal set; }

    /// <summary>Gets the width.</summary>
    public CssSize Width { get; internal set; }

    /// <summary>Gets the height.</summary>
    public CssSize Height { get; internal set; }

    /// <summary>
    /// Gets the lines that apply to the text of the element: its own and those of its ancestors, because a text decoration is propagated to the inline content
    /// of the box that declares it and a descendant cannot remove it (CSS Text Decoration Level 3, section 2).
    /// </summary>
    public TextDecorationLines PropagatedTextDecoration { get; internal set; }

    /// <summary>Gets where the computed value of a property came from.</summary>
    /// <param name="property">A property that does not inherit.</param>
    /// <returns>The origin.</returns>
    public StyleOrigin GetOrigin(CssProperty property)
    {
        return (StyleOrigin)((_origins >> (2 * ((int)property - CssProperties.InheritedCount))) & 3UL);
    }

    /// <summary>Gets a margin.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The margin in points.</returns>
    public double GetMargin(BoxSide side)
    {
        return side switch
        {
            BoxSide.Top => MarginTopPoints,
            BoxSide.Right => MarginRightPoints,
            BoxSide.Bottom => MarginBottomPoints,
            _ => MarginLeftPoints,
        };
    }

    /// <summary>Gets a padding.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The padding in points.</returns>
    public double GetPadding(BoxSide side)
    {
        return side switch
        {
            BoxSide.Top => PaddingTopPoints,
            BoxSide.Right => PaddingRightPoints,
            BoxSide.Bottom => PaddingBottomPoints,
            _ => PaddingLeftPoints,
        };
    }

    /// <summary>Gets a border.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The border.</returns>
    public BorderSide GetBorder(BoxSide side)
    {
        return side switch
        {
            BoxSide.Top => BorderTop,
            BoxSide.Right => BorderRight,
            BoxSide.Bottom => BorderBottom,
            _ => BorderLeft,
        };
    }

    internal void SetMargin(BoxSide side, double points)
    {
        switch (side)
        {
            case BoxSide.Top:
                MarginTopPoints = points;
                break;
            case BoxSide.Right:
                MarginRightPoints = points;
                break;
            case BoxSide.Bottom:
                MarginBottomPoints = points;
                break;
            default:
                MarginLeftPoints = points;
                break;
        }
    }

    internal void SetPadding(BoxSide side, double points)
    {
        switch (side)
        {
            case BoxSide.Top:
                PaddingTopPoints = points;
                break;
            case BoxSide.Right:
                PaddingRightPoints = points;
                break;
            case BoxSide.Bottom:
                PaddingBottomPoints = points;
                break;
            default:
                PaddingLeftPoints = points;
                break;
        }
    }

    internal void SetBorder(BoxSide side, BorderSide border)
    {
        switch (side)
        {
            case BoxSide.Top:
                BorderTop = border;
                break;
            case BoxSide.Right:
                BorderRight = border;
                break;
            case BoxSide.Bottom:
                BorderBottom = border;
                break;
            default:
                BorderLeft = border;
                break;
        }
    }

    internal void SetOrigin(CssProperty property, StyleOrigin origin)
    {
        int shift = 2 * ((int)property - CssProperties.InheritedCount);
        _origins = (_origins & ~(3UL << shift)) | ((ulong)origin << shift);
    }

    internal BoxStyle Clone()
    {
        var copy = (BoxStyle)MemberwiseClone();
        copy._childBox = null;
        copy._isPlain = false;
        return copy;
    }

    // The box of an element that sets no property that does not inherit, below an element with this box: initial values, but the decoration of the ancestors.
    internal BoxStyle ForChild()
    {
        if (_isPlain)
        {
            return this;
        }

        if (PropagatedTextDecoration == TextDecorationLines.None)
        {
            return Initial;
        }

        if (_childBox is null)
        {
            var box = new BoxStyle { PropagatedTextDecoration = PropagatedTextDecoration, _isPlain = true };
            _childBox = box;
        }

        return _childBox;
    }
}

/// <summary>
/// The computed style of an element (FR-IMP-354, FR-IMP-358): the values of the supported properties after the UA style sheet, the <c>&lt;style&gt;</c> rules and the
/// <c>style</c> attribute were cascaded, <c>inherit</c>, <c>initial</c> and <c>unset</c> resolved, inherited values passed down and relative lengths turned into points.
/// A text node uses the style of its parent.
/// </summary>
/// <remarks>
/// A style is immutable and is shared between elements that have the same values, so it must not be used as a key for per-element data. For each property,
/// <see cref="OriginOf"/> says whether the value was set by author CSS or a semantic UA rule (<see cref="IsDeclared"/>): with <c>InheritTargetFormatting</c> the
/// converter writes only those properties (FR-IMP-369). The margins and padding that the converter sums for the indentation of paragraphs (SR-IMP-074) have
/// to be limited to declared ones for the same reason.
/// </remarks>
internal sealed class ComputedStyle
{
    private ComputedStyle? _defaultChild;

    internal ComputedStyle(InheritedStyle inherited, BoxStyle box)
    {
        Inherited = inherited;
        Box = box;
    }

    /// <summary>Gets the properties that inherit.</summary>
    public InheritedStyle Inherited { get; }

    /// <summary>Gets the properties that do not inherit.</summary>
    public BoxStyle Box { get; }

    /// <summary>Gets the color of the text.</summary>
    public CssColor Color => Inherited.Color;

    /// <summary>Gets the font families.</summary>
    public IReadOnlyList<FontFamilyName> FontFamily => Inherited.FontFamily;

    /// <summary>Gets the font size in points.</summary>
    public double FontSizePoints => Inherited.FontSizePoints;

    /// <summary>Gets the font weight.</summary>
    public int FontWeight => Inherited.FontWeight;

    /// <summary>Gets the font style.</summary>
    public FontStyleKind FontStyle => Inherited.FontStyle;

    /// <summary>Gets the capitals variant.</summary>
    public FontVariantCapsKind FontVariantCaps => Inherited.FontVariantCaps;

    /// <summary>Gets the line height.</summary>
    public LineHeightValue LineHeight => Inherited.LineHeight;

    /// <summary>Gets the text alignment.</summary>
    public TextAlignKind TextAlign => Inherited.TextAlign;

    /// <summary>Gets the indent of the first line in points.</summary>
    public double TextIndentPoints => Inherited.TextIndentPoints;

    /// <summary>Gets the letter spacing in points.</summary>
    public double LetterSpacingPoints => Inherited.LetterSpacingPoints;

    /// <summary>Gets the white-space processing.</summary>
    public WhiteSpaceKind WhiteSpace => Inherited.WhiteSpace;

    /// <summary>Gets the direction.</summary>
    public TextDirection Direction => Inherited.Direction;

    /// <summary>Gets the case transformation.</summary>
    public TextTransformKind TextTransform => Inherited.TextTransform;

    /// <summary>Gets the list marker style.</summary>
    public string ListStyleType => Inherited.ListStyleType;

    /// <summary>Gets the visibility.</summary>
    public VisibilityKind Visibility => Inherited.Visibility;

    /// <summary>Gets the display type.</summary>
    public DisplayKind Display => Box.Display;

    /// <summary>Gets the background color.</summary>
    public CssColor BackgroundColor => Box.BackgroundColor;

    /// <summary>Gets the vertical alignment.</summary>
    public VerticalAlignValue VerticalAlign => Box.VerticalAlign;

    /// <summary>Gets the lines that this element declares.</summary>
    public TextDecorationLines TextDecorationLine => Box.TextDecorationLine;

    /// <summary>Gets the lines that apply to the text of this element, those of its ancestors included.</summary>
    public TextDecorationLines EffectiveTextDecoration => Box.PropagatedTextDecoration;

    /// <summary>Gets the style of the decoration lines.</summary>
    public TextDecorationStyleKind TextDecorationStyle => Box.TextDecorationStyle;

    /// <summary>Gets the thickness of the decoration lines in points, or <see langword="null"/> for <c>auto</c>.</summary>
    public double? TextDecorationThicknessPoints => Box.TextDecorationThicknessPoints;

    /// <summary>Gets the width.</summary>
    public CssSize Width => Box.Width;

    /// <summary>Gets the height.</summary>
    public CssSize Height => Box.Height;

    /// <summary>Gets a margin in points.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The margin.</returns>
    public double MarginPoints(BoxSide side)
    {
        return Box.GetMargin(side);
    }

    /// <summary>Gets a padding in points.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The padding.</returns>
    public double PaddingPoints(BoxSide side)
    {
        return Box.GetPadding(side);
    }

    /// <summary>Gets a border.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The border; its <see cref="BorderSide.WidthPoints"/> is the computed width.</returns>
    public BorderSide Border(BoxSide side)
    {
        return Box.GetBorder(side);
    }

    /// <summary>Gets the color of a border, with <c>currentcolor</c> (the initial value) resolved to the color of the element.</summary>
    /// <param name="side">The side.</param>
    /// <returns>The color.</returns>
    public CssColor BorderColor(BoxSide side)
    {
        return Box.GetBorder(side).Color ?? Inherited.Color;
    }

    /// <summary>Gets where the computed value of a property came from.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The origin.</returns>
    public StyleOrigin OriginOf(CssProperty property)
    {
        return CssProperties.IsInherited(property) ? Inherited.GetOrigin(property) : Box.GetOrigin(property);
    }

    /// <summary>Tells whether the property was set by author CSS or a semantic UA rule, so that the converter writes it (FR-IMP-369).</summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> when <see cref="OriginOf"/> is <see cref="StyleOrigin.UserAgentSemantic"/> or <see cref="StyleOrigin.Author"/>.</returns>
    public bool IsDeclared(CssProperty property)
    {
        return OriginOf(property) >= StyleOrigin.UserAgentSemantic;
    }

    // The style of a child that matches no rule and has no presentational attribute: the inherited values of this element and the decoration it propagates.
    internal ComputedStyle DefaultChild()
    {
        if (_defaultChild is null)
        {
            BoxStyle box = Box.ForChild();
            _defaultChild = ReferenceEquals(box, Box) ? this : new ComputedStyle(Inherited, box);
        }

        return _defaultChild;
    }
}
