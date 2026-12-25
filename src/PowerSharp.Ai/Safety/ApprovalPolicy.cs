// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai;

/// <summary>
/// What a feature does before it changes the presentation of the caller (spec 39 section 6 rule SAF3, FR-AIS-202, T39.14.03): it asks <see cref="AiFeatureOptions.Approval"/>, or it works on a
/// copy for a dry run. Features that make a new presentation change none of the caller, and need neither.
/// </summary>
internal static class ApprovalPolicy
{
    /// <summary>Asks for the approval of the operations of a feature. It does nothing without a handler and in a dry run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the run.</param>
    /// <param name="operations">The operations, which are applied next when they are approved.</param>
    /// <param name="summary">One sentence that says what will happen, without text of the presentation.</param>
    /// <param name="version">The version of the presentation that the operations are for.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="PowerSharpAiException">The approval was refused.</exception>
    /// <exception cref="InvalidOperationException">The engine does not take the operations, so there is nothing to ask.</exception>
    internal static async Task RequireAsync(
        FeatureRun run, Presentation presentation, AiFeatureOptions options, IReadOnlyList<DeckOperation> operations, string summary, long version, CancellationToken cancellationToken)
    {
        if (options.Approval is not { } handler || options.DryRun || operations.Count == 0)
        {
            return;
        }

        OperationRegistry registry = OperationRegistry.Core;
        var request = new ApprovalRequest
        {
            Tool = run.Feature,
            Summary = summary,
            DeckVersion = version,
            DestructiveOperations = [.. operations.Select(registry.GetDescriptor).Where(static descriptor => descriptor.IsDestructive).Select(static descriptor => descriptor.Name).Distinct(StringComparer.Ordinal)],
            Arguments = Describe(operations, registry),
            DryRun = OperationGate.RequireSuccess(OperationGate.Try(presentation, operations, version, cancellationToken), cancellationToken),
        };
        ApprovalDecision decision = await run.Meter.WaitAsync(() => handler.RequestApprovalAsync(request, cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!decision.IsApproved)
        {
            throw run.Refused(decision.Reason);
        }
    }

    /// <summary>Gives the options of a feature that makes a new presentation: there is nothing to try or to ask, and the disclosure hook has to be told, because the caller gets the result.</summary>
    /// <typeparam name="T">The type of the options.</typeparam>
    internal static T ForNewPresentation<T>(T options)
        where T : AiFeatureOptions
    {
        return options with { Approval = null, DryRun = false };
    }

    /// <summary>Tells whether a run that cannot finish may write what it has. Nobody has approved a part, and a dry run writes nothing.</summary>
    internal static bool AllowsPartialChanges(AiFeatureOptions options)
    {
        return options.Approval is null && !options.DryRun;
    }

    /// <summary>Runs a feature on the presentation, or on a copy that is thrown away for a dry run.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="work">The feature. In a dry run <see cref="OperationGate"/> tells no hook.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>The result.</returns>
    internal static async Task<T> OnDeckAsync<T>(Presentation presentation, AiFeatureOptions options, Func<Presentation, Task<T>> work, CancellationToken cancellationToken)
    {
        if (!options.DryRun)
        {
            return await work(presentation).ConfigureAwait(false);
        }

        using Presentation copy = await PresentationAssistant.CopyAsync(presentation, cancellationToken).ConfigureAwait(false);
        return await work(copy).ConfigureAwait(false);
    }

    private static JsonElement Describe(IReadOnlyList<DeckOperation> operations, OperationRegistry registry)
    {
        var ops = new JsonArray([.. operations.Select(operation => JsonSerializer.SerializeToNode(operation, registry.OperationTypeInfo))]);
        return JsonElement.Parse(ToolJson.Write(new JsonObject { ["ops"] = ops }));
    }
}
