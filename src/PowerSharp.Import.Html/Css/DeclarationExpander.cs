// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>
/// Turns the declarations of <see cref="DeclarationParser"/> into longhand assignments (<see cref="StyleDeclaration"/>) that the cascade can compare property by
/// property: it expands the shorthands, recognizes <c>inherit</c>, <c>initial</c> and <c>unset</c> and checks every value, so that a declaration that is not valid
/// or not supported is dropped before the cascade, as CSS drops it, and reported once per property name (FR-IMP-353).
/// </summary>
/// <remarks>
/// <para>
/// Shorthands: <c>margin</c>, <c>padding</c>, <c>border</c> and its sides and parts, <c>font</c>, <c>font-variant</c>, <c>list-style</c>, <c>text-decoration</c> and
/// <c>background</c>. A shorthand sets all its longhands; the ones that it does not mention get <c>initial</c>. The importer models only some longhands, so
/// <c>font</c> does not set <c>font-stretch</c> (it is read and ignored), <c>list-style</c> reads but ignores the position and reports <c>list-style-image</c>
/// when it has an image, <c>text-decoration</c> reports <c>text-decoration-color</c> when it has a color, and <c>background</c> keeps only the color, ignores the
/// position, size, repeat, attachment and box keywords and reports <c>background-image</c> when it has an image or gradient. <c>revert</c> and
/// <c>revert-layer</c> are valid CSS that the cascade does not implement, so they are <see cref="CssValueStatus.Unsupported"/>.
/// </para>
/// <para>The expander remembers nothing but its scratch objects; it is not thread-safe.</para>
/// </remarks>
internal sealed class DeclarationExpander
{
    private static readonly CssProperty[] s_margin = [CssProperty.MarginTop, CssProperty.MarginRight, CssProperty.MarginBottom, CssProperty.MarginLeft];
    private static readonly CssProperty[] s_padding = [CssProperty.PaddingTop, CssProperty.PaddingRight, CssProperty.PaddingBottom, CssProperty.PaddingLeft];
    private static readonly CssProperty[] s_borderWidths = [CssProperty.BorderTopWidth, CssProperty.BorderRightWidth, CssProperty.BorderBottomWidth, CssProperty.BorderLeftWidth];
    private static readonly CssProperty[] s_borderStyles = [CssProperty.BorderTopStyle, CssProperty.BorderRightStyle, CssProperty.BorderBottomStyle, CssProperty.BorderLeftStyle];
    private static readonly CssProperty[] s_borderColors = [CssProperty.BorderTopColor, CssProperty.BorderRightColor, CssProperty.BorderBottomColor, CssProperty.BorderLeftColor];

    private static readonly CssProperty[] s_fontLonghands =
    [
        CssProperty.FontStyle,
        CssProperty.FontVariantCaps,
        CssProperty.FontWeight,
        CssProperty.FontSize,
        CssProperty.LineHeight,
        CssProperty.FontFamily,
    ];

    private static readonly CssProperty[] s_decorationLonghands = [CssProperty.TextDecorationLine, CssProperty.TextDecorationStyle, CssProperty.TextDecorationThickness];

    private static readonly FrozenDictionary<string, CssProperty> s_longhands = new Dictionary<string, CssProperty>(StringComparer.Ordinal)
    {
        ["color"] = CssProperty.Color,
        ["font-family"] = CssProperty.FontFamily,
        ["font-size"] = CssProperty.FontSize,
        ["font-weight"] = CssProperty.FontWeight,
        ["font-style"] = CssProperty.FontStyle,
        ["font-variant-caps"] = CssProperty.FontVariantCaps,
        ["line-height"] = CssProperty.LineHeight,
        ["text-align"] = CssProperty.TextAlign,
        ["text-indent"] = CssProperty.TextIndent,
        ["letter-spacing"] = CssProperty.LetterSpacing,
        ["white-space"] = CssProperty.WhiteSpace,
        ["direction"] = CssProperty.Direction,
        ["text-transform"] = CssProperty.TextTransform,
        ["list-style-type"] = CssProperty.ListStyleType,
        ["visibility"] = CssProperty.Visibility,
        ["display"] = CssProperty.Display,
        ["background-color"] = CssProperty.BackgroundColor,
        ["margin-top"] = CssProperty.MarginTop,
        ["margin-right"] = CssProperty.MarginRight,
        ["margin-bottom"] = CssProperty.MarginBottom,
        ["margin-left"] = CssProperty.MarginLeft,
        ["padding-top"] = CssProperty.PaddingTop,
        ["padding-right"] = CssProperty.PaddingRight,
        ["padding-bottom"] = CssProperty.PaddingBottom,
        ["padding-left"] = CssProperty.PaddingLeft,
        ["border-top-width"] = CssProperty.BorderTopWidth,
        ["border-right-width"] = CssProperty.BorderRightWidth,
        ["border-bottom-width"] = CssProperty.BorderBottomWidth,
        ["border-left-width"] = CssProperty.BorderLeftWidth,
        ["border-top-style"] = CssProperty.BorderTopStyle,
        ["border-right-style"] = CssProperty.BorderRightStyle,
        ["border-bottom-style"] = CssProperty.BorderBottomStyle,
        ["border-left-style"] = CssProperty.BorderLeftStyle,
        ["border-top-color"] = CssProperty.BorderTopColor,
        ["border-right-color"] = CssProperty.BorderRightColor,
        ["border-bottom-color"] = CssProperty.BorderBottomColor,
        ["border-left-color"] = CssProperty.BorderLeftColor,
        ["vertical-align"] = CssProperty.VerticalAlign,
        ["text-decoration-line"] = CssProperty.TextDecorationLine,
        ["text-decoration-style"] = CssProperty.TextDecorationStyle,
        ["text-decoration-thickness"] = CssProperty.TextDecorationThickness,
        ["width"] = CssProperty.Width,
        ["height"] = CssProperty.Height,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, CssProperty[]> s_shorthands = new Dictionary<string, CssProperty[]>(StringComparer.Ordinal)
    {
        ["margin"] = s_margin,
        ["padding"] = s_padding,
        ["border-width"] = s_borderWidths,
        ["border-style"] = s_borderStyles,
        ["border-color"] = s_borderColors,
        ["border"] = [.. s_borderWidths, .. s_borderStyles, .. s_borderColors],
        ["border-top"] = [CssProperty.BorderTopWidth, CssProperty.BorderTopStyle, CssProperty.BorderTopColor],
        ["border-right"] = [CssProperty.BorderRightWidth, CssProperty.BorderRightStyle, CssProperty.BorderRightColor],
        ["border-bottom"] = [CssProperty.BorderBottomWidth, CssProperty.BorderBottomStyle, CssProperty.BorderBottomColor],
        ["border-left"] = [CssProperty.BorderLeftWidth, CssProperty.BorderLeftStyle, CssProperty.BorderLeftColor],
        ["font"] = s_fontLonghands,
        ["font-variant"] = [CssProperty.FontVariantCaps],
        ["list-style"] = [CssProperty.ListStyleType],
        ["text-decoration"] = s_decorationLonghands,
        ["background"] = [CssProperty.BackgroundColor],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenSet<string> s_systemFonts = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "caption", "icon", "menu", "message-box", "small-caption", "status-bar");

    private static readonly FrozenSet<string> s_fontStretchKeywords = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "ultra-condensed",
        "extra-condensed",
        "condensed",
        "semi-condensed",
        "semi-expanded",
        "expanded",
        "extra-expanded",
        "ultra-expanded");

    private static readonly FrozenSet<string> s_backgroundKeywords = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "none",
        "repeat",
        "repeat-x",
        "repeat-y",
        "no-repeat",
        "space",
        "round",
        "scroll",
        "fixed",
        "local",
        "border-box",
        "padding-box",
        "content-box",
        "text",
        "center",
        "top",
        "bottom",
        "left",
        "right",
        "cover",
        "contain",
        "auto");

    private readonly CssValueDiagnostics _diagnostics;
    private readonly StyleValueContext _probe;
    private readonly InheritedStyle _scratchInherited = new();
    private readonly BoxStyle _scratchBox = BoxStyle.Initial.Clone();
    private readonly List<StyleDeclaration> _produced = [];
    private bool _important;

    /// <summary>Initializes an expander.</summary>
    /// <param name="diagnostics">The reporter that receives <c>PS3131</c> and <c>PS3132</c>, once per property name.</param>
    /// <param name="baseFontSizePoints">The base font size; the values are checked against it, so a font-relative length is valid.</param>
    /// <param name="viewportWidthPoints">The width of the target text body, or <see langword="null"/> when it is not known (viewport units are then not supported).</param>
    /// <param name="viewportHeightPoints">The height of the target text body, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    public DeclarationExpander(CssValueDiagnostics diagnostics, double baseFontSizePoints, double? viewportWidthPoints, double? viewportHeightPoints)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        _diagnostics = diagnostics;
        _probe = new StyleValueContext(baseFontSizePoints, 400, baseFontSizePoints, baseFontSizePoints, viewportWidthPoints, viewportHeightPoints);
    }

    /// <summary>
    /// Gets the properties that <see cref="DeclarationParser"/> must accept for the cascade: <see cref="DeclarationParser.DefaultSupportedProperties"/> and the
    /// longhands of the borders, <c>font</c>, <c>list-style</c> and <c>background</c> (spec 31 open question 22).
    /// </summary>
    public static FrozenSet<string> SupportedProperties { get; } = BuildSupported();

    /// <summary>Tells whether a name is a longhand property that the cascade computes.</summary>
    /// <param name="name">The lowercase name.</param>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> when the cascade computes the property.</returns>
    public static bool TryGetLonghand(string name, out CssProperty property)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_longhands.TryGetValue(name, out property);
    }

    /// <summary>Expands the winning declarations of a list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="output">The list that receives the assignments in source order.</param>
    public void ExpandAll(CssDeclarationList list, List<StyleDeclaration> output)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(output);
        foreach (CssDeclaration declaration in list.Effective)
        {
            Expand(declaration, output);
        }
    }

    /// <summary>Expands one declaration.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="output">The list that receives the assignments when the declaration is valid and supported.</param>
    public void Expand(CssDeclaration declaration, List<StyleDeclaration> output)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(output);
        _important = declaration.IsImportant;
        _produced.Clear();
        CssToken[] tokens = [.. declaration.Value];
        CssValueStatus status = ExpandCore(declaration.Name, tokens);
        if (status == CssValueStatus.Valid)
        {
            status = Validate();
        }

        if (_diagnostics.Report(declaration.Name, status))
        {
            output.AddRange(_produced);
        }
    }

    /// <summary>Creates the assignment of a longhand that holds tokens, for the presentational attributes of the UA style sheet.</summary>
    /// <param name="property">The property.</param>
    /// <param name="value">The tokens of the value.</param>
    /// <returns>The assignment, which is not important.</returns>
    public static StyleDeclaration Create(CssProperty property, params CssToken[] value)
    {
        return new StyleDeclaration(property, CssWideKeyword.None, value, false);
    }

    private static FrozenSet<string> BuildSupported()
    {
        var names = new HashSet<string>(DeclarationParser.DefaultSupportedProperties, StringComparer.Ordinal)
        {
            "background",
            "border-top-width",
            "border-right-width",
            "border-bottom-width",
            "border-left-width",
            "border-top-style",
            "border-right-style",
            "border-bottom-style",
            "border-left-style",
            "border-top-color",
            "border-right-color",
            "border-bottom-color",
            "border-left-color",
            "font",
            "list-style",
        };
        return names.ToFrozenSet(StringComparer.Ordinal);
    }

    private static bool IsOpening(CssTokenKind kind)
    {
        return kind is CssTokenKind.Function or CssTokenKind.LeftParenthesis or CssTokenKind.LeftBracket or CssTokenKind.LeftBrace;
    }

    private static bool IsClosing(CssTokenKind kind)
    {
        return kind is CssTokenKind.RightParenthesis or CssTokenKind.RightBracket or CssTokenKind.RightBrace;
    }

    // The component values of a value: each token, with a function or block taken whole; white space separates them and is dropped.
    private static List<(int Start, int End)> Split(CssToken[] tokens)
    {
        List<(int Start, int End)> result = [];
        int i = 0;
        while (i < tokens.Length)
        {
            if (tokens[i].Kind == CssTokenKind.Whitespace)
            {
                i++;
                continue;
            }

            int start = i;
            if (IsOpening(tokens[i].Kind))
            {
                int depth = 0;
                do
                {
                    if (IsOpening(tokens[i].Kind))
                    {
                        depth++;
                    }
                    else if (IsClosing(tokens[i].Kind))
                    {
                        depth--;
                    }

                    i++;
                }
                while (i < tokens.Length && depth > 0);
            }
            else
            {
                i++;
            }

            result.Add((start, i));
        }

        return result;
    }

    private static CssToken[] Slice(CssToken[] tokens, (int Start, int End) range)
    {
        return tokens[range.Start..range.End];
    }

    private static CssWideKeyword KeywordOf(CssToken token)
    {
        if (token.Kind != CssTokenKind.Ident)
        {
            return CssWideKeyword.None;
        }

        if (token.Value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Inherit;
        }

        if (token.Value.Equals("initial", StringComparison.OrdinalIgnoreCase))
        {
            return CssWideKeyword.Initial;
        }

        return token.Value.Equals("unset", StringComparison.OrdinalIgnoreCase) ? CssWideKeyword.Unset : CssWideKeyword.None;
    }

    private void Add(CssProperty property, CssToken[] value)
    {
        _produced.Add(new StyleDeclaration(property, CssWideKeyword.None, value, _important));
    }

    private void AddInitial(CssProperty property)
    {
        _produced.Add(new StyleDeclaration(property, CssWideKeyword.Initial, [], _important));
    }

    private void AddOrInitial(CssProperty property, CssToken[]? value)
    {
        if (value is null)
        {
            AddInitial(property);
        }
        else
        {
            Add(property, value);
        }
    }

    // Checks every value that the expansion produced against the probe context, so that a declaration with a value that the importer cannot use is dropped whole.
    private CssValueStatus Validate()
    {
        CssValueStatus worst = CssValueStatus.Valid;
        foreach (StyleDeclaration declaration in _produced)
        {
            if (declaration.Keyword != CssWideKeyword.None)
            {
                continue;
            }

            CssValueStatus status = StyleValues.Set(declaration.Property, declaration.Value, in _probe, _scratchInherited, _scratchBox);
            if (status == CssValueStatus.Invalid)
            {
                return status;
            }

            if (status == CssValueStatus.Unsupported)
            {
                worst = status;
            }
        }

        return worst;
    }

    private CssValueStatus ExpandCore(string name, CssToken[] tokens)
    {
        if (StyleValues.TrySingle(tokens, out CssToken single) && single.Kind == CssTokenKind.Ident)
        {
            if (single.Value.Equals("revert", StringComparison.OrdinalIgnoreCase) || single.Value.Equals("revert-layer", StringComparison.OrdinalIgnoreCase))
            {
                return CssValueStatus.Unsupported;
            }

            CssWideKeyword keyword = KeywordOf(single);
            if (keyword != CssWideKeyword.None)
            {
                return ExpandKeyword(name, keyword);
            }
        }

        switch (name)
        {
            case "margin":
                return ExpandBox(tokens, s_margin);
            case "padding":
                return ExpandBox(tokens, s_padding);
            case "border-width":
                return ExpandBox(tokens, s_borderWidths);
            case "border-style":
                return ExpandBox(tokens, s_borderStyles);
            case "border-color":
                return ExpandBox(tokens, s_borderColors);
            case "border":
                return ExpandBorder(tokens, [BoxSide.Top, BoxSide.Right, BoxSide.Bottom, BoxSide.Left]);
            case "border-top":
                return ExpandBorder(tokens, [BoxSide.Top]);
            case "border-right":
                return ExpandBorder(tokens, [BoxSide.Right]);
            case "border-bottom":
                return ExpandBorder(tokens, [BoxSide.Bottom]);
            case "border-left":
                return ExpandBorder(tokens, [BoxSide.Left]);
            case "font":
                return ExpandFont(tokens);
            case "font-variant":
                return ExpandFontVariant(tokens);
            case "list-style":
                return ExpandListStyle(tokens);
            case "text-decoration":
                return ExpandTextDecoration(tokens);
            case "background":
                return ExpandBackground(tokens);
            default:
                if (s_longhands.TryGetValue(name, out CssProperty property))
                {
                    Add(property, tokens);
                    return CssValueStatus.Valid;
                }

                return CssValueStatus.Unsupported;
        }
    }

    private CssValueStatus ExpandKeyword(string name, CssWideKeyword keyword)
    {
        if (s_shorthands.TryGetValue(name, out CssProperty[]? longhands))
        {
            foreach (CssProperty property in longhands)
            {
                _produced.Add(new StyleDeclaration(property, keyword, [], _important));
            }

            return CssValueStatus.Valid;
        }

        if (s_longhands.TryGetValue(name, out CssProperty single))
        {
            _produced.Add(new StyleDeclaration(single, keyword, [], _important));
            return CssValueStatus.Valid;
        }

        return CssValueStatus.Unsupported;
    }

    // margin, padding, border-width, border-style and border-color: one to four values for top, right, bottom and left (CSS Box Model Level 3, section 4).
    private CssValueStatus ExpandBox(CssToken[] tokens, CssProperty[] properties)
    {
        List<(int Start, int End)> components = Split(tokens);
        if (components.Count is 0 or > 4)
        {
            return CssValueStatus.Invalid;
        }

        int[] map = components.Count switch
        {
            1 => [0, 0, 0, 0],
            2 => [0, 1, 0, 1],
            3 => [0, 1, 2, 1],
            _ => [0, 1, 2, 3],
        };
        for (int i = 0; i < 4; i++)
        {
            Add(properties[i], Slice(tokens, components[map[i]]));
        }

        return CssValueStatus.Valid;
    }

    // border and border-<side>: a width, a style and a color in any order, each at most once; what is missing is initial.
    private CssValueStatus ExpandBorder(CssToken[] tokens, BoxSide[] sides)
    {
        List<(int Start, int End)> components = Split(tokens);
        if (components.Count is 0 or > 3)
        {
            return CssValueStatus.Invalid;
        }

        CssToken[]? width = null;
        CssToken[]? style = null;
        CssToken[]? color = null;
        foreach ((int Start, int End) component in components)
        {
            CssToken[] part = Slice(tokens, component);
            ref CssToken[]? target = ref color;
            if (part.Length == 1)
            {
                CssToken token = part[0];
                if (token.Kind == CssTokenKind.Ident)
                {
                    if (token.Value.Equals("thin", StringComparison.OrdinalIgnoreCase) || token.Value.Equals("medium", StringComparison.OrdinalIgnoreCase) || token.Value.Equals("thick", StringComparison.OrdinalIgnoreCase))
                    {
                        target = ref width;
                    }
                    else if (IsBorderStyleKeyword(token.Value))
                    {
                        target = ref style;
                    }
                }
                else if (token.Kind is CssTokenKind.Dimension or CssTokenKind.Number or CssTokenKind.Percentage)
                {
                    target = ref width;
                }
            }

            if (target is not null)
            {
                return CssValueStatus.Invalid;
            }

            target = part;
        }

        foreach (BoxSide side in sides)
        {
            AddOrInitial(s_borderWidths[(int)side], width);
            AddOrInitial(s_borderStyles[(int)side], style);
            AddOrInitial(s_borderColors[(int)side], color);
        }

        return CssValueStatus.Valid;
    }

    private static bool IsBorderStyleKeyword(string value)
    {
        return value.Equals("none", StringComparison.OrdinalIgnoreCase)
            || value.Equals("hidden", StringComparison.OrdinalIgnoreCase)
            || value.Equals("dotted", StringComparison.OrdinalIgnoreCase)
            || value.Equals("dashed", StringComparison.OrdinalIgnoreCase)
            || value.Equals("solid", StringComparison.OrdinalIgnoreCase)
            || value.Equals("double", StringComparison.OrdinalIgnoreCase)
            || value.Equals("groove", StringComparison.OrdinalIgnoreCase)
            || value.Equals("ridge", StringComparison.OrdinalIgnoreCase)
            || value.Equals("inset", StringComparison.OrdinalIgnoreCase)
            || value.Equals("outset", StringComparison.OrdinalIgnoreCase);
    }

    // font: [ <style> || <variant> || <weight> || <stretch> ]? <size> [ / <line-height> ]? <family> (CSS Fonts Level 4, section 3.7).
    private CssValueStatus ExpandFont(CssToken[] tokens)
    {
        List<(int Start, int End)> components = Split(tokens);
        if (components.Count == 0)
        {
            return CssValueStatus.Invalid;
        }

        if (components.Count == 1 && tokens[components[0].Start].Kind == CssTokenKind.Ident && s_systemFonts.Contains(tokens[components[0].Start].Value))
        {
            return CssValueStatus.Unsupported;
        }

        CssToken[]? style = null;
        CssToken[]? caps = null;
        CssToken[]? weight = null;
        int index = 0;
        while (index < components.Count)
        {
            (int start, int end) = components[index];
            if (end - start != 1)
            {
                break;
            }

            CssToken token = tokens[start];
            if (token.Kind == CssTokenKind.Number && token.Number is >= 1 and <= 1000)
            {
                weight = [token];
            }
            else if (token.Kind != CssTokenKind.Ident)
            {
                break;
            }
            else if (token.Value.Equals("normal", StringComparison.OrdinalIgnoreCase) || s_fontStretchKeywords.Contains(token.Value))
            {
                // normal sets nothing here, and font-stretch is not a property of the importer.
            }
            else if (token.Value.Equals("italic", StringComparison.OrdinalIgnoreCase))
            {
                style = [token];
            }
            else if (token.Value.Equals("oblique", StringComparison.OrdinalIgnoreCase))
            {
                style = [token];
                if (index + 1 < components.Count && components[index + 1].End - components[index + 1].Start == 1 && tokens[components[index + 1].Start].Kind == CssTokenKind.Dimension)
                {
                    style = [token, tokens[components[index + 1].Start]];
                    index++;
                }
            }
            else if (token.Value.Equals("small-caps", StringComparison.OrdinalIgnoreCase))
            {
                caps = [token];
            }
            else if (token.Value.Equals("bold", StringComparison.OrdinalIgnoreCase) || token.Value.Equals("bolder", StringComparison.OrdinalIgnoreCase) || token.Value.Equals("lighter", StringComparison.OrdinalIgnoreCase))
            {
                weight = [token];
            }
            else
            {
                break;
            }

            index++;
        }

        if (index >= components.Count)
        {
            return CssValueStatus.Invalid;
        }

        CssToken[] size = Slice(tokens, components[index]);
        index++;
        CssToken[]? lineHeight = null;
        if (index < components.Count && components[index].End - components[index].Start == 1 && tokens[components[index].Start].IsDelimiter('/'))
        {
            index++;
            if (index >= components.Count)
            {
                return CssValueStatus.Invalid;
            }

            lineHeight = Slice(tokens, components[index]);
            index++;
        }

        if (index >= components.Count)
        {
            return CssValueStatus.Invalid;
        }

        CssToken[] family = tokens[components[index].Start..];
        AddOrInitial(CssProperty.FontStyle, style);
        AddOrInitial(CssProperty.FontVariantCaps, caps);
        AddOrInitial(CssProperty.FontWeight, weight);
        Add(CssProperty.FontSize, size);
        AddOrInitial(CssProperty.LineHeight, lineHeight);
        Add(CssProperty.FontFamily, family);
        return CssValueStatus.Valid;
    }

    // font-variant sets font-variant-caps and, in CSS, the other font-variant-* longhands, which the importer does not model; any other keyword is read and ignored.
    private CssValueStatus ExpandFontVariant(CssToken[] tokens)
    {
        CssToken? caps = null;
        bool any = false;
        foreach (CssToken token in tokens)
        {
            if (token.Kind == CssTokenKind.Whitespace)
            {
                continue;
            }

            if (token.Kind != CssTokenKind.Ident)
            {
                return token.Kind == CssTokenKind.Function ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
            }

            any = true;
            if (StyleValues.IsCapsKeyword(token.Value) && !token.Value.Equals("normal", StringComparison.OrdinalIgnoreCase))
            {
                caps = token;
            }
        }

        if (!any)
        {
            return CssValueStatus.Invalid;
        }

        Add(CssProperty.FontVariantCaps, [caps ?? new CssToken(CssTokenKind.Ident, "normal")]);
        return CssValueStatus.Valid;
    }

    // list-style: a type, a position and an image in any order; only the type is modelled.
    private CssValueStatus ExpandListStyle(CssToken[] tokens)
    {
        List<(int Start, int End)> components = Split(tokens);
        if (components.Count is 0 or > 3)
        {
            return CssValueStatus.Invalid;
        }

        CssToken? type = null;
        bool none = false;
        bool image = false;
        foreach ((int Start, int End) component in components)
        {
            CssToken token = tokens[component.Start];
            if (token.Kind == CssTokenKind.Ident && component.End - component.Start == 1)
            {
                if (token.Value.Equals("inside", StringComparison.OrdinalIgnoreCase) || token.Value.Equals("outside", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (token.Value.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    none = true;
                    continue;
                }

                if (type is not null)
                {
                    return CssValueStatus.Invalid;
                }

                type = token;
            }
            else if (token.Kind is CssTokenKind.Url or CssTokenKind.Function)
            {
                image = true;
            }
            else
            {
                return token.Kind == CssTokenKind.String ? CssValueStatus.Unsupported : CssValueStatus.Invalid;
            }
        }

        if (image)
        {
            _ = _diagnostics.Report("list-style-image", CssValueStatus.Unsupported);
        }

        if (type is CssToken named)
        {
            Add(CssProperty.ListStyleType, [named]);
        }
        else if (none)
        {
            Add(CssProperty.ListStyleType, [new CssToken(CssTokenKind.Ident, "none")]);
        }
        else
        {
            AddInitial(CssProperty.ListStyleType);
        }

        return CssValueStatus.Valid;
    }

    // text-decoration: <line> || <style> || <color> || <thickness>.
    private CssValueStatus ExpandTextDecoration(CssToken[] tokens)
    {
        List<(int Start, int End)> components = Split(tokens);
        if (components.Count == 0)
        {
            return CssValueStatus.Invalid;
        }

        List<CssToken> line = [];
        CssToken[]? style = null;
        CssToken[]? thickness = null;
        bool color = false;
        foreach ((int Start, int End) component in components)
        {
            CssToken[] part = Slice(tokens, component);
            CssToken token = part[0];
            if (part.Length == 1 && token.Kind == CssTokenKind.Ident)
            {
                string value = token.Value;
                if (value.Equals("none", StringComparison.OrdinalIgnoreCase) || value.Equals("underline", StringComparison.OrdinalIgnoreCase) || value.Equals("overline", StringComparison.OrdinalIgnoreCase)
                    || value.Equals("line-through", StringComparison.OrdinalIgnoreCase) || value.Equals("blink", StringComparison.OrdinalIgnoreCase))
                {
                    if (line.Count > 0)
                    {
                        line.Add(new CssToken(CssTokenKind.Whitespace));
                    }

                    line.Add(token);
                    continue;
                }

                if (value.Equals("solid", StringComparison.OrdinalIgnoreCase) || value.Equals("double", StringComparison.OrdinalIgnoreCase) || value.Equals("dotted", StringComparison.OrdinalIgnoreCase)
                    || value.Equals("dashed", StringComparison.OrdinalIgnoreCase) || value.Equals("wavy", StringComparison.OrdinalIgnoreCase))
                {
                    if (style is not null)
                    {
                        return CssValueStatus.Invalid;
                    }

                    style = part;
                    continue;
                }

                if (value.Equals("auto", StringComparison.OrdinalIgnoreCase) || value.Equals("from-font", StringComparison.OrdinalIgnoreCase))
                {
                    if (thickness is not null)
                    {
                        return CssValueStatus.Invalid;
                    }

                    thickness = part;
                    continue;
                }
            }
            else if (part.Length == 1 && token.Kind is CssTokenKind.Dimension or CssTokenKind.Number or CssTokenKind.Percentage)
            {
                if (thickness is not null)
                {
                    return CssValueStatus.Invalid;
                }

                thickness = part;
                continue;
            }

            CssValueStatus status = CssColors.TryParse(part, out _);
            if (status != CssValueStatus.Valid || color)
            {
                return status == CssValueStatus.Unsupported ? status : CssValueStatus.Invalid;
            }

            color = true;
        }

        if (color)
        {
            _ = _diagnostics.Report("text-decoration-color", CssValueStatus.Unsupported);
        }

        AddOrInitial(CssProperty.TextDecorationLine, line.Count == 0 ? null : [.. line]);
        AddOrInitial(CssProperty.TextDecorationStyle, style);
        AddOrInitial(CssProperty.TextDecorationThickness, thickness);
        return CssValueStatus.Valid;
    }

    // background: only the color is modelled; images are reported, the other layers' keywords, lengths and percentages are read and ignored.
    private CssValueStatus ExpandBackground(CssToken[] tokens)
    {
        List<(int Start, int End)> components = Split(tokens);
        if (components.Count == 0)
        {
            return CssValueStatus.Invalid;
        }

        CssToken[]? color = null;
        bool image = false;
        foreach ((int Start, int End) component in components)
        {
            CssToken[] part = Slice(tokens, component);
            CssToken token = part[0];
            CssValueStatus status = CssColors.TryParse(part, out _);
            if (status == CssValueStatus.Valid)
            {
                if (color is not null)
                {
                    return CssValueStatus.Invalid;
                }

                color = part;
                continue;
            }

            if (status == CssValueStatus.Unsupported && token.Kind == CssTokenKind.Function && !IsImageFunction(token.Value))
            {
                return CssValueStatus.Unsupported;
            }

            if (token.Kind is CssTokenKind.Url || (token.Kind == CssTokenKind.Function && IsImageFunction(token.Value)))
            {
                image = true;
            }
            else if (part.Length == 1 && (token.Kind is CssTokenKind.Dimension or CssTokenKind.Number or CssTokenKind.Percentage || token.IsDelimiter('/') || (token.Kind == CssTokenKind.Ident && s_backgroundKeywords.Contains(token.Value))))
            {
                // A position, size, repeat, attachment or box: not modelled.
            }
            else
            {
                return CssValueStatus.Invalid;
            }
        }

        if (image)
        {
            _ = _diagnostics.Report("background-image", CssValueStatus.Unsupported);
        }

        AddOrInitial(CssProperty.BackgroundColor, color);
        return CssValueStatus.Valid;
    }

    private static bool IsImageFunction(string name)
    {
        return name.EndsWith("gradient", StringComparison.OrdinalIgnoreCase) || name.Equals("url", StringComparison.OrdinalIgnoreCase) || name.Equals("image", StringComparison.OrdinalIgnoreCase)
            || name.Equals("image-set", StringComparison.OrdinalIgnoreCase) || name.Equals("-webkit-image-set", StringComparison.OrdinalIgnoreCase) || name.Equals("cross-fade", StringComparison.OrdinalIgnoreCase);
    }
}
