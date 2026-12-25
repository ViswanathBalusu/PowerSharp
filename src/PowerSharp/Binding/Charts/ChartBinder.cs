// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.Binding.Expressions;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>
/// Gives charts their data (FR-ENH-045): <c>{ "categories": [...], "series": [{ "name": ..., "values": [...] }] }</c>. The workbook and the caches of the chart hold the new
/// values afterwards. Series keep their formatting by position; a new series looks like the last one of the template, and series that the data does not have go away.
/// </summary>
internal static class ChartBinder
{
    private const string Form = "{ \"categories\": [...], \"series\": [{ \"name\": \"...\", \"values\": [...] }] }";

    /// <summary>Binds a chart.</summary>
    /// <param name="frame">The chart.</param>
    /// <param name="marker">The marker with the path.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <returns>What became of the marker, or <see langword="null"/> when the chart is gone.</returns>
    public static BindingOutcome? Bind(ChartFrame frame, BindingMarker marker, BindingScope scope, BindingSession session)
    {
        string path = marker.Path.ToString();
        BindingValue value = PathResolver.Resolve(marker.Path, scope);
        bool isNull = value.Kind == BindingValueKind.Json && value.Element.ValueKind == JsonValueKind.Null;
        if (!value.IsResolved || isNull)
        {
            if (!isNull && session.Missing(path) == BindingOutcome.Kept)
            {
                return BindingOutcome.Kept;
            }

            // The data of the template would be wrong here, and a chart without data shows nothing.
            session.Remove(frame);
            return null;
        }

        if (value.Kind != BindingValueKind.Json || value.Element.ValueKind != JsonValueKind.Object)
        {
            session.Fail("The value of the path '" + path + "' is not the data of a chart.", [Form], BindingSession.Describe(value));
            return BindingOutcome.Empty;
        }

        if (marker.Fit is not null)
        {
            session.Fail("The marker says how a picture fits, but the shape is a chart.", ["bind:path without ;fit="], "a chart");
            return BindingOutcome.Empty;
        }

        if (ChartValues.Read(value.Element, marker.Path, session) is not { } data)
        {
            return BindingOutcome.Empty;
        }

        session.Touch(frame);
        try
        {
            Write(frame.Chart, data, path, session);
        }
        catch (PowerSharpException exception) when (exception is not ResourceLimitExceededException)
        {
            session.Fail("The chart cannot take the data of the path '" + path + "': " + exception.Message);
        }

        return BindingOutcome.Bound;
    }

    private static void Write(Chart chart, ChartValues data, string path, BindingSession session)
    {
        int before = chart.Series.Count;
        ChartBindingResult result = chart.Data.Bind(
            ChartDataBinding.FromRows(data.Columns, data.Rows, new RowBindingOptions { MatchSeriesBy = ChartBindingMatch.Position, RemoveExtraSeries = true }));
        if (!result.IsApplied)
        {
            session.Fail("The chart cannot take the data of the path '" + path + "': " + result.RejectedCells[0].Reason, [Form]);
            return;
        }

        if (before > 0)
        {
            ChartSeries last = chart.Series[Math.Min(before, chart.Series.Count) - 1];
            foreach (ChartSeries added in chart.Series.Skip(before).ToArray())
            {
                added.CopyLookFrom(last);
            }
        }
    }

    /// <summary>The data as a table: a column of categories and one for each series.</summary>
    private sealed record ChartValues(string[] Columns, object?[][] Rows)
    {
        public static ChartValues? Read(JsonElement json, BindingPath path, BindingSession session)
        {
            if (!json.TryGetProperty("categories", out JsonElement categories) || categories.ValueKind != JsonValueKind.Array
                || !json.TryGetProperty("series", out JsonElement series) || series.ValueKind != JsonValueKind.Array
                || categories.GetArrayLength() == 0 || series.GetArrayLength() == 0)
            {
                session.Fail("The value of the path '" + path + "' is not the data of a chart: it needs 'categories' and 'series', two arrays that are not empty.", [Form], "an object without them");
                return null;
            }

            session.Limits.AddChart(categories.GetArrayLength(), series.GetArrayLength());
            string[] columns = new string[series.GetArrayLength() + 1];
            object?[][] rows = new object?[categories.GetArrayLength()][];
            columns[0] = "Category";
            int r = 0;
            foreach (JsonElement category in categories.EnumerateArray())
            {
                rows[r] = new object?[columns.Length];
                switch (category.ValueKind)
                {
                    case JsonValueKind.Null:
                        break;
                    case JsonValueKind.Number when category.TryGetDouble(out double number) && double.IsFinite(number):
                        rows[r][0] = number;
                        break;
                    case JsonValueKind.String when session.GetString(category, path) is { } text:
                        session.Limits.AddCharacters(text.Length);
                        rows[r][0] = BindingSession.CleanLine(text);
                        break;
                    default:
                        session.Fail(At(path, "categories", r) + " is not a text or a number.", ["a text", "a number", "null"], BindingSession.Describe(category));
                        return null;
                }

                r++;
            }

            int c = 1;
            foreach (JsonElement item in series.EnumerateArray())
            {
                if (!ReadSeries(item, c, columns, rows, path, session))
                {
                    return null;
                }

                c++;
            }

            return new ChartValues(columns, rows);
        }

        private static bool ReadSeries(JsonElement item, int column, string[] columns, object?[][] rows, BindingPath path, BindingSession session)
        {
            string place = At(path, "series", column - 1);
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("values", out JsonElement values) || values.ValueKind != JsonValueKind.Array)
            {
                session.Fail(place + " is not a series: it needs 'values', an array.", [Form], BindingSession.Describe(item));
                return false;
            }

            columns[column] = string.Create(CultureInfo.InvariantCulture, $"Series {column}");
            if (item.TryGetProperty("name", out JsonElement name) && name.ValueKind != JsonValueKind.Null)
            {
                if (name.ValueKind != JsonValueKind.String || session.GetString(name, path) is not { } text)
                {
                    session.Fail("The name of " + place + " is not a text.", ["a text"], BindingSession.Describe(name));
                    return false;
                }

                session.Limits.AddCharacters(text.Length);
                columns[column] = BindingSession.CleanLine(text);
            }

            if (values.GetArrayLength() > rows.Length)
            {
                session.Fail(
                    place + " has more values than there are categories.",
                    [string.Create(CultureInfo.InvariantCulture, $"at most {rows.Length} values")],
                    values.GetArrayLength().ToString(CultureInfo.InvariantCulture));
                return false;
            }

            int r = 0;
            foreach (JsonElement value in values.EnumerateArray())
            {
                if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number) && double.IsFinite(number))
                {
                    rows[r][column] = number;
                }
                else if (value.ValueKind != JsonValueKind.Null)
                {
                    session.Fail(string.Create(CultureInfo.InvariantCulture, $"{place} has a value at {r} that is not a number."), ["a number", "null"], BindingSession.Describe(value));
                    return false;
                }

                r++;
            }

            return true;
        }

        private static string At(BindingPath path, string member, int index)
        {
            return string.Create(CultureInfo.InvariantCulture, $"'{path}.{member}[{index}]'");
        }
    }
}
