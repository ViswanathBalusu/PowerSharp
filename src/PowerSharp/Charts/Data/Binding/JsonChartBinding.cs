// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>How JSON is read.</summary>
public sealed record JsonBindingOptions
{
    /// <summary>Gets the JSON pointer (RFC 6901) of the node that holds the data; the whole value when <see langword="null"/>.</summary>
    public string? JsonPointer { get; init; }

    /// <summary>Gets the member of the categories; the first text member when <see langword="null"/>.</summary>
    public string? CategoryField { get; init; }

    /// <summary>Gets the members that are series; every member with numbers when <see langword="null"/>.</summary>
    public IReadOnlyList<string>? SeriesFields { get; init; }

    /// <summary>Gets a value indicating whether texts that hold numbers are taken as numbers.</summary>
    public bool CoerceStrings { get; init; }

    /// <summary>Gets how the series find the series of the chart.</summary>
    public ChartBindingMatch MatchSeriesBy { get; init; }

    /// <summary>Gets a value indicating whether series beyond the new data are removed.</summary>
    public bool RemoveExtraSeries { get; init; }
}

internal sealed record JsonChartBinding(JsonElement Json, JsonBindingOptions Options) : ChartDataBinding
{
    internal override ChartBindingMatch Match => Options.MatchSeriesBy;

    internal override bool RemovesExtraSeries => Options.RemoveExtraSeries;

    internal override ChartSourceData Read(CancellationToken cancellationToken)
    {
        if (!TrySelect(Json, Options.JsonPointer ?? string.Empty, out JsonElement data))
        {
            return ChartSourceData.Rejected("The pointer selects nothing.", "pointer");
        }

        List<string> names = [];
        Dictionary<string, int> indices = new(StringComparer.Ordinal);
        List<object?[]> rows = [];
        if (data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0 && data.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.Object))
        {
            // The names come first, so that every row has its final length.
            int members = 0;
            foreach (JsonElement item in data.EnumerateArray())
            {
                foreach (JsonProperty property in item.EnumerateObject())
                {
                    Count(ref members, cancellationToken);
                    if (indices.TryAdd(property.Name, names.Count))
                    {
                        names.Add(property.Name);
                    }
                }
            }

            // A row per object and a cell per name can be far more than the text holds.
            if ((long)names.Count * data.GetArrayLength() > (4L * members) + 65_536)
            {
                return ChartSourceData.Rejected("The objects have too many different members.");
            }

            foreach (JsonElement item in data.EnumerateArray())
            {
                object?[] row = new object?[names.Count];
                foreach (JsonProperty property in item.EnumerateObject())
                {
                    row[indices[property.Name]] = Read(property.Value);
                }

                rows.Add(row);
            }
        }
        else if (data.ValueKind == JsonValueKind.Object && data.EnumerateObject().Any()
            && data.EnumerateObject().All(property => property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() == data.EnumerateObject().First().Value.GetArrayLength()))
        {
            List<JsonElement> columns = [];
            foreach (JsonProperty property in data.EnumerateObject())
            {
                if (indices.TryAdd(property.Name, names.Count))
                {
                    names.Add(property.Name);
                    columns.Add(property.Value);
                }
            }

            rows = [.. Enumerable.Range(0, columns[0].GetArrayLength()).Select(_ => new object?[names.Count])];
            int cells = 0;
            for (int c = 0; c < columns.Count; c++)
            {
                int r = 0;
                foreach (JsonElement value in columns[c].EnumerateArray())
                {
                    Count(ref cells, cancellationToken);
                    rows[r++][c] = Read(value);
                }
            }
        }
        else
        {
            return ChartSourceData.Rejected("The data is an array of objects, or an object of arrays of one length.");
        }

        int category = -1;
        if (Options.CategoryField is { } field)
        {
            category = indices.GetValueOrDefault(field, -1);
        }
        else
        {
            category = Enumerable.Range(0, names.Count).FirstOrDefault(c => rows.Any(row => row[c] is string), -1);
        }

        if (category < 0)
        {
            return ChartSourceData.Rejected("No member holds the categories.", "categoryField");
        }

        List<int> series = Options.SeriesFields is { } fields
            ? [.. fields.Select(name => indices.GetValueOrDefault(name, -1))]
            : [.. Enumerable.Range(0, names.Count).Where(c => c != category && rows.Any(row => row[c] is double || (Options.CoerceStrings && row[c] is string text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))))];
        if (series.Count == 0 || series.Contains(-1))
        {
            return ChartSourceData.Rejected("No member holds the values of a series.", "seriesFields");
        }

        return ChartSourceData.Map(
            names,
            rows,
            category,
            series,
            Options.CoerceStrings ? ChartTextValues.Coerced : ChartTextValues.Rejected,
            CultureInfo.InvariantCulture,
            1,
            cancellationToken);
    }

    private static void Count(ref int cells, CancellationToken cancellationToken)
    {
        if ((++cells & 0xFFF) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static object? Read(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.TryGetDouble(out double number) ? number : double.PositiveInfinity,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => value,
        };
    }

    private static bool TrySelect(JsonElement root, string pointer, out JsonElement found)
    {
        found = root;
        if (pointer.Length == 0)
        {
            return found.ValueKind != JsonValueKind.Undefined;
        }

        if (pointer[0] != '/')
        {
            return false;
        }

        foreach (string raw in pointer[1..].Split('/'))
        {
            string token = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (found.ValueKind == JsonValueKind.Object && found.TryGetProperty(token, out JsonElement member))
            {
                found = member;
            }
            else if (found.ValueKind == JsonValueKind.Array && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < found.GetArrayLength())
            {
                found = found[index];
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
