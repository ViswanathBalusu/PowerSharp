// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations.Workbooks;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Importing;

/// <summary>
/// Reads the range or chart that an imported table or chart came from again (<c>refreshImported</c>, spec 31 section 12.3, FR-IMP-474); the same as
/// <see cref="WorkbookImporter.Refresh"/>.
/// </summary>
public sealed record RefreshImportedOperation() : DeckOperation("refreshImported")
{
    /// <summary>Gets the ref of the table or chart, which was imported with provenance.</summary>
    public required string Target { get; init; }

    /// <summary>Gets where the present workbook or CSV file comes from.</summary>
    public required ImportSourceJson Source { get; init; }

    /// <summary>Gets whether the cells of a table get the look of the workbook again.</summary>
    public bool ReapplyStyles { get; init; }
}

/// <summary>Validates and applies <see cref="RefreshImportedOperation"/>.</summary>
internal static class RefreshImportedOperations
{
    public static void Validate(RefreshImportedOperation operation, ValidationContext context)
    {
        Shape? shape = context.TryResolveTarget(operation.Target, "/target", out object? node) ? ShapeOf(node) : null;
        if (node is not null && shape is null)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.NotRefreshable, "/target", "The target is neither a table nor a chart.");
        }

        if (!ImportWorkbookOperations.TryOpen(context, operation.Source, out Workbook? workbook))
        {
            return;
        }

        using (workbook)
        {
            if (shape is null)
            {
                return;
            }

            ImportProvenance provenance;
            try
            {
                provenance = WorkbookProvenance.Read(shape, workbook, "target");
            }
            catch (ArgumentException)
            {
                ImportOperationErrors.Report(context, ImportOperationErrors.NotRefreshable, "/target", "The target does not say where it came from, or came from another kind of source.");
                return;
            }

            if (shape is Table && provenance.Range is { } range)
            {
                ImportWorkbookOperations.CheckRange(context, workbook, "/target", range, new WorkbookTableImportOptions());
            }
            else if (shape is ChartFrame && provenance.Chart is { } reference)
            {
                CheckChart(context, workbook, reference);
            }
            else
            {
                ImportOperationErrors.Report(context, ImportOperationErrors.NotRefreshable, "/target", "The target does not name its range or chart.");
            }
        }
    }

    public static void Apply(RefreshImportedOperation operation, ApplyContext context)
    {
        using Workbook workbook = ImportWorkbookOperations.Open(context.Presentation, ImportSourceResolver.Take(operation.Source), context.Scope);
        Shape shape = ShapeOf(context.ResolveReference<object>(operation.Target))!;
        var target = ElementRef.Of(shape);
        context.ReportChanging(target);
        ImportReport report = WorkbookImporter.Refresh(shape, workbook, new WorkbookRefreshOptions { ReapplyStyles = operation.ReapplyStyles });
        context.ReportChanged(target);
        context.ReportData(JsonElement.Parse(report.ToJson()));
    }

    private static Shape? ShapeOf(object node)
    {
        return node switch
        {
            Table table => table,
            ChartFrame frame => frame,
            Chart chart => chart.Parent as ChartFrame,
            _ => null,
        };
    }

    private static void CheckChart(ValidationContext context, Workbook workbook, string reference)
    {
        if (workbook.Read(() => WorkbookDrawings.Find(workbook, reference)) is not { } found)
        {
            ImportOperationErrors.Report(context, ImportOperationErrors.ChartNotFound, "/target", "The workbook no longer has the chart.", found: reference);
            return;
        }

        ImportWorkbookOperations.Try(context, "/target", workbook, () => _ = new ChartImport(workbook, found.Sheet, found.Chart, new WorkbookChartImportOptions()).Use(static _ => 0));
    }
}
