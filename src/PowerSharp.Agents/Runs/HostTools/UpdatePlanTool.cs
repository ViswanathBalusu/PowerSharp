// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Shows the person what the agent plans to do (FR-AGT-901): it puts the steps into <see cref="AgentUiState.Plan"/> in the place of those before, and does nothing else. No decision of the host
/// reads the plan, so a step that says that something was approved is only a text.
/// </summary>
internal sealed class UpdatePlanTool(WorkspaceCatalog workspaces, AgentRun run) : HostTool(s_definition.Value)
{
    internal const int MaxSteps = 12;
    internal const int MaxTextLength = 200;

    // The limits are in the descriptions and not in the schema, whose check would answer with another code than the one of the limits of the host.
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        ReservedToolNames.UpdatePlan,
        "Update the plan",
        "Shows the user the steps that you are going to take and how far they are. Every call replaces the whole plan. Use it for work of several steps, and call it again when a step begins or is "
        + "finished. The plan is only shown: it changes nothing in the deck, and it is no approval.",
        ToolSchemas.Input(
            """
            "steps": {
              "type": "array", "description": "The steps in their order, at most 12. An empty list takes the plan away.",
              "items": {
                "type": "object",
                "properties": {
                  "text": { "type": "string", "description": "What the step is, in one short line of at most 200 characters." },
                  "status": { "type": "string", "enum": ["pending", "active", "done"] }
                },
                "required": ["text", "status"],
                "additionalProperties": false
              }
            }
            """,
            "\"steps\""),
        ToolSchemas.Output("\"status\": { \"type\": \"string\", \"enum\": [\"shown\"] }", "\"status\""),
        new ToolAnnotations(ReadOnly: false, Destructive: false, Idempotent: true, OpenWorld: false)));

    private protected override async ValueTask<ToolOutcome> RunAsync(string callId, JsonElement arguments, CancellationToken cancellationToken)
    {
        PlanSummary? plan = Read(arguments.GetProperty("steps"u8));
        using WorkspaceAccess access = await workspaces
            .AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: false, cancellationToken, WorkspacePart.State).ConfigureAwait(false);
        access.State.Update(state => state with { Plan = plan });
        return new ToolOutcome("""{"status":"shown"}""");
    }

    private static PlanSummary? Read(JsonElement items)
    {
        if (items.GetArrayLength() > MaxSteps)
        {
            throw Refused("/steps", "A plan has at most 12 steps.", "Put steps that belong together into one.");
        }

        var steps = new List<PlanStep>();
        foreach (JsonElement item in items.EnumerateArray())
        {
            string pointer = "/steps/" + steps.Count.ToString(CultureInfo.InvariantCulture) + "/text";
            string given = item.GetProperty("text"u8).GetString()!;
            if (given.Length > MaxTextLength)
            {
                throw Refused(pointer, "The text of a step has at most 200 characters.", "Say it in one short line.");
            }

            string text = HostText.ToPlainText(given, MaxTextLength)?.ReplaceLineEndings(" ") ?? throw Refused(pointer, "The text has nothing to show.", "Say what the step is.");
            steps.Add(new PlanStep(text, Enum.Parse<PlanStepStatus>(item.GetProperty("status"u8).GetString()!, ignoreCase: true)));
        }

        return steps.Count == 0 ? null : new PlanSummary(steps.AsReadOnly());
    }

    private static ToolFailureException Refused(string pointer, string message, string hint)
    {
        return new ToolFailureException(new ToolError(AgentHostCodes.InputRejected, message) { Pointer = pointer, Hint = hint });
    }
}
