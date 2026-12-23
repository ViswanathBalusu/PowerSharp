// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Charts;

public sealed partial class Chart
{
    /// <summary>
    /// Changes the type of the whole chart (FR-CHM-232). Data, names, titles, axes and the explicit formats of series and points stay as far as the type supports them.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>What the chart lost.</returns>
    /// <exception cref="ArgumentException"><paramref name="type"/> is <see cref="ChartType.Combination"/> or <see cref="ChartType.Unknown"/>.</exception>
    /// <exception cref="InvalidOperationException">The chart has another number of series than a stock chart needs.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart or the type is an extended one.</exception>
    public ChartTypeChangeResult SetType(ChartType type, ChartTypeChangeOptions? options = null)
    {
        return ChartTypeChanger.Change(this, type, options ?? new ChartTypeChangeOptions());
    }

    /// <summary>Removes the view, floor and walls of a chart that is not drawn in three dimensions any more.</summary>
    /// <returns>Whether there was anything.</returns>
    internal bool Remove3D()
    {
        bool had = _view3D is not null && (_view3D.RotationX ?? _view3D.RotationY ?? _view3D.HeightPercent ?? _view3D.DepthPercent ?? _view3D.Perspective) is not null;
        had |= _view3D?.RightAngleAxes is not null || _floor is not null || _sideWall is not null || _backWall is not null;
        SetPart(ref _view3D, null);
        SetPart(ref _floor, null);
        SetPart(ref _sideWall, null);
        SetPart(ref _backWall, null);
        return had;
    }
}

/// <summary>Builds the groups of a chart anew for another type.</summary>
internal static class ChartTypeChanger
{
    /// <summary>Changes the type.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="type">The type.</param>
    /// <param name="options">The options.</param>
    /// <returns>What the chart lost.</returns>
    public static ChartTypeChangeResult Change(Chart chart, ChartType type, ChartTypeChangeOptions options)
    {
        ModelProperty.ThrowIfUndefined(type, nameof(type));
        ChartPreset preset = ChartPresets.Find(type) ?? throw new ArgumentException("A chart cannot be given the type " + type + ".", nameof(type));
        if (chart.Kind == ChartKind.Extended || preset.Kind == ChartGroupKind.Extended)
        {
            Refuse(chart, "Changing between classic and extended chart types is not implemented yet (spec 16, FR-CHM-233).");
        }

        PlotArea plotArea = chart.PlotArea;
        List<ChartSeries> series = [.. plotArea.GroupList.SelectMany(static group => group.SeriesList).OrderBy(static item => item.Order)];
        int needed = preset.StockSeries + (preset.HasVolume ? 1 : 0);
        if (needed > 0 && series.Count != needed)
        {
            throw new InvalidOperationException("The type " + type + " needs " + needed + " series, and the chart has " + series.Count + ".");
        }

        ChartType previous = chart.Type;
        List<DroppedChartProperty> dropped = [];
        using var batch = ChangeBatch.Begin(chart);
        ChartGroup[] old = [.. plotArea.GroupList];
        ImmutableArray<uint> axes = plotArea.FindPrimaryGroup()?.AxisIds ?? [];
        DataLabelSettings? labels = old.Select(static group => group.DataLabels).FirstOrDefault(static item => item is not null);
        ChartPreset first = preset.HasVolume ? ChartPresets.Find(ChartType.ClusteredColumn)! : preset;
        ChartGroup main = first.CreateGroup();
        main.AxisIds = first.HasAxes ? ChartGroupMover.Reuse(plotArea, axes, first) ?? ChartPresets.AddAxes(plotArea, first) : [];
        Fill(main, preset.HasVolume ? series[..1] : series, first);
        foreach (ChartGroup group in old)
        {
            // The prices of a stock chart with volume are moved below.
            _ = group.SeriesList.Count == 0 && plotArea.GroupList.DetachItem(group);
        }

        plotArea.GroupList.AttachAt(0, main);
        if (preset.HasVolume)
        {
            ChartGroup prices = preset.CreateGroup();
            prices.AxisIds = SecondaryAxisBuilder.Create(plotArea, prices);
            Fill(prices, series[1..], preset);
            foreach (ChartGroup group in old)
            {
                _ = plotArea.GroupList.DetachItem(group);
            }

            plotArea.GroupList.AttachLast(prices);
        }

        ChartGroupMover.RemoveUnusedAxes(plotArea);
        if (labels is not null)
        {
            DataLabelSettings copy = new ChartCloner().Clone(labels);
            ChartSeriesAdapter.AdaptLabels(copy, main, name => dropped.Add(new DroppedChartProperty(null, name)));
            main.LoadDataLabels(copy);
        }

        if (preset.Kind is not (ChartGroupKind.Bar3D or ChartGroupKind.Line3D or ChartGroupKind.Area3D or ChartGroupKind.Pie3D or ChartGroupKind.Surface or ChartGroupKind.Surface3D) && chart.Remove3D())
        {
            dropped.Add(new DroppedChartProperty(null, nameof(Chart.View3D)));
        }

        if (plotArea.DataTable is not null && !ChartKindCapabilities.Supports(main, ChartSeriesFeatures.DataTable))
        {
            plotArea.HideDataTable();
            dropped.Add(new DroppedChartProperty(null, nameof(PlotArea.DataTable)));
        }

        ChartPresets.ApplyView(chart, preset);
        return new ChartTypeChangeResult(previous, type, dropped.AsReadOnly());

        void Fill(ChartGroup target, List<ChartSeries> items, ChartPreset look)
        {
            for (int index = 0; index < items.Count; index++)
            {
                ChartSeries item = items[index];
                bool hadNoLine = item.GroupOrNull is ScatterChartGroup or StockChartGroup && item.Format.Line is { Fill: Formatting.NoFill };
                ChartSeriesAdapter.Adapt(item, target, dropped);
                _ = item.Group.SeriesList.DetachItem(item);
                target.SeriesList.AttachLast(item);
                if (!options.KeepFormatting)
                {
                    item.ClearFormats();
                }
                else if (hadNoLine)
                {
                    // It made the old type, and would hide the lines of the new one.
                    item.Format.Line = null;
                }

                ChartPresets.ApplyTo(item, look, isClose: index == items.Count - 1);
            }
        }
    }

    private static void Refuse(Chart chart, string message)
    {
        chart.Data.Reporter.ReportAndThrow(
            new Diagnostic { Code = FormatErrorCodes.Write, Severity = DiagnosticSeverity.Error, Category = DiagnosticCategory.Compatibility, Message = message },
            new FeatureNotSupportedException(FormatErrorCodes.Write, message));
    }
}
