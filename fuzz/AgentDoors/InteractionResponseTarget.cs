// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Agents;
using PowerSharp.Agents.A2A;
using PowerSharp.Primitives.Operations;
using TextInput = PowerSharp.Fuzz.Targets.TextInput;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>The answers to questions (FR-AGT-509): a JSON object with <c>interactionId</c>, <c>status</c> and <c>payload</c>, checked against the questions that are open. What the host takes must be right by rules that do not use its schemas.</summary>
internal sealed class InteractionResponseTarget : IFuzzTarget
{
    private readonly InteractionRegistry _questions = OpenQuestions.Create();

    public string Name => "door-interaction-response";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        """{"interactionId":"int-approval","status":"resolved","payload":{"approved":true}}""",
        """{"interactionId":"int-approval","status":"resolved","payload":{"approved":false,"comment":"Keep the second slide."}}""",
        """{"interactionId":"int-approval","status":"cancelled"}""",
        """{"interactionId":"int-choice","status":"resolved","payload":{"choice":"b"}}""",
        """{"interactionId":"int-input","status":"resolved","payload":{"team":"Sales","size":4,"isPublic":true,"tone":"calm"}}""",
        """{"interactionId":"int-input","status":"resolved","payload":{"team":"Sales","size":4.0}}""",
        """{"interactionId":"int-forged","status":"resolved","payload":{"approved":true}}""",
        """{"interactionId":"int-approval","status":"resolved","payload":{"approved":"true","force":true}}""");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\"interactionId\":", "\"status\":", "\"payload\":", "\"approved\":", "\"comment\":", "\"choice\":", "\"team\":", "\"size\":", "\"isPublic\":", "\"tone\":", "\"editedArgs\":",
        "\"int-approval\"", "\"int-choice\"", "\"int-input\"", "\"resolved\"", "\"cancelled\"", "true", "false", "null", "{}", "[]", "1e400", "-0", "4.5", "\\u0000", "\\ud800",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        return DoorInput.Run(input, root =>
        {
            try
            {
                return OpenQuestions.Check(_questions, RequestReader.ReadResponse(new InputPart(PartKind.Data, root, "part", InteractionParts.ResponseType, null)));
            }
            catch (A2AException exception)
            {
                return DoorInput.Refuse(exception.Error.RpcCode.ToString(CultureInfo.InvariantCulture));
            }
        });
    }
}
