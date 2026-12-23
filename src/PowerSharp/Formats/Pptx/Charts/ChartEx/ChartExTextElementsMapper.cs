// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts.ChartEx;

/// <summary>Reads and writes the title, the legend, the texts, the data labels and the data points of an extended chart (table 5.11.6, SR-CHM-106).</summary>
internal static class ChartExTextElementsMapper
{
    private static readonly ChartSchema s_title = new("tx", "spPr", "txPr", "offset");
    private static readonly ChartSchema s_legend = new("spPr", "txPr", "offset");
    private static readonly ChartSchema s_text = new("txData|rich");
    private static readonly ChartSchema s_textData = new("f", "v");
    private static readonly ChartSchema s_labels = new("numFmt", "spPr", "txPr", "visibility", "separator", "dataLabel", "dataLabelHidden");
    private static readonly ChartSchema s_label = new("numFmt", "spPr", "txPr", "visibility", "separator");
    private static readonly ChartSchema s_point = new("spPr");

    private static readonly ImmutableArray<(string Token, ChartSidePosition Value)> s_sides =
        [("l", ChartSidePosition.Left), ("t", ChartSidePosition.Top), ("r", ChartSidePosition.Right), ("b", ChartSidePosition.Bottom)];

    private static readonly ImmutableArray<(string Token, ChartSideAlignment Value)> s_alignments =
        [("min", ChartSideAlignment.Minimum), ("ctr", ChartSideAlignment.Center), ("max", ChartSideAlignment.Maximum)];

    private static readonly ImmutableArray<(string Token, LegendPosition Value)> s_legendSides =
        [("l", LegendPosition.Left), ("t", LegendPosition.Top), ("r", LegendPosition.Right), ("b", LegendPosition.Bottom)];

    /// <summary>Reads <c>cx:title</c>, the title of an axis or <c>cx:unitsLabel</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <returns>The detached title.</returns>
    public static ChartTitle ReadTitle(ChartReadContext content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var title = new ChartTitle
        {
            SidePosition = ChartExAttributes.ReadToken(content, "pos", s_sides),
            SideAlignment = ChartExAttributes.ReadToken(content, "align", s_alignments),
            Overlay = ChartExAttributes.ReadBoolean(content, "overlay") ?? false,
        };
        content.ReadElement(
            title,
            name =>
            {
                switch (name)
                {
                    case "tx":
                        ReadText(content, title.EnsureText());
                        return true;
                    case "spPr":
                        return content.ReadFormat(title.Format);
                    case "txPr":
                        return ChartTextMapper.ReadFormat(content, title.TextFormat);
                    default:
                        return false;
                }
            },
            IsSideAttribute);
        return title;
    }

    /// <summary>Adds a title.</summary>
    /// <param name="children">The children of its parent.</param>
    /// <param name="name">The local name.</param>
    /// <param name="title">The title, or <see langword="null"/>.</param>
    /// <param name="isAxis">Whether the element is one of an axis, which has no place of its own.</param>
    public static void AddTitle(ChartChildren children, string name, ChartTitle? title, bool isAxis = false)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (title is null)
        {
            return;
        }

        children.Element(
            name,
            title,
            s_title,
            own =>
            {
                // PowerPoint draws an empty title when the element has a format and no text, so that the automatic text is written with a format that was set.
                bool isAutomatic = title.Text is null or { Kind: ChartTextKind.None };
                if (isAutomatic && title.TextFormat.IsEdited && title.GetEffectiveText() is { Length: > 0 } automatic)
                {
                    own.Inline("tx", s_text, tx => tx.Inline("txData", s_textData, data => data.Content("v", automatic)));
                }
                else
                {
                    AddText(own, title.Text);
                }

                own.Format(title.Format);
                AddFormat(own, title.TextFormat, title.Text is { Kind: ChartTextKind.Rich } ? null : title.GetEffectiveText());
            },
            isAxis ? null : xml =>
            {
                WriteSide(xml, title, title.SidePosition is { } side ? ChartValueFormatter.Format(side, s_sides) : null, title.SideAlignment);
                ChartExAttributes.Write(xml, title, "overlay", ChartValueFormatter.Format(title.Overlay), !title.Overlay);
            });
    }

    /// <summary>Reads <c>cx:legend</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <returns>The detached legend.</returns>
    public static Legend ReadLegend(ChartReadContext content)
    {
        ArgumentNullException.ThrowIfNull(content);

        // Measured: PowerPoint 16.0 build 20625 puts a legend without a side at the top, although the schema has the right one as its default.
        var legend = new Legend(ChartExAttributes.ReadToken(content, "pos", s_legendSides) ?? LegendPosition.Top)
        {
            SideAlignment = ChartExAttributes.ReadToken(content, "align", s_alignments),
            Overlay = ChartExAttributes.ReadBoolean(content, "overlay") ?? false,
        };
        content.ReadElement(
            legend,
            name => name switch
            {
                "spPr" => content.ReadFormat(legend.Format),
                "txPr" => ChartTextMapper.ReadFormat(content, legend.TextFormat),
                _ => false,
            },
            IsSideAttribute);
        return legend;
    }

    /// <summary>Adds the legend.</summary>
    /// <param name="children">The children of <c>cx:chart</c>.</param>
    /// <param name="legend">The legend, or <see langword="null"/>.</param>
    public static void AddLegend(ChartChildren children, Legend? legend)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (legend is null)
        {
            return;
        }

        children.Element(
            "legend",
            legend,
            s_legend,
            own =>
            {
                own.Format(legend.Format);
                AddFormat(own, legend.TextFormat);
            },
            xml =>
            {
                // The corner is the upper end of the right side here.
                bool isCorner = legend.Position == LegendPosition.TopRight;
                WriteSide(
                    xml,
                    legend,
                    isCorner ? "r" : ChartValueFormatter.Format(legend.Position, s_legendSides),
                    legend.SideAlignment ?? (isCorner ? ChartSideAlignment.Minimum : null));
                ChartExAttributes.Write(xml, legend, "overlay", ChartValueFormatter.Format(legend.Overlay), !legend.Overlay);
            });
    }

    /// <summary>Reads <c>cx:tx</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <param name="text">The text.</param>
    public static void ReadText(ChartReadContext content, ChartText text)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(text);
        content.ReadElement(text, name =>
        {
            // The elements are a choice; a second one is kept.
            if (text.Kind != ChartTextKind.None)
            {
                return false;
            }

            if (name == "rich")
            {
                return ChartTextMapper.ReadRich(content, text);
            }

            if (name != "txData")
            {
                return false;
            }

            string? formula = null;
            string? value = null;
            content.ReadInto(text, child =>
            {
                switch (child)
                {
                    case "f":
                        formula = ChartExDataMapper.ReadFormula(content, text);
                        return true;
                    case "v":
                        value = content.ReadString(text);
                        return true;
                    default:
                        return false;
                }
            });
            if (formula is not null)
            {
                text.SetReference(formula, value);
            }
            else if (value is not null)
            {
                text.SetLiteral(value);
            }

            return true;
        });
    }

    /// <summary>Adds <c>cx:tx</c>.</summary>
    /// <param name="children">The children of the element with the text.</param>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    public static void AddText(ChartChildren children, ChartText? text)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (text is null || (text.Kind == ChartTextKind.None && !children.WasRead("tx")))
        {
            return;
        }

        children.Element("tx", text, s_text, own =>
        {
            if (text.Kind == ChartTextKind.Rich)
            {
                ChartTextMapper.KeepDefaults(text.Rich!);
                own.RichText("rich", text.Rich!, Tables.CellTextBodyMapping.GetDetails(text.Rich!));
            }
            else if (text.Kind != ChartTextKind.None || own.WasRead("txData"))
            {
                own.Inline("txData", s_textData, data =>
                {
                    if (text.Formula is { } formula)
                    {
                        ChartExDataMapper.AddFormula(data, text, formula);
                    }

                    if (text.Kind == ChartTextKind.Literal || text.HasCache)
                    {
                        data.Content("v", text.PlainText);
                    }
                });
            }
        });
    }

    /// <summary>Adds <c>cx:txPr</c>. Measured: PowerPoint 16.0 build 20625 takes the format from the end of the paragraph and ignores default run properties that stand alone, so that both are written.</summary>
    /// <param name="children">The children of the element that has the text format.</param>
    /// <param name="format">The format.</param>
    /// <param name="shown">The text of a title, which PowerPoint repeats here, or <see langword="null"/>.</param>
    public static void AddFormat(ChartChildren children, ChartTextFormat format, string? shown = null)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(format);
        if (format.IsEdited)
        {
            children.RichText("txPr", format.GetExtendedText(shown));
            return;
        }

        ChartTextMapper.AddFormat(children, format);
    }

    /// <summary>Reads <c>cx:dataLabels</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <param name="points">Gets the labels of the points by their index.</param>
    /// <returns>The detached settings, without the labels of the points.</returns>
    public static DataLabelSettings ReadLabels(ChartReadContext content, Dictionary<int, DataLabel> points)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(points);
        var labels = new DataLabelSettings();
        labels.LoadPosition(ChartExAttributes.ReadToken(content, "pos", ChartSimpleTypes.LabelPositions));
        content.ReadElement(
            labels,
            name =>
            {
                if (name is not ("dataLabel" or "dataLabelHidden"))
                {
                    return ReadLabelChild(content, labels, name);
                }

                if (ChartExAttributes.ReadIndex(content, "idx") is not { } index || points.ContainsKey(index))
                {
                    content.Report(ChartDiagnostics.InvalidChartValue);
                    return false;
                }

                var label = new DataLabel(index) { IsDeleted = name == "dataLabelHidden" };
                if (!label.IsDeleted)
                {
                    label.LoadPosition(ChartExAttributes.ReadToken(content, "pos", ChartSimpleTypes.LabelPositions));
                }

                content.ReadElement(
                    label,
                    child => !label.IsDeleted && ReadLabelChild(content, label, child),
                    (namespaceUri, attribute) => namespaceUri.Length == 0 && (attribute == "idx" || (attribute == "pos" && !label.IsDeleted)));
                points.Add(index, label);
                return true;
            },
            static (namespaceUri, name) => namespaceUri.Length == 0 && name == "pos");
        return labels;
    }

    /// <summary>Adds the data labels of a series.</summary>
    /// <param name="children">The children of <c>cx:series</c>.</param>
    /// <param name="series">The series.</param>
    public static void AddLabels(ChartChildren children, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        if (series.DataLabels is not { } labels)
        {
            return;
        }

        List<(int Number, DataLabel Item)> points = GetNumbered(
            series,
            labels.Labels.Select(static label => (label.Index, label)),
            series.HierarchyFormats.ToList().Where(static level => level.Label is not null).Select(static level => (level, level.Label!)),
            series.BranchLabels.Select(static label => (label.Index, label)));
        children.Element(
            "dataLabels",
            labels,
            s_labels,
            own =>
            {
                own.Refuse("dataLabels (the cells or the leader lines of the labels)", labels.ValueFromCellsRange is not null || labels.ShowLeaderLines == true || labels.LeaderLines is not null, "SR-CHM-106");
                AddLabelChildren(own, labels);
                foreach ((int number, DataLabel label) in points)
                {
                    if (label.IsDeleted)
                    {
                        own.Element("dataLabelHidden", label.ReadChildren.IsEmpty ? label : null, ChartSchema.Empty, null, xml => xml.WriteAttribute("idx", ChartValueFormatter.Format(number)));
                        continue;
                    }

                    own.Element("dataLabel", label, s_label, point => AddLabel(point, label), xml =>
                    {
                        xml.WriteAttribute("idx", ChartValueFormatter.Format(number));
                        WritePosition(xml, label);
                    });
                }
            },
            xml => WritePosition(xml, labels));
    }

    /// <summary>Reads <c>cx:dataPt</c>.</summary>
    /// <param name="content">The context of the part, on the element.</param>
    /// <param name="points">Gets the format by the index of its point.</param>
    /// <returns><see langword="false"/> when the point has no index of its own, so that it is kept as it is.</returns>
    public static bool ReadPoint(ChartReadContext content, Dictionary<int, DataPointFormat> points)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(points);
        if (ChartExAttributes.ReadIndex(content, "idx") is not { } index || points.ContainsKey(index))
        {
            content.Report(ChartDiagnostics.InvalidChartValue);
            return false;
        }

        var point = new DataPointFormat(index);
        content.ReadElement(point, name => name == "spPr" && content.ReadFormat(point.Format), static (namespaceUri, name) => namespaceUri.Length == 0 && name == "idx");
        points.Add(index, point);
        return true;
    }

    /// <summary>Adds the formats of the points of a series.</summary>
    /// <param name="children">The children of <c>cx:series</c>.</param>
    /// <param name="series">The series.</param>
    public static void AddPoints(ChartChildren children, ChartSeries series)
    {
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(series);
        List<(int Number, (ChartElement Node, ChartElementFormat Format) Item)> points = GetNumbered(
            series,
            series.PointFormats.Select(static point => (point.Index, ((ChartElement)point, point.Format))),
            series.HierarchyFormats.ToList().Where(static level => level.IsPointDeclared).Select(static level => (level, ((ChartElement)level, level.Format))),
            series.BranchPoints.Select(static point => (point.Index, ((ChartElement)point, point.Format))));
        foreach ((int number, (ChartElement node, ChartElementFormat format)) in points)
        {
            children.Element("dataPt", node, s_point, own => own.Format(format), xml => xml.WriteAttribute("idx", ChartValueFormatter.Format(number)));
        }
    }

    // What belongs to no node of the present categories, such as a leaf without a name, is not drawn and has no number. An index that the read could not resolve stays while no node has it.
    private static List<(int Number, T Item)> GetNumbered<T>(ChartSeries series, IEnumerable<(int Index, T Item)> leaves, IEnumerable<(HierarchyLevelFormat Level, T Item)> branches, IEnumerable<(int Index, T Item)> others)
    {
        HierarchyNodes? nodes = series.GroupOrNull is ExtendedChartGroup { Layout: ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst } ? series.Categories.Content.Nodes : null;
        SortedDictionary<int, T> items = [];
        foreach ((int index, T item) in leaves)
        {
            if ((nodes is null ? index : nodes.GetNumber(index, 0)) is { } number)
            {
                _ = items.TryAdd(number, item);
            }
        }

        foreach ((HierarchyLevelFormat level, T item) in branches)
        {
            if (nodes?.GetNumber(level.PointIndex, level.Level) is { } number)
            {
                _ = items.TryAdd(number, item);
            }
        }

        foreach ((int index, T item) in others)
        {
            if (nodes?.Find(index) is null)
            {
                _ = items.TryAdd(index, item);
            }
        }

        return [.. items.Select(static item => (item.Key, item.Value))];
    }

    private static void AddLabel(ChartChildren children, DataLabel label)
    {
        children.Refuse("dataLabel (the text or the layout of a label)", label.Text is not null || label.Layout is not null, "SR-CHM-106");
        AddLabelChildren(children, label);
    }

    private static bool ReadLabelChild(ChartReadContext content, DataLabelProperties labels, string name)
    {
        switch (name)
        {
            case "numFmt":
                labels.NumberFormat = ChartNumberFormatMapper.Read(content, labels);
                return labels.NumberFormat is not null;
            case "spPr":
                return content.ReadFormat(labels.Format);
            case "txPr":
                return ChartTextMapper.ReadFormat(content, labels.TextFormat);
            case "visibility":
                labels.ShowSeriesName = ChartExAttributes.ReadBoolean(content, "seriesName");
                labels.ShowCategoryName = ChartExAttributes.ReadBoolean(content, "categoryName");
                labels.ShowValue = ChartExAttributes.ReadBoolean(content, "value");
                content.ReadInto(labels, isKnownAttribute: static (namespaceUri, attribute) => namespaceUri.Length == 0 && attribute is "seriesName" or "categoryName" or "value");
                return true;
            case "separator":
                labels.Separator = content.ReadString(labels);
                return true;
            default:
                return false;
        }
    }

    private static void AddLabelChildren(ChartChildren children, DataLabelProperties labels)
    {
        children.Refuse(
            "dataLabels (a part of the labels that only classic charts have)",
            labels.ShowLegendKey == true || labels.ShowPercentage == true || labels.ShowBubbleSize == true || labels.ShowValueFromCells == true || labels.CalloutShape is not null,
            "SR-CHM-106");
        ChartNumberFormatMapper.Add(children, labels.NumberFormat);
        children.Format(labels.Format);
        AddFormat(children, labels.TextFormat);
        if (labels.ShowSeriesName is not null || labels.ShowCategoryName is not null || labels.ShowValue is not null || children.WasRead("visibility"))
        {
            children.Inline("visibility", ChartSchema.Empty, null, xml =>
            {
                WriteFlag(xml, "seriesName", labels.ShowSeriesName);
                WriteFlag(xml, "categoryName", labels.ShowCategoryName);
                WriteFlag(xml, "value", labels.ShowValue);
            });
        }

        if (labels.Separator is { } separator)
        {
            children.Content("separator", separator);
        }
    }

    private static void WriteFlag(PptxXmlWriter xml, string name, bool? value)
    {
        if (value is { } flag)
        {
            xml.WriteAttribute(name, ChartValueFormatter.Format(flag));
        }
    }

    private static void WritePosition(PptxXmlWriter xml, DataLabelProperties labels)
    {
        if (labels.Position is { } position)
        {
            xml.WriteAttribute("pos", ChartValueFormatter.Format(position, ChartSimpleTypes.LabelPositions));
        }
    }

    private static void WriteSide(PptxXmlWriter xml, ChartElement node, string? side, ChartSideAlignment? alignment)
    {
        if (side is not null)
        {
            ChartExAttributes.Write(xml, node, "pos", side, isAbsentValue: node is Legend && side == "t");
        }

        if (alignment is { } value)
        {
            xml.WriteAttribute("align", ChartValueFormatter.Format(value, s_alignments));
        }
    }

    private static bool IsSideAttribute(string namespaceUri, string name)
    {
        return namespaceUri.Length == 0 && name is "pos" or "align" or "overlay";
    }
}
