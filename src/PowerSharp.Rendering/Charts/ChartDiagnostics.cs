// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Charts;

/// <summary>Something that a chart is not drawn with as its file says.</summary>
/// <param name="Kind">What it is in a <see cref="ChartLayout"/>.</param>
/// <param name="Descriptor">The diagnostic of a drawing.</param>
/// <param name="Count">How often it happened.</param>
/// <param name="Detail">The reason or the limits that the message names, or <see langword="null"/>.</param>
/// <param name="Message">A sentence for a <see cref="ChartLayoutNote"/>.</param>
/// <param name="Element">The steps from the chart to the first element, or empty for the chart.</param>
internal sealed record ChartDiagnostic(ChartLayoutNoteKind Kind, DiagnosticDescriptor Descriptor, int Count, string? Detail, string Message, ImmutableArray<RefStep> Element);

/// <summary>Finds what a chart is not drawn with, and reports it on a page: each code once for a chart, with a count (T17.26.01, spec 17 section 8.1).</summary>
internal static class ChartDiagnostics
{
    /// <summary>Finds everything that the input, the layout and the groups tell. Reasons of PS1704 have an entry each.</summary>
    internal static ImmutableArray<ChartDiagnostic> Find(ChartRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        (ChartRenderInput input, ChartFrameLayout layout) = (run.Input, run.Layout);
        ImmutableArray<ChartDiagnostic>.Builder found = ImmutableArray.CreateBuilder<ChartDiagnostic>();
        Add(ChartLayoutNoteKind.NotConverged, DiagnosticDescriptors.InnerPlotAreaIterationDid, layout.Converged ? 0 : 1, null, "The size of the plot area still changed in the last pass.", [RefStep.Create(RefStepKind.PlotArea)]);

        string[] limits = [.. input.LimitHits.Concat(run.Groups.Select(static group => group.LimitHit).OfType<ChartLimitHit>()).DistinctBy(static hit => (hit.Name, hit.Value)).Select(static hit => $"{hit.Name} ({MessageText.Invariant(hit.Value)})")];
        Add(ChartLayoutNoteKind.LimitReached, DiagnosticDescriptors.RenderingLimitOfSection82, limits.Length, string.Join(", ", limits), "The chart has more content than " + string.Join(", ", limits) + " lets through; the rest is left out.", []);
        Add(ChartLayoutNoteKind.ValuesSkipped, DiagnosticDescriptors.NonFiniteValuesOrNonPositive, input.NonFiniteCount, null, "Values are not finite, too large or, as sizes, not positive, and are not drawn.", []);
        Add(ChartLayoutNoteKind.ViewClamped, DiagnosticDescriptors.ThreeDViewParametersClampedToTheir, input.Space is { View.IsClamped: true } ? 1 : 0, null, "The view of the 3D chart was brought into its range.", []);
        Add(ChartLayoutNoteKind.BinsClamped, DiagnosticDescriptors.HistogramBinCountClampedToMaxHistogramBins, input.HasClampedBins ? 1 : 0, null, "The histogram has too many bins, and wider ones are drawn.", []);

        ResolvedAxis[] axes = layout.Axes is not { } set ? [] : [.. new[] { set.PrimaryCategory, set.PrimaryValue, set.SecondaryCategory, set.SecondaryValue }.OfType<ResolvedAxis>()];
        Add(
            ChartLayoutNoteKind.ValuesOffLogarithmicAxis,
            DiagnosticDescriptors.NonPositiveValuesOnLogarithmicAxis,
            axes.Sum(static axis => axis.DroppedValues),
            null,
            "Values that are not positive are not on the logarithmic axis.",
            axes.FirstOrDefault(static axis => axis.DroppedValues > 0) is { } logarithmic ? [ToStep(logarithmic.Role)] : []);

        (int Series, int Line)[] failed = [.. run.Groups.SelectMany(static group => group.Analysis?.FailedTrendlines.Select(line => (group.Group.Series[line.Series].Position, line.Index)) ?? [])];
        Add(
            ChartLayoutNoteKind.TrendlineNotComputed,
            DiagnosticDescriptors.TrendlineCouldNotBeComputed,
            failed.Length,
            null,
            "A trendline cannot be computed from its data.",
            failed is [var first, ..] ? [RefStep.WithIndex(RefStepKind.Series, first.Series), RefStep.WithIndex(RefStepKind.Trendline, first.Line)] : []);

        IEnumerable<(string Reason, RefStep? Element)> reasons = layout.Normalizations.Select(static reason => (reason, (RefStep?)null))
            .Concat(axes.Where(static axis => axis.HasInconsistentBounds).Select(static axis => (AxisDiagnostics.GetReason(axis), (RefStep?)ToStep(axis.Role))))
            .Concat(run.Groups.SelectMany(static group => group.Analysis?.Labels?.Notes ?? []).Select(static reason => (reason, (RefStep?)null)))

            // Treemaps and sunbursts place their labels themselves.
            .Concat(run.Groups.Where(static group => group.Group.Options is HierarchyOptions).SelectMany(static group => group.Group.Series).SelectMany(static series => series.Labels?.Labels ?? [])
                .Where(static label => label.HasInvalidPosition).Select(static _ => (DataLabelPlacer.InvalidPosition, (RefStep?)null)));
        foreach (IGrouping<string, (string Reason, RefStep? Element)> reason in reasons.GroupBy(static item => item.Reason))
        {
            Add(ChartLayoutNoteKind.InputNormalized, DiagnosticDescriptors.InvalidLayoutInputWasNormalized, reason.Count(), reason.Key, reason.Key, reason.First().Element is { } step ? [step] : []);
        }

        return found.ToImmutable();

        void Add(ChartLayoutNoteKind kind, DiagnosticDescriptor descriptor, int count, string? detail, string message, ImmutableArray<RefStep> element)
        {
            if (count > 0)
            {
                found.Add(new ChartDiagnostic(kind, descriptor, count, detail, message, element));
            }
        }
    }

    /// <summary>Reports each code once.</summary>
    internal static void Report(ElementContext element, ChartRun run)
    {
        ArgumentNullException.ThrowIfNull(element);
        foreach (IGrouping<DiagnosticDescriptor, ChartDiagnostic> code in Find(run).GroupBy(static item => item.Descriptor))
        {
            ChartDiagnostic[] items = [.. code];
            string[] details = [.. items.Select(static item => item.Detail).OfType<string>()];
            KeyValuePair<string, string>[] arguments = items[0].Kind switch
            {
                ChartLayoutNoteKind.LimitReached => [new("limits", string.Join("; ", details))],
                ChartLayoutNoteKind.InputNormalized => [new("reason", string.Join("; ", details))],
                ChartLayoutNoteKind.ValuesOffLogarithmicAxis or ChartLayoutNoteKind.ValuesSkipped or ChartLayoutNoteKind.TrendlineNotComputed => [new("count", MessageText.Invariant(items[0].Count))],
                _ => [],
            };
            Report(element, code.Key, items.Length == 1 ? items[0].Element : [], arguments);
        }
    }

    /// <summary>Reports something about the chart before there is a layout.</summary>
    internal static void Report(ElementContext element, DiagnosticDescriptor descriptor, ImmutableArray<RefStep> steps = default, params ReadOnlySpan<KeyValuePair<string, string>> arguments)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.Page.ReportOnce(descriptor, element.Ref, GetRef(element.Ref, steps), arguments);
    }

    private static string GetRef(string frame, ImmutableArray<RefStep> steps)
    {
        return steps.IsDefaultOrEmpty || !ElementRef.TryParse(frame, out ElementRef? reference)
            ? frame
            : steps.Aggregate(reference.Append(RefStep.Create(RefStepKind.Chart)), static (current, step) => current.Append(step)).ToString();
    }

    private static RefStep ToStep(AxisRole role)
    {
        return RefStep.WithKey(RefStepKind.Axis, ChartRefFormatter.NameOf(role));
    }
}
