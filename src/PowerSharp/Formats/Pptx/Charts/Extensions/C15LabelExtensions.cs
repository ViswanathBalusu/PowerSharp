// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Charts.Extensions;

/// <summary>The extension of Office 2013 for data labels (SR-CHM-083). The children are written in the order in which PowerPoint 16.0 writes them.</summary>
internal static class C15LabelExtensions
{
    private const string Properties = "c15:spPr";
    private const string Geometry = "a:prstGeom";
    private const string Adjustments = "a:avLst";
    private const string Layout = "c15:layout";
    private const string FieldTable = "c15:dlblFieldTable";
    private const string Entry = "c15:dlblFTEntry";
    private const string FieldId = "c15:txfldGUID";
    private const string Formula = "c15:f";
    private const string Cache = "c15:dlblFieldTableCache";
    private const string ShowRange = "c15:showDataLabelsRange";
    private const string ShowLeaderLines = "c15:showLeaderLines";
    private const string LeaderLines = "c15:leaderLines";

    private static readonly ChartSchema s_properties = new(
        "a:xfrm", Geometry + "|a:custGeom", "a:noFill|a:solidFill|a:gradFill|a:blipFill|a:pattFill|a:grpFill", "a:ln", "a:effectLst|a:effectDag", "a:scene3d", "a:sp3d", "a:extLst");

    private static readonly ChartSchema s_geometry = new(Adjustments);
    private static readonly ChartSchema s_fieldTable = new(Entry);
    private static readonly ChartSchema s_entry = new(FieldId, Formula, Cache);

    /// <summary>Gets the row of the labels.</summary>
    public static ChartExtension Labels { get; } = new(
        ChartExtensionUris.DataLabels,
        "c15",
        ChartExNamespaces.C15,
        ["dLbls", "dLbl"],
        new ChartSchema("c15:tx", Properties, Layout, FieldTable, "c15:xForSave", ShowRange, ShowLeaderLines, LeaderLines),
        Read,
        Write);

    /// <summary>Gets the part of the layout of a label that is not in the extension: its place.</summary>
    /// <param name="layout">The layout, or <see langword="null"/>.</param>
    /// <returns>The layout without a size, or <see langword="null"/> when it has only one.</returns>
    public static ManualLayout? GetPlace(ManualLayout? layout)
    {
        ManualLayout? place = layout is null ? null : layout with { WidthMode = LayoutMode.Factor, HeightMode = LayoutMode.Factor, Width = null, Height = null };
        return place == new ManualLayout() ? null : place;
    }

    private static bool Read(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name)
    {
        switch (name)
        {
            case Properties when owner is DataLabelProperties labels:
                content.ReadInto(kept, child => child == Geometry && ReadGeometry(content, labels, kept), isAlwaysKept: true);
                return true;
            case ShowRange when owner is DataLabelProperties labels:
                labels.ShowValueFromCells = content.ReadBoolean(kept);
                return true;
            case Layout when owner is DataLabel label:
                label.ReadSizeLayout = ManualLayoutMapper.Read(content, kept);
                if (label.ReadSizeLayout is { } size)
                {
                    label.Layout = (label.Layout ?? new ManualLayout()) with { WidthMode = size.WidthMode, HeightMode = size.HeightMode, Width = size.Width, Height = size.Height };
                }

                return true;
            case FieldTable when owner is DataLabel label:
                content.ReadInto(kept, child => child == Entry && ReadEntry(content, label));
                return true;
            case ShowLeaderLines when owner is DataLabelSettings settings && !IsPie(content.GroupKind):
                settings.ShowLeaderLines = content.ReadBoolean(kept);
                return true;
            case LeaderLines when owner is DataLabelSettings settings && !IsPie(content.GroupKind):
                settings.LoadLeaderLines(content.ReadLines());
                return true;
            default:
                return false;
        }
    }

    // The shape of the label is a preset. Its adjustments stay with it as long as it does.
    private static bool ReadGeometry(ChartReadContext content, DataLabelProperties labels, KeptChartContent kept)
    {
        if (content.Reader.GetAttribute("prst") is not { } token || !PresetShapeTokens.TryParse(token, out PresetShape shape))
        {
            return false;
        }

        labels.CalloutShape = shape;
        content.ReadInto(kept, child => child == Adjustments && content.ReadEmpty(kept), static (namespaceUri, name) => namespaceUri.Length == 0 && name == "prst", isAlwaysKept: true);
        kept.KeptChildren[Geometry].Text = token;
        return true;
    }

    private static bool ReadEntry(ChartReadContext content, DataLabel label)
    {
        var entry = new DataLabelCellField();
        content.ReadElement(entry, child =>
        {
            switch (child)
            {
                case FieldId:
                    entry.FieldId = content.ReadString(entry);
                    return true;
                case Formula:
                    entry.Formula = content.ReadString(entry);
                    return true;
                case Cache:
                    entry.Cache = StringCacheReader.Read(content, entry);
                    return true;
                default:
                    return false;
            }
        });
        label.CellFieldList.AttachLastForRead(entry);
        return true;
    }

    private static void Write(ChartChildren children, ChartExtensionTarget target)
    {
        if (target.Owner is not DataLabelProperties labels)
        {
            return;
        }

        WriteShape(children, labels.CalloutShape);
        if (labels.ShowValueFromCells is { } showsRange)
        {
            children.Boolean(ShowRange, showsRange);
        }

        if (labels is DataLabel label)
        {
            WriteSize(children, label);
            if (GetEntries(label).Any() || children.WasRead(FieldTable))
            {
                children.Inline(FieldTable, s_fieldTable, own => WriteEntries(own, label));
            }
        }
        else if (labels is DataLabelSettings settings && !IsPie(settings.FindAncestor<ChartGroup>()?.Kind))
        {
            if (settings.ShowLeaderLines is { } showsLines)
            {
                children.Boolean(ShowLeaderLines, showsLines);
            }

            ChartGroupWriter.AddLines(children, LeaderLines, settings.LeaderLines);
        }
    }

    private static void WriteShape(ChartChildren children, PresetShape? shape)
    {
        KeptChartContent? read = children.FindKept(Geometry);
        if (shape is null ? read is not null || !children.WasRead(Properties) : false)
        {
            return;
        }

        children.Inline(Properties, s_properties, own =>
        {
            if (shape is not { } preset)
            {
                return;
            }

            string token = PresetShapeTokens.ToToken(preset);
            if (read?.Text == token)
            {
                own.Inline(Geometry, s_geometry, geometry => AddAdjustments(geometry, geometry.WasRead(Adjustments)), xml => xml.WriteAttribute("prst", token));
            }
            else
            {
                own.Element(Geometry, null, s_geometry, geometry => AddAdjustments(geometry, isWritten: true), xml => xml.WriteAttribute("prst", token));
            }
        });
    }

    private static void AddAdjustments(ChartChildren children, bool isWritten)
    {
        if (isWritten)
        {
            children.Inline(Adjustments, ChartSchema.Empty, null);
        }
    }

    // The place of a label is in c:layout and its size only here. A place that an application wrote here as well goes back as it was.
    private static void WriteSize(ChartChildren children, DataLabel label)
    {
        ManualLayout? size = label.Layout is { } layout && (layout.Width is not null || layout.Height is not null)
            ? (label.ReadSizeLayout ?? new ManualLayout()) with { WidthMode = layout.WidthMode, HeightMode = layout.HeightMode, Width = layout.Width, Height = layout.Height }
            : label.ReadSizeLayout is { Width: null, Height: null } other ? other : null;
        ManualLayoutMapper.Add(children, size, Layout);
    }

    private static void WriteEntries(ChartChildren children, DataLabel label)
    {
        foreach (DataLabelCellField entry in GetEntries(label))
        {
            children.Element(Entry, entry, s_entry, own =>
            {
                own.Content(FieldId, entry.FieldId);
                own.Content(Formula, entry.Formula);
                if (entry.Cache is { } cache)
                {
                    CacheWriter.AddTexts(own, Cache, DataSourceReader.OfTexts((entry.Formula, cache), ChartSourceElement.StringReference), entry);
                }
            });
        }
    }

    // The cell of a field that is no longer in the text goes with it.
    private static IEnumerable<DataLabelCellField> GetEntries(DataLabel label)
    {
        Guid[] fields = label.Text?.Rich is { } text ? [.. text.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>().Where(static field => field.HasId).Select(static field => field.Id)] : [];
        return label.CellFieldList.Where(entry => !Guid.TryParse(entry.FieldId, out Guid id) || fields.Contains(id));
    }

    private static bool IsPie(ChartGroupKind? kind)
    {
        return kind is ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie;
    }
}
