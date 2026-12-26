// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What a color of a view is shown in: the theme of its page, and whether the view explains how its colors come about.</summary>
/// <param name="Theme">The theme of the page.</param>
/// <param name="Explain">Whether a color has the member <c>explain</c>.</param>
internal readonly record struct ColorScope(EffectiveTheme Theme, bool Explain)
{
    /// <summary>Returns the scope of a contributor: colors are explained at Full when the options ask for it.</summary>
    /// <param name="theme">The theme of the page.</param>
    /// <param name="builder">The builder of the node.</param>
    /// <returns>The scope.</returns>
    internal static ColorScope Of(EffectiveTheme theme, DeckViewNodeBuilder builder)
    {
        return new ColorScope(theme, builder.Detail >= DetailLevel.Full && builder.Options.ExplainColors);
    }

    /// <summary>Returns the scope of a theme without explanations.</summary>
    /// <param name="theme">The theme of the page.</param>
    public static implicit operator ColorScope(EffectiveTheme theme)
    {
        return new ColorScope(theme, Explain: false);
    }
}

/// <summary>
/// The values of a view that have a unit (spec 04 section 12.1, FR-CORE-327): the JSON value, and beside it the compact text that
/// <c>ToPromptText()</c> writes instead.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>A length is a whole number of EMU in JSON and points with at most two decimals in a prompt, <c>72pt</c>.</description></item>
/// <item><description>An angle is a number of degrees with at most three decimals, in a prompt <c>45deg</c>.</description></item>
/// <item><description>A ratio is the literal <c>"75%"</c>, or in a field whose chapter wants a number, a fraction; in a prompt <c>75%</c>.</description></item>
/// <item><description>
/// A color is {<c>theme</c>, <c>spec</c>, <c>hex</c>, <c>alpha</c>, <c>nearest</c>, <c>explain</c>}: the slot that it names (FR-FMT-422), the
/// literal when slot and hex do not say it all, the resolved color, the alpha in percent when it is not opaque, the theme slot that the
/// color nearly is when it names none (FR-CORE-329), and the steps that led to it. In a prompt it is <c>#2F5597 (accent1 lumMod 75%)</c>.
/// </description></item>
/// <item><description>Insets have the lengths as the operations read them, <c>7.2pt</c>, in a prompt <c>l 7.2pt t 3.6pt r 7.2pt b 3.6pt</c>.</description></item>
/// </list>
/// </remarks>
internal static class ValueRendering
{
    /// <summary>The CIEDE2000 distance up to which a color that names no theme slot is reported as nearly one (FR-CORE-329).</summary>
    internal const double NearSlot = 2.0;

    /// <summary>Returns a length.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The value: EMU, in a prompt points.</returns>
    internal static DeckViewValue LengthOf(Length length)
    {
        return DeckViewValue.FromInteger(length.Emu).WithPromptText(PointText(length));
    }

    /// <summary>Returns an angle.</summary>
    /// <param name="angle">The angle.</param>
    /// <returns>The value: degrees with at most three decimals.</returns>
    internal static DeckViewValue AngleOf(Angle angle)
    {
        double degrees = Math.Round(angle.Degrees, 3, MidpointRounding.AwayFromZero);
        return DeckViewValue.FromNumber(degrees).WithPromptText(degrees.ToString("0.###", CultureInfo.InvariantCulture) + "deg");
    }

    /// <summary>Returns a ratio as its literal.</summary>
    /// <param name="ratio">The ratio.</param>
    /// <returns>The value: <c>"75%"</c>.</returns>
    internal static DeckViewValue RatioOf(Ratio ratio)
    {
        return DeckViewValue.FromToken(ratio.ToString());
    }

    /// <summary>Returns a ratio as a fraction, for fields that an operation reads as one.</summary>
    /// <param name="ratio">The ratio.</param>
    /// <returns>The value: a fraction with at most four decimals, in a prompt percent.</returns>
    internal static DeckViewValue FractionOf(Ratio ratio)
    {
        return DeckViewValue.FromNumber(Math.Round(ratio.Units / (double)Ratio.UnitsPerWhole, 4, MidpointRounding.ToEven)).WithPromptText(ratio.ToString());
    }

    /// <summary>Returns insets.</summary>
    /// <param name="insets">The insets.</param>
    /// <returns>The value: {<c>left</c>, <c>top</c>, <c>right</c>, <c>bottom</c>} as lengths in points.</returns>
    internal static DeckViewValue InsetsOf(Insets insets)
    {
        return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("left", TextStyleViewBuilder.PointsOf(insets.Left)),
                new("top", TextStyleViewBuilder.PointsOf(insets.Top)),
                new("right", TextStyleViewBuilder.PointsOf(insets.Right)),
                new("bottom", TextStyleViewBuilder.PointsOf(insets.Bottom)),
            ])).WithPromptText(Sides(PointText(insets.Left), PointText(insets.Top), PointText(insets.Right), PointText(insets.Bottom)));
    }

    /// <summary>Returns a relative rectangle, such as a crop, in the form of <c>crop</c> in the operations.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <returns>The value: {<c>l</c>, <c>t</c>, <c>r</c>, <c>b</c>} as fractions.</returns>
    internal static DeckViewValue RelativeRectOf(RelativeRect rect)
    {
        return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("l", FractionOf(rect.Left)),
                new("t", FractionOf(rect.Top)),
                new("r", FractionOf(rect.Right)),
                new("b", FractionOf(rect.Bottom)),
            ])).WithPromptText(Sides(rect.Left.ToString(), rect.Top.ToString(), rect.Right.ToString(), rect.Bottom.ToString()));
    }

    /// <summary>Returns a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="scope">The theme of the page, and whether the color is explained.</param>
    /// <returns>The value.</returns>
    internal static DeckViewValue ColorOf(ColorSpec color, ColorScope scope)
    {
        // phClr stands for the color of whoever uses a style; where nothing gives one it is the text color, and it is never named.
        if (color.Kind == ColorKind.Scheme && color.Scheme == SchemeColor.PlaceholderColor)
        {
            color = PlaceholderColorBinding.Bind(color, ColorSpec.FromScheme(SchemeColor.Text1));
        }

        var members = new List<KeyValuePair<string, DeckViewValue>>(6);
        string? slot = color.Kind == ColorKind.Scheme && color.Scheme != SchemeColor.Unknown ? ColorTokens.GetSchemeToken(color.Scheme) : null;
        if (slot is not null)
        {
            members.Add(new("theme", DeckViewValue.FromToken(slot)));
        }

        // The slot alone, or the hex and the alpha alone, are the whole color; anything more is in the literal.
        string? spec = SpecOf(color);
        if (spec is not null && (color.Transforms.Count > 0 || color.Kind is not (ColorKind.Scheme or ColorKind.Srgb)))
        {
            members.Add(new("spec", DeckViewValue.FromToken(spec)));
        }

        ColorF resolved = scope.Theme.Resolve(color);
        string hex = Hex(resolved);
        members.Add(new("hex", DeckViewValue.FromToken(hex)));
        if (resolved.A < 1f)
        {
            members.Add(new("alpha", DeckViewValue.FromNumber(Math.Round(resolved.A * 100.0, 1, MidpointRounding.ToEven))));
        }

        string? nearest = null;
        if (color.Kind != ColorKind.Scheme && scope.Theme.NearestSlot(resolved) is { DeltaE: <= NearSlot } near)
        {
            nearest = ColorTokens.GetSchemeToken(near.Slot);
            members.Add(new("nearest", DeckViewValue.FromToken(nearest)));
        }

        if (scope.Explain)
        {
            members.Add(new("explain", Explain(color, scope.Theme)));
        }

        return DeckViewValue.FromObject(new DeckViewObject(members)).WithPromptText(ColorPrompt(color, spec, hex, nearest));
    }

    /// <summary>Returns a color as <c>#RRGGBB</c> in a theme.</summary>
    /// <param name="color">The color, already resolved.</param>
    /// <returns>The text.</returns>
    internal static string Hex(ColorF color)
    {
        return "#" + Channel(color.R) + Channel(color.G) + Channel(color.B);
    }

    private static string Channel(float channel)
    {
        return ((int)Math.Round(Math.Clamp(channel, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture);
    }

    private static string PointText(Length length)
    {
        return length.ToPoints().ToString("0.##", CultureInfo.InvariantCulture) + "pt";
    }

    private static string Sides(string left, string top, string right, string bottom)
    {
        return "l " + left + " t " + top + " r " + right + " b " + bottom;
    }

    // The literal that an operation reads, or null for a color that has none: an unknown name is text of the document.
    private static string? SpecOf(ColorSpec color)
    {
        if (color.Kind == ColorKind.Unknown || color.UnknownToken is not null)
        {
            return null;
        }

        string spec = ColorText.Describe(color);
        return spec.Length <= ColorText.MaxLiteralLength ? spec : null;
    }

    private static string ColorPrompt(ColorSpec color, string? spec, string hex, string? nearest)
    {
        string source = spec ?? string.Empty;
        if (color.Kind == ColorKind.Srgb && source.StartsWith(hex, StringComparison.Ordinal))
        {
            // The base color is the color shown: only what is done to it, such as an alpha, says more.
            source = source[hex.Length..].TrimStart();
        }

        if (color.Kind is not (ColorKind.Hsl or ColorKind.ScRgb))
        {
            // "accent1 lumMod(75%)" reads "accent1 lumMod 75%".
            source = source.Replace("()", string.Empty, StringComparison.Ordinal).Replace('(', ' ').Replace(")", string.Empty, StringComparison.Ordinal);
        }

        if (nearest is not null)
        {
            source += (source.Length == 0 ? "near " : ", near ") + nearest;
        }

        return source.Length == 0 ? hex : hex + " (" + source + ")";
    }

    // The steps of ColorResolver.Explain: the base color and each transform, with the color after it.
    private static DeckViewValue Explain(ColorSpec color, EffectiveTheme theme)
    {
        IReadOnlyList<ColorResolutionStep> steps = theme.Explain(color).Resolution.Steps;
        var items = new List<DeckViewValue>(steps.Count);
        foreach (ColorResolutionStep step in steps)
        {
            var members = new List<KeyValuePair<string, DeckViewValue>>(3);
            if (step.Transform is { } transform)
            {
                members.Add(new("transform", DeckViewValue.FromToken(transform.ElementName)));
                if (transform.HasValue)
                {
                    members.Add(new("value", transform.Kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset ? AngleOf(transform.AngleValue) : RatioOf(transform.RatioValue)));
                }
            }

            members.Add(new("hex", DeckViewValue.FromToken(Hex(step.Color))));
            items.Add(DeckViewValue.FromObject(new DeckViewObject(members)));
        }

        return DeckViewValue.FromArray(items);
    }
}
