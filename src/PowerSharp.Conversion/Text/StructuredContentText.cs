// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Conversion;

/// <summary>The text of tables, SmartArt and charts, and the alternative text of shapes (spec 34 section 6.5 rules 3 and 4, FR-LOW-126).</summary>
internal static class StructuredContentText
{
    /// <summary>Gets the text of a table, diagram or chart.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="options">Which of the kinds give text.</param>
    /// <returns>The text, or <see langword="null"/> when the shape is of another kind, its kind is switched off, or it has no text.</returns>
    internal static string? Get(Shape shape, TextExtractionOptions options)
    {
        string? text = shape switch
        {
            Table table when options.IncludeTables => GetText(table),
            SmartArtFrame frame when options.IncludeSmartArt => SmartArtTextScope.GetText(frame.Diagram, options.IncludeHiddenSmartArtNodes),
            ChartFrame frame when options.IncludeChartText => GetText(frame.Chart),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>Adds the alternative text of a shape to its text, on a line of its own.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="text">The text of the shape, or <see langword="null"/>.</param>
    /// <param name="options">Whether alternative text is wanted.</param>
    /// <returns>The text with <c>[alt: ...]</c>; <paramref name="text"/> when the shape has no alternative text or is marked as decorative.</returns>
    internal static string? WithAltText(Shape shape, string? text, TextExtractionOptions options)
    {
        if (!options.IncludeAltText || shape.IsDecorative || string.IsNullOrWhiteSpace(shape.AltText))
        {
            return text;
        }

        string alt = "[alt: " + OnOneLine(shape.AltText) + "]";
        return text is null ? alt : text + "\n" + alt;
    }

    // Row-major: cells separated by TAB, rows by LF. The cells that a merged area covers are skipped; a line break or tab inside a cell is a space, so that the grid can be read back.
    private static string GetText(Table table)
    {
        var builder = new StringBuilder();
        for (int row = 0; row < table.Rows.Count; row++)
        {
            if (row > 0)
            {
                _ = builder.Append('\n');
            }

            bool isFirst = true;
            for (int column = 0; column < table.Columns.Count; column++)
            {
                TableCell cell = table[row, column];
                if (cell.MergeOrigin != cell)
                {
                    continue;
                }

                if (!isFirst)
                {
                    _ = builder.Append('\t');
                }

                isFirst = false;
                if (cell.TextBody is { } body && DocumentOrderExtractor.GetShapeText(body.Paragraphs) is { } text)
                {
                    _ = builder.Append(OnOneLine(text));
                }
            }
        }

        return builder.ToString();
    }

    // The title, the titles of the axes, the names of the series and the labels of the categories, each on a line.
    private static string GetText(Chart chart)
    {
        var lines = new List<string>();
        Add(chart.GetEffectiveTitle());
        foreach (ChartAxis axis in chart.PlotArea.Axes)
        {
            Add(axis.IsDeleted ? null : axis.Title?.GetEffectiveText());
        }

        IReadOnlyList<ChartSeries> series = chart.Series;
        foreach (ChartSeries one in series)
        {
            Add(one.GetEffectiveName());
        }

        if (series.Any(static one => one.Categories.PointCount > 0))
        {
            ChartSummary summary = chart.CreateSummary(new ChartSummaryOptions { MaxSeries = int.MaxValue, MaxCategories = int.MaxValue });
            foreach (string label in summary.Table.Header.Skip(1))
            {
                Add(label);
            }
        }

        return string.Join('\n', lines);

        void Add(string? text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                lines.Add(OnOneLine(text));
            }
        }
    }

    private static string OnOneLine(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
