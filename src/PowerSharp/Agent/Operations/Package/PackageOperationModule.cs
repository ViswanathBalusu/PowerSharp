// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.AgentInterface.Operations.Package;

/// <summary>The operations on what a presentation keeps of its file (spec 21 section 12.3).</summary>
internal sealed class PackageOperationModule : IOperationModule
{
    private PackageOperationModule()
    {
    }

    internal static PackageOperationModule Instance { get; } = new();

    public string Name => "PowerSharp.Package";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<RemovePreservedContentOperation>(
            "removePreservedContent", "Deck", OperationFlags.Destructive, PackageOperationJsonContext.Default.RemovePreservedContentOperation,
            static () => Schema("removePreservedContent"), RemovePreservedContentOperations.Validate, RemovePreservedContentOperations.Apply),
        new OperationDescriptor<SanitizeDocumentOperation>(
            "sanitizeDocument", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, PackageOperationJsonContext.Default.SanitizeDocumentOperation,
            static () => Schema("sanitizeDocument"), SanitizeDocumentOperations.Validate, SanitizeDocumentOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RemovePreservedContentOperation))]
[JsonSerializable(typeof(SanitizeDocumentOperation))]
internal sealed partial class PackageOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations on the file say beyond their types.</summary>
internal static class PackageSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new(
                "preservedScope",
                typeof(PreservedContentScopeJson),
                """
                {
                  "description": "The string deck, or refs; a ref stands for the node and everything under it.",
                  "anyOf": [
                    { "const": "deck" },
                    { "type": "array", "minItems": 1, "items": { "type": "string" } }
                  ]
                }
                """),
        ];

        SchemaConstraint[] constraints =
        [
            new(typeof(RemovePreservedContentOperation), null, """{ "examples": [ { "op": "removePreservedContent", "scope": "deck", "kinds": [ "extension", "part" ] } ] }"""),
            new(typeof(RemovePreservedContentOperation), "kinds", """{ "minItems": 1, "description": "extension, element, attribute, alternateContent or part." }"""),
            new(typeof(RemovePreservedContentOperation), "owners", """{ "description": "Namespace URIs or extension URIs; a part is matched by its relationship type." }"""),
            new(typeof(SanitizeDocumentOperation), null, """{ "examples": [ { "op": "sanitizeDocument", "categories": [ "comments", "speakerNotes", "personalDocumentProperties" ] } ] }"""),
            new(typeof(SanitizeDocumentOperation), "categories", $$"""{ "minItems": 1, "description": "What to remove: {{string.Join(", ", SanitizeDocumentOperations.Names)}}. inspectDocument and scanSecurity name the category of each finding." }"""),
            new(typeof(SanitizeDocumentOperation), "piiPatterns", """{ "description": "Regular expressions that piiRedaction redacts besides the built-in kinds; no backreferences or lookarounds." }"""),
            new(typeof(SanitizeDocumentOperation), "mask", """{ "minLength": 1, "maxLength": 64, "description": "The text for a redacted value; [redacted] when absent." }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }
}
