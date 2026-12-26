// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>Brings a chart that was imported up to date with the chart that it came from (spec 31 FR-IMP-461). It is used inside <see cref="Workbook.Read{T}"/>.</summary>
/// <remarks>
/// The series are compared by their position. Each refers to the cells that the one of the workbook refers to; new ones look like the last one of the chart, and those that are too many
/// are removed. Nothing else of the chart changes.
/// </remarks>
internal static class ChartRefresh
{
    /// <summary>Takes the data of the chart of the workbook.</summary>
    /// <param name="chart">The chart of the presentation.</param>
    /// <param name="workbook">The workbook.</param>
    /// <param name="import">An import of the chart of the workbook.</param>
    /// <param name="policy">Which workbook the chart keeps.</param>
    /// <param name="refreshCaches">Whether the chart shows the present values.</param>
    /// <returns>The names of the series that were added, and of those that were removed.</returns>
    internal static (IReadOnlyList<string> Added, IReadOnlyList<string> Removed) Run(Chart chart, Workbook workbook, ChartImport import, EmbeddedWorkbookPolicy policy, bool refreshCaches)
    {
        return import.Use(source =>
        {
            var added = new List<string>();
            var removed = new List<string>();
            IReadOnlyList<ChartSeries> wanted = source.Chart.Series;
            List<ChartSeries> present = [.. chart.Series];
            for (int i = 0; i < wanted.Count; i++)
            {
                if (i == present.Count)
                {
                    present.Add(ChartData.AttachNew(chart, present.Count == 0 ? null : present[^1], present.Count == 0 ? wanted[i].Type : null));
                    added.Add(wanted[i].GetEffectiveName());
                }

                Copy(wanted[i], present[i]);
            }

            foreach (ChartSeries series in present.Skip(wanted.Count).Reverse())
            {
                removed.Insert(0, series.GetEffectiveName());
                chart.Data.RemoveSeries(series);
            }

            ChartData.Renumber(chart, [.. present.Take(wanted.Count)]);
            if (EmbeddedWorkbookBuilder.Build(workbook, chart, policy) is { } package)
            {
                chart.Data.AttachWorkbook(package);
            }

            if (refreshCaches)
            {
                ChartCacheRefresher.Refresh(chart, workbook);
            }

            return (added, removed);
        });
    }

    // References are taken without the values, which come with the refresh. Values that are in the chart itself have no other source.
    private static void Copy(ChartSeries from, ChartSeries to)
    {
        if (from.Name.Formula is { } name)
        {
            to.Name.SetReference(name, to.Name.HasCache ? to.Name.PlainText : from.Name.HasCache ? from.Name.PlainText : null);
        }
        else if (from.Name.PlainText is { Length: > 0 } text)
        {
            to.Name.SetLiteral(text);
        }

        foreach (ChartValues values in ChartReferences.GetDimensions(from))
        {
            if (values.Source == ChartValueSource.None)
            {
                continue;
            }

            ChartValues target = to.GetOrCreateDimension(values.Dimension);
            if (values.Formula is { } formula && target.Formula is not null)
            {
                ChartReferences.SetFormula(target, formula);
            }
            else
            {
                target.SetContent(values.Content);
            }
        }
    }

    /// <summary>
    /// Finds which workbook a chart keeps when the caller does not say it. A chart gets the whole workbook only when it was imported with the whole one and still has more than the cells
    /// that it refers to, and never when the workbook is encrypted now.
    /// </summary>
    /// <param name="frame">The chart of the presentation.</param>
    /// <param name="workbook">The workbook.</param>
    internal static EmbeddedWorkbookPolicy GetPolicy(ChartFrame frame, Workbook workbook)
    {
        Chart chart = frame.Chart;
        if (chart.Data.SourceKind != ChartDataSourceKind.EmbeddedWorkbook || chart.Data.ReadCurrentWorkbookBytes() is not { } bytes)
        {
            return EmbeddedWorkbookPolicy.None;
        }

        if (workbook.WasEncrypted || !WorkbookProvenance.HadWholeWorkbook(frame))
        {
            return EmbeddedWorkbookPolicy.ReferencedRangesOnly;
        }

        try
        {
            using var embedded = Workbook.Open(new MemoryStream(bytes, writable: false), new WorkbookOpenOptions { Limits = workbook.Limits }, workbook.Scope.CallerCancellation);
            return embedded.Read(() => IsWhole(chart, embedded.Book)) ? EmbeddedWorkbookPolicy.Full : EmbeddedWorkbookPolicy.ReferencedRangesOnly;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or PowerSharpException)
        {
            return EmbeddedWorkbookPolicy.ReferencedRangesOnly;
        }
    }

    private static bool IsWhole(Chart chart, ChartWorkbook embedded)
    {
        var cells = new ChartCacheWriter(chart, embedded);
        var used = new HashSet<Worksheet>(ReferenceEqualityComparer.Instance);
        foreach (string formula in ChartReferences.GetAll(chart).Select(ChartReferences.GetFormula).OfType<string>())
        {
            if (cells.TryResolve(formula, out IReadOnlyList<ReferenceBlock>? blocks))
            {
                used.UnionWith(blocks.Select(static block => block.Sheet));
            }
        }

        return embedded.Worksheets.Any(sheet => (!used.Contains(sheet) && sheet.Store.Count > 0) || sheet.Store.GetOrdered().Any(static cell => cell.Record.Formula is not null));
    }
}
