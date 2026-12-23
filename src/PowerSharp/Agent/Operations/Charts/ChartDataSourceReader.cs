// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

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

/// <summary>The categories and the series that a data source holds.</summary>
internal sealed record ChartSourceData(IReadOnlyList<string?> Categories, IReadOnlyList<(string Name, IReadOnlyList<double?> Values)> Series);

/// <summary>Reads the CSV text, the JSON value and the table that an operation can take its data from.</summary>
internal static class ChartDataSourceReader
{
    /// <summary>Reads RFC 4180 text with a header row; the first column holds the categories and empty fields are blanks.</summary>
    public static ChartSourceData? FromCsv(string csv, ChartFault fault)
    {
        List<List<string>> rows = [];
        List<string> row = [];
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (quoted)
            {
                if (c != '"')
                {
                    _ = field.Append(c);
                }
                else if (i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    _ = field.Append('"');
                    i++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                EndField();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
                {
                    i++;
                }

                EndRow();
            }
            else
            {
                _ = field.Append(c);
            }
        }

        if (quoted)
        {
            fault(ChartErrorCodes.DataParseError, "/csv", "A quoted field has no closing quote.", "a closing quote");
            return null;
        }

        if (field.Length > 0 || row.Count > 0)
        {
            EndRow();
        }

        return FromGrid(rows, "/csv", ChartErrorCodes.DataParseError, fault);

        void EndField()
        {
            row.Add(field.ToString());
            _ = field.Clear();
        }

        void EndRow()
        {
            EndField();
            rows.Add(row);
            row = [];
        }
    }

    /// <summary>Reads a table: the first row names the series, the first column holds the categories.</summary>
    public static ChartSourceData? FromTable(Table table, ChartFault fault)
    {
        List<List<string>> rows = [];
        for (int r = 0; r < table.Rows.Count; r++)
        {
            List<string> row = [];
            for (int c = 0; c < table.Columns.Count; c++)
            {
                row.Add(table[r, c].TextBody is { } body ? AgentText.GetText(body).Trim() : string.Empty);
            }

            rows.Add(row);
        }

        return FromGrid(rows, "/tableRef", ChartErrorCodes.TableNotUsable, fault);
    }

    /// <summary>Reads an array of objects or an object of arrays.</summary>
    public static ChartSourceData? FromJson(ChartJsonSourceJson source, ChartFault fault)
    {
        if (!TrySelect(source.Value, source.Select ?? string.Empty, out JsonElement data))
        {
            fault(ChartErrorCodes.DataParseError, "/json/pointer", "The pointer selects nothing.", "a JSON pointer into value", source.Select);
            return null;
        }

        List<Dictionary<string, JsonElement>> records = [];
        List<string> names = [];
        if (data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0 && data.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.Object))
        {
            foreach (JsonElement item in data.EnumerateArray())
            {
                Dictionary<string, JsonElement> record = new(StringComparer.Ordinal);
                foreach (JsonProperty property in item.EnumerateObject())
                {
                    record[property.Name] = property.Value;
                    if (!names.Contains(property.Name))
                    {
                        names.Add(property.Name);
                    }
                }

                records.Add(record);
            }
        }
        else if (data.ValueKind == JsonValueKind.Object && data.EnumerateObject().Any()
            && data.EnumerateObject().All(property => property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() == data.EnumerateObject().First().Value.GetArrayLength()))
        {
            int length = data.EnumerateObject().First().Value.GetArrayLength();
            for (int i = 0; i < length; i++)
            {
                records.Add(data.EnumerateObject().ToDictionary(static property => property.Name, property => property.Value[i], StringComparer.Ordinal));
            }

            names.AddRange(data.EnumerateObject().Select(static property => property.Name));
        }
        else
        {
            fault(ChartErrorCodes.DataParseError, "/json/value", "The data is an array of objects, or an object of arrays of one length.", "objects or columns", data.ValueKind.ToString());
            return null;
        }

        string? category = source.CategoryField ?? names.FirstOrDefault(name => records.Any(record => record.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String));
        if (category is null || !names.Contains(category))
        {
            fault(ChartErrorCodes.DataParseError, "/json/categoryField", "No member holds the categories.", "a member with texts", category);
            return null;
        }

        IReadOnlyList<string> fields = source.SeriesFields
            ?? [.. names.Where(name => name != category && records.Any(record => record.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number))];
        if (fields.Count == 0 || fields.Any(name => !names.Contains(name)))
        {
            fault(ChartErrorCodes.DataParseError, "/json/seriesFields", "No member holds the values of a series.", "members with numbers");
            return null;
        }

        List<string?> categories = [.. records.Select(record => record.TryGetValue(category, out JsonElement value) && value.ValueKind != JsonValueKind.Null ? value.ToString() : null)];
        List<(string, IReadOnlyList<double?>)> series = [];
        foreach (string name in fields)
        {
            double?[] values = new double?[records.Count];
            for (int i = 0; i < records.Count; i++)
            {
                if (!records[i].TryGetValue(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
                {
                    continue;
                }

                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double number) || !double.IsFinite(number))
                {
                    fault(ChartErrorCodes.DataParseError, "/json/value", Say($"The member of row {i + 1} in series {series.Count + 1} is not a number."), "a number", value.ToString());
                    return null;
                }

                values[i] = number;
            }

            series.Add((name, values));
        }

        return new ChartSourceData(categories, series);
    }

    private static ChartSourceData? FromGrid(List<List<string>> rows, string pointer, string code, ChartFault fault)
    {
        if (rows.Count < 2 || rows[0].Count < 2 || rows.Any(row => row.Count != rows[0].Count))
        {
            fault(code, pointer, "The data needs a header row and at least one more row, a column of categories and at least one column of values, all rows of one length.", "2 or more rows and columns");
            return null;
        }

        List<(string, IReadOnlyList<double?>)> series = [];
        for (int c = 1; c < rows[0].Count; c++)
        {
            double?[] values = new double?[rows.Count - 1];
            for (int r = 1; r < rows.Count; r++)
            {
                string text = rows[r][c].Trim();
                if (text.Length == 0)
                {
                    continue;
                }

                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                {
                    fault(code, pointer, Say($"Row {r + 1}, column {c + 1} is not a number."), "a number with a point as the decimal mark, or nothing", text);
                    return null;
                }

                values[r - 1] = number;
            }

            series.Add((rows[0][c], values));
        }

        return new ChartSourceData([.. rows.Skip(1).Select(static row => (string?)row[0])], series);
    }

    private static bool TrySelect(JsonElement root, string pointer, out JsonElement found)
    {
        found = root;
        if (pointer.Length == 0)
        {
            return true;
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
