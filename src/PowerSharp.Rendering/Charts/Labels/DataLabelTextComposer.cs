// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Takes the labels of a series from the model (S17.16, FR-CHR-080 to FR-CHR-085). The texts are those of <see cref="DataLabelResolver"/>, as everywhere.</summary>
/// <param name="appearance">The style and the theme of the chart.</param>
/// <param name="chartText">The text formatting of the chart.</param>
/// <param name="cut">Shortens a text to the longest that is drawn.</param>
/// <param name="getKey">Gets the legend key of a point.</param>
internal sealed class DataLabelTextComposer(ChartAppearance appearance, ChartTextFormat? chartText, Func<string, string> cut, Func<PlottedSeries, int, DataLabelKey> getKey)
{
    private const int LabelsPerCheck = 1024;

    /// <summary>Gets the labels of a series, or <see langword="null"/> when it has none.</summary>
    /// <param name="series">The series of the model.</param>
    /// <param name="plotted">What is drawn of it.</param>
    /// <param name="showsBeyondAxis">Whether points beyond the ends of the axis have labels.</param>
    /// <param name="labelsLeft">How many labels the chart may still have; it is lowered.</param>
    /// <param name="isLimited">Set when labels were left out.</param>
    /// <param name="ct">Cancels the work.</param>
    internal DataLabelSeriesInput? Compose(ChartSeries series, PlottedSeries plotted, bool showsBeyondAxis, ref int labelsLeft, ref bool isLimited, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(plotted);
        if (!DataLabelVisibility.CanHaveLabels(series))
        {
            return null;
        }

        var shares = new Lazy<DataLabelShares>(() => new DataLabelShares(series));
        ImmutableArray<DataLabelInput>.Builder labels = ImmutableArray.CreateBuilder<DataLabelInput>();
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
                continue;
            }

            if (label.ShowsPercentage)
            {
                label = DataLabelResolver.Of(series, point, shares.Value);
            }

            (ChartTextStyle text, ChartElementStyle box) = label.Own is null ? common ??= GetStyles(label) : GetStyles(label);
            ChartTextInput input = label.Own?.Text?.Rich is { } rich
                ? new ChartTextInput(RichLabelBuilder.Build(rich, label), text)
                : new ChartTextInput(cut(label.GetText()), text);

            // PowerPoint draws nothing for a label without a text, not even the key.
            if (!ChartTagging.IsDrawn(input))
            {
                continue;
            }

            if (labelsLeft <= 0)
            {
                isLimited = true;
                break;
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

        return labels.Count == 0 ? null : new DataLabelSeriesInput(labels.ToImmutable(), GetLeaderLines(series), showsBeyondAxis);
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

    private (ChartTextStyle Text, ChartElementStyle Box) GetStyles(DataLabelResolver label)
    {
        (DataLabelProperties? own, DataLabelProperties? series, DataLabelProperties? group) = label.Levels;
        ChartElementStyle box = ChartElementStyle.None;
        foreach (DataLabelProperties? level in (ReadOnlySpan<DataLabelProperties?>)[group, series, own])
        {
            box = level is null ? box : box.With(ChartAutomaticFormat.Declared(level.Format));
        }

        return (new ChartTextStyle(10, false, ChartAutomaticFormat.Text(appearance), GetRichDefaults(label.Own), own?.TextFormat, series?.TextFormat, group?.TextFormat, chartText), box);
    }
}
