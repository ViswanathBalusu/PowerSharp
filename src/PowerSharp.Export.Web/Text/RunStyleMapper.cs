// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Export.Web.Text;

// What a run shows of its properties at a scope. A property that the scope does not declare is null.
internal sealed record RunValues
{
    public string? Family { get; init; }

    public double? Size { get; init; }

    public bool? Bold { get; init; }

    public bool? Italic { get; init; }

    public TextUnderline? Underline { get; init; }

    public TextStrike? Strike { get; init; }

    public string? Color { get; init; }

    public string? Highlight { get; init; }

    public double? Baseline { get; init; }

    public TextCaps? Caps { get; init; }

    public double? Spacing { get; init; }

    public string? Language { get; init; }

    public bool IsRightToLeft { get; init; }

    public Hyperlink? Link { get; init; }
}

// FR-WEB-132.
internal static class RunStyleMapper
{
    private enum Script
    {
        Latin,
        EastAsian,
        Complex,
    }

    public static RunValues Effective(EffectiveRunProperties values, string text, IColorContext colors)
    {
        ResolvedTextFont font = GetScript(text) switch
        {
            Script.EastAsian => values.EastAsian,
            Script.Complex => values.ComplexScript,
            _ => values.Latin,
        };
        return new RunValues
        {
            Family = font.Typeface.Length == 0 ? values.Latin.Typeface : font.Typeface,
            Size = values.Size.ToPoints(),
            Bold = values.Bold,
            Italic = values.Italic,
            Underline = values.Underline,
            Strike = values.Strike,
            Color = GetColor(values.Fill, colors),
            Highlight = values.Highlight is { } highlight ? Css(highlight, colors) : null,
            Baseline = values.Baseline.ToFraction(),
            Caps = values.Caps,
            Spacing = values.Spacing.ToPoints(),
            Language = values.Language,
            IsRightToLeft = values.RightToLeft,
            Link = values.ClickHyperlink,
        };
    }

    // The nearest declaration wins.
    public static RunValues Declared(IReadOnlyList<RunProperties> chain, string text, IColorContext colors, FontScheme? theme)
    {
        Script script = GetScript(text);
        TextFont? font = First(chain, properties => script switch
        {
            Script.EastAsian => properties.EastAsian,
            Script.Complex => properties.ComplexScript,
            _ => properties.Latin,
        }) ?? First(chain, static properties => properties.Latin);
        return new RunValues
        {
            Family = font is null ? null : GetFamily(font.Typeface, theme),
            Size = First(chain, static properties => properties.Size)?.ToPoints(),
            Bold = First(chain, static properties => properties.Bold),
            Italic = First(chain, static properties => properties.Italic),
            Underline = First(chain, static properties => properties.Underline),
            Strike = First(chain, static properties => properties.Strike),
            Color = First(chain, static properties => properties.Fill) is { } fill ? GetColor(fill, colors) : null,
            Highlight = First(chain, static properties => properties.Highlight) is { } highlight ? Css(highlight, colors) : null,
            Baseline = First(chain, static properties => properties.Baseline)?.ToFraction(),
            Caps = First(chain, static properties => properties.Caps),
            Spacing = First(chain, static properties => properties.Spacing)?.ToPoints(),
            Language = First(chain, static properties => properties.Language),
            IsRightToLeft = First(chain, static properties => properties.RightToLeft) == true,
            Link = First(chain, static properties => properties.ClickHyperlink),
        };
    }

    // The declarations of the style of the outer span; the script position and a second line style need a span of their own inside it.
    public static (string Outer, string Inner) Map(RunValues values)
    {
        var outer = new StringBuilder();
        var inner = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(values.Family))
        {
            Add(outer, "font-family", FontList(values.Family));
        }

        if (values.Size is { } size)
        {
            Add(outer, "font-size", Number(size) + "pt");
        }

        if (values.Bold == true)
        {
            Add(outer, "font-weight", "700");
        }

        if (values.Italic == true)
        {
            Add(outer, "font-style", "italic");
        }

        bool isUnderlined = values.Underline is { } u && u is not (TextUnderline.None or TextUnderline.Unknown);
        bool isStruck = values.Strike is TextStrike.Single or TextStrike.Double;
        if (isUnderlined)
        {
            Add(outer, "text-decoration-line", "underline");
            Add(outer, "text-decoration-style", LineStyle(values.Underline!.Value));
            if (IsHeavy(values.Underline.Value))
            {
                Add(outer, "text-decoration-thickness", "0.15em");
            }
        }

        if (isStruck)
        {
            StringBuilder strike = isUnderlined ? inner : outer;
            Add(strike, "text-decoration-line", "line-through");
            if (values.Strike == TextStrike.Double)
            {
                Add(strike, "text-decoration-style", "double");
            }
        }

        if (values.Color is not null)
        {
            Add(outer, "color", values.Color);
        }

        if (values.Highlight is not null)
        {
            Add(outer, "background-color", values.Highlight);
        }

        if (values.Baseline is { } baseline && baseline != 0d)
        {
            Add(inner, "vertical-align", baseline > 0d ? "super" : "sub");
            Add(inner, "font-size", "65%");
        }

        if (values.Caps == TextCaps.All)
        {
            Add(outer, "text-transform", "uppercase");
        }
        else if (values.Caps == TextCaps.Small)
        {
            Add(outer, "font-variant-caps", "small-caps");
        }

        if (values.Spacing is { } spacing && spacing != 0d)
        {
            Add(outer, "letter-spacing", Number(spacing) + "pt");
        }

        return (outer.ToString(), inner.ToString());
    }

    public static string FontList(string family)
    {
        return HtmlEscaper.CssString(family) + "," + SvgTextWriter.GenericFamily(family);
    }

    public static string? GetColor(Fill fill, IColorContext colors)
    {
        return fill switch
        {
            SolidFill solid => Css(solid.Color, colors),
            GradientFill { Stops.Count: > 0 } gradient => Css(gradient.Stops.OrderBy(static stop => stop.Position.ToFraction()).First().Color, colors),
            PatternFill { Foreground: { } foreground } => Css(foreground, colors),
            NoFill => "transparent",
            _ => null,
        };
    }

    public static string Css(ColorSpec color, IColorContext colors)
    {
        var value = Quantization.ToRgba32(ColorResolver.Resolve(color, colors));
        return value.A == byte.MaxValue
            ? string.Create(CultureInfo.InvariantCulture, $"#{value.R:x2}{value.G:x2}{value.B:x2}")
            : string.Create(CultureInfo.InvariantCulture, $"rgba({value.R},{value.G},{value.B},{value.A / 255d:0.###})");
    }

    public static string Number(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public static void Add(StringBuilder style, string name, string value)
    {
        if (style.Length != 0)
        {
            _ = style.Append(';');
        }

        _ = style.Append(name).Append(':').Append(value);
    }

    // "+mn-lt" and the like name a font of the theme.
    private static string? GetFamily(string typeface, FontScheme? theme)
    {
        if (!typeface.StartsWith('+'))
        {
            return typeface;
        }

        if (theme is null || typeface.Length != 6)
        {
            return null;
        }

        ThemeFontCollection fonts = typeface.StartsWith("+mj", StringComparison.Ordinal) ? theme.Major : theme.Minor;
        string name = typeface[4..] switch
        {
            "ea" => fonts.EastAsian.Typeface,
            "cs" => fonts.ComplexScript.Typeface,
            _ => fonts.Latin.Typeface,
        };
        return name.Length == 0 ? null : name;
    }

    private static Script GetScript(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            int value = rune.Value;
            if (value is (>= 0x0590 and <= 0x109F) or (>= 0x1780 and <= 0x17FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF))
            {
                return Script.Complex;
            }

            if (value is (>= 0x1100 and <= 0x11FF) or (>= 0x2E80 and <= 0x9FFF) or (>= 0xAC00 and <= 0xD7AF) or (>= 0xF900 and <= 0xFAFF) or (>= 0xFF00 and <= 0xFFEF) or (>= 0x20000 and <= 0x3FFFF))
            {
                return Script.EastAsian;
            }

            if (Rune.IsLetter(rune))
            {
                return Script.Latin;
            }
        }

        return Script.Latin;
    }

    private static string LineStyle(TextUnderline underline)
    {
        return underline switch
        {
            TextUnderline.Double => "double",
            TextUnderline.Dotted or TextUnderline.DottedHeavy => "dotted",
            TextUnderline.Dash or TextUnderline.DashHeavy or TextUnderline.DashLong or TextUnderline.DashLongHeavy
                or TextUnderline.DotDash or TextUnderline.DotDashHeavy or TextUnderline.DotDotDash or TextUnderline.DotDotDashHeavy => "dashed",
            TextUnderline.Wavy or TextUnderline.WavyHeavy or TextUnderline.WavyDouble => "wavy",
            _ => "solid",
        };
    }

    private static bool IsHeavy(TextUnderline underline)
    {
        return underline is TextUnderline.Heavy or TextUnderline.DottedHeavy or TextUnderline.DashHeavy or TextUnderline.DashLongHeavy
            or TextUnderline.DotDashHeavy or TextUnderline.DotDotDashHeavy or TextUnderline.WavyHeavy;
    }

    private static T? First<T>(IReadOnlyList<RunProperties> chain, Func<RunProperties, T?> read)
    {
        foreach (RunProperties properties in chain)
        {
            if (read(properties) is { } value)
            {
                return value;
            }
        }

        return default;
    }
}
