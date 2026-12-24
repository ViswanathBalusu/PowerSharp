// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Charts;

/// <summary>What a treemap or sunburst draws.</summary>
/// <param name="Tree">The nodes; the number of a node is the point of the series.</param>
/// <param name="ParentLabels">Where a treemap has the names of its branches.</param>
internal sealed record HierarchyOptions(ChartHierarchy Tree, ParentLabelLayout ParentLabels);

/// <summary>What the number of a label of a box stands for.</summary>
internal enum BoxMarkKind
{
    /// <summary>A value inside of the whiskers, an outlier or the mean, which are symbols in the middle.</summary>
    Symbol = 0,

    /// <summary>The end of a whisker.</summary>
    Whisker = 1,

    /// <summary>A quartile or the median.</summary>
    Box = 2,
}

/// <summary>A number of a box that has a label.</summary>
internal readonly record struct BoxMark(int Category, BoxMarkKind Kind, double Value);

/// <summary>The boxes of a series.</summary>
/// <param name="Boxes">The numbers by category, <see langword="null"/> for one without values.</param>
/// <param name="ShowsMeanLine">Whether a line joins the means.</param>
/// <param name="ShowsMeans">Whether each mean has a symbol.</param>
/// <param name="ShowsInnerPoints">Whether the values between the ends of the whiskers have symbols.</param>
/// <param name="ShowsOutliers">Whether the outliers have symbols.</param>
/// <param name="Marks">The numbers with labels; the point of a label is an index in them.</param>
internal sealed record BoxSeriesOptions(ImmutableArray<BoxStatistics?> Boxes, bool ShowsMeanLine, bool ShowsMeans, bool ShowsInnerPoints, bool ShowsOutliers, ImmutableArray<BoxMark> Marks);

/// <summary>The group of the line of a Pareto chart.</summary>
/// <param name="Line">The format of the line.</param>
internal sealed record ParetoLineOptions(ChartElementStyle Line);

/// <summary>The gap between the shapes of an extended chart in percent of their width.</summary>
internal sealed record ExtendedGapOptions(int GapWidth);

/// <summary>
/// Turns the group of an extended chart into groups that the frame, the axes and the labels of all charts understand (T17.21.01, SR-CHR-050, SR-CHR-051): the points become bins, nodes, boxes or running
/// totals. Only a box plot shows more than one series, as in PowerPoint; the others show the first one that is not hidden.
/// </summary>
internal sealed class ChartExLayoutAdapter(Chart chart, ChartAppearance appearance, DataLabelTextComposer labels, Func<string, string> cut, string mapNote, ChartRenderLimits limits, bool hasOverlays, CancellationToken ct)
{
    // More colors than this are not told apart.
    private const int MaxPalette = 4096;

    // The gaps of a file that has none, those of the charts that PowerPoint was seen to write.
    private const int WideGap = 50;
    private const int NarrowGap = 6;

    // A region that the data does not name.
    private static readonly ColorSpec s_noData = ColorSpec.FromScheme(SchemeColor.Background1).AddTransform(ColorTransform.LuminanceModulation(Ratio.FromPercent(85)));

    private HistogramBins? _bins;
    private int _labelsLeft;
    private int _cutLabels;

    /// <summary>Gets the categories that the bins and boxes have, or <see langword="null"/> when they are those of the data.</summary>
    internal ImmutableArray<string>? Categories { get; private set; }

    /// <summary>Gets the number of sizes of a hierarchy that are not greater than 0 (PS1710).</summary>
    internal int SkippedCount { get; private set; }

    /// <summary>Gets the limit that cut a hierarchy, or <see langword="null"/>.</summary>
    internal ChartLimitHit? TreeLimit { get; private set; }

    /// <summary>Gets the limit that cut the outlines of a map, or <see langword="null"/>.</summary>
    internal ChartLimitHit? MapLimit { get; private set; }

    /// <summary>Gets a value indicating whether a histogram had too many bins (PS1712).</summary>
    internal bool HasClampedBins { get; private set; }

    /// <summary>Adapts a group.</summary>
    /// <param name="group">The group of the model.</param>
    /// <param name="raw">The group with the values of the file.</param>
    /// <param name="labelsLeft">How many labels the chart may still have; it is lowered.</param>
    /// <param name="cutLabels">Gets the number of labels that are left out, those that would have no text too.</param>
    internal ImmutableArray<PlottedGroup> Adapt(ExtendedChartGroup group, PlottedGroup raw, ref int labelsLeft, ref int cutLabels)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(raw);
        if (raw.Series.IsEmpty)
        {
            return [raw];
        }

        ct.ThrowIfCancellationRequested();
        (_labelsLeft, _cutLabels) = (labelsLeft, 0);
        ChartSeries source = group.Series.First(series => series.Index == raw.Series[0].Index);
        PlottedSeries first = raw.Series[0];
        ImmutableArray<PlottedGroup> result = group.Layout switch
        {
            ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst => [AdaptHierarchy(raw, source, first)],
            ExtendedChartLayout.Histogram => [AdaptColumns(raw, source, first, isSorted: false)],
            ExtendedChartLayout.Pareto => AdaptPareto(raw, source, first),
            ExtendedChartLayout.BoxWhisker => [AdaptBoxes(group, raw)],
            ExtendedChartLayout.Waterfall => [AdaptWaterfall(raw, source, first)],
            ExtendedChartLayout.Funnel => [AdaptFunnel(raw, source, first)],

            // A layout that a later version adds has no settings that can be asked for.
            ExtendedChartLayout.RegionMap when AdaptMap(raw, source, first) is { } map => [map],
            _ => [raw with { Series = [first], Options = new ChartTextInput(mapNote, ChartAutomaticFormat.Text(appearance, ChartTextRole.Other, chart.TextFormat)) }],
        };
        labelsLeft = _labelsLeft;
        cutLabels += _cutLabels;
        return result;
    }

    private static DataRange? RangeOf(IEnumerable<double> values)
    {
        return values.Aggregate((DataRange?)null, static (range, value) => double.IsNaN(value) ? range : DataRange.Include(range, value));
    }

    private int GetGapWidth(int usual)
    {
        return chart.PlotArea.Axes.FirstOrDefault(static axis => axis.Role == AxisRole.PrimaryCategory)?.CategoryGapWidth ?? usual;
    }

    private ChartElementStyle GetColor(int index)
    {
        ChartElementStyle style = ChartAutomaticFormat.Series(appearance, isLine: false, index);
        return hasOverlays ? ColorVisionSafeOverlays.Apply(style, index, isLine: false, ChartAutomaticFormat.Color(appearance, index)) : style;
    }

    private PlottedSeries WithLabels(ChartSeries source, PlottedSeries plotted, IEnumerable<ChartExLabelMark> marks)
    {
        return plotted with { Labels = labels.Compose(source, plotted, marks, ref _labelsLeft, ref _cutLabels, ct) };
    }

    private PlottedGroup AdaptHierarchy(PlottedGroup raw, ChartSeries source, PlottedSeries plotted)
    {
        var tree = ChartHierarchy.Build(source.Categories.Content, plotted.Values.Span, limits.MaxHierarchyNodes, limits.MaxHierarchyDepth, ct);
        SkippedCount += tree.SkippedCount;
        if (tree.IsLimited)
        {
            TreeLimit = Math.Max(1, source.Categories.Content.LevelCount) > limits.MaxHierarchyDepth
                ? new ChartLimitHit(nameof(ChartRenderLimits.MaxHierarchyDepth), limits.MaxHierarchyDepth, source.Categories.Content.LevelCount)
                : new ChartLimitHit(nameof(ChartRenderLimits.MaxHierarchyNodes), limits.MaxHierarchyNodes, (long)limits.MaxHierarchyNodes + tree.CutRows);
        }

        PlottedSeries nodes = BranchColors.Apply(source, plotted, tree, GetColor);
        bool isTreemap = source.Extended is TreemapSettings;
        ParentLabelLayout parents = (source.Extended as TreemapSettings)?.ParentLabelLayout ?? ParentLabelLayout.None;
        var levels = source.HierarchyFormats.ToList().Where(static level => level.Label is not null).ToDictionary(static level => (level.PointIndex, level.Level), static level => level.Label);
        string? code = source.Sizes?.FormatCode;
        nodes = WithLabels(source, nodes, Enumerable.Range(0, tree.Nodes.Length).Where(node => tree.GetSize(node) > 0).Select(Mark).OfType<ChartExLabelMark>());
        return raw with { Series = [nodes], Options = new HierarchyOptions(tree, parents) };

        ChartExLabelMark? Mark(int index)
        {
            ChartHierarchyNode node = tree.Nodes[index];
            bool isLeaf = tree.GetChildren(index).IsEmpty;

            // A treemap names its branches and leaves, not what is between them.
            if (isTreemap && !isLeaf && (node.Depth > 1 || parents == ParentLabelLayout.None))
            {
                return null;
            }

            DataLabel? own = node.Level == 0 ? source.DataLabels?.LabelList.Find(node.Row) : levels.GetValueOrDefault((node.Row, node.Level));
            return new ChartExLabelMark(index, new DataLabelMark(node.Name ?? string.Empty, isLeaf ? tree.GetSize(index) : null, code, own), null)
            {
                HasInvalidPosition = ChartExLabelAdapter.GetPosition(isTreemap ? ExtendedChartLayout.Treemap : ExtendedChartLayout.Sunburst, source.DataLabels, own).IsInvalid,
                TextColor = isTreemap ? null : ChartExLabelAdapter.GetTextColor(appearance, ChartFormatCache.Resolve(nodes, index).Style.Fill),
                Alignment = isTreemap ? TextAlignment.Left : TextAlignment.Center,
            };
        }
    }

    private PlottedGroup AdaptColumns(PlottedGroup raw, ChartSeries source, PlottedSeries plotted, bool isSorted)
    {
        (ImmutableArray<string>? names, double[] values, string? code) = GetColumns(source, plotted);
        if (isSorted)
        {
            // Blank columns are the last ones; equal ones stay in their order.
            string[] all = names is { } known ? [.. known] : [.. Enumerable.Range(0, values.Length).Select(i => cut(LegendEntryTexts.GetCategory(chart, source, i)))];
            int[] order = [.. Enumerable.Range(0, values.Length).OrderByDescending(i => double.IsNaN(values[i]) ? double.NegativeInfinity : values[i])];
            values = [.. order.Select(i => values[i])];
            names = [.. order.Select(i => all[i])];
        }

        Categories ??= names;
        PlottedSeries columns = plotted with
        {
            Values = values,
            States = [.. values.Select(static value => double.IsNaN(value) ? ChartPointState.Gap : ChartPointState.Value)],
            Options = null,
        };
        columns = WithLabels(source, columns, GetBarMarks(isSorted ? ExtendedChartLayout.Pareto : ExtendedChartLayout.Histogram, source, columns, values, code, i => names is { } known ? known[i] : LegendEntryTexts.GetCategory(chart, source, i)));
        return raw with { Series = [columns], Options = new BarGroupOptions(false, GetGapWidth(0), 0, null) { Bins = _bins } };
    }

    private (ImmutableArray<string>? Names, double[] Values, string? FormatCode) GetColumns(ChartSeries source, PlottedSeries plotted)
    {
        HistogramBinning? binning = source.Extended is ParetoSettings pareto ? pareto.Binning : source.Extended as HistogramBinning;
        if (binning is null or { IsUnbinned: true })
        {
            return (null, plotted.Values.ToArray(), source.Values.FormatCode);
        }

        if (binning.Mode == HistogramBinMode.ByCategory)
        {
            (List<string> texts, int[] places) = GetDistinct(source, plotted.Values.Length);
            double[] sums = new double[texts.Count];
            for (int i = 0; i < places.Length; i++)
            {
                double value = plotted.Values.Span[i];
                sums[places[i]] += double.IsNaN(value) ? 0 : value;
            }

            return ([.. texts.Select(cut)], sums, source.Values.FormatCode);
        }

        var spec = new HistogramBinningSpec
        {
            BinWidth = binning.BinWidth is > 0 and var width && double.IsFinite(width) ? width : null,
            BinCount = binning.BinCount is > 0 and var count ? count : null,
            Closure = binning.Closure,
            Underflow = binning.Underflow,
            Overflow = binning.Overflow,
        };
        HistogramBins bins = HistogramBinner.Compute(plotted.Values.Span, spec, limits.MaxHistogramBins);
        HasClampedBins |= bins.IsClamped;
        _bins = bins;
        string? code = chart.PlotArea.Axes.FirstOrDefault(static axis => axis.Role == AxisRole.PrimaryCategory)?.NumberFormat is { SourceLinked: false } own ? own.FormatCode : null;
        return (HistogramLabels.Get(bins, binning.Closure, code), [.. bins.Bins.Select(static bin => (double)bin.Count)], null);
    }

    // The distinct names in the order in which they come first, and which of them each point has.
    private (List<string> Texts, int[] Places) GetDistinct(ChartSeries source, int count, List<string>? known = null, Dictionary<string, int>? places = null)
    {
        List<string> texts = known ?? [];
        places ??= new Dictionary<string, int>(StringComparer.Ordinal);
        int[] result = new int[count];
        bool hasNames = source.Categories.PointCount > 0;
        for (int i = 0; i < count; i++)
        {
            string text = hasNames ? LegendEntryTexts.GetCategory(chart, source, i) : "1";
            if (!places.TryGetValue(text, out int place))
            {
                place = texts.Count;
                texts.Add(text);
                places.Add(text, place);
            }

            result[i] = place;
        }

        return (texts, result);
    }

    private IEnumerable<ChartExLabelMark> GetBarMarks(ExtendedChartLayout layout, ChartSeries source, PlottedSeries plotted, double[] values, string? code, Func<int, string> getCategory)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (double.IsNaN(values[i]))
            {
                continue;
            }

            DataLabel? own = source.DataLabels?.LabelList.Find(i);
            (DataLabelPosition? position, bool isInvalid) = ChartExLabelAdapter.GetPosition(layout, source.DataLabels, own);
            yield return new ChartExLabelMark(i, new DataLabelMark(getCategory(i), values[i], code, own), position)
            {
                HasInvalidPosition = isInvalid,
                TextColor = position == DataLabelPosition.OutsideEnd ? null : ChartExLabelAdapter.GetTextColor(appearance, ChartFormatCache.Resolve(plotted, i).Style.Fill),
            };
        }
    }

    // Only cx:clear has a public description; what cx:binary holds is kept and not read (D-037).
    private RegionMapCache? ReadOutlines(RegionMapSettings settings)
    {
        if (settings.Cache is not { IsBinary: false } cache || settings.Presentation?.Blobs.TryGet(cache.Content, out IBlobSource? source) != true)
        {
            return null;
        }

        using Stream markup = source!.OpenRead();
        return RegionMapCache.Read(markup, limits.MaxMapPoints, ct);
    }

    // A map without outlines that can be read is null.
    private PlottedGroup? AdaptMap(PlottedGroup raw, ChartSeries source, PlottedSeries plotted)
    {
        if (source.Extended is not RegionMapSettings settings || ReadOutlines(settings) is not { } cache)
        {
            return null;
        }

        var points = new Dictionary<MapRegion, int>();
        for (int i = 0; i < plotted.Values.Length; i++)
        {
            string[] names = [.. Enumerable.Range(0, i < source.Categories.PointCount ? source.Categories.LevelCount : 0).Select(level => source.Categories.GetValue(i, level).ToString()).Where(static name => name.Length > 0)];
            if (cache.Find(source.EntityIds?.GetOrBlank(i).ToString(), names) is { } found)
            {
                _ = points.TryAdd(found, i);
            }
        }

        if (points.Count == 0)
        {
            return null;
        }

        MapLimit = cache.CutPoints > 0 ? new ChartLimitHit(nameof(ChartRenderLimits.MaxMapPoints), limits.MaxMapPoints, limits.MaxMapPoints + cache.CutPoints) : null;
        ReadOnlySpan<double> values = plotted.Values.Span;
        var colors = new RegionMapColors(settings.ValueColors, ChartAutomaticFormat.Color(appearance, plotted.Index), appearance.Theme, values);

        // The colors of the values are those of the map; the fill of the series is only its key. They are a scale, so that no pattern tells one from another.
        ChartElementStyle outline = plotted.Style with { Fill = null, Overlay = null };
        PlottedSeries shown = plotted with
        {
            Style = plotted.Style with { Overlay = null },
            Declared = plotted.Declared with { Fill = null },
            Palette = [.. plotted.Values.ToArray().Select(value => outline with { Fill = Fill.Solid(double.IsNaN(value) ? s_noData : colors.GetColor(value)) })],
        };
        shown = WithLabels(source, shown, GetBarMarks(ExtendedChartLayout.RegionMap, source, shown, plotted.Values.ToArray(), source.ColorValues?.FormatCode, i => LegendEntryTexts.GetCategory(chart, source, i)));
        HashSet<int> labelled = [.. shown.Labels?.Labels.Select(static label => label.Point) ?? []];
        ImmutableArray<MapRegionInput>.Builder regions = ImmutableArray.CreateBuilder<MapRegionInput>(cache.Regions.Count);
        foreach (MapRegion region in cache.Regions)
        {
            int point = points.GetValueOrDefault(region, -1);
            ChartElementStyle style = point < 0 ? outline with { Fill = Fill.Solid(s_noData) } : ChartFormatCache.Resolve(shown, point).Style;
            string name = region.Name.Length > 0 || point < 0 ? region.Name : LegendEntryTexts.GetCategory(chart, source, point);
            bool hasName = settings.RegionLabels != RegionLabelLayout.None && point >= 0 && !labelled.Contains(point) && name.Length > 0;
            regions.Add(new MapRegionInput(region, point, style, hasName
                ? new ChartTextInput(cut(name), ChartAutomaticFormat.Text(appearance, ChartTextRole.DataLabel, ChartExLabelAdapter.GetTextColor(appearance, style.Fill), chart.TextFormat))
                : null));
        }

        // A country is behind its states.
        return raw with
        {
            Series = [shown],
            Options = new RegionMapOptions([.. regions.OrderBy(static region => region.Point >= 0)], settings.Projection, settings.Area == RegionMapArea.DataOnly, settings.RegionLabels == RegionLabelLayout.ShowAll),
        };
    }

    private ImmutableArray<PlottedGroup> AdaptPareto(PlottedGroup raw, ChartSeries source, PlottedSeries plotted)
    {
        PlottedGroup columns = AdaptColumns(raw, source, plotted, isSorted: true);
        if (source.Extended is ParetoSettings { HasLine: false } or ParetoSettings { Line.IsHidden: true })
        {
            return [columns];
        }

        double[] values = [.. columns.Series[0].Values.ToArray().Select(static value => double.IsNaN(value) ? 0 : value)];
        double total = values.Sum();
        double sum = 0;
        double[] shares = [.. values.Select(value => (sum += value) / (total != 0 ? total : 1))];
        ChartElementStyle style = ChartAutomaticFormat.ParetoLine(appearance);
        style = source.Extended is ParetoSettings settings ? style.With(ChartAutomaticFormat.Declared(settings.LineFormat)) : style;
        PlottedSeries line = columns.Series[0] with { Values = shares, States = ImmutableArray.Create(new ChartPointState[shares.Length]), Style = style, Points = ImmutableSortedDictionary<int, PlottedPointFormat>.Empty, Labels = null };
        return [columns, raw with { IsSecondary = true, Stacking = AxisStacking.Percent, ValueRange = new DataRange(0, 1), Series = [line], Options = new ParetoLineOptions(style) }];
    }

    private PlottedGroup AdaptBoxes(ExtendedChartGroup group, PlottedGroup raw)
    {
        List<string> texts = [];
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        ChartSeries[] sources = [.. raw.Series.Select(plotted => group.Series.First(series => series.Index == plotted.Index))];
        int[][] categories = [.. raw.Series.Select((plotted, i) => GetDistinct(sources[i], plotted.Values.Length, texts, places).Places)];
        ImmutableArray<PlottedSeries>.Builder result = ImmutableArray.CreateBuilder<PlottedSeries>(sources.Length);
        for (int i = 0; i < sources.Length; i++)
        {
            result.Add(CreateBoxes(sources[i], raw.Series[i], categories[i], texts));
        }

        Categories ??= [.. texts.Select(cut)];
        return raw with { Series = result.ToImmutable(), ValueRange = RangeOf(raw.Series.SelectMany(static series => series.Values.ToArray())), Options = new ExtendedGapOptions(GetGapWidth(WideGap)) };
    }

    private PlottedSeries CreateBoxes(ChartSeries source, PlottedSeries plotted, int[] categories, List<string> texts)
    {
        var values = new List<double>?[texts.Count];
        for (int i = 0; i < categories.Length; i++)
        {
            if (!double.IsNaN(plotted.Values.Span[i]))
            {
                (values[categories[i]] ??= []).Add(plotted.Values.Span[i]);
            }
        }

        var settings = source.Extended as BoxWhiskerSettings;
        QuartileMethod method = settings?.QuartileMethod ?? QuartileMethod.Exclusive;
        ImmutableArray<BoxStatistics?> boxes = [.. values.Select(own => own is null ? null : ChartMath.ComputeBoxStatistics(own.ToArray(), method))];
        (bool showsMeans, bool showsInner, bool showsOutliers) = (settings?.ShowMeanMarkers ?? true, settings?.ShowInnerPoints ?? false, settings?.ShowOutliers ?? true);
        ImmutableArray<BoxMark>.Builder marks = ImmutableArray.CreateBuilder<BoxMark>();
        if (DataLabelVisibility.CanHaveLabels(source))
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] is { } box)
                {
                    Add(i, BoxMarkKind.Box, box.LowerQuartile, box.Median, box.UpperQuartile);
                    Add(i, BoxMarkKind.Whisker, box.LowerWhisker, box.UpperWhisker);
                    Add(i, BoxMarkKind.Symbol, showsMeans ? [box.Mean] : []);
                    Add(i, BoxMarkKind.Symbol, showsInner ? [.. box.InnerPoints] : []);
                    Add(i, BoxMarkKind.Symbol, showsOutliers ? [.. box.Outliers] : []);
                }
            }
        }

        PlottedSeries result = plotted with
        {
            Values = boxes.Select(static box => box?.Mean ?? double.NaN).ToArray(),
            States = [.. boxes.Select(static box => box is null ? ChartPointState.Gap : ChartPointState.Value)],
            Options = new BoxSeriesOptions(boxes, settings?.ShowMeanLine ?? false, showsMeans, showsInner, showsOutliers, marks.ToImmutable()),
        };
        bool isInvalid = ChartExLabelAdapter.GetPosition(ExtendedChartLayout.BoxWhisker, source.DataLabels, null).IsInvalid;
        return WithLabels(source, result, marks.Select((mark, i) => new ChartExLabelMark(i, new DataLabelMark(texts[mark.Category], mark.Value, source.Values.FormatCode, null), null) { HasInvalidPosition = isInvalid }));

        void Add(int category, BoxMarkKind kind, params ReadOnlySpan<double> numbers)
        {
            foreach (double number in numbers)
            {
                marks.Add(new BoxMark(category, kind, number));
            }
        }
    }

    private PlottedGroup AdaptWaterfall(PlottedGroup raw, ChartSeries source, PlottedSeries plotted)
    {
        double[] values = plotted.Values.ToArray();
        var ends = new (double Start, double End)[values.Length];
        int[] kinds = new int[values.Length];
        var totals = source.Subtotals.ToHashSet();
        double running = 0;
        for (int i = 0; i < values.Length; i++)
        {
            double value = values[i];
            bool isTotal = totals.Contains(i);
            double end = double.IsNaN(value) ? running : isTotal ? value : running + value;
            ends[i] = (isTotal && !double.IsNaN(value) ? 0 : running, end);
            kinds[i] = isTotal ? 2 : value < 0 ? 1 : 0;
            running = end;
        }

        PlottedSeries bars = plotted with { Palette = [GetColor(0), GetColor(1), GetColor(2)], PaletteIndexes = ImmutableArray.Create(kinds), Options = null };
        bars = WithLabels(source, bars, GetBarMarks(ExtendedChartLayout.Waterfall, source, bars, values, source.Values.FormatCode, i => LegendEntryTexts.GetCategory(chart, source, i)));
        ChartElementStyle? connectors = source.Extended is WaterfallSettings { ShowConnectorLines: true } ? ChartAutomaticFormat.Structure(appearance, ChartFormatRole.Lines) : null;
        return raw with
        {
            Series = [bars],
            ValueRange = RangeOf(ends.SelectMany(static end => new[] { end.Start, end.End }).Append(0)),
            Options = new BarGroupOptions(false, GetGapWidth(WideGap), 0, null) { Ends = ends, Connectors = connectors },
        };
    }

    private PlottedGroup AdaptFunnel(PlottedGroup raw, ChartSeries source, PlottedSeries plotted)
    {
        // Values that are not greater than 0 draw nothing and keep their place.
        double[] values = [.. plotted.Values.ToArray().Select(static value => value > 0 ? value : double.NaN)];
        PlottedSeries bars = plotted;
        if (AutomaticColorResolver.VariesByPoint(chart, source.Group))
        {
            bars = bars with { Palette = [.. Enumerable.Range(0, Math.Min(values.Length, MaxPalette)).Select(GetColor)] };
        }

        bars = bars with { Values = values, States = [.. values.Select(static value => double.IsNaN(value) ? ChartPointState.Gap : ChartPointState.Value)], Options = null };
        bars = WithLabels(source, bars, GetBarMarks(ExtendedChartLayout.Funnel, source, bars, values, source.Values.FormatCode, i => LegendEntryTexts.GetCategory(chart, source, i)));
        return raw with { Series = [bars], Options = new ExtendedGapOptions(GetGapWidth(NarrowGap)) };
    }
}
