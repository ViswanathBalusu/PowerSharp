// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Charts;

/// <summary>
/// Writes the formatting of a numbered style into the elements of a chart (FR-CHM-202). The definitions of the styles are the automatic formatting of spec 16 section 6.2, so a chart
/// looks the same whether it declares them or not; style parts are not consulted.
/// </summary>
internal static class ChartStyleApplier
{
    public static void Apply(Chart chart, ChartStyle style, string? palette, bool keepOverrides)
    {
        if (palette is not null)
        {
            _ = ChartPalettes.IndexOf(palette);
        }

        using var batch = ChangeBatch.Begin(chart);
        chart.Style = style;
        var appearance = ChartAppearance.Of(chart);

        void Structure(ChartElementFormat? format, ChartFormatRole role)
        {
            if (format is not null)
            {
                Set(format, AutomaticChartFormatting.Structure(role, style, appearance.Theme, appearance.HasOffice2007Look), keepOverrides);
            }
        }

        Structure(chart.Format, ChartFormatRole.ChartArea);
        Structure(chart.PlotArea.Format, ChartFormatRole.PlotArea);
        Structure(chart.Title?.Format, ChartFormatRole.None);
        Structure(chart.Legend?.Format, ChartFormatRole.None);
        Structure(chart.PlotArea.DataTable?.Format, ChartFormatRole.DataTable);
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            Structure(axis.Format, ChartFormatRole.Axis);
            Structure(axis.MajorGridlines?.Format, ChartFormatRole.MajorGridlines);
            Structure(axis.MinorGridlines?.Format, ChartFormatRole.MinorGridlines);
        }

        if (chart.PlotArea.Groups.Any(static group => group.Kind is ChartGroupKind.Area3D or ChartGroupKind.Bar3D or ChartGroupKind.Line3D or ChartGroupKind.Surface3D))
        {
            Structure(chart.Floor.Format, ChartFormatRole.Floor);
            Structure(chart.SideWall.Format, ChartFormatRole.Wall);
            Structure(chart.BackWall.Format, ChartFormatRole.Wall);
        }

        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            (ChartLines? series, ChartLines? drop, ChartLines? highLow, UpDownBars? bars) = group switch
            {
                BarChartGroup bar => (bar.SeriesLines, null, null, null),
                OfPieChartGroup pie => (pie.SeriesLines, null, null, null),
                LineChartGroup line => ((ChartLines?)null, line.DropLines, line.HighLowLines, line.UpDownBars),
                AreaChartGroup area => (null, area.DropLines, null, (UpDownBars?)null),
                StockChartGroup stock => (null, stock.DropLines, stock.HighLowLines, stock.UpDownBars),
                _ => default,
            };
            Structure(series?.Format, ChartFormatRole.Lines);
            Structure(drop?.Format, ChartFormatRole.Lines);
            Structure(highLow?.Format, ChartFormatRole.Lines);
            Structure(bars?.UpBars, ChartFormatRole.UpBars);
            Structure(bars?.DownBars, ChartFormatRole.DownBars);
            foreach (ChartSeries one in group.Series)
            {
                Data(appearance, group, one, palette, keepOverrides);
            }
        }

        ColorSpec text = AutomaticChartFormatting.TextColor(style);
        if (!keepOverrides || chart.TextFormat.DefaultRun.Fill is null)
        {
            chart.TextFormat.DefaultRun.Fill = new SolidFill(text);
        }
    }

    private static void Data(ChartAppearance appearance, ChartGroup group, ChartSeries series, string? palette, bool keepOverrides)
    {
        if (group is SurfaceChartGroup)
        {
            // A surface has colors for its bands. PowerPoint gives all of them the format of the first series when that has one.
            if (!keepOverrides)
            {
                (series.Format.Shape.Fill, series.Format.Shape.Line) = (null, null);
            }

            return;
        }

        ChartStyle style = appearance.Style;
        bool isLine = AutomaticColorResolver.IsDrawnAsLines(group);
        bool isVaried = AutomaticColorResolver.VariesByPoint(appearance.Chart!, group);
        ColorSpec color = ChartPalettes.Color(palette, style, series.Index, appearance.ColorCount);
        Set(series.Format, Of(color), keepOverrides);
        if (series.Marker is { } marker && isLine)
        {
            Set(marker.Format, AutomaticChartFormatting.Marker(style, color, appearance.Theme), keepOverrides);
        }

        int points = (group is BubbleChartGroup ? series.BubbleSizes : series.Values)?.PointCount ?? 0;
        if (!keepOverrides)
        {
            foreach (DataPointFormat point in series.PointFormatList.All.ToList())
            {
                if (!isVaried)
                {
                    Set(point.Format, Of(color), keepOverrides: false);
                }
            }
        }

        if (isVaried)
        {
            for (int index = 0; index < points; index++)
            {
                Set(series.GetOrCreatePointFormat(index).Format, Of(ChartPalettes.Color(palette, style, index, appearance.ColorCount)), keepOverrides);
            }
        }

        AutomaticFormat Of(ColorSpec own)
        {
            return isLine ? AutomaticChartFormatting.LineData(style, own, appearance.Theme) : AutomaticChartFormatting.FilledData(style, own, appearance.Theme);
        }
    }

    // Fill and line are declared; effects and 3D stay what the chart style gives.
    private static void Set(ChartElementFormat format, AutomaticFormat automatic, bool keepOverrides)
    {
        ShapeFormat shape = format.Shape;
        if (!keepOverrides || shape.Fill is null)
        {
            shape.Fill = automatic.Fill ?? Fill.None;
        }

        if (!keepOverrides || shape.Line is null)
        {
            shape.Line = automatic.Line ?? new LineProperties { Fill = Fill.None };
        }

        if (!keepOverrides)
        {
            shape.Effects = null;
        }
    }
}
