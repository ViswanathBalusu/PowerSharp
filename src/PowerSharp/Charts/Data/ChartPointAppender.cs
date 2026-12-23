// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Charts;

/// <summary>Adds one point to a series (FR-CHM-254). All dimensions that go with it, also those of the series that share its categories, grow by a blank, so the data stays one range.</summary>
internal static class ChartPointAppender
{
    /// <summary>Adds a point.</summary>
    /// <param name="editor">The edit.</param>
    /// <param name="series">The series.</param>
    /// <param name="labels">The labels of the category from the leaf outwards, or <see langword="null"/>.</param>
    /// <param name="x">The X value, or <see langword="null"/>.</param>
    /// <param name="value">The value.</param>
    /// <param name="size">The size of a bubble, or <see langword="null"/>.</param>
    /// <returns>The index of the point.</returns>
    public static int Append(ChartDataEditor editor, ChartSeries series, IReadOnlyList<string?>? labels, double? x, double? value, double? size)
    {
        ChartValues main = ChartDataLayout.GetOrCreateMain(series);
        int count = series.PointCount;
        if (count == 1 && ChartReferences.GetDimensions(series).All(static values => IsBlank(values)))
        {
            // The one cell of a series without data.
            count = 0;
        }

        ChartValueContent shared = series.Categories.Content;
        if (x is not null && series.Categories.Source == ChartValueSource.None)
        {
            // Without X values the points stand at 1, 2, 3 and so on.
            series.SetXValues([.. Enumerable.Range(1, count).Select(static number => (double?)number)]);
            shared = series.Categories.Content;
        }

        if (size is not null)
        {
            ExtendedChartDataEditor.Place(editor, series, series.GetOrCreateDimension(ChartDimension.BubbleSizes));
        }

        ExtendedChartDataEditor.Place(editor, series, main);
        Dictionary<string, DataBlock> grown = new(StringComparer.OrdinalIgnoreCase);
        foreach (ChartValues dimension in FindCompanions(editor.Chart, series, shared, count))
        {
            Grow(editor, dimension, count, grown);
        }

        Set(editor, main, count, value);
        if (x is not null)
        {
            Set(editor, series.Categories, count, x);
        }

        if (size is not null)
        {
            Set(editor, series.BubbleSizes!, count, size);
        }

        if (labels is not null)
        {
            SetLabels(editor, series, count, labels);
        }

        return count;
    }

    private static bool IsBlank(ChartValues values)
    {
        return values.PointCount == 0 || Enumerable.Range(0, values.LevelCount).All(level => values.GetValue(0, level).Kind == ChartValueKind.Blank);
    }

    // The dimensions of the series itself, and those of others with the same categories that end where it ends.
    private static List<ChartValues> FindCompanions(Chart chart, ChartSeries series, ChartValueContent shared, int count)
    {
        List<ChartValues> found = [];
        foreach (ChartSeries other in chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList))
        {
            bool isOwn = ReferenceEquals(other, series);
            bool isSharing = shared.Formula is { } formula ? string.Equals(other.Categories.Formula, formula, StringComparison.OrdinalIgnoreCase) : shared.Source != ChartValueSource.None && ReferenceEquals(other.Categories.Content, shared);
            if (isOwn || isSharing)
            {
                found.AddRange(ChartReferences.GetDimensions(other).Where(values =>
                    values.Source != ChartValueSource.None && (isOwn || ReferenceEquals(values, other.Categories) || values.PointCount == Math.Max(count, 1))));
            }
        }

        return found;
    }

    private static void Grow(ChartDataEditor editor, ChartValues values, int index, Dictionary<string, DataBlock> grown)
    {
        if (values.Formula is { } formula)
        {
            _ = editor.Workbook;
            if (!grown.TryGetValue(formula, out DataBlock block))
            {
                block = Require(values);
                block = block.Positions(editor.By) > index ? block : editor.Resize(block, index + 1);
                grown.Add(formula, block);
            }

            editor.Refer(values, block);
        }
        else if (values.IsNumeric)
        {
            values.SetContent(ChartValues.ToNumbers(GetPoints(values, Math.Max(values.PointCount, index + 1)), values.FormatCode));
        }
        else if (values.PointCount <= index)
        {
            values.SetContent(ChartValueContent.OfTexts(null, index + 1, [.. values.Content.Levels]));
        }
    }

    private static List<ChartValue> GetPoints(ChartValues values, int count)
    {
        return [.. Enumerable.Range(0, count).Select(values.GetOrBlank)];
    }

    private static DataBlock Require(ChartValues values)
    {
        return DataBlock.Parse(values.Formula)
            ?? throw new InvalidOperationException("The reference " + values.Formula + " is not one range of cells, so there is no place for a new point. Set a range with SetReference first.");
    }

    private static void Set(ChartDataEditor editor, ChartValues values, int index, double? number)
    {
        if (values.Formula is not null)
        {
            DataBlock block = Require(values);
            ChartDataEditor.SetNumber(editor.GetCell(block, block.FirstLine(editor.By), block.First(editor.By) + index), number);
            editor.Touch(values);
            return;
        }

        List<ChartValue> points = GetPoints(values, Math.Max(values.PointCount, index + 1));
        points[index] = number is { } given ? ChartValue.FromNumber(given) : ChartValue.Blank;
        values.SetContent(ChartValues.ToNumbers(points, values.FormatCode ?? "General"));
    }

    private static void SetLabels(ChartDataEditor editor, ChartSeries series, int index, IReadOnlyList<string?> labels)
    {
        ChartValues categories = series.Categories;
        if (categories.Source == ChartValueSource.None)
        {
            if (labels.Any(static label => label is not null))
            {
                ChartCategories all = series.Group.AxisGroup == AxisGroup.Secondary ? editor.Chart.Data.SecondaryCategories ?? editor.Chart.Data.Categories : editor.Chart.Data.Categories;
                all.Set([.. labels.Select(label => (IReadOnlyList<string?>)[.. Enumerable.Repeat<string?>(null, index), label])]);
            }

            return;
        }

        if (categories.Formula is not null)
        {
            DataBlock block = Require(categories);
            for (int level = 0; level < Math.Min(labels.Count, block.Lines(editor.By)); level++)
            {
                editor.GetCell(block, block.LastLine(editor.By) - level, block.First(editor.By) + index).SetValue(labels[level]);
            }

            return;
        }

        // A label among numbers makes all of them texts.
        ChartValueContent before = categories.Content;
        string?[][] texts = new string?[Math.Max(categories.LevelCount, 1)][];
        for (int level = 0; level < texts.Length; level++)
        {
            texts[level] = [.. Enumerable.Range(0, categories.PointCount).Select(point => categories.GetValue(point, level) is { Kind: not ChartValueKind.Blank } value ? value.ToString() : null)];
            texts[level][index] = level < labels.Count ? labels[level] : null;
        }

        var content = ChartValueContent.OfTexts(null, categories.PointCount, texts);
        foreach (ChartSeries other in editor.Chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList))
        {
            if (ReferenceEquals(other, series) || (other.Categories.Formula is null && HasSamePoints(other.Categories.Content, before)))
            {
                other.Categories.SetContent(content);
            }
        }
    }

    // Grow made a content of its own for each series that shared one.
    private static bool HasSamePoints(ChartValueContent one, ChartValueContent other)
    {
        if (ReferenceEquals(one, other))
        {
            return true;
        }

        if (one.Source == ChartValueSource.None || one.PointCount != other.PointCount || one.LevelCount != other.LevelCount)
        {
            return false;
        }

        for (int level = 0; level < one.LevelCount; level++)
        {
            for (int index = 0; index < one.PointCount; index++)
            {
                if (!one.Get(index, level).Equals(other.Get(index, level)))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
