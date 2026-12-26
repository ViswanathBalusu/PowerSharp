// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Accessibility;

/// <summary>The operations that repair what keeps people with disabilities from reading a deck (spec 40 section 4.12). None of them guesses: what they leave alone is in the result with the reason.</summary>
internal sealed class AccessibilityOperationModule : IOperationModule
{
    private AccessibilityOperationModule()
    {
    }

    internal static AccessibilityOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new AccessibilityOperationModule());

    public string Name => "PowerSharp.Accessibility";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<FixReadingOrderOperation>(
            "fixReadingOrder", "Accessibility", OperationFlags.None, AccessibilityOperationJsonContext.Default.FixReadingOrderOperation,
            static () => Schema("fixReadingOrder"), FixReadingOrderOperations.Validate, FixReadingOrderOperations.Apply),
        new OperationDescriptor<FixTableHeadersOperation>(
            "fixTableHeaders", "Accessibility", OperationFlags.Idempotent, AccessibilityOperationJsonContext.Default.FixTableHeadersOperation,
            static () => Schema("fixTableHeaders"), FixTableHeadersOperations.Validate, FixTableHeadersOperations.Apply),
        new OperationDescriptor<FixContrastOperation>(
            "fixContrast", "Accessibility", OperationFlags.Idempotent, AccessibilityOperationJsonContext.Default.FixContrastOperation,
            static () => Schema("fixContrast"), FixContrastOperations.Validate, FixContrastOperations.Apply),
        new OperationDescriptor<FixAltTextOperation>(
            "fixAltText", "Accessibility", OperationFlags.Idempotent, AccessibilityOperationJsonContext.Default.FixAltTextOperation,
            static () => Schema("fixAltText"), FixAltTextOperations.Validate, FixAltTextOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(FixReadingOrderOperation))]
[JsonSerializable(typeof(FixTableHeadersOperation))]
[JsonSerializable(typeof(FixContrastOperation))]
[JsonSerializable(typeof(FixAltTextOperation))]
internal sealed partial class AccessibilityOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of these operations say beyond their types.</summary>
internal static class AccessibilitySchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(FixReadingOrderOperation), null, """{ "examples": [ { "op": "fixReadingOrder" }, { "op": "fixReadingOrder", "targets": [ "slide:257" ] } ] }"""),
            new(typeof(FixReadingOrderOperation), "targets", """{ "minItems": 1, "description": "Refs of slides, which get the visual order completely. When absent, the slides that PSL3811 reports." }"""),
            new(typeof(FixTableHeadersOperation), null, """{ "examples": [ { "op": "fixTableHeaders" }, { "op": "fixTableHeaders", "targets": [ "slide:257/shape:4" ] } ] }"""),
            new(typeof(FixTableHeadersOperation), "targets", """{ "minItems": 1, "description": "Refs of slides, groups or tables; every table of the slides when absent." }"""),
            new(typeof(FixContrastOperation), null, """{ "examples": [ { "op": "fixContrast" }, { "op": "fixContrast", "targets": [ "slide:257" ], "apply": true } ] }"""),
            new(typeof(FixContrastOperation), "targets", """{ "minItems": 1, "description": "Refs of slides or of elements on slides; every slide when absent." }"""),
            new(typeof(FixContrastOperation), "apply", """{ "description": "true gives the text the proposed colors; when false or absent the result only has the proposals." }"""),
            new(typeof(FixAltTextOperation), null, """{ "examples": [ { "op": "fixAltText" }, { "op": "fixAltText", "targets": [ "slide:257" ] } ] }"""),
            new(typeof(FixAltTextOperation), "targets", """{ "minItems": 1, "description": "Refs of slides or of shapes on slides; every slide when absent." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}

/// <summary>The optional targets that these operations share.</summary>
internal static class AccessibilityTargets
{
    /// <summary>The entries of a list in a result; the counts are always of all.</summary>
    internal const int MaxListed = 200;

    internal static void Validate<TNode>(IReadOnlyList<string>? targets, ValidationContext context, string pointer = "/targets")
        where TNode : class
    {
        if (targets is null)
        {
            return;
        }

        if (targets.Count == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "A list of targets names at least one ref; omit " + pointer[1..] + " to go through every slide.", null, ["1 or more refs"], "0", "Omit " + pointer[1..] + " or give refs.");
        }

        for (int i = 0; i < targets.Count; i++)
        {
            _ = context.TryResolveTarget(targets[i], pointer + "/" + i.ToString(CultureInfo.InvariantCulture), out TNode? _);
        }
    }

    // What the targets cover, or null for everything.
    internal static RefScopeSet? Scope(IReadOnlyList<string>? targets, ApplyContext context)
    {
        return targets is null ? null : new RefScopeSet(context.Presentation, [.. targets.Select(target => ElementRef.Of(context.ResolveReference<ModelNode>(target)))]);
    }

    internal static bool Covers(this RefScopeSet? scope, ElementRef reference)
    {
        return scope is null || scope.Contains(reference);
    }

    // The slides with something that the targets cover.
    internal static IEnumerable<(Slide Slide, ElementRef Ref)> Slides(RefScopeSet? scope, ApplyContext context)
    {
        foreach (Slide slide in context.Presentation.Slides)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            if (ElementRef.TryOf(slide, out ElementRef? reference) && (scope is null || scope.Touches(reference)))
            {
                yield return (slide, reference);
            }
        }
    }

    // Adds an entry while the list is short enough.
    internal static void List(JsonArray list, JsonObject entry)
    {
        if (list.Count < MaxListed)
        {
            list.Add((JsonNode)entry);
        }
    }
}
