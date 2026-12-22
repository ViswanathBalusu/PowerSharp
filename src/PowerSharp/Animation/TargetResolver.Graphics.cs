// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Animation;

/// <content>The parts of charts and diagrams (FR-ANI-094, FR-ANI-095).</content>
internal static partial class TargetResolver
{
    private static TargetResolution ResolveChartElement(Shape shape, ChartElementSubTarget element)
    {
        if (shape is not ChartFrame { Chart: { } chart })
        {
            return Missing(TargetResolutionStatus.MissingSeries, shape, "The shape " + Text(shape.Id) + " is no chart.");
        }

        ChartSeries? series = null;
        int categories = 0;
        foreach (ChartSeries candidate in chart.Series)
        {
            categories = Math.Max(categories, candidate.PointCount);
            if (candidate.Index == element.SeriesIndex)
            {
                series ??= candidate;
            }
        }

        if (element.SeriesIndex is { } index && series is null)
        {
            return Missing(TargetResolutionStatus.MissingSeries, shape, "The chart " + Text(shape.Id) + " has no series with the index " + Text((uint)index) + ".");
        }

        return element.CategoryIndex is { } category && category >= (series?.PointCount ?? categories)
            ? Missing(TargetResolutionStatus.MissingCategory, shape, "The chart " + Text(shape.Id) + " has no category with the index " + Text((uint)category) + ".")
            : new TargetResolution(TargetResolutionStatus.Resolved) { Shape = shape, Series = series, CategoryIndex = element.CategoryIndex };
    }

    // The ID is the one of a data point or of the presentation point that shows it.
    private static TargetResolution ResolveDiagramElement(Shape shape, DiagramElementSubTarget element)
    {
        if (shape is not SmartArtFrame { Diagram: { } diagram })
        {
            return Missing(TargetResolutionStatus.MissingNode, shape, "The shape " + Text(shape.Id) + " is no SmartArt graphic.");
        }

        if (element.ModelId == Guid.Empty && element.Step == DiagramBuildStep.Background)
        {
            return Found(shape);
        }

        string id = element.ModelId.ToString("B").ToUpperInvariant();
        return (diagram.FindNodeByModelId(id) ?? DrawingLinker.FindNode(diagram.Data, id)) is { } node
            ? new TargetResolution(TargetResolutionStatus.Resolved) { Shape = shape, Node = node }
            : Missing(TargetResolutionStatus.MissingNode, shape, "The diagram " + Text(shape.Id) + " has no node with the ID " + id + ".");
    }
}
