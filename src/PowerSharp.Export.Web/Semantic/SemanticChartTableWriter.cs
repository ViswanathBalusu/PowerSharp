// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Export.Web.Html;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>
/// Writes the data of a chart as a table below its figure (T30.03.03, FR-WEB-027, SR-WEB-004): a row for each category and a column for each series. The points of a scatter or
/// bubble chart have X values of their own in every series, so there each point is a row. The table has at most <see cref="MaxRows"/> rows and <see cref="MaxSeries"/> series, and
/// its caption says when that is not everything.
/// </summary>
internal sealed class SemanticChartTableWriter
{
    /// <summary>The largest number of rows below the header.</summary>
    internal const int MaxRows = 100;

    /// <summary>The largest number of series.</summary>
    internal const int MaxSeries = 20;

    /// <summary>The largest number of characters of a cell.</summary>
    internal const int MaxCellLength = 200;

    private readonly HtmlExportSession _session;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public SemanticChartTableWriter(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Writes the tables of a chart: one, or two when it has series with categories and series of points. A chart without values has none.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="chart">The chart.</param>
    public void Write(HtmlWriter writer, Chart chart)
    {
        if (!chart.IsReadable)
        {
            return;
        }

        ILookup<bool, ChartSeries> series = chart.Series.ToLookup(static item => item.Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble);
        WriteCategories(writer, chart, [.. series[false]]);
        WritePoints(writer, chart, [.. series[true]]);
    }

    private void WriteCategories(HtmlWriter writer, Chart chart, ChartSeries[] series)
    {
        ChartValues?[] values = [.. series.Take(MaxSeries).Select(GetMain)];
        ChartValues? categories = chart.Data.Categories.FindValues();
        int count = Math.Max(series.Max(static item => (int?)GetMain(item)?.PointCount) ?? 0, series.Length == 0 ? 0 : categories?.PointCount ?? 0);
        if (count == 0)
        {
            return;
        }

        string? axis = chart.PlotArea.Axes.FirstOrDefault(static item => !item.IsDeleted && item.Role == AxisRole.PrimaryCategory)?.Title?.GetEffectiveText();
        BeginTable(writer, chart, Cut("categories", MaxRows, count), Cut("series", MaxSeries, series.Length));
        WriteHeader(writer, axis);
        for (int i = 0; i < values.Length; i++)
        {
            WriteHeader(writer, series[i].GetEffectiveName(), ElementRef.TryOf(series[i], out ElementRef? reference) ? reference.ToString() : null);
        }

        BeginBody(writer);
        NumberFormatContext context = LegendEntryTexts.ContextOf(chart);
        int[][] groups = categories is null ? [] : [.. Enumerable.Range(1, Math.Max(categories.LevelCount - 1, 0)).Select(categories.Content.GetGroupStarts)];
        for (int row = 0; row < Math.Min(count, MaxRows); row++)
        {
            _ = writer.StartElement("tr");
            WriteCell(writer, GetCategory(categories, groups, row, context), scope: "row");
            foreach (ChartValues? item in values)
            {
                WriteCell(writer, Format(item, row, 0, context));
            }

            _ = writer.EndElement().NewLine();
        }

        EndTable(writer);
    }

    private void WritePoints(HtmlWriter writer, Chart chart, ChartSeries[] series)
    {
        int[] counts = [.. series.Select(static item => Math.Max(item.Values.PointCount, item.Categories.PointCount))];
        int count = counts.Sum();
        if (count == 0)
        {
            return;
        }

        // Every series that is shown gets the same share, and what short ones leave goes to the others.
        int shown = Math.Min(series.Length, MaxSeries);
        int[] rows = new int[shown];
        for (int left = MaxRows, before = -1; left > 0 && left != before;)
        {
            before = left;
            for (int i = 0; i < shown && left > 0; i++)
            {
                if (rows[i] < counts[i])
                {
                    rows[i]++;
                    left--;
                }
            }
        }

        bool hasSizes = series.Any(static item => item.BubbleSizes is { PointCount: > 0 });
        BeginTable(writer, chart, Cut("points", rows.Sum(), count), Cut("series", MaxSeries, series.Length));
        WriteHeader(writer, "Series");
        WriteHeader(writer, "X");
        WriteHeader(writer, "Y");
        if (hasSizes)
        {
            WriteHeader(writer, "Size");
        }

        BeginBody(writer);
        NumberFormatContext context = LegendEntryTexts.ContextOf(chart);
        for (int i = 0; i < shown; i++)
        {
            string name = series[i].GetEffectiveName();
            string? reference = ElementRef.TryOf(series[i], out ElementRef? parsed) ? parsed.ToString() : null;
            for (int point = 0; point < rows[i]; point++)
            {
                _ = writer.StartElement("tr");
                WriteCell(writer, name, scope: "row", reference: point == 0 ? reference : null);

                // Without X values, the points are numbered.
                WriteCell(writer, series[i].Categories.PointCount == 0 ? Number(point) : Format(series[i].Categories, point, 0, context));
                WriteCell(writer, Format(series[i].Values, point, 0, context));
                if (hasSizes)
                {
                    WriteCell(writer, Format(series[i].BubbleSizes, point, 0, context));
                }

                _ = writer.EndElement().NewLine();
            }
        }

        EndTable(writer);
    }

    private void BeginTable(HtmlWriter writer, Chart chart, params IEnumerable<string?> cuts)
    {
        string title = Shorten(chart.GetEffectiveTitle());
        string caption = title.Length == 0 ? "Chart data" : title;
        _ = writer.NewLine().StartElement("div").Attribute("class", "ps-table");
        if (_session.Options.SemanticLayer == HtmlSemanticLayer.Visible)
        {
            // As for a table of the slide: a wide one scrolls in its own box, which a keyboard has to reach.
            _ = writer.Attribute("role", "region").Attribute("aria-label", caption).Attribute("tabindex", "0");
        }

        _ = writer.StartElement("table");
        if (ElementRef.TryOf(chart, out ElementRef? reference))
        {
            _ = writer.Attribute("data-ref", reference.ToString());
        }

        string cut = string.Join(", ", cuts.Where(static text => text is not null));
        _ = writer.NewLine().StartElement("caption").Text(cut.Length == 0 ? caption : caption + " (" + cut + ")").EndElement().NewLine();
        _ = writer.StartElement("thead").NewLine().StartElement("tr");
    }

    private static void BeginBody(HtmlWriter writer)
    {
        _ = writer.EndElement().NewLine().EndElement().NewLine().StartElement("tbody").NewLine();
    }

    private static void EndTable(HtmlWriter writer)
    {
        _ = writer.EndElement().NewLine().EndElement().EndElement();
    }

    private static void WriteHeader(HtmlWriter writer, string? text, string? reference = null)
    {
        WriteCell(writer, text, scope: "col", reference);
    }

    private static void WriteCell(HtmlWriter writer, string? text, string? scope = null, string? reference = null)
    {
        // An empty cell heads nothing.
        string content = Shorten(text);
        bool isHeader = scope is not null && content.Length != 0;
        _ = writer.StartElement(isHeader ? "th" : "td");
        if (isHeader)
        {
            _ = writer.Attribute("scope", scope!);
        }

        if (reference is not null)
        {
            _ = writer.Attribute("data-ref", reference);
        }

        _ = writer.Text(content).EndElement();
    }

    private static ChartValues? GetMain(ChartSeries series)
    {
        return ChartDataLayout.GetMain(series, ChartDataLayout.GetShape(series.Group)) ?? series.Values;
    }

    // The labels of the groups that hold the category come first, the outer one before the inner ones.
    private static string GetCategory(ChartValues? categories, int[][] groups, int index, NumberFormatContext context)
    {
        if (categories is null || categories.PointCount == 0)
        {
            return Number(index);
        }

        if (index >= categories.PointCount)
        {
            return string.Empty;
        }

        IEnumerable<string> labels = Enumerable.Range(0, groups.Length + 1).Reverse().Select(level => Format(categories, level == 0 ? index : groups[level - 1][index], level, context));
        return string.Join(" / ", labels.Where(static label => label.Length != 0));
    }

    private static string Format(ChartValues? values, int index, int level, NumberFormatContext context)
    {
        if (values is null || index >= values.PointCount)
        {
            return string.Empty;
        }

        ChartValue value = values.GetValue(index, level);
        return value.Kind == ChartValueKind.Number
            ? NumberFormatter.Format(value.Number, NumberFormatCode.Parse(value.FormatCode ?? values.FormatCode ?? "General"), context).Text
            : value.Text ?? string.Empty;
    }

    private static string Number(int index)
    {
        return (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static string? Cut(string name, int shown, int count)
    {
        return shown >= count ? null : string.Create(CultureInfo.InvariantCulture, $"first {shown} of {count} {name}");
    }

    private static string Shorten(string? text)
    {
        string line = HtmlExportSession.OneLine(text);
        if (line.Length <= MaxCellLength)
        {
            return line;
        }

        int end = MaxCellLength - 1;
        return string.Concat(line.AsSpan(0, char.IsHighSurrogate(line[end - 1]) ? end - 1 : end), "\u2026");
    }
}
