// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agents.TestKit;

/// <summary>An operation that changes nothing and does what a scenario wants to happen in the middle of a batch.</summary>
/// <param name="pause">What happens, on the thread of the batch.</param>
internal sealed class PauseModule(Action pause) : IOperationModule
{
    public string Name => "Pause";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<PauseOperation>(
            "pause",
            "Shapes",
            OperationFlags.None,
            PauseJsonContext.Default.PauseOperation,
            static () => JsonElement.Parse(
                """{ "type": "object", "additionalProperties": false, "required": ["op"], "properties": { "op": { "type": "string" }, "id": { "type": "string" }, "as": { "type": "string" } } }"""),
            static (_, _) => { },
            (_, _) => pause()),
    ];
}

/// <summary>The operation <c>pause</c>.</summary>
internal sealed record PauseOperation() : DeckOperation("pause");

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PauseOperation))]
internal sealed partial class PauseJsonContext : JsonSerializerContext;
