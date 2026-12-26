// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Package;

/// <summary>The operations on what a presentation keeps of its file (spec 21 section 12.3) and on what a file of another format would keep of it (spec 22 section 12.2).</summary>
internal sealed class PackageOperationModule : IOperationModule
{
    private PackageOperationModule()
    {
    }

    internal static PackageOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new PackageOperationModule());

    public string Name => "PowerSharp.Package";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<RemovePreservedContentOperation>(
            "removePreservedContent", "Deck", OperationFlags.Destructive, PackageOperationJsonContext.Default.RemovePreservedContentOperation,
            static () => Schema("removePreservedContent"), RemovePreservedContentOperations.Validate, RemovePreservedContentOperations.Apply),
        new OperationDescriptor<SanitizeDocumentOperation>(
            "sanitizeDocument", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, PackageOperationJsonContext.Default.SanitizeDocumentOperation,
            static () => Schema("sanitizeDocument"), SanitizeDocumentOperations.Validate, SanitizeDocumentOperations.Apply),
        new OperationDescriptor<PreviewConversionOperation>(
            "previewConversion", "Deck", OperationFlags.ReadOnly | OperationFlags.Idempotent, PackageOperationJsonContext.Default.PreviewConversionOperation,
            static () => Schema("previewConversion"), PreviewConversionOperations.Validate, PreviewConversionOperations.Apply),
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
[JsonSerializable(typeof(PreviewConversionOperation))]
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
            new(typeof(PreviewConversionOperation), null, """{ "examples": [ { "op": "previewConversion", "format": "ppt", "options": { "lossPolicy": "dropAndReport" } } ] }"""),
            new(typeof(PreviewConversionOperation), "format", """{ "description": "ppt, pps, pot, odp, otp or fodp. The data of the result is the conversion report: what a save in the format would lose or approximate, with refs." }"""),
            new(typeof(PreviewConversionOperation), "options", """{ "description": "Options of a save to ppt, pps or pot." }"""),
            new(typeof(PreviewConversionOperation), "odpSaveOptions", """{ "description": "Options of a save to odp, otp or fodp." }"""),
            new(typeof(PreviewConversionOptions), "rootStorageClassId", """{ "description": "A GUID." }"""),
            new(typeof(PreviewConversionOptions), "lossPolicy", """{ "description": "approximateAndReport (default), dropAndReport or fail. The OpenDocument formats take only this option; their others are in odpSaveOptions." }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }
}
