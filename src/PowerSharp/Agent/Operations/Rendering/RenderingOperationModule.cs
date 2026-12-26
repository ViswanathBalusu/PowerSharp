// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Rendering;

/// <summary>The operations on how pages are drawn (spec 24 section 12.2).</summary>
internal sealed class RenderingOperationModule : IOperationModule
{
    private RenderingOperationModule()
    {
    }

    internal static RenderingOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new RenderingOperationModule());

    public string Name => "PowerSharp.Rendering";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<SetBlackWhiteModeOperation>(
            "setBlackWhiteMode", "Rendering", OperationFlags.Idempotent, RenderingOperationJsonContext.Default.SetBlackWhiteModeOperation,
            static () => Schema("setBlackWhiteMode"), BlackWhiteModeOperations.Validate, BlackWhiteModeOperations.Apply),
        new OperationDescriptor<SetBackgroundGraphicsVisibleOperation>(
            "setBackgroundGraphicsVisible", "Rendering", OperationFlags.Idempotent, RenderingOperationJsonContext.Default.SetBackgroundGraphicsVisibleOperation,
            static () => Schema("setBackgroundGraphicsVisible"), BackgroundGraphicsOperations.Validate, BackgroundGraphicsOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SetBlackWhiteModeOperation))]
[JsonSerializable(typeof(SetBackgroundGraphicsVisibleOperation))]
internal sealed partial class RenderingOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of these operations say beyond their types.</summary>
internal static class RenderingSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(SetBlackWhiteModeOperation), null, """{ "examples": [ { "op": "setBlackWhiteMode", "targets": [ "slide:256/shape:2" ], "mode": "automatic" } ] }"""),
            new(typeof(SetBlackWhiteModeOperation), "targets", """{ "minItems": 1, "description": "Refs of shapes." }"""),
            new(typeof(SetBlackWhiteModeOperation), "mode", $$"""{ "enum": [ "{{string.Join("\", \"", BlackWhiteModeOperations.Names)}}", null ], "description": "How the shapes are drawn in grayscale and in black and white; null removes the mode." }"""),
            new(typeof(SetBackgroundGraphicsVisibleOperation), null, """{ "examples": [ { "op": "setBackgroundGraphicsVisible", "target": "slide:256", "visible": false } ] }"""),
            new(typeof(SetBackgroundGraphicsVisibleOperation), "target", """{ "description": "The ref of a slide or a layout." }"""),
            new(typeof(SetBackgroundGraphicsVisibleOperation), "visible", """{ "description": "Whether the graphics of the master, on a slide also those of the layout, are drawn." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
