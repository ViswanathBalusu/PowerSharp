// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts.Axes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Charts;

/// <summary>Makes the public layout from what a chart is drawn from (T17.22.01). It computes no place of its own.</summary>
internal sealed class ChartLayoutBuilder
{
    /// <summary>What the drawing order of a series is counted up by for each group.</summary>
    internal const int SeriesPerGroup = 1 << 16;

    private const int PointsPerCheck = 4096;

    private readonly ChartRun _run;
    private readonly ChartLayoutOptions _options;
    private readonly Dictionary<int, int> _positions = [];

    private ChartLayoutBuilder(ChartRun run, ChartLayoutOptions options)
    {
        _run = run;
        _options = options;
        foreach (PlottedSeries series in run.Input.Groups.SelectMany(static group => group.Series))
        {
            _positions[series.Index] = series.Position;
        }
    }

    /// <summary>Makes the layout.</summary>
    /// <param name="run">What the chart is drawn from.</param>
    /// <param name="version">The version of the presentation.</param>
    /// <param name="options">What the layout has.</param>
    /// <param name="ct">Cancels the work.</param>
    internal static ChartLayout Create(ChartRun run, long version, ChartLayoutOptions options, System.Threading.CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(options);
        var builder = new ChartLayoutBuilder(run, options);
        ChartFrameLayout frame = run.Layout;
        return new ChartLayout
        {
            ModelVersion = version,
            ChartArea = ToBox(frame.Area),
            PlotAreaOuter = ToBox(frame.PlotOuter),
            PlotAreaInner = ToBox(frame.PlotInner),
            Title = builder.ToText(frame.Title),
            Legend = frame.Legend is { } legend ? builder.CreateLegend(legend) : null,
            DataTable = frame.DataTable is { } table ? ToBox(table.Bounds) : null,
            Axes = builder.CreateAxes(),
            Series = builder.CreateSeries(ct),
            Converged = frame.Converged,
            Notes = ChartNotes.Create(run),
            Trace = options.IncludeTrace ? run.Trace ?? [] : [],
            Run = run,
        };
    }

    /// <summary>Gets a box in EMU. Its edges are rounded, so that boxes that touch still do.</summary>
    internal static ChartBox ToBox(ChartRect rect)
    {
        (Length x, Length y) = (ToLength(rect.X), ToLength(rect.Y));
        return new ChartBox(x, y, ToLength(rect.X + rect.Width) - x, ToLength(rect.Y + rect.Height) - y);
    }

    private static Length ToLength(double points)
    {
        // Far more than a slide has, and far less than a length can be.
        const double Limit = 1e7;
        return double.IsNaN(points) ? Length.Zero : Length.FromPoints(Math.Clamp(points, -Limit, Limit));
    }

    private static ChartRect Join(ChartRect a, ChartRect b)
    {
        return ChartRect.FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
    }

    private static ChartBox? GetBounds(Path path)
    {
        if (path.IsEmpty)
        {
            return null;
        }

        RectangleF bounds = path.Bounds;
        return ToBox(new ChartRect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
    }

    private static bool HasLine(ChartElementStyle style)
    {
        return style.Line is { Fill: not (null or NoFill) };
    }

    // Cuts a box at the plot area; one that is outside keeps the edge that it is behind.
    private static ChartRect Cut(ChartRect box, ChartRect plot)
    {
        return ChartRect.FromEdges(
            Math.Clamp(box.X, plot.X, plot.Right),
            Math.Clamp(box.Y, plot.Y, plot.Bottom),
            Math.Clamp(box.Right, plot.X, plot.Right),
            Math.Clamp(box.Bottom, plot.Y, plot.Bottom));
    }

    private static PointGeometryKind GetKind(ChartGroupKind group)
    {
        return group switch
        {
            ChartGroupKind.Bar or ChartGroupKind.Bar3D => PointGeometryKind.Bar,
            ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.OfPie => PointGeometryKind.Slice,
            ChartGroupKind.Doughnut => PointGeometryKind.RingSegment,
            ChartGroupKind.Line or ChartGroupKind.Line3D or ChartGroupKind.Radar or ChartGroupKind.Scatter or ChartGroupKind.Stock => PointGeometryKind.Marker,
            ChartGroupKind.Bubble => PointGeometryKind.Bubble,
            ChartGroupKind.Area or ChartGroupKind.Area3D => PointGeometryKind.AreaVertex,
            _ => PointGeometryKind.None,
        };
    }

    private static PointGeometryKind GetKind(ChartGroupRun run)
    {
        return run.Renderer switch
        {
            FunnelFamilyRenderer => PointGeometryKind.Funnel,
            RegionMapFamilyRenderer => PointGeometryKind.Region,
            HistogramFamilyRenderer or WaterfallFamilyRenderer or ParetoFamilyRenderer => PointGeometryKind.Bar,
            _ => GetKind(run.Group.Kind),
        };
    }

    private static AxisRole GetPartner(AxisRole role)
    {
        return role switch
        {
            AxisRole.PrimaryCategory => AxisRole.PrimaryValue,
            AxisRole.SecondaryCategory => AxisRole.SecondaryValue,
            AxisRole.SecondaryValue => AxisRole.SecondaryCategory,
            _ => AxisRole.PrimaryCategory,
        };
    }

    private ChartTextLayout? ToText(ChartPlacedText? placed)
    {
        if (placed is not { Text: { } block })
        {
            return null;
        }

        int limit = _run.Settings.Limits.MaxLabelTextLength;
        string text = block.Input.Text;
        return new ChartTextLayout(ToBox(placed.Bounds), Angle.FromDegrees(block.RotationDegrees), text, block.LineCount, text.Length >= limit && text.EndsWith('…'));
    }

    private LegendLayout CreateLegend(ChartPlacedLegend legend)
    {
        LegendEntryLayout[] entries =
        [
            .. legend.Entries.Select(entry => new LegendEntryLayout(
                entry.Entry.Item.EntryIndex,
                entry.Entry.Item.Source,
                entry.Entry.Item.SeriesIndex is { } index && _positions.TryGetValue(index, out int position) ? position : null,
                entry.Entry.Item.PointIndex,
                entry.Entry.Item.TrendlineIndex,
                ToBox(entry.Bounds),
                ToBox(entry.Key),
                ToText(entry.Text)!)),
        ];
        ChartLegendInput input = _run.Input.Legend!;
        return new LegendLayout(
            ToBox(legend.Bounds),
            input.IsVertical ? LegendFlow.Vertical : LegendFlow.Horizontal,
            entries.Select(static entry => entry.Bounds.X).Distinct().Count(),
            entries.Select(static entry => entry.Bounds.Y).Distinct().Count(),
            entries,
            input.DeletedEntryCount,
            legend.TruncatedEntryCount);
    }

    private AxisLayout[] CreateAxes()
    {
        return _run.Layout.Axes is not { } axes ? [] :
        [
            .. new[] { axes.PrimaryCategory, axes.PrimaryValue, axes.SecondaryCategory, axes.SecondaryValue, axes.SeriesAxis }
                .OfType<ResolvedAxis>()
                .Where(axis => _run.Input.FindAxis(axis.Role) is not null)
                .Select(CreateAxis),
        ];
    }

    private AxisLayout CreateAxis(ResolvedAxis resolved)
    {
        ChartAxisInput axis = _run.Input.FindAxis(resolved.Role)!;
        ChartPlacedAxis? placed = _run.Layout.PlacedAxes.FirstOrDefault(item => item.Axis.Role == resolved.Role);
        ChartPlacedText[] labels =
        [
            .. (placed?.Labels ?? _run.Layout.AxisLabels).Where(label => label.Tick is { } tick && tick.Role == resolved.Role && !string.IsNullOrWhiteSpace(label.Text.Input.Text)),
        ];
        ChartRect line = GetLine(axis, placed);
        ChartPlacedText? first = labels.FirstOrDefault(static label => label.Tick!.Level == 0);
        ChartPlacedText? unit = null;
        ChartPlacedText? title = null;
        foreach ((AxisRole role, ChartPlacedText text) in _run.Layout.AxisTitles)
        {
            if (role != resolved.Role)
            {
                continue;
            }

            if (ReferenceEquals(text.Text.Input, axis.UnitLabel?.Text))
            {
                unit = text;
            }
            else
            {
                title = text;
            }
        }

        return new AxisLayout(
            resolved.Role,
            resolved.IsDeleted,
            CreateScale(resolved, axis),
            resolved.IsDeleted || !HasLine(axis.Style) ? null : ToBox(line),
            ToBox(labels.Aggregate(line, static (band, label) => Join(band, label.Bounds))),
            _options.IncludeLabels ? [.. labels.Select(static label => new TickLabelLayout(label.Tick!.Index, label.Tick.Level, label.Tick.Value, label.Text.Input.Text, ToBox(label.Bounds), Angle.FromDegrees(label.Text.RotationDegrees)))] : [],
            first?.Tick!.Skip ?? axis.LabelSkip ?? 1,
            resolved.Scale is null ? axis.MarkSkip ?? 1 : 1,
            Angle.FromDegrees(first?.Text.RotationDegrees ?? 0),
            labels.Length == 0 ? 0 : labels.Max(static label => label.Text.LineCount),
            first?.Tick!.Hidden ?? 0,
            ToText(title),
            ToText(unit));
    }

    private ChartRect GetLine(ChartAxisInput axis, ChartPlacedAxis? placed)
    {
        ChartRect inner = _run.Layout.PlotInner;
        if (_run.Layout.Space?.AxisLines.TryGetValue(axis.Role, out (ChartPlace Start, ChartPlace End) ends) == true)
        {
            return ChartRect.FromEdges(Math.Min(ends.Start.X, ends.End.X), Math.Min(ends.Start.Y, ends.End.Y), Math.Max(ends.Start.X, ends.End.X), Math.Max(ends.Start.Y, ends.End.Y));
        }

        if (placed is not null)
        {
            return axis.IsHorizontal ? new ChartRect(inner.X, placed.Line, inner.Width, 0) : new ChartRect(placed.Line, inner.Y, 0, inner.Height);
        }

        // The values of a radar chart are on its first spoke, and the categories around the web.
        return axis.Role is AxisRole.PrimaryValue or AxisRole.SecondaryValue ? new ChartRect(inner.CenterX, inner.Y, 0, inner.Height / 2) : inner;
    }

    private AxisScale CreateScale(ResolvedAxis resolved, ChartAxisInput axis)
    {
        ChartAxisInput? partner = _run.Input.FindAxis(GetPartner(resolved.Role));
        AxisCrosses crosses = partner?.Crosses ?? AxisCrosses.AutoZero;
        if (resolved.Scale is { } scale)
        {
            return new AxisScale(
                scale.Minimum, scale.Maximum, scale.MajorUnit, scale.MinorUnit, scale.LogBase, scale.IsReversed, AxisCrossing.OnValues(crosses, partner?.CrossesAt, scale),
                scale.BaseTimeUnit, scale.MajorTimeUnit, scale.MinorTimeUnit, scale.DisplayUnitDivisor, scale.MinimumIsAuto, scale.MaximumIsAuto, scale.MajorUnitIsAuto, scale.MinorUnitIsAuto);
        }

        int before = resolved.Role == AxisRole.PrimaryCategory ? _run.Input.ExtraCategories.Before : 0;
        double unit = axis.MarkSkip ?? 1;
        double crossing = resolved.Role == AxisRole.Series ? 1 : AxisCrossing.OnCategories(crosses, partner?.CrossesAt, resolved.Count).Category - before;
        return new AxisScale(1 - before, Math.Max(1, resolved.Count - before), unit, unit, null, axis.Options.IsReversed, crossing, null, null, null, 1, true, true, axis.MarkSkip is null, axis.MarkSkip is null);
    }

    private SeriesLayout[] CreateSeries(System.Threading.CancellationToken ct)
    {
        var series = new List<SeriesLayout>();
        foreach (PlottedGroup group in _run.Input.Groups)
        {
            ChartGroupRun? run = _run.Groups.FirstOrDefault(item => ReferenceEquals(item.Group, group));
            int rank = run is null ? 0 : _run.Groups.IndexOf(run);
            ChartPointLocator? points = run is not null && _options.IncludePoints ? run.Renderer.Locate(run.Context) : null;
            Dictionary<(int, int), DataLabelLayout> labels = run?.Analysis?.Labels is { } placed && _options is { IncludePoints: true, IncludeLabels: true } ? CreateLabels(placed) : [];
            for (int i = 0; i < group.Series.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                PlottedSeries item = group.Series[i];
                if (group.Options is ParetoLineOptions)
                {
                    // The line of a Pareto chart belongs to the series of its bars.
                    continue;
                }

                series.Add(new SeriesLayout(
                    item.Position,
                    group.Kind,
                    group.IsSecondary,
                    _options.IncludePoints ? CreatePoints(run, points, item, i, labels, ct) : [],
                    CreateTrendlines(run, item, i),
                    CreateErrorBars(run, i, isX: true),
                    CreateErrorBars(run, i, isX: false))
                {
                    DrawOrder = (rank * SeriesPerGroup) + i,
                    HasLine = group.Kind is ChartGroupKind.Line or ChartGroupKind.Scatter or ChartGroupKind.Radar && HasLine(item.Style),
                });
            }
        }

        return [.. series.OrderBy(static item => item.SeriesIndex)];
    }

    private DataPointLayout[] CreatePoints(ChartGroupRun? run, ChartPointLocator? points, PlottedSeries series, int index, Dictionary<(int, int), DataLabelLayout> labels, System.Threading.CancellationToken ct)
    {
        if (run?.Geometry is PlottedHierarchy hierarchy && run.Group.Options is HierarchyOptions options)
        {
            return CreateLeaves(hierarchy, options.Tree, _options.IncludeLabels);
        }

        if (run?.Geometry is ImmutableArray<PlottedBoxes> boxes)
        {
            return CreateBoxes(boxes[index]);
        }

        PointGeometryKind usual = run is null ? PointGeometryKind.None : GetKind(run);
        ChartRect plot = _run.Layout.PlotInner;
        bool isFlat = run?.Renderer.PlotShape == ChartPlotShape.Rectangle;
        var layouts = new List<DataPointLayout>(series.Values.Length + 1);

        // The slice of a pie that stands for its second plot is no point of the series.
        int count = series.Values.Length + (run?.Group.Kind == ChartGroupKind.OfPie ? 1 : 0);
        for (int i = 0; i < count; i++)
        {
            if (i % PointsPerCheck == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (points?.GetShape(index, i) is not { } shape || !(double.IsFinite(shape.Bounds.X) && double.IsFinite(shape.Bounds.Y)))
            {
                if (i < series.Values.Length)
                {
                    layouts.Add(new DataPointLayout(i, PointGeometryKind.None, default, null, false, true));
                }

                continue;
            }

            PointGeometryKind kind = shape.Kind ?? usual;
            bool isSymbol = kind is PointGeometryKind.Marker or PointGeometryKind.Bubble;
            ChartRect bounds = shape.Bounds;
            if (isSymbol && shape.IsBeyondAxis)
            {
                // Nothing of a symbol beyond the axis is drawn. The box is the place at the edge where the point left.
                bounds = Cut(new ChartRect(bounds.CenterX, bounds.CenterY, 0, 0), plot);
            }
            else if (!isSymbol && isFlat)
            {
                bounds = Cut(bounds, plot);
            }

            layouts.Add(new DataPointLayout(i, kind, ToBox(bounds), labels.GetValueOrDefault((series.Index, i)), shape.IsBeyondAxis, false) { Outline = shape.Outline, DrawOrder = shape.DrawOrder });
        }

        return [.. layouts];
    }

    // The leaves of a treemap or sunburst are the points of the series.
    private DataPointLayout[] CreateLeaves(PlottedHierarchy hierarchy, ChartHierarchy tree, bool includeLabels)
    {
        var texts = new Dictionary<int, ChartPlacedText>();
        for (int i = 0; includeLabels && i < hierarchy.Labels.Length; i++)
        {
            texts.Add(hierarchy.LabelNodes[i], hierarchy.Labels[i]);
        }

        IEnumerable<DataPointLayout> tiles = hierarchy.Tiles
            .Where(tile => tree.GetChildren(tile.Node).IsEmpty)
            .Select(tile => new DataPointLayout(tree.Nodes[tile.Node].Row, PointGeometryKind.Tile, ToBox(tile.Bounds), GetLabel(tile.Node), false, false));
        IEnumerable<DataPointLayout> segments = hierarchy.Slices
            .Where(slice => tree.GetChildren(slice.Point).IsEmpty)
            .Select(slice => (slice, shape: SliceLocator.GetShape(slice)))
            .Select(item => new DataPointLayout(tree.Nodes[item.slice.Point].Row, PointGeometryKind.RingSegment, ToBox(item.shape.Bounds), GetLabel(item.slice.Point), false, false) { Outline = item.shape.Outline });
        return [.. tiles.Concat(segments).OrderBy(static point => point.PointIndex)];

        // The tiles do not cover each other, so that only the name of a branch above the leaf can cover its text.
        DataLabelLayout? GetLabel(int node)
        {
            if (!texts.TryGetValue(node, out ChartPlacedText? text))
            {
                return null;
            }

            bool isCovered = false;
            for (int parent = tree.Nodes[node].Parent; parent >= 0 && !isCovered; parent = tree.Nodes[parent].Parent)
            {
                isCovered = texts.TryGetValue(parent, out ChartPlacedText? name) && PlacedDataLabels.Overlaps(name.Bounds, text.Bounds);
            }

            return new DataLabelLayout(ToText(text)!, null, false, false, isCovered);
        }
    }

    // A box shows many points; it has the index of its category.
    private DataPointLayout[] CreateBoxes(PlottedBoxes boxes)
    {
        return
        [
            .. boxes.Boxes.Select(box =>
            {
                RectangleF bounds = box.Path.Bounds;
                return new DataPointLayout(box.Category, PointGeometryKind.Box, ToBox(Cut(new ChartRect(bounds.X, bounds.Y, bounds.Width, bounds.Height), _run.Layout.PlotInner)), null, false, false);
            }),
        ];
    }

    private Dictionary<(int, int), DataLabelLayout> CreateLabels(PlacedDataLabels placed)
    {
        var overlapping = new HashSet<int>();
        foreach ((int first, int second) in placed.FindOverlaps())
        {
            _ = overlapping.Add(first);
            _ = overlapping.Add(second);
        }

        var labels = new Dictionary<(int, int), DataLabelLayout>();
        for (int i = 0; i < placed.Labels.Length; i++)
        {
            PlacedDataLabel item = placed.Labels[i];
            ChartTextLayout text = ToText(item.Text)! with { Bounds = ToBox(item.Bounds) };
            bool isCut = text.Truncated || !ReferenceEquals(item.Text.Text.Input, item.Label.Text);
            labels[(item.Series.Index, item.Label.Point)] = new DataLabelLayout(text with { Truncated = isCut }, item.Label.Position, item.Label.Layout is not null, item.Leader is not null, overlapping.Contains(i));
        }

        return labels;
    }

    private TrendlineLayout[] CreateTrendlines(ChartGroupRun? run, PlottedSeries series, int index)
    {
        return
        [
            .. series.Trendlines.Select((_, i) =>
            {
                PlottedTrendline? line = run?.Analysis?.Trendlines.FirstOrDefault(item => item.Series == index && item.Index == i);
                return line is null
                    ? new TrendlineLayout(i, null, null)
                    : new TrendlineLayout(i, ChartMath.Describe(line.Fit), ToText(line.Label)) { Bounds = GetBounds(line.Line), Line = line.Line };
            }),
        ];
    }

    private static ErrorBarLayout? CreateErrorBars(ChartGroupRun? run, int index, bool isX)
    {
        return run?.Analysis?.ErrorBars.FirstOrDefault(item => item.Series == index && item.IsX == isX) is { } bars
            ? new ErrorBarLayout([.. bars.Amounts]) { Bounds = GetBounds(bars.Lines), Lines = bars.Lines }
            : null;
    }
}
