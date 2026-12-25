// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>A call as the model made it, checked as far as that goes without the tool.</summary>
/// <param name="Id">The ID of the call.</param>
/// <param name="Name">The name of the tool that the model wants.</param>
/// <param name="Json">The arguments as compact JSON; an empty object when they cannot be read.</param>
/// <param name="Arguments">The arguments.</param>
/// <param name="Error">Why the call cannot be made, or <see langword="null"/>.</param>
internal sealed record ModelToolCall(string Id, string Name, string Json, IReadOnlyDictionary<string, object?> Arguments, ToolError? Error);

/// <summary>
/// Executes the tool calls of a run. It is the only place that does: a call that names no tool of the run is not executed (<c>PSA4111</c>), and whatever goes wrong in a
/// tool becomes the result that the model gets. Only a cancellation and a failure of the host itself throw.
/// </summary>
internal sealed class ToolDispatcher(RunToolSet tools, AgentRun run, ApprovalExecutor executor, AgentTelemetry telemetry)
{
    internal const string UndoName = "undo";

    private readonly string _deck = Workspace.HandleOf(run.Context.WorkspaceId).ToString();

    /// <summary>Gets whether a call can run next to others: it reads the deck with a tool of PowerSharp, or it does nothing at all.</summary>
    internal bool IsReadOnly(ModelToolCall call)
    {
        return call.Error is not null || tools.Find(call.Name) is null or PowerSharpToolFunction { Annotations.ReadOnly: true };
    }

    /// <summary>Gets the answer to the calls that the client must not get any more, because the person declined a change in the same answer of the model.</summary>
    internal ToolOutcome? GetDecline()
    {
        return executor.GetDecline();
    }

    internal async Task<ToolOutcome> CallAsync(ModelToolCall call, CancellationToken cancellationToken)
    {
        AIFunctionDeclaration? tool = tools.Find(call.Name);
        using AgentTelemetry.ToolSpan span = telemetry.StartTool(tool?.Name, call);
        ToolOutcome outcome;
        try
        {
            outcome = await ExecuteAsync(call, tool, cancellationToken).ConfigureAwait(false);
        }
        catch (RunBrokenException exception)
        {
            span.Fail(exception.Failure);
            throw exception.Failure;
        }
        catch (Exception exception)
        {
            span.Fail(exception);
            throw;
        }

        span.End(outcome);
        return outcome;
    }

    private async ValueTask<ToolOutcome> ExecuteAsync(ModelToolCall call, AIFunctionDeclaration? tool, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (tool is null)
        {
            return ToolOutcome.Failure(ToolError.Of(AgentHostCodes.ToolNotAllowed));
        }

        if (call.Error is { } error)
        {
            return ToolOutcome.Failure(error);
        }

        // The loop hands the calls in order to the client, unless the person declined a change before them.
        if (tool is ClientTool client)
        {
            return client.Check(call) is { } wrong ? ToolOutcome.Failure(wrong) : executor.GetDecline() ?? ToolOutcome.Failure(ToolError.Of(AgentHostCodes.ToolNotAllowed));
        }

        // The person who answers a question of the model decides about no change, so it can be asked after a decline.
        if (tool is HostTool host)
        {
            return await host.CallAsync(call, cancellationToken).ConfigureAwait(false);
        }

        if (tools.FindExtra(call.Name) is { } extra)
        {
            return (extra.IsReadOnly ? null : executor.GetDecline()) ?? await executor.CallAsync(extra, call, cancellationToken).ConfigureAwait(false);
        }

        var own = (PowerSharpToolFunction)tool;
        if (own.Annotations.ReadOnly)
        {
            return Observe(own, call, await own.CallAsync(call.Arguments, cancellationToken).ConfigureAwait(false));
        }

        if (executor.GetDecline() is { } decline)
        {
            return decline;
        }

        if (own.Name == UndoName && await RefuseUndoAsync(call, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        return Observe(own, call, await executor.CallAsync(own, call, cancellationToken).ConfigureAwait(false));
    }

    // The version of an attached deck says nothing about the one of the workspace.
    private ToolOutcome Observe(PowerSharpToolFunction tool, ModelToolCall call, ToolOutcome outcome)
    {
        if (!call.Arguments.TryGetValue("deck", out object? deck) || deck is not JsonElement { ValueKind: JsonValueKind.String } text || text.ValueEquals(_deck))
        {
            run.Observed.Observe(tool, outcome);
        }

        return outcome;
    }

    // Looks whether the run may take the newest changes back. Between this and the undo somebody can change the deck; the version that the undo needs sees to that.
    private async ValueTask<ToolOutcome?> RefuseUndoAsync(ModelToolCall call, CancellationToken cancellationToken)
    {
        int steps = 1;
        if (call.Arguments.TryGetValue("steps", out object? value) && !(value is JsonElement { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out steps) && steps > 0))
        {
            // The tool itself says what is wrong with the argument.
            return null;
        }

        try
        {
            bool isAllowed = await tools.Session.UseAsync(
                Workspace.HandleOf(run.Context.WorkspaceId),
                deck => deck.Presentation.Version == run.Observed.Value && run.UndoGuard.MayUndo(deck.History.ChangeSets, steps),
                cancellationToken).ConfigureAwait(false);
            return isAllowed
                ? null
                : ToolOutcome.Failure(ToolError.Of(PsaCodes.StaleRead) with
                {
                    Pointer = "/steps",
                    Hint = "You can take back only changes that you made in this run and that nobody changed the deck after. Look at the deck again, and change it with apply_operations instead.",
                });
        }
        catch (AgentHostException exception)
        {
            return ToolOutcome.Failure(new ToolError(exception.Code.ToString(), exception.Message));
        }
    }
}
