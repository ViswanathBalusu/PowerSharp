// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>What becomes of a <c>c:dLblPos</c> that the kind of the chart group does not allow (SR-CHM-053, FR-CHM-143): the model keeps it, effective values ignore it, and the writer leaves it out.</summary>
internal static class LabelPositionRules
{
    /// <summary>Tells whether a chart group allows a position.</summary>
    /// <param name="group">The group, or <see langword="null"/> for labels that are in none.</param>
    /// <param name="position">The position.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsAllowed(ChartGroup? group, DataLabelPosition position)
    {
        return group is null || ChartKindCapabilities.GetLabelPositions(group.Kind, ChartKindCapabilities.IsStacked(group)).Contains(position);
    }

    /// <summary>Gets the position that labels have: the first that is declared and allowed, from the point to the series to the group.</summary>
    /// <param name="labels">The labels of a point, a series or a group.</param>
    /// <returns>The position, or <see langword="null"/> when it is automatic.</returns>
    public static DataLabelPosition? GetEffective(DataLabelProperties labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ChartGroup? group = labels.FindAncestor<ChartGroup>();
        for (DataLabelProperties? level = labels; level is not null; level = GetParent(level))
        {
            if (level.Position is { } position && IsAllowed(group, position))
            {
                return position;
            }
        }

        return null;
    }

    /// <summary>Reports the positions of a chart that was read, once for each <c>c:dLbls</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="plotArea">The plot area.</param>
    public static void Check(ChartReadContext content, PlotArea plotArea)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(plotArea);
        int position = 0;
        for (int index = 0; index < plotArea.GroupList.Count; index++)
        {
            ChartGroup group = plotArea.GroupList[index];
            CheckLabels(group, group.DataLabels, string.Create(CultureInfo.InvariantCulture, $"*[{index + 1}]"));
            foreach (ChartSeries series in group.SeriesList)
            {
                CheckLabels(group, series.DataLabels, string.Create(CultureInfo.InvariantCulture, $"*/c:ser[{++position}]"));
            }
        }

        void CheckLabels(ChartGroup group, DataLabelSettings? labels, string path)
        {
            if (labels is not null && FindInvalid(group, labels) is { } invalid)
            {
                content.Report(ChartDiagnostics.InvalidLabelPositionForKind, PlotAreaReader.Path + "/" + path + "/c:dLbls" + invalid);
            }
        }
    }

    private static string? FindInvalid(ChartGroup group, DataLabelSettings labels)
    {
        if (labels.Position is { } own && !IsAllowed(group, own))
        {
            return string.Empty;
        }

        IReadOnlyList<DataLabel> points = labels.LabelList.All;
        for (int index = 0; index < points.Count; index++)
        {
            if (points[index].Position is { } position && !IsAllowed(group, position))
            {
                return string.Create(CultureInfo.InvariantCulture, $"/c:dLbl[{index + 1}]");
            }
        }

        return null;
    }

    private static DataLabelSettings? GetParent(DataLabelProperties labels)
    {
        return labels switch
        {
            DataLabel => labels.FindAncestor<DataLabelSettings>(),
            { Parent: ChartSeries series } => series.GroupOrNull?.DataLabels,
            _ => null,
        };
    }
}
