// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>
/// Finds and replaces the images of a chart (spec 14 FR-IMG-047, FR-IMG-049): the picture fills and the effects of its elements, those of its text, the picture bullets and the pictures and fills of the shapes that are drawn
/// on it. The frame of the chart counts as the user of all of them.
/// </summary>
internal static class ChartImages
{
    /// <summary>Adds the images of a chart to a list of uses. A chart that was not read yet has none: a chart part with images is read with its page.</summary>
    /// <param name="frame">The frame of the chart.</param>
    /// <param name="uses">The list.</param>
    internal static void Collect(ChartFrame frame, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        if (frame.ChartIfRead is { } chart)
        {
            Collect(chart, frame, uses);
        }
    }

    /// <summary>Replaces an image wherever a chart has it.</summary>
    /// <param name="frame">The frame of the chart.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    internal static void ReplaceAll(ChartFrame frame, ImageReference old, ImageReference replacement)
    {
        if (frame.ChartIfRead is not { } chart)
        {
            return;
        }

        foreach (ChartElementFormat format in FormatsOf(chart).ToArray())
        {
            if (format.Fill is { } fill)
            {
                format.Fill = ImageHandles.Replace(fill, old, replacement);
            }

            if (format.Effects is { } effects)
            {
                format.Effects = ImageHandles.Replace(effects, old, replacement);
            }
        }

        foreach (TextBody body in TextsOf(chart).ToArray())
        {
            ReplaceInText(body, old, replacement);
        }

        foreach (Shape shape in ShapesOf(chart).ToArray())
        {
            if (shape is ChartFrame inner)
            {
                ReplaceAll(inner, old, replacement);
                continue;
            }

            if (shape is PictureFrame picture)
            {
                picture.Fill = ImageHandles.Replace(picture.Fill, old, replacement);
            }

            ImageCollection.ReplaceInFormat(shape, old, replacement);
            ReplaceInText(shape, old, replacement);
        }
    }

    /// <summary>Lists the formats of the elements of a chart.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The formats, also those that declare nothing.</returns>
    internal static IEnumerable<ChartElementFormat> FormatsOf(Chart chart)
    {
        yield return chart.Format;
        yield return chart.Floor.Format;
        yield return chart.SideWall.Format;
        yield return chart.BackWall.Format;
        yield return chart.PlotArea.Format;
        if (chart.PlotArea.SurfaceFormat is { } surface)
        {
            yield return surface;
        }

        if (chart.PlotArea.DataTable is { } table)
        {
            yield return table.Format;
        }

        if (chart.Legend is { } legend)
        {
            yield return legend.Format;
        }

        foreach (ChartTitle title in TitlesOf(chart))
        {
            yield return title.Format;
        }

        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            yield return axis.Format;
            if (axis.MajorGridlines is { } major)
            {
                yield return major.Format;
            }

            if (axis.MinorGridlines is { } minor)
            {
                yield return minor.Format;
            }
        }

        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            foreach (ChartElementFormat format in FormatsOf(group))
            {
                yield return format;
            }

            foreach (ChartSeries series in group.SeriesList)
            {
                foreach (ChartElementFormat format in FormatsOf(series))
                {
                    yield return format;
                }
            }
        }

        foreach (DataLabelProperties labels in LabelsOf(chart))
        {
            yield return labels.Format;
            if (labels is DataLabelSettings { LeaderLines: { } leaders })
            {
                yield return leaders.Format;
            }
        }
    }

    /// <summary>Lists the texts of a chart: the formatted ones, and those that hold the text format of an element.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The texts.</returns>
    internal static IEnumerable<TextBody> TextsOf(Chart chart)
    {
        yield return chart.TextFormat.Text;
        if (chart.PlotArea.DataTable is { } table)
        {
            yield return table.TextFormat.Text;
        }

        if (chart.Legend is { } legend)
        {
            yield return legend.TextFormat.Text;
            foreach (LegendEntry entry in legend.OverrideList.All)
            {
                if (entry.TextFormat is { } format)
                {
                    yield return format.Text;
                }
            }
        }

        foreach (ChartTitle title in TitlesOf(chart))
        {
            yield return title.TextFormat.Text;
            if (title.Text?.Rich is { } rich)
            {
                yield return rich;
            }
        }

        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            yield return axis.TextFormat.Text;
        }

        foreach (Trendline trendline in chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList).SelectMany(static series => series.TrendlineList))
        {
            if (trendline.Label is { } label)
            {
                yield return label.TextFormat.Text;
                if (label.Text?.Rich is { } rich)
                {
                    yield return rich;
                }
            }
        }

        foreach (DataLabelProperties labels in LabelsOf(chart))
        {
            yield return labels.TextFormat.Text;
            if (labels is DataLabel { Text.Rich: { } rich })
            {
                yield return rich;
            }
        }
    }

    private static void Collect(Chart chart, ChartFrame user, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        foreach (ChartElementFormat format in FormatsOf(chart))
        {
            ImageHandles.Collect(format.Fill, user, ImageUsageKind.ShapeFill, uses);
            ImageHandles.Collect(format.Effects, user, ImageUsageKind.ShapeFill, uses);
        }

        foreach (TextBody body in TextsOf(chart))
        {
            CollectText(body, user, uses);
        }

        foreach (Shape shape in ShapesOf(chart))
        {
            if (shape is ChartFrame { ChartIfRead: { } inner })
            {
                Collect(inner, user, uses);
                continue;
            }

            if (shape is PictureFrame picture)
            {
                ImageHandles.Collect(picture.Fill, user, ImageUsageKind.ShapeFill, uses);
            }

            ImageHandles.Collect(ImageUsageTracker.GetFormatFill(shape), user, ImageUsageKind.ShapeFill, uses);
            ImageHandles.Collect(ImageUsageTracker.GetFormatEffects(shape), user, ImageUsageKind.ShapeFill, uses);
            CollectText(shape, user, uses);
        }
    }

    private static void CollectText(ModelNode host, ChartFrame user, List<(ImageReference Reference, ImageUsage Usage)> uses)
    {
        foreach ((_, ImageReference image) in BulletImages.OfHost(host))
        {
            uses.Add((image, new ImageUsage(user, ImageUsageKind.ShapeFill, ImageUsageRole.Image)));
        }

        foreach (RunProperties run in RunImages.OfHost(host))
        {
            RunImages.Visit(run, fill => ImageHandles.Collect(fill, user, ImageUsageKind.ShapeFill, uses), effects => ImageHandles.Collect(effects, user, ImageUsageKind.ShapeFill, uses));
        }
    }

    private static void ReplaceInText(ModelNode host, ImageReference old, ImageReference replacement)
    {
        _ = BulletImages.ReplaceAll(host, old, replacement);
        RunImages.ReplaceAll(host, old, replacement);
    }

    private static IEnumerable<Shape> ShapesOf(Chart chart)
    {
        return chart.UserShapes?.Tree.Descendants() ?? [];
    }

    private static IEnumerable<ChartTitle> TitlesOf(Chart chart)
    {
        if (chart.Title is { } title)
        {
            yield return title;
        }

        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            if (axis.Title is { } own)
            {
                yield return own;
            }

            if (axis.DisplayUnits?.Label is { } units)
            {
                yield return units;
            }
        }
    }

    private static IEnumerable<ChartElementFormat> FormatsOf(ChartGroup group)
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
        foreach (ChartLines? lines in new[] { series, drop, highLow })
        {
            if (lines is not null)
            {
                yield return lines.Format;
            }
        }

        if (bars is not null)
        {
            yield return bars.UpBars;
            yield return bars.DownBars;
        }

        if (group is SurfaceChartGroup bands)
        {
            foreach (BandFormat band in bands.Bands.All)
            {
                yield return band.Format;
            }
        }
    }

    private static IEnumerable<ChartElementFormat> FormatsOf(ChartSeries series)
    {
        yield return series.Format;
        if (series.Marker is { } marker)
        {
            yield return marker.Format;
        }

        foreach (DataPointFormat point in series.PointFormatList.All)
        {
            yield return point.Format;
            if (point.Marker is { } own)
            {
                yield return own.Format;
            }
        }

        foreach (HierarchyLevelFormat level in series.HierarchyFormats.All)
        {
            yield return level.Format;
        }

        foreach (Trendline trendline in series.TrendlineList)
        {
            yield return trendline.Format;
            if (trendline.Label is { } label)
            {
                yield return label.Format;
            }
        }

        foreach (ErrorBars bars in series.ErrorBarList.Concat(series.RepeatedErrorBarList))
        {
            yield return bars.Format;
        }

        if (series.Extended is ParetoSettings pareto)
        {
            yield return pareto.LineFormat;
        }
    }

    private static IEnumerable<DataLabelProperties> LabelsOf(Chart chart)
    {
        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            foreach (DataLabelSettings? settings in group.SeriesList.Select(static series => series.DataLabels).Prepend(group.DataLabels))
            {
                if (settings is not null)
                {
                    yield return settings;
                    foreach (DataLabel label in settings.LabelList.All)
                    {
                        yield return label;
                    }
                }
            }

            foreach (HierarchyLevelFormat level in group.SeriesList.SelectMany(static series => series.HierarchyFormats.All))
            {
                if (level.Label is { } label)
                {
                    yield return label;
                }
            }
        }
    }
}
