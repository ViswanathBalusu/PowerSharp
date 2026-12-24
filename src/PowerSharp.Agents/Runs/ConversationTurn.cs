// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.AI;

namespace PowerSharp.Agents;

/// <summary>
/// A turn of a conversation: what a person said, or an answer of the model with the results of its tool calls. Calls and results stay together in it, so whatever is left
/// out of the context leaves no half of a pair behind (FR-AGT-506).
/// </summary>
internal sealed class ConversationTurn
{
    private readonly List<ToolResultMessage> _results;
    private readonly HashSet<string> _started = [];
    private readonly List<ThreadMessage> _messages = [];

    internal ConversationTurn(UserMessage message)
    {
        User = message;
        _results = [];
    }

    internal ConversationTurn(AssistantMessage message, IEnumerable<ToolResultMessage>? results = null, IReadOnlyList<AIContent>? reasoning = null)
    {
        Assistant = message;
        _results = [.. results ?? []];
        Reasoning = reasoning ?? [];
    }

    internal UserMessage? User { get; }

    internal AssistantMessage? Assistant { get; }

    /// <summary>Gets the results, in the order of the calls. A call without one was not executed.</summary>
    internal IReadOnlyList<ToolResultMessage> Results => _results;

    /// <summary>Gets the results and the questions to the person that were added in the run, in their order.</summary>
    internal IReadOnlyList<ThreadMessage> Messages => _messages;

    /// <summary>Gets what the model needs back of its own reasoning to go on. It lives as long as the run.</summary>
    internal IReadOnlyList<AIContent> Reasoning { get; } = [];

    /// <summary>Gets the images that belong to results, by the ID of the call. They live as long as the run.</summary>
    internal Dictionary<string, IReadOnlyList<DataContent>> Images { get; } = [];

    internal void Add(ToolResultMessage result, IReadOnlyList<DataContent> images)
    {
        _results.Add(result);
        _messages.Add(result);
        if (images.Count > 0)
        {
            Images[result.ToolCallId] = images;
        }
    }

    /// <summary>Notes a question to the person and how it ended.</summary>
    internal void Add(InteractionMessage interaction)
    {
        _messages.Add(interaction);
    }

    /// <summary>Notes that a call is about to be executed.</summary>
    internal void MarkStarted(string toolCallId)
    {
        _ = _started.Add(toolCallId);
    }

    internal bool IsStarted(string toolCallId)
    {
        return _started.Contains(toolCallId);
    }

    internal ToolResultMessage? ResultOf(string toolCallId)
    {
        return _results.FirstOrDefault(result => result.ToolCallId == toolCallId);
    }

    /// <summary>Gets the turns of the messages of a thread that a model may see. What a person went back behind is not among them.</summary>
    internal static List<ConversationTurn> Of(IEnumerable<ThreadMessage> messages)
    {
        var turns = new List<ConversationTurn>();
        foreach (ThreadMessage message in messages.Where(message => !message.IsDetached))
        {
            switch (message)
            {
                case UserMessage user:
                    turns.Add(new ConversationTurn(user));
                    break;
                case AssistantMessage assistant:
                    turns.Add(new ConversationTurn(assistant));
                    break;
                case ToolResultMessage result when turns.Count > 0 && turns[^1].Assistant is { } caller && caller.ToolCalls.Any(call => call.Id == result.ToolCallId):
                    turns[^1].Add(result, []);
                    break;
                default:
                    // A question to a person reaches the model as the result of the call that led to it.
                    break;
            }
        }

        return turns;
    }
}
