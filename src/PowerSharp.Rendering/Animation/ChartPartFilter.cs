// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Animation;

/// <summary>Which state each part of a chart has.</summary>
/// <remarks>The indexes of a target count from 0: the series in the order of the chart, the categories in that of their axis.</remarks>
internal sealed class ChartPartStates
{
    private readonly Dictionary<(int Series, int Point), ElementAnimationState> _points = [];
    private readonly Dictionary<int, ElementAnimationState> _series = [];
    private readonly Dictionary<int, ElementAnimationState> _categories = [];
    private readonly Dictionary<PlottedSeries, int> _order = new(ReferenceEqualityComparer.Instance);
    private ElementAnimationState? _allPoints;

    /// <summary>Gets the state of everything but the data: the grid, the axes, the legend and the title.</summary>
    internal ElementAnimationState? Frame { get; private set; }

    /// <summary>Gets the states that are used, the frame first.</summary>
    internal IEnumerable<ElementAnimationState> All => new[] { Frame, _allPoints }.Concat(_series.Values).Concat(_categories.Values).Concat(_points.Values).OfType<ElementAnimationState>();

    internal static ChartPartStates Of(ChartRenderInput input, IReadOnlyList<ElementAnimationState> parts)
    {
        var states = new ChartPartStates();
        int categories = 0;
        foreach (PlottedSeries series in input.Groups.SelectMany(static group => group.Series).OrderBy(static series => series.Index))
        {
            states._order.Add(series, states._order.Count);
            categories = Math.Max(categories, series.Values.Length);
        }

        foreach (ElementAnimationState part in parts)
        {
            states.Add(part, categories);
        }

        return states;
    }

    /// <summary>Gets the state of a point, the one of the narrowest part; <see langword="null"/> when no effect animates it.</summary>
    internal ElementAnimationState? Find(PlottedSeries series, int point)
    {
        int index = _order.GetValueOrDefault(series, -1);
        return _points.GetValueOrDefault((index, point)) ?? _series.GetValueOrDefault(index) ?? _categories.GetValueOrDefault(point) ?? _allPoints;
    }

    private void Add(ElementAnimationState state, int categories)
    {
        switch (state.Target)
        {
            case ChartElementSubTarget { Step: ChartBuildStep.GridLegend } or ChartElementSubTarget { Step: null, SeriesIndex: null, CategoryIndex: null } or OleChartSubTarget { Kind: OleChartElementKind.GridLegend }:
                Frame = state;
                break;
            case ChartElementSubTarget { Step: ChartBuildStep.AllPoints }:
                _allPoints = state;
                break;
            case ChartElementSubTarget { Step: not ChartBuildStep.Category, SeriesIndex: { } series } target:
                if (target.CategoryIndex is { } point && target.Step != ChartBuildStep.Series)
                {
                    _points[(series, point)] = state;
                }
                else
                {
                    _series[series] = state;
                }

                break;
            case ChartElementSubTarget { CategoryIndex: { } category }:
                _categories[category] = state;
                break;
            case OleChartSubTarget { Kind: OleChartElementKind.Series, Level: { } level }:
                _series[(int)level] = state;
                break;
            case OleChartSubTarget { Kind: OleChartElementKind.Category, Level: { } level }:
                _categories[(int)level] = state;
                break;
            case OleChartSubTarget { Kind: OleChartElementKind.PointInSeries, Level: { } level } when categories > 0:
                _points[((int)level / categories, (int)level % categories)] = state;
                break;
            case OleChartSubTarget { Kind: OleChartElementKind.PointInCategory, Level: { } level } when _order.Count > 0:
                _points[((int)level % _order.Count, (int)level / _order.Count)] = state;
                break;
            default:
                break;
        }
    }
}

/// <summary>Takes data out of what is drawn of a chart. The values stay, so that the rest does not move.</summary>
internal static class ChartPartFilter
{
    private static readonly ChartElementStyle s_nothing = new(Fill.None, new LineProperties(fill: Fill.None));

    /// <summary>Gets the chart with the points that are shown only.</summary>
    /// <param name="input">The chart.</param>
    /// <param name="isShown">Tells whether a point is shown.</param>
    /// <param name="colors">The colors of the points, or <see langword="null"/> for their own.</param>
    internal static ChartRenderInput Select(ChartRenderInput input, Func<PlottedSeries, int, bool> isShown, AnimatedColors? colors)
    {
        ChartElementStyle? own = colors is null || ((colors.Dim ?? colors.Fill) is null && (colors.Dim ?? colors.Line) is null) ? null : new ChartElementStyle(Solid(colors.Dim ?? colors.Fill), Line(colors.Dim ?? colors.Line));
        return input with
        {
            Groups = [.. input.Groups.Select(group => group with { Series = [.. group.Series.Select(series => Select(series, isShown, own))] }).Where(static group => group.Series.Any(static series => !IsEmpty(series)))],
        };
    }

    private static PlottedSeries Select(PlottedSeries series, Func<PlottedSeries, int, bool> isShown, ChartElementStyle? own)
    {
        int count = series.Values.Length;
        bool[] shown = [.. Enumerable.Range(0, count).Select(point => isShown(series, point))];
        if (!shown.Contains(true))
        {
            return series with
            {
                Style = s_nothing,
                Declared = s_nothing,
                Palette = [],
                Marker = null,
                MarkerPalette = [],
                Points = ImmutableSortedDictionary<int, PlottedPointFormat>.Empty,
                Labels = null,
                Trendlines = [],
                ErrorBars = [],
            };
        }

        if (own is null && !shown.Contains(false))
        {
            return series;
        }

        var points = series.Points.ToBuilder();
        for (int i = 0; i < count; i++)
        {
            if (!shown[i])
            {
                points[i] = new PlottedPointFormat(s_nothing, null);
            }
            else if (own is not null)
            {
                (ChartElementStyle style, PlottedMarker? marker) = ChartFormatCache.Resolve(series, i);
                points[i] = new PlottedPointFormat(style.With(own), marker is null ? null : marker with { Style = marker.Style.With(own) });
            }
        }

        bool isWhole = !shown.Contains(false);
        return series with
        {
            Style = own is null ? series.Style : series.Style.With(own),
            Points = points.ToImmutable(),
            Labels = series.Labels is { } labels ? labels with { Labels = [.. labels.Labels.Where(label => label.Point >= count || shown[label.Point])] } : null,
            Trendlines = isWhole ? series.Trendlines : [],
            ErrorBars = isWhole ? series.ErrorBars : [],
        };
    }

    private static bool IsEmpty(PlottedSeries series)
    {
        return ReferenceEquals(series.Style, s_nothing);
    }

    private static SolidFill? Solid(Rgba32? color)
    {
        return color is { } value ? new SolidFill(ColorSpec.FromSrgb(value.R, value.G, value.B)) : null;
    }

    private static LineProperties? Line(Rgba32? color)
    {
        return color is null ? null : new LineProperties(fill: Solid(color));
    }
}
