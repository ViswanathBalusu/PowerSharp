// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Puts a link to a workbook in the place of the one in the chart (spec 16 section 12.3).</summary>
public sealed record LinkExternalWorkbookOperation() : DeckOperation("linkExternalWorkbook")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the address of the workbook, absolute or relative to the presentation.</summary>
    public required string Uri { get; init; }

    /// <summary>Gets a value indicating whether PowerPoint updates the chart from the link.</summary>
    public bool AutoUpdate { get; init; }

    /// <summary>Gets a value indicating whether the caches are written from the linked workbook, when a resolver reaches it. The default is <see langword="true"/>.</summary>
    public bool? Refresh { get; init; }
}

/// <summary>Puts the linked workbook of a chart into the file (spec 16 section 12.3).</summary>
public sealed record EmbedWorkbookOperation() : DeckOperation("embedWorkbook")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }
}

/// <summary>Writes the caches of charts from the cells of their workbooks (spec 16 section 12.3).</summary>
public sealed record RefreshChartDataOperation() : DeckOperation("refreshChartData")
{
    /// <summary>Gets the ref of a chart, or <c>deck</c> for every chart of the slides.</summary>
    public required string Target { get; init; }
}

internal static class WorkbookLinkOperations
{
    private const string Deck = "deck";

    public static void Validate(LinkExternalWorkbookOperation operation, ValidationContext context)
    {
        if (!System.Uri.TryCreate(operation.Uri, UriKind.RelativeOrAbsolute, out _) || string.IsNullOrWhiteSpace(operation.Uri))
        {
            Report(context, ChartErrorCodes.DataShapeInvalid, "/uri", "The address of the workbook cannot be read.", operation.Target, operation.Uri, "an absolute or relative URI");
            return;
        }

        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, _) => Link(operation, chart));
        }
    }

    public static void Apply(LinkExternalWorkbookOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, _) => Link(operation, chart));
    }

    public static void Validate(EmbedWorkbookOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, static (chart, _, _) => chart.Data.EmbedWorkbook());
        }
    }

    public static void Apply(EmbedWorkbookOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, static (chart, _, _) => chart.Data.EmbedWorkbook());
    }

    public static void Validate(RefreshChartDataOperation operation, ValidationContext context)
    {
        if (operation.Target == Deck)
        {
            return;
        }

        if (TryPath(context, operation.Target) is not { } path || !Is<Chart>(context, path, operation.Target, "a chart or \"deck\""))
        {
            return;
        }

        if (path.Chart.Data.SourceKind == ChartDataSourceKind.ExternalWorkbook && context.Presentation.ChartResources is null)
        {
            Report(context, ChartErrorCodes.ResolverRequired, "/target", "The chart is linked to a workbook, and the deck was loaded without a resolver.", operation.Target);
            return;
        }

        _ = Trial(context, path, operation.Target, static (chart, _, _) => _ = chart.Data.Refresh());
    }

    public static void Apply(RefreshChartDataOperation operation, ApplyContext context)
    {
        if (operation.Target != Deck)
        {
            _ = Run(context, operation.Target, static (chart, _, _) => _ = chart.Data.Refresh());
            return;
        }

        // A chart that cannot be refreshed keeps its caches, as the typed call leaves a link that nothing resolves.
        foreach (Chart chart in Charts(context.Presentation).Where(static chart => chart.IsReadable && !chart.IsPivotChart && chart.Data.HasWorkbook).ToList())
        {
            var reference = ElementRef.Of(chart);
            context.ReportChanging(reference);
            _ = chart.Data.Refresh();
            context.ReportChanged(reference);
        }
    }

    private static IEnumerable<Chart> Charts(Presentation presentation)
    {
        return presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<ChartFrame>()).Select(static frame => frame.Chart);
    }

    private static void Link(LinkExternalWorkbookOperation operation, Chart chart)
    {
        chart.Data.LinkExternalWorkbook(
            new Uri(operation.Uri, UriKind.RelativeOrAbsolute),
            new ExternalWorkbookLinkOptions { AutoUpdate = operation.AutoUpdate, UpdateChartData = operation.Refresh ?? true });
    }
}
