// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Localization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.AgentInterface.Operations.Localization;

/// <summary>
/// Writes the translations of an XLIFF document into the deck that it was exported from (<c>importXliff</c>, spec 40 section 12, FR-ENH-141); the same as
/// <see cref="XliffExtensions.ImportXliff"/>. A malformed document changes nothing and fails with <c>PSA4008</c>. A unit that cannot be applied leaves its text as it
/// is and is a warning.
/// </summary>
public sealed record ImportXliffOperation() : DeckOperation("importXliff")
{
    /// <summary>Gets the XLIFF 2.x document with its targets, as text.</summary>
    public required string Xliff { get; init; }

    /// <summary>Gets whether translated paragraphs get right-to-left direction when the target language asks for it, or <see langword="null"/> for yes.</summary>
    public bool? SetRtlDirection { get; init; }
}

/// <summary>The operations of localization.</summary>
internal sealed class LocalizationOperationModule : IOperationModule
{
    private LocalizationOperationModule()
    {
    }

    internal static LocalizationOperationModule Instance { get; } = new();

    public string Name => "PowerSharp.Localization";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ImportXliffOperation>(
            "importXliff", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, LocalizationOperationJsonContext.Default.ImportXliffOperation,
            static () => Schema("importXliff"), ImportXliffOperations.Validate, ImportXliffOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ImportXliffOperation))]
internal sealed partial class LocalizationOperationJsonContext : JsonSerializerContext;

/// <summary>What the schema of <c>importXliff</c> says beyond its types.</summary>
internal static class LocalizationSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ImportXliffOperation), null, "{ \"examples\": [ { \"op\": \"importXliff\", \"xliff\": \"<xliff xmlns='urn:oasis:names:tc:xliff:document:2.1' version='2.1' srcLang='en-US' trgLang='de-DE'>...</xliff>\" } ] }"),
            new(typeof(ImportXliffOperation), "xliff", """{ "minLength": 1, "description": "The whole document that exportXliff gave, with a target in each segment and trgLang on the root." }"""),
            new(typeof(ImportXliffOperation), "setRtlDirection", """{ "description": "Set right-to-left direction when the target language is written so; true when absent." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}

/// <summary>Validates and applies <c>importXliff</c>.</summary>
internal static class ImportXliffOperations
{
    // A result names this many units one by one; the counts cover all of them.
    internal const int MaxListedIssues = 50;

    public static void Validate(ImportXliffOperation operation, ValidationContext context)
    {
        try
        {
            _ = Plan(operation, context.Presentation, context.Scope);
        }
        catch (CorruptDocumentException exception)
        {
            context.Report("PSA4008", "/xliff", exception.Message);
        }
    }

    public static void Apply(ImportXliffOperation operation, ApplyContext context)
    {
        // Planned again: an earlier operation of the batch can have changed the deck.
        XliffImportPlan plan = Plan(operation, context.Presentation, context.Scope);
        var changed = new List<ElementRef>();
        var seen = new HashSet<ElementRef>();
        foreach (XliffPlannedEdit edit in plan.Edits)
        {
            if (edit.Node is { } node && ElementRef.TryOf(node, out ElementRef? reference) && seen.Add(reference))
            {
                context.ReportChanging(reference);
                changed.Add(reference);
            }
        }

        XliffImportResult result = plan.Apply(operation.SetRtlDirection ?? true);
        changed.ForEach(context.ReportChanged);

        for (int i = 0; i < Math.Min(result.Issues.Count, MaxListedIssues); i++)
        {
            XliffImportIssue issue = result.Issues[i];
            string? target = issue.Node is { } node && ElementRef.TryOf(node, out ElementRef? reference) ? reference.ToString() : null;
            context.ReportWarning("PSA4008", "/xliff", issue.Message, target);
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject
        {
            ["units"] = result.UnitCount,
            ["updated"] = result.UpdatedUnitCount,
            ["unchanged"] = result.UnchangedUnitCount,
            ["notApplied"] = result.Issues.Count,
        }));
    }

    // The diagnostics of reading go nowhere: the caller reports the exception with its own pointer.
    private static XliffImportPlan Plan(ImportXliffOperation operation, Presentation presentation, OperationScope outer)
    {
        using var scope = new OperationScope(ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), cancellation: outer.Cancellation);
        return scope.Run(running =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(operation.Xliff), writable: false);
            return XliffImporter.Plan(presentation, stream, XliffImportOptions.Default, running);
        });
    }
}
