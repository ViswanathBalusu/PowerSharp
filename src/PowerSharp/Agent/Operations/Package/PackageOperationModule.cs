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
internal sealed partial class PackageOperationJsonContext : JsonSerializerContext;

/// <summary>What the schema of <c>removePreservedContent</c> says beyond its types.</summary>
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
        ];

        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }
}
