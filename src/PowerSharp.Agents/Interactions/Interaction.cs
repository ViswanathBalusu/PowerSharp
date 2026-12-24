// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Agents;

/// <summary>
/// A question of the host to a person in the middle of a run (FR-AGT-130). The run waits until the person has answered (<see cref="AgentHost.ResumeRunAsync"/>), the time is
/// over or the run is cancelled.
/// </summary>
/// <remarks>
/// The title and the message are plain text. For an <see cref="InteractionKind.Approval"/> and an <see cref="InteractionKind.OutlineReview"/> the host writes them from what it
/// computed itself. For an <see cref="InteractionKind.Input"/> and a <see cref="InteractionKind.Choice"/> the agent wrote them: a front end shows them as words of the agent.
/// </remarks>
/// <param name="Id">The ID, which an answer names.</param>
/// <param name="Kind">What is asked.</param>
/// <param name="Title">The title.</param>
/// <param name="Message">What the person should know, or <see langword="null"/>.</param>
/// <param name="ResponseSchema">The JSON Schema of the answer.</param>
/// <param name="ExpiresAt">When the time for an answer is over. The run is cancelled then.</param>
/// <param name="Payload">What belongs to the kind.</param>
/// <param name="ToolCallId">The call that the question is about, or that asked it.</param>
public sealed record Interaction(
    string Id,
    InteractionKind Kind,
    string Title,
    string? Message,
    JsonElement ResponseSchema,
    DateTimeOffset ExpiresAt,
    InteractionPayload Payload,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToolCallId)
{
    /// <summary>Gets about how many bytes the JSON has. The queues of events count with it. It is not kept: a field of a record would take part in its equality.</summary>
    internal int Size => ToJson().Length;

    /// <summary>Returns the JSON: camelCase, with refs and times as text.</summary>
    /// <returns>Compact JSON.</returns>
    public string ToJson()
    {
        return InteractionJson.ToJson(this);
    }

    /// <summary>Gets what the shared state tells of the question: nothing of the payload (FR-AGT-073).</summary>
    internal InteractionSummary Summarize()
    {
        return new InteractionSummary(Id, Kind, Title, ExpiresAt) { ToolCallId = ToolCallId };
    }
}
