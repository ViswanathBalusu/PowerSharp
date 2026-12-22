// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The lint stage of the apply pipeline (spec 38 section 6.2, FR-AIX-035): structural lint of the slides that a batch changed.
/// </summary>
/// <remarks>
/// <para>
/// The stage runs after the last operation, while the transaction of the batch is still open, so that a dry run and the real run check the same
/// state and report the same. The changed slides come from the changes that the transaction recorded, not from the refs that the appliers
/// reported: a slide counts when something in it changed, its notes included, and when it was added or moved. A change of a layout, a master or
/// the theme does not make the slides that use it changed slides.
/// </para>
/// <para>
/// Lint never makes a batch fail. The linter notes a rule that throws; whatever else goes wrong becomes a report with one note
/// (<see cref="LintNoteKind.RunFailed"/>). Only the cancellation of the caller gets out.
/// </para>
/// </remarks>
internal static class LintStage
{
    /// <summary>Returns the IDs of the slides of a presentation, to tell the added ones later.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The IDs.</returns>
    internal static HashSet<uint> SlideIds(Presentation presentation)
    {
        var ids = new HashSet<uint>();
        foreach (Slide slide in presentation.Slides)
        {
            _ = ids.Add(slide.Id);
        }

        return ids;
    }

    /// <summary>Lints the slides that the transaction changed.</summary>
    /// <param name="linter">The linter.</param>
    /// <param name="presentation">The presentation, with the changes applied.</param>
    /// <param name="changes">The changes of the transaction.</param>
    /// <param name="slidesBefore">The slides the presentation had when the batch began.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    /// <returns>The report; without findings and notes when no slide changed.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Lint never makes an applied batch fail; what goes wrong is noted in the report.")]
    internal static LintReport Run(
        DeckLinter linter,
        Presentation presentation,
        IReadOnlyList<ChangeRecord> changes,
        HashSet<uint> slidesBefore,
        CancellationToken cancellationToken)
    {
        try
        {
            ElementRef[] scope = ChangedSlides(presentation, changes, slidesBefore);
            return scope.Length == 0
                ? Empty(linter, presentation.Version)
                : linter.Lint(presentation, LintOptions.Default with { Scope = scope }, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            var note = new LintNote(
                LintNoteKind.RunFailed,
                null,
                null,
                "Lint of the changed slides ended with " + exception.GetType().Name + ", so nothing was checked. The operations of the batch are not affected. Lint the deck on its own to find the cause.",
                exception);
            return new LintReport(presentation.Version, linter.Registry.IsLayoutAvailable, [], [note]);
        }
    }

    /// <summary>Returns the report of a batch that changed no slide.</summary>
    /// <param name="linter">The linter that was not needed.</param>
    /// <param name="version">The version.</param>
    /// <returns>A report without findings and notes.</returns>
    internal static LintReport Empty(DeckLinter linter, long version)
    {
        return new LintReport(version, linter.Registry.IsLayoutAvailable, [], []);
    }

    // The refs of the changed slides that are in the deck, in deck order.
    private static ElementRef[] ChangedSlides(Presentation presentation, IReadOnlyList<ChangeRecord> changes, HashSet<uint> slidesBefore)
    {
        var changed = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
        foreach (ChangeRecord change in changes)
        {
            if (change.Kind == ChangeRecordKind.Tracking)
            {
                // Bookkeeping, for example an ID that a read assigned.
                continue;
            }

            // The scope is where the change happened; the node is what was inserted, moved or put into a slot, for example a slide of the deck.
            AddSlideOf(change.Scope as ModelNode, changed);
            AddSlideOf(change.Node, changed);
        }

        var refs = new List<ElementRef>();
        foreach (Slide slide in presentation.Slides)
        {
            if (changed.Contains(slide) || !slidesBefore.Contains(slide.Id))
            {
                refs.Add(new ElementRef(RefScope.Slide(slide.Id)));
            }
        }

        return [.. refs];
    }

    private static void AddSlideOf(ModelNode? node, HashSet<Slide> slides)
    {
        if ((node as Slide ?? node?.FindAncestor<Slide>()) is { } slide)
        {
            _ = slides.Add(slide);
        }
    }
}
