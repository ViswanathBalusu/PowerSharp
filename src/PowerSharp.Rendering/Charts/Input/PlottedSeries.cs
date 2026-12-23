// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>What is drawn at a point that has or has not a value (spec 17 FR-CHR-003, SR-CHR-007).</summary>
internal enum ChartPointState : byte
{
    /// <summary>The value.</summary>
    Value = 0,

    /// <summary>A blank that is drawn as 0.</summary>
    Zero = 1,

    /// <summary>Nothing; a line ends before the point and starts again after it.</summary>
    Gap = 2,

    /// <summary>Nothing; a line goes on from the point before to the point after.</summary>
    Bridge = 3,
}

/// <summary>The effective symbol of the points of a series.</summary>
/// <param name="Symbol">The symbol; never <see cref="MarkerSymbol.Auto"/>.</param>
/// <param name="Size">The size in points.</param>
/// <param name="Style">The fill and the line.</param>
internal sealed record PlottedMarker(MarkerSymbol Symbol, int Size, ChartElementStyle Style);

/// <summary>What one point has other than its series.</summary>
/// <param name="Style">What the point declares.</param>
/// <param name="Marker">Its effective symbol, or <see langword="null"/> for none.</param>
internal sealed record PlottedPointFormat(ChartElementStyle Style, PlottedMarker? Marker);

/// <summary>A series as it is drawn: its values after the blanks are resolved, and its effective formatting.</summary>
internal sealed record PlottedSeries
{
    /// <summary>Gets the index that colors and references use (<c>c:idx</c>).</summary>
    internal required int Index { get; init; }

    /// <summary>Gets the position in the series of the chart, which references use.</summary>
    internal int Position { get; init; }

    internal required string Name { get; init; }

    /// <summary>Gets the values; NaN where nothing is drawn, 0 for a blank that counts as 0.</summary>
    internal required ReadOnlyMemory<double> Values { get; init; }

    /// <summary>Gets what is drawn at each point.</summary>
    internal required ImmutableArray<ChartPointState> States { get; init; }

    /// <summary>Gets the X values of a scatter or bubble series, NaN for a blank; empty when the series has none.</summary>
    internal ReadOnlyMemory<double> X { get; init; }

    /// <summary>Gets a value indicating whether an X value is a text, so that the points are numbered.</summary>
    internal bool HasTextX { get; init; }

    /// <summary>Gets the sizes of bubbles, NaN for a blank.</summary>
    internal ReadOnlyMemory<double> Sizes { get; init; }

    /// <summary>Gets the effective formatting of the series.</summary>
    internal required ChartElementStyle Style { get; init; }

    /// <summary>Gets what the series itself declares, which is stronger than <see cref="Palette"/>.</summary>
    internal ChartElementStyle Declared { get; init; } = ChartElementStyle.None;

    /// <summary>Gets the automatic formatting of the points in turn when each has a color of its own; else empty.</summary>
    internal ImmutableArray<ChartElementStyle> Palette { get; init; } = [];

    /// <summary>Gets the entry of <see cref="Palette"/> of each point, or an empty array when the points take one after the other.</summary>
    internal ImmutableArray<int> PaletteIndexes { get; init; } = [];

    /// <summary>Gets the symbol, or <see langword="null"/> for a kind without symbols.</summary>
    internal PlottedMarker? Marker { get; init; }

    /// <summary>Gets the symbols of the points in turn when each has a color of its own; else empty.</summary>
    internal ImmutableArray<PlottedMarker?> MarkerPalette { get; init; } = [];

    internal ImmutableSortedDictionary<int, PlottedPointFormat> Points { get; init; } = ImmutableSortedDictionary<int, PlottedPointFormat>.Empty;

    /// <summary>Gets what the renderer of the kind took from the model.</summary>
    internal object? Options { get; init; }

    /// <summary>Gets the labels of the points, or <see langword="null"/> for none.</summary>
    internal DataLabelSeriesInput? Labels { get; init; }

    internal ImmutableArray<TrendlineInput> Trendlines { get; init; } = [];

    /// <summary>Gets the error bars, those of the X values first.</summary>
    internal ImmutableArray<ErrorBarInput> ErrorBars { get; init; } = [];
}

/// <summary>The series of one chart group.</summary>
internal sealed record PlottedGroup
{
    internal required ChartGroupKind Kind { get; init; }

    /// <summary>Gets the renderer of the kind, or <see langword="null"/> for an unknown kind, which is not drawn.</summary>
    internal required IChartFamilyRenderer? Renderer { get; init; }

    internal bool IsSecondary { get; init; }

    internal required Axes.AxisStacking Stacking { get; init; }

    internal required ImmutableArray<PlottedSeries> Series { get; init; }

    /// <summary>Gets what the renderer of the kind took from the model.</summary>
    internal object? Options { get; init; }

    /// <summary>Gets the range that the value axis is scaled for, or <see langword="null"/> for that of the values.</summary>
    internal Axes.DataRange? ValueRange { get; init; }

    /// <summary>Gets the bands of a surface, or <see langword="null"/> before the scale of its value axis is known.</summary>
    internal SurfaceBands? SurfaceBands { get; init; }

    /// <summary>Gets the formatting of each band of a surface.</summary>
    internal ImmutableArray<ChartElementStyle> BandStyles { get; init; } = [];
}
