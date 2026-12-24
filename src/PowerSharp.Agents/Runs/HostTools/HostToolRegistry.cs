// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// A tool that exists only inside a run (spec 41 section 12). It is a declaration and no function: neither a chat client nor <see cref="PowerSharpTools"/> nor the MCP server can
/// call it, only the dispatcher of the run.
/// </summary>
internal abstract class HostTool(ToolDefinition definition) : AIFunctionDeclaration
{
    public sealed override string Name => definition.Name;

    public sealed override string Description => definition.Description;

    public sealed override JsonElement JsonSchema => definition.InputSchema;

    public sealed override JsonElement? ReturnJsonSchema => definition.OutputSchema;

    /// <summary>Gets what the tool does to the world.</summary>
    internal ToolAnnotations Annotations => definition.Annotations;

    /// <summary>Calls the tool. Everything but a cancellation and the end of the run becomes an outcome.</summary>
    internal async ValueTask<ToolOutcome> CallAsync(ModelToolCall call, CancellationToken cancellationToken)
    {
        var arguments = JsonElement.Parse(call.Json);
        if (definition.Validator.Validate(arguments) is { IsValid: false } result)
        {
            return ToolOutcome.Failure(new ToolError(result.Violations[0].Code, result.Violations[0].Message)
            {
                Pointer = result.Violations[0].InstancePointer,
                Expected = result.Violations[0].Expected,
                Found = result.Violations[0].Found,
                Hint = result.Violations[0].Hint,
            });
        }

        try
        {
            return await RunAsync(call.Id, arguments, cancellationToken).ConfigureAwait(false);
        }
        catch (ToolFailureException failure)
        {
            return ToolOutcome.Failure(failure.Error);
        }
    }

    private protected abstract ValueTask<ToolOutcome> RunAsync(string callId, JsonElement arguments, CancellationToken cancellationToken);
}

/// <summary>Makes the host tools of a run. Their names are those of <see cref="ReservedToolNames"/> (FR-AGT-904).</summary>
internal static class HostToolRegistry
{
    internal static IReadOnlyList<HostTool> Create(InteractionGate gate)
    {
        return [new AskUserTool(gate)];
    }
}
