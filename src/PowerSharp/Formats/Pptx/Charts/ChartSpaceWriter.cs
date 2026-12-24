// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Themes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes <c>c:chartSpace</c> and <c>c:chart</c> (SR-CHM-020 to SR-CHM-023, SR-CHM-131). The counterpart of <see cref="ChartSpaceReader"/>.</summary>
internal static class ChartSpaceWriter
{
    private static readonly ChartSchema s_space = new(
        "date1904", "lang", "roundedCorners", "style|c14:style", "clrMapOvr", "pivotSource", "protection", "chart", "spPr", "txPr", "externalData", "printSettings", "userShapes");

    private static readonly ChartSchema s_chart = new(
        "title", "autoTitleDeleted", "pivotFmts", "view3D", "floor", "sideWall", "backWall", "plotArea", "legend", "plotVisOnly", "dispBlanksAs", "showDLblsOverMax");

    private static readonly ChartSchema s_protection = new("chartObject", "data", "formatting", "selection", "userInterface");
    private static readonly ChartSchema s_externalData = new("autoUpdate");

    /// <summary>Writes the root element.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="chart">The chart.</param>
    /// <param name="workbookRelationship">The relationship to the workbook, or <see langword="null"/>.</param>
    /// <param name="newDrawingRelationship">The relationship to a drawing part that the chart did not have in the file, or <see langword="null"/>.</param>
    public static void Write(ChartXmlWriter writer, Chart chart, string? workbookRelationship, string? newDrawingRelationship = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(chart);
        writer.WriteRoot(chart, s_space, space =>
        {
            space.Boolean("date1904", chart.Date1904);
            if (chart.EditingLanguage is { } language)
            {
                space.Text("lang", language);
            }

            space.Boolean("roundedCorners", chart.RoundedCorners);
            ChartStyleBlockWriter.Add(space, chart);
            if (chart.ColorMapOverride is { } map)
            {
                space.Inline("clrMapOvr", ChartSchema.Empty, null, xml => ColorMapMapper.WriteAttributes(xml, map));
            }

            if (chart.Protection is { } protection)
            {
                space.Inline("protection", s_protection, children => AddProtection(children, protection));
            }

            space.Inline("chart", s_chart, children => AddChart(children, chart));
            space.Format(chart.Format);
            ChartElementWriters.TextFormat(space, chart.TextFormat);
            if (workbookRelationship is not null)
            {
                writer.Use("r");
                space.Inline("externalData", s_externalData, children => children.Boolean("autoUpdate", chart.Data.AutoUpdate), xml => xml.WriteAttribute("r:id", workbookRelationship));
            }

            if (newDrawingRelationship is not null)
            {
                writer.Use("r");
                space.Inline("userShapes", ChartSchema.Empty, null, xml => xml.WriteAttribute("r:id", newDrawingRelationship));
            }
        });
    }

    private static void AddProtection(ChartChildren children, ChartProtection protection)
    {
        children.Boolean("chartObject", protection.ChartObject);
        children.Boolean("data", protection.Data);
        children.Boolean("formatting", protection.Formatting);
        children.Boolean("selection", protection.Selection);
        children.Boolean("userInterface", protection.UserInterface);
    }

    private static void AddChart(ChartChildren children, Chart chart)
    {
        ChartElementWriters.Title(children, chart.Title);
        children.Boolean("autoTitleDeleted", chart.AutoTitleDeleted);
        ChartElementWriters.View3D(children, chart.View3D);
        ChartElementWriters.Surface(children, "floor", chart.Floor);
        ChartElementWriters.Surface(children, "sideWall", chart.SideWall);
        ChartElementWriters.Surface(children, "backWall", chart.BackWall);
        PlotAreaWriter.Add(children, chart.PlotArea);
        ChartElementWriters.Legend(children, chart.Legend);
        children.Boolean("plotVisOnly", chart.PlotVisibleOnly);
        children.Token("dispBlanksAs", chart.DisplayBlanksAs, ChartSimpleTypes.BlankDisplays);
        children.Boolean("showDLblsOverMax", chart.ShowDataLabelsOverMaximum);
    }
}
