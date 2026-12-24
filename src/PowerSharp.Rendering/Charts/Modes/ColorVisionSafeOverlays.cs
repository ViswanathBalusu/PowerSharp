// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>A pattern over the fill of a series or point.</summary>
/// <param name="Pattern">The pattern.</param>
/// <param name="Color">The color of the series, for a fill that is not one color.</param>
internal sealed record ChartOverlay(PresetPattern Pattern, ColorSpec Color)
{
    private const double DarkLightness = 0.5;

    private static readonly Ratio s_kept = Ratio.FromPercent(60);
    private static readonly Ratio s_added = Ratio.FromPercent(40);
    private static readonly ColorSpec s_clear = ColorSpec.FromSrgb(255, 255, 255).WithAlpha(Ratio.Zero);

    /// <summary>Gets the pattern in the color of what is below it, 40% darker, or 40% lighter on a dark color.</summary>
    /// <param name="fill">The fill below.</param>
    /// <param name="resolve">Gets the color that a declared one is on the page.</param>
    internal PatternFill GetFill(Fill? fill, Func<ColorSpec, ColorF> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ColorSpec color = ChartColors.GetSolid(fill) ?? Color;
        ColorF shown = resolve(color);
        double lightness = (Math.Max(shown.R, Math.Max(shown.G, shown.B)) + Math.Min(shown.R, Math.Min(shown.G, shown.B))) / 2.0;
        ColorSpec lines = color.AddTransform(ColorTransform.LuminanceModulation(s_kept));
        return new PatternFill(Pattern, lightness < DarkLightness ? lines.AddTransform(ColorTransform.LuminanceOffset(s_added)) : lines, s_clear);
    }
}

/// <summary>Gives series and points a pattern, a dash style and a symbol of their own (T17.33.01, FR-CHR-205, spec 17 section 6.18). The colors stay, and the model is not changed.</summary>
internal static class ColorVisionSafeOverlays
{
    private static readonly ImmutableArray<PresetPattern?> s_patterns =
    [
        null,
        PresetPattern.WideUpwardDiagonal,
        PresetPattern.DarkHorizontal,
        PresetPattern.WideDownwardDiagonal,
        PresetPattern.DarkVertical,
        PresetPattern.DiagonalCross,
        PresetPattern.SmallGrid,
        PresetPattern.DottedDiamond,
    ];

    private static readonly ImmutableArray<LineDash> s_dashes =
    [
        LineDash.Solid,
        LineDash.Preset(PresetLineDash.Dash),
        LineDash.Preset(PresetLineDash.SystemDot),
        LineDash.Preset(PresetLineDash.DashDot),
        LineDash.Preset(PresetLineDash.LargeDash),
        LineDash.Preset(PresetLineDash.LargeDashDot),
        LineDash.Preset(PresetLineDash.SystemDash),
        LineDash.Preset(PresetLineDash.LargeDashDotDot),
    ];

    private static readonly ImmutableArray<MarkerSymbol> s_symbols =
    [
        MarkerSymbol.Circle,
        MarkerSymbol.Square,
        MarkerSymbol.Triangle,
        MarkerSymbol.Diamond,
        MarkerSymbol.X,
        MarkerSymbol.Star,
        MarkerSymbol.Plus,
        MarkerSymbol.Dash,
    ];

    /// <summary>Gives a series its overlays, or its points when each has a color of its own.</summary>
    /// <param name="series">The series.</param>
    /// <param name="place">Its place in the legend, from 0.</param>
    /// <param name="isLine">Whether lines and symbols show it, and no areas.</param>
    /// <param name="color">The automatic color of the series.</param>
    internal static PlottedSeries Apply(PlottedSeries series, int place, bool isLine, ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(series);
        color = ChartColors.GetSolid(series.Style.Fill) ?? color;
        return series with
        {
            Style = Apply(series.Style, place, isLine, color),

            // The dash of the series would be stronger than those of its points.
            Declared = isLine ? WithoutDash(series.Declared) : series.Declared,
            Palette = [.. series.Palette.Select((style, i) => Apply(style, i, isLine, color))],
            Marker = Apply(series.Marker, place),
            MarkerPalette = [.. series.MarkerPalette.Select(Apply)],
            Points = !isLine ? series.Points : series.Points.ToImmutableSortedDictionary(
                static point => point.Key,
                point => new PlottedPointFormat(WithoutDash(point.Value.Style), Apply(point.Value.Marker, series.MarkerPalette.IsDefaultOrEmpty ? place : point.Key % series.MarkerPalette.Length))),
        };
    }

    /// <summary>Gives the formatting of an area its pattern, or that of a line its dash style.</summary>
    internal static ChartElementStyle Apply(ChartElementStyle style, int place, bool isLine, ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(style);
        return isLine
            ? style.Line is { } line ? style with { Line = line with { Dash = s_dashes[place % s_dashes.Length] } } : style
            : style with { Overlay = s_patterns[place % s_patterns.Length] is { } pattern ? new ChartOverlay(pattern, color) : null };
    }

    private static PlottedMarker? Apply(PlottedMarker? marker, int place)
    {
        // A picture differs from the others by itself.
        return marker is null or { Symbol: MarkerSymbol.Picture or MarkerSymbol.None } ? marker : ChartAutomaticFormat.WithSymbol(marker, s_symbols[place % s_symbols.Length]);
    }

    private static ChartElementStyle WithoutDash(ChartElementStyle style)
    {
        return style.Line is { Dash: not null } line ? style with { Line = line with { Dash = null } } : style;
    }
}
