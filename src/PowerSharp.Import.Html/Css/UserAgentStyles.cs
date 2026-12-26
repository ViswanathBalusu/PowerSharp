// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Import.Html;

/// <summary>
/// The built-in UA style sheet (FR-IMP-358): the subset of the rendering section of the HTML Living Standard (section 15) that the importer needs, in two sheets that
/// the cascade reads in this order, so that <see cref="StyleOrigin"/> tells the converter which values to write (FR-IMP-369).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="StructuralSheet"/> has what browsers need to lay out a page and what the converter must not write: <c>display</c> of every element, <c>display: none</c> for
/// <c>head</c>, <c>script</c>, <c>style</c>, <c>template</c> and the other elements that are not rendered, the margins of <c>p</c>, <c>pre</c>, <c>blockquote</c>, <c>figure</c>,
/// <c>dl</c>, <c>ul</c>, <c>ol</c>, <c>menu</c> and <c>dir</c> (none inside another list), the margin of <c>body</c>, <c>hr</c>, the padding and alignment of table
/// cells and the vertical alignment that rows pass to their cells. <see cref="SemanticSheet"/> has what the elements mean: heading sizes, weights and margins
/// (SR-IMP-077), the inline semantics of <c>b</c>, <c>strong</c>, <c>i</c>, <c>em</c>, <c>cite</c>, <c>var</c>, <c>dfn</c>, <c>address</c>, <c>u</c>, <c>ins</c>, <c>s</c>, <c>strike</c>, <c>del</c>,
/// <c>sub</c>, <c>sup</c>, <c>small</c>, <c>big</c> and <c>mark</c> (SR-IMP-080), monospace for <c>pre</c>, <c>code</c>, <c>kbd</c>, <c>samp</c> and <c>tt</c> (and <c>listing</c>, <c>xmp</c>
/// and <c>plaintext</c>), preformatted and non-wrapping text, <c>center</c>, the 40 px indentation of <c>blockquote</c>, <c>dd</c> and the lists (SR-IMP-079) and the list marker
/// styles that nesting selects (SR-IMP-076). <c>a</c> has no rule: the theme's hyperlink formatting applies.
/// </para>
/// <para>
/// The selectors are those of the specification with the <c>:is()</c> lists written out, without the attribute selectors (the presentational attributes are
/// handled by <see cref="PresentationalHints"/>) and without the rules that only matter to a browser's interactive parts (form controls, <c>details</c> state,
/// <c>dialog</c>, <c>ruby</c>, <c>abbr[title]</c>, quotation marks, the nested heading sizes of sectioning content).
/// </para>
/// </remarks>
internal static class UserAgentStyles
{
    private static readonly string[] s_listElements = ["dir", "menu", "ol", "ul"];
    private static readonly string[] s_unorderedElements = ["dir", "menu", "ul"];
    private static readonly string[] s_containerElements = ["dir", "dl", "menu", "ol", "ul"];

    /// <summary>Gets the structural rules of the UA style sheet.</summary>
    public static string StructuralSheet { get; } = BuildStructural();

    /// <summary>Gets the semantic rules of the UA style sheet.</summary>
    public static string SemanticSheet { get; } = BuildSemantic();

    private static string BuildStructural()
    {
        var sheet = new StringBuilder();
        sheet.Append("""
            html, body { display: block }
            body { margin: 8px }
            address, blockquote, center, div, figure, figcaption, footer, form, header, hr, legend, listing, main, p, plaintext, pre, search, xmp { display: block }
            article, aside, h1, h2, h3, h4, h5, h6, hgroup, nav, section { display: block }
            dir, dd, dl, dt, menu, ol, ul { display: block }
            details, fieldset, summary { display: block }
            li { display: list-item }
            table { display: table }
            caption { display: table-caption }
            colgroup { display: table-column-group }
            col { display: table-column }
            thead { display: table-header-group }
            tbody { display: table-row-group }
            tfoot { display: table-footer-group }
            tr { display: table-row }
            td, th { display: table-cell }
            area, base, basefont, datalist, head, link, meta, noembed, noframes, param, rp, script, style, template, title { display: none }
            blockquote, dir, dl, figure, listing, menu, ol, p, plaintext, pre, ul, xmp { margin-top: 1em; margin-bottom: 1em }
            figure { margin-left: 40px; margin-right: 40px }

            """);
        AppendSelectors(sheet, s_containerElements, s_containerElements);
        sheet.Append(" { margin-top: 0; margin-bottom: 0 }\n");
        sheet.Append("""
            hr { color: gray; border: 1px inset; margin-top: 0.5em; margin-bottom: 0.5em }
            td, th { padding: 1px }
            caption, th { text-align: center }
            tbody, tfoot, thead { vertical-align: middle }
            td, th, tr { vertical-align: inherit }

            """);
        return sheet.ToString();
    }

    private static string BuildSemantic()
    {
        var sheet = new StringBuilder();
        sheet.Append("""
            b, strong { font-weight: bolder }
            th { font-weight: bold }
            address, cite, dfn, em, i, var { font-style: italic }
            ins, u { text-decoration: underline }
            del, s, strike { text-decoration: line-through }
            sub { vertical-align: sub; font-size: smaller }
            sup { vertical-align: super; font-size: smaller }
            small { font-size: smaller }
            big { font-size: larger }
            mark { background-color: yellow; color: black }
            code, kbd, listing, plaintext, pre, samp, tt, xmp { font-family: monospace }
            listing, plaintext, pre, xmp { white-space: pre }
            nobr { white-space: nowrap }
            center { text-align: center }
            h1 { font-size: 2em; font-weight: bold; margin-top: 0.67em; margin-bottom: 0.67em }
            h2 { font-size: 1.5em; font-weight: bold; margin-top: 0.83em; margin-bottom: 0.83em }
            h3 { font-size: 1.17em; font-weight: bold; margin-top: 1em; margin-bottom: 1em }
            h4 { font-size: 1em; font-weight: bold; margin-top: 1.33em; margin-bottom: 1.33em }
            h5 { font-size: 0.83em; font-weight: bold; margin-top: 1.67em; margin-bottom: 1.67em }
            h6 { font-size: 0.67em; font-weight: bold; margin-top: 2.33em; margin-bottom: 2.33em }
            blockquote { margin-left: 40px; margin-right: 40px }
            dd { margin-left: 40px }
            dir, menu, ol, ul { padding-left: 40px }
            dir, menu, ul { list-style-type: disc }
            ol { list-style-type: decimal }

            """);

        // HTML section 15.3.6: a list inside a list has circles, one inside that has squares.
        AppendSelectors(sheet, s_listElements, s_unorderedElements);
        sheet.Append(" { list-style-type: circle }\n");
        AppendSelectors(sheet, s_listElements, s_listElements, s_unorderedElements);
        sheet.Append(" { list-style-type: square }\n");
        return sheet.ToString();
    }

    // Writes the descendant selectors of every combination of one element of each set, separated by commas.
    private static void AppendSelectors(StringBuilder sheet, params string[][] levels)
    {
        int[] indexes = new int[levels.Length];
        bool first = true;
        while (true)
        {
            if (!first)
            {
                sheet.Append(", ");
            }

            first = false;
            for (int i = 0; i < levels.Length; i++)
            {
                if (i > 0)
                {
                    sheet.Append(' ');
                }

                sheet.Append(levels[i][indexes[i]]);
            }

            int level = levels.Length - 1;
            while (level >= 0 && ++indexes[level] == levels[level].Length)
            {
                indexes[level] = 0;
                level--;
            }

            if (level < 0)
            {
                return;
            }
        }
    }
}

/// <summary>
/// The presentational attributes of HTML (the rendering section 15.3, "Non-replaced elements" and the table and text attributes), as declarations at the lowest
/// specificity of the author origin: they win over the UA style sheet and lose to every selector, as the specification says. They are
/// <c>hidden</c>, <c>dir</c>, <c>bgcolor</c> (body, tables and their parts), <c>text</c> (body), <c>color</c>, <c>face</c> and <c>size</c> of <c>font</c>, <c>align</c> (blocks and table
/// parts), <c>valign</c> and <c>nowrap</c>. Colors use the rules for parsing a legacy colour value (<see cref="LegacyColors"/>), the size those of the legacy font
/// size (<see cref="FontSizes.TryParseLegacySize"/>).
/// </summary>
internal static class PresentationalHints
{
    private static readonly string[] s_legacySizes = ["medium", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large"];

    /// <summary>Tells whether an element has an attribute that can stand for a declaration.</summary>
    /// <param name="element">An element node.</param>
    /// <returns><see langword="true"/> when it has one, whatever its value and the element are.</returns>
    public static bool HasAny(HtmlNode element)
    {
        IReadOnlyList<HtmlAttribute> attributes = element.Attributes;
        for (int i = 0; i < attributes.Count; i++)
        {
            if (attributes[i].Name is "hidden" or "dir" or "bgcolor" or "text" or "color" or "face" or "size" or "align" or "valign" or "nowrap")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds the declarations that the attributes of an element stand for.</summary>
    /// <param name="element">An element node.</param>
    /// <param name="output">The list that receives the declarations.</param>
    public static void Collect(HtmlNode element, List<StyleDeclaration> output)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(output);
        IReadOnlyList<HtmlAttribute> attributes = element.Attributes;
        if (attributes.Count == 0)
        {
            return;
        }

        string name = element.Name ?? string.Empty;
        foreach (HtmlAttribute attribute in attributes)
        {
            switch (attribute.Name)
            {
                case "hidden":
                    output.Add(DeclarationExpander.Create(CssProperty.Display, Ident("none")));
                    break;
                case "dir":
                    if (attribute.Value.Equals("ltr", StringComparison.OrdinalIgnoreCase) || attribute.Value.Equals("rtl", StringComparison.OrdinalIgnoreCase))
                    {
                        output.Add(DeclarationExpander.Create(CssProperty.Direction, Ident(attribute.Value.ToLowerInvariant())));
                    }

                    break;
                case "bgcolor" when IsBackgroundElement(name):
                    AddColor(output, CssProperty.BackgroundColor, attribute.Value);
                    break;
                case "text" when name == "body":
                    AddColor(output, CssProperty.Color, attribute.Value);
                    break;
                case "color" when name == "font":
                    AddColor(output, CssProperty.Color, attribute.Value);
                    break;
                case "face" when name == "font":
                    AddFace(output, attribute.Value);
                    break;
                case "size" when name == "font":
                    if (FontSizes.TryParseLegacySize(attribute.Value, out int size))
                    {
                        output.Add(DeclarationExpander.Create(CssProperty.FontSize, Ident(s_legacySizes[size])));
                    }

                    break;
                case "align" when IsAlignElement(name):
                    AddAlign(output, attribute.Value);
                    break;
                case "valign" when IsTablePart(name):
                    AddVerticalAlign(output, attribute.Value);
                    break;
                case "nowrap" when name is "td" or "th":
                    output.Add(DeclarationExpander.Create(CssProperty.WhiteSpace, Ident("nowrap")));
                    break;
                default:
                    break;
            }
        }
    }

    private static CssToken Ident(string value)
    {
        return new CssToken(CssTokenKind.Ident, value);
    }

    private static bool IsBackgroundElement(string name)
    {
        return name is "body" or "table" or "thead" or "tbody" or "tfoot" or "tr" or "td" or "th";
    }

    private static bool IsTablePart(string name)
    {
        return name is "thead" or "tbody" or "tfoot" or "tr" or "td" or "th";
    }

    private static bool IsAlignElement(string name)
    {
        return name is "div" or "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "caption" || IsTablePart(name);
    }

    private static void AddColor(List<StyleDeclaration> output, CssProperty property, string value)
    {
        if (LegacyColors.TryParse(value, out Rgb24 color))
        {
            string hex = string.Create(7, color, static (span, rgb) =>
            {
                const string Digits = "0123456789abcdef";
                span[0] = '#';
                span[1] = Digits[rgb.R >> 4];
                span[2] = Digits[rgb.R & 15];
                span[3] = Digits[rgb.G >> 4];
                span[4] = Digits[rgb.G & 15];
                span[5] = Digits[rgb.B >> 4];
                span[6] = Digits[rgb.B & 15];
            });
            output.Add(DeclarationExpander.Create(property, new CssToken(CssTokenKind.Hash, hex[1..])));
        }
    }

    // The list of the face attribute: names separated by commas, each a family; a generic keyword stays one.
    private static void AddFace(List<StyleDeclaration> output, string value)
    {
        List<CssToken> tokens = [];
        foreach (string item in value.Split(','))
        {
            string family = item.Trim(' ', '\t', '\n', '\f', '\r');
            if (family.Length == 0)
            {
                continue;
            }

            if (tokens.Count > 0)
            {
                tokens.Add(new CssToken(CssTokenKind.Comma));
            }

            tokens.Add(StyleValues.IsGenericFamily(family) ? Ident(family.ToLowerInvariant()) : new CssToken(CssTokenKind.String, family));
        }

        if (tokens.Count > 0)
        {
            output.Add(DeclarationExpander.Create(CssProperty.FontFamily, [.. tokens]));
        }
    }

    private static void AddAlign(List<StyleDeclaration> output, string value)
    {
        string? keyword = value.ToLowerInvariant() switch
        {
            "left" => "left",
            "right" => "right",
            "center" or "middle" => "center",
            "justify" => "justify",
            _ => null,
        };
        if (keyword is not null)
        {
            output.Add(DeclarationExpander.Create(CssProperty.TextAlign, Ident(keyword)));
        }
    }

    private static void AddVerticalAlign(List<StyleDeclaration> output, string value)
    {
        string? keyword = value.ToLowerInvariant() switch
        {
            "top" => "top",
            "middle" => "middle",
            "bottom" => "bottom",
            "baseline" => "baseline",
            _ => null,
        };
        if (keyword is not null)
        {
            output.Add(DeclarationExpander.Create(CssProperty.VerticalAlign, Ident(keyword)));
        }
    }
}
