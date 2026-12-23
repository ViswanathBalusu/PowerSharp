// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>
/// Reads and writes <c>cx:plotAreaRegion</c> with its series (tables 5.11.2 and 5.11.3, SR-CHM-103). The series of a chart form one group. The line of a Pareto chart is no series of the model but a part of its columns, and a
/// series whose layout is unknown or does not fit the first one is kept as it is.
/// </summary>
/// <param name="content">The context of the part.</param>
/// <param name="chart">The chart.</param>
internal sealed class ChartExSeriesMapper(ChartReadContext content, Chart chart)
{
    private const string Region = "plotAreaRegion";

    private static readonly ChartSchema s_region = new("plotSurface", "series");
    private static readonly ChartSchema s_surface = new("spPr");
    private static readonly ChartSchema s_series = new("tx", "spPr", "valueColors", "valueColorPositions", "dataPt", "dataLabels", "dataId", "layoutPr", "axisId");

    private static readonly ImmutableArray<(string Token, ExtendedSeriesLayout Value)> s_layouts =
    [
        ("boxWhisker", ExtendedSeriesLayout.BoxWhisker), ("clusteredColumn", ExtendedSeriesLayout.ClusteredColumn), ("funnel", ExtendedSeriesLayout.Funnel), ("paretoLine", ExtendedSeriesLayout.ParetoLine),
        ("regionMap", ExtendedSeriesLayout.RegionMap), ("sunburst", ExtendedSeriesLayout.Sunburst), ("treemap", ExtendedSeriesLayout.Treemap), ("waterfall", ExtendedSeriesLayout.Waterfall),
    ];

    private readonly List<SeriesEntry> _series = [];
    private readonly List<ParetoLine> _lines = [];
    private readonly ImmutableArray<int>.Builder _others = ImmutableArray.CreateBuilder<int>();
    private ExtendedSeriesLayout? _layout;
    private int _count;

    /// <summary>Reads the element that the reader is on.</summary>
    /// <returns><see langword="true"/>.</returns>
    public bool ReadRegion()
    {
        PlotArea plotArea = chart.PlotArea;
        content.ReadInto(
            plotArea,
            name =>
            {
                switch (name)
                {
                    case "plotSurface":
                        var surface = new ChartElementFormat();
                        content.ReadInto(plotArea, child => child == "spPr" && content.ReadFormat(surface));
                        plotArea.LoadSurfaceFormat(surface);
                        return true;
                    case "series":
                        return ReadSeries();
                    default:
                        return false;
                }
            },
            isAlwaysKept: true);
        return true;
    }

    /// <summary>Puts the series into the plot area and connects them with their data, their axes and their lines, when the whole part was read.</summary>
    public void Complete()
    {
        if (_series.Count == 0 && _lines.Count == 0)
        {
            return;
        }

        ParetoLine[] orphans = _lines.Count == 0 ? [] : ConnectLines();
        ExtendedChartLayout layout = _layout switch
        {
            ExtendedSeriesLayout.Treemap => ExtendedChartLayout.Treemap,
            ExtendedSeriesLayout.Sunburst => ExtendedChartLayout.Sunburst,
            ExtendedSeriesLayout.BoxWhisker => ExtendedChartLayout.BoxWhisker,
            ExtendedSeriesLayout.Funnel => ExtendedChartLayout.Funnel,
            ExtendedSeriesLayout.RegionMap => ExtendedChartLayout.RegionMap,
            ExtendedSeriesLayout.Waterfall => ExtendedChartLayout.Waterfall,
            ExtendedSeriesLayout.ClusteredColumn when orphans.Length == _lines.Count => ExtendedChartLayout.Histogram,
            _ => ExtendedChartLayout.Pareto,
        };
        var group = new ExtendedChartGroup(layout) { OtherSeries = _others.ToImmutable() };
        List<uint> axes = [];
        foreach (SeriesEntry entry in _series)
        {
            ChartSeries series = entry.Series;
            if (layout == ExtendedChartLayout.Pareto && series.Extended is HistogramBinning binning)
            {
                var settings = new ParetoSettings();
                series.LoadExtended(settings);
                settings.Load(binning, entry.Line);
            }

            _ = ChartExDataMapper.Assign(content, chart, series);
            LoadPoints(entry, layout is ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst ? series.Categories.Content.Nodes : null);
            AddAxes(axes, series.ExtendedAxisIds ?? [], series.Order);
            group.SeriesList.AttachLastForRead(series);
        }

        foreach (ParetoLine line in _lines)
        {
            AddAxes(axes, line.AxisIds ?? [], line.Order!.Value);
        }

        foreach (ParetoLine line in orphans)
        {
            content.Report(ChartDiagnostics.InvalidChartValue, GetPath(line.Order!.Value));
            group.OtherLines.AttachLastForRead(line);
        }

        group.AxisIds = [.. axes];
        chart.PlotArea.GroupList.AttachLastForRead(group);
    }

    /// <summary>Adds the element.</summary>
    /// <param name="children">The children of <c>cx:plotArea</c>.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="plan">The data blocks.</param>
    public static void Add(ChartChildren children, Chart chart, ChartExDataPlan plan)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(plan);
        List<(ChartElement Node, ChartSeries? Owner)> items = GetItems(chart);
        ImmutableArray<int> others = chart.PlotArea.GroupList.OfType<ExtendedChartGroup>().FirstOrDefault()?.OtherSeries ?? [];
        children.Inline(Region, s_region, region =>
        {
            if (chart.PlotArea.SurfaceFormat is { } surface && (surface.IsDeclared || region.WasRead("plotSurface")))
            {
                region.Inline("plotSurface", s_surface, own => own.Format(surface));
            }

            for (int i = 0; i < items.Count; i++)
            {
                int position = GetPosition(i);
                if (items[i].Node is ChartSeries series)
                {
                    AddSeries(region, series, position, plan);
                }
                else
                {
                    int owner = items.FindIndex(item => ReferenceEquals(item.Node, items[i].Owner));
                    AddLine(region, (ParetoLine)items[i].Node, items[i].Owner, owner < 0 ? null : GetPosition(owner));
                }
            }
        });

        // The series that are kept as they are count as well.
        int GetPosition(int index)
        {
            int position = index;
            for (int i = 0; i < others.Length; i++)
            {
                if (others[i] - i <= index)
                {
                    position++;
                }
            }

            return position;
        }
    }

    // A new line follows its columns.
    private static List<(ChartElement Node, ChartSeries? Owner)> GetItems(Chart chart)
    {
        List<(int Order, int Rank, ChartElement Node, ChartSeries? Owner)> items = [];
        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            foreach (ChartSeries series in group.SeriesList)
            {
                items.Add((series.Order, 0, series, null));
                if (series.Extended is ParetoSettings { HasLine: true } pareto)
                {
                    items.Add((Math.Max(pareto.Line.Order ?? 0, series.Order), 1, pareto.Line, series));
                }
            }

            foreach (ParetoLine line in group is ExtendedChartGroup extended ? extended.OtherLines.ToArray() : [])
            {
                items.Add((line.Order ?? int.MaxValue, 1, line, null));
            }
        }

        return [.. items.OrderBy(static item => item.Order).ThenBy(static item => item.Rank).Select(static item => (item.Node, item.Owner))];
    }

    private static void AddSeries(ChartChildren children, ChartSeries series, int position, ChartExDataPlan plan)
    {
        ExtendedSeriesLayout layout = series.Extended?.Layout ?? ExtendedSeriesLayout.ClusteredColumn;
        children.Element(
            "series",
            series,
            s_series,
            own =>
            {
                ChartExTextElementsMapper.AddText(own, series.Name);
                own.Format(series.Format);
                if (series.Extended is RegionMapSettings map)
                {
                    ChartExLayoutPropertiesMapper.AddColors(own, map.ColorParts);
                }

                ChartExTextElementsMapper.AddPoints(own, series);
                ChartExTextElementsMapper.AddLabels(own, series);
                if (plan.Ids.TryGetValue(series, out uint block))
                {
                    own.Text("dataId", ChartExAttributes.Format(block));
                }

                ChartExLayoutPropertiesMapper.Add(own, series);
                AddAxisIds(own, series.ExtendedAxisIds ?? GetAxes(series.GroupOrNull, isLine: false));
            },
            xml =>
            {
                xml.WriteAttribute("layoutId", ChartValueFormatter.Format(layout, s_layouts));
                ChartExAttributes.Write(xml, series, "hidden", ChartValueFormatter.Format(series.IsFiltered), !series.IsFiltered);
                if (series.UniqueId is { } uniqueId)
                {
                    xml.WriteAttribute("uniqueId", uniqueId);
                }

                bool isRead = ChartExAttributes.WasRead(series, "layoutId");
                ChartExAttributes.Write(xml, series, "formatIdx", ChartValueFormatter.Format(series.Index), isRead && series.Index == position);
            });
    }

    private static void AddLine(ChartChildren children, ParetoLine line, ChartSeries? owner, int? ownerPosition)
    {
        int? ownerIndex = ownerPosition is null ? line.OwnerIndex : line.IsOwnerByFormatIndex ? owner!.Index : ownerPosition;
        children.Element(
            "series",
            line,
            s_series,
            own =>
            {
                own.Format(line.Format);
                AddAxisIds(own, line.AxisIds ?? GetAxes(owner?.GroupOrNull, isLine: true));
            },
            xml =>
            {
                xml.WriteAttribute("layoutId", "paretoLine");
                ChartExAttributes.Write(xml, line, "hidden", ChartValueFormatter.Format(line.IsHidden), !line.IsHidden);
                if (ownerIndex is { } index)
                {
                    xml.WriteAttribute("ownerIdx", ChartValueFormatter.Format(index));
                }

                if (line.UniqueId is { } uniqueId)
                {
                    xml.WriteAttribute("uniqueId", uniqueId);
                }

                if (line.FormatIndex is { } format)
                {
                    xml.WriteAttribute("formatIdx", ChartValueFormatter.Format(format));
                }
            });
    }

    private static void AddAxisIds(ChartChildren children, ImmutableArray<uint> ids)
    {
        foreach (uint id in ids)
        {
            children.Text("axisId", ChartExAttributes.Format(id));
        }
    }

    // A new line belongs to the third axis of its chart, which has the percentages.
    private static ImmutableArray<uint> GetAxes(ChartGroup? group, bool isLine)
    {
        ImmutableArray<uint> ids = group?.AxisIds ?? [];
        return ids.Length < 3 ? isLine ? [] : ids : isLine ? ids[2..] : ids[..2];
    }

    private static string GetPath(int position)
    {
        return "/cx:chartSpace/cx:chart/cx:plotArea/cx:plotAreaRegion/cx:series[" + ChartValueFormatter.Format(position + 1L) + "]";
    }

    private bool ReadSeries()
    {
        int position = _count++;
        if (!content.AddSeries())
        {
            // The model is dropped, so nothing is lost here.
            return true;
        }

        ExtendedSeriesLayout? layout = content.Reader.GetAttribute("layoutId") is { } token ? ChartSimpleTypes.ParseToken(token, s_layouts) : null;
        ExtendedSeriesLayout? row = layout == ExtendedSeriesLayout.ParetoLine ? ExtendedSeriesLayout.ClusteredColumn : layout;
        if (row is null || (_layout ?? row) != row)
        {
            content.Report(row is null ? ChartDiagnostics.UnknownExtendedLayout : ChartDiagnostics.InvalidChartValue);
            _others.Add(position);
            return false;
        }

        if (layout == ExtendedSeriesLayout.ParetoLine)
        {
            ReadLine(position);
            return true;
        }

        _layout = layout;
        ReadModelSeries(position, layout!.Value);
        return true;
    }

    private void ReadModelSeries(int position, ExtendedSeriesLayout layout)
    {
        var series = new ChartSeries(ChartExAttributes.ReadIndex(content, "formatIdx") ?? position, position);
        series.SetIsFiltered(ChartExAttributes.ReadBoolean(content, "hidden") ?? false);
        series.SetUniqueId(content.Reader.GetAttribute("uniqueId"));
        var settings = ExtendedSeriesSettings.Create(layout switch
        {
            ExtendedSeriesLayout.BoxWhisker => ExtendedChartLayout.BoxWhisker,
            ExtendedSeriesLayout.Funnel => ExtendedChartLayout.Funnel,
            ExtendedSeriesLayout.RegionMap => ExtendedChartLayout.RegionMap,
            ExtendedSeriesLayout.Sunburst => ExtendedChartLayout.Sunburst,
            ExtendedSeriesLayout.Treemap => ExtendedChartLayout.Treemap,
            ExtendedSeriesLayout.Waterfall => ExtendedChartLayout.Waterfall,
            _ => ExtendedChartLayout.Histogram,
        });
        series.LoadExtended(settings);
        (settings as HistogramBinning)?.LoadIsUnbinned(true);
        if (settings is BoxWhiskerSettings box)
        {
            // Measured: PowerPoint 16.0 build 20625 shows the inner points when the file does not say it; a new chart says that it has none.
            box.ShowInnerPoints = true;
        }

        var entry = new SeriesEntry(series);
        ImmutableArray<uint>.Builder axes = ImmutableArray.CreateBuilder<uint>();
        content.ReadElement(
            series,
            name =>
            {
                switch (name)
                {
                    case "tx":
                        ChartExTextElementsMapper.ReadText(content, series.Name);
                        return true;
                    case "spPr":
                        return content.ReadFormat(series.Format);
                    case "valueColors" when settings is RegionMapSettings map:
                        ChartExLayoutPropertiesMapper.ReadColors(content, map, series);
                        return true;
                    case "valueColorPositions" when settings is RegionMapSettings map:
                        ChartExLayoutPropertiesMapper.ReadPositions(content, map, series);
                        return true;
                    case "dataPt":
                        return ChartExTextElementsMapper.ReadPoint(content, entry.Points);
                    case "dataLabels":
                        series.LoadDataLabels(ChartExTextElementsMapper.ReadLabels(content, entry.Labels));
                        return true;
                    case "dataId":
                        series.DataBlockId = content.ReadUnsigned(series);
                        return true;
                    case "layoutPr":
                        ChartExLayoutPropertiesMapper.Read(content, settings, series);
                        return true;
                    case "axisId":
                        return ReadAxisId(series, axes);
                    default:
                        return false;
                }
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name is "layoutId" or "hidden" or "uniqueId" or "formatIdx");
        series.ExtendedAxisIds = axes.ToImmutable();
        _series.Add(entry);
    }

    private void ReadLine(int position)
    {
        var line = new ParetoLine
        {
            Order = position,
            OwnerIndex = ChartExAttributes.ReadIndex(content, "ownerIdx"),
            FormatIndex = ChartExAttributes.ReadIndex(content, "formatIdx"),
            UniqueId = content.Reader.GetAttribute("uniqueId"),
            IsHidden = ChartExAttributes.ReadBoolean(content, "hidden") ?? false,
        };
        ImmutableArray<uint>.Builder axes = ImmutableArray.CreateBuilder<uint>();
        content.ReadElement(
            line,
            name => name switch
            {
                "spPr" => content.ReadFormat(line.Format),
                "axisId" => ReadAxisId(line, axes),
                _ => false,
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name is "layoutId" or "hidden" or "ownerIdx" or "uniqueId" or "formatIdx");
        line.AxisIds = axes.ToImmutable();
        _lines.Add(line);
    }

    private bool ReadAxisId(ChartElement owner, ImmutableArray<uint>.Builder axes)
    {
        if (ChartExAttributes.ToUnsigned(ChartExAttributes.ReadValue(content, owner)) is { } id)
        {
            axes.Add(id);
        }
        else
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
        }

        return true;
    }

    // The owner is named by its position; the format index is the other number that a series has.
    private ParetoLine[] ConnectLines()
    {
        List<ParetoLine> orphans = [];
        foreach (ParetoLine line in _lines)
        {
            SeriesEntry? owner = _series.Find(entry => entry.Series.Order == line.OwnerIndex);
            if (owner is null)
            {
                owner = _series.Find(entry => entry.Series.Index == line.OwnerIndex);
                line.IsOwnerByFormatIndex = owner is not null;
            }

            if (owner is { Line: null })
            {
                owner.Line = line;
            }
            else
            {
                line.IsOwnerByFormatIndex = false;
                orphans.Add(line);
            }
        }

        return [.. orphans];
    }

    // The indices of a hierarchy count its branches too (SR-CHM-106). What has an index without a node is only kept.
    private static void LoadPoints(SeriesEntry entry, HierarchyNodes? nodes)
    {
        ChartSeries series = entry.Series;
        List<DataPointFormat> points = [];
        List<DataLabel> labels = [];
        Dictionary<(int Row, int Level), HierarchyLevelFormat> levels = [];
        foreach (DataPointFormat point in entry.Points.Values)
        {
            switch (nodes is null ? (point.Index, 0) : nodes.Find(point.Index))
            {
                case null:
                    series.BranchPoints.AttachLastForRead(point);
                    break;
                case { Level: 0 } leaf:
                    point.LoadIndex(leaf.Row);
                    points.Add(point);
                    break;
                case { } branch:
                    GetLevel(branch).LoadPoint(point);
                    break;
            }
        }

        foreach (DataLabel label in entry.Labels.Values)
        {
            switch (nodes is null ? (label.Index, 0) : nodes.Find(label.Index))
            {
                case null:
                    series.BranchLabels.AttachLastForRead(label);
                    break;
                case { Level: 0 } leaf:
                    label.LoadIndex(leaf.Row);
                    labels.Add(label);
                    break;
                case { } branch:
                    label.LoadIndex(branch.Row);
                    GetLevel(branch).LoadLabel(label);
                    break;
            }
        }

        series.PointFormatList.Load(points);
        series.DataLabels?.LabelList.Load(labels);
        series.HierarchyFormats.Load(levels.Values);

        HierarchyLevelFormat GetLevel((int Row, int Level) node)
        {
            if (!levels.TryGetValue(node, out HierarchyLevelFormat? level))
            {
                levels.Add(node, level = new HierarchyLevelFormat(node.Row, node.Level));
            }

            return level;
        }
    }

    private void AddAxes(List<uint> axes, ImmutableArray<uint> ids, int position)
    {
        foreach (uint id in ids)
        {
            if (chart.PlotArea.FindAxis(id) is null)
            {
                content.Report(ChartDiagnostics.DanglingAxisReference, GetPath(position) + "/cx:axisId");
            }

            if (!axes.Contains(id))
            {
                axes.Add(id);
            }
        }
    }

    private sealed class SeriesEntry(ChartSeries series)
    {
        public ChartSeries Series => series;

        public Dictionary<int, DataPointFormat> Points { get; } = [];

        public Dictionary<int, DataLabel> Labels { get; } = [];

        public ParetoLine? Line { get; set; }
    }
}
