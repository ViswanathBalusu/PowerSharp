// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>A category of a chart.</summary>
/// <param name="Index">The index.</param>
/// <param name="Value">The label next to the axis.</param>
/// <param name="GroupLabels">The labels of the groups that contain the category, from the inner to the outer level; empty for categories with one level.</param>
public readonly record struct ChartCategory(int Index, ChartValue Value, IReadOnlyList<string?> GroupLabels);

/// <summary>Categories that share a label of an outer level.</summary>
/// <param name="Level">The level.</param>
/// <param name="Start">The index of the first category.</param>
/// <param name="Count">The number of categories.</param>
/// <param name="Label">The label, or <see langword="null"/>.</param>
public readonly record struct CategoryGroup(int Level, int Start, int Count, string? Label);

/// <summary>
/// The categories of the series of an axis group: those of the first plotted series that has any (spec 16 section 3.6). It is a view, so it follows the chart. The members that write categories come with the data API
/// (T16.17.03).
/// </summary>
public sealed partial class ChartCategories : ChartElement
{
    private readonly AxisGroup? _axisGroup;

    /// <summary>Initializes the view.</summary>
    /// <param name="axisGroup">The axis group, or <see langword="null"/> for all series.</param>
    internal ChartCategories(AxisGroup? axisGroup)
    {
        _axisGroup = axisGroup;
    }

    /// <summary>Gets the number of categories.</summary>
    public int Count => FindValues()?.PointCount ?? 0;

    /// <summary>Gets the number of levels. Level 0 is the one next to the axis.</summary>
    public int LevelCount => FindValues()?.LevelCount ?? 0;

    /// <summary>Gets a value indicating whether the categories come from cells.</summary>
    public bool IsReference => FindValues()?.Source == ChartValueSource.Reference;

    /// <summary>Gets the reference, or <see langword="null"/>.</summary>
    public string? Formula => FindValues()?.Formula;

    /// <summary>Gets a category.</summary>
    /// <param name="index">The index, from 0 to <see cref="Count"/> - 1.</param>
    /// <returns>The category.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    public ChartCategory this[int index]
    {
        get
        {
            ChartValues? values = FindValues();
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, values?.PointCount ?? 0);
            string?[] labels = values!.LevelCount > 1 ? new string?[values.LevelCount - 1] : [];
            for (int level = 1; level <= labels.Length; level++)
            {
                labels[level - 1] = values.Content.GetText(values.Content.GetGroupStarts(level)[index], level);
            }

            return new ChartCategory(index, values.GetOrBlank(index), Array.AsReadOnly(labels));
        }
    }

    /// <summary>Gets the groups of a level. A label is at the first category of its group; the group ends at the next label of its level or of a level further out.</summary>
    /// <param name="level">The level, from 0 to <see cref="LevelCount"/> - 1. Level 0 has one group for each category.</param>
    /// <returns>The groups, which cover all categories.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is out of range.</exception>
    public IReadOnlyList<CategoryGroup> GetGroups(int level)
    {
        ChartValues? values = FindValues();
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, values?.LevelCount ?? 0);
        int count = values!.PointCount;
        List<CategoryGroup> groups = [];
        if (level == 0)
        {
            for (int index = 0; index < count; index++)
            {
                ChartValue value = values.GetOrBlank(index);
                groups.Add(new CategoryGroup(0, index, 1, value.Kind == ChartValueKind.Blank ? null : value.ToString()));
            }

            return groups.AsReadOnly();
        }

        int[] starts = values.Content.GetGroupStarts(level);
        for (int start = 0; start < count;)
        {
            int end = start + 1;
            while (end < count && starts[end] == start)
            {
                end++;
            }

            groups.Add(new CategoryGroup(level, start, end - start, values.Content.GetText(start, level)));
            start = end;
        }

        return groups.AsReadOnly();
    }

    /// <summary>Finds the dimension that the view shows.</summary>
    /// <returns>The dimension, or <see langword="null"/> when no plotted series has categories.</returns>
    internal ChartValues? FindValues()
    {
        if (ChartOrNull is not { } chart)
        {
            return null;
        }

        foreach (ChartSeries series in chart.Series)
        {
            if (series.Categories.Source != ChartValueSource.None && (_axisGroup is null || series.Group.AxisGroup == _axisGroup))
            {
                return series.Categories;
            }
        }

        return null;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new ChartCategories(_axisGroup);
    }
}
