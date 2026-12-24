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

/// <summary>
/// A tool of the application in a run (FR-AGT-110). It may neither hold up the end of a run nor tell the model, by an exception, what only the operator may know. What it does is
/// not known to the host, so it needs an approval unless it only reads or the application vouches for it.
/// </summary>
internal sealed class ExtraToolAdapter(AgentHostOptions options, AgentRun run, AIFunction tool)
{
    /// <summary>The name of the additional property of a function that says that it changes nothing, as in an MCP tool annotation.</summary>
    internal const string ReadOnlyHint = "readOnlyHint";

    /// <summary>Gets whether the application says that the tool changes nothing.</summary>
    internal bool IsReadOnly { get; } = tool.AdditionalProperties.TryGetValue(ReadOnlyHint, out object? hint)
        && hint is true or JsonElement { ValueKind: JsonValueKind.True };

    /// <summary>Gets whether the application lets the tool be called without an approval.</summary>
    internal bool IsTrusted { get; } = options.TrustedTools.Contains(tool.Name, StringComparer.Ordinal);

    /// <summary>Makes the question whether the tool may be called.</summary>
    internal Question Ask(ModelToolCall call, long version, string? explanation)
    {
        var arguments = JsonElement.Parse(call.Json);
        string summary = "Calls the tool " + tool.Name + " of the application. PowerSharp cannot tell what it does; look at the arguments.";
        var payload = new ApprovalPayload(tool.Name, summary, [], version, ApprovalDigest.Compute(arguments, version)) { Arguments = arguments, Explanation = explanation };
        return new Question(InteractionKind.Approval, "Call this tool?", summary, ResponseSchemas.Approval, payload);
    }

    internal async ValueTask<ToolOutcome> CallAsync(ModelToolCall call, CancellationToken cancellationToken)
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
