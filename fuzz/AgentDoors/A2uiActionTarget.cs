// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents;
using PowerSharp.Primitives.Operations;
using TextInput = PowerSharp.Fuzz.Targets.TextInput;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>The actions of an A2UI renderer (FR-AGT-303, FR-AGT-509): what the converter makes of one is checked like every other answer, and never is for another question than the action names.</summary>
internal sealed class A2uiActionTarget : IFuzzTarget
{
    private readonly InteractionRegistry _questions = OpenQuestions.Create();

    public string Name => "door-a2ui-action";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        Action("resolve", "int-approval", ""","response":{"approved":true}"""),
        Action("resolve", "int-choice", ""","response":{"choice":"a"}"""),
        Action("resolve", "int-input", ""","response":{"team":"Sales","size":"4","isPublic":false,"tone":["v1"]}"""),
        Action("cancel", "int-input", string.Empty),
        Action("resolve", "int-forged", ""","response":{"approved":true}"""),
        """{"version":"1.0","action":{"name":"powersharp.resolve","surfaceId":"int-choice","sourceComponentId":"ok","timestamp":"2026-12-24T08:00:00Z","context":{"interactionId":"int-approval","response":{"approved":true}}}}""");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"version\":", "\"action\":", "\"name\":", "\"surfaceId\":", "\"sourceComponentId\":", "\"timestamp\":", "\"context\":", "\"userMessage\":", "\"catalogId\":", "\"metadata\":",
        "\"interactionId\":", "\"response\":", "\"approved\":", "\"team\":", "\"size\":", "\"powersharp.resolve\"", "\"powersharp.cancel\"", "\"int-approval\"", "\"int-input\"", "\"1.0\"", "\"4\"", "\"1e400\"",
        "[\"v1\"]", "\"choice\":", "\"tone\":", "[]", "{}", "null", "true", "\\ud800",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return DoorInput.Run(input, root =>
        {
            InteractionResponse response = SurfaceActionConverter.Convert(root, _questions.GetOpen());
            JsonElement action = root.GetProperty("action");
            DoorInput.Require(
                action.GetProperty("surfaceId").ValueEquals(response.InteractionId) && action.GetProperty("context").GetProperty("interactionId").ValueEquals(response.InteractionId),
                "The answer is for another question than the action.");
            DoorInput.Require(action.GetProperty("name").ValueEquals("powersharp.resolve") == (response.Status == InteractionStatus.Resolved), "A cancellation became an answer, or an answer a cancellation.");
            return OpenQuestions.Check(_questions, response);
        });
    }

    private static string Action(string name, string id, string response)
    {
        return """{"version":"1.0","action":{"name":"powersharp.NAME","surfaceId":"ID","sourceComponentId":"ok","timestamp":"2026-12-24T08:00:00Z","context":{"interactionId":"ID"RESPONSE}}}"""
            .Replace("NAME", name, StringComparison.Ordinal).Replace("ID\"", id + "\"", StringComparison.Ordinal).Replace("RESPONSE", response, StringComparison.Ordinal);
    }
}
