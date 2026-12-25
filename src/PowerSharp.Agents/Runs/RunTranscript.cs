// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Agents;

/// <summary>
/// The conversation of a run: the thread as it was, the message of the person that began the run, and what the model and the tools said since then. The thread in the
/// store gets the new messages when the run begins to wait for a person and at its end.
/// </summary>
internal sealed class RunTranscript
{
    private readonly int _stored;
    private readonly int _maxMessages;
    private readonly HashSet<string> _callIds;
    private readonly List<ConversationTurn> _turns;
    private readonly List<ConversationTurn> _added = [];
    private int _nextCall;
    private int _saved;

    /// <summary>Makes the conversation from the thread. It ends with the message that begins the run, or with the results of the client that let the conversation go on.</summary>
    internal RunTranscript(AgentThread thread, int maxMessages)
    {
        _stored = thread.Messages.Count;
        _maxMessages = maxMessages;
        _turns = ConversationTurn.Of(thread.Messages);
        Current = _turns.Last(turn => turn.User is not null);
        _callIds = new HashSet<string>(thread.Messages.OfType<AssistantMessage>().SelectMany(message => message.ToolCalls).Select(call => call.Id), System.StringComparer.Ordinal);
    }

    /// <summary>Gets all turns, the oldest first.</summary>
    internal IReadOnlyList<ConversationTurn> Turns => _turns;

    /// <summary>Gets the turn with the message of the person that the run answers.</summary>
    internal ConversationTurn Current { get; }

    internal void Add(ConversationTurn turn)
    {
        _turns.Add(turn);
        _added.Add(turn);
    }

    /// <summary>
    /// Gives a call of the model its ID. The one of the model stays when it can be kept: some models only know their own. One that is missing, was used before or
    /// has characters that an ID does not have is replaced, so that a result always answers one call.
    /// </summary>
    internal string TakeCallId(string? wanted)
    {
        if (HostText.IsName(wanted) && _callIds.Add(wanted!))
        {
            return wanted!;
        }

        while (true)
        {
            string id = "call_" + (++_nextCall).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_callIds.Add(id))
            {
                return id;
            }
        }
    }

    /// <summary>Tells whether the thread can take so many messages more than those that the run has already.</summary>
    internal bool HasRoom(int messages)
    {
        return _stored + GetNewMessages().Count + messages <= _maxMessages;
    }

    /// <summary>Gets the messages that the thread in the store does not have yet.</summary>
    internal List<ThreadMessage> GetUnsaved()
    {
        return GetNewMessages()[_saved..];
    }

    /// <summary>Notes that the store has all messages up to now.</summary>
    internal void MarkSaved()
    {
        _saved = GetNewMessages().Count;
    }

    private List<ThreadMessage> GetNewMessages()
    {
        var messages = new List<ThreadMessage>();
        foreach (ConversationTurn turn in _added)
        {
            messages.Add(turn.Assistant!);
            messages.AddRange(turn.Messages);
        }

        return messages;
    }
}
