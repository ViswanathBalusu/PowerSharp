// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>The CSS-wide keywords that the cascade honours (FR-IMP-354).</summary>
internal enum CssWideKeyword : byte
{
    /// <summary>No keyword: the declaration has a value.</summary>
    None = 0,

    /// <summary><c>inherit</c>: the value of the parent.</summary>
    Inherit = 1,

    /// <summary><c>initial</c>: the initial value of the property.</summary>
    Initial = 2,

    /// <summary><c>unset</c>: <c>inherit</c> for a property that inherits, else <c>initial</c>.</summary>
    Unset = 3,
}

/// <summary>One longhand assignment of a declaration, after shorthands were expanded and the value was checked.</summary>
internal sealed class StyleDeclaration
{
    internal StyleDeclaration(CssProperty property, CssWideKeyword keyword, IReadOnlyList<CssToken> value, bool isImportant)
    {
        Property = property;
        Keyword = keyword;
        Value = value;
        IsImportant = isImportant;
    }

    /// <summary>Gets the property.</summary>
    public CssProperty Property { get; }

    /// <summary>Gets the CSS-wide keyword, or <see cref="CssWideKeyword.None"/> when <see cref="Value"/> holds the value.</summary>
    public CssWideKeyword Keyword { get; }

    /// <summary>Gets the tokens of the value of the longhand; empty for a keyword.</summary>
    public IReadOnlyList<CssToken> Value { get; }

    /// <summary>Gets a value indicating whether the declaration was <c>!important</c>.</summary>
    public bool IsImportant { get; }
}

/// <summary>What relative lengths and keywords of one element refer to.</summary>
internal readonly struct StyleValueContext
{
    /// <summary>Initializes a context.</summary>
    /// <param name="parentFontSizePoints">The computed font size of the parent, in points (what <c>em</c> and <c>%</c> of <c>font-size</c>, <c>larger</c> and <c>smaller</c> refer to).</param>
    /// <param name="parentFontWeight">The computed font weight of the parent (<c>bolder</c> and <c>lighter</c> refer to it).</param>
    /// <param name="fontSizePoints">The computed font size of the element (what <c>em</c> of the other properties refers to).</param>
    /// <param name="baseFontSizePoints">The base font size, <c>medium</c> and <c>1rem</c>, in points.</param>
    /// <param name="viewportWidthPoints">The width of the target text body, or <see langword="null"/> when it is not known.</param>
    /// <param name="viewportHeightPoints">The height of the target text body, or <see langword="null"/> when it is not known.</param>
    public StyleValueContext(double parentFontSizePoints, int parentFontWeight, double fontSizePoints, double baseFontSizePoints, double? viewportWidthPoints, double? viewportHeightPoints)
    {
        ParentFontSizePoints = parentFontSizePoints;
        ParentFontWeight = parentFontWeight;
        FontSizePoints = fontSizePoints;
        BaseFontSizePoints = baseFontSizePoints;
        ViewportWidthPoints = viewportWidthPoints;
        ViewportHeightPoints = viewportHeightPoints;
    }

    /// <summary>Gets the computed font size of the parent, in points.</summary>
    public double ParentFontSizePoints { get; }

    /// <summary>Gets the computed font weight of the parent.</summary>
    public int ParentFontWeight { get; }

    /// <summary>Gets the computed font size of the element, in points.</summary>
    public double FontSizePoints { get; }

    /// <summary>Gets the base font size, in points.</summary>
    public double BaseFontSizePoints { get; }

    /// <summary>Gets the width of the target text body, or <see langword="null"/>.</summary>
    public double? ViewportWidthPoints { get; }

    /// <summary>Gets the height of the target text body, or <see langword="null"/>.</summary>
    public double? ViewportHeightPoints { get; }

    /// <summary>Gets the same context with another font size of the element.</summary>
    /// <param name="fontSizePoints">The font size.</param>
    /// <returns>The context.</returns>
    public StyleValueContext WithFontSize(double fontSizePoints)
    {
        return new StyleValueContext(ParentFontSizePoints, ParentFontWeight, fontSizePoints, BaseFontSizePoints, ViewportWidthPoints, ViewportHeightPoints);
    }

    internal CssLengthContext ForFontSize()
    {
        return CssLengthContext.ForFontSize(ParentFontSizePoints, BaseFontSizePoints, ViewportWidthPoints, ViewportHeightPoints);
    }

    internal CssLengthContext ForElement()
    {
        return CssLengthContext.ForElement(FontSizePoints, BaseFontSizePoints, null, ViewportWidthPoints, ViewportHeightPoints);
    }
}

/// <summary>
/// Reads the value of one longhand property into a computed style: the keyword and length forms of the properties of FR-IMP-354 and of the box properties that
/// the converter uses, with the value parsers of T31.24.06 (<see cref="CssLengths"/>, <see cref="CssColors"/>, <see cref="FontSizes"/>).
/// </summary>
/// <remarks>
/// A value that is valid but means nothing here is <see cref="CssValueStatus.Unsupported"/>: <c>calc()</c> and other functions, percentages of a length that has no basis
/// (margins, padding, <c>text-indent</c>), <c>display</c> values with two keywords, <c>text-transform: full-width</c>, <c>match-parent</c> and <c>justify-all</c>
/// alignments. <c>auto</c> margins compute to 0, a percentage <c>line-height</c> stays a multiple of the font size and <c>flex</c>/<c>grid</c> displays are blocks.
/// </remarks>
internal static class StyleValues
{
    private static readonly FrozenDictionary<string, DisplayKind> s_display = Map(
        ("none", DisplayKind.None),
        ("block", DisplayKind.Block),
        ("inline", DisplayKind.Inline),
        ("inline-block", DisplayKind.InlineBlock),
        ("list-item", DisplayKind.ListItem),
        ("table", DisplayKind.Table),
        ("inline-table", DisplayKind.InlineTable),
        ("table-row", DisplayKind.TableRow),
        ("table-cell", DisplayKind.TableCell),
        ("table-row-group", DisplayKind.TableRowGroup),
        ("table-header-group", DisplayKind.TableHeaderGroup),
        ("table-footer-group", DisplayKind.TableFooterGroup),
        ("table-column", DisplayKind.TableColumn),
        ("table-column-group", DisplayKind.TableColumnGroup),
        ("table-caption", DisplayKind.TableCaption),
        ("contents", DisplayKind.Contents),
        ("flex", DisplayKind.Block),
        ("grid", DisplayKind.Block),
        ("flow-root", DisplayKind.Block),
        ("-webkit-box", DisplayKind.Block),
        ("inline-flex", DisplayKind.InlineBlock),
        ("inline-grid", DisplayKind.InlineBlock));

    private static readonly FrozenDictionary<string, TextAlignKind> s_textAlign = Map(
        ("start", TextAlignKind.Start),
        ("end", TextAlignKind.End),
        ("left", TextAlignKind.Left),
        ("right", TextAlignKind.Right),
        ("center", TextAlignKind.Center),
        ("justify", TextAlignKind.Justify),
        ("-webkit-left", TextAlignKind.Left),
        ("-webkit-right", TextAlignKind.Right),
        ("-webkit-center", TextAlignKind.Center),
        ("-moz-left", TextAlignKind.Left),
        ("-moz-right", TextAlignKind.Right),
        ("-moz-center", TextAlignKind.Center));

    private static readonly FrozenDictionary<string, WhiteSpaceKind> s_whiteSpace = Map(
        ("normal", WhiteSpaceKind.Normal),
        ("nowrap", WhiteSpaceKind.Nowrap),
        ("pre", WhiteSpaceKind.Pre),
        ("pre-wrap", WhiteSpaceKind.PreWrap),
        ("pre-line", WhiteSpaceKind.PreLine),
        ("break-spaces", WhiteSpaceKind.BreakSpaces));

    private static readonly FrozenDictionary<string, TextDirection> s_direction = Map(("ltr", TextDirection.Ltr), ("rtl", TextDirection.Rtl));

    private static readonly FrozenDictionary<string, TextTransformKind> s_textTransform = Map(
        ("none", TextTransformKind.None),
        ("capitalize", TextTransformKind.Capitalize),
        ("uppercase", TextTransformKind.Uppercase),
        ("lowercase", TextTransformKind.Lowercase));

    private static readonly FrozenDictionary<string, VisibilityKind> s_visibility = Map(
        ("visible", VisibilityKind.Visible),
        ("hidden", VisibilityKind.Hidden),
        ("collapse", VisibilityKind.Collapse));

    private static readonly FrozenDictionary<string, FontVariantCapsKind> s_caps = Map(
        ("normal", FontVariantCapsKind.Normal),
        ("small-caps", FontVariantCapsKind.SmallCaps),
        ("all-small-caps", FontVariantCapsKind.AllSmallCaps),
        ("petite-caps", FontVariantCapsKind.PetiteCaps),
        ("all-petite-caps", FontVariantCapsKind.AllPetiteCaps),
        ("unicase", FontVariantCapsKind.Unicase),
        ("titling-caps", FontVariantCapsKind.TitlingCaps));

    private static readonly FrozenDictionary<string, BorderStyleKind> s_borderStyle = Map(
        ("none", BorderStyleKind.None),
        ("hidden", BorderStyleKind.Hidden),
        ("dotted", BorderStyleKind.Dotted),
        ("dashed", BorderStyleKind.Dashed),
        ("solid", BorderStyleKind.Solid),
        ("double", BorderStyleKind.Double),
        ("groove", BorderStyleKind.Groove),
        ("ridge", BorderStyleKind.Ridge),
        ("inset", BorderStyleKind.Inset),
        ("outset", BorderStyleKind.Outset));

    private static readonly FrozenDictionary<string, double> s_borderWidth = Map(("thin", 0.75), ("medium", 2.25), ("thick", 3.75));

    private static readonly FrozenDictionary<string, VerticalAlignKind> s_verticalAlign = Map(
        ("baseline", VerticalAlignKind.Baseline),
        ("sub", VerticalAlignKind.Sub),
        ("super", VerticalAlignKind.Super),
        ("top", VerticalAlignKind.Top),
        ("text-top", VerticalAlignKind.TextTop),
        ("middle", VerticalAlignKind.Middle),
        ("bottom", VerticalAlignKind.Bottom),
        ("text-bottom", VerticalAlignKind.TextBottom));

    private static readonly FrozenDictionary<string, TextDecorationLines> s_decorationLines = Map(
        ("underline", TextDecorationLines.Underline),
        ("overline", TextDecorationLines.Overline),
        ("line-through", TextDecorationLines.LineThrough),
        ("blink", TextDecorationLines.Blink));

    private static readonly FrozenDictionary<string, TextDecorationStyleKind> s_decorationStyle = Map(
        ("solid", TextDecorationStyleKind.Solid),
        ("double", TextDecorationStyleKind.Double),
        ("dotted", TextDecorationStyleKind.Dotted),
        ("dashed", TextDecorationStyleKind.Dashed),
        ("wavy", TextDecorationStyleKind.Wavy));

    private static readonly FrozenSet<string> s_genericFamilies = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "serif",
        "sans-serif",
        "monospace",
        "cursive",
        "fantasy",
        "system-ui",
        "ui-serif",
        "ui-sans-serif",
        "ui-monospace",
        "ui-rounded",
        "math",
        "emoji",
        "fangsong");

    /// <summary>Gets the value of the generic family keywords that <see cref="FontFamilyName.IsGeneric"/> recognizes, lowercase.</summary>
    /// <param name="name">A family name as written.</param>
    /// <returns><see langword="true"/> when the name is a generic family keyword.</returns>
    public static bool IsGenericFamily(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_genericFamilies.Contains(name);
    }

    /// <summary>Tells whether a word is a value of <c>font-variant-caps</c>.</summary>
    /// <param name="name">The word, in any case.</param>
    /// <returns><see langword="true"/> for <c>normal</c>, <c>small-caps</c>, <c>all-small-caps</c>, <c>petite-caps</c>, <c>all-petite-caps</c>, <c>unicase</c> and <c>titling-caps</c>.</returns>
    public static bool IsCapsKeyword(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_caps.ContainsKey(name);
    }

    /// <summary>Gets the weight that <c>bolder</c> computes to (CSS Fonts Level 4, section 2.2.1).</summary>
    /// <param name="inherited">The weight of the parent.</param>
    /// <returns>400 below 350, 700 below 550, else 900.</returns>
    public static int Bolder(int inherited)
    {
        return inherited < 350 ? 400 : inherited < 550 ? 700 : 900;
    }

    /// <summary>Gets the weight that <c>lighter</c> computes to (CSS Fonts Level 4, section 2.2.1).</summary>
    /// <param name="inherited">The weight of the parent.</param>
    /// <returns>The weight itself below 100, 100 below 550, 400 below 750, else 700.</returns>
    public static int Lighter(int inherited)
    {
        return inherited < 100 ? inherited : inherited < 550 ? 100 : inherited < 750 ? 400 : 700;
    }

    /// <summary>Reads the value of a longhand property into a style.</summary>
    /// <param name="property">The property.</param>
    /// <param name="value">The tokens of the value, which are never CSS-wide keywords here.</param>
    /// <param name="context">What relative values refer to.</param>
    /// <param name="inherited">The style that receives a property that inherits; it is changed only when the result is <see cref="CssValueStatus.Valid"/>.</param>
    /// <param name="box">The style that receives a property that does not inherit; it is changed only when the result is <see cref="CssValueStatus.Valid"/>.</param>
    /// <returns>The status of the value.</returns>
    public static CssValueStatus Set(CssProperty property, IReadOnlyList<CssToken> value, in StyleValueContext context, InheritedStyle inherited, BoxStyle box)
    {
        switch (property)
        {
            case CssProperty.Color:
                {
                    CssValueStatus status = CssColors.TryParse(value, out CssColor color);
                    if (status == CssValueStatus.Valid && !color.IsCurrentColor)
                    {
                        inherited.Color = color;
                    }

                    return status;
                }

            case CssProperty.FontFamily:
                return SetFontFamily(value, inherited);
            case CssProperty.FontSize:
                {
                    CssValueStatus status = FontSizes.TryParse(value, context.ForFontSize(), out double points);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.FontSizePoints = points;
                    }

                    return status;
                }

            case CssProperty.FontWeight:
                return SetFontWeight(value, context, inherited);
            case CssProperty.FontStyle:
                return SetFontStyle(value, inherited);
            case CssProperty.FontVariantCaps:
                {
                    CssValueStatus status = ParseKeyword(value, s_caps, out FontVariantCapsKind caps);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.FontVariantCaps = caps;
                    }

                    return status;
                }

            case CssProperty.LineHeight:
                return SetLineHeight(value, context, inherited);
            case CssProperty.TextAlign:
                {
                    CssValueStatus status = ParseKeyword(value, s_textAlign, out TextAlignKind align);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.TextAlign = align;
                    }
                    else if (status == CssValueStatus.Invalid && IsAnyKeyword(value, "match-parent", "justify-all"))
                    {
                        return CssValueStatus.Unsupported;
                    }

                    return status;
                }

            case CssProperty.TextIndent:
                {
                    if (!TrySingle(value, out CssToken token))
                    {
                        return Fallback(value);
                    }

                    CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: true, out double points);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.TextIndentPoints = points;
                    }

                    return status;
                }

            case CssProperty.LetterSpacing:
                {
                    if (!TrySingle(value, out CssToken token))
                    {
                        return Fallback(value);
                    }

                    if (IsKeyword(token, "normal"))
                    {
                        inherited.LetterSpacingPoints = 0;
                        return CssValueStatus.Valid;
                    }

                    CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: true, out double points);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.LetterSpacingPoints = points;
                    }

                    return status;
                }

            case CssProperty.WhiteSpace:
                {
                    CssValueStatus status = ParseKeyword(value, s_whiteSpace, out WhiteSpaceKind space);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.WhiteSpace = space;
                    }

                    return status;
                }

            case CssProperty.Direction:
                {
                    CssValueStatus status = ParseKeyword(value, s_direction, out TextDirection direction);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.Direction = direction;
                    }

                    return status;
                }

            case CssProperty.TextTransform:
                {
                    CssValueStatus status = ParseKeyword(value, s_textTransform, out TextTransformKind transform);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.TextTransform = transform;
                    }
                    else if (status == CssValueStatus.Invalid && IsAnyKeyword(value, "full-width", "full-size-kana"))
                    {
                        return CssValueStatus.Unsupported;
                    }

                    return status;
                }

            case CssProperty.ListStyleType:
                {
                    if (!TrySingle(value, out CssToken token))
                    {
                        return Fallback(value);
                    }

                    if (token.Kind == CssTokenKind.String)
                    {
                        return CssValueStatus.Unsupported;
                    }

                    if (token.Kind != CssTokenKind.Ident)
                    {
                        return CssValueStatus.Invalid;
                    }

                    inherited.ListStyleType = ToLowerAscii(token.Value);
                    return CssValueStatus.Valid;
                }

            case CssProperty.Visibility:
                {
                    CssValueStatus status = ParseKeyword(value, s_visibility, out VisibilityKind visibility);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.Visibility = visibility;
                    }

                    return status;
                }

            case CssProperty.Display:
                {
                    CssValueStatus status = ParseKeyword(value, s_display, out DisplayKind display);
                    if (status == CssValueStatus.Valid)
                    {
                        box.Display = display;
                    }
                    else if (status == CssValueStatus.Invalid && CountNonWhitespace(value) > 1 && AllIdents(value))
                    {
                        return CssValueStatus.Unsupported;
                    }

                    return status;
                }

            case CssProperty.BackgroundColor:
                {
                    CssValueStatus status = CssColors.TryParse(value, out CssColor color);
                    if (status == CssValueStatus.Valid)
                    {
                        box.BackgroundColor = color.IsCurrentColor ? inherited.Color : color;
                    }

                    return status;
                }

            case >= CssProperty.MarginTop and <= CssProperty.MarginLeft:
                return SetMargin(property, value, context, box);
            case >= CssProperty.PaddingTop and <= CssProperty.PaddingLeft:
                {
                    if (!TrySingle(value, out CssToken token))
                    {
                        return Fallback(value);
                    }

                    CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: false, out double points);
                    if (status == CssValueStatus.Valid)
                    {
                        box.SetPadding((BoxSide)(property - CssProperty.PaddingTop), points);
                    }

                    return status;
                }

            case >= CssProperty.BorderTopWidth and <= CssProperty.BorderLeftWidth:
                return SetBorderWidth(property, value, context, box);
            case >= CssProperty.BorderTopStyle and <= CssProperty.BorderLeftStyle:
                {
                    CssValueStatus status = ParseKeyword(value, s_borderStyle, out BorderStyleKind style);
                    if (status == CssValueStatus.Valid)
                    {
                        var side = (BoxSide)(property - CssProperty.BorderTopStyle);
                        BorderSide current = box.GetBorder(side);
                        box.SetBorder(side, current with { Style = style });
                    }

                    return status;
                }

            case >= CssProperty.BorderTopColor and <= CssProperty.BorderLeftColor:
                {
                    CssValueStatus status = CssColors.TryParse(value, out CssColor color);
                    if (status == CssValueStatus.Valid)
                    {
                        var side = (BoxSide)(property - CssProperty.BorderTopColor);
                        BorderSide current = box.GetBorder(side);
                        box.SetBorder(side, current with { Color = color.IsCurrentColor ? null : color });
                    }

                    return status;
                }

            case CssProperty.VerticalAlign:
                return SetVerticalAlign(value, context, box);
            case CssProperty.TextDecorationLine:
                return SetDecorationLine(value, box);
            case CssProperty.TextDecorationStyle:
                {
                    CssValueStatus status = ParseKeyword(value, s_decorationStyle, out TextDecorationStyleKind style);
                    if (status == CssValueStatus.Valid)
                    {
                        box.TextDecorationStyle = style;
                    }

                    return status;
                }

            case CssProperty.TextDecorationThickness:
                return SetDecorationThickness(value, context, box);
            case CssProperty.Width or CssProperty.Height:
                {
                    CssValueStatus status = ParseSize(value, context, out CssSize size);
                    if (status == CssValueStatus.Valid)
                    {
                        if (property == CssProperty.Width)
                        {
                            box.Width = size;
                        }
                        else
                        {
                            box.Height = size;
                        }
                    }

                    return status;
                }

            default:
                return CssValueStatus.Unsupported;
        }
    }

    /// <summary>Copies the value of a property that inherits from one style to another.</summary>
    /// <param name="property">An inherited property.</param>
    /// <param name="from">The style to read.</param>
    /// <param name="to">The style to write.</param>
    public static void CopyInherited(CssProperty property, InheritedStyle from, InheritedStyle to)
    {
        switch (property)
        {
            case CssProperty.Color:
                to.Color = from.Color;
                break;
            case CssProperty.FontFamily:
                to.FontFamily = from.FontFamily;
                break;
            case CssProperty.FontSize:
                to.FontSizePoints = from.FontSizePoints;
                break;
            case CssProperty.FontWeight:
                to.FontWeight = from.FontWeight;
                break;
            case CssProperty.FontStyle:
                to.FontStyle = from.FontStyle;
                break;
            case CssProperty.FontVariantCaps:
                to.FontVariantCaps = from.FontVariantCaps;
                break;
            case CssProperty.LineHeight:
                to.LineHeight = from.LineHeight;
                break;
            case CssProperty.TextAlign:
                to.TextAlign = from.TextAlign;
                break;
            case CssProperty.TextIndent:
                to.TextIndentPoints = from.TextIndentPoints;
                break;
            case CssProperty.LetterSpacing:
                to.LetterSpacingPoints = from.LetterSpacingPoints;
                break;
            case CssProperty.WhiteSpace:
                to.WhiteSpace = from.WhiteSpace;
                break;
            case CssProperty.Direction:
                to.Direction = from.Direction;
                break;
            case CssProperty.TextTransform:
                to.TextTransform = from.TextTransform;
                break;
            case CssProperty.ListStyleType:
                to.ListStyleType = from.ListStyleType;
                break;
            case CssProperty.Visibility:
                to.Visibility = from.Visibility;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(property), property, "The property does not inherit.");
        }
    }

    /// <summary>Copies the value of a property that does not inherit from one style to another.</summary>
    /// <param name="property">A property that does not inherit.</param>
    /// <param name="from">The style to read.</param>
    /// <param name="to">The style to write.</param>
    public static void CopyBox(CssProperty property, BoxStyle from, BoxStyle to)
    {
        switch (property)
        {
            case CssProperty.Display:
                to.Display = from.Display;
                break;
            case CssProperty.BackgroundColor:
                to.BackgroundColor = from.BackgroundColor;
                break;
            case >= CssProperty.MarginTop and <= CssProperty.MarginLeft:
                {
                    var side = (BoxSide)(property - CssProperty.MarginTop);
                    to.SetMargin(side, from.GetMargin(side));
                    break;
                }

            case >= CssProperty.PaddingTop and <= CssProperty.PaddingLeft:
                {
                    var side = (BoxSide)(property - CssProperty.PaddingTop);
                    to.SetPadding(side, from.GetPadding(side));
                    break;
                }

            case >= CssProperty.BorderTopWidth and <= CssProperty.BorderLeftWidth:
                {
                    var side = (BoxSide)(property - CssProperty.BorderTopWidth);
                    to.SetBorder(side, to.GetBorder(side) with { SpecifiedWidthPoints = from.GetBorder(side).SpecifiedWidthPoints });
                    break;
                }

            case >= CssProperty.BorderTopStyle and <= CssProperty.BorderLeftStyle:
                {
                    var side = (BoxSide)(property - CssProperty.BorderTopStyle);
                    to.SetBorder(side, to.GetBorder(side) with { Style = from.GetBorder(side).Style });
                    break;
                }

            case >= CssProperty.BorderTopColor and <= CssProperty.BorderLeftColor:
                {
                    var side = (BoxSide)(property - CssProperty.BorderTopColor);
                    to.SetBorder(side, to.GetBorder(side) with { Color = from.GetBorder(side).Color });
                    break;
                }

            case CssProperty.VerticalAlign:
                to.VerticalAlign = from.VerticalAlign;
                break;
            case CssProperty.TextDecorationLine:
                to.TextDecorationLine = from.TextDecorationLine;
                break;
            case CssProperty.TextDecorationStyle:
                to.TextDecorationStyle = from.TextDecorationStyle;
                break;
            case CssProperty.TextDecorationThickness:
                to.TextDecorationThicknessPoints = from.TextDecorationThicknessPoints;
                break;
            case CssProperty.Width:
                to.Width = from.Width;
                break;
            case CssProperty.Height:
                to.Height = from.Height;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(property), property, "The property inherits.");
        }
    }

    private static FrozenDictionary<string, T> Map<T>(params (string Key, T Value)[] entries)
    {
        var map = new Dictionary<string, T>(entries.Length, StringComparer.OrdinalIgnoreCase);
        foreach ((string key, T value) in entries)
        {
            map.Add(key, value);
        }

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static string ToLowerAscii(string value)
    {
        return string.Create(value.Length, value, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c;
            }
        });
    }

    // The one token of a value without the white space at its ends.
    internal static bool TrySingle(IReadOnlyList<CssToken> value, out CssToken token)
    {
        int first = 0;
        int last = value.Count - 1;
        while (first <= last && value[first].Kind == CssTokenKind.Whitespace)
        {
            first++;
        }

        while (last >= first && value[last].Kind == CssTokenKind.Whitespace)
        {
            last--;
        }

        if (first == last)
        {
            token = value[first];
            return true;
        }

        token = default;
        return false;
    }

    // What a value of several tokens is when a property wants one: a function is a form that is not supported, anything else is not valid.
    internal static CssValueStatus Fallback(IReadOnlyList<CssToken> value)
    {
        foreach (CssToken token in value)
        {
            if (token.Kind == CssTokenKind.Whitespace)
            {
                continue;
            }

            return token.Kind == CssTokenKind.Function ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
        }

        return CssValueStatus.Invalid;
    }

    internal static bool IsKeyword(CssToken token, string keyword)
    {
        return token.Kind == CssTokenKind.Ident && token.Value.Equals(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsAnyKeyword(IReadOnlyList<CssToken> value, string first, string second)
    {
        return TrySingle(value, out CssToken token) && (IsKeyword(token, first) || IsKeyword(token, second));
    }

    private static int CountNonWhitespace(IReadOnlyList<CssToken> value)
    {
        int count = 0;
        foreach (CssToken token in value)
        {
            if (token.Kind != CssTokenKind.Whitespace)
            {
                count++;
            }
        }

        return count;
    }

    private static bool AllIdents(IReadOnlyList<CssToken> value)
    {
        foreach (CssToken token in value)
        {
            if (token.Kind is not (CssTokenKind.Ident or CssTokenKind.Whitespace))
            {
                return false;
            }
        }

        return true;
    }

    private static CssValueStatus ParseKeyword<T>(IReadOnlyList<CssToken> value, FrozenDictionary<string, T> map, out T result)
    {
        result = default!;
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        if (token.Kind == CssTokenKind.Ident && map.TryGetValue(token.Value, out T? found))
        {
            result = found!;
            return CssValueStatus.Valid;
        }

        return token.Kind == CssTokenKind.Function ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
    }

    private static CssValueStatus SetFontFamily(IReadOnlyList<CssToken> value, InheritedStyle inherited)
    {
        List<FontFamilyName> families = [];
        List<CssToken> parts = [];
        for (int i = 0; i <= value.Count; i++)
        {
            if (i < value.Count && value[i].Kind != CssTokenKind.Comma)
            {
                if (value[i].Kind != CssTokenKind.Whitespace)
                {
                    parts.Add(value[i]);
                }

                continue;
            }

            // The end of one family: a comma or the end of the value.
            if (parts.Count == 0)
            {
                return CssValueStatus.Invalid;
            }

            if (parts.Count == 1 && parts[0].Kind == CssTokenKind.String)
            {
                families.Add(new FontFamilyName(parts[0].Value, false));
            }
            else
            {
                string[] words = new string[parts.Count];
                for (int j = 0; j < parts.Count; j++)
                {
                    if (parts[j].Kind != CssTokenKind.Ident)
                    {
                        return parts[j].Kind == CssTokenKind.Function ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
                    }

                    words[j] = parts[j].Value;
                }

                bool generic = words.Length == 1 && s_genericFamilies.Contains(words[0]);
                families.Add(new FontFamilyName(generic ? ToLowerAscii(words[0]) : string.Join(' ', words), generic));
            }

            parts.Clear();
        }

        inherited.FontFamily = families.ToArray();
        return CssValueStatus.Valid;
    }

    private static CssValueStatus SetFontWeight(IReadOnlyList<CssToken> value, in StyleValueContext context, InheritedStyle inherited)
    {
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        switch (token.Kind)
        {
            case CssTokenKind.Ident when IsKeyword(token, "normal"):
                inherited.FontWeight = 400;
                return CssValueStatus.Valid;
            case CssTokenKind.Ident when IsKeyword(token, "bold"):
                inherited.FontWeight = 700;
                return CssValueStatus.Valid;
            case CssTokenKind.Ident when IsKeyword(token, "bolder"):
                inherited.FontWeight = Bolder(context.ParentFontWeight);
                return CssValueStatus.Valid;
            case CssTokenKind.Ident when IsKeyword(token, "lighter"):
                inherited.FontWeight = Lighter(context.ParentFontWeight);
                return CssValueStatus.Valid;
            case CssTokenKind.Number when token.Number is >= 1 and <= 1000:
                inherited.FontWeight = (int)Math.Round(token.Number, MidpointRounding.AwayFromZero);
                return CssValueStatus.Valid;
            case CssTokenKind.Function:
                return CssValueStatus.Unsupported;
            default:
                return CssValueStatus.Invalid;
        }
    }

    private static CssValueStatus SetFontStyle(IReadOnlyList<CssToken> value, InheritedStyle inherited)
    {
        List<CssToken> parts = [];
        foreach (CssToken token in value)
        {
            if (token.Kind != CssTokenKind.Whitespace)
            {
                parts.Add(token);
            }
        }

        if (parts.Count == 0 || parts[0].Kind != CssTokenKind.Ident)
        {
            return Fallback(value);
        }

        CssToken head = parts[0];
        if (parts.Count == 1)
        {
            if (IsKeyword(head, "normal"))
            {
                inherited.FontStyle = FontStyleKind.Normal;
                return CssValueStatus.Valid;
            }

            if (IsKeyword(head, "italic"))
            {
                inherited.FontStyle = FontStyleKind.Italic;
                return CssValueStatus.Valid;
            }

            if (IsKeyword(head, "oblique"))
            {
                inherited.FontStyle = FontStyleKind.Oblique;
                return CssValueStatus.Valid;
            }

            return CssValueStatus.Invalid;
        }

        // oblique <angle>
        if (parts.Count == 2 && IsKeyword(head, "oblique") && parts[1].Kind == CssTokenKind.Dimension && IsAngleUnit(parts[1].Value))
        {
            inherited.FontStyle = FontStyleKind.Oblique;
            return CssValueStatus.Valid;
        }

        return CssValueStatus.Invalid;
    }

    private static bool IsAngleUnit(string unit)
    {
        return unit.Equals("deg", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("grad", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("rad", StringComparison.OrdinalIgnoreCase)
            || unit.Equals("turn", StringComparison.OrdinalIgnoreCase);
    }

    private static CssValueStatus SetLineHeight(IReadOnlyList<CssToken> value, in StyleValueContext context, InheritedStyle inherited)
    {
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        switch (token.Kind)
        {
            case CssTokenKind.Ident when IsKeyword(token, "normal"):
                inherited.LineHeight = new LineHeightValue(LineHeightKind.Normal, 0);
                return CssValueStatus.Valid;
            case CssTokenKind.Number when token.Number >= 0:
                inherited.LineHeight = new LineHeightValue(LineHeightKind.Number, token.Number);
                return CssValueStatus.Valid;
            case CssTokenKind.Percentage when token.Number >= 0:
                inherited.LineHeight = new LineHeightValue(LineHeightKind.Percentage, token.Number / 100.0);
                return CssValueStatus.Valid;
            case CssTokenKind.Dimension:
                {
                    CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: false, out double points);
                    if (status == CssValueStatus.Valid)
                    {
                        inherited.LineHeight = new LineHeightValue(LineHeightKind.Length, points);
                    }

                    return status;
                }

            case CssTokenKind.Function:
                return CssValueStatus.Unsupported;
            default:
                return CssValueStatus.Invalid;
        }
    }

    private static CssValueStatus SetMargin(CssProperty property, IReadOnlyList<CssToken> value, in StyleValueContext context, BoxStyle box)
    {
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        double points = 0;
        CssValueStatus status = IsKeyword(token, "auto") ? CssValueStatus.Valid : CssLengths.TryConvert(token, context.ForElement(), allowNegative: true, out points);
        if (status == CssValueStatus.Valid)
        {
            box.SetMargin((BoxSide)(property - CssProperty.MarginTop), points);
        }

        return status;
    }

    private static CssValueStatus SetBorderWidth(CssProperty property, IReadOnlyList<CssToken> value, in StyleValueContext context, BoxStyle box)
    {
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        double points;
        CssValueStatus status;
        if (token.Kind == CssTokenKind.Ident)
        {
            status = s_borderWidth.TryGetValue(token.Value, out points) ? CssValueStatus.Valid : CssValueStatus.Invalid;
        }
        else
        {
            status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: false, out points);
        }

        if (status == CssValueStatus.Valid)
        {
            var side = (BoxSide)(property - CssProperty.BorderTopWidth);
            box.SetBorder(side, box.GetBorder(side) with { SpecifiedWidthPoints = points });
        }

        return status;
    }

    private static CssValueStatus SetVerticalAlign(IReadOnlyList<CssToken> value, in StyleValueContext context, BoxStyle box)
    {
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        switch (token.Kind)
        {
            case CssTokenKind.Ident:
                if (s_verticalAlign.TryGetValue(token.Value, out VerticalAlignKind kind))
                {
                    box.VerticalAlign = new VerticalAlignValue(kind, 0);
                    return CssValueStatus.Valid;
                }

                return CssValueStatus.Invalid;
            case CssTokenKind.Percentage:
                box.VerticalAlign = new VerticalAlignValue(VerticalAlignKind.Percentage, token.Number / 100.0);
                return CssValueStatus.Valid;
            case CssTokenKind.Dimension or CssTokenKind.Number:
                {
                    CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: true, out double points);
                    if (status == CssValueStatus.Valid)
                    {
                        box.VerticalAlign = new VerticalAlignValue(VerticalAlignKind.Length, points);
                    }

                    return status;
                }

            case CssTokenKind.Function:
                return CssValueStatus.Unsupported;
            default:
                return CssValueStatus.Invalid;
        }
    }

    private static CssValueStatus SetDecorationLine(IReadOnlyList<CssToken> value, BoxStyle box)
    {
        TextDecorationLines lines = TextDecorationLines.None;
        bool none = false;
        bool any = false;
        foreach (CssToken token in value)
        {
            if (token.Kind == CssTokenKind.Whitespace)
            {
                continue;
            }

            if (token.Kind != CssTokenKind.Ident)
            {
                return token.Kind == CssTokenKind.Function ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
            }

            if (IsKeyword(token, "none"))
            {
                none = true;
            }
            else if (s_decorationLines.TryGetValue(token.Value, out TextDecorationLines line) && (lines & line) == 0)
            {
                lines |= line;
            }
            else
            {
                return token.Value.Equals("spelling-error", StringComparison.OrdinalIgnoreCase) || token.Value.Equals("grammar-error", StringComparison.OrdinalIgnoreCase)
                    ? CssValueStatus.Unsupported
                    : CssValueStatus.Invalid;
            }

            any = true;
        }

        if (!any || (none && lines != TextDecorationLines.None))
        {
            return CssValueStatus.Invalid;
        }

        box.TextDecorationLine = lines;
        return CssValueStatus.Valid;
    }

    private static CssValueStatus SetDecorationThickness(IReadOnlyList<CssToken> value, in StyleValueContext context, BoxStyle box)
    {
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        if (IsKeyword(token, "auto") || IsKeyword(token, "from-font"))
        {
            box.TextDecorationThicknessPoints = null;
            return CssValueStatus.Valid;
        }

        if (token.Kind == CssTokenKind.Percentage)
        {
            if (token.Number < 0)
            {
                return CssValueStatus.Invalid;
            }

            box.TextDecorationThicknessPoints = Math.Min(token.Number / 100.0 * context.FontSizePoints, CssLengths.MaxPoints);
            return CssValueStatus.Valid;
        }

        CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: false, out double points);
        if (status == CssValueStatus.Valid)
        {
            box.TextDecorationThicknessPoints = points;
        }

        return status;
    }

    private static CssValueStatus ParseSize(IReadOnlyList<CssToken> value, in StyleValueContext context, out CssSize size)
    {
        size = default;
        if (!TrySingle(value, out CssToken token))
        {
            return Fallback(value);
        }

        if (IsKeyword(token, "auto"))
        {
            size = new CssSize(CssSizeKind.Auto, 0);
            return CssValueStatus.Valid;
        }

        if (token.Kind == CssTokenKind.Ident)
        {
            return IsKeyword(token, "min-content") || IsKeyword(token, "max-content") || IsKeyword(token, "fit-content") ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
        }

        if (token.Kind == CssTokenKind.Percentage)
        {
            if (token.Number < 0)
            {
                return CssValueStatus.Invalid;
            }

            size = new CssSize(CssSizeKind.Percentage, token.Number / 100.0);
            return CssValueStatus.Valid;
        }

        CssValueStatus status = CssLengths.TryConvert(token, context.ForElement(), allowNegative: false, out double points);
        if (status == CssValueStatus.Valid)
        {
            size = new CssSize(CssSizeKind.Points, points);
        }

        return status;
    }
}
