// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts.Extensions;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes <c>c:dLbls</c> and <c>c:dLbl</c> (SR-CHM-052, SR-CHM-053). The counterpart of <see cref="DataLabelReader"/>.</summary>
internal static class DataLabelWriter
{
    private static readonly string[] s_shared =
        ["numFmt", "spPr", "txPr", "dLblPos", "showLegendKey", "showVal", "showCatName", "showSerName", "showPercent", "showBubbleSize", "separator"];

    private static readonly ChartSchema s_labels = new(["dLbl", "delete", .. s_shared, "showLeaderLines", "leaderLines"]);
    private static readonly ChartSchema s_label = new(["idx", "delete", "layout", "tx", .. s_shared]);

    /// <summary>Adds the element of a chart group or a series.</summary>
    /// <param name="children">The children of the element that has the labels.</param>
    /// <param name="labels">The labels, or <see langword="null"/>.</param>
    public static void Add(ChartChildren children, DataLabelSettings? labels)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (labels is null)
        {
            return;
        }

        DataLabelSettings? inherited = labels.Parent is ChartSeries series ? series.GroupOrNull?.DataLabels : null;
        children.Element("dLbls", labels, s_labels, own =>
        {
            foreach (DataLabel label in labels.LabelList.All)
            {
                own.Element("dLbl", label, s_label, content => AddLabel(content, label, labels, inherited));
            }

            bool hasLeaderLines = labels.ShowLeaderLines is not null || labels.LeaderLines is not null;
            if (IsWrittenDeleted(own, labels, hasLeaderLines))
            {
                own.Boolean("delete", labels.IsDeleted);
                return;
            }

            AddShared(own, labels, inherited, null);
            // The other kinds have them in the extension.
            if (hasLeaderLines && (FindGroup(labels) is not { } group || ChartKindCapabilities.IsPieFamily(group.Kind)))
            {
                if (labels.ShowLeaderLines is { } shown)
                {
                    own.Boolean("showLeaderLines", shown);
                }

                ChartGroupWriter.AddLines(own, "leaderLines", labels.LeaderLines);
            }
        });
    }

    private static void AddLabel(ChartChildren children, DataLabel label, DataLabelSettings series, DataLabelSettings? group)
    {
        children.Integer("idx", label.Index);
        if (IsWrittenDeleted(children, label, label.Layout is not null || label.Text is not null))
        {
            children.Boolean("delete", label.IsDeleted);
            return;
        }

        ManualLayoutMapper.Add(children, C15LabelExtensions.GetPlace(label.Layout));
        DataLabelFieldMapper.AssignIds(children, label);
        ChartTextMapper.AddText(children, label.Text);
        AddShared(children, label, series, group);
    }

    private static void AddShared(ChartChildren children, DataLabelProperties labels, DataLabelProperties? parent, DataLabelProperties? root)
    {
        ChartNumberFormatMapper.Add(children, labels.NumberFormat);
        children.Format(labels.Format);
        ChartTextMapper.AddFormat(children, labels.TextFormat);
        if (labels.Position is { } position && LabelPositionRules.IsAllowed(FindGroup(labels), position))
        {
            children.Token("dLblPos", position, ChartSimpleTypes.LabelPositions);
        }

        // Office writes all of them (SR-CHM-052).
        Flag("showLegendKey", static item => item.ShowLegendKey);
        Flag("showVal", static item => item.ShowValue);
        Flag("showCatName", static item => item.ShowCategoryName);
        Flag("showSerName", static item => item.ShowSeriesName);
        Flag("showPercent", static item => item.ShowPercentage);
        Flag("showBubbleSize", static item => item.ShowBubbleSize);
        if (labels.Separator is { } separator)
        {
            children.Content("separator", separator);
        }

        void Flag(string name, Func<DataLabelProperties, bool?> get)
        {
            children.Boolean(name, get(labels) ?? (parent is null ? null : get(parent)) ?? (root is null ? null : get(root)) ?? false);
        }
    }

    // The element and the rest are a choice. One that says the labels are not deleted, and nothing else, is content of the file.
    private static bool IsWrittenDeleted(ChartChildren children, DataLabelProperties labels, bool hasOther)
    {
        return labels.IsDeleted || (children.WasRead("delete") && !hasOther && !labels.IsAnyDeclared);
    }

    private static ChartGroup? FindGroup(DataLabelProperties labels)
    {
        return labels.FindAncestor<ChartGroup>();
    }
}
