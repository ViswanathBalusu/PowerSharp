// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>The automatic color that a reference of a style entry names (<c>cs:styleClr</c>).</summary>
/// <param name="Index">The color of the color style part, or <see langword="null"/> for the color of the series or point (<c>auto</c>).</param>
/// <param name="IgnoreColorStyleTransforms">Whether the variations of the color style are left out.</param>
/// <param name="Transforms">The color transforms.</param>
public sealed record ChartStyleColor(int? Index, bool IgnoreColorStyleTransforms, IReadOnlyList<ColorTransform> Transforms);

/// <summary>The markers of a style (<c>cs:dataPointMarkerLayout</c>).</summary>
/// <param name="Symbol">The symbol, or <see langword="null"/>.</param>
/// <param name="Size">The size in points, or <see langword="null"/>.</param>
public readonly record struct MarkerLayout(MarkerSymbol? Symbol, int? Size);

/// <summary>One transformation of the colors of a color style (<c>cs:variation</c>). An empty one leaves the color as it is.</summary>
/// <param name="Transforms">The color transforms in their order.</param>
public sealed record ColorVariation(IReadOnlyList<ColorTransform> Transforms);

/// <summary>The formatting of one element of a chart style part (<c>CT_StyleEntry</c>).</summary>
public sealed record ChartStyleEntry(
    ChartStyleElement Element,
    StyleMatrixReference? LineRef,
    StyleMatrixReference? FillRef,
    StyleMatrixReference? EffectRef,
    FontReference? FontRef,
    ShapeFormat? ShapeProperties,
    RunProperties? DefaultRun,
    TextBodyProperties? Body,
    MarkerLayout? MarkerLayout,
    ChartStyleEntryModifiers Modifiers,
    double? LineWidthScale,
    ChartStyleColor? LineStyleColor,
    ChartStyleColor? FillStyleColor,
    ChartStyleColor? EffectStyleColor,
    ChartStyleColor? FontStyleColor);
