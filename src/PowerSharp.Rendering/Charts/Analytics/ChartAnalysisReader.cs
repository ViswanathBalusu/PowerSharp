// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Charts;

/// <summary>A trendline as it is drawn.</summary>
/// <param name="Spec">What to fit.</param>
/// <param name="Style">The line.</param>
/// <param name="Label">The label, or <see langword="null"/>.</param>
internal sealed record TrendlineInput(TrendlineSpec Spec, ChartElementStyle Style, TrendlineLabelInput? Label);

/// <summary>The label of a trendline.</summary>
/// <param name="ShowsEquation">Whether it shows the equation.</param>
/// <param name="ShowsRSquared">Whether it shows R².</param>
/// <param name="FormatCode">The number format, or <see langword="null"/>.</param>
/// <param name="Text">The formatting of the text.</param>
/// <param name="Style">The formatting of the box.</param>
/// <param name="Layout">The distance from the automatic place, or <see langword="null"/>.</param>
/// <param name="Own">A text that replaces the computed one, or <see langword="null"/>.</param>
internal sealed record TrendlineLabelInput(bool ShowsEquation, bool ShowsRSquared, string? FormatCode, ChartTextStyle Text, ChartElementStyle Style, ManualLayout? Layout, TextBody? Own);

/// <summary>The error bars of a series in one direction.</summary>
/// <param name="Direction">The direction.</param>
/// <param name="Type">Which sides have a bar.</param>
/// <param name="HasCaps">Whether the bars have caps.</param>
/// <param name="Spec">How long they are.</param>
/// <param name="Style">The line.</param>
internal sealed record ErrorBarInput(ErrorBarDirection Direction, ErrorBarType Type, bool HasCaps, ErrorBarSpec Spec, ChartElementStyle Style);

/// <summary>Takes the trendlines and error bars of a series from the model.</summary>
/// <param name="appearance">The style and the theme of the chart.</param>
/// <param name="chartText">The text formatting of the chart.</param>
internal sealed class ChartAnalysisReader(ChartAppearance appearance, ChartTextFormat? chartText)
{
    /// <summary>The largest number of trendlines, and of error bars, of one series. More of them tell nobody more, and each reads all points.</summary>
    internal const int MaxPerSeries = 64;

    /// <summary>Gets the line of a trendline, which the legend shows too.</summary>
    internal static ChartElementStyle GetStyle(ChartAppearance appearance, Trendline trendline)
    {
        ArgumentNullException.ThrowIfNull(trendline);
        return ChartAutomaticFormat.Structure(appearance, ChartFormatRole.Lines).With(ChartAutomaticFormat.Declared(trendline.Format));
    }

    /// <summary>Gets the trendlines of a series.</summary>
    internal ImmutableArray<TrendlineInput> ReadTrendlines(ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return
        [
            .. series.Trendlines.Take(MaxPerSeries).Select(line => new TrendlineInput(
                new TrendlineSpec(line.Type) { Order = line.Order, Period = line.Period, Forward = line.Forward, Backward = line.Backward, Intercept = line.Intercept },
                GetStyle(appearance, line) with { Fill = null },
                line.DisplayEquation || line.DisplayRSquared ? ReadLabel(line) : null)),
        ];
    }

    /// <summary>Gets the error bars of a series, those of the X values first, as PowerPoint draws them.</summary>
    /// <param name="series">The series.</param>
    /// <param name="count">The number of points.</param>
    internal ImmutableArray<ErrorBarInput> ReadErrorBars(ChartSeries series, int count)
    {
        ArgumentNullException.ThrowIfNull(series);
        return
        [
            .. series.ErrorBars.Take(MaxPerSeries).OrderBy(static bars => bars.Direction).Select(bars => new ErrorBarInput(
                bars.Direction,
                bars.Type,
                !bars.NoEndCap,
                new ErrorBarSpec(bars.ValueType, bars.Value) { Plus = ReadAmounts(bars.Plus, count), Minus = ReadAmounts(bars.Minus, count) },
                ChartAutomaticFormat.Structure(appearance, ChartFormatRole.Lines).With(ChartAutomaticFormat.Declared(bars.Format)) with { Fill = null })),
        ];
    }

    private static double[] ReadAmounts(ChartValues? source, int count)
    {
        double[] amounts = new double[Math.Min(source?.PointCount ?? 0, Math.Max(count, 1))];
        for (int i = 0; i < amounts.Length; i++)
        {
            ChartValue value = source!.GetOrBlank(i);
            amounts[i] = value.Kind == ChartValueKind.Number && double.IsFinite(value.Number) ? value.Number : double.NaN;
        }

        return amounts;
    }

    private TrendlineLabelInput ReadLabel(Trendline line)
    {
        TrendlineLabel? label = line.Label;
        ChartTextStyle text = ChartAutomaticFormat.Text(appearance, ChartTextRole.DataLabel, label?.TextFormat, chartText);
        string? format = label?.NumberFormat is { SourceLinked: false } own ? own.FormatCode : null;
        return new TrendlineLabelInput(line.DisplayEquation, line.DisplayRSquared, format, text, label is null ? ChartElementStyle.None : ChartAutomaticFormat.Declared(label.Format), label?.Layout, label?.Text?.Rich?.Clone());
    }
}
