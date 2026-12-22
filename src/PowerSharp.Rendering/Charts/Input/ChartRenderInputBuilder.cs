// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts;

/// <summary>Takes what is drawn of a chart from the model (T17.01.01, FR-CHR-002, FR-CHR-003, SR-CHR-007).</summary>
internal sealed class ChartRenderInputBuilder
{
    // Range arithmetic with larger values could overflow (spec 17 section 8.3).
    private const double MaxMagnitude = 1e307;

    // One turn of the automatic colors: six colors in nine variations.
    private const int MaxPalette = 54;

    private readonly Chart _chart;
    private readonly ChartStrings _strings;
    private readonly ChartRenderLimits _limits;
    private readonly CancellationToken _ct;
    private readonly IReadOnlyList<ChartSeries> _series;
    private readonly Dictionary<int, PlottedSeries> _plotted = [];
    private int _pointsLeft;
    private int _blanks;
    private int _nonFinite;
    private bool _isLimited;

    private ChartRenderInputBuilder(Chart chart, ChartStrings strings, ChartRenderLimits limits, CancellationToken ct)
    {
        _chart = chart;
        _strings = strings;
        _limits = limits;
        _ct = ct;
        _series = chart.Series;
        _pointsLeft = limits.MaxPlottedPointsPerChart;
    }

    /// <summary>Builds the input.</summary>
    /// <param name="chart">The chart; it is not changed.</param>
    /// <param name="strings">The texts that the file leaves to the program.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="ct">Cancels the build between two series and every 4,096 points.</param>
    internal static ChartRenderInput Build(Chart chart, ChartStrings? strings = null, ChartRenderLimits? limits = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return new ChartRenderInputBuilder(chart, strings ?? ChartStrings.Default, limits ?? ChartRenderLimits.Default, ct).Build();
    }

    private ChartRenderInput Build()
    {
        ImmutableArray<PlottedGroup> groups = [.. _chart.PlotArea.Groups.Select(BuildGroup)];
        ChartValues? categories = _series.Select(static series => series.Categories).FirstOrDefault(static values => values.PointCount > 0);
        int count = Math.Min(groups.SelectMany(static group => group.Series).Select(static series => series.Values.Length).DefaultIfEmpty(0).Max(), _limits.MaxPlottedPointsPerChart);
        ImmutableArray<string> labels = GetCategories(categories, count);
        return new ChartRenderInput
        {
            Groups = groups,
            Axes = [.. _chart.PlotArea.Axes.DistinctBy(static axis => axis.Role).Select(BuildAxis)],
            Categories = labels,
            CategoryNumbers = categories is { IsNumeric: true } ? ReadNumbers(categories, count) : default,
            Date1904 = _chart.Date1904,
            Title = BuildTitle(),
            Legend = _chart.Legend is { } legend ? BuildLegend(legend) : null,
            DataTable = _chart.PlotArea.DataTable is { } table ? BuildDataTable(table, groups, labels) : null,
            ChartArea = ChartAutomaticFormat.ChartArea(_chart.Style).With(ChartAutomaticFormat.Declared(_chart.Format)),
            PlotArea = ChartAutomaticFormat.Declared(_chart.PlotArea.Format),
            PlotLayout = _chart.PlotArea.Layout,
            HasRoundedCorners = _chart.RoundedCorners,
            BlankCount = _blanks,
            NonFiniteCount = _nonFinite,
            IsLimited = _isLimited,
        };
    }

    private PlottedGroup BuildGroup(ChartGroup group)
    {
        IChartFamilyRenderer? renderer = ChartFamilyTable.Find(group);
        ImmutableArray<PlottedSeries>.Builder series = ImmutableArray.CreateBuilder<PlottedSeries>();
        foreach (ChartSeries item in group.Series)
        {
            _ct.ThrowIfCancellationRequested();
            if (_plotted.Count >= _limits.MaxSeriesPerChart)
            {
                _isLimited = true;
                break;
            }

            PlottedSeries plotted = BuildSeries(item, group, renderer);
            _plotted[item.Index] = plotted;
            series.Add(plotted);
        }

        ChartGroupDescriptor descriptor = group.Descriptor;
        return new PlottedGroup
        {
            Kind = group.Kind,
            Renderer = renderer,
            IsSecondary = group.AxisGroup == AxisGroup.Secondary,
            Stacking = (descriptor.BarGrouping, descriptor.LineGrouping) switch
            {
                (BarGrouping.Stacked, _) or (_, LineGrouping.Stacked) => AxisStacking.Stacked,
                (BarGrouping.PercentStacked, _) or (_, LineGrouping.PercentStacked) => AxisStacking.Percent,
                _ => AxisStacking.None,
            },
            Series = series.ToImmutable(),
            Options = renderer?.TakeGroup(group),
        };
    }

    private PlottedSeries BuildSeries(ChartSeries series, ChartGroup group, IChartFamilyRenderer? renderer)
    {
        int count = series.Values.PointCount;
        if (count > _pointsLeft)
        {
            count = _pointsLeft;
            _isLimited = true;
        }

        _pointsLeft -= count;
        double[] values = new double[count];
        var states = new ChartPointState[count];
        ChartPointState blank = GetBlankState(group.Kind);
        ChartPointState error = _chart.DisplayNotAvailableAsBlank == true ? blank : ChartPointState.Bridge;
        for (int i = 0; i < count; i++)
        {
            ThrowIfCancelled(i);
            ChartValue value = series.Values.GetOrBlank(i);
            if (value.Kind == ChartValueKind.Number)
            {
                if (Math.Abs(value.Number) <= MaxMagnitude)
                {
                    values[i] = value.Number;
                    continue;
                }

                _nonFinite++;
                states[i] = ChartPointState.Gap;
            }
            else
            {
                _blanks++;
                states[i] = value.Kind == ChartValueKind.Error ? error : blank;
            }

            values[i] = states[i] == ChartPointState.Zero ? 0 : double.NaN;
        }

        bool isLine = IsLine(group);
        bool varies = group.VariesColors && (IsPieFamily(group.Kind) || _series.Count == 1);
        int colors = Math.Max(1, _series.Count);
        ChartElementStyle declared = ChartAutomaticFormat.Declared(series.Format);
        bool isXy = group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        ChartElementStyle style = ChartAutomaticFormat.Series(_chart.Style, isLine, series.Index, colors).With(declared);
        PlottedMarker? marker = BuildMarker(series, group, colors, style);
        return new PlottedSeries
        {
            Index = series.Index,
            Name = Cut(series.GetEffectiveName()),
            Values = values,
            States = ImmutableArray.Create(states),
            X = isXy && series.XValues.PointCount > 0 ? ReadNumbers(series.XValues, count) : default,
            HasTextX = isXy && series.XValues is { PointCount: > 0, IsNumeric: false },
            Sizes = series.BubbleSizes is { PointCount: > 0 } sizes ? ReadNumbers(sizes, count) : default,
            Declared = declared,
            Style = style,
            Palette = varies ? BuildPalette(isLine, group.Kind == ChartGroupKind.OfPie ? count + 1 : count) : [],
            Marker = marker,
            Points = series.PointFormats.Where(point => point.Index < count).ToImmutableSortedDictionary(
                static point => point.Index,
                point => new PlottedPointFormat(ChartAutomaticFormat.Declared(point.Format), BuildMarker(point.Marker, marker))),
            Options = renderer?.TakeSeries(series),
        };
    }

    private ImmutableArray<ChartElementStyle> BuildPalette(bool isLine, int points)
    {
        int count = Math.Min(points, MaxPalette);
        return [.. Enumerable.Range(0, count).Select(index => ChartAutomaticFormat.Series(_chart.Style, isLine, index, count))];
    }

    // Areas and columns have nothing to connect, so that a blank that is spanned counts as 0.
    private ChartPointState GetBlankState(ChartGroupKind kind)
    {
        return _chart.DisplayBlanksAs switch
        {
            BlanksDisplay.Zero => ChartPointState.Zero,
            BlanksDisplay.Span => kind is ChartGroupKind.Area or ChartGroupKind.Area3D or ChartGroupKind.Bar or ChartGroupKind.Bar3D ? ChartPointState.Zero : ChartPointState.Bridge,
            _ => ChartPointState.Gap,
        };
    }

    private double[] ReadNumbers(ChartValues source, int count)
    {
        double[] numbers = new double[count];
        for (int i = 0; i < count; i++)
        {
            ThrowIfCancelled(i);
            ChartValue value = source.GetOrBlank(i);
            numbers[i] = value.Kind == ChartValueKind.Number && Math.Abs(value.Number) <= MaxMagnitude ? value.Number : double.NaN;
        }

        return numbers;
    }

    private ImmutableArray<string> GetCategories(ChartValues? source, int count)
    {
        string[] labels = new string[count];
        var code = NumberFormatCode.Parse(source?.FormatCode ?? "General");
        for (int i = 0; i < count; i++)
        {
            ThrowIfCancelled(i);
            string text = source is null ? string.Empty : Format(source.GetOrBlank(i), code);
            labels[i] = text.Length > 0 ? Cut(text) : source is null ? (i + 1).ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        return ImmutableArray.Create(labels);
    }

    private static string Format(ChartValue value, NumberFormatCode code)
    {
        return value.Kind == ChartValueKind.Number
            ? NumberFormatter.Format(value.Number, value.FormatCode is { } own ? NumberFormatCode.Parse(own) : code, NumberFormatContext.Default).Text
            : value.ToString();
    }

    private PlottedMarker? BuildMarker(ChartSeries series, ChartGroup group, int colors, ChartElementStyle style)
    {
        bool isShown = group switch
        {
            LineChartGroup line => line.Kind == ChartGroupKind.Line && line.ShowMarkers,
            RadarChartGroup radar => radar.Style == RadarStyle.Marker,
            ScatterChartGroup => true,
            _ => false,
        };
        PlottedMarker automatic = ChartAutomaticFormat.Marker(_chart.Style, series.Index, colors);
        if (series.Marker is null)
        {
            return isShown ? WithoutFill(automatic with { Size = ChartAutomaticFormat.MarkerSize(style.Line?.Width?.ToPoints() ?? 0) }) : null;
        }

        return BuildMarker(series.Marker, WithoutFill(automatic));
    }

    // The automatic fill of a symbol made of strokes is none; a declared one is drawn.
    private static PlottedMarker WithoutFill(PlottedMarker automatic)
    {
        return ChartAutomaticFormat.IsStroked(automatic.Symbol) ? automatic with { Style = automatic.Style with { Fill = null } } : automatic;
    }

    private static PlottedMarker? BuildMarker(Marker? declared, PlottedMarker? inherited)
    {
        if (declared is null || declared.Symbol == MarkerSymbol.None)
        {
            return declared is null ? inherited : null;
        }

        MarkerSymbol symbol = declared.Symbol == MarkerSymbol.Auto ? inherited?.Symbol ?? MarkerSymbol.Diamond : declared.Symbol;
        ChartElementStyle style = inherited?.Style ?? ChartElementStyle.None;
        if (inherited is not null && ChartAutomaticFormat.IsStroked(symbol) != ChartAutomaticFormat.IsStroked(inherited.Symbol))
        {
            // The fill was that of a shape and is none for strokes, or the other way round.
            style = style with { Fill = ChartAutomaticFormat.IsStroked(symbol) ? null : style.Fill ?? style.Line?.Fill };
        }

        return new PlottedMarker(symbol, declared.Size ?? inherited?.Size ?? ChartAutomaticFormat.DefaultMarkerSize, style.With(ChartAutomaticFormat.Declared(declared.Format)));
    }

    private ChartTitleInput? BuildTitle()
    {
        if (_chart.GetEffectiveTitle() is not { Length: > 0 } text)
        {
            return null;
        }

        // Measured in PowerPoint: a text is larger than that of the chart, except a rich one whose paragraph has no default formatting, not even an empty one.
        ChartTitle? title = _chart.Title;
        Fill color = ChartAutomaticFormat.Text(_chart.Style);
        ChartTextInput input;
        if (title?.Text?.Rich is { } rich)
        {
            input = new ChartTextInput(rich, GetRichStyle(rich, title, ChartRenderParameters.Default.Layout.AutomaticTitleScale));
        }
        else
        {
            bool isPlaceholder = title?.Text is null or { Kind: ChartTextKind.None } && _series.Count != 1;
            var style = new ChartTextStyle(10, true, color, ChartRenderParameters.Default.Layout.AutomaticTitleScale, title?.TextFormat, _chart.TextFormat);
            input = new ChartTextInput(Cut(isPlaceholder ? _strings.ChartTitle : text), style);
        }

        return new ChartTitleInput(input, title?.Overlay == true, title?.Layout, title is null ? ChartElementStyle.None : ChartAutomaticFormat.Declared(title.Format));
    }

    private ChartTextStyle GetRichStyle(PowerSharp.RichText.TextBody rich, ChartTitle title, double scale)
    {
        Fill color = ChartAutomaticFormat.Text(_chart.Style);
        return rich.Paragraphs.Any(static paragraph => paragraph.Properties.DefaultRunPropertiesOrNull is not null)
            ? new ChartTextStyle(10, true, color, scale, title.TextFormat, _chart.TextFormat)
            : new ChartTextStyle(18, false, color, title.TextFormat);
    }

    private ChartTitleInput BuildAxisTitle(ChartTitle title)
    {
        Fill color = ChartAutomaticFormat.Text(_chart.Style);
        ChartTextInput input = title.Text?.Rich is { } rich
            ? new ChartTextInput(rich, GetRichStyle(rich, title, 1))
            : new ChartTextInput(
                title.Text is { Kind: not ChartTextKind.None } text ? Cut(text.PlainText) : _strings.AxisTitle,
                new ChartTextStyle(10, true, color, title.TextFormat, _chart.TextFormat));
        return new ChartTitleInput(input, title.Overlay, title.Layout, ChartAutomaticFormat.Declared(title.Format));
    }

    private ChartLegendInput BuildLegend(Legend legend)
    {
        Fill color = ChartAutomaticFormat.Text(_chart.Style);
        var text = new ChartTextStyle(10, false, color, legend.TextFormat, _chart.TextFormat);
        var overrides = legend.Overrides.ToDictionary(static entry => entry.Index);
        var series = _series.DistinctBy(static item => item.Index).ToDictionary(static item => item.Index);
        ImmutableArray<ChartLegendEntryInput>.Builder entries = ImmutableArray.CreateBuilder<ChartLegendEntryInput>();
        int deleted = 0;
        foreach (LegendItem item in legend.GetEntries())
        {
            if (item.IsDeleted)
            {
                deleted++;
                continue;
            }

            if (entries.Count >= _limits.MaxLegendEntries)
            {
                _isLimited = true;
                break;
            }

            ChartTextStyle own = overrides.TryGetValue(item.EntryIndex, out LegendEntry? entry) && entry.TextFormat is { } format
                ? new ChartTextStyle(10, false, color, format, legend.TextFormat, _chart.TextFormat)
                : text;
            (ChartLegendKeyKind key, ChartElementStyle style, PlottedMarker? marker) = GetKey(item, series);
            entries.Add(new ChartLegendEntryInput(item, new ChartTextInput(Cut(_strings.GetText(item)), own) { Alignment = PowerSharp.RichText.TextAlignment.Left }, key, style, marker));
        }

        return new ChartLegendInput(legend.Position, legend.Overlay, legend.Layout, ChartAutomaticFormat.Declared(legend.Format), text, entries.ToImmutable(), deleted);
    }

    private (ChartLegendKeyKind Kind, ChartElementStyle Style, PlottedMarker? Marker) GetKey(LegendItem item, Dictionary<int, ChartSeries> series)
    {
        if (item.SeriesIndex is not { } index || !series.TryGetValue(index, out ChartSeries? source) || !_plotted.TryGetValue(index, out PlottedSeries? plotted))
        {
            return (ChartLegendKeyKind.Square, ChartElementStyle.None, null);
        }

        if (item is { Source: LegendItemSource.Trendline, TrendlineIndex: { } trendline })
        {
            ChartElementStyle line = ChartAutomaticFormat.Series(_chart.Style, true, index, Math.Max(1, _series.Count));
            return (ChartLegendKeyKind.Line, line.With(ChartAutomaticFormat.Declared(source.Trendlines[trendline].Format)), null);
        }

        (ChartElementStyle style, PlottedMarker? marker) = item.PointIndex is { } point ? ChartFormatCache.Resolve(plotted, point) : (plotted.Style, plotted.Marker);
        return IsLine(source.Group) ? GetLineKey(style, marker)
            : source.Group.Kind == ChartGroupKind.Bubble ? (ChartLegendKeyKind.Circle, style, null)
            : (ChartLegendKeyKind.Square, style, null);
    }

    // Without a line only the symbol is left, which has the place of a square.
    private static (ChartLegendKeyKind Kind, ChartElementStyle Style, PlottedMarker? Marker) GetLineKey(ChartElementStyle style, PlottedMarker? marker)
    {
        return style.Line?.Fill == Fill.None ? (ChartLegendKeyKind.Square, marker?.Style ?? ChartElementStyle.None, marker) : (ChartLegendKeyKind.Line, style, marker);
    }

    private ChartDataTableInput BuildDataTable(ChartDataTable table, ImmutableArray<PlottedGroup> groups, ImmutableArray<string> labels)
    {
        var text = new ChartTextStyle(10, false, ChartAutomaticFormat.Text(_chart.Style), table.TextFormat, _chart.TextFormat);
        int columns = Math.Min(labels.Length, _limits.MaxDataTableColumns);
        _isLimited |= columns < labels.Length;
        var kinds = groups.SelectMany(static group => group.Series, static (group, series) => (series.Index, group.Kind)).DistinctBy(static item => item.Index).ToDictionary();
        ImmutableArray<ChartDataRowInput>.Builder rows = ImmutableArray.CreateBuilder<ChartDataRowInput>();
        foreach (ChartSeries series in _series)
        {
            _ct.ThrowIfCancellationRequested();
            if (!_plotted.TryGetValue(series.Index, out PlottedSeries? plotted) || !kinds.TryGetValue(series.Index, out ChartGroupKind _))
            {
                continue;
            }

            var code = NumberFormatCode.Parse(series.Values.FormatCode ?? "General");
            ImmutableArray<ChartTextInput> cells = [.. Enumerable.Range(0, columns).Select(i => new ChartTextInput(Cut(Format(series.Values.GetOrBlank(i), code)), text))];
            (ChartLegendKeyKind key, ChartElementStyle style, _) = IsLine(series.Group) ? GetLineKey(plotted.Style, plotted.Marker) : (ChartLegendKeyKind.Square, plotted.Style, null);
            rows.Add(new ChartDataRowInput(new ChartTextInput(plotted.Name, text), cells, key, style));
        }

        return new ChartDataTableInput(
            table.ShowHorizontalBorder,
            table.ShowVerticalBorder,
            table.ShowOutline,
            table.ShowLegendKeys,
            ChartAutomaticFormat.Lines().With(ChartAutomaticFormat.Declared(table.Format)),
            text,
            [.. labels.Take(columns).Select(label => new ChartTextInput(label, text))],
            rows.ToImmutable());
    }

    private ChartAxisInput BuildAxis(ChartAxis axis)
    {
        bool isPercent = axis.Kind == AxisKind.Value && axis.NumberFormat is null or { SourceLinked: true } && _chart.PlotArea.Groups.Any(group => group.Axes.Contains(axis) && IsPercent(group));
        string? source = _series.FirstOrDefault(series => series.Group.Axes.Contains(axis))?.Values.FormatCode;
        return new ChartAxisInput
        {
            Role = axis.Role,
            Kind = axis.Kind,
            Position = axis.Position,
            IsDeleted = axis.IsDeleted,
            Options = new AxisScaleOptions
            {
                Minimum = axis.Scaling.Minimum,
                Maximum = axis.Scaling.Maximum,
                LogBase = axis.Scaling.IsLogBaseValid ? axis.Scaling.LogBase : null,
                IsReversed = axis.Scaling.Orientation == AxisOrientation.MaxMin,
                MajorUnit = axis.MajorUnit,
                MinorUnit = axis.MinorUnit,
                BaseTimeUnit = axis.BaseTimeUnit,
                MajorTimeUnit = axis.MajorTimeUnit,
                MinorTimeUnit = axis.MinorTimeUnit,
                DisplayUnitDivisor = axis.DisplayUnits is { } units ? DisplayUnitDivisors.Of(units.BuiltIn, units.Custom) : 1,
            },
            CrossBetween = axis.CrossBetween ?? axis.CrossAxis?.CrossBetween ?? CrossBetween.Between,
            Crosses = axis.Crosses,
            CrossesAt = axis.CrossesAt,
            Labels = axis.TickLabelPosition,
            Text = new ChartTextStyle(10, false, ChartAutomaticFormat.Text(_chart.Style), axis.TextFormat, _chart.TextFormat),
            Style = ChartAutomaticFormat.Lines().With(ChartAutomaticFormat.Declared(axis.Format)),
            FormatCode = isPercent ? "0%" : (axis.NumberFormat is { SourceLinked: false } format ? format.FormatCode : source ?? axis.NumberFormat?.FormatCode) ?? "General",
            Title = axis.Title is { } title ? BuildAxisTitle(title) : null,
        };
    }

    private static bool IsPercent(ChartGroup group)
    {
        ChartGroupDescriptor descriptor = group.Descriptor;
        return descriptor.BarGrouping == BarGrouping.PercentStacked || descriptor.LineGrouping == LineGrouping.PercentStacked;
    }

    private static bool IsPieFamily(ChartGroupKind kind)
    {
        return kind is ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie;
    }

    private static bool IsLine(ChartGroup group)
    {
        return group.Kind is ChartGroupKind.Line or ChartGroupKind.Scatter or ChartGroupKind.Stock || group is RadarChartGroup { Style: not RadarStyle.Filled };
    }

    private string Cut(string text)
    {
        if (text.Length <= _limits.MaxLabelTextLength)
        {
            return text;
        }

        _isLimited = true;
        int length = _limits.MaxLabelTextLength - 1;
        return string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[length - 1]) ? length - 1 : length), "\u2026");
    }

    private void ThrowIfCancelled(int index)
    {
        if (index % 4096 == 0)
        {
            _ct.ThrowIfCancellationRequested();
        }
    }
}
