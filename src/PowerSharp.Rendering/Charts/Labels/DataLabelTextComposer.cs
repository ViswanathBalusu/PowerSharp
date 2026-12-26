// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Charts;

/// <summary>Takes the labels of a series from the model (S17.16, FR-CHR-080 to FR-CHR-085). The texts are those of <see cref="DataLabelResolver"/>, as everywhere.</summary>
/// <param name="appearance">The style and the theme of the chart.</param>
/// <param name="chartText">The text formatting of the chart.</param>
/// <param name="cut">Shortens a text to the longest that is drawn.</param>
/// <param name="getKey">Gets the legend key of a point.</param>
internal sealed class DataLabelTextComposer(ChartAppearance appearance, ChartTextFormat? chartText, Func<string, string> cut, Func<PlottedSeries, int, DataLabelKey> getKey)
{
    private const int LabelsPerCheck = 1024;

    // Room for the labels of a usual series; one with many points may have labels for a few of them only.
    private const int FirstLabels = 64;

    /// <summary>Gets the labels of a series, or <see langword="null"/> when it has none.</summary>
    /// <param name="series">The series of the model.</param>
    /// <param name="plotted">What is drawn of it.</param>
    /// <param name="showsBeyondAxis">Whether points beyond the ends of the axis have labels.</param>
    /// <param name="labelsLeft">How many labels the chart may still have; it is lowered.</param>
    /// <param name="cutLabels">Gets the number of labels that are left out, those that would have no text too.</param>
    /// <param name="ct">Cancels the work.</param>
    internal DataLabelSeriesInput? Compose(ChartSeries series, PlottedSeries plotted, bool showsBeyondAxis, ref int labelsLeft, ref int cutLabels, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(plotted);
        if (!DataLabelVisibility.CanHaveLabels(series))
        {
            return null;
        }

        var shares = new Lazy<DataLabelShares>(() => new DataLabelShares(series));
        ImmutableArray<DataLabelInput>.Builder labels = ImmutableArray.CreateBuilder<DataLabelInput>(Math.Min(plotted.Values.Length, FirstLabels));
        ImmutableArray<int>.Builder withoutValue = ImmutableArray.CreateBuilder<int>();
        (ChartTextStyle Text, ChartElementStyle Box)? common = null;
        for (int point = 0; point < plotted.Values.Length; point++)
        {
            if (point % LabelsPerCheck == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            var label = DataLabelResolver.Of(series, point);
            if (!DataLabelVisibility.IsShown(label, plotted))
            {
                if (label.IsDeclared)
                {
                    withoutValue.Add(point);
                }

                continue;
            }

            if (cutLabels > 0)
            {
                cutLabels++;
                continue;
            }

            if (label.ShowsPercentage)
            {
                label = DataLabelResolver.Of(series, point, shares.Value);
            }

            (ChartTextStyle text, ChartElementStyle box) = label.Own is null ? common ??= GetStyles(label) : GetStyles(label);
            ChartTextInput input = label.Own?.Text?.Rich is { } rich
                ? CutRich(new ChartTextInput(RichLabelBuilder.Build(rich, label), text), cut)
                : new ChartTextInput(cut(label.GetText()), text);

            // PowerPoint draws nothing for a label without a text, not even the key.
            if (!ChartTagging.IsDrawn(input))
            {
                continue;
            }

            if (labelsLeft <= 0)
            {
                cutLabels = 1;
                continue;
            }

            labelsLeft--;
            labels.Add(new DataLabelInput(point, input, box)
            {
                Position = label.Position,
                HasInvalidPosition = label.HasInvalidPosition,
                Key = label.ShowsLegendKey ? getKey(plotted, point) : null,
                Layout = label.Own?.Layout,
                Size = label.Own?.ReadSizeLayout,
                Callout = label.CalloutShape,
            });
        }

        return labels.Count == 0 ? null : new DataLabelSeriesInput(labels.DrainToImmutable(), GetLeaderLines(series), showsBeyondAxis) { WithoutValue = withoutValue.ToImmutable() };
    }

    // A rich text that is too long is drawn plain.
    private static ChartTextInput CutRich(ChartTextInput input, Func<string, string> cut)
    {
        string text = cut(input.Text);
        return text.Length == input.Text.Length ? input : new ChartTextInput(text, input.Style);
    }

    /// <summary>Gets the labels of the marks of an extended chart, or <see langword="null"/> when they have none.</summary>
    /// <param name="series">The series of the model.</param>
    /// <param name="plotted">What is drawn of it.</param>
    /// <param name="marks">The marks: the number that the label gets, what it says, its position, and the color of its text when the file declares none.</param>
    /// <param name="labelsLeft">How many labels the chart may still have; it is lowered.</param>
    /// <param name="cutLabels">Gets the number of labels that are left out, those that would have no text too.</param>
    /// <param name="ct">Cancels the work.</param>
    internal DataLabelSeriesInput? Compose(ChartSeries series, PlottedSeries plotted, IEnumerable<ChartExLabelMark> marks, ref int labelsLeft, ref int cutLabels, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(marks);
        if (!DataLabelVisibility.CanHaveLabels(series))
        {
            return null;
        }

        ImmutableArray<DataLabelInput>.Builder labels = ImmutableArray.CreateBuilder<DataLabelInput>();
        var common = new Dictionary<ColorSpec, (ChartTextStyle Text, ChartElementStyle Box)>();
        ColorSpec usual = appearance.TextColor(ChartTextRole.DataLabel);
        foreach (ChartExLabelMark mark in marks)
        {
            if (labels.Count % LabelsPerCheck == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            var label = DataLabelResolver.Of(series, mark.Content);
            if (!label.IsVisible)
            {
                continue;
            }

            if (cutLabels > 0)
            {
                cutLabels++;
                continue;
            }

            ColorSpec color = mark.TextColor ?? usual;
            if (label.Own is not null || !common.TryGetValue(color, out (ChartTextStyle Text, ChartElementStyle Box) style))
            {
                style = GetStyles(label, color);
                if (label.Own is null)
                {
                    common.Add(color, style);
                }
            }

            ChartTextInput input = label.Own?.Text?.Rich is { } rich
                ? CutRich(new ChartTextInput(RichLabelBuilder.Build(rich, label), style.Text), cut)
                : new ChartTextInput(cut(label.GetText()), style.Text) { Alignment = mark.Alignment };
            if (!ChartTagging.IsDrawn(input))
            {
                continue;
            }

            if (labelsLeft <= 0)
            {
                cutLabels = 1;
                continue;
            }

            labelsLeft--;
            labels.Add(new DataLabelInput(mark.Point, input, style.Box)
            {
                Position = mark.Position,
                HasInvalidPosition = mark.HasInvalidPosition,
                Key = label.ShowsLegendKey ? getKey(plotted, mark.Point) : null,
            });
        }

        return labels.Count == 0 ? null : new DataLabelSeriesInput(labels.ToImmutable(), null, ShowsBeyondAxis: false);
    }

    // PowerPoint draws the lines of a pie unless the file says no, and those of the other kinds only when it says yes.
    private static ChartElementStyle? GetLeaderLines(ChartSeries series)
    {
        DataLabelSettings? settings = series.DataLabels ?? series.GroupOrNull?.DataLabels;
        bool isPie = series.GroupOrNull is { Kind: ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.OfPie };
        return settings?.ShowLeaderLines ?? isPie
            ? settings?.LeaderLines is { } lines ? ChartDecorationFormat.Lines.With(ChartAutomaticFormat.Declared(lines.Format)) : ChartDecorationFormat.Lines
            : null;
    }

    // The defaults of the first paragraph of a text of its own hold for all its paragraphs.
    private static ChartTextFormat? GetRichDefaults(DataLabel? label)
    {
        if (label?.Text?.Rich is not { Paragraphs.Count: > 0 } rich)
        {
            return null;
        }

        var format = new ChartTextFormat();
        format.Load(rich.Clone());
        return format;
    }

    private (ChartTextStyle Text, ChartElementStyle Box) GetStyles(DataLabelResolver label, ColorSpec? color = null)
    {
        (DataLabelProperties? own, DataLabelProperties? series, DataLabelProperties? group) = label.Levels;
        ChartElementStyle box = ChartElementStyle.None;
        foreach (DataLabelProperties? level in (ReadOnlySpan<DataLabelProperties?>)[group, series, own])
        {
            box = level is null ? box : box.With(ChartAutomaticFormat.Declared(level.Format));
        }

        return (ChartAutomaticFormat.Text(appearance, ChartTextRole.DataLabel, color, GetRichDefaults(label.Own), own?.TextFormat, series?.TextFormat, group?.TextFormat, chartText), box);
    }
}
