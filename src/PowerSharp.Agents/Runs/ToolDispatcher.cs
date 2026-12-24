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
/// tool becomes the result that the model gets. Only a cancellation throws.
/// </summary>
internal sealed class ToolDispatcher(AgentHostOptions options, RunToolSet tools, AgentRun run, HostApprovalHandler approval, AgentTelemetry telemetry)
{
    internal const string UndoName = "undo";

    /// <summary>Gets whether a call can run next to others: it reads the deck with a tool of PowerSharp, or it does nothing at all.</summary>
    internal bool IsReadOnly(ModelToolCall call)
    {
        return call.Error is not null || tools.Find(call.Name) is null or PowerSharpToolFunction { Annotations.ReadOnly: true };
    }

    internal async Task<ToolOutcome> CallAsync(ModelToolCall call, CancellationToken cancellationToken)
    {
        AIFunction? tool = tools.Find(call.Name);
        using AgentTelemetry.ToolSpan span = telemetry.StartTool(tool?.Name, call);
        ToolOutcome outcome;
        try
        {
            outcome = await ExecuteAsync(call, tool, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            span.Fail(exception);
            throw;
        }

        span.End(outcome);
        return outcome;
    }

    private async ValueTask<ToolOutcome> ExecuteAsync(ModelToolCall call, AIFunction? tool, CancellationToken cancellationToken)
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

        if (tool is not PowerSharpToolFunction own)
        {
            return approval.AllowsUnknownEffect
                ? await CallExtraAsync(call, tool, cancellationToken).ConfigureAwait(false)
                : ToolOutcome.Failure(ToolError.Of(ToolError.ApprovalRefused) with { Found = HostApprovalHandler.Refusal });
        }

        if (own.Name == UndoName && await RefuseUndoAsync(call, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        ToolOutcome outcome = await own.CallAsync(call.Arguments, cancellationToken).ConfigureAwait(false);
        run.Observed.Observe(own, outcome);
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

    // An extra tool is code of the application. It may neither hold up the end of a run nor tell the model, by an exception, what only the operator may know.
    private async ValueTask<ToolOutcome> CallExtraAsync(ModelToolCall call, AIFunction tool, CancellationToken cancellationToken)
    {
        try
        {
            var arguments = new AIFunctionArguments(call.Arguments.ToDictionary(StringComparer.Ordinal));
            object? result = await Task.Run(() => tool.InvokeAsync(arguments, cancellationToken).AsTask(), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            return ToOutcome(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ToolFailureException failure)
        {
            return ToolOutcome.Failure(failure.Error);
        }
        catch (Exception exception)
        {
            // The ID of the call links what the model sees with what the operator gets.
            string id = run.Id + "/" + call.Id;
            options.Tools.UnexpectedError?.Invoke(exception, id);
            return ToolOutcome.Failure(new ToolError(PsaCodes.InternalError, "The tool failed unexpectedly.")
            {
                Hint = "Try another way, or report the correlation ID to the operator.",
                CorrelationId = id,
            });
        }
    }

    private ToolOutcome ToOutcome(object? result)
    {
        IReadOnlyList<AIContent> contents = result switch
        {
            AIContent one => [one],
            IEnumerable<AIContent> many => [.. many],
            _ => [],
        };
        DataContent[] images = [.. contents.OfType<DataContent>().Where(content => content.HasTopLevelMediaType("image"))];
        object? value = contents.Count == 0 ? result : string.Concat(contents.OfType<TextContent>().Select(content => content.Text));
        string json = ToolJson.ReadArguments([new KeyValuePair<string, object?>("result", value)], options.Limits.MaxModelAnswerBytes).GetRawText();
        return options.Tools.Tokens.Count(json) <= options.Tools.MaxResultTokens
            ? new ToolOutcome(json) { Images = images }
            : ToolOutcome.Failure(ToolError.Of(ToolError.LimitExceeded, "The result of the tool is larger than the host allows.") with { Hint = "Ask the tool for less." });
    }
}
