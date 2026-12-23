// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>A line between two groups of categories.</summary>
/// <param name="Position">The place along the axis.</param>
/// <param name="Depth">The length, from the axis to the end of the row of the group.</param>
internal readonly record struct AxisDivider(double Position, double Depth);

/// <summary>A label of an outer level.</summary>
/// <param name="Text">The text.</param>
/// <param name="Center">The middle of its group along the axis.</param>
/// <param name="Offset">The distance of the label from the axis.</param>
/// <param name="Level">The level of the group, of which 1 is the one behind the labels of the categories.</param>
/// <param name="Index">The index of the group in its level.</param>
/// <param name="First">The index of its first category.</param>
internal sealed record OuterLabel(ChartTextBlock Text, double Center, double Offset, int Level, int Index, int First);

/// <summary>The rows of the outer levels of an axis.</summary>
/// <param name="Labels">The labels; a group without a text has none.</param>
/// <param name="Dividers">The lines at the ends of the groups.</param>
/// <param name="Depth">The distance from the axis to the end of the last row.</param>
internal sealed record OuterLevels(ImmutableArray<OuterLabel> Labels, ImmutableArray<AxisDivider> Dividers, double Depth);

/// <summary>
/// Lays out the labels of categories with several levels (T17.08.03, spec 17 section 6.5.3), as measured in PowerPoint: a row for each level, the innermost
/// next to the axis, and lines between the groups that go from the axis to the end of the row.
/// </summary>
internal static class MultiLevelLabelLayout
{
    /// <summary>Joins the levels of each category to one label: its own text, and below it those of the groups that start with it (FR-CHR-058).</summary>
    internal static string[] Join(ImmutableArray<string> categories, ImmutableArray<ImmutableArray<CategoryGroup>> levels)
    {
        string[] labels = [.. categories];
        foreach (CategoryGroup group in levels.SelectMany(static level => level))
        {
            if (group.Label is { Length: > 0 } text)
            {
                labels[group.Start] = labels[group.Start] + "\n" + text;
            }
        }

        return labels;
    }

    /// <summary>Lays out the rows of the outer levels.</summary>
    /// <param name="levels">The levels, the innermost first.</param>
    /// <param name="style">The formatting of the labels.</param>
    /// <param name="mapper">The places of the categories.</param>
    /// <param name="isHorizontal">Whether the axis runs from left to right; along another one the labels read from below.</param>
    /// <param name="start">The distance from the axis to the end of the row of the innermost level.</param>
    /// <param name="gap">The distance of a label from the row before.</param>
    /// <param name="padding">The distance of a row behind the label.</param>
    /// <param name="maxDepth">The most depth of all rows.</param>
    /// <param name="fitter">Lays out the labels.</param>
    internal static OuterLevels LayOut(ImmutableArray<ImmutableArray<CategoryGroup>> levels, ChartTextStyle style, AxisPositionMapper mapper, bool isHorizontal, double start, double gap, double padding, double maxDepth, CategoryLabelFitter fitter)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        ArgumentNullException.ThrowIfNull(fitter);
        double rotation = isHorizontal ? 0 : -90;
        double line = fitter.GetLineHeight(style);
        var labels = new List<OuterLabel>();

        // The rows of the outer levels follow each other, and a line at a place is as long as the outermost group there needs.
        var dividers = new SortedDictionary<double, double>();
        double depth = start;
        for (int i = 0; i < levels.Length; i++)
        {
            double left = Math.Max(0, maxDepth - depth) / (levels.Length - i);
            int lines = Math.Max(1, (int)((left - gap - padding) / line));
            double height = line;
            for (int index = 0; index < levels[i].Length; index++)
            {
                CategoryGroup group = levels[i][index];
                double first = mapper.BoundaryOf(group.Start);
                double end = mapper.BoundaryOf(GetEnd(group, mapper));
                if (group.Label is { Length: > 0 } text)
                {
                    ChartTextBlock block = fitter.GetBlock(text, style, rotation, Math.Max(Math.Abs(end - first), line), lines);
                    height = Math.Max(height, block.TextHeight);
                    labels.Add(new OuterLabel(block, (first + end) / 2, depth + gap, i + 1, index, group.Start));
                }
            }

            depth += height + gap + padding;
            foreach (CategoryGroup group in levels[i])
            {
                dividers[mapper.BoundaryOf(group.Start)] = depth;
                dividers[mapper.BoundaryOf(GetEnd(group, mapper))] = depth;
            }
        }

        return new OuterLevels([.. labels], [.. dividers.Select(static item => new AxisDivider(item.Key, item.Value))], depth);
    }

    // When nothing is between two categories, the last one is the end of the axis.
    private static int GetEnd(CategoryGroup group, AxisPositionMapper mapper)
    {
        return Math.Min(group.Start + group.Count, mapper.IsBetween ? mapper.SlotCount : mapper.SlotCount - 1);
    }
}
