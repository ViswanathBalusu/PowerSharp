// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Puts ranges and charts of workbooks on slides as tables and charts that can be edited there (spec 31 sections 3.7, 4.24 and 4.25).</summary>
/// <remarks>
/// An import is one change that is undone as a whole; when it throws, the presentation is as it was. What a table or chart cannot show as the workbook does is reported where the
/// workbook reports (<see cref="WorkbookOpenOptions.Diagnostics"/>) and counted in the report of the import.
/// </remarks>
public static class WorkbookImporter
{
    /// <summary>Makes a table of a range.</summary>
    /// <param name="shapes">The shapes of the slide or group that gets the table.</param>
    /// <param name="workbook">The workbook.</param>
    /// <param name="range">The reference of the range, as <see cref="Workbook.GetRange"/> takes it: <c>Sheet1!A1:D20</c>, a defined name or <c>Table1[#All]</c>.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The table and the report.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="range"/> is not a reference to one range of the workbook, has no cell that is shown or more cells than <see cref="WorkbookTableImportOptions.MaxCells"/>, or an
    /// option is invalid.
    /// </exception>
    /// <exception cref="InvalidOperationException"><paramref name="shapes"/> is in no presentation.</exception>
    /// <exception cref="ObjectDisposedException">The workbook was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The range has more cells, rows or columns than the limits of the workbook or of a table.</exception>
    public static WorkbookTableImportResult ImportTable(ShapeCollection shapes, Workbook workbook, string range, WorkbookTableImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(range);
        options ??= WorkbookTableImportOptions.Default;
        options.Validate();
        Presentation presentation = RequirePresentation(shapes);
        return workbook.Read(() =>
        {
            ResolvedReference resolved = workbook.Resolve(range, nameof(range));
            string reference = WorkbookRange.ReferenceText(resolved.Sheet.Name, resolved.Range);
            return Run(workbook, "range:" + reference, diagnostics =>
            {
                var import = new TableImport(workbook, resolved, options);
                Table table = ImportTransaction.Run(presentation, _ =>
                {
                    Table added = import.AddTo(shapes, presentation);
                    if (options.RecordProvenance)
                    {
                        WorkbookProvenance.Write(added, workbook, WorkbookProvenance.RangeOf(range, reference), null);
                    }

                    return added;
                });
                return new WorkbookTableImportResult(table, Report(workbook, diagnostics, table, tables: 1));
            });
        });
    }

    /// <summary>Imports a chart of a worksheet or chart sheet as a chart that can be edited.</summary>
    /// <param name="shapes">The shapes of the slide or group that gets the chart.</param>
    /// <param name="workbook">The workbook.</param>
    /// <param name="chart">The chart, by the name of its sheet and its own name or position (<see cref="WorkbookSheet.Charts"/>).</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The chart and the report.</returns>
    /// <remarks>
    /// <para>
    /// The chart keeps its series, formulas, formatting and drawings. A pivot chart becomes a plain chart, and a link to another workbook is not followed: both are reported (PS3153,
    /// PS3154) and the values that were saved with the chart are shown.
    /// </para>
    /// <para>
    /// With <see cref="EmbeddedWorkbookPolicy.Full"/>, the default for a workbook without a password, everybody who gets the presentation gets the whole workbook, hidden sheets
    /// included. <see cref="EmbeddedWorkbookPolicy.ReferencedRangesOnly"/>, the default for a workbook that was encrypted, passes on only the cells that the chart refers to. Neither is
    /// encrypted in the presentation.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The workbook has no such sheet, or the sheet no such chart; the message lists those that exist. Or an option is invalid.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart is of a type that is not supported, or its part is damaged (PS3153).</exception>
    /// <exception cref="InvalidOperationException"><paramref name="shapes"/> is in no presentation.</exception>
    /// <exception cref="ObjectDisposedException">The workbook was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The workbook or the chart exceeds a limit.</exception>
    public static WorkbookChartImportResult ImportChart(ShapeCollection shapes, Workbook workbook, WorkbookChartSelector chart, WorkbookChartImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(chart.Sheet, nameof(chart));
        options ??= WorkbookChartImportOptions.Default;
        options.Validate();
        Presentation presentation = RequirePresentation(shapes);
        return workbook.Read(() =>
        {
            WorkbookChart? found = WorkbookDrawings.Find(workbook, chart, out WorkbookSheet? sheet);
            if (sheet is null)
            {
                throw new ArgumentException("The workbook has no sheet '" + chart.Sheet + "'. It has " + List(workbook.Worksheets.Select(static one => one.Name)) + ".", nameof(chart));
            }

            if (found is null)
            {
                string[] names = [.. sheet.ReadCharts().Select(static one => one.Info.Name)];
                throw new ArgumentException(
                    "The sheet '" + sheet.Name + "' has no chart " + (chart.Name is { } name ? "'" + name + "'" : "with the index " + (chart.Index ?? 0).ToString(CultureInfo.InvariantCulture))
                    + (names.Length == 0 ? "; it has no charts." : ". It has " + List(names) + "."),
                    nameof(chart));
            }

            string reference = sheet.Name + "!" + (found.Info.Name.Length > 0 ? found.Info.Name : found.Info.Index.ToString(CultureInfo.InvariantCulture));
            return Run(workbook, "chart:" + reference, diagnostics =>
            {
                var import = new ChartImport(workbook, sheet, found, options);
                ChartFrame frame = ImportTransaction.Run(presentation, _ =>
                {
                    ChartFrame added = import.AddTo(shapes, presentation);
                    if (options.RecordProvenance)
                    {
                        WorkbookProvenance.Write(added, workbook, null, reference, import.Policy);
                    }

                    return added;
                });
                return new WorkbookChartImportResult(frame, Report(workbook, diagnostics, frame, shapes: 1));
            });
        });
    }

    /// <summary>
    /// Reads the range or chart that a table or chart was imported from again (spec 31 FR-IMP-449, FR-IMP-461). The shape must have been imported with
    /// <see cref="WorkbookTableImportOptions.RecordProvenance"/> or <see cref="WorkbookChartImportOptions.RecordProvenance"/>.
    /// </summary>
    /// <param name="importedTableOrChart">The table or chart, in a presentation.</param>
    /// <param name="workbook">The workbook, in its present state.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>
    /// The report. After the entry of the shape it has one for every series that a chart got (<c>addedSeries:</c> and the name) or lost (<c>removedSeries:</c> and the name).
    /// </returns>
    /// <remarks>
    /// <para>
    /// A table gets the texts of the range. New rows and columns go to its end and look like the last one, and those that the range no longer has are deleted from the end. A range that
    /// was given as a defined name or a table of the workbook grows and shrinks with it. The formatting on the slide stays unless <see cref="WorkbookRefreshOptions.ReapplyStyles"/>.
    /// </para>
    /// <para>
    /// The series of a chart get the references and values of those of the workbook, in their order; a new one looks like the last one of the chart. Titles, axes and formats stay.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The shape is neither a table nor a chart, does not say where it came from, or came from the other kind of source; the workbook no longer has the range or chart; or the range has more cells
    /// than <see cref="WorkbookRefreshOptions.MaxCells"/>, and then nothing changed.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">The chart of the workbook is of a type that is not supported, or its part is damaged (PS3153).</exception>
    /// <exception cref="InvalidOperationException">The shape is in no presentation.</exception>
    /// <exception cref="ObjectDisposedException">The workbook was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The range or the chart exceeds a limit.</exception>
    public static ImportReport Refresh(Shape importedTableOrChart, Workbook workbook, WorkbookRefreshOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(importedTableOrChart);
        ArgumentNullException.ThrowIfNull(workbook);
        options ??= WorkbookRefreshOptions.Default;
        options.Validate();
        Presentation presentation = importedTableOrChart.Presentation ?? throw new InvalidOperationException("The shape is in no presentation.");
        ImportProvenance provenance = WorkbookProvenance.Read(importedTableOrChart, workbook, nameof(importedTableOrChart));
        return (importedTableOrChart, provenance) switch
        {
            (Table table, { Range: { } range }) => workbook.Read(() => RefreshTable(table, presentation, workbook, range, options)),
            (ChartFrame frame, { Chart: { } chart }) => workbook.Read(() => RefreshChart(frame, presentation, workbook, chart, options)),
            _ => throw new ArgumentException("The shape is not a table or chart that remembers its range or chart.", nameof(importedTableOrChart)),
        };
    }

    private static ImportReport RefreshTable(Table table, Presentation presentation, Workbook workbook, string range, WorkbookRefreshOptions options)
    {
        ResolvedReference resolved = workbook.Resolve(range, nameof(workbook));
        return Run(workbook, "range:" + WorkbookRange.ReferenceText(resolved.Sheet.Name, resolved.Range), diagnostics =>
        {
            var import = new TableImport(workbook, resolved, new WorkbookTableImportOptions { IncludeHidden = options.IncludeHidden, Culture = options.Culture, MaxCells = options.MaxCells });
            _ = ImportTransaction.Run(presentation, _ =>
            {
                TableRefresh.Run(table, import, options.ReapplyStyles);
                WorkbookProvenance.Write(table, workbook, range, null);
                return table;
            });
            return Report(workbook, diagnostics, table, tables: 1);
        });
    }

    private static ImportReport RefreshChart(ChartFrame frame, Presentation presentation, Workbook workbook, string reference, WorkbookRefreshOptions options)
    {
        (WorkbookSheet sheet, WorkbookChart chart) = WorkbookDrawings.Find(workbook, reference)
            ?? throw new ArgumentException("The workbook no longer has the chart '" + reference + "'.", nameof(workbook));
        return Run(workbook, "chart:" + reference, diagnostics =>
        {
            var import = new ChartImport(workbook, sheet, chart, new WorkbookChartImportOptions { EmbedWorkbook = EmbeddedWorkbookPolicy.None, RefreshCaches = options.RefreshCaches });
            EmbeddedWorkbookPolicy policy = options.EmbedWorkbook ?? ChartRefresh.GetPolicy(frame, workbook);
            (IReadOnlyList<string> added, IReadOnlyList<string> removed) = ImportTransaction.Run(presentation, _ =>
            {
                (IReadOnlyList<string>, IReadOnlyList<string>) changes = ChartRefresh.Run(frame.Chart, workbook, import, policy, options.RefreshCaches);
                WorkbookProvenance.Write(frame, workbook, null, reference, policy);
                return changes;
            });
            ImportReport report = Report(workbook, diagnostics, frame, shapes: 1);
            return report with
            {
                Units =
                [
                    .. report.Units,
                    .. added.Select(static name => new ImportedUnitReport("addedSeries:" + name, null, null, null, 0, 0, 0, 0, 0, null)),
                    .. removed.Select(static name => new ImportedUnitReport("removedSeries:" + name, null, null, null, 0, 0, 0, 0, 0, null)),
                ],
            };
        });
    }

    /// <summary>Gets the version of the importer as the provenance of an import has it.</summary>
    internal static string GetVersion()
    {
        string? version = typeof(WorkbookImporter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return version?.Split('+')[0] is { Length: > 0 } text ? text : "0.0.0";
    }

    internal static Presentation RequirePresentation(ShapeCollection shapes)
    {
        return shapes.FindPresentation() ?? throw new InvalidOperationException("The shapes are in no presentation. Add their page to one first.");
    }

    private static string List(IEnumerable<string> names)
    {
        return string.Join(", ", names.Select(static name => "'" + name + "'"));
    }

    // What the workbook reports while the unit is imported is counted with it.
    private static T Run<T>(Workbook workbook, string unit, Func<ImportDiagnosticAggregator, T> import)
    {
        ImportDiagnosticAggregator? outer = workbook.Aggregator;
        var diagnostics = new ImportDiagnosticAggregator(workbook.Diagnostics, unit);
        workbook.Aggregator = diagnostics;
        try
        {
            return import(diagnostics);
        }
        finally
        {
            workbook.Aggregator = outer;
        }
    }

    private static ImportReport Report(Workbook workbook, ImportDiagnosticAggregator diagnostics, Shape created, int shapes = 0, int tables = 0)
    {
        IReadOnlyDictionary<string, int> counts = diagnostics.Complete();
        return new ImportReport(
            WorkbookProvenance.KindOf(workbook),
            [new ImportedUnitReport(diagnostics.Unit, ElementRef.Of(created), null, null, shapes, 0, 0, tables, 0, null)],
            [],
            counts);
    }
}
