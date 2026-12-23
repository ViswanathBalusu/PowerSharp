// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

// The JSON form of a result (FR-AIX-035, T38.11.08), published as schemas/agent/apply-result.schema.json.
public sealed partial class ApplyResult
{
    /// <summary>
    /// Writes the result as JSON, in the form of the published schema <c>apply-result</c>. The exceptions of errors and lint notes are objects
    /// of this process and are not written.
    /// </summary>
    /// <param name="registry">The registry of the engine that made the result; it writes the operations that lint findings suggest.</param>
    /// <returns>The JSON text; equal results give equal text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A lint finding suggests an operation that the registry does not know.</exception>
    public string ToJson(OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return ApplyResultJson.Write(this, registry);
    }

    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="registry">A registry that knows the operations that the lint findings of the result suggest.</param>
    /// <returns>A result equal to the written one, without exceptions.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not the JSON of a result.</exception>
    public static ApplyResult FromJson(string json, OperationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(registry);
        return ApplyResultJson.Read(json, registry);
    }
}

internal static class ApplyResultJson
{
    private static readonly ConditionalWeakTable<OperationRegistry, JsonTypeInfo<ApplyResultContract>> s_contracts = new();

    internal static string Write(ApplyResult result, OperationRegistry registry)
    {
        var operations = new OperationResultContract[result.Operations.Count];
        for (int i = 0; i < operations.Length; i++)
        {
            OperationResult o = result.Operations[i];
            var diagnostics = new OperationDiagnosticContract[o.Diagnostics.Count];
            for (int k = 0; k < diagnostics.Length; k++)
            {
                OperationDiagnostic d = o.Diagnostics[k];
                diagnostics[k] = new OperationDiagnosticContract
                {
                    Code = d.Code,
                    Severity = d.Severity,
                    Message = d.Message,
                    Ref = d.Ref,
                    JsonPointer = d.JsonPointer,
                    Expected = d.Expected,
                    Found = d.Found,
                    Hint = d.Hint,
                };
            }

            operations[i] = new OperationResultContract
            {
                Index = o.Index,
                Op = o.Op,
                Id = o.Id,
                Status = o.Status,
                Created = o.Created,
                Changed = o.Changed,
                Deleted = o.Deleted,
                Diagnostics = diagnostics,
                HasMoreDiagnostics = o.HasMoreDiagnostics,
                Data = o.Data,
            };
        }

        var errors = new OpErrorContract[result.Errors.Count];
        for (int i = 0; i < errors.Length; i++)
        {
            OpError e = result.Errors[i];
            errors[i] = new OpErrorContract
            {
                Code = e.Code,
                OperationIndex = e.OperationIndex,
                OperationId = e.OperationId,
                JsonPointer = e.JsonPointer,
                Message = e.Message,
                Target = e.Target,
                Expected = e.Expected,
                Found = e.Found,
                Hint = e.Hint,
                CorrelationId = e.CorrelationId,
            };
        }

        var contract = new ApplyResultContract
        {
            Status = result.Status,
            IsDryRun = result.IsDryRun,
            VersionBefore = result.VersionBefore,
            VersionAfter = result.VersionAfter,
            Operations = operations,
            Errors = errors,
            HasMoreErrors = result.HasMoreErrors,
            Lint = result.Lint is { } lint ? LintReportJson.From(lint, registry) : null,
            Diff = DiffOf(result.Diff),
            HasMoreDiff = result.HasMoreDiff,
        };
        return JsonSerializer.Serialize(contract, ContractFor(registry));
    }

    internal static ApplyResult Read(string json, OperationRegistry registry)
    {
        ApplyResultContract contract = Present(JsonSerializer.Deserialize(json, ContractFor(registry)));
        var operations = new List<OperationResult>();
        foreach (OperationResultContract item in Present(contract.Operations))
        {
            OperationResultContract o = Present(item);
            var diagnostics = new List<OperationDiagnostic>();
            foreach (OperationDiagnosticContract entry in Present(o.Diagnostics))
            {
                OperationDiagnosticContract d = Present(entry);
                diagnostics.Add(OperationDiagnostic.Restore(d.Code, d.Severity, d.Message, d.Ref, d.JsonPointer, Present(d.Expected), d.Found, d.Hint));
            }

            operations.Add(
                new OperationResult(
                    o.Index, Present(o.Op), o.Id, o.Status, Present(o.Created), Present(o.Changed), Present(o.Deleted), diagnostics, o.HasMoreDiagnostics, o.Data));
        }

        var errors = new List<OpError>();
        foreach (OpErrorContract item in Present(contract.Errors))
        {
            OpErrorContract e = Present(item);
            errors.Add(new OpError(e.Code, e.OperationIndex, e.OperationId, e.JsonPointer, e.Message, e.Target, Present(e.Expected), e.Found, e.Hint, e.CorrelationId));
        }

        return new ApplyResult(
            contract.Status,
            contract.IsDryRun,
            contract.VersionBefore,
            contract.VersionAfter,
            [.. operations],
            [.. errors],
            contract.HasMoreErrors,
            contract.Lint is { } lint ? ReadLint(lint) : null,
            ReadDiff(contract.Diff),
            contract.HasMoreDiff);
    }

    private static DeckViewChangeContract[]? DiffOf(IReadOnlyList<DeckViewChange> diff)
    {
        if (diff.Count == 0)
        {
            return null;
        }

        var items = new DeckViewChangeContract[diff.Count];
        for (int i = 0; i < items.Length; i++)
        {
            items[i] = new DeckViewChangeContract { Ref = diff[i].Ref, Before = diff[i].Before, After = diff[i].After };
        }

        return items;
    }

    private static DeckViewChange[] ReadDiff(IReadOnlyList<DeckViewChangeContract>? diff)
    {
        var changes = new DeckViewChange[diff?.Count ?? 0];
        for (int i = 0; i < changes.Length; i++)
        {
            DeckViewChangeContract entry = Present(diff![i]);
            changes[i] = new DeckViewChange(Present(entry.Ref), entry.Before, entry.After);
        }

        return changes;
    }

    private static LintReport ReadLint(LintReportJson lint)
    {
        var findings = new List<LintFinding>();
        foreach (LintFindingJson item in Present(lint.Findings))
        {
            LintFindingJson f = Present(item);
            findings.Add(
                new LintFinding(
                    f.RuleId, f.Severity, f.Ref, f.Message, [.. Present(f.Values).Values], Present(f.Thresholds).Values, [.. Present(f.SuggestedOps)]));
        }

        var notes = new List<LintNote>();
        foreach (LintNoteJson item in Present(lint.Notes))
        {
            LintNoteJson n = Present(item);
            notes.Add(new LintNote(n.Kind, n.RuleId, n.Ref, n.Message));
        }

        return new LintReport(lint.Version, lint.Layout == "available", [.. findings], [.. notes]);
    }

    private static T Present<T>(T? value)
        where T : class
    {
        return value ?? throw new JsonException("A member of the apply result that is not nullable is null.");
    }

    private static JsonTypeInfo<ApplyResultContract> ContractFor(OperationRegistry registry)
    {
        return s_contracts.GetValue(registry, static key =>
        {
            // As for lint reports: the registry names the operations, and the contracts of the result come after its own.
            var options = new JsonSerializerOptions(key.SerializerOptions)
            {
                Encoder = DeckViewJsonContext.Encoder,
                TypeInfoResolver = JsonTypeInfoResolver.Combine(key.SerializerOptions.TypeInfoResolver!, ApplyResultJsonContext.Default, LintJsonContext.Default),
            };
            options.MakeReadOnly();
            return (JsonTypeInfo<ApplyResultContract>)options.GetTypeInfo(typeof(ApplyResultContract));
        });
    }
}

internal sealed class ApplyStatusConverter() : JsonStringEnumConverter<ApplyStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class OperationStatusConverter() : JsonStringEnumConverter<OperationStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ApplyResultContract
{
    [JsonConverter(typeof(ApplyStatusConverter))]
    public required ApplyStatus Status { get; init; }

    public required bool IsDryRun { get; init; }

    public required long VersionBefore { get; init; }

    public required long VersionAfter { get; init; }

    public required IReadOnlyList<OperationResultContract> Operations { get; init; }

    public required IReadOnlyList<OpErrorContract> Errors { get; init; }

    public required bool HasMoreErrors { get; init; }

    public LintReportJson? Lint { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DeckViewChangeContract>? Diff { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasMoreDiff { get; init; }
}

internal sealed class DeckViewChangeContract
{
    public required ElementRef Ref { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Before { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? After { get; init; }
}

internal sealed class OperationResultContract
{
    public required int Index { get; init; }

    public required string Op { get; init; }

    public string? Id { get; init; }

    [JsonConverter(typeof(OperationStatusConverter))]
    public required OperationStatus Status { get; init; }

    public required IReadOnlyList<ElementRef> Created { get; init; }

    public required IReadOnlyList<ElementRef> Changed { get; init; }

    public required IReadOnlyList<ElementRef> Deleted { get; init; }

    public required IReadOnlyList<OperationDiagnosticContract> Diagnostics { get; init; }

    public required bool HasMoreDiagnostics { get; init; }

    public System.Text.Json.JsonElement? Data { get; init; }
}

internal sealed class OperationDiagnosticContract
{
    public required string Code { get; init; }

    [JsonConverter(typeof(LintJsonContext.SeverityConverter))]
    public required DiagnosticSeverity Severity { get; init; }

    public required string Message { get; init; }

    public string? Ref { get; init; }

    public string? JsonPointer { get; init; }

    public required IReadOnlyList<string> Expected { get; init; }

    public string? Found { get; init; }

    public string? Hint { get; init; }
}

internal sealed class OpErrorContract
{
    public required string Code { get; init; }

    public int? OperationIndex { get; init; }

    public string? OperationId { get; init; }

    public required string JsonPointer { get; init; }

    public required string Message { get; init; }

    public string? Target { get; init; }

    public required IReadOnlyList<string> Expected { get; init; }

    public string? Found { get; init; }

    public string? Hint { get; init; }

    public string? CorrelationId { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ApplyResultContract))]
internal sealed partial class ApplyResultJsonContext : JsonSerializerContext;
