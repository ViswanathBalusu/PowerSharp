// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Localization;

// The texts of SmartArt diagrams and of charts (FR-ENH-140, FR-AIS-040).
internal static partial class XliffSegmenter
{
    /// <summary>
    /// Tells whether a chart has texts that give no unit: data labels of its own, shapes drawn on it, or its data in another workbook, whose next refresh would undo a translation.
    /// </summary>
    internal static bool HasTextOutOfReach(Chart chart)
    {
        return chart.Data.SourceKind == ChartDataSourceKind.ExternalWorkbook
            || chart.UserShapes is not null
            || ChartReferences.GetAll(chart).Any(static holder => holder is ChartText text && text.Parent is DataLabel && text.PlainText.Length > 0);
    }

    private static void AddSmartArt(List<XliffUnit> units, SmartArtFrame frame, string prefix, XliffOptions options, UnitCounter counter)
    {
        int index = 0;
        foreach (SmartArtNode node in frame.Diagram.GetAllNodes())
        {
            AddBodyUnits(units, node.Text, string.Create(CultureInfo.InvariantCulture, $"{prefix}-n{index++}"), frame, XliffUnitKind.ShapeText, options.Granularity, counter);
        }
    }

    private static void AddChartText(List<XliffUnit> units, ChartFrame frame, string prefix, XliffOptions options, UnitCounter counter)
    {
        Chart chart = frame.Chart;
        if (chart.Data.SourceKind == ChartDataSourceKind.ExternalWorkbook)
        {
            return;
        }

        // The cells that a translation was written into, so that a second one does not take the first translation for its source.
        var written = new HashSet<(object Place, int Level, int Index)>();
        AddTitle(units, chart, frame, chart.Title, prefix + "-title", options, counter, written);
        int axisIndex = 0;
        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            AddTitle(units, chart, frame, axis.Title, string.Create(CultureInfo.InvariantCulture, $"{prefix}-axis{axisIndex++}"), options, counter, written);
        }

        IReadOnlyList<ChartSeries> series = chart.Series;
        for (int i = 0; i < series.Count; i++)
        {
            AddPlain(units, chart, frame, series[i].Name, string.Create(CultureInfo.InvariantCulture, $"{prefix}-ser{i}"), counter, written);
        }

        AddCategories(units, chart, frame, series, prefix, counter, written);
    }

    private static void AddTitle(
        List<XliffUnit> units,
        Chart chart,
        ChartFrame frame,
        ChartTitle? title,
        string prefix,
        XliffOptions options,
        UnitCounter counter,
        HashSet<(object Place, int Level, int Index)> written)
    {
        if (title?.Text is not { } text)
        {
            return;
        }

        if (text.Rich is { } body)
        {
            AddBodyUnits(units, body, prefix, frame, XliffUnitKind.ChartText, options.Granularity, counter);
        }
        else
        {
            AddPlain(units, chart, frame, text, prefix, counter, written);
        }
    }

    // A title that is no rich text, and the name of a series: a literal, or the text of a cell.
    private static void AddPlain(
        List<XliffUnit> units, Chart chart, ChartFrame frame, ChartText text, string id, UnitCounter counter, HashSet<(object Place, int Level, int Index)> written)
    {
        string source = text.PlainText;
        if (string.IsNullOrWhiteSpace(source) || text.Rich is not null)
        {
            return;
        }

        counter.Add();
        units.Add(new XliffUnit(id, XliffUnitKind.ChartText, source, frame, null, [])
        {
            Write = target =>
            {
                if (text.Formula is not { } formula)
                {
                    text.SetLiteral(target);
                }
                else if (chart.Data.HasWorkbook)
                {
                    WriteCells(chart, [formula], source, target, written);
                }
                else
                {
                    text.SetReference(formula, target);
                }
            },
        });
    }

    // Each distinct text once: the series of a chart share their categories.
    private static void AddCategories(
        List<XliffUnit> units,
        Chart chart,
        ChartFrame frame,
        IReadOnlyList<ChartSeries> series,
        string prefix,
        UnitCounter counter,
        HashSet<(object Place, int Level, int Index)> written)
    {
        List<ChartValues> holders = [.. series.Select(static item => item.Categories).Where(static values => values is { IsNumeric: false, PointCount: > 0 })];
        var texts = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ChartValues values in holders)
        {
            foreach (string?[] level in values.Content.Levels)
            {
                texts.AddRange(level.OfType<string>().Where(text => !string.IsNullOrWhiteSpace(text) && seen.Add(text)));
            }
        }

        for (int i = 0; i < texts.Count; i++)
        {
            string source = texts[i];
            counter.Add();
            units.Add(new XliffUnit(string.Create(CultureInfo.InvariantCulture, $"{prefix}-cat{i}"), XliffUnitKind.ChartText, source, frame, null, [])
            {
                Write = target =>
                {
                    string[] formulas = chart.Data.HasWorkbook ? [.. holders.Select(static values => values.Formula).OfType<string>().Distinct(StringComparer.Ordinal)] : [];
                    if (formulas.Length > 0)
                    {
                        WriteCells(chart, formulas, source, target, written);
                    }

                    foreach (ChartValues values in holders.Where(values => formulas.Length == 0 || values.Formula is null))
                    {
                        WriteCache(values, source, target, written);
                    }
                },
            });
        }
    }

    // Changes the cells of the references that show the source; the caches of the chart follow them.
    private static void WriteCells(Chart chart, string[] formulas, string source, string target, HashSet<(object Place, int Level, int Index)> written)
    {
        ChartData.EditCells(chart, workbook =>
        {
            foreach (string formula in formulas)
            {
                foreach (Cell cell in workbook.GetCells(formula))
                {
                    if (cell.Value is { Kind: CellValueKind.Text } value && string.Equals(value.Text, source, StringComparison.Ordinal) && written.Add((cell.Worksheet, cell.Row, cell.Column)))
                    {
                        cell.SetValue(target);
                    }
                }
            }
        });
    }

    private static void WriteCache(ChartValues values, string source, string target, HashSet<(object Place, int Level, int Index)> written)
    {
        ChartValueContent content = values.Content;
        string?[][] levels = [.. content.Levels.Select(static level => (string?[])level.Clone())];
        bool changed = false;
        for (int level = 0; level < levels.Length; level++)
        {
            for (int i = 0; i < levels[level].Length; i++)
            {
                if (string.Equals(levels[level][i], source, StringComparison.Ordinal) && written.Add((values, level, i)))
                {
                    levels[level][i] = target;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            values.SetContent(ChartValueContent.OfTexts(content.Formula, content.PointCount, levels).With(content.Element, content.NonNumericTexts));
        }
    }
}
