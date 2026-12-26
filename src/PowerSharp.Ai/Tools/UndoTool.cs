// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary><c>undo</c>: takes the newest changes of a deck back. It is destructive, because it can take back what a person did.</summary>
internal sealed class UndoTool(ToolsetOptions options) : Tool<UndoArguments>(s_definition.Value, options, ToolJsonContext.Default.UndoArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "undo",
        "Undo",
        "Takes the newest changes of a deck back, one batch per step. Example: {\"steps\":1}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "steps": { "type": "integer", "minimum": 1, "maximum": 100, "default": 1, "description": "How many changes to take back." },
            "dryRun": { "type": "boolean", "default": false, "description": "Whether to list the changes without taking them back." }
            """),
        ToolSchemas.Output(
            """
            "isDryRun": { "type": "boolean", "description": "Whether the deck stayed as it was." },
            "versionBefore": { "type": "integer", "description": "The version of the deck before." },
            "versionAfter": { "type": "integer", "description": "The version of the deck after; it grows with an undo too." },
            "undone": {
              "type": "array",
              "description": "The changes, newest first. There are fewer than steps when the history has no more.",
              "items": {
                "type": "object",
                "properties": { "id": { "type": "integer" }, "label": { "type": "string" }, "changes": { "type": "integer", "description": "How many single changes it holds." } },
                "required": ["id", "changes"]
              }
            },
            "remaining": { "type": "integer", "description": "How many changes can still be taken back." }
            """,
            "\"isDryRun\",\"versionBefore\",\"versionAfter\",\"undone\",\"remaining\""),
        new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: false)));

    private protected override async ValueTask<ToolOutcome> RunAsync(UndoArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        DeckHandle deck = ResolveDeck(arguments.Deck);
        (ChangeSet[] planned, long version, int total) = await Session.UseAsync(
            deck,
            open => (Newest(open.History.ChangeSets, arguments.Steps), open.Presentation.Version, open.History.ChangeSets.Count),
            cancellationToken).ConfigureAwait(false);
        if (planned.FirstOrDefault(static set => !set.IsReversible) is { } blocked)
        {
            throw new ToolFailureException(ToolError.Of(PsaCodes.ValueOutOfRange, "Change " + MessageText.Invariant(blocked.Id) + " cannot be taken back.") with
            {
                Pointer = "/steps",
                Hint = "Change the deck with apply_operations instead.",
            });
        }

        if (arguments.DryRun || planned.Length == 0)
        {
            return Outcome(deck, planned, version, version, total, arguments.DryRun);
        }

        ApprovalDecision decision = await RequireApprovalAsync(
            new ApprovalRequest
            {
                Tool = Name,
                Summary = "Take back the newest " + MessageText.Invariant(planned.Length) + (planned.Length == 1 ? " change" : " changes") + " of the deck.",
                Deck = deck,
                DeckVersion = version,
                Arguments = json,
            },
            cancellationToken).ConfigureAwait(false);
        (List<ChangeSet>? undone, long before, long after) = await Session.ReplayAsync(
            deck, isUndo: true, planned.Length, decision.DeckVersion ?? version, Options.Origin, cancellationToken).ConfigureAwait(false);
        if (undone is null)
        {
            throw new ToolFailureException(ToolError.Of(PsaCodes.StaleRead) with
            {
                Expected = [MessageText.Invariant(version)],
                Found = MessageText.Invariant(before),
                Hint = "The deck changed in the meantime. Look at it again before you undo.",
            });
        }

        return Outcome(deck, undone, before, after, total - undone.Count, isDryRun: false);
    }

    private static ChangeSet[] Newest(IReadOnlyList<ChangeSet> sets, int count)
    {
        return [.. sets.Skip(Math.Max(0, sets.Count - count)).Reverse()];
    }

    private ToolOutcome Outcome(DeckHandle deck, IReadOnlyList<ChangeSet> undone, long before, long after, int remaining, bool isDryRun)
    {
        string json = ToolJson.Write(writer =>
        {
            writer.WriteBoolean("isDryRun", isDryRun);
            writer.WriteNumber("versionBefore", before);
            writer.WriteNumber("versionAfter", after);
            writer.WriteStartArray("undone");
            foreach (ChangeSet set in undone)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", set.Id);
                ToolJson.WriteOptional(writer, "label", set.Label);
                writer.WriteNumber("changes", set.ChangeCount);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteNumber("remaining", remaining);
        });
        return new ToolOutcome(new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(json, TrimmableList.Plain("undone"))) { Deck = deck };
    }
}
