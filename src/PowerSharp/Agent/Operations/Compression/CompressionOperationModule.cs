// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Compression;

/// <summary>The operations that make a deck smaller as a whole (spec 34 section 12.2). Those on one kind of content are with it: <c>compressImages</c> and <c>compressEmbeddedFonts</c>.</summary>
internal sealed class CompressionOperationModule : IOperationModule
{
    private CompressionOperationModule()
    {
    }

    internal static CompressionOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new CompressionOperationModule());

    public string Name => "PowerSharp.Compression";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<RemoveUnusedMediaOperation>(
            "removeUnusedMedia", "Media", OperationFlags.Destructive | OperationFlags.Idempotent, CompressionOperationJsonContext.Default.RemoveUnusedMediaOperation,
            static () => Schema("removeUnusedMedia"), CompressionOperations.Validate, CompressionOperations.Apply),
        new OperationDescriptor<CompressPresentationOperation>(
            "compressPresentation", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, CompressionOperationJsonContext.Default.CompressPresentationOperation,
            static () => Schema("compressPresentation"), CompressionOperations.Validate, CompressionOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RemoveUnusedMediaOperation))]
[JsonSerializable(typeof(CompressPresentationOperation))]
internal sealed partial class CompressionOperationJsonContext : JsonSerializerContext;

internal static class CompressionSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(RemoveUnusedMediaOperation), null, """{ "examples": [ { "op": "removeUnusedMedia" } ] }"""),
            new(typeof(CompressPresentationOperation), null, """{ "examples": [ { "op": "compressPresentation", "images": { "targetPpi": 150 }, "removeUnusedMasters": false } ] }"""),
            new(typeof(CompressPresentationOperation), "compressImages", """{ "description": "Whether pictures get the resolution of images; true when left out." }"""),
            new(typeof(CompressPresentationOperation), "subsetFonts", """{ "description": "Whether embedded fonts keep only the characters in use; true when left out." }"""),
            new(typeof(CompressPresentationOperation), "removeUnusedMasters", """{ "description": "Whether masters go that no slide uses and that are not preserved; true when left out." }"""),
            new(typeof(CompressPresentationOperation), "removeUnusedLayouts", """{ "description": "Whether layouts go that no slide uses and that are not preserved; true when left out." }"""),
            new(typeof(CompressPresentationOperation), "removeUnusedMedia", """{ "description": "Whether images, sounds and videos go that nothing uses; true when left out." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
