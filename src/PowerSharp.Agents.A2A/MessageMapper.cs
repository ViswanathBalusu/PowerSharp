// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Makes A2A messages of the messages of a thread (SR-AGT-021): what the person said and what the agent said, under the IDs of the thread. The calls of tools and their results are
/// the business of the agent and stay out.
/// </summary>
internal static class MessageMapper
{
    /// <summary>Makes a message of the agent with one text.</summary>
    internal static WireMessage OfAgent(string id, A2ATask task, string text)
    {
        return new WireMessage(id, task.ContextId, task.Id, WireMessage.Agent, [new WirePart { Text = text }]);
    }

    /// <summary>Gets the messages of the run of a task, the oldest first.</summary>
    /// <param name="task">The task.</param>
    /// <param name="messages">The messages of the thread.</param>
    /// <param name="except">The ID of the message that the status has already, or <see langword="null"/>.</param>
    internal static List<WireMessage> MapHistory(A2ATask task, IReadOnlyList<ThreadMessage> messages, string? except)
    {
        return [.. Of(task, messages).Where(message => message.Id != except).Select(message => Map(task, message)).OfType<WireMessage>()];
    }

    /// <summary>Finds what the agent said last in a run, or gives <see langword="null"/>.</summary>
    internal static AssistantMessage? FindLast(A2ATask task, IReadOnlyList<ThreadMessage> messages)
    {
        return Of(task, messages).OfType<AssistantMessage>().LastOrDefault(message => message.Text.Length > 0);
    }

    /// <summary>Tells whether the run ended because nobody answered in time.</summary>
    internal static bool IsExpired(A2ATask task, IReadOnlyList<ThreadMessage> messages)
    {
        return Of(task, messages).OfType<InteractionMessage>().Any(message => message.IsExpired);
    }

    private static IEnumerable<ThreadMessage> Of(A2ATask task, IReadOnlyList<ThreadMessage> messages)
    {
        return messages.Where(message => message.RunId == task.Id);
    }

    private static WireMessage? Map(A2ATask task, ThreadMessage message)
    {
        return message switch
        {
            UserMessage user => new WireMessage(user.Id, task.ContextId, task.Id, WireMessage.User, [new WirePart { Text = user.Text }]) { Metadata = NameUploads(user.Uploads) },
            AssistantMessage { Text.Length: > 0 } answer => OfAgent(answer.Id, task, answer.Text),
            InteractionMessage question when task.Run is not { } run || run.Interactions.All(open => open.Id != question.InteractionId) => OfAgent(question.Id, task, question.Title),
            _ => null,
        };
    }

    // The files are in the workspace, and a part would need their content. Their IDs are enough for a client that sent them.
    private static JsonElement? NameUploads(IReadOnlyList<string> uploads)
    {
        // The IDs are letters, digits and an underscore.
        return uploads.Count == 0
            ? null
            : JsonElement.Parse("{\"" + RequestReader.PowerSharp + "\":{\"uploads\":[" + string.Join(',', uploads.Select(id => "\"" + JsonEncodedText.Encode(id) + "\"")) + "]}}");
    }
}
