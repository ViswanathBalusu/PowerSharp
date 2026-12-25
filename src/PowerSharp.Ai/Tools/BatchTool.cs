// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>A tool that changes an open deck with a batch of operations: the approval, the dry run that goes before it, and the result of the engine.</summary>
internal abstract class BatchTool(ToolDefinition definition, ToolsetOptions options) : PowerSharpToolFunction(definition, options)
{
    /// <summary>The lists of a result that give way to the budget: the differences first, the errors last.</summary>
    private static readonly TrimmableList[] s_lists =
    [
        TrimmableList.Of("diff", "ref"), TrimmableList.Of("lint.notes", "ref"), TrimmableList.Of("lint.findings", "ref"), TrimmableList.Operations, TrimmableList.Plain("errors"),
    ];

    /// <summary>Applies a batch that was read, after the approval that it needs.</summary>
    private protected async ValueTask<ToolOutcome> ApplyAsync(DeckHandle deck, ApplyRequest request, JsonElement arguments, CancellationToken cancellationToken)
    {
        OperationRegistry registry = Session.Options.Operations;
        string[] destructive =
        [
            .. request.Operations
                .Select(registry.GetDescriptor)
                .Where(static descriptor => descriptor.IsDestructive)
                .Select(static descriptor => descriptor.Name)
                .Distinct(StringComparer.Ordinal),
        ];
        bool changes = request.Operations.Any(operation => !registry.GetDescriptor(operation).IsReadOnly);
        bool asks = Approval is not null
            && !request.Options.DryRun
            && (destructive.Length > 0 || (Options.ApprovalScope == ApprovalScope.EveryChange && changes));
        if (asks)
        {
            // Nobody is asked about a batch that would fail. What is approved is applied to the version that the dry run saw, or not at all.
            ApplyResult dryRun = await Session.ApplyAsync(
                deck, new ApplyRequest(request.Operations, request.Options with { DryRun = true }), Options.Origin, cancellationToken).ConfigureAwait(false);
            if (dryRun.Status == ApplyStatus.Rejected)
            {
                return Outcome(deck, dryRun, registry);
            }

            string count = MessageText.Invariant(request.Operations.Count) + (request.Operations.Count == 1 ? " operation" : " operations");
            ApprovalDecision decision = await RequireApprovalAsync(
                new ApprovalRequest
                {
                    Tool = Name,
                    Summary = destructive.Length == 0
                        ? "Apply " + count + " to the deck."
                        : "Apply " + count + " to the deck, of which these can delete or overwrite content: " + string.Join(", ", destructive) + ".",
                    Deck = deck,
                    DeckVersion = dryRun.VersionBefore,
                    DestructiveOperations = destructive,
                    Arguments = arguments,
                    DryRun = dryRun,
                    Batch = request,
                },
                cancellationToken).ConfigureAwait(false);
            request = new ApplyRequest(request.Operations, request.Options with { IfMatchVersion = decision.DeckVersion ?? dryRun.VersionBefore });
        }

        if (Progress is { } progress)
        {
            request = new ApplyRequest(request.Operations, request.Options with { Progress = progress });
        }

        return Outcome(deck, await Session.ApplyAsync(deck, request, Options.Origin, cancellationToken).ConfigureAwait(false), registry);
    }

    /// <summary>Makes the result of a batch.</summary>
    private protected ToolOutcome Outcome(DeckHandle deck, ApplyResult result, OperationRegistry registry)
    {
        string json = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(result.ToJson(registry), s_lists);
        return new ToolOutcome(json) { Deck = deck, IsError = result.Status == ApplyStatus.Rejected, ErrorCode = result.Errors.Count == 0 ? null : result.Errors[0].Code };
    }
}
