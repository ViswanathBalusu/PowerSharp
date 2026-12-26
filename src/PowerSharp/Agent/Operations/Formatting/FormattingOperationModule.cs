// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>The operations that change the formatting of shapes and pages (spec 10 section 12.4).</summary>
internal sealed class FormattingOperationModule : IOperationModule
{
    private FormattingOperationModule()
    {
    }

    internal static FormattingOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new FormattingOperationModule());

    public string Name => "PowerSharp.Formatting";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<SetFillOperation>(
            "setFill", "Formatting", OperationFlags.Idempotent, FormattingOperationJsonContext.Default.SetFillOperation,
            static () => Schema("setFill"), SetFillOperations.Validate, SetFillOperations.Apply),
        new OperationDescriptor<SetLineOperation>(
            "setLine", "Formatting", OperationFlags.Idempotent, FormattingOperationJsonContext.Default.SetLineOperation,
            static () => Schema("setLine"), SetLineOperations.Validate, SetLineOperations.Apply),
        new OperationDescriptor<SetEffectsOperation>(
            "setEffects", "Formatting", OperationFlags.Idempotent, FormattingOperationJsonContext.Default.SetEffectsOperation,
            static () => Schema("setEffects"), SetEffectsOperations.Validate, SetEffectsOperations.Apply),
        new OperationDescriptor<SetImageEffectsOperation>(
            "setImageEffects", "Formatting", OperationFlags.None, FormattingOperationJsonContext.Default.SetImageEffectsOperation,
            static () => Schema("setImageEffects"), SetImageEffectsOperations.Validate, SetImageEffectsOperations.Apply),
        new OperationDescriptor<Set3DOperation>(
            "set3D", "Formatting", OperationFlags.Idempotent, FormattingOperationJsonContext.Default.Set3DOperation,
            static () => Schema("set3D"), Set3DOperations.Validate, Set3DOperations.Apply),
        new OperationDescriptor<SetBackgroundOperation>(
            "setBackground", "Formatting", OperationFlags.Idempotent, FormattingOperationJsonContext.Default.SetBackgroundOperation,
            static () => Schema("setBackground"), SetBackgroundOperations.Validate, SetBackgroundOperations.Apply),
        new OperationDescriptor<CopyFormatOperation>(
            "copyFormat", "Formatting", OperationFlags.Idempotent, FormattingOperationJsonContext.Default.CopyFormatOperation,
            static () => Schema("copyFormat"), CopyFormatOperations.Validate, CopyFormatOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SetFillOperation))]
[JsonSerializable(typeof(SetLineOperation))]
[JsonSerializable(typeof(SetEffectsOperation))]
[JsonSerializable(typeof(SetImageEffectsOperation))]
[JsonSerializable(typeof(Set3DOperation))]
[JsonSerializable(typeof(SetBackgroundOperation))]
[JsonSerializable(typeof(CopyFormatOperation))]
internal sealed partial class FormattingOperationJsonContext : JsonSerializerContext;
