// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Spreadsheet;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads <c>c:chartSpace</c> and <c>c:chart</c> (tables 5.3.1 and 5.3.2). The values of both are on <see cref="Chart"/>; what the file keeps in <c>c:chart</c> is its <see cref="ChartElement.KeptChildren"/> entry <c>chart</c>.</summary>
internal static class ChartSpaceReader
{
    /// <summary>Reads the root element, which the reader is on.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    /// <returns><see langword="false"/> when the chart space has no chart (SR-CHM-025).</returns>
    public static bool Read(ChartReadContext content, Chart chart)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(chart);
        content.Chart = chart;
        chart.Date1904 = ChartDefaults.Date1904;
        var style = new ChartStyleBlockReader(content);
        bool hasChart = false;
        chart.IsOffice2007 = !content.AbsentBoolean;
        chart.RoundedCorners = content.AbsentBoolean;
        content.ReadElement(chart, name =>
        {
            switch (name)
            {
                case "date1904":
                    chart.Date1904 = content.ReadBoolean(chart);
                    return true;
                case "lang":
                    chart.LoadEditingLanguage(content.ReadText(chart));
                    return true;
                case "roundedCorners":
                    chart.RoundedCorners = content.ReadBoolean(chart);
                    return true;
                case "style" or "c14:style":
                    style.Read(chart, name);
                    return true;
                case "clrMapOvr":
                    ReadColorMap(content, chart);
                    return true;
                case "pivotSource":
                    chart.IsPivotChart = true;
                    return false;
                case "protection":
                    ReadProtection(content, chart);
                    return true;
                case "chart":
                    hasChart = true;
                    ReadChart(content, chart);
                    return true;
                case "spPr":
                    return content.ReadFormat(chart.Format);
                case "txPr":
                    return ChartTextMapper.ReadFormat(content, chart.TextFormat);
                case "externalData":
                    ReadExternalData(content, chart);
                    return true;
                default:
                    return false;
            }
        });
        chart.Data.LoadPartName(content.Parts.Chart.Name.Value);
        style.Complete(chart);
        return hasChart;
    }

    private static void ReadChart(ChartReadContext content, Chart chart)
    {
        chart.AutoTitleDeleted = content.AbsentBoolean;
        chart.PlotVisibleOnly = content.AbsentBoolean;
        chart.ShowDataLabelsOverMaximum = content.AbsentBoolean;
        chart.DisplayBlanksAs = ChartDefaults.DisplayBlanksAs;

        // The leaves of c:chart keep their rest on the owner of c:chart too; their names differ from those of c:chartSpace.
        content.ReadInto(
            chart,
            name =>
            {
                switch (name)
                {
                    case "title":
                        chart.LoadTitle(ChartTitleMapper.Read(content));
                        return true;
                    case "legend":
                        chart.LoadLegend(LegendMapper.Read(content));
                        return true;
                    case "autoTitleDeleted":
                        chart.AutoTitleDeleted = content.ReadBoolean(chart);
                        return true;
                    case "view3D":
                        View3DMapper.Read(content, chart.View3D);
                        return true;
                    case "floor":
                        View3DMapper.ReadSurface(content, chart.Floor);
                        return true;
                    case "sideWall":
                        View3DMapper.ReadSurface(content, chart.SideWall);
                        return true;
                    case "backWall":
                        View3DMapper.ReadSurface(content, chart.BackWall);
                        return true;
                    case "plotArea":
                        PlotAreaReader.Read(content, chart.PlotArea);
                        return true;
                    case "plotVisOnly":
                        chart.PlotVisibleOnly = content.ReadBoolean(chart);
                        return true;
                    case "dispBlanksAs":
                        chart.DisplayBlanksAs = content.ReadToken(chart, ChartSimpleTypes.BlankDisplays, BlanksDisplay.Zero);
                        return true;
                    case "showDLblsOverMax":
                        chart.ShowDataLabelsOverMaximum = content.ReadBoolean(chart);
                        return true;
                    default:
                        return false;
                }
            },
            isAlwaysKept: true);
        ChartStructureRepair.CheckPlotArea(content, chart);
        LegendMapper.CheckEntries(content, chart);
    }

    /// <summary>Reads <c>clrMapOvr</c>.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    internal static void ReadColorMap(ChartReadContext content, Chart chart)
    {
        var map = new ColorMap();
        ColorMapMapper.ReadAttributes(content.Reader, map, content.Context.Scope.Diagnostics, content.Reader.CurrentLocation());
        chart.ColorMapOverride = map;
        content.ReadInto(chart, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && ColorMapMapper.IsAttribute(name));
    }

    private static void ReadProtection(ChartReadContext content, Chart chart)
    {
        var protection = new ChartProtection();
        content.ReadInto(chart, name =>
        {
            switch (name)
            {
                case "chartObject":
                    protection = protection with { ChartObject = content.ReadBoolean(chart) };
                    return true;
                case "data":
                    protection = protection with { Data = content.ReadBoolean(chart) };
                    return true;
                case "formatting":
                    protection = protection with { Formatting = content.ReadBoolean(chart) };
                    return true;
                case "selection":
                    protection = protection with { Selection = content.ReadBoolean(chart) };
                    return true;
                case "userInterface":
                    protection = protection with { UserInterface = content.ReadBoolean(chart) };
                    return true;
                default:
                    return false;
            }
        });
        chart.Protection = protection;
    }

    /// <summary>Reads <c>externalData</c>. The workbook is found, not opened (FR-CHM-303). An extended chart has <c>autoUpdate</c> as an attribute, which PowerPoint writes with the namespace of the part.</summary>
    /// <param name="content">The context of the part.</param>
    /// <param name="chart">The chart.</param>
    internal static void ReadExternalData(ChartReadContext content, Chart chart)
    {
        ChartPartMember? member = content.Parts.FindById(content.Reader.GetAttribute("id", PptxNames.Relationships));
        bool isExtended = content.RootNamespace == ChartExNamespaces.Cx;
        bool updates = isExtended && ChartEx.ChartExAttributes.ReadBoolean(content, "autoUpdate", ChartExNamespaces.Cx) == true;
        content.ReadInto(
            chart,
            name => name == "autoUpdate" && Set(content.ReadBoolean(chart)),
            (namespaceUri, name) => (name == "id" && namespaceUri == PptxNames.Relationships) || (isExtended && name == "autoUpdate" && (namespaceUri.Length == 0 || namespaceUri == ChartExNamespaces.Cx)));
        (ChartDataSourceKind kind, WorkbookFormat? format) = member switch
        {
            { Relationship.TargetMode: TargetMode.External } => (ChartDataSourceKind.ExternalWorkbook, (WorkbookFormat?)null),
            { Family: ChartPartFamily.WorkbookXlsx } => (ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xlsx),
            { Family: ChartPartFamily.WorkbookXlsm } => (ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xlsm),
            { Family: ChartPartFamily.WorkbookXltx } => (ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xltx),
            { Family: ChartPartFamily.WorkbookXltm } => (ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xltm),
            { Family: ChartPartFamily.WorkbookXlsb } => (ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.Xlsb),
            { Family: ChartPartFamily.LegacyWorkbook, Part: not null } => (ChartDataSourceKind.EmbeddedWorkbook, WorkbookFormat.LegacyBiff),
            { Part: not null } => (ChartDataSourceKind.EmbeddedWorkbook, null),
            _ => (ChartDataSourceKind.None, null),
        };
        Uri? external = kind == ChartDataSourceKind.ExternalWorkbook && Uri.TryCreate(member!.Relationship.Target, UriKind.RelativeOrAbsolute, out Uri? uri) ? uri : null;
        if (kind == ChartDataSourceKind.ExternalWorkbook && external is null)
        {
            content.Report(ChartDiagnostics.InvalidChartValue, "/" + (isExtended ? "cx:chartSpace/cx:chartData/cx:externalData" : "c:chartSpace/c:externalData") + "/@r:id");
        }

        chart.Data.Load(kind, format, external, updates);
        chart.Data.LoadPartName(content.Parts.Chart.Name.Value);
        chart.Data.LoadWorkbookSource(kind == ChartDataSourceKind.EmbeddedWorkbook && member is { Part: { } part } ? part.OpenRead : null);

        bool Set(bool value)
        {
            updates = value;
            return true;
        }
    }
}
