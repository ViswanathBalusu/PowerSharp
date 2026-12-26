// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Applies an operation log to the deck again (<c>replayOperationLog</c>, spec 40 section 12, FR-ENH-262), as <see cref="OperationLogReplayer.Replay"/> does. It is one operation of a
/// batch: without <see cref="AllowRebase"/> the whole log applies or nothing of it, the version of the deck increases once, and one undo takes all of it back.
/// </summary>
public sealed record ReplayOperationLogOperation() : DeckOperation("replayOperationLog")
{
    /// <summary>Gets the log as JSON Lines, as <c>exportOperationLog</c> gives it.</summary>
    public required string Log { get; init; }

    /// <summary>
    /// Gets whether the entries apply to a deck at another version, or <see langword="null"/> for no. Then an entry that fails is a warning, and the entries after it still apply.
    /// </summary>
    public bool? AllowRebase { get; init; }
}

/// <summary>The operations of the operation log.</summary>
internal sealed class OperationLogOperationModule : IOperationModule
{
    private OperationLogOperationModule()
    {
    }

    internal static OperationLogOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new OperationLogOperationModule());

    public string Name => "PowerSharp.OperationLog";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ReplayOperationLogOperation>(
            "replayOperationLog", "Deck", OperationFlags.Destructive, OperationLogOperationJsonContext.Default.ReplayOperationLogOperation,
            static () => Schema("replayOperationLog"), ReplayOperationLogOperations.Validate, ReplayOperationLogOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ReplayOperationLogOperation))]
internal sealed partial class OperationLogOperationJsonContext : JsonSerializerContext;

/// <summary>What the schema of <c>replayOperationLog</c> says beyond its types.</summary>
internal static class OperationLogSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ReplayOperationLogOperation), null, """{ "examples": [ { "op": "replayOperationLog", "log": "{\"sequence\":1,\"timestamp\":\"2026-12-11T09:30:15Z\",\"versionBefore\":4,\"versionAfter\":5,\"operations\":[{\"op\":\"setName\",\"target\":\"slide:256/shape:2\",\"name\":\"Title\"}]}\n", "allowRebase": true } ] }"""),
            new(typeof(ReplayOperationLogOperation), "log", """{ "minLength": 1, "description": "The JSON Lines that exportOperationLog gave, one entry on each line. The first entry has to start at the version of the deck." }"""),
            new(typeof(ReplayOperationLogOperation), "allowRebase", """{ "description": "Apply the entries to a deck at another version too, guarded only by their expectText and expectValue; an entry that fails is skipped with a warning. False when absent." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}

/// <summary>Validates and applies <c>replayOperationLog</c>.</summary>
internal static class ReplayOperationLogOperations
{
    public static void Validate(ReplayOperationLogOperation operation, ValidationContext context)
    {
        IReadOnlyList<OperationLogEntry> entries;
        try
        {
            entries = OperationLogJsonl.Parse(operation.Log);
        }
        catch (PowerSharpException exception)
        {
            context.Report(PsaCodes.SchemaViolation, "/log", exception.Message);
            return;
        }

        if (operation.AllowRebase == true || entries.Count == 0)
        {
            return;
        }

        // An earlier operation of the batch moved the deck away from the version that the log can start at.
        BatchInfo? batch = context.Batch;
        long version = batch?.VersionBefore ?? context.Presentation.Version;
        if (batch is { IsUntouched: false })
        {
            context.Report(
                OperationLogReplayer.VersionMismatch, "/log", "An operation before this one changed the deck, so it is not at the version of the log any more.", null,
                [entries[0].VersionBefore.ToString(CultureInfo.InvariantCulture)], null, "Send replayOperationLog as the first operation of a batch, or set allowRebase.");
        }
        else if (OperationLogReplayer.FindGap([.. entries], version) is { } gap)
        {
            OpError error = gap.Conflict.Errors[0];
            context.Report(error.Code, error.JsonPointer, error.Message, null, error.Expected, error.Found, "Replay the log on the deck that it was recorded on, or set allowRebase to rely on the guards of the operations.");
        }
    }

    public static void Apply(ReplayOperationLogOperation operation, ApplyContext context)
    {
        IReadOnlyList<OperationLogEntry> entries = OperationLogJsonl.Parse(operation.Log);
        OperationRegistry registry = context.Batch?.Registry ?? OperationRegistry.Core;
        var nested = new NestedBatch(context, registry);
        var conflicts = new JsonArray();
        for (int i = 0; i < entries.Count; i++)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            OperationLogEntry entry = entries[i];
            string pointer = "/log/" + i.ToString(CultureInfo.InvariantCulture);
            string name = "Entry " + entry.Sequence.ToString(CultureInfo.InvariantCulture);
            IReadOnlyList<OpError> errors = OperationLogReplayer.ReadOperations(entry, registry, null, out IReadOnlyList<DeckOperation> operations);
            errors = errors.Count > 0
                ? [.. errors.Select(error => new OpError(error.Code, null, null, pointer + error.JsonPointer, error.Message, error.Target, error.Expected, error.Found, error.Hint))]
                : nested.TryApply(operations, pointer, name);
            if (errors.Count == 0)
            {
                continue;
            }

            if (operation.AllowRebase != true)
            {
                throw new NestedOperationException(errors);
            }

            OpError first = errors[0];
            conflicts.Add((JsonNode)entry.Sequence);
            context.ReportWarning(first.Code, first.JsonPointer, name + " was not applied. " + first.Message, first.Target, first.Expected, first.Found, first.Hint);
        }

        nested.Report();
        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject
        {
            ["entries"] = entries.Count,
            ["applied"] = entries.Count - conflicts.Count,
            ["conflicts"] = conflicts,
        }));
    }
}
