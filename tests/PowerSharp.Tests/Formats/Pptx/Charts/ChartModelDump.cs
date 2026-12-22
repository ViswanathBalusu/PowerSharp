// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Charts;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Writes what the readers put into a plot area as lines of text, so that a test compares a whole chart at once.</summary>
internal static class ChartModelDump
{
    /// <summary>Writes the groups with their axes and series, and the axes.</summary>
    public static string Of(PlotArea plotArea)
    {
        var text = new StringBuilder();
        foreach (ChartGroup group in plotArea.Groups)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{group.Kind}({Properties(group)}) axes {string.Join(',', group.Axes.Select(static axis => axis.Id))} series ")
                .AppendJoin(',', group.Series.Select(static series => string.Create(CultureInfo.InvariantCulture, $"{series.Index}/{series.Order}"))).Append('\n');
        }

        foreach (ChartAxis axis in plotArea.Axes)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{axis.Kind} {axis.Id} x {axis.CrossAxis?.Id} {axis.Position}{(axis.IsDeleted ? " deleted" : string.Empty)}\n");
        }

        return text.ToString();
    }

    private static string Properties(ChartGroup group)
    {
        List<string> values = [];
        switch (group)
        {
            case BarChartGroup bar:
                Add(bar.Direction, bar.Grouping, bar.GapWidth, bar.Is3D ? bar.GapDepth : bar.Overlap, bar.Is3D ? bar.Shape : bar.SeriesLines is not null);
                break;
            case LineChartGroup line:
                Add(line.Grouping, line.DropLines is not null, line.HighLowLines is not null, line.UpDownBars?.GapWidth, line.Is3D ? line.GapDepth : line.ShowMarkers);
                break;
            case StockChartGroup stock:
                Add(stock.DropLines is not null, stock.HighLowLines is not null, stock.UpDownBars?.GapWidth);
                break;
            case AreaChartGroup area:
                Add(area.Grouping, area.DropLines is not null, area.Is3D ? area.GapDepth : null);
                break;
            case PieChartGroup pie:
                Add(pie.Is3D ? null : pie.FirstSliceAngle);
                break;
            case DoughnutChartGroup doughnut:
                Add(doughnut.FirstSliceAngle, doughnut.HoleSize);
                break;
            case OfPieChartGroup ofPie:
                Add(ofPie.OfPieType, ofPie.GapWidth, ofPie.SplitType, ofPie.SplitPosition, string.Join('+', ofPie.CustomSplitPoints), ofPie.SecondPieSize, ofPie.SeriesLines is not null);
                break;
            case RadarChartGroup radar:
                Add(radar.Style);
                break;
            case ScatterChartGroup scatter:
                Add(scatter.Style);
                break;
            case SurfaceChartGroup surface:
                Add(surface.Wireframe, string.Join('+', surface.BandFormats.Select(static band => band.Index)));
                break;
            case BubbleChartGroup bubble:
                Add(bubble.Bubble3D, bubble.BubbleScale, bubble.ShowNegativeBubbles, bubble.SizeRepresents);
                break;
        }

        values.Add("vary " + Text(group.VaryColors));
        return string.Join(' ', values);

        void Add(params ReadOnlySpan<object?> items)
        {
            foreach (object? item in items)
            {
                values.Add(Text(item));
            }
        }
    }

    private static string Text(object? value)
    {
        return value is null ? "-" : Convert.ToString(value, CultureInfo.InvariantCulture)!;
    }
}
