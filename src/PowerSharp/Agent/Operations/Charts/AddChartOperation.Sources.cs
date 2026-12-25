// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Where JSON data for a chart is (spec 16 section 6.18).</summary>
public sealed record ChartJsonSourceJson
{
    /// <summary>Gets the data: an array of objects, or an object of arrays.</summary>
    public required JsonElement Value { get; init; }

    /// <summary>Gets the JSON pointer (RFC 6901) of the part of <see cref="Value"/> that holds the data; the whole value when left out.</summary>
    [JsonPropertyName("pointer")]
    public string? Select { get; init; }

    /// <summary>Gets the member that holds the categories; the first text member when left out.</summary>
    public string? CategoryField { get; init; }

    /// <summary>Gets the members that are series; every member with numbers when left out.</summary>
    public IReadOnlyList<string>? SeriesFields { get; init; }
}

/// <summary>Reads the CSV text, the JSON value and the table that <c>addChart</c> and <c>setChartData</c> can take their data from, through the data bindings.</summary>
internal static class ChartOperationSources
{
    /// <summary>Reads the one source that is given; with an error it is reported and <see langword="null"/> returns.</summary>
    public static ChartSourceData? Read(string? csv, ChartJsonSourceJson? json, Table? table, ChartFault fault)
    {
        ChartSourceData data;
        if (table is not null)
        {
            data = FromTable(table);
        }
        else if (csv is not null)
        {
            data = ChartDataBinding.FromCsv(csv).Read(CancellationToken.None);
        }
        else
        {
            var options = new JsonBindingOptions { JsonPointer = json!.Select, CategoryField = json.CategoryField, SeriesFields = json.SeriesFields };
            data = json.Value.ValueKind == JsonValueKind.Undefined
                ? ChartSourceData.Rejected("The json source has no value.")
                : ChartDataBinding.FromJson(json.Value, options).Read(CancellationToken.None);
        }

        if (data.Rejections is not [ChartBindingRejection first, ..])
        {
            return data;
        }

        string place = table is not null ? "/tableRef" : csv is not null ? "/csv" : "/json/" + first.Member;
        fault(table is not null ? ChartErrorCodes.TableNotUsable : ChartErrorCodes.DataParseError, place, first.Reason, "cells that are numbers with a point as the decimal mark, or nothing");
        return null;
    }

    private static ChartSourceData FromTable(Table table)
    {
        List<List<string>> rows = [];
        for (int r = 0; r < table.Rows.Count; r++)
        {
            List<string> row = [];
            for (int c = 0; c < table.Columns.Count; c++)
            {
                TableCell cell = table[r, c];
                if (cell.IsMergeOrigin)
                {
                    return ChartSourceData.Rejected("The table has merged cells.", "value", r + 1, c + 1);
                }

                row.Add(cell.TextBody is { } body ? AgentText.GetText(body).Trim() : string.Empty);
            }

            rows.Add(row);
        }

        return CsvChartBinding.FromGrid(rows, hasHeader: true, categoryColumn: null, CultureInfo.InvariantCulture, CancellationToken.None);
    }
}
