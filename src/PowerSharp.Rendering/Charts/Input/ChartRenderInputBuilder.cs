// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Rendering.Charts;

/// <summary>Takes what is drawn of a chart from the model (T17.01.01, FR-CHR-002, FR-CHR-003, SR-CHR-007).</summary>
internal sealed class ChartRenderInputBuilder
{
    // Range arithmetic with larger values could overflow (spec 17 section 8.3).
    private const double MaxMagnitude = 1e307;

    // After so many points with a color each, the colors start again.
    private const int MaxPalette = 1_000;

    private readonly Chart _chart;
    private readonly ChartAppearance _appearance;
    private readonly ChartStrings _strings;
    private readonly ChartRenderLimits _limits;
    private readonly SurfaceBands? _bands;
    private readonly bool _hasOverlays;
    private readonly ChartGroupKind? _deepKind;
    private readonly CancellationToken _ct;
    private readonly IReadOnlyList<ChartSeries> _series;
    private readonly Dictionary<int, PlottedSeries> _plotted = [];
    private readonly Dictionary<int, ChartHierarchy> _trees = [];
    private int _bandCount;
    private int _pointsLeft;
    private int _blanks;
    private int _nonFinite;
    private readonly SortedDictionary<string, (long Limit, long Actual)> _hits = new(StringComparer.Ordinal);
    private Dictionary<ChartSeries, int>? _places;
    private int _labelsLeft;

    private ChartRenderInputBuilder(Chart chart, ChartStrings strings, ChartRenderLimits limits, SurfaceBands? bands, bool hasOverlays, CancellationToken ct)
    {
        _chart = chart;
        _appearance = ChartAppearance.Of(chart);
        _strings = strings;
        _limits = limits;
        _bands = bands;
        _hasOverlays = hasOverlays;
        _deepKind = chart.PlotArea.Groups.Select(static group => (ChartGroupKind?)group.Kind).FirstOrDefault(static kind => kind is ChartGroupKind.Surface or ChartGroupKind.Bar3D or ChartGroupKind.Line3D or ChartGroupKind.Area3D or ChartGroupKind.Pie3D or ChartGroupKind.Surface3D);
        _ct = ct;
        _series = chart.Series;
        _pointsLeft = limits.MaxPlottedPointsPerChart;
        _labelsLeft = limits.MaxDataLabels;
    }

    /// <summary>Builds the input.</summary>
    /// <param name="chart">The chart; it is not changed.</param>
    /// <param name="strings">The texts that the file leaves to the program.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="bands">The bands of a surface after the scale of its value axis is known, for the legend.</param>
    /// <param name="hasOverlays">Whether series and points differ by more than their color (<see cref="ChartRenderOptions.ColorVisionSafe"/>).</param>
    /// <param name="ct">Cancels the build between two series and every 4,096 points.</param>
    internal static ChartRenderInput Build(Chart chart, ChartStrings? strings = null, ChartRenderLimits? limits = null, SurfaceBands? bands = null, bool hasOverlays = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chart);
        return new ChartRenderInputBuilder(chart, strings ?? ChartStrings.Default, limits ?? ChartRenderLimits.Default, bands, hasOverlays, ct).Build();
    }

    private ChartRenderInput Build()
    {
        var extended = new ChartExLayoutAdapter(_chart, _appearance, CreateLabelComposer(), Cut, _strings.MapUnavailable, _limits, _hasOverlays, _ct);
        ImmutableArray<PlottedGroup> groups = [.. _chart.PlotArea.Groups.SelectMany(group => BuildGroups(group, extended))];
        _nonFinite += extended.SkippedCount;
        ChartValues? categories = _series.Select(static series => series.Categories).FirstOrDefault(static values => values.PointCount > 0);
        int count = Math.Min(groups.SelectMany(static group => group.Series).Select(static series => series.Values.Length).DefaultIfEmpty(0).Max(), _limits.MaxPlottedPointsPerChart);
        ImmutableArray<string> labels = extended.Categories ?? (HasCategories() ? GetCategories(categories, count) : []);
        (int Before, int After) extra = GetExtraCategories(groups, count);
        return new ChartRenderInput
        {
            IsExtended = _appearance.Layout is not null,
            Groups = groups,
            Axes = [.. _chart.PlotArea.Axes.DistinctBy(static axis => axis.Role).Select(BuildAxis)],
            Categories = extra == default ? labels : [.. Enumerable.Repeat(string.Empty, extra.Before), .. labels, .. Enumerable.Repeat(string.Empty, extra.After)],
            ExtraCategories = extra,
            CategoryLevels = extended.Categories is not null ? [] : extra.Before == 0 ? GetLevels(categories, count) : [.. GetLevels(categories, count).Select(level => level.Select(item => item with { Start = item.Start + extra.Before }).ToImmutableArray())],

            // Only the places on a date axis come from them.
            CategoryNumbers = categories is { IsNumeric: true } && _chart.PlotArea.Axes.Any(static axis => axis.Kind == AxisKind.Date) ? ReadNumbers(categories, count) : default,
            Date1904 = _chart.Date1904,
            Title = BuildTitle(),
            Legend = _chart.Legend is { } legend ? BuildLegend(legend) : null,
            DataTable = _chart.PlotArea.DataTable is { } table ? BuildDataTable(table, groups, labels) : null,
            ChartArea = ChartAutomaticFormat.Structure(_appearance, ChartFormatRole.ChartArea).With(ChartAutomaticFormat.Declared(_chart.Format)),
            PlotArea = (_deepKind is not null ? ChartElementStyle.None : ChartAutomaticFormat.Structure(_appearance, ChartFormatRole.PlotArea)).With(ChartAutomaticFormat.Declared(_chart.PlotArea.Format)),
            Space = BuildSpace(),
            Theme = _chart.ThemeOverride is null && _chart.ColorMapOverride is null ? null : _appearance.Theme,
            PlotLayout = _chart.PlotArea.Layout,
            LeavesRoomForLabels = _chart.PlotArea.Groups.Any(LeavesRoomForLabels),
            HasRoundedCorners = _chart.RoundedCorners,
            BlankCount = _blanks,
            NonFiniteCount = _nonFinite,
            LimitHits = [.. _hits.Select(static hit => new ChartLimitHit(hit.Key, hit.Value.Limit, hit.Value.Actual))],
            Limits = _limits,
            HasClampedBins = extended.HasClampedBins,
        };
    }

    // A trendline that goes on for more than half a category after the last one, or for a whole one before the first, gets categories, as measured in PowerPoint.
    private (int Before, int After) GetExtraCategories(ImmutableArray<PlottedGroup> groups, int count)
    {
        ChartAxis? primary = _chart.PlotArea.Axes.FirstOrDefault(static axis => axis.Role == AxisRole.PrimaryCategory);
        bool hasOwnSecondary = _chart.PlotArea.Axes.Any(static axis => axis is { Role: AxisRole.SecondaryCategory, IsDeleted: false });
        double before = 0;
        double after = 0;
        foreach (PlottedSeries series in groups.Where(group => !group.IsSecondary || !hasOwnSecondary).SelectMany(static group => group.Series))
        {
            foreach (TrendlineSpec line in series.Trendlines.Select(static line => line.Spec).Where(static line => line.Type != TrendlineType.MovingAverage))
            {
                before = Math.Max(before, Math.Floor(line.Backward));
                after = Math.Max(after, Math.Ceiling(line.Forward - 0.5) - (count - series.Values.Length));
            }
        }

        // A date axis has a scale of its own.
        double room = Math.Max(0, _limits.MaxPlottedPointsPerChart - count);
        return primary?.Kind == AxisKind.Category && count > 0 ? ((int)Math.Min(before, room / 2), (int)Math.Min(after, room / 2)) : default;
    }

    // Measured in PowerPoint: one series is enough that has a label and none, also none that is hidden, with a place inside of the slices. The labels of rings have no places, and all count.
    private bool LeavesRoomForLabels(ChartGroup group)
    {
        return ChartKindCapabilities.IsPieFamily(group.Kind)
            && group.Series.Any(series => _plotted.TryGetValue(series.Index, out PlottedSeries? plotted) && plotted.Labels is not null && (group.Kind == ChartGroupKind.Doughnut || !HasLabelInside(series)));
    }

    private static bool HasLabelInside(ChartSeries series)
    {
        DataLabelSettings? settings = series.DataLabels ?? series.GroupOrNull?.DataLabels;
        return IsInside(settings) || series.DataLabels?.LabelList.All.Any(IsInside) == true;

        static bool IsInside(DataLabelProperties? labels)
        {
            return labels is { IsDeleted: false, Position: DataLabelPosition.Center or DataLabelPosition.InsideEnd };
        }
    }

    private ImmutableArray<PlottedGroup> BuildGroups(ChartGroup group, ChartExLayoutAdapter extended)
    {
        PlottedGroup plotted = BuildGroup(group);
        if (group is not ExtendedChartGroup layout)
        {
            return [plotted];
        }

        // The legend shows what the layout has made of the series.
        int cutLabels = 0;
        ImmutableArray<PlottedGroup> groups = extended.Adapt(layout, plotted, ref _labelsLeft, ref cutLabels);
        HitLabels(cutLabels);
        if (extended.TreeLimit is { } limit)
        {
            Hit(limit.Name, limit.Value, limit.Actual - limit.Value);
        }

        if (extended.MapLimit is { } points)
        {
            Hit(points.Name, points.Value, points.Actual - points.Value);
        }

        foreach (PlottedSeries series in groups[0].Series)
        {
            _plotted[series.Index] = series;
            if (groups[0].Options is HierarchyOptions hierarchy)
            {
                _trees[series.Index] = hierarchy.Tree;
            }
        }

        return groups;
    }

    private DataLabelTextComposer CreateLabelComposer()
    {
        return new DataLabelTextComposer(_appearance, _chart.TextFormat, Cut, (item, point) =>
        {
            ChartGroup group = _series.First(series => series.Index == item.Index).Group;
            (ChartLegendKeyKind kind, ChartElementStyle keyStyle, PlottedMarker? symbol) = GetPointKey(group, item, point);
            return new DataLabelKey(kind, keyStyle, symbol);
        });
    }

    private ChartSpaceInput? BuildSpace()
    {
        if (_deepKind is not { } kind || ChartSpaceInput.Take(_chart, kind) is not { } space)
        {
            return null;
        }

        return space with { Floor = BuildWall(_chart.Floor, ChartFormatRole.Floor), SideWall = BuildWall(_chart.SideWall, ChartFormatRole.Wall), BackWall = BuildWall(_chart.BackWall, ChartFormatRole.Wall) };
    }

    private ChartWallInput BuildWall(ChartSurface wall, ChartFormatRole role)
    {
        return new ChartWallInput(ChartAutomaticFormat.Structure(_appearance, role).With(ChartAutomaticFormat.Declared(wall.Format)), Math.Clamp(wall.Thickness ?? 0, 0, 100), wall.PictureOptions);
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
                _ = _hits.TryAdd(nameof(ChartRenderLimits.MaxSeriesPerChart), (_limits.MaxSeriesPerChart, _chart.Series.Count));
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
            SurfaceBands = group is SurfaceChartGroup ? _bands : null,
            BandStyles = group is SurfaceChartGroup && _bands is { } bands ? [.. Enumerable.Range(0, bands.Count).Select(band => GetBandStyle(group, band, bands.Count))] : [],
        };
    }

    private PlottedSeries BuildSeries(ChartSeries series, ChartGroup group, IChartFamilyRenderer? renderer)
    {
        ChartValues source = group is ExtendedChartGroup extended ? ChartDataLayout.GetMain(series, ChartDataLayout.GetShape(extended)) ?? series.Values : series.Values;
        int count = source.PointCount;
        if (count > _pointsLeft)
        {
            Hit(nameof(ChartRenderLimits.MaxPlottedPointsPerChart), _limits.MaxPlottedPointsPerChart, count - _pointsLeft);
            count = _pointsLeft;
        }

        _pointsLeft -= count;
        double[] values = new double[count];
        var states = new ChartPointState[count];
        ChartPointState blank = group is ExtendedChartGroup ? ChartPointState.Gap : GetBlankState(group.Kind);
        ChartPointState error = _chart.DisplayNotAvailableAsBlank == true ? blank : ChartPointState.Bridge;
        for (int i = 0; i < count; i++)
        {
            ThrowIfCancelled(i);
            ChartValue value = source.GetOrBlank(i);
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
        bool varies = group is not ExtendedChartGroup && AutomaticColorResolver.VariesByPoint(_chart, group);
        ChartElementStyle declared = ChartAutomaticFormat.Declared(series.Format);
        bool isXy = group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        ChartElementStyle style = ChartAutomaticFormat.Series(_appearance, isLine, series.Index).With(declared);
        PlottedMarker? marker = BuildMarker(series, group, series.Index, style);
        int palette = varies ? Math.Min(group.Kind == ChartGroupKind.OfPie ? count + 1 : count, MaxPalette) : 0;
        ImmutableArray<PlottedMarker?> markers = marker is null ? [] : [.. Enumerable.Range(0, palette).Select(point => BuildMarker(series, group, point, style))];
        var plotted = new PlottedSeries
        {
            Index = series.Index,
            Position = GetPosition(series),
            Name = Cut(series.GetEffectiveName()),
            Values = values,
            States = ImmutableArray.Create(states),
            X = isXy && series.XValues.PointCount > 0 ? ReadNumbers(series.XValues, count) : default,
            HasTextX = isXy && series.XValues is { PointCount: > 0, IsNumeric: false },
            Sizes = series.BubbleSizes is { PointCount: > 0 } sizes ? ReadNumbers(sizes, count) : default,
            Declared = declared,
            Style = style,
            Palette = [.. Enumerable.Range(0, palette).Select(point => ChartAutomaticFormat.Series(_appearance, isLine, point))],
            Marker = marker,
            MarkerPalette = markers,
            Points = series.PointFormats.Where(point => point.Index < count).ToImmutableSortedDictionary(
                static point => point.Index,
                point => new PlottedPointFormat(ChartAutomaticFormat.Declared(point.Format), BuildMarker(point.Marker, markers.IsEmpty ? marker : markers[point.Index % markers.Length]))),
            Options = renderer?.TakeSeries(series),
        };
        if (_hasOverlays && group is not SurfaceChartGroup)
        {
            plotted = ColorVisionSafeOverlays.Apply(plotted, Math.Max(0, plotted.Position), isLine, ChartAutomaticFormat.Color(_appearance, series.Index));
        }

        if (group is ExtendedChartGroup)
        {
            return plotted;
        }

        DataLabelTextComposer labels = CreateLabelComposer();
        var analysis = new ChartAnalysisReader(_appearance, _chart.TextFormat);
        if (Math.Max(series.Trendlines.Count, series.ErrorBars.Count) is > ChartAnalysisReader.MaxPerSeries and var lines)
        {
            Hit("MaxTrendlinesPerSeries", ChartAnalysisReader.MaxPerSeries, lines - ChartAnalysisReader.MaxPerSeries);
        }

        int cutLabels = 0;
        DataLabelSeriesInput? composed = labels.Compose(series, plotted, _chart.ShowDataLabelsOverMaximum, ref _labelsLeft, ref cutLabels, _ct);
        HitLabels(cutLabels);
        return plotted with
        {
            Labels = composed,
            Trendlines = analysis.ReadTrendlines(series),
            ErrorBars = analysis.ReadErrorBars(series, count),
        };
    }

    private int GetPosition(ChartSeries series)
    {
        if (_places is null)
        {
            _places = new Dictionary<ChartSeries, int>(ReferenceEqualityComparer.Instance);
            foreach (ChartSeries item in _chart.Series)
            {
                _places[item] = _places.Count;
            }
        }

        return _places.GetValueOrDefault(series, -1);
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

    // The points of a scatter or bubble chart have no names, which are a string for each of them.
    private bool HasCategories()
    {
        return _chart.PlotArea.DataTable is not null
            || _chart.PlotArea.Axes.Any(static axis => axis.Kind != AxisKind.Value)
            || !_chart.PlotArea.Groups.All(static group => group is ScatterChartGroup or BubbleChartGroup);
    }

    private ImmutableArray<string> GetCategories(ChartValues? source, int count)
    {
        string[] labels = new string[count];
        string? own = _chart.PlotArea.Axes.FirstOrDefault(static axis => axis.Role == AxisRole.PrimaryCategory)?.NumberFormat is { SourceLinked: false } format ? format.FormatCode : null;
        var code = NumberFormatCode.Parse(own ?? source?.FormatCode ?? "General");
        for (int i = 0; i < count; i++)
        {
            ThrowIfCancelled(i);
            ChartValue value = source?.GetOrBlank(i) ?? ChartValue.Blank;
            string text = own is not null && value.Kind == ChartValueKind.Number ? NumberFormatter.Format(value.Number, code, NumberFormatContext.Default).Text : Format(value, code);
            labels[i] = text.Length > 0 ? Cut(text) : source is null ? (i + 1).ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        return ImmutableArray.Create(labels);
    }

    private ImmutableArray<ImmutableArray<CategoryGroup>> GetLevels(ChartValues? source, int count)
    {
        ImmutableArray<ImmutableArray<CategoryGroup>>.Builder levels = ImmutableArray.CreateBuilder<ImmutableArray<CategoryGroup>>();
        for (int level = 1; level < (source?.LevelCount ?? 0); level++)
        {
            int[] starts = source!.Content.GetGroupStarts(level);
            ImmutableArray<CategoryGroup>.Builder groups = ImmutableArray.CreateBuilder<CategoryGroup>();
            int last = Math.Min(count, starts.Length);
            for (int first = 0; first < last;)
            {
                ThrowIfCancelled(first);
                int end = first + 1;
                while (end < last && starts[end] == starts[first])
                {
                    end++;
                }

                groups.Add(new CategoryGroup(level, first, end - first, source.Content.GetText(starts[first], level) is { Length: > 0 } text ? Cut(text) : null));
                first = end;
            }

            levels.Add(groups.ToImmutable());
        }

        return levels.ToImmutable();
    }

    private static string Format(ChartValue value, NumberFormatCode code)
    {
        return value.Kind == ChartValueKind.Number
            ? NumberFormatter.Format(value.Number, value.FormatCode is { } own ? NumberFormatCode.Parse(own) : code, NumberFormatContext.Default).Text
            : value.ToString();
    }

    // Lines have symbols unless the series says none, whatever the group says of them, as measured in PowerPoint.
    private PlottedMarker? BuildMarker(ChartSeries series, ChartGroup group, int color, ChartElementStyle style)
    {
        if (!AutomaticColorResolver.IsDrawnAsLines(group))
        {
            return null;
        }

        PlottedMarker automatic = ChartAutomaticFormat.Marker(_appearance, color);
        return series.Marker is null ? automatic with { Size = AutomaticChartFormatting.MarkerSizeOf(style.Line?.Width ?? default) } : BuildMarker(series.Marker, automatic);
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

        // Measured in PowerPoint: a text is larger than that of the chart, except a rich one whose first paragraph has no default formatting, not even an empty one.
        ChartTitle? title = _chart.Title;
        ChartTextStyle style = ChartAutomaticFormat.Title(_appearance, title?.TextFormat, _chart.TextFormat);
        ChartTextInput input;
        if (title?.Text?.Rich is { } rich)
        {
            input = CutRich(new ChartTextInput(rich, GetRichStyle(rich, title, style)));
        }
        else
        {
            bool isPlaceholder = title?.Text is null or { Kind: ChartTextKind.None } && (_series.Count != 1 || _appearance.Layout is not null);

            input = new ChartTextInput(Cut(isPlaceholder ? _strings.ChartTitle : text), style);
        }

        return new ChartTitleInput(input, title?.Overlay == true, title?.Layout, title is null ? ChartElementStyle.None : ChartAutomaticFormat.Declared(title.Format)) { Alignment = title?.SideAlignment ?? ChartSideAlignment.Center };
    }

    private ChartTextStyle GetRichStyle(PowerSharp.RichText.TextBody rich, ChartTitle title, ChartTextStyle style)
    {
        ColorSpec color = _appearance.Layout is null ? _appearance.TextColor(ChartTextRole.Other) : ColorSpec.FromScheme(SchemeColor.Text1);
        return rich.Paragraphs.Count > 0 && rich.Paragraphs[0].Properties.DefaultRunPropertiesOrNull is not null
            ? style
            : new ChartTextStyle(18, false, Fill.Solid(color), title.TextFormat);
    }

    private ChartTitleInput BuildAxisTitle(ChartTitle title, string? automatic = null)
    {
        ChartTextStyle style = ChartAutomaticFormat.Text(_appearance, ChartTextRole.AxisTitle, title.TextFormat, _chart.TextFormat);
        ChartTextInput input = title.Text?.Rich is { } rich
            ? CutRich(new ChartTextInput(rich, GetRichStyle(rich, title, style)))
            : new ChartTextInput(
                title.Text is { Kind: not ChartTextKind.None } text ? Cut(text.PlainText) : automatic ?? _strings.AxisTitle,
                style);
        return new ChartTitleInput(input, title.Overlay, title.Layout, ChartAutomaticFormat.Declared(title.Format));
    }

    private ChartLegendInput BuildLegend(Legend legend)
    {
        ChartTextStyle text = ChartAutomaticFormat.Text(_appearance, ChartTextRole.Other, legend.TextFormat, _chart.TextFormat);
        var overrides = legend.Overrides.ToDictionary(static entry => entry.Index);
        var series = _series.DistinctBy(static item => item.Index).ToDictionary(static item => item.Index);
        ImmutableArray<ChartLegendEntryInput>.Builder entries = ImmutableArray.CreateBuilder<ChartLegendEntryInput>();
        IReadOnlyList<LegendItem> items = LegendEntryEnumerator.GetEntries(_chart, legend, _bands);
        _bandCount = items.Count(static item => item.Source == LegendItemSource.SurfaceBand);
        foreach (LegendItem item in LegendItemOrdering.Order(_chart, items, legend.Position is LegendPosition.Left or LegendPosition.Right or LegendPosition.TopRight))
        {
            _ct.ThrowIfCancellationRequested();
            if (entries.Count >= _limits.MaxLegendEntries)
            {
                Hit(nameof(ChartRenderLimits.MaxLegendEntries), _limits.MaxLegendEntries, items.Count - _limits.MaxLegendEntries);
                break;
            }

            ChartTextStyle own = overrides.TryGetValue(item.EntryIndex, out LegendEntry? entry) && entry.TextFormat is { } format
                ? ChartAutomaticFormat.Text(_appearance, ChartTextRole.Other, format, legend.TextFormat, _chart.TextFormat)
                : text;
            (ChartLegendKeyKind key, ChartElementStyle style, PlottedMarker? marker) = GetKey(item, series);
            entries.Add(new ChartLegendEntryInput(item, new ChartTextInput(Cut(GetText(item)), own) { Alignment = PowerSharp.RichText.TextAlignment.Left }, key, style, marker));
        }

        return new ChartLegendInput(legend.Position, legend.Overlay, legend.Layout, ChartAutomaticFormat.Declared(legend.Format), text, entries.ToImmutable(), items.Count(static item => item.IsDeleted)) { Alignment = legend.SideAlignment ?? ChartSideAlignment.Center };
    }

    private (ChartLegendKeyKind Kind, ChartElementStyle Style, PlottedMarker? Marker) GetKey(LegendItem item, Dictionary<int, ChartSeries> series)
    {
        if (item.SeriesIndex is not { } index || !series.TryGetValue(index, out ChartSeries? source) || !_plotted.TryGetValue(index, out PlottedSeries? plotted))
        {
            return (ChartLegendKeyKind.Square, ChartElementStyle.None, null);
        }

        if (item is { Source: LegendItemSource.Trendline, TrendlineIndex: { } trendline })
        {
            return (ChartLegendKeyKind.Line, ChartAnalysisReader.GetStyle(_appearance, source.Trendlines[trendline]), null);
        }

        if (item.Source == LegendItemSource.SurfaceBand)
        {
            // Bands are the first entries of a surface.
            return (ChartLegendKeyKind.Square, GetBandStyle(source.Group, item.EntryIndex, _bandCount), null);
        }

        if (item.Source == LegendItemSource.ColorScale)
        {
            return (ChartLegendKeyKind.Gradient, plotted.Style with { Fill = GetColorScale(plotted) }, null);
        }

        int? point = item.Source switch
        {
            LegendItemSource.WaterfallIncrease or LegendItemSource.WaterfallDecrease or LegendItemSource.WaterfallTotal => null,
            LegendItemSource.Branch => FindBranch(index, item.PointIndex),
            _ => item.PointIndex,
        };
        if (item.Source is LegendItemSource.WaterfallIncrease or LegendItemSource.WaterfallDecrease or LegendItemSource.WaterfallTotal && !plotted.Palette.IsEmpty)
        {
            return (ChartLegendKeyKind.Square, plotted.Palette[item.Source - LegendItemSource.WaterfallIncrease].With(plotted.Declared), null);
        }

        return GetPointKey(source.Group, plotted, point);
    }

    // The points of a hierarchy are its nodes.
    private int? FindBranch(int series, int? row)
    {
        if (_trees.TryGetValue(series, out ChartHierarchy? tree))
        {
            for (int i = 0; i < tree.Nodes.Length; i++)
            {
                if (tree.Nodes[i].Parent < 0 && tree.Nodes[i].Row == row)
                {
                    return i;
                }
            }
        }

        return null;
    }

    private static (ChartLegendKeyKind Kind, ChartElementStyle Style, PlottedMarker? Marker) GetPointKey(ChartGroup group, PlottedSeries plotted, int? index)
    {
        (ChartElementStyle style, PlottedMarker? marker) = index is { } point ? ChartFormatCache.Resolve(plotted, point) : (plotted.Style, plotted.Marker);
        return IsLine(group) ? GetLineKey(style, marker)
            : group.Kind == ChartGroupKind.Bubble ? (ChartLegendKeyKind.Circle, style, null)
            : (ChartLegendKeyKind.Square, style, null);
    }

    // The text of a color scale is the range of its values, which the model leaves to the drawing.
    private string GetText(LegendItem item)
    {
        if (item.Source != LegendItemSource.ColorScale || item.SeriesIndex is not { } index || !_plotted.TryGetValue(index, out PlottedSeries? plotted))
        {
            return _strings.GetText(item);
        }

        double[] values = [.. plotted.Values.ToArray().Where(static value => !double.IsNaN(value))];
        var code = NumberFormatCode.Parse(_series.First(series => series.Index == index).Values.FormatCode ?? "General");
        return values.Length == 0 ? string.Empty : Format(values.Min()) + " \u2013 " + Format(values.Max());

        string Format(double value)
        {
            return NumberFormatter.Format(value, code, NumberFormatContext.Default).Text;
        }
    }

    private GradientFill GetColorScale(PlottedSeries plotted)
    {
        ValueColorScale? scale = (_series.First(series => series.Index == plotted.Index).Extended as RegionMapSettings)?.ValueColors;
        return new RegionMapColors(scale, ChartAutomaticFormat.Color(_appearance, plotted.Index), _appearance.Theme, plotted.Values.Span).GetGradient();
    }

    // The bands of a wireframe are lines.
    private ChartElementStyle GetBandStyle(ChartGroup group, int band, int count)
    {
        var surface = group as SurfaceChartGroup;
        ChartElementStyle automatic = ChartAutomaticFormat.Band(_appearance, band, count);
        if (surface?.Wireframe == true)
        {
            automatic = new ChartElementStyle(null, ChartAutomaticFormat.Structure(_appearance, ChartFormatRole.Lines).Line! with { Fill = automatic.Fill });
        }

        // Without a format of its own a band has that of the first series, as measured in PowerPoint.
        if (group.Series is [var first, ..])
        {
            automatic = automatic.With(ChartAutomaticFormat.Declared(first.Format));
        }

        return surface?.BandFormats.FirstOrDefault(format => format.Index == band) is { } own ? automatic.With(ChartAutomaticFormat.Declared(own.Format)) : automatic;
    }

    // Without a line only the symbol is left, which has the place of a square.
    private static (ChartLegendKeyKind Kind, ChartElementStyle Style, PlottedMarker? Marker) GetLineKey(ChartElementStyle style, PlottedMarker? marker)
    {
        return (style.Line?.Fill is null or NoFill ? ChartLegendKeyKind.Marker : ChartLegendKeyKind.Line, style, marker);
    }

    private ChartDataTableInput BuildDataTable(ChartDataTable table, ImmutableArray<PlottedGroup> groups, ImmutableArray<string> labels)
    {
        ChartTextStyle text = ChartAutomaticFormat.Text(_appearance, ChartTextRole.Other, table.TextFormat, _chart.TextFormat);
        int columns = Math.Min(labels.Length, _limits.MaxDataTableColumns);
        if (columns < labels.Length)
        {
            Hit(nameof(ChartRenderLimits.MaxDataTableColumns), columns, labels.Length - columns);
        }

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
            (ChartLegendKeyKind key, ChartElementStyle style, PlottedMarker? marker) = IsLine(series.Group) ? GetLineKey(plotted.Style, plotted.Marker) : (ChartLegendKeyKind.Square, plotted.Style, null);
            rows.Add(new ChartDataRowInput(new ChartTextInput(plotted.Name, text), cells, key, style, marker));
        }

        return new ChartDataTableInput(
            table.ShowHorizontalBorder,
            table.ShowVerticalBorder,
            table.ShowOutline,
            table.ShowLegendKeys,
            ChartAutomaticFormat.Structure(_appearance, ChartFormatRole.DataTable).With(ChartAutomaticFormat.Declared(table.Format)),
            text,
            [.. labels.Take(columns).Select(label => new ChartTextInput(label, text))],
            rows.ToImmutable());
    }

    // As in PowerPoint, areas reach from edge to edge of the plot area when the file does not say where the axis crosses, unless another kind shares the axis.
    private CrossBetween GetDefaultCrossing(ChartAxis axis)
    {
        ChartGroup[] groups = [.. _chart.PlotArea.Groups.Where(group => group.Axes.Contains(axis))];
        return groups.Length > 0 && Array.TrueForAll(groups, static group => group is AreaChartGroup) ? CrossBetween.MidpointOfCategory : CrossBetween.Between;
    }

    private ChartAxisInput BuildAxis(ChartAxis axis)
    {
        bool isPercent = axis.Kind == AxisKind.Value && _chart.PlotArea.Groups.Any(group => group is ExtendedChartGroup extended ? extended.Layout == ExtendedChartLayout.Pareto && axis.Role == AxisRole.SecondaryValue : group.Axes.Contains(axis) && IsPercent(group));

        // The bins of a histogram are counted, whatever the format of the values.
        string? source = _series.FirstOrDefault(series => series.Group.Axes.Contains(axis) && !IsCounted(series))?.Values.FormatCode;
        return new ChartAxisInput
        {
            Role = axis.Role,
            Kind = axis.Kind,
            // The names of the rows are beside the chart, whatever the file says about their axis.
            Position = axis.Role == AxisRole.Series ? AxisPosition.Right : GetPosition(axis),
            IsDeleted = axis.IsDeleted,
            Options = new AxisScaleOptions
            {
                Minimum = axis.Scaling.Minimum,
                Maximum = axis.Scaling.Maximum,
                LogBase = axis.Scaling.IsLogBaseValid ? axis.Scaling.LogBase : null,
                IsReversed = axis.Scaling.Orientation == AxisOrientation.MaxMin || (axis.Role == AxisRole.PrimaryCategory && _appearance.Layout == ExtendedChartLayout.Funnel),
                MajorUnit = axis.MajorUnit,
                MinorUnit = axis.MinorUnit,
                BaseTimeUnit = axis.BaseTimeUnit,
                MajorTimeUnit = axis.MajorTimeUnit,
                MinorTimeUnit = axis.MinorTimeUnit,
                // The shares of a Pareto line have a percent format in addition to their unit, which would count twice.
                DisplayUnitDivisor = axis.DisplayUnits is { } units && !(isPercent && _appearance.Layout is not null) ? DisplayUnitDivisors.Of(units.BuiltIn, units.Custom) : 1,
            },
            CrossBetween = axis.CrossBetween ?? axis.CrossAxis?.CrossBetween ?? GetDefaultCrossing(axis),
            Crosses = _appearance.Layout is not null && axis.Role == AxisRole.SecondaryValue ? AxisCrosses.Maximum : _appearance.Layout is not null ? AxisCrosses.Minimum : axis.Crosses,
            CrossesAt = axis.CrossesAt,
            Labels = axis.TickLabelPosition,
            Text = ChartAutomaticFormat.Text(_appearance, ChartTextRole.Other, axis.TextFormat, _chart.TextFormat),
            Style = ChartAutomaticFormat.Structure(_appearance, axis.Kind == AxisKind.Value ? ChartFormatRole.ValueAxis : ChartFormatRole.Axis).With(ChartAutomaticFormat.Declared(axis.Format)),
            FormatCode = ValueTickLabeler.GetFormatCode(axis.NumberFormat?.FormatCode, axis.NumberFormat?.SourceLinked ?? true, source, isPercent),
            Title = axis.Title is { } title ? BuildAxisTitle(title) : null,
            UnitLabel = axis is { Kind: AxisKind.Value, DisplayUnits: { Label: { } label } shown } ? BuildAxisTitle(label, _strings.DisplayUnits.GetName(shown.BuiltIn, shown.Custom)) : null,
            MajorMark = axis.MajorTickMark,
            MinorMark = axis.MinorTickMark,
            MajorGrid = BuildLines(axis.MajorGridlines, ChartFormatRole.MajorGridlines),
            MinorGrid = BuildLines(axis.MinorGridlines, ChartFormatRole.MinorGridlines),
            LabelSkip = axis.TickLabelSkip is > 0 and var labelSkip ? labelSkip : null,
            MarkSkip = axis.TickMarkSkip is > 0 and var markSkip ? markSkip : null,
            LabelAlignment = axis.LabelAlignment,
            LabelOffset = axis.LabelOffset,
            JoinsLevels = axis.NoMultiLevelLabels,
        };
    }

    // The file has no sides for the axes of an extended chart: values are at the left, and only a funnel lists its categories there.
    private AxisPosition GetPosition(ChartAxis axis)
    {
        return _appearance.Layout is not { } layout ? axis.Position
            : axis.Role == AxisRole.SecondaryValue ? AxisPosition.Right
            : axis.Kind == AxisKind.Value != (layout == ExtendedChartLayout.Funnel) ? AxisPosition.Left
            : AxisPosition.Bottom;
    }

    private static bool IsCounted(ChartSeries series)
    {
        return (series.Extended as HistogramBinning ?? (series.Extended as ParetoSettings)?.Binning) is { IsUnbinned: false, Mode: not HistogramBinMode.ByCategory };
    }

    private ChartElementStyle? BuildLines(ChartLines? lines, ChartFormatRole role)
    {
        return lines is null ? null : ChartAutomaticFormat.Structure(_appearance, role).With(ChartAutomaticFormat.Declared(lines.Format)) with { Fill = null };
    }

    private static bool IsPercent(ChartGroup group)
    {
        ChartGroupDescriptor descriptor = group.Descriptor;
        return descriptor.BarGrouping == BarGrouping.PercentStacked || descriptor.LineGrouping == LineGrouping.PercentStacked;
    }

    private static bool IsLine(ChartGroup group)
    {
        return AutomaticColorResolver.IsDrawnAsLines(group);
    }

    private string Cut(string text)
    {
        if (text.Length <= _limits.MaxLabelTextLength)
        {
            return text;
        }

        long longest = _hits.TryGetValue(nameof(ChartRenderLimits.MaxLabelTextLength), out (long, long Actual) known) ? known.Actual : 0;
        _hits[nameof(ChartRenderLimits.MaxLabelTextLength)] = (_limits.MaxLabelTextLength, Math.Max(longest, text.Length));
        int length = _limits.MaxLabelTextLength - 1;
        return string.Concat(text.AsSpan(0, length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length), "\u2026");
    }

    // A rich text that is too long is drawn plain.
    private ChartTextInput CutRich(ChartTextInput input)
    {
        return input.Text.Length <= _limits.MaxLabelTextLength ? input : new ChartTextInput(Cut(input.Text), input.Style);
    }

    // The series cut one after the other, so that what is over the limit adds up.
    private void Hit(string name, long limit, long over)
    {
        _hits[name] = (limit, (_hits.TryGetValue(name, out (long, long Actual) known) ? known.Actual : limit) + over);
    }

    private void HitLabels(int cut)
    {
        if (cut > 0)
        {
            Hit(nameof(ChartRenderLimits.MaxDataLabels), _limits.MaxDataLabels, cut);
        }
    }

    private void ThrowIfCancelled(int index)
    {
        if (index % 4096 == 0)
        {
            _ct.ThrowIfCancellationRequested();
        }
    }
}
