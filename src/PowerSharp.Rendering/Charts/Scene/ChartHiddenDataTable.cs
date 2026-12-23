// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Puts the data of a chart after its figure as a table that is read out but not seen (T17.31.03, FR-CHR-196, FR-CHR-197). The texts are glyph runs without a fill and a line inside of
/// the frame.
/// </summary>
internal static class ChartHiddenDataTable
{
    private const double MaxTextSize = 10;
    private const double MinTextSize = 1;

    // A line of most fonts is about this much higher than their size.
    private const double LineHeight = 1.25;

    /// <summary>Draws the table of a chart that is a figure of its own.</summary>
    /// <param name="element">The element, whose figure is closed.</param>
    internal static void Emit(ElementContext element)
    {
        ArgumentNullException.ThrowIfNull(element);
        ChartAccessibilityOptions options = element.Page.Options.Charts.Accessibility;
        if (element.Shape is not ChartFrame frame || !IsWanted(element, options.DataTable) || !(element.Size.Width > 0 && element.Size.Height > 0))
        {
            return;
        }

        (ChartSummaryTable table, long omitted) = Create(frame.Chart, options.MaxDataTableCells);
        if (table.Rows.Count == 0 || table.Header.Count < 2)
        {
            return;
        }

        int firstText = element.Page.Texts.Count;
        using (var scope = EmissionScope.Open(element.Builder))
        {
            Draw(element, table, omitted, frame);
        }

        // Nobody sees these texts, so they do not count for the metrics of the page.
        element.Page.Texts.RemoveRange(firstText, element.Page.Texts.Count - firstText);
    }

    /// <summary>Gets the table with as many series as there is room for, and the number of values that it leaves out. It is always a rectangle, as PDF/UA asks.</summary>
    internal static (ChartSummaryTable Table, long Omitted) Create(Chart chart, int maxCells)
    {
        ArgumentNullException.ThrowIfNull(chart);
        IReadOnlyList<ChartSeries> series = chart.Series;
        int rows = Math.Clamp(series.Count, 1, (maxCells / 2) - 1);
        int columns = Math.Max(1, (maxCells / (rows + 1)) - 1);
        ChartSummaryTable table = chart.CreateSummary(new ChartSummaryOptions { MaxSeries = rows, MaxCategories = columns }).Table;
        long omitted = 0;
        for (int i = 0; i < series.Count; i++)
        {
            int count = (ChartDataLayout.GetMain(series[i], ChartDataLayout.GetShape(series[i].Group)) ?? series[i].Values).PointCount;
            omitted += i < rows ? Math.Max(0, count - columns) : count;
        }

        return (table, omitted);
    }

    // A chart in an artifact or in the figure of a group around it is not read on its own.
    private static bool IsWanted(ElementContext element, HiddenDataTableMode mode)
    {
        return mode switch
        {
            HiddenDataTableMode.Auto => element.Structure == ElementStructure.Whole,
            HiddenDataTableMode.Always => !element.Shape.IsDecorative && !StructureContext.IsInArtifact(element.Shape, element.Page) && !StructureContext.IsInFigure(element.Shape),
            _ => false,
        };
    }

    private static void Draw(ElementContext element, ChartSummaryTable table, long omitted, ChartFrame frame)
    {
        DisplayListBuilder builder = element.Builder;
        int lines = table.Rows.Count + 1 + (omitted > 0 ? 1 : 0);
        double height = element.Size.Height / (double)lines;
        double width = element.Size.Width / (double)table.Header.Count;
        var style = new ChartTextStyle(Math.Clamp(height / LineHeight, MinTextSize, MaxTextSize), false, new NoFill(), frame.Chart.TextFormat);
        var text = ChartTextMeasurer.Create(element.Page, frame);
        var texts = new ChartTextEmitter(element, Matrix3x2.CreateTranslation(ChartRenderer.GetCorner(element)));
        Begin(new StructureTag(StructureRole.Table, readingOrder: element.ReadingIndex + 1));
        AddRow(0, table.Header, static _ => TableHeaderScope.Column);
        for (int i = 0; i < table.Rows.Count; i++)
        {
            element.Page.CancellationToken.ThrowIfCancellationRequested();
            AddRow(i + 1, table.Rows[i], static column => column == 0 ? TableHeaderScope.Row : null);
        }

        if (omitted > 0)
        {
            Begin(new StructureTag(StructureRole.TR));
            AddCell(lines - 1, 0, ChartStrings.Default.MoreValues.Replace("{count}", omitted.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), null, table.Header.Count);
            builder.EndTag();
        }

        builder.EndTag();

        void Begin(StructureTag tag)
        {
            builder.BeginTag(builder.AddTag(tag));
        }

        void AddRow(int line, IReadOnlyList<string> cells, Func<int, TableHeaderScope?> getScope)
        {
            Begin(new StructureTag(StructureRole.TR));
            for (int column = 0; column < cells.Count; column++)
            {
                AddCell(line, column, cells[column], getScope(column));
            }

            builder.EndTag();
        }

        void AddCell(int line, int column, string content, TableHeaderScope? scope, int? columnSpan = null)
        {
            Begin(new StructureTag(scope is null ? StructureRole.TD : StructureRole.TH, headerScope: scope, columnSpan: columnSpan > 1 ? columnSpan : null));
            if (!string.IsNullOrWhiteSpace(content))
            {
                ChartTextBlock block = text.Measure(new ChartTextInput(content, style));

                // The text starts in its cell, but stays in the frame when it is longer.
                double left = Math.Max(0, Math.Min(column * width, element.Size.Width - block.TextWidth));
                texts.Emit(block, new ChartRect(left, line * height, block.TextWidth, height));
            }

            builder.EndTag();
        }
    }
}
