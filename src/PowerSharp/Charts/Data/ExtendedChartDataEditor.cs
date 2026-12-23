// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>What the data of extended charts needs beyond that of classic ones: dimensions that come later, and the paths of a hierarchy (FR-CHM-221, FR-CHM-253, FR-CHM-254).</summary>
internal static class ExtendedChartDataEditor
{
    /// <summary>Gives a dimension without data a line of cells beside those of its series: X values before the values, others behind them. A chart whose data is literal, or a series without cells, gets none.</summary>
    /// <param name="editor">The edit.</param>
    /// <param name="series">The series.</param>
    /// <param name="dimension">Its dimension.</param>
    public static void Place(ChartDataEditor editor, ChartSeries series, ChartValues dimension)
    {
        if (dimension.Source != ChartValueSource.None
            || !ChartData.UsesCells(editor.Chart.Series)
            || (ChartDataLayout.FindMainBlock(series) ?? DataBlock.Parse(series.Categories.Formula)) is not { } block)
        {
            return;
        }

        _ = editor.Workbook;
        int line = ReferenceEquals(dimension, series.Categories) ? block.FirstLine(editor.By) : block.LastLine(editor.By) + 1;
        editor.InsertLines(block, line, 1);
        editor.Refer(dimension, block.WithLines(editor.By, line, line));
    }

    /// <summary>Turns a path into the labels of the levels.</summary>
    /// <param name="categories">The categories that the path is to follow.</param>
    /// <param name="path">The names from the outside to the leaf.</param>
    /// <returns>The labels from the leaf outwards. An outer label is <see langword="null"/> while the point stays in the group of the one before it.</returns>
    public static IReadOnlyList<string?> GetLabels(ChartValues categories, IReadOnlyList<string?> path)
    {
        int levels = categories.LevelCount == 0 ? path.Count : categories.LevelCount;
        if (path.Count == 0 || path.Count > levels)
        {
            throw new ArgumentException("The path has " + path.Count + " names and must have from 1 to " + levels + ".", nameof(path));
        }

        string?[] labels = new string?[levels];
        bool isInGroup = true;
        for (int index = 0; index < path.Count; index++)
        {
            int level = levels - 1 - index;
            isInGroup = isInGroup && level > 0 && index + 1 < path.Count && path[index] is not null && path[index] == FindLastLabel(categories, level);
            labels[level] = isInGroup ? null : path[index];
        }

        return labels;
    }

    private static string? FindLastLabel(ChartValues categories, int level)
    {
        for (int index = categories.PointCount - 1; index >= 0 && level < categories.LevelCount; index--)
        {
            if (categories.GetValue(index, level) is { Kind: not ChartValueKind.Blank } label)
            {
                return label.ToString();
            }
        }

        return null;
    }
}
