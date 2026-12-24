// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Agents;

namespace PowerSharp.Fuzz.AgentDoors;

/// <summary>One open question of each simple kind, and what an answer must look like that the host takes. The rules are written here again, without the schemas of the host.</summary>
internal static class OpenQuestions
{
    internal const string Approval = "int-approval";
    internal const string Choice = "int-choice";
    internal const string Input = "int-input";

    private static readonly InputField[] s_fields =
    [
        new("team", "Team", InputFieldType.String, true),
        new("size", "Size", InputFieldType.Integer, false),
        new("isPublic", "Public", InputFieldType.Boolean, false),
        new("tone", "Tone", InputFieldType.Enum, false) { Values = ["calm", "bold"] },
    ];

    private static readonly ChoiceOption[] s_options = [new("a", "The board"), new("b", "The team")];

    /// <summary>Makes a registry with the questions.</summary>
    internal static InteractionRegistry Create()
    {
        var registry = new InteractionRegistry(TimeProvider.System, static () => { });
        Open(registry, Approval, InteractionKind.Approval, ResponseSchemas.Approval, new ApprovalPayload("apply_operations", "Deletes 1 slide (number 2).", [], 3, new string('0', 64)));
        Open(registry, Choice, InteractionKind.Choice, ResponseSchemas.Choice(s_options), new ChoicePayload(s_options));
        Open(registry, Input, InteractionKind.Input, ResponseSchemas.Input(s_fields), new InputPayload(s_fields));
        return registry;
    }

    /// <summary>Checks an answer with the host, and what the host takes with the rules of this class.</summary>
    internal static FuzzRunResult Check(InteractionRegistry registry, InteractionResponse response)
    {
        // Every question needs an answer in one request, so the others are cancelled.
        InteractionResponse[] all =
        [
            .. registry.GetOpen().Select(question => question.Id).Where(id => id != response.InteractionId).Select(static id => new InteractionResponse(id, InteractionStatus.Cancelled)),
            response,
        ];
        Task check = registry.CheckAsync(all, CancellationToken.None).AsTask();
        DoorInput.Require(check.IsCompleted, "The check of an answer waits for something.");
        check.GetAwaiter().GetResult();
        DoorInput.Require(response.InteractionId is Approval or Choice or Input, "The host took an answer to a question that there is not.");
        DoorInput.Require(registry.GetOpen().Count == 3, "A check has closed a question.");
        if (response.Status == InteractionStatus.Resolved)
        {
            DoorInput.Require(response.Payload is { } payload && IsRight(response.InteractionId, payload), "The host took a wrong answer: " + response.Payload);
        }

        return new FuzzRunResult(1, "taken", response.InteractionId + " " + response.Status + " " + response.Payload);
    }

    private static void Open(InteractionRegistry registry, string id, InteractionKind kind, JsonElement schema, InteractionPayload payload)
    {
        var question = new Question(kind, "Go on?", null, schema, payload);
        _ = registry.Open(new Interaction(id, kind, question.Title, null, schema, DateTimeOffset.MaxValue, payload, null), question, null, Timeout.InfiniteTimeSpan);
    }

    private static bool IsRight(string id, JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var members = payload.EnumerateObject().ToDictionary(static member => member.Name, static member => member.Value, StringComparer.Ordinal);
        return id switch
        {
            Approval => members.Remove("approved", out JsonElement approved) && approved.ValueKind is JsonValueKind.True or JsonValueKind.False
                && (!members.Remove("comment", out JsonElement comment) || IsText(comment, ResponseSchemas.MaxCommentLength)) && members.Count == 0,
            Choice => members.Remove("choice", out JsonElement choice) && choice.ValueKind == JsonValueKind.String && choice.GetString() is "a" or "b" && members.Count == 0,
            _ => members.Remove("team", out JsonElement team) && IsText(team, ResponseSchemas.MaxTextLength)
                && (!members.Remove("size", out JsonElement size) || (size.ValueKind == JsonValueKind.Number && IsWhole(size)))
                && (!members.Remove("isPublic", out JsonElement isPublic) || isPublic.ValueKind is JsonValueKind.True or JsonValueKind.False)
                && (!members.Remove("tone", out JsonElement tone) || (tone.ValueKind == JsonValueKind.String && tone.GetString() is "calm" or "bold")) && members.Count == 0,
        };
    }

    private static bool IsText(JsonElement value, int max)
    {
        // JSON Schema counts characters of Unicode.
        return value.ValueKind == JsonValueKind.String && value.GetString()!.EnumerateRunes().Count() <= max;
    }

    // 4.0 and 4e2 are integers for JSON Schema. A number that no double holds is left to the host.
    private static bool IsWhole(JsonElement value)
    {
        return !value.TryGetDouble(out double number) || !double.IsFinite(number) || Math.Abs(number) >= 1e15 || Math.Floor(number) == number || Encoding.UTF8.GetByteCount(value.GetRawText()) > 15;
    }
}
