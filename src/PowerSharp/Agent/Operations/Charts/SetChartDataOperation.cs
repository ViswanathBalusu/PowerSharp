// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The data of one series.</summary>
[ModelHierarchy]
public record ChartSeriesDataJson
{
    /// <summary>Gets the name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the values; <see langword="null"/> is a blank.</summary>
    public IReadOnlyList<double?>? Values { get; init; }

    /// <summary>Gets the X values of a scatter or bubble series.</summary>
    public IReadOnlyList<double?>? XValues { get; init; }

    /// <summary>Gets the sizes of the bubbles.</summary>
    public IReadOnlyList<double?>? BubbleSizes { get; init; }

    /// <summary>Gets the chart type of the series, such as <c>line</c>.</summary>
    public string? Type { get; init; }

    /// <summary>Gets the axis group of the series.</summary>
    [JsonConverter(typeof(ChartAxisGroupConverter))]
    public AxisGroup? AxisGroup { get; init; }
}

/// <summary>A change of one series that is there.</summary>
public sealed record ChartSeriesUpdateJson : ChartSeriesDataJson
{
    /// <summary>Gets the series: its position from 0, or its name.</summary>
    public required JsonElement Series { get; init; }
}

/// <summary>Writes the categories and the values of a chart (spec 16 section 12.3, FR-CHM-429).</summary>
public sealed record SetChartDataOperation() : DeckOperation("setChartData")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the categories: texts or numbers, or one list per level from the axis outwards.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Categories { get; init; }

    /// <summary>Gets all series of the chart; the others are removed. Give this or <see cref="SeriesUpdates"/>.</summary>
    public IReadOnlyList<ChartSeriesDataJson>? Series { get; init; }

    /// <summary>Gets changes of single series.</summary>
    public IReadOnlyList<ChartSeriesUpdateJson>? SeriesUpdates { get; init; }

    /// <summary>Gets how the entries of <see cref="Series"/> find the series whose formatting they keep; by position when left out.</summary>
    [JsonConverter(typeof(ChartSeriesMatchConverter))]
    public ChartSeriesMatch MatchSeriesBy { get; init; }

    /// <summary>Gets CSV text (RFC 4180) with a header row, the categories in the first column and one series per further column.</summary>
    public string? Csv { get; init; }

    /// <summary>Gets JSON data.</summary>
    public ChartJsonSourceJson? Json { get; init; }

    /// <summary>Gets the ref of a table whose first row names the series and whose first column holds the categories.</summary>
    public string? TableRef { get; init; }

    /// <summary>
    /// Gets a value indicating whether series beyond the new data are removed. Left out, a <see cref="Series"/> list replaces all series, and
    /// <see cref="Csv"/>, <see cref="Json"/> and <see cref="TableRef"/> keep the others.
    /// </summary>
    public bool? RemoveExtraSeries { get; init; }
}

/// <summary>How a new series list finds the series that are there.</summary>
public enum ChartSeriesMatch
{
    /// <summary>By position.</summary>
    Position,

    /// <summary>By name.</summary>
    Name,
}

internal static class SetChartDataOperations
{
    internal const int MaxSeries = 255;

    public static void Validate(SetChartDataOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is not { } path || !Is<Chart>(context, path, operation.Target, "a chart"))
        {
            return;
        }

        int sources = new object?[] { operation.Series, operation.SeriesUpdates, operation.Csv, operation.Json, operation.TableRef }.Count(static source => source is not null);
        bool hasCategories = operation.Categories.ValueKind != JsonValueKind.Undefined;
        if (sources > 1 || (hasCategories && (operation.Csv ?? operation.TableRef ?? (object?)operation.Json) is not null))
        {
            Report(context, ChartErrorCodes.DataShapeInvalid, operation.Series is not null && operation.SeriesUpdates is not null ? "/seriesUpdates" : "", "Give one of series, seriesUpdates, csv, json and tableRef; a data source brings its own categories.", operation.Target);
            return;
        }

        if (sources == 0 && !hasCategories)
        {
            Report(context, ChartErrorCodes.DataShapeInvalid, "", "Give categories, series, seriesUpdates, csv, json or tableRef.", operation.Target);
            return;
        }

        Table? table = null;
        if (operation.TableRef is { } tableRef)
        {
            if (!context.TryResolveTarget(tableRef, "/tableRef", out _, out object? node))
            {
                return;
            }

            table = node as Table;
            if (table is null)
            {
                Report(context, ChartErrorCodes.TableNotUsable, "/tableRef", "The ref does not name a table.", operation.Target, node.GetType().Name, "a table");
                return;
            }
        }

        _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, table, chart, fault));
    }

    public static void Apply(SetChartDataOperation operation, ApplyContext context)
    {
        Table? table = operation.TableRef is { } tableRef ? context.ResolveTarget<Table>(tableRef) : null;
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, table, chart, fault));
    }

    private static void Edit(SetChartDataOperation operation, Table? table, Chart chart, ChartFault fault)
    {
        if (operation.Csv is not null || operation.Json is not null || table is not null)
        {
            ChartSourceData? data = table is not null ? ChartDataSourceReader.FromTable(table, fault)
                : operation.Csv is { } csv ? ChartDataSourceReader.FromCsv(csv, fault) : ChartDataSourceReader.FromJson(operation.Json!, fault);
            if (data is not null)
            {
                chart.Data.Categories.Set(data.Categories);
                Replace(chart, [.. data.Series.Select(static series => new ChartSeriesDataJson { Name = series.Name, Values = series.Values })], operation.MatchSeriesBy, operation.RemoveExtraSeries ?? false, fault);
            }

            return;
        }

        if (operation.Categories.ValueKind != JsonValueKind.Undefined && !SetCategories(chart, operation.Categories, "/categories", fault))
        {
            return;
        }

        if (operation.Series is { } wanted)
        {
            Replace(chart, wanted, operation.MatchSeriesBy, operation.RemoveExtraSeries ?? true, fault);
        }
        else if (operation.SeriesUpdates is { } updates)
        {
            for (int i = 0; i < updates.Count; i++)
            {
                string pointer = Say($"/seriesUpdates/{i}");
                if (FindSeries(chart, updates[i].Series, pointer + "/series", fault) is not { } series || !Write(chart, series, updates[i], pointer, fault))
                {
                    return;
                }
            }
        }
    }

    private static ChartSeries? FindSeries(Chart chart, JsonElement reference, string pointer, ChartFault fault)
    {
        IReadOnlyList<ChartSeries> series = chart.Series;
        if (reference.ValueKind == JsonValueKind.Number && reference.TryGetInt32(out int index) && index >= 0 && index < series.Count)
        {
            return series[index];
        }

        if (reference.ValueKind == JsonValueKind.String && series.FirstOrDefault(item => item.GetEffectiveName() == reference.GetString()) is { } named)
        {
            return named;
        }

        fault(
            ChartErrorCodes.IndexOutOfRange,
            pointer,
            "The chart has no such series.",
            series.Count == 0 ? "no series" : Say($"0 to {series.Count - 1}, or a series name"),
            reference.ToString());
        return null;
    }

    private static void Replace(Chart chart, IReadOnlyList<ChartSeriesDataJson> wanted, ChartSeriesMatch match, bool removeExtra, ChartFault fault)
    {
        if (wanted.Count is 0 or > MaxSeries)
        {
            fault(wanted.Count == 0 ? ChartErrorCodes.DataShapeInvalid : ChartErrorCodes.LimitExceeded, "/series", "A chart has 1 to 255 series.", "1 to 255", Say($"{wanted.Count}"));
            return;
        }

        List<ChartSeries> existing = [.. chart.Series];
        var target = new ChartSeries?[wanted.Count];
        for (int i = 0; i < wanted.Count; i++)
        {
            ChartSeries? found = match == ChartSeriesMatch.Name
                ? existing.FirstOrDefault(item => item.GetEffectiveName() == wanted[i].Name && !target.Contains(item))
                : i < existing.Count ? existing[i] : null;
            target[i] = found;
        }

        for (int i = 0; i < wanted.Count; i++)
        {
            string pointer = Say($"/series/{i}");
            if (target[i] is null)
            {
                if (wanted[i].Values is not { } values)
                {
                    fault(ChartErrorCodes.DataShapeInvalid, pointer + "/values", "A new series needs values.", "values");
                    return;
                }

                if (!TryType(wanted[i].Type, pointer + "/type", fault, out ChartType? type))
                {
                    return;
                }

                target[i] = chart.Data.AddSeries(wanted[i].Name ?? Say($"Series {i + 1}"), values, type);
            }

            if (!Write(chart, target[i]!, wanted[i], pointer, fault))
            {
                return;
            }
        }

        foreach (ChartSeries series in existing)
        {
            if (removeExtra && !target.Contains(series))
            {
                chart.Data.RemoveSeries(series, clearCells: true);
            }
        }

        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            if (group is StockChartGroup && group.Series.Count is not (3 or 4))
            {
                fault(ChartErrorCodes.DataShapeInvalid, "/series", "A stock chart has three series (high, low, close) or four (with open).", "3 or 4 series", Say($"{group.Series.Count}"));
                return;
            }
        }
    }

    /// <summary>Writes what an entry gives into a series.</summary>
    internal static bool Write(Chart chart, ChartSeries series, ChartSeriesDataJson data, string pointer, ChartFault fault)
    {
        if (data.Name is { } name && series.GetEffectiveName() != name)
        {
            series.SetName(name);
        }

        if (data.Values is { } values)
        {
            series.SetValues(values);
        }

        if (data.XValues is { } x)
        {
            if (series.Group.Kind is not (ChartGroupKind.Scatter or ChartGroupKind.Bubble))
            {
                fault(ChartErrorCodes.DataShapeInvalid, pointer + "/xValues", "Only scatter and bubble series have X values.", "a scatter or bubble series", series.Group.Kind.ToString());
                return false;
            }

            ChartData.SetDimension(chart, series.XValues, x);
        }

        if (data.BubbleSizes is { } sizes)
        {
            if (series.BubbleSizes is not { } bubbles)
            {
                fault(ChartErrorCodes.DataShapeInvalid, pointer + "/bubbleSizes", "The series has no bubble sizes; only bubble series have them.", "a bubble series", series.Group.Kind.ToString());
                return false;
            }

            ChartData.SetDimension(chart, bubbles, sizes);
        }

        if (data.Type is not null || data.AxisGroup is not null)
        {
            if (!TryType(data.Type, pointer + "/type", fault, out ChartType? type))
            {
                return false;
            }

            AxisGroup group = data.AxisGroup ?? series.Group.AxisGroup;
            if (type is { } other)
            {
                series.SetType(other, group);
            }
            else if (group != series.Group.AxisGroup)
            {
                series.SetAxisGroup(group);
            }
        }

        return true;
    }

    /// <summary>Reads a type name; <see langword="null"/> gives <see langword="null"/>.</summary>
    internal static bool TryType(string? name, string pointer, ChartFault fault, out ChartType? type)
    {
        type = null;
        if (name is null)
        {
            return true;
        }

        if (name.Length > 0 && !char.IsAsciiDigit(name[0]) && !name.Contains(',', StringComparison.Ordinal) && Enum.TryParse(name, ignoreCase: true, out ChartType parsed)
            && parsed is not (ChartType.Combination or ChartType.Unknown))
        {
            type = parsed;
            return true;
        }

        var close = new NameSuggestions();
        foreach (ChartType candidate in Enum.GetValues<ChartType>())
        {
            if (candidate is not (ChartType.Combination or ChartType.Unknown))
            {
                string text = candidate.ToString();
                close.Offer(char.ToLowerInvariant(text[0]) + text[1..], name);
            }
        }

        string[] near = close.ToArray();
        fault(ChartErrorCodes.UnknownChartType, pointer, "There is no chart type of that name.", null, string.Join(", ", near), "Close names: " + string.Join(", ", near) + ".");
        return false;
    }

    /// <summary>Sets the categories from a list of texts or numbers, or from one list per level.</summary>
    internal static bool SetCategories(Chart chart, JsonElement categories, string pointer, ChartFault fault)
    {
        if (categories.ValueKind == JsonValueKind.Array && categories.GetArrayLength() > 0)
        {
            JsonElement first = categories[0];
            if (first.ValueKind == JsonValueKind.Array)
            {
                List<IReadOnlyList<string?>> levels = [];
                foreach (JsonElement level in categories.EnumerateArray())
                {
                    if (level.ValueKind != JsonValueKind.Array || !TryTexts(level, out List<string?>? texts))
                    {
                        break;
                    }

                    levels.Add(texts!);
                }

                if (levels.Count == categories.GetArrayLength() && levels.All(level => level.Count == levels[0].Count))
                {
                    chart.Data.Categories.Set(levels);
                    return true;
                }
            }
            else if (categories.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.Number))
            {
                chart.Data.Categories.SetNumbers([.. categories.EnumerateArray().Select(static item => item.GetDouble())]);
                return true;
            }
            else if (TryTexts(categories, out List<string?>? labels))
            {
                chart.Data.Categories.Set(labels!);
                return true;
            }
        }

        fault(ChartErrorCodes.DataShapeInvalid, pointer, "The categories are a list of texts or numbers, or lists of the same length, one per level.", "a list of texts or numbers", categories.ValueKind.ToString());
        return false;
    }

    private static bool TryTexts(JsonElement array, out List<string?>? texts)
    {
        texts = [];
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind is not (JsonValueKind.String or JsonValueKind.Null or JsonValueKind.Number))
            {
                texts = null;
                return false;
            }

            texts.Add(item.ValueKind == JsonValueKind.Number ? item.GetRawText() : item.GetString());
        }

        return true;
    }
}
