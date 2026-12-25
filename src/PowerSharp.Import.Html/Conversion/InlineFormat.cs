// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Import.Html;

/// <summary>
/// The formatting of the text directly in one element: its computed style, and what CSS shows on descendants although it does not inherit it (the background of
/// inline boxes, the shift of the baseline and the style of a text decoration), with the link and the language of the text.
/// </summary>
/// <remarks>An element whose formatting is that of its parent shares the instance, so text of the same formatting can be joined by reference.</remarks>
internal sealed record InlineFormat
{
    /// <summary>How much smaller <c>font-size: smaller</c> is (FontSizes).</summary>
    private const double SmallerFactor = 1.2;

    /// <summary>The line height of <c>line-height: normal</c> in font sizes.</summary>
    private const double NormalLineHeight = 1.2;

    /// <summary>Initializes the formatting of a style on its own.</summary>
    /// <param name="style">The style.</param>
    internal InlineFormat(ComputedStyle style)
    {
        Style = style;
    }

    /// <summary>Gets the computed style of the element.</summary>
    internal ComputedStyle Style { get; init; }

    /// <summary>Gets the language tag, or <see langword="null"/> when none is declared.</summary>
    internal string? Language { get; init; }

    /// <summary>Gets the link, or <see langword="null"/>.</summary>
    internal Hyperlink? Link { get; init; }

    /// <summary>Gets the background that inline elements paint behind the text, or <see langword="null"/>.</summary>
    internal CssColor? Highlight { get; init; }

    /// <summary>Gets the shift of the baseline in parts of the font size, or <see langword="null"/> when none is declared.</summary>
    internal double? Baseline { get; init; }

    /// <summary>Gets the factor that undoes the smaller font size of <c>sub</c> and <c>sup</c>: a shifted run is drawn smaller by itself.</summary>
    internal double SizeFactor { get; init; } = 1;

    /// <summary>Gets a value indicating whether the font size is declared.</summary>
    internal bool IsSizeDeclared { get; init; }

    /// <summary>Gets a value indicating whether <c>text-decoration</c> is declared here or on an element around.</summary>
    internal bool IsDecorationDeclared { get; init; }

    /// <summary>Gets the style of the underline.</summary>
    internal TextDecorationStyleKind UnderlineStyle { get; init; }

    /// <summary>Gets the thickness of the underline in points, or <see langword="null"/> for <c>auto</c>.</summary>
    internal double? UnderlineThickness { get; init; }

    /// <summary>Gets the style of the line through the text.</summary>
    internal TextDecorationStyleKind StrikeStyle { get; init; }

    /// <summary>Gets a value indicating whether an element around has bold text.</summary>
    internal bool IsInBold { get; init; }

    /// <summary>Gets a value indicating whether an element around has italic text.</summary>
    internal bool IsInItalic { get; init; }

    /// <summary>Gets the number of <c>q</c> elements around the text.</summary>
    internal int QuoteDepth { get; init; }

    /// <summary>Gets the direction that a <c>bdo</c> element around the text sets, or <see langword="null"/>.</summary>
    internal TextDirection? Override { get; init; }

    /// <summary>Gets the font size in points.</summary>
    internal double FontSizePoints => Style.FontSizePoints * SizeFactor;

    /// <summary>Gets the formatting of an element below one with this formatting.</summary>
    /// <param name="element">The element.</param>
    /// <param name="style">Its computed style.</param>
    /// <param name="isInline">Whether the element makes no block.</param>
    /// <returns>The formatting.</returns>
    internal InlineFormat Derive(HtmlNode element, ComputedStyle style, bool isInline)
    {
        InlineFormat format = this;
        if (!ReferenceEquals(style, Style))
        {
            // The size of a shifted element goes on below it as long as nothing sets another one.
            bool isSmallerShift = element.Name is "sub" or "sup" && style.OriginOf(CssProperty.FontSize) == StyleOrigin.UserAgentSemantic;
            bool keepsSize = isSmallerShift || Math.Abs(style.FontSizePoints - Style.FontSizePoints) < 1e-9;
            format = format with
            {
                Style = style,
                SizeFactor = isSmallerShift ? SizeFactor * SmallerFactor : keepsSize ? SizeFactor : 1,
                IsSizeDeclared = keepsSize && SizeFactor * (isSmallerShift ? SmallerFactor : 1) != 1 ? IsSizeDeclared : style.IsDeclared(CssProperty.FontSize),
                IsInBold = IsInBold || Style.FontWeight >= 600,
                IsInItalic = IsInItalic || Style.FontStyle != FontStyleKind.Normal,
            };
            format = format.WithDecoration(style);
            if (isInline)
            {
                format = format.WithBox(style);
            }
        }

        if (!isInline && (format.Highlight is not null || format.Baseline is not null))
        {
            format = format with { Highlight = null, Baseline = null };
        }

        if ((element.GetAttribute("lang") ?? element.GetAttribute("xml:lang")) is { } language)
        {
            format = format with { Language = LanguageTag.IsWellFormed(language) ? language : null };
        }

        if (element.IsElement("bdo") && element.GetAttribute("dir") is not null)
        {
            format = format with { Override = style.Direction };
        }

        return format;
    }

    private InlineFormat WithDecoration(ComputedStyle style)
    {
        InlineFormat format = this;
        if (style.IsDeclared(CssProperty.TextDecorationLine))
        {
            format = format with { IsDecorationDeclared = true };
        }

        if (style.TextDecorationLine.HasFlag(TextDecorationLines.Underline))
        {
            format = format with { UnderlineStyle = style.TextDecorationStyle, UnderlineThickness = style.TextDecorationThicknessPoints };
        }

        return style.TextDecorationLine.HasFlag(TextDecorationLines.LineThrough) ? format with { StrikeStyle = style.TextDecorationStyle } : format;
    }

    private InlineFormat WithBox(ComputedStyle style)
    {
        InlineFormat format = this;
        if (style.BackgroundColor.IsCurrentColor)
        {
            format = format with { Highlight = style.Color };
        }
        else if (style.BackgroundColor.Alpha > 0)
        {
            format = format with { Highlight = style.BackgroundColor };
        }

        if (!style.IsDeclared(CssProperty.VerticalAlign))
        {
            return format;
        }

        VerticalAlignValue align = style.VerticalAlign;
        double lineHeight = style.LineHeight.Kind switch
        {
            LineHeightKind.Normal => NormalLineHeight,
            LineHeightKind.Length => style.LineHeight.Value / style.FontSizePoints,
            _ => style.LineHeight.Value,
        };
        double? shift = align.Kind switch
        {
            VerticalAlignKind.Super => 0.3,
            VerticalAlignKind.Sub => -0.25,
            VerticalAlignKind.Baseline => 0,
            VerticalAlignKind.Length => align.Value / style.FontSizePoints,
            VerticalAlignKind.Percentage => align.Value * lineHeight,
            _ => null,
        };

        // A shift inside a shifted element is one from its baseline.
        return shift is { } own ? format with { Baseline = Math.Clamp((Baseline ?? 0) + own, -1, 1) } : format;
    }
}
