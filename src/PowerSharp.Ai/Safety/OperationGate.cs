// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Disclosure;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Shapes;

namespace PowerSharp.Ai;

/// <summary>
/// The only way from an answer of a model into a presentation (spec 39 section 6 rule SAF2, FR-AIS-201, T39.14.02): operations, which the engine checks and applies all or none.
/// The disclosure hook is told of the changes in the same transaction (FR-AIS-207).
/// </summary>
internal static class OperationGate
{
    /// <summary>Applies the operations of a feature.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="feature">The name of the feature.</param>
    /// <param name="modelId">The ID of the model that the client reported, or <see langword="null"/>.</param>
    /// <param name="options">The options of the run.</param>
    /// <param name="operations">The operations. The feature makes them; a model has written only texts and choices in them.</param>
    /// <param name="changesOf">Says what of the result the model made. A change is told once.</param>
    /// <param name="version">The version of the presentation that the model saw, or <see langword="null"/> for any.</param>
    /// <param name="cancellationToken">Cancels the batch, which is then taken back.</param>
    /// <returns>The records of the changes, and the result.</returns>
    /// <exception cref="InvalidOperationException">The engine refused the operations. The presentation is as before.</exception>
    internal static (IReadOnlyList<AiChangeRecord> Records, ApplyResult Result) Apply(
        Presentation presentation,
        string feature,
        string? modelId,
        AiFeatureOptions options,
        IReadOnlyList<DeckOperation> operations,
        Func<Presentation, IReadOnlyList<OperationResult>, IEnumerable<AiChange>> changesOf,
        long? version,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<AiChangeRecord> records = [];
        var apply = new ApplyOptions(Atomic: true, DryRun: false, IfMatchVersion: version, ReturnDiff: false, Lint: false)
        {
            Layout = RenderingLayoutServices.Default,
            Committing = (deck, results) => records = DisclosureDispatcher.Tell(deck, feature, modelId, options, changesOf(deck, results)),
        };
        ApplyResult result = RequireSuccess(presentation.Apply(operations, apply, cancellationToken), cancellationToken);
        return (records, result);
    }

    /// <summary>Tries operations and takes them back.</summary>
    /// <param name="presentation">The presentation, which is as before afterwards.</param>
    /// <param name="operations">The operations.</param>
    /// <param name="version">The version that the presentation must have, or <see langword="null"/> for any.</param>
    /// <param name="cancellationToken">Cancels the batch.</param>
    /// <returns>The result, which says whether the engine takes them.</returns>
    internal static ApplyResult Try(Presentation presentation, IReadOnlyList<DeckOperation> operations, long? version, CancellationToken cancellationToken)
    {
        var trial = new ApplyOptions(Atomic: true, DryRun: true, IfMatchVersion: version, ReturnDiff: false, Lint: false) { Layout = RenderingLayoutServices.Default };
        ApplyResult result = presentation.Apply(operations, trial, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>Ends the feature when the engine refused its operations.</summary>
    /// <exception cref="InvalidOperationException">It did. The presentation is as before.</exception>
    internal static ApplyResult RequireSuccess(ApplyResult result, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (result.Succeeded)
        {
            return result;
        }

        OpError? error = result.Errors.Count > 0 ? result.Errors[0] : null;
        throw new InvalidOperationException("The changes were refused" + (error is null ? "." : ": " + error.Code + " " + error.Message), error?.Exception);
    }

    /// <summary>Lists the slides, notes pages and shapes that were made or changed. A text or a cell counts as its shape.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="results">The results of the operations.</param>
    /// <param name="kind">What the model did.</param>
    /// <returns>The changes, each once.</returns>
    internal static IEnumerable<AiChange> Elements(Presentation presentation, IEnumerable<OperationResult> results, AiChangeKind kind)
    {
        return results.SelectMany(static result => result.Created.Concat(result.Changed))
            .Select(reference => OwnerOf(presentation, reference))
            .OfType<ElementRef>()
            .Distinct()
            .Select(reference => new AiChange(reference, kind));
    }

    private static ElementRef? OwnerOf(Presentation presentation, ElementRef reference)
    {
        for (ElementRef? current = reference.WithRange(null); current is not null; current = current.Parent)
        {
            if (current.Resolve(presentation).Node is Shape or SlideBase)
            {
                return current;
            }
        }

        // An element that a later operation of the batch deleted, or one of the deck itself.
        return null;
    }
}
