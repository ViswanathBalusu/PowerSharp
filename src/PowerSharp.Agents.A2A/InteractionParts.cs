// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Carries the questions of the agent and the answers of a person in <c>data</c> parts (FR-AGT-261, SR-AGT-022). Another agent may be at the other end, and what it writes can come
/// from a page or a document that it has read. So only an answer with the ID of the question, in a part that is made for it, approves anything (FR-AGT-142).
/// </summary>
internal static class InteractionParts
{
    /// <summary>The media type of a question.</summary>
    internal const string QuestionType = "application/vnd.powersharp.interaction+json";

    /// <summary>The media type of an answer.</summary>
    internal const string ResponseType = "application/vnd.powersharp.interaction-response+json";

    /// <summary>Makes the message with the questions that a run waits for.</summary>
    /// <param name="task">The task.</param>
    /// <param name="questions">The questions, at least one.</param>
    /// <param name="notice">What was wrong with the last answer, with an ID for the message that says so, or <see langword="null"/>.</param>
    /// <param name="hasSurfaces">Whether the client gets the questions as A2UI surfaces as well.</param>
    internal static WireMessage Ask(A2ATask task, IReadOnlyList<Interaction> questions, (string Id, string Text)? notice, bool hasSurfaces)
    {
        A2uiSurface[] surfaces = hasSurfaces ? [.. questions.Select(A2uiSurface.OfInteraction)] : [];
        IEnumerable<string> texts = hasSurfaces
            ? surfaces.Select(surface => surface.PlainText)
            : questions.Select(question => question.Message is { Length: > 0 } message ? question.Title + "\n\n" + message : question.Title);
        string text = string.Join("\n\n", notice is { } known ? texts.Prepend(known.Text) : texts);
        return new WireMessage(
            notice?.Id ?? questions[0].Id,
            task.ContextId,
            task.Id,
            WireMessage.Agent,
            [
                new WirePart { Text = text },
                .. questions.Select(question => new WirePart { Data = JsonElement.Parse(question.ToJson()), MediaType = QuestionType }),
                .. surfaces.Select(A2uiParts.Write),
            ]);
    }

    /// <summary>
    /// Makes the answer of a reply that is only text, when there is exactly one question, it asks for input, and its one field is a string. For every other question it gives
    /// <see langword="null"/>, whatever the text says.
    /// </summary>
    internal static InteractionResponse? OfText(IReadOnlyList<Interaction> questions, string text)
    {
        return questions is [{ Kind: InteractionKind.Input, Payload: InputPayload { Fields: [{ Type: InputFieldType.String } field] } } question]
            ? new InteractionResponse(question.Id, InteractionStatus.Resolved, JsonElement.Parse("{\"" + JsonEncodedText.Encode(field.Name) + "\":\"" + JsonEncodedText.Encode(text) + "\"}"))
            : null;
    }
}
