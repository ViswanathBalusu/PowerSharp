// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads <c>c:dLbls</c> of a chart group or a series, and the <c>c:dLbl</c> of its points (table 5.6.2, SR-CHM-052).</summary>
internal static class DataLabelReader
{
    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="kind">The kind of the group. Only the pie family has leader lines here; the others have them in an extension.</param>
    /// <param name="isSeries">Whether the element is that of a series. A chart group has no labels for points, so what it has is kept.</param>
    /// <returns>The detached settings.</returns>
    public static DataLabelSettings Read(ChartReadContext content, ChartGroupKind kind, bool isSeries)
    {
        ArgumentNullException.ThrowIfNull(content);
        var labels = new DataLabelSettings();
        var points = new Dictionary<int, DataLabel>();
        bool hasLeaderLines = ChartKindCapabilities.IsPieFamily(kind);
        content.ReadElement(labels, name =>
        {
            switch (name)
            {
                case "dLbl" when isSeries:
                    ReadLabel(content, points);
                    return true;
                case "showLeaderLines" when hasLeaderLines:
                    labels.ShowLeaderLines = content.ReadBoolean(labels);
                    return true;
                case "leaderLines" when hasLeaderLines:
                    labels.LoadLeaderLines(content.ReadLines());
                    return true;
                default:
                    return ReadShared(content, labels, name);
            }
        });
        labels.LabelList.Load(points.Values);
        FillAbsent(content, labels);
        if (hasLeaderLines && !labels.IsDeleted && !content.AbsentBoolean)
        {
            labels.ShowLeaderLines ??= false;
        }

        return labels;
    }

    // PowerPoint shows each part whose element is absent, and does not look at the level above (SR-CHM-130, docs/notes/chart-observations.md).
    private static void FillAbsent(ChartReadContext content, DataLabelProperties labels)
    {
        if (labels.IsDeleted)
        {
            return;
        }

        bool absent = content.AbsentBoolean;
        labels.ShowLegendKey ??= absent;
        labels.ShowValue ??= absent;
        labels.ShowCategoryName ??= absent;
        labels.ShowSeriesName ??= absent;
        labels.ShowPercentage ??= absent;
        labels.ShowBubbleSize ??= absent;
    }

    private static void ReadLabel(ChartReadContext content, Dictionary<int, DataLabel> points)
    {
        string path = content.Reader.Path.ToString();
        var label = new DataLabel(-1);
        int? index = null;
        content.ReadElement(label, name =>
        {
            switch (name)
            {
                case "idx":
                    index = content.ReadIndex(label);
                    return true;
                case "layout":
                    label.Layout = ManualLayoutMapper.Read(content, label);
                    return true;
                case "tx":
                    ChartTextSourceReader.Read(content, label.EnsureText());
                    return true;
                default:
                    return ReadShared(content, label, name);
            }
        });
        if (index is { } position && points.TryAdd(position, label))
        {
            FillAbsent(content, label);
            label.LoadIndex(position);
        }
        else
        {
            // The label has no index, or an earlier one has it.
            content.Report(ChartDiagnostics.InvalidChartValue, path);
        }
    }

    private static bool ReadShared(ChartReadContext content, DataLabelProperties labels, string name)
    {
        switch (name)
        {
            case "delete":
                labels.IsDeleted = content.ReadBoolean(labels);
                return true;
            case "numFmt":
                labels.NumberFormat = ChartNumberFormatMapper.Read(content, labels);
                return labels.NumberFormat is not null;
            case "spPr":
                return content.ReadFormat(labels.Format);
            case "txPr":
                return ChartTextMapper.ReadFormat(content, labels.TextFormat);
            case "dLblPos":
                // Whether the kind of the group allows it is checked when the group is known (LabelPositionRules).
                labels.LoadPosition(ReadPosition(content, labels));
                return true;
            case "showLegendKey":
                labels.ShowLegendKey = content.ReadBoolean(labels);
                return true;
            case "showVal":
                labels.ShowValue = content.ReadBoolean(labels);
                return true;
            case "showCatName":
                labels.ShowCategoryName = content.ReadBoolean(labels);
                return true;
            case "showSerName":
                labels.ShowSeriesName = content.ReadBoolean(labels);
                return true;
            case "showPercent":
                labels.ShowPercentage = content.ReadBoolean(labels);
                return true;
            case "showBubbleSize":
                labels.ShowBubbleSize = content.ReadBoolean(labels);
                return true;
            case "separator":
                labels.Separator = content.ReadString(labels);
                return true;
            default:
                return false;
        }
    }

    // An unknown token says nothing about the position, so it stays automatic.
    private static DataLabelPosition? ReadPosition(ChartReadContext content, DataLabelProperties labels)
    {
        DataLabelPosition? position = content.Reader.GetAttribute("val") is { } text ? ChartSimpleTypes.ParseToken(text, ChartSimpleTypes.LabelPositions) : null;
        _ = content.ReadToken(labels, ChartSimpleTypes.LabelPositions, DataLabelPosition.BestFit);
        return position;
    }
}
