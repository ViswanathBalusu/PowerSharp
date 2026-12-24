// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>Maps the formatting of series, their points, labels, regression curves and error indicators (FR-ODP-273, FR-ODP-277).</summary>
/// <param name="editor">The edit that made the data of the chart.</param>
/// <param name="resolve">Finds the cells of an address.</param>
internal sealed class SeriesMapper(ChartDataEditor editor, Func<string?, DataBlock?> resolve)
{
    /// <summary>Maps a series that has its data.</summary>
    /// <param name="node">The <c>chart:series</c>.</param>
    /// <param name="series">The series, in its group.</param>
    public void Map(OdfChartNode node, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(series);
        OdfChartStyle style = node.GetStyle();
        ChartGroupKind kind = series.Group.Kind;
        bool isLinear = kind is ChartGroupKind.Line or ChartGroupKind.Line3D or ChartGroupKind.Scatter or ChartGroupKind.Stock || series.Group is RadarChartGroup { Style: not RadarStyle.Filled };
        if (isLinear)
        {
            // The fill color of a line is that of its symbols.
            ChartFormattingMapper.ApplyLine(style, series.Format);
        }
        else
        {
            ChartFormattingMapper.ApplyArea(style, series.Format);
        }

        if (ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.Marker) && kind != ChartGroupKind.Stock)
        {
            ChartFormattingMapper.ApplyMarker(style, series.GetOrCreateMarker);
        }

        if (ChartKindCapabilities.IsPieFamily(kind) && style.GetInteger("pie-offset") is { } offset)
        {
            series.Explosion = Math.Clamp(offset, 0, 400);
        }

        if (kind == ChartGroupKind.Bar3D && series.Group is BarChartGroup bars && style.Get("solid-type") is { } solid && ChartClassMapper.ShapeOf(solid) is var shape && shape != bars.Shape)
        {
            series.Shape = shape;
        }

        MapLabels(style, series);
        MapPoints(node, series, isLinear);
        foreach (OdfChartNode child in node.Children)
        {
            if (child.Is("regression-curve") || child.Is("mean-value"))
            {
                MapRegression(child, series);
            }
            else if (child.Is("error-indicator"))
            {
                MapErrors(child, series);
            }
        }

        // Before the elements, the properties of the series said what its curve and its errors are.
        if (node.Find("regression-curve") is null && style.Get("regression-type") is not (null or "none"))
        {
            MapRegression(style, null, series);
        }

        if (node.Find("error-indicator") is null && style.Get("error-category") is not (null or "none"))
        {
            MapErrors(style, ErrorBarDirection.Y, series);
        }
    }

    /// <summary>Gives a holder of labels what a style says.</summary>
    /// <param name="style">The style.</param>
    /// <param name="group">The group of the series.</param>
    /// <param name="create">Gets the labels.</param>
    public static void MapLabel(OdfChartStyle style, ChartGroup group, Func<DataLabelProperties> create)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(create);
        string? number = style.Get("data-label-number");
        bool value = number is "value" or "value-and-percentage";
        bool percentage = number is "percentage" or "value-and-percentage";
        bool category = style.GetFlag("data-label-text") == true;
        bool symbol = style.GetFlag("data-label-symbol") == true;
        bool name = style.GetFlag("data-label-series") == true;
        DataLabelProperties labels = create();
        labels.ShowPercentage = percentage;
        labels.ShowCategoryName = category;
        labels.ShowSeriesName = name;
        labels.ShowLegendKey = symbol;

        // The value of a bubble is its size.
        labels.ShowValue = value && group.Kind != ChartGroupKind.Bubble;
        labels.ShowBubbleSize = value && group.Kind == ChartGroupKind.Bubble;
        if (!(value || percentage || category || name))
        {
            return;
        }

        if (style.FindChild("label-separator") is { } separator)
        {
            string text = separator.Children.Count > 0 ? string.Join('\n', separator.Children.Select(static child => child.Text)) : separator.Text;

            // Programs write a line break as an element of the paragraph, which leaves an empty text.
            labels.Separator = text.Length == 0 ? "\n" : text;
        }

        if (style.Get("label-position") is { } wanted)
        {
            DataLabelPosition? position = MapPosition(wanted, group, out bool isExact);
            labels.LoadPosition(position);
            if (!isExact)
            {
                Report(style, "labelPosition");
            }
        }

        bool isLinked = style.GetFlag("link-data-style-to-source") ?? false;
        string? code = style.GetNumberFormat(percentage && !value);
        if (code is not null && !isLinked)
        {
            labels.NumberFormat = new AxisNumberFormat(code, SourceLinked: false);
        }

        style.ApplyText(labels.TextFormat);
    }

    // The nearest place that labels of the group can have.
    private static DataLabelPosition? MapPosition(string wanted, ChartGroup group, out bool isExact)
    {
        bool isStacked = group is BarChartGroup { Grouping: BarGrouping.Stacked or BarGrouping.PercentStacked };
        ImmutableArray<DataLabelPosition> allowed = ChartKindCapabilities.GetLabelPositions(group.Kind, isStacked);
        ReadOnlySpan<DataLabelPosition> candidates = wanted switch
        {
            "center" => [DataLabelPosition.Center],
            "inside" => [DataLabelPosition.InsideEnd, DataLabelPosition.Center],
            "outside" => [DataLabelPosition.OutsideEnd, DataLabelPosition.InsideEnd],
            "near-origin" => [DataLabelPosition.InsideBase, DataLabelPosition.Center],
            "top" => [DataLabelPosition.Top, DataLabelPosition.OutsideEnd, DataLabelPosition.InsideEnd],
            "bottom" => [DataLabelPosition.Bottom, DataLabelPosition.InsideBase],
            "left" => [DataLabelPosition.Left, DataLabelPosition.InsideBase],
            "right" => [DataLabelPosition.Right, DataLabelPosition.OutsideEnd, DataLabelPosition.InsideEnd],
            "top-left" or "bottom-left" => [DataLabelPosition.Left, DataLabelPosition.InsideBase],
            "top-right" or "bottom-right" => [DataLabelPosition.Right, DataLabelPosition.OutsideEnd, DataLabelPosition.InsideEnd],
            "avoid-overlap" => [DataLabelPosition.BestFit],
            _ => [],
        };
        for (int index = 0; index < candidates.Length; index++)
        {
            if (allowed.Contains(candidates[index]))
            {
                isExact = index == 0 && !wanted.Contains('-', StringComparison.Ordinal) || wanted is "near-origin" or "avoid-overlap" && index == 0;
                return candidates[index];
            }
        }

        // Automatic places are what avoids an overlap.
        isExact = wanted is "avoid-overlap";
        return null;
    }

    private static void MapLabels(OdfChartStyle style, ChartSeries series)
    {
        bool shows = style.Get("data-label-number") is not (null or "none") || style.GetFlag("data-label-text") == true || style.GetFlag("data-label-series") == true;
        if (shows)
        {
            MapLabel(style, series.Group, series.GetOrCreateDataLabels);
        }
    }

    private static void MapPoints(OdfChartNode node, ChartSeries series, bool isLinear)
    {
        int index = 0;
        int count = series.PointCount;
        foreach (OdfChartNode point in node.FindAll("data-point"))
        {
            int repeated = int.TryParse(point.Get("repeated"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int times) ? Math.Max(times, 1) : 1;
            int end = (int)Math.Min(index + (long)repeated, count);
            OdfChartNode? label = point.Find("data-label");
            if (point.Get("style-name") is null && label is null)
            {
                index = end;
                continue;
            }

            OdfChartStyle style = point.GetStyle();
            for (; index < end; index++)
            {
                int current = index;
                MapPoint(style, series, current, isLinear);
                if (label?.Text is { } text)
                {
                    DataLabel target = series.GetOrCreateDataLabels().GetOrCreateLabel(current);
                    if (target.ShowValue is null && style.Style is null)
                    {
                        target.ShowValue = true;
                    }

                    target.SetText(text.Clone());
                }
            }
        }
    }

    private static void MapPoint(OdfChartStyle style, ChartSeries series, int index, bool isLinear)
    {
        Fill? fill = isLinear ? null : style.MapFill();
        LineProperties? line = style.MapLine();
        if (fill is not null || line is not null)
        {
            DataPointFormat format = series.GetOrCreatePointFormat(index);
            format.Format.Fill = fill ?? format.Format.Fill;
            format.Format.Line = line ?? format.Format.Line;
        }

        if (ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.Marker) && style.Get("symbol-type") is not null)
        {
            ChartFormattingMapper.ApplyMarker(style, () => series.GetOrCreatePointFormat(index).GetOrCreateMarker());
        }

        if (ChartKindCapabilities.IsPieFamily(series.Group.Kind) && style.GetInteger("pie-offset") is { } offset)
        {
            series.GetOrCreatePointFormat(index).Explosion = Math.Clamp(offset, 0, 400);
        }

        if (style.Declares("data-label-"))
        {
            MapLabel(style, series.Group, () => series.GetOrCreateDataLabels().GetOrCreateLabel(index));
        }
    }

    private static void MapRegression(OdfChartNode node, ChartSeries series)
    {
        OdfChartStyle style = node.GetStyle();
        if (node.Is("mean-value"))
        {
            // The model has no line at the mean.
            Report(style, "meanValue");
            return;
        }

        MapRegression(style, node.Find("equation"), series);
    }

    private static void MapRegression(OdfChartStyle style, OdfChartNode? equation, ChartSeries series)
    {
        TrendlineType? type = style.Get("regression-type") switch
        {
            "linear" => TrendlineType.Linear,
            "logarithmic" => TrendlineType.Logarithmic,
            "exponential" => TrendlineType.Exponential,
            "power" => TrendlineType.Power,
            "polynomial" => TrendlineType.Polynomial,
            "moving-average" => TrendlineType.MovingAverage,
            _ => null,
        };
        if (type is not { } known || !ChartKindCapabilities.Supports(series.Group, ChartSeriesFeatures.Trendlines))
        {
            if (style.Get("regression-type") is not (null or "none"))
            {
                Report(style, "regression");
            }

            return;
        }

        Trendline line = series.AddTrendline(known);
        line.Name = style.Get("regression-name") is { Length: > 0 } name ? name : null;
        if (known == TrendlineType.Polynomial)
        {
            int degree = style.GetInteger("regression-max-degree") ?? 2;
            line.Order = Math.Clamp(degree, 2, 6);
            if (line.Order != degree)
            {
                Report(style, "regressionDegree");
            }
        }

        if (known == TrendlineType.MovingAverage)
        {
            line.Period = Math.Clamp(style.GetInteger("regression-period") ?? 2, 2, 255);
        }

        line.Forward = Math.Max(style.GetNumber("regression-extrapolate-forward") ?? 0, 0);
        line.Backward = Math.Max(style.GetNumber("regression-extrapolate-backward") ?? 0, 0);
        if (style.GetFlag("regression-force-intercept") == true)
        {
            line.Intercept = style.GetNumber("regression-intercept-value") ?? 0;
        }

        ChartFormattingMapper.ApplyLine(style, line.Format);
        if (equation is not null)
        {
            line.DisplayEquation = equation.Get("display-equation") is "true";
            line.DisplayRSquared = equation.Get("display-r-square") is "true";
            if (line.DisplayEquation || line.DisplayRSquared)
            {
                OdfChartStyle labelStyle = equation.GetStyle();
                TrendlineLabel label = line.GetOrCreateLabel();
                ChartFormattingMapper.ApplyArea(labelStyle, label.Format);
                labelStyle.ApplyText(label.TextFormat);
                if (labelStyle.GetNumberFormat() is { } code)
                {
                    label.NumberFormat = new AxisNumberFormat(code, SourceLinked: false);
                }
            }
        }
    }

    private void MapErrors(OdfChartNode node, ChartSeries series)
    {
        MapErrors(node.GetStyle(), node.Get("dimension") == "x" ? ErrorBarDirection.X : ErrorBarDirection.Y, series);
    }

    private void MapErrors(OdfChartStyle style, ErrorBarDirection direction, ChartSeries series)
    {
        string? category = style.Get("error-category");
        bool upper = style.GetFlag("error-upper-indicator") ?? true;
        bool lower = style.GetFlag("error-lower-indicator") ?? true;
        if (category is null or "none" || !(upper || lower))
        {
            return;
        }

        if (!ChartKindCapabilities.Supports(series.Group, direction == ErrorBarDirection.X ? ChartSeriesFeatures.ErrorBarsX : ChartSeriesFeatures.ErrorBarsY))
        {
            Report(style, "errorIndicator");
            return;
        }

        ErrorBars bars;
        switch (category)
        {
            case "constant":
                double above = Math.Abs(style.GetNumber("error-upper-limit") ?? 0);
                double below = Math.Abs(style.GetNumber("error-lower-limit") ?? above);
                if (above == below || !(upper && lower))
                {
                    bars = series.SetErrorBars(direction, ErrorBarValueType.Fixed, upper ? above : below);
                }
                else
                {
                    bars = series.SetErrorBars(direction, ErrorBarValueType.Custom, 0);
                    int count = Math.Max(series.PointCount, 1);
                    bars.SetCustomValues([.. Enumerable.Repeat<double?>(above, count)], [.. Enumerable.Repeat<double?>(below, count)]);
                }

                break;
            case "percentage":
                bars = series.SetErrorBars(direction, ErrorBarValueType.Percentage, Math.Abs(style.GetNumber("error-percentage") ?? 0));
                break;
            case "standard-deviation":
                bars = series.SetErrorBars(direction, ErrorBarValueType.StandardDeviation, 1);
                break;
            case "standard-error":
                bars = series.SetErrorBars(direction, ErrorBarValueType.StandardError, 0);
                break;
            case "variance" or "error-margin":
                // The model has no such kinds; their amounts are the same for all points.
                bars = series.SetErrorBars(direction, ErrorBarValueType.Fixed, Compute(series, direction, category, style.GetNumber("error-margin") ?? 0));
                Report(style, "errorIndicator");
                break;
            case "cell-range":
                DataBlock? plus = resolve(style.Get("error-upper-range"));
                DataBlock? minus = resolve(style.Get("error-lower-range"));
                if (plus is null && minus is null)
                {
                    Report(style, "errorIndicator");
                    return;
                }

                bars = series.SetErrorBars(direction, ErrorBarValueType.Custom, 0);
                _ = editor.Workbook;
                bars.SetCustomReferences(plus?.Format(), minus?.Format());
                break;
            default:
                Report(style, "errorIndicator");
                return;
        }

        bars.Type = (upper, lower) switch
        {
            (true, true) => ErrorBarType.Both,
            (true, false) => ErrorBarType.Plus,
            _ => ErrorBarType.Minus,
        };
        ChartFormattingMapper.ApplyLine(style, bars.Format);
    }

    private double Compute(ChartSeries series, ErrorBarDirection direction, string category, double margin)
    {
        ChartValues values = direction == ErrorBarDirection.X ? series.XValues : series.YValues;
        var numbers = new List<double>();
        if (DataBlock.Parse(values.Formula) is { } block)
        {
            Spreadsheet.Worksheet sheet = editor.GetSheet(block);
            for (int row = block.FirstRow; row <= block.LastRow; row++)
            {
                if (sheet[row, block.FirstColumn].Value is { Kind: Spreadsheet.CellValueKind.Number } cell)
                {
                    numbers.Add(cell.Number);
                }
            }
        }

        if (numbers.Count == 0)
        {
            return 0;
        }

        double result;
        if (category == "error-margin")
        {
            result = Math.Abs(numbers.Max() * margin / 100);
        }
        else
        {
            double mean = numbers.Average();
            result = numbers.Average(number => (number - mean) * (number - mean));
        }

        return double.IsFinite(result) ? result : 0;
    }

    private static void Report(OdfChartStyle style, string feature)
    {
        style.Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, style.Location, deduplicationKey: "odf.chart." + feature);
    }
}
