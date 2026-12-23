// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Spreadsheet;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The steps of a chart (spec 16 section 12.2, FR-CHM-420), one resolver per step. Series, trendlines and legend entries are addressed by
/// position, points by their point index. A step that names a part the chart does not have fails; asking for it does not add it.
/// </summary>
internal static class ChartStepResolvers
{
    internal static IRefStepResolver[] All { get; } =
    [
        new Step(RefStepKind.Chart), new Step(RefStepKind.Series), new Step(RefStepKind.Point), new Step(RefStepKind.Axis),
        new Step(RefStepKind.Title), new Step(RefStepKind.Legend), new Step(RefStepKind.LegendEntry), new Step(RefStepKind.DataLabels),
        new Step(RefStepKind.Trendline), new Step(RefStepKind.ErrorBars), new Step(RefStepKind.PlotArea), new Step(RefStepKind.DataTable),
        new Step(RefStepKind.Floor), new Step(RefStepKind.BackWall), new Step(RefStepKind.SideWall), new Step(RefStepKind.UpBars),
        new Step(RefStepKind.DownBars), new Step(RefStepKind.Workbook), new Step(RefStepKind.Sheet), new Step(RefStepKind.Cell),
    ];

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class Step(RefStepKind kind) : IRefStepResolver
    {
        public RefStepKind Kind => kind;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            switch (kind, parent)
            {
                case (RefStepKind.Chart, ChartFrame frame):
                    return RefStepResult.Found(frame.Chart);
                case (RefStepKind.Series, Chart chart):
                    return At(chart.Series, refStep.Index, "series");
                case (RefStepKind.Point, ChartSeries series):
                    return refStep.Index < series.PointCount ? RefStepResult.Found(series.Points[refStep.Index]) : OutOfRange(series.PointCount, "points");
                case (RefStepKind.Axis, Chart chart):
                    return chart.PlotArea.GetAxis(ChartRefFormatter.RoleOf(refStep.Key!)) is { } found ? RefStepResult.Found(found) : Missing("The chart has no " + refStep.Key + " axis.");
                case (RefStepKind.Title, Chart chart):
                    return chart.Title is { } chartTitle ? RefStepResult.Found(chartTitle) : Missing("The chart has no title.");
                case (RefStepKind.Title, ChartAxis axis):
                    return axis.Title is { } axisTitle ? RefStepResult.Found(axisTitle) : Missing("The axis has no title.");
                case (RefStepKind.Legend, Chart chart):
                    return chart.Legend is { } shown ? RefStepResult.Found(shown) : Missing("The chart has no legend.");
                case (RefStepKind.LegendEntry, Legend legend):
                    return ChartRefFormatter.FindEntry(legend, refStep.Index) is { } entry
                        ? RefStepResult.Found(entry)
                        : Missing("The legend declares no settings for entry " + Number(refStep.Index) + ".");
                case (RefStepKind.DataLabels, Chart chart):
                    return chart.PlotArea.Groups.Count > 0 && chart.PlotArea.Groups[0].DataLabels is { } groupLabels
                        ? RefStepResult.Found(groupLabels)
                        : Missing("The first group of the chart has no data labels.");
                case (RefStepKind.DataLabels, ChartSeries series):
                    return series.DataLabels is { } seriesLabels ? RefStepResult.Found(seriesLabels) : Missing("The series has no data labels of its own.");
                case (RefStepKind.DataLabels, ChartDataPoint point):
                    return point.Label is { } label ? RefStepResult.Found(label) : Missing("The point has no data label of its own.");
                case (RefStepKind.Trendline, ChartSeries series):
                    return At(series.Trendlines, refStep.Index, "trendlines");
                case (RefStepKind.ErrorBars, ChartSeries series):
                    {
                        ErrorBarDirection direction = refStep.Key == "x" ? ErrorBarDirection.X : ErrorBarDirection.Y;
                        return series.FindErrorBars(direction) is { } bars ? RefStepResult.Found(bars) : Missing("The series has no " + refStep.Key + " error bars.");
                    }

                case (RefStepKind.PlotArea, Chart chart):
                    return RefStepResult.Found(chart.PlotArea);
                case (RefStepKind.DataTable, Chart chart):
                    return chart.PlotArea.DataTable is { } table ? RefStepResult.Found(table) : Missing("The chart has no data table.");
                case (RefStepKind.Floor, Chart chart):
                    return RefStepResult.Found(chart.Floor);
                case (RefStepKind.BackWall, Chart chart):
                    return RefStepResult.Found(chart.BackWall);
                case (RefStepKind.SideWall, Chart chart):
                    return RefStepResult.Found(chart.SideWall);
                case (RefStepKind.UpBars or RefStepKind.DownBars, Chart chart):
                    return ChartRefFormatter.FindBars(chart) is { } upDown
                        ? RefStepResult.Found(kind == RefStepKind.UpBars ? upDown.UpBars : upDown.DownBars)
                        : Missing("The chart has no up and down bars.");
                case (RefStepKind.Workbook, Chart chart):
                    return chart.Data.HasWorkbook ? RefStepResult.Found(chart.Data.GetWorkbook()) : Missing("The chart has no embedded workbook.");
                case (RefStepKind.Sheet, ChartWorkbook workbook):
                    return At(workbook.Worksheets, refStep.Index, "sheets");
                case (RefStepKind.Cell, Worksheet sheet):
                    return refStep.Index < SpreadsheetGrid.MaxRows && refStep.Column < SpreadsheetGrid.MaxColumns
                        ? RefStepResult.Found(sheet[refStep.Index, refStep.Column])
                        : RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "The cell is outside the grid of a worksheet.");
                default:
                    return RefStepResult.NotApplicable;
            }
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            refStep = default;
            switch (kind, parent)
            {
                case (RefStepKind.Chart, ChartFrame frame) when ReferenceEquals(frame.ChartIfRead, node):
                    refStep = RefStep.Create(kind);
                    return true;
                case (RefStepKind.Series, Chart chart) when node is ChartSeries series:
                    return Index(kind, chart.Series, series, out refStep);
                case (RefStepKind.Axis, Chart chart) when node is ChartAxis axis && ReferenceEquals(chart.PlotArea.GetAxis(axis.Role), axis):
                    refStep = RefStep.WithKey(kind, ChartRefFormatter.NameOf(axis.Role));
                    return true;
                case (RefStepKind.Title, Chart chart) when ReferenceEquals(chart.Title, node):
                case (RefStepKind.Title, ChartAxis owner) when ReferenceEquals(owner.Title, node):
                case (RefStepKind.Legend, Chart legendOwner) when ReferenceEquals(legendOwner.Legend, node):
                case (RefStepKind.PlotArea, Chart plotOwner) when ReferenceEquals(plotOwner.PlotArea, node):
                case (RefStepKind.DataTable, Chart tableOwner) when node is ChartDataTable:
                case (RefStepKind.DataLabels, ChartSeries labelled) when ReferenceEquals(labelled.DataLabels, node):
                case (RefStepKind.DataLabels, Chart grouped) when node is DataLabelSettings && grouped.PlotArea.Groups.Count > 0 && ReferenceEquals(grouped.PlotArea.Groups[0].DataLabels, node):
                    refStep = RefStep.Create(kind);
                    return true;
                case (RefStepKind.LegendEntry, Legend legend) when node is LegendEntry entry:
                    refStep = RefStep.WithIndex(kind, entry.Index);
                    return true;
                case (RefStepKind.Trendline, ChartSeries series) when node is Trendline trendline:
                    return Index(kind, series.Trendlines, trendline, out refStep);
                case (RefStepKind.ErrorBars, ChartSeries series) when node is ErrorBars bars && ReferenceEquals(series.FindErrorBars(bars.Direction), bars):
                    refStep = RefStep.WithKey(kind, bars.Direction == ErrorBarDirection.X ? "x" : "y");
                    return true;
                case (RefStepKind.Floor or RefStepKind.BackWall or RefStepKind.SideWall, Chart chart) when node is ChartSurface surface:
                    if (ReferenceEquals(surface, kind == RefStepKind.Floor ? chart.Floor : kind == RefStepKind.BackWall ? chart.BackWall : chart.SideWall))
                    {
                        refStep = RefStep.Create(kind);
                        return true;
                    }

                    return false;
                case (RefStepKind.UpBars or RefStepKind.DownBars, Chart chart) when node is ChartElementFormat format && ChartRefFormatter.FindBars(chart) is { } upDown:
                    if (ReferenceEquals(format, kind == RefStepKind.UpBars ? upDown.UpBars : upDown.DownBars))
                    {
                        refStep = RefStep.Create(kind);
                        return true;
                    }

                    return false;
                default:
                    return false;
            }
        }

        private static bool Index<T>(RefStepKind stepKind, IReadOnlyList<T> items, T item, out RefStep refStep)
            where T : class
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (ReferenceEquals(items[i], item))
                {
                    refStep = RefStep.WithIndex(stepKind, i);
                    return true;
                }
            }

            refStep = default;
            return false;
        }

        private static RefStepResult At<T>(IReadOnlyList<T> items, int index, string what)
            where T : class
        {
            return index < items.Count ? RefStepResult.Found(items[index]) : OutOfRange(items.Count, what);
        }

        private static RefStepResult OutOfRange(int count, string what)
        {
            return RefStepResult.Failed(
                RefErrorReason.IndexOutOfRange,
                count == 0 ? "There are no " + what + "." : "There are " + Number(count) + " " + what + "; indices are 0 to " + Number(count - 1) + ".");
        }

        private static RefStepResult Missing(string message)
        {
            return RefStepResult.Failed(RefErrorReason.NotFound, message);
        }
    }
}
