// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>What data labels show.</summary>
public sealed record ChartLabelShowJson
{
    /// <summary>Gets a value indicating whether the value shows.</summary>
    public bool? Value { get; init; }

    /// <summary>Gets a value indicating whether the category shows.</summary>
    public bool? CategoryName { get; init; }

    /// <summary>Gets a value indicating whether the series name shows.</summary>
    public bool? SeriesName { get; init; }

    /// <summary>Gets a value indicating whether the percentage shows.</summary>
    public bool? Percentage { get; init; }

    /// <summary>Gets a value indicating whether the bubble size shows.</summary>
    public bool? BubbleSize { get; init; }

    /// <summary>Gets a value indicating whether the legend key shows.</summary>
    public bool? LegendKey { get; init; }

    /// <summary>Gets a value indicating whether the text of the cells of the label range shows.</summary>
    public bool? ValueFromCells { get; init; }
}

/// <summary>Changes the data labels of a chart, a series or a point (spec 16 section 12.3).</summary>
public sealed record SetDataLabelsOperation() : DeckOperation("setDataLabels")
{
    /// <summary>Gets the ref of the chart, the series or the point.</summary>
    public required string Target { get; init; }

    /// <summary>Gets what the labels show.</summary>
    public ChartLabelShowJson? Show { get; init; }

    /// <summary>Gets where the labels are.</summary>
    [JsonConverter(typeof(ChartDataLabelPositionConverter))]
    public DataLabelPosition? Position { get; init; }

    /// <summary>Gets the number format.</summary>
    public ChartNumberFormatJson? NumberFormat { get; init; }

    /// <summary>Gets the text between the parts of a label.</summary>
    public string? Separator { get; init; }

    /// <summary>Gets a value indicating whether leader lines show.</summary>
    public bool? LeaderLines { get; init; }

    /// <summary>Gets the font size in points.</summary>
    public double? FontSize { get; init; }

    /// <summary>Gets the color of the text.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets the text of the label of a point: a string or a list of runs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Text { get; init; }

    /// <summary>Gets the cells whose texts the labels of a series show, such as <c>Sheet1!$D$2:$D$5</c>.</summary>
    public string? ValueFromCellsRange { get; init; }

    /// <summary>Gets a value indicating whether the labels are removed.</summary>
    public bool Delete { get; init; }
}

internal static class SetDataLabelsOperations
{
    public static void Validate(SetDataLabelsOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path)
        {
            if (path.Node is not (Chart or ChartSeries or ChartDataPoint or DataLabel))
            {
                _ = Is<Chart>(context, path, operation.Target, "a chart, a series or a point");
                return;
            }

            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(SetDataLabelsOperation operation, ApplyContext context)
    {
        ChartPath path = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        if (operation.Text.ValueKind == JsonValueKind.Array && ChartTextSupport.TryRead(operation.Text, out _, out IReadOnlyList<TextRunJson>? runs)
            && SeriesOf(path.Chart, path).DataLabels?.Labels.FirstOrDefault(label => label.Index == path.Point) is { Text.Rich: { } body })
        {
            ChartTextSupport.WriteRuns(body, runs!);
        }
    }

    private static void Edit(SetDataLabelsOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault))
        {
            return;
        }

        if (operation.Text.ValueKind != JsonValueKind.Undefined && path.Point < 0)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/text", "Only the label of a point has a text of its own.", "a point");
            return;
        }

        if (operation.ValueFromCellsRange is not null && (path.Series < 0 || path.Point >= 0 || operation.Delete))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/valueFromCellsRange", "A range of label texts belongs to the labels of one series.", "a series");
            return;
        }

        if (path.Point >= 0)
        {
            ChartSeries series = SeriesOf(chart, path);
            DataLabelSettings settings = series.GetOrCreateDataLabels();
            DataLabel label = settings.GetOrCreateLabel(path.Point);
            if (!operation.Delete)
            {
                label.IsDeleted = false;
            }

            if (Set(operation, label, series.Group, fault) && operation.Text.ValueKind != JsonValueKind.Undefined)
            {
                if (!ChartTextSupport.TryRead(operation.Text, out string text, out _))
                {
                    fault(ChartErrorCodes.DataShapeInvalid, "/text", "The text is a string or a list of runs with a text each.", "a string or runs", operation.Text.ValueKind.ToString());
                    return;
                }

                label.EnsureText().SetRichText(text);
            }
        }
        else if (path.Series >= 0)
        {
            ChartSeries series = SeriesOf(chart, path);
            if (Set(operation, series.GetOrCreateDataLabels(), series.Group, fault) && Lines(operation, series.GetOrCreateDataLabels())
                && operation.ValueFromCellsRange is { } range)
            {
                series.GetOrCreateDataLabels().SetValueFromCellsRange(range);
                series.GetOrCreateDataLabels().ShowValueFromCells = operation.Show?.ValueFromCells ?? true;
            }
        }
        else
        {
            foreach (ChartGroup group in chart.PlotArea.Groups)
            {
                DataLabelSettings settings = group.GetOrCreateDataLabels();
                if (!Set(operation, settings, group, fault))
                {
                    return;
                }

                _ = Lines(operation, settings);
            }

            // Labels of single series would hide what the chart now says.
            foreach (ChartSeries series in chart.Series)
            {
                if (series.DataLabels is { } own && !Set(operation, own, series.Group, fault))
                {
                    return;
                }
            }
        }
    }

    private static bool Lines(SetDataLabelsOperation operation, DataLabelSettings settings)
    {
        if (operation.LeaderLines is { } lines)
        {
            settings.ShowLeaderLines = lines;
        }

        return true;
    }

    private static bool Set(SetDataLabelsOperation operation, DataLabelProperties labels, ChartGroup group, ChartFault fault)
    {
        if (operation.Delete)
        {
            labels.IsDeleted = true;
            return true;
        }

        if (operation.Position is { } position)
        {
            IReadOnlyList<DataLabelPosition> allowed = ChartKindCapabilities.GetLabelPositions(group.Kind, ChartKindCapabilities.IsStacked(group));
            if (!allowed.Contains(position))
            {
                string names = string.Join(", ", allowed);
                fault(ChartErrorCodes.LabelPositionNotAllowed, "/position", "The position is not allowed for this chart kind.", names, position.ToString(), "Allowed: " + names + ".");
                return false;
            }

            labels.Position = position;
        }

        if (operation.NumberFormat is { } format)
        {
            if (SetAxisOperations.Format(format, "/numberFormat", fault) is not { } code)
            {
                return false;
            }

            labels.NumberFormat = code;
        }

        if (operation.Show is { } show)
        {
            labels.ShowValue = show.Value ?? labels.ShowValue;
            labels.ShowCategoryName = show.CategoryName ?? labels.ShowCategoryName;
            labels.ShowSeriesName = show.SeriesName ?? labels.ShowSeriesName;
            labels.ShowPercentage = show.Percentage ?? labels.ShowPercentage;
            labels.ShowBubbleSize = show.BubbleSize ?? labels.ShowBubbleSize;
            labels.ShowLegendKey = show.LegendKey ?? labels.ShowLegendKey;
            labels.ShowValueFromCells = show.ValueFromCells ?? labels.ShowValueFromCells;
        }

        labels.Separator = operation.Separator ?? labels.Separator;
        _ = ChartTextSupport.Format(labels, new RunFormatJson { Size = operation.FontSize, Color = operation.Color });
        return true;
    }
}
