// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Charts;

/// <summary>The marker of a series or a point after inheritance.</summary>
/// <param name="Symbol">The symbol. It is never <see cref="MarkerSymbol.Auto"/>; <see cref="MarkerSymbol.None"/> draws nothing.</param>
/// <param name="Size">The size in points.</param>
/// <param name="Format">The fill, line and effects.</param>
public sealed record EffectiveMarker(EffectiveValue<MarkerSymbol> Symbol, EffectiveValue<int> Size, EffectiveShapeFormat Format)
{
    /// <summary>Gets a value indicating whether the marker shows.</summary>
    public bool IsVisible => Symbol.Value != MarkerSymbol.None;
}

/// <summary>The format of a point after inheritance.</summary>
/// <param name="Index">The position of the point.</param>
/// <param name="Format">The fill, line and effects.</param>
/// <param name="Marker">The marker, or <see langword="null"/> when the kind has none.</param>
public sealed record EffectiveDataPoint(int Index, EffectiveShapeFormat Format, EffectiveMarker? Marker);

/// <summary>The formats of an axis after inheritance.</summary>
/// <param name="Id">The identifier of the axis.</param>
/// <param name="Kind">The kind of the axis.</param>
/// <param name="Format">The format of the axis line and its tick marks.</param>
/// <param name="MajorGridlines">The format of the major gridlines, or <see langword="null"/> when the axis has none.</param>
/// <param name="MinorGridlines">The format of the minor gridlines, or <see langword="null"/> when the axis has none.</param>
/// <param name="TickLabels">The run properties of the tick labels.</param>
public sealed record EffectiveChartAxis(uint Id, AxisKind Kind, EffectiveShapeFormat Format, EffectiveShapeFormat? MajorGridlines, EffectiveShapeFormat? MinorGridlines, EffectiveRunProperties TickLabels);

/// <summary>The formats of a series after inheritance.</summary>
public sealed class EffectiveChartSeries
{
    private readonly ChartAppearance _appearance;
    private readonly bool _isLine;
    private readonly bool _isVaried;
    private readonly Dictionary<int, EffectiveDataPoint> _points = [];

    internal EffectiveChartSeries(ChartAppearance appearance, ChartSeries series)
    {
        _appearance = appearance;
        _isLine = AutomaticColorResolver.IsDrawnAsLines(series.GroupOrNull);
        Index = series.Index;
        PointCount = series.PointCount;
        AutomaticColor = AutomaticColorResolver.SeriesColor(appearance, series);
        Format = ChartFormatResolver.Resolve(series.Format);
        Marker = ChartFormatResolver.ResolveMarker(appearance, series, null);
        _isVaried = series.GroupOrNull is { } group && AutomaticColorResolver.VariesByPoint(appearance.Chart!, group);
        bool isExtended = series.GroupOrNull is ExtendedChartGroup;

        // Only the points that are not like the series, or like the palette, are resolved now.
        foreach (DataPointFormat format in series.PointFormatList.ToList())
        {
            Add(format.Index);
        }

        for (int i = 0; i < PointCount; i++)
        {
            if ((_isVaried && isExtended) || AutomaticColorResolver.IsInverted(series, i))
            {
                Add(i);
            }
        }

        void Add(int index)
        {
            _points[index] = new EffectiveDataPoint(index, ChartFormatResolver.ResolvePoint(appearance, series, index), ChartFormatResolver.ResolveMarker(appearance, series, index));
        }
    }

    /// <summary>Gets the index of the series (<c>c:idx</c>).</summary>
    public int Index { get; }

    /// <summary>Gets the number of points.</summary>
    public int PointCount { get; }

    /// <summary>Gets the color that the chart style gives the series.</summary>
    public ColorSpec AutomaticColor { get; }

    /// <summary>Gets the fill, line and effects.</summary>
    public EffectiveShapeFormat Format { get; }

    /// <summary>Gets the marker, or <see langword="null"/> when the kind has none.</summary>
    public EffectiveMarker? Marker { get; }

    /// <summary>Gets the format of a point.</summary>
    /// <param name="index">The position of the point. The position after the last one is the point of a pie of pie that stands for the second plot.</param>
    /// <returns>The format.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public EffectiveDataPoint GetPoint(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (_points.TryGetValue(index, out EffectiveDataPoint? point))
        {
            return point;
        }

        ColorSpec color = _isVaried ? AutomaticChartFormatting.DataColor(_appearance.Style, index, _appearance.ColorCount) : AutomaticColor;
        EffectiveShapeFormat format = ChartFormatResolver.Inherit(
            Format,
            _isLine ? AutomaticChartFormatting.LineData(_appearance.Style, color, _appearance.Theme) : AutomaticChartFormatting.FilledData(_appearance.Style, color, _appearance.Theme));
        EffectiveMarker? marker = Marker is null ? null : new EffectiveMarker(
            _isVaried && Marker.Symbol.Source == SourceLevel.Automatic ? new EffectiveValue<MarkerSymbol>(AutomaticChartFormatting.MarkerSymbolOf(index), SourceLevel.Automatic, null) : Inherited(Marker.Symbol),
            Inherited(Marker.Size),
            ChartFormatResolver.Inherit(Marker.Format, ChartInheritanceChains.MarkerFormat(_appearance, color)));
        return new EffectiveDataPoint(index, format, marker);

        static EffectiveValue<T> Inherited<T>(EffectiveValue<T> value)
        {
            return value.Source == SourceLevel.Declared ? new EffectiveValue<T>(value.Value, SourceLevel.Inherited, value.SourceNode) : value;
        }
    }
}

/// <summary>
/// The effective formatting of a chart (FR-CHM-010): what PowerPoint shows for what the file declares, inherits and leaves to the chart style. It is a snapshot that later changes of the chart do not reach.
/// </summary>
public sealed class EffectiveChart
{
    internal EffectiveChart(Chart chart)
    {
        var appearance = ChartAppearance.Of(chart);
        Style = appearance.Style;
        Theme = appearance.Theme;
        ChartArea = ChartFormatResolver.Resolve(chart.Format);
        PlotArea = ChartFormatResolver.Resolve(chart.PlotArea.Format);
        Floor = ChartFormatResolver.Resolve(chart.Floor.Format);
        SideWall = ChartFormatResolver.Resolve(chart.SideWall.Format);
        BackWall = ChartFormatResolver.Resolve(chart.BackWall.Format);
        Text = ChartTextResolver.Resolve(chart.TextFormat);
        Axes = Array.AsReadOnly(chart.PlotArea.AxisList.Select(static axis => new EffectiveChartAxis(
            axis.Id,
            axis.Kind,
            ChartFormatResolver.Resolve(axis.Format),
            axis.MajorGridlines is { } major ? ChartFormatResolver.Resolve(major.Format) : null,
            axis.MinorGridlines is { } minor ? ChartFormatResolver.Resolve(minor.Format) : null,
            ChartTextResolver.Resolve(axis.TextFormat))).ToArray());
        Series = Array.AsReadOnly(chart.Series.Select(series => new EffectiveChartSeries(appearance, series)).ToArray());
    }

    /// <summary>Gets the chart style.</summary>
    public ChartStyle Style { get; }

    /// <summary>Gets the theme of the slide with the theme override and the color map override of the chart, which resolves the colors of this snapshot; <see langword="null"/> for a chart outside a presentation.</summary>
    public EffectiveTheme? Theme { get; }

    /// <summary>Gets the format of the chart area.</summary>
    public EffectiveShapeFormat ChartArea { get; }

    /// <summary>Gets the format of the plot area.</summary>
    public EffectiveShapeFormat PlotArea { get; }

    /// <summary>Gets the format of the floor of a 3D chart.</summary>
    public EffectiveShapeFormat Floor { get; }

    /// <summary>Gets the format of the side wall of a 3D chart.</summary>
    public EffectiveShapeFormat SideWall { get; }

    /// <summary>Gets the format of the back wall of a 3D chart.</summary>
    public EffectiveShapeFormat BackWall { get; }

    /// <summary>Gets the run properties of text without a format of its own.</summary>
    public EffectiveRunProperties Text { get; }

    /// <summary>Gets the axes in the order of the file.</summary>
    public IReadOnlyList<EffectiveChartAxis> Axes { get; }

    /// <summary>Gets the series that show, in their order.</summary>
    public IReadOnlyList<EffectiveChartSeries> Series { get; }
}