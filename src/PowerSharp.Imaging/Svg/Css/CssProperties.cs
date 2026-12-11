// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Imaging.Svg.Css;

/// <summary>
/// The properties that the SVG cascade knows (spec 14 section 6.9.2): the properties of the SVG 1.1 property index (appendix N) and the
/// SVG 2 input properties of section 6.9.12. The shorthands <c>font</c> and <c>marker</c> are not members: they expand into their
/// longhands when a declaration is read.
/// </summary>
internal enum CssProperty : byte
{
    /// <summary><c>alignment-baseline</c>.</summary>
    AlignmentBaseline,

    /// <summary><c>baseline-shift</c>.</summary>
    BaselineShift,

    /// <summary><c>clip</c>.</summary>
    Clip,

    /// <summary><c>clip-path</c>.</summary>
    ClipPath,

    /// <summary><c>clip-rule</c>.</summary>
    ClipRule,

    /// <summary><c>color</c>.</summary>
    Color,

    /// <summary><c>color-interpolation</c>.</summary>
    ColorInterpolation,

    /// <summary><c>color-interpolation-filters</c>.</summary>
    ColorInterpolationFilters,

    /// <summary><c>color-profile</c>.</summary>
    ColorProfile,

    /// <summary><c>color-rendering</c>.</summary>
    ColorRendering,

    /// <summary><c>cursor</c>.</summary>
    Cursor,

    /// <summary><c>direction</c>.</summary>
    Direction,

    /// <summary><c>display</c>.</summary>
    Display,

    /// <summary><c>dominant-baseline</c>.</summary>
    DominantBaseline,

    /// <summary><c>enable-background</c>.</summary>
    EnableBackground,

    /// <summary><c>fill</c>.</summary>
    Fill,

    /// <summary><c>fill-opacity</c>.</summary>
    FillOpacity,

    /// <summary><c>fill-rule</c>.</summary>
    FillRule,

    /// <summary><c>filter</c>.</summary>
    Filter,

    /// <summary><c>flood-color</c>.</summary>
    FloodColor,

    /// <summary><c>flood-opacity</c>.</summary>
    FloodOpacity,

    /// <summary><c>font-family</c>.</summary>
    FontFamily,

    /// <summary><c>font-size</c>.</summary>
    FontSize,

    /// <summary><c>font-size-adjust</c>.</summary>
    FontSizeAdjust,

    /// <summary><c>font-stretch</c>.</summary>
    FontStretch,

    /// <summary><c>font-style</c>.</summary>
    FontStyle,

    /// <summary><c>font-variant</c>.</summary>
    FontVariant,

    /// <summary><c>font-weight</c>.</summary>
    FontWeight,

    /// <summary><c>glyph-orientation-horizontal</c>.</summary>
    GlyphOrientationHorizontal,

    /// <summary><c>glyph-orientation-vertical</c>.</summary>
    GlyphOrientationVertical,

    /// <summary><c>image-rendering</c>.</summary>
    ImageRendering,

    /// <summary><c>isolation</c> (Compositing and Blending; a CSS property, not a presentation attribute).</summary>
    Isolation,

    /// <summary><c>kerning</c>.</summary>
    Kerning,

    /// <summary><c>letter-spacing</c>.</summary>
    LetterSpacing,

    /// <summary><c>lighting-color</c>.</summary>
    LightingColor,

    /// <summary><c>marker-end</c>.</summary>
    MarkerEnd,

    /// <summary><c>marker-mid</c>.</summary>
    MarkerMid,

    /// <summary><c>marker-start</c>.</summary>
    MarkerStart,

    /// <summary><c>mask</c>.</summary>
    Mask,

    /// <summary><c>mask-type</c> (SVG 2).</summary>
    MaskType,

    /// <summary><c>mix-blend-mode</c> (Compositing and Blending; a CSS property, not a presentation attribute).</summary>
    MixBlendMode,

    /// <summary><c>opacity</c>.</summary>
    Opacity,

    /// <summary><c>overflow</c>.</summary>
    Overflow,

    /// <summary><c>paint-order</c> (SVG 2).</summary>
    PaintOrder,

    /// <summary><c>pointer-events</c>.</summary>
    PointerEvents,

    /// <summary><c>shape-rendering</c>.</summary>
    ShapeRendering,

    /// <summary><c>stop-color</c>.</summary>
    StopColor,

    /// <summary><c>stop-opacity</c>.</summary>
    StopOpacity,

    /// <summary><c>stroke</c>.</summary>
    Stroke,

    /// <summary><c>stroke-dasharray</c>.</summary>
    StrokeDasharray,

    /// <summary><c>stroke-dashoffset</c>.</summary>
    StrokeDashoffset,

    /// <summary><c>stroke-linecap</c>.</summary>
    StrokeLinecap,

    /// <summary><c>stroke-linejoin</c>.</summary>
    StrokeLinejoin,

    /// <summary><c>stroke-miterlimit</c>.</summary>
    StrokeMiterlimit,

    /// <summary><c>stroke-opacity</c>.</summary>
    StrokeOpacity,

    /// <summary><c>stroke-width</c>.</summary>
    StrokeWidth,

    /// <summary><c>text-anchor</c>.</summary>
    TextAnchor,

    /// <summary><c>text-decoration</c>.</summary>
    TextDecoration,

    /// <summary><c>text-rendering</c>.</summary>
    TextRendering,

    /// <summary><c>transform-origin</c> (SVG 2).</summary>
    TransformOrigin,

    /// <summary><c>unicode-bidi</c>.</summary>
    UnicodeBidi,

    /// <summary><c>vector-effect</c> (SVG 2).</summary>
    VectorEffect,

    /// <summary><c>visibility</c>.</summary>
    Visibility,

    /// <summary><c>word-spacing</c>.</summary>
    WordSpacing,

    /// <summary><c>writing-mode</c>.</summary>
    WritingMode,
}

/// <summary>
/// The table of <see cref="CssProperty"/>: names, inheritance per the SVG 1.1 property index, initial values, which properties are
/// presentation attributes, and the check of a declared value (spec 14 section 6.9.2, FR-IMG-503).
/// </summary>
/// <remarks>
/// <para>
/// Values are kept as text, normalized by <see cref="CssReader"/>: whitespace collapsed, comments removed, escapes resolved.
/// A value that is invalid for its property is dropped when it is read, as CSS requires, so that a declaration of lower precedence
/// applies instead. The check is exact for the properties whose grammar is a set of keywords, for colours (<see cref="CssColor"/>) and
/// for paints (<see cref="CssPaint"/>); for the others (lengths, numbers, lists, references) any non-empty value is kept and the stage
/// that uses the property parses it. Keyword values are stored in ASCII lowercase, and so are the keyword initial values.
/// </para>
/// <para>
/// Initial values follow SVG 1.1 appendix N; where it says "depends on user agent", <c>color</c> is <c>black</c> and <c>font-family</c>
/// is <c>serif</c>. <c>font-size</c> is <c>medium</c>, which unit resolution maps to a length. The SVG 2 properties take the initial
/// values of their specifications; <c>transform-origin</c> takes <c>0 0</c>, the value of the SVG 2 user-agent style sheet for SVG
/// elements.
/// </para>
/// </remarks>
internal static class CssProperties
{
    /// <summary>The number of <see cref="CssProperty"/> members.</summary>
    internal const int Count = (int)CssProperty.WritingMode + 1;

    private static readonly PropertyInfo[] s_table = CreateTable();
    private static readonly Dictionary<string, CssProperty> s_byName = CreateIndex();

    /// <summary>Gets the CSS name of a property.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The name, for example <c>stroke-width</c>.</returns>
    internal static string GetName(CssProperty property)
    {
        return s_table[(int)property].Name;
    }

    /// <summary>Looks up a property by its CSS name, ignoring ASCII case.</summary>
    /// <param name="name">The name.</param>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> for a known longhand.</returns>
    internal static bool TryGetProperty(string name, out CssProperty property)
    {
        return s_byName.TryGetValue(name, out property);
    }

    /// <summary>Looks up a presentation attribute by its attribute name, which is case-sensitive as XML names are.</summary>
    /// <param name="attributeName">The attribute name.</param>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> when the attribute is a presentation attribute.</returns>
    internal static bool TryGetPresentationAttribute(string attributeName, out CssProperty property)
    {
        if (s_byName.TryGetValue(attributeName, out property))
        {
            PropertyInfo info = s_table[(int)property];
            return info.IsPresentationAttribute && string.Equals(info.Name, attributeName, StringComparison.Ordinal);
        }

        return false;
    }

    /// <summary>Tells whether a property is inherited (SVG 1.1 property index, column "Inh.").</summary>
    /// <param name="property">The property.</param>
    /// <returns><see langword="true"/> for an inherited property.</returns>
    internal static bool IsInherited(CssProperty property)
    {
        return s_table[(int)property].Inherited;
    }

    /// <summary>Gets the initial value of a property.</summary>
    /// <param name="property">The property.</param>
    /// <returns>The value as text.</returns>
    internal static string GetInitialValue(CssProperty property)
    {
        return s_table[(int)property].Initial;
    }

    /// <summary>
    /// Checks a value for a property and normalizes it: keywords to ASCII lowercase, the CSS-wide keywords <c>inherit</c>,
    /// <c>initial</c> and <c>unset</c> to lowercase.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="value">The value, already normalized by the declaration reader and not empty.</param>
    /// <param name="normalized">The value to store.</param>
    /// <returns><see langword="true"/> when the value is valid for the property.</returns>
    internal static bool TryNormalize(CssProperty property, string value, out string normalized)
    {
        if (TryGetWideKeyword(value, out string? keyword))
        {
            normalized = keyword;
            return true;
        }

        PropertyInfo info = s_table[(int)property];
        normalized = value;
        switch (info.Kind)
        {
            case ValueKind.Color:
                return CssColor.TryParse(value, out _);
            case ValueKind.Paint:
                return CssPaint.TryParse(value, out _);
            case ValueKind.Keyword:
                string lower = CssKeywords.ToAsciiLowerCase(value);
                if (Array.IndexOf(info.Keywords!, lower) < 0)
                {
                    return false;
                }

                normalized = lower;
                return true;
            case ValueKind.PaintOrder:
                return TryNormalizePaintOrder(value, out normalized);
            default:
                return value.Length > 0;
        }
    }

    /// <summary>Recognizes the CSS-wide keywords of CSS Cascade 4 that the cascade supports: <c>inherit</c>, <c>initial</c> and <c>unset</c>.</summary>
    /// <param name="value">The value.</param>
    /// <param name="keyword">The keyword in lowercase.</param>
    /// <returns><see langword="true"/> for a CSS-wide keyword.</returns>
    internal static bool TryGetWideKeyword(string value, out string keyword)
    {
        foreach (string candidate in (ReadOnlySpan<string>)[CssKeywords.Inherit, CssKeywords.Initial, CssKeywords.Unset])
        {
            if (string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase))
            {
                keyword = candidate;
                return true;
            }
        }

        keyword = string.Empty;
        return false;
    }

    private static bool TryNormalizePaintOrder(string value, out string normalized)
    {
        // SVG 2 section 13.6: normal | [ fill || stroke || markers ].
        normalized = CssKeywords.ToAsciiLowerCase(value);
        if (normalized == "normal")
        {
            return true;
        }

        string[] parts = normalized.Split(' ');
        if (parts.Length > 3)
        {
            return false;
        }

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] is not ("fill" or "stroke" or "markers") || Array.IndexOf(parts, parts[i]) != i)
            {
                return false;
            }
        }

        return true;
    }

    private static Dictionary<string, CssProperty> CreateIndex()
    {
        var index = new Dictionary<string, CssProperty>(Count, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Count; i++)
        {
            index.Add(s_table[i].Name, (CssProperty)i);
        }

        return index;
    }

    private static PropertyInfo[] CreateTable()
    {
        string[] renderingHint = ["auto", "optimizespeed", "optimizequality"];
        var table = new PropertyInfo[Count];
        Add(CssProperty.AlignmentBaseline, "alignment-baseline", false, "auto");
        Add(CssProperty.BaselineShift, "baseline-shift", false, "baseline");
        Add(CssProperty.Clip, "clip", false, "auto");
        Add(CssProperty.ClipPath, "clip-path", false, "none");
        Add(CssProperty.ClipRule, "clip-rule", true, "nonzero", keywords: ["nonzero", "evenodd"]);
        Add(CssProperty.Color, "color", true, "black", ValueKind.Color);
        Add(CssProperty.ColorInterpolation, "color-interpolation", true, "srgb", keywords: ["auto", "srgb", "linearrgb"]);
        Add(CssProperty.ColorInterpolationFilters, "color-interpolation-filters", true, "linearrgb", keywords: ["auto", "srgb", "linearrgb"]);
        Add(CssProperty.ColorProfile, "color-profile", true, "auto");
        Add(CssProperty.ColorRendering, "color-rendering", true, "auto", keywords: renderingHint);
        Add(CssProperty.Cursor, "cursor", true, "auto");
        Add(CssProperty.Direction, "direction", true, "ltr", keywords: ["ltr", "rtl"]);
        Add(CssProperty.Display, "display", false, "inline");
        Add(CssProperty.DominantBaseline, "dominant-baseline", false, "auto");
        Add(CssProperty.EnableBackground, "enable-background", false, "accumulate");
        Add(CssProperty.Fill, "fill", true, "black", ValueKind.Paint);
        Add(CssProperty.FillOpacity, "fill-opacity", true, "1");
        Add(CssProperty.FillRule, "fill-rule", true, "nonzero", keywords: ["nonzero", "evenodd"]);
        Add(CssProperty.Filter, "filter", false, "none");
        Add(CssProperty.FloodColor, "flood-color", false, "black", ValueKind.Color);
        Add(CssProperty.FloodOpacity, "flood-opacity", false, "1");
        Add(CssProperty.FontFamily, "font-family", true, "serif");
        Add(CssProperty.FontSize, "font-size", true, "medium");
        Add(CssProperty.FontSizeAdjust, "font-size-adjust", true, "none");
        Add(CssProperty.FontStretch, "font-stretch", true, "normal");
        Add(CssProperty.FontStyle, "font-style", true, "normal", keywords: ["normal", "italic", "oblique"]);
        Add(CssProperty.FontVariant, "font-variant", true, "normal");
        Add(CssProperty.FontWeight, "font-weight", true, "normal");
        Add(CssProperty.GlyphOrientationHorizontal, "glyph-orientation-horizontal", true, "0deg");
        Add(CssProperty.GlyphOrientationVertical, "glyph-orientation-vertical", true, "auto");
        Add(CssProperty.ImageRendering, "image-rendering", true, "auto", keywords: ["auto", "optimizespeed", "optimizequality", "smooth", "high-quality", "crisp-edges", "pixelated"]);
        Add(CssProperty.Isolation, "isolation", false, "auto", keywords: ["auto", "isolate"], presentation: false);
        Add(CssProperty.Kerning, "kerning", true, "auto");
        Add(CssProperty.LetterSpacing, "letter-spacing", true, "normal");
        Add(CssProperty.LightingColor, "lighting-color", false, "white", ValueKind.Color);
        Add(CssProperty.MarkerEnd, "marker-end", true, "none");
        Add(CssProperty.MarkerMid, "marker-mid", true, "none");
        Add(CssProperty.MarkerStart, "marker-start", true, "none");
        Add(CssProperty.Mask, "mask", false, "none");
        Add(CssProperty.MaskType, "mask-type", false, "luminance", keywords: ["luminance", "alpha"]);
        Add(
            CssProperty.MixBlendMode,
            "mix-blend-mode",
            false,
            "normal",
            keywords: ["normal", "multiply", "screen", "overlay", "darken", "lighten", "color-dodge", "color-burn", "hard-light", "soft-light", "difference", "exclusion", "hue", "saturation", "color", "luminosity"],
            presentation: false);
        Add(CssProperty.Opacity, "opacity", false, "1");
        Add(CssProperty.Overflow, "overflow", false, "visible", keywords: ["visible", "hidden", "scroll", "auto", "clip"]);
        Add(CssProperty.PaintOrder, "paint-order", true, "normal", ValueKind.PaintOrder);
        Add(CssProperty.PointerEvents, "pointer-events", true, "visiblepainted");
        Add(CssProperty.ShapeRendering, "shape-rendering", true, "auto", keywords: ["auto", "optimizespeed", "crispedges", "geometricprecision"]);
        Add(CssProperty.StopColor, "stop-color", false, "black", ValueKind.Color);
        Add(CssProperty.StopOpacity, "stop-opacity", false, "1");
        Add(CssProperty.Stroke, "stroke", true, "none", ValueKind.Paint);
        Add(CssProperty.StrokeDasharray, "stroke-dasharray", true, "none");
        Add(CssProperty.StrokeDashoffset, "stroke-dashoffset", true, "0");
        Add(CssProperty.StrokeLinecap, "stroke-linecap", true, "butt", keywords: ["butt", "round", "square"]);
        Add(CssProperty.StrokeLinejoin, "stroke-linejoin", true, "miter", keywords: ["miter", "round", "bevel"]);
        Add(CssProperty.StrokeMiterlimit, "stroke-miterlimit", true, "4");
        Add(CssProperty.StrokeOpacity, "stroke-opacity", true, "1");
        Add(CssProperty.StrokeWidth, "stroke-width", true, "1");
        Add(CssProperty.TextAnchor, "text-anchor", true, "start", keywords: ["start", "middle", "end"]);
        Add(CssProperty.TextDecoration, "text-decoration", false, "none");
        Add(CssProperty.TextRendering, "text-rendering", true, "auto", keywords: ["auto", "optimizespeed", "optimizelegibility", "geometricprecision"]);
        Add(CssProperty.TransformOrigin, "transform-origin", false, "0 0");
        Add(CssProperty.UnicodeBidi, "unicode-bidi", false, "normal");
        Add(CssProperty.VectorEffect, "vector-effect", false, "none", keywords: ["none", "non-scaling-stroke"]);
        Add(CssProperty.Visibility, "visibility", true, "visible", keywords: ["visible", "hidden", "collapse"]);
        Add(CssProperty.WordSpacing, "word-spacing", true, "normal");
        Add(CssProperty.WritingMode, "writing-mode", true, "lr-tb");
        return table;

        void Add(CssProperty property, string name, bool inherited, string initial, ValueKind kind = ValueKind.Any, string[]? keywords = null, bool presentation = true)
        {
            table[(int)property] = new PropertyInfo(name, inherited, initial, keywords is null ? kind : ValueKind.Keyword, keywords, presentation);
        }
    }

    private enum ValueKind
    {
        Any,
        Keyword,
        Color,
        Paint,
        PaintOrder,
    }

    private sealed record PropertyInfo(string Name, bool Inherited, string Initial, ValueKind Kind, string[]? Keywords, bool IsPresentationAttribute);
}

/// <summary>The CSS-wide keywords as the cascade stores them.</summary>
internal static class CssKeywords
{
    /// <summary><c>inherit</c>: the parent's computed value.</summary>
    internal const string Inherit = "inherit";

    /// <summary><c>initial</c>: the initial value (P2 in spec 14 section 6.9.2).</summary>
    internal const string Initial = "initial";

    /// <summary><c>unset</c> (CSS Cascade 4): <c>inherit</c> for an inherited property, <c>initial</c> otherwise.</summary>
    internal const string Unset = "unset";

    /// <summary>Lowercases the ASCII letters of a string and leaves every other character alone, as CSS keyword matching requires.</summary>
    /// <param name="value">The string.</param>
    /// <returns>The string with A to Z replaced by a to z; the same instance when it has no uppercase ASCII letter.</returns>
    internal static string ToAsciiLowerCase(string value)
    {
        if (value.AsSpan().IndexOfAnyInRange('A', 'Z') < 0)
        {
            return value;
        }

        return string.Create(value.Length, value, static (span, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                span[i] = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
            }
        });
    }
}
