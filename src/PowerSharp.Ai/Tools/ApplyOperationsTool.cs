// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>
/// <c>apply_operations</c>: the operations engine (spec 38 section 6). The arguments are the request of the engine with the deck next to it, so
/// <see cref="RequestReader"/> reads and checks them; there is no second description of an operation here.
/// </summary>
internal sealed class ApplyOperationsTool(ToolsetOptions options) : PowerSharpToolFunction(DefinitionFor(options.Session!.Options.Operations), options)
{
    private static readonly ToolDefinition s_core = Define(OperationRegistry.Core);

    /// <summary>The lists of a result that give way to the budget: the differences first, the errors last.</summary>
    private static readonly TrimmableList[] s_lists =
    [
        TrimmableList.Of("diff", "ref"), TrimmableList.Of("lint.notes", "ref"), TrimmableList.Of("lint.findings", "ref"), TrimmableList.Operations, TrimmableList.Plain("errors"),
    ];

    private protected override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        (string? text, ReadOnlyMemory<byte> envelope) = Split(arguments);
        DeckHandle deck = ResolveDeck(text);
        OperationRegistry registry = Session.Options.Operations;
        RequestReadResult read = RequestReader.Read(envelope, registry, Options.RequestLimits);
        if (!read.Succeeded)
        {
            // The engine turns the same errors into its result, with the version of the deck and every error at its place.
            ApplyResult rejected = await Session.UseAsync(
                deck, open => open.Engine.ApplyJson(open.Presentation, envelope, Options.RequestLimits), cancellationToken).ConfigureAwait(false);
            return Outcome(deck, rejected, registry);
        }

        ApplyRequest request = read.Request;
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

    private static ToolDefinition DefinitionFor(OperationRegistry registry)
    {
        return ReferenceEquals(registry, OperationRegistry.Core) ? s_core : Define(registry);
    }

    private static ToolDefinition Define(OperationRegistry registry)
    {
        // The full schema of all operations is far larger than what a model can read with every request, so op lists the names and get_schema has the rest.
        string names = string.Join(',', registry.Operations.Select(static operation => "\"" + operation.Name + "\""));
        return new ToolDefinition(
            "apply_operations",
            "Apply operations",
            "Changes a deck with a batch of operations, all or none. get_schema with operations/<name> has the members of an operation. Set dryRun to check first. Example: {\"ops\":[{\"op\":\"setText\",\"target\":\"slide:256/shape:2\",\"text\":\"New title\"}]}",
            ToolSchemas.Input(
                $$"""
                {{ToolSchemas.DeckProperty}},
                "ops": {
                  "type": "array",
                  "description": "The operations, applied in order.",
                  "items": {
                    "type": "object",
                    "properties": { "op": { "type": "string", "enum": [{{names}}], "description": "The operation. Its other members are in the schema operations/<op>." } },
                    "required": ["op"],
                    "additionalProperties": true
                  }
                },
                "ifMatchVersion": { "type": "integer", "minimum": 0, "description": "Apply only when the deck still has this version, as a read returned it." },
                "atomic": { "type": "boolean", "default": true, "description": "Whether one failure takes the whole batch back." },
                "dryRun": { "type": "boolean", "default": false, "description": "Whether to check and report without changing the deck." },
                "returnDiff": { "type": "boolean", "default": true, "description": "Whether the result shows the changed elements before and after." },
                "lint": { "type": "boolean", "default": true, "description": "Whether the result has the lint findings of the changed slides." }
                """,
                "\"ops\""),
            ToolSchemas.Published("apply-result"),
            new ToolAnnotations(ReadOnly: false, Destructive: true, Idempotent: false, OpenWorld: false));
    }

    // Takes the deck out of the arguments; what is left is the request.
    private static (string? Deck, ReadOnlyMemory<byte> Envelope) Split(JsonElement arguments)
    {
        string? deck = null;
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (JsonProperty member in arguments.EnumerateObject())
            {
                if (!member.NameEquals("deck"))
                {
                    member.WriteTo(writer);
                }
                else if (member.Value.ValueKind == JsonValueKind.String)
                {
                    deck = member.Value.GetString();
                }
                else
                {
                    throw new ToolFailureException(ToolError.Argument("/deck", "The deck is given by its handle, a string."));
                }
            }

            writer.WriteEndObject();
        }

        return (deck, buffer.WrittenMemory);
    }

    private ToolOutcome Outcome(DeckHandle deck, ApplyResult result, OperationRegistry registry)
    {
        string json = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(result.ToJson(registry), s_lists);
        return new ToolOutcome(json) { Deck = deck, IsError = result.Status == ApplyStatus.Rejected, ErrorCode = result.Errors.Count == 0 ? null : result.Errors[0].Code };
    }
}
