// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Charts;

/// <summary>Finds what a layout has to tell (spec 17 section 8.1).</summary>
internal static class ChartNotes
{
    /// <summary>Gets the notes, each kind and reason once with a count.</summary>
    internal static IReadOnlyList<ChartLayoutNote> Create(ChartRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        (ChartRenderInput input, ChartFrameLayout layout) = (run.Input, run.Layout);
        var notes = new List<ChartLayoutNote>();
        Add(ChartLayoutNoteKind.KindNotDrawn, input.Groups.Count(static group => group.Renderer is not { IsAvailable: true }), DiagnosticDescriptors.UnknownChartGroupOrChartExLayout.Code.ToString(), "A chart group has a kind that is not drawn.");
        Add(ChartLayoutNoteKind.MapNotDrawn, input.Groups.Count(static group => group.Renderer is RegionMapFamilyRenderer), DiagnosticDescriptors.RegionMapGeometryUnavailable.Code.ToString(), "The borders of the regions of a map are not known, and it is not drawn.");
        foreach (ChartDiagnostic item in ChartDiagnostics.Find(run))
        {
            Add(item.Kind, item.Count, item.Descriptor.Code.ToString(), item.Message);
        }

        int hidden = layout.PlacedAxes.SelectMany(static axis => axis.Labels.Take(1)).Concat(layout.AxisLabels).Select(static label => label.Tick).OfType<ChartTick>().DistinctBy(static tick => tick.Role).Sum(static tick => tick.Hidden);
        Add(ChartLayoutNoteKind.TickLabelsHidden, hidden, null, "Labels of categories are left out.");
        Add(ChartLayoutNoteKind.LegendTruncated, layout.Legend?.TruncatedEntryCount ?? 0, null, "The legend has no room for all entries.");
        Add(ChartLayoutNoteKind.DataLabelsOverlap, run.Groups.Sum(static group => group.Analysis?.Labels?.FindOverlaps().Count ?? 0), null, "Pairs of data labels cover each other.");
        Add(ChartLayoutNoteKind.AltTextGenerated, run.HasGeneratedAltText ? 1 : 0, null, "The chart has no alternative text; tagged output describes it with its summary.");
        return notes;

        void Add(ChartLayoutNoteKind kind, int count, string? code, string message)
        {
            if (count > 0)
            {
                notes.Add(new ChartLayoutNote(kind, count, code, message));
            }
        }
    }
}
