// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// The script of a <see cref="ScriptedChatClient"/>: an ordered list of <see cref="ChatTurn"/>s, one per request that the
/// code under test is expected to send. The N-th request is served by the N-th turn, which first checks the request
/// against its expectations and then answers or fails.
/// </summary>
/// <example>
/// <code>
/// ScriptedChatClient client = new ChatScript()
///     .Turn(turn => turn.ExpectMessage(^1, ChatRole.User, "Add a title slide").ExpectTools("add_slide").RespondWithFunctionCall("add_slide"))
///     .Turn(turn => turn.ExpectMessageHasContent&lt;FunctionResultContent&gt;(^1).Respond("Done."))
///     .CreateClient();
/// </code>
/// </example>
public sealed class ChatScript
{
    private readonly List<ChatTurn> _turns = [];

    /// <summary>Gets the number of turns.</summary>
    public int Count => _turns.Count;

    /// <summary>Gets the turns in the order in which the requests are expected.</summary>
    public IReadOnlyList<ChatTurn> Turns => _turns;

    /// <summary>Adds a turn that <paramref name="configure"/> sets up.</summary>
    /// <param name="configure">Adds expectations and the outcome to the new turn.</param>
    /// <returns>This script.</returns>
    public ChatScript Turn(Action<ChatTurn> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var turn = new ChatTurn();
        configure(turn);
        _turns.Add(turn);
        return this;
    }

    /// <summary>Adds a turn that has been built separately.</summary>
    /// <param name="turn">The turn.</param>
    /// <returns>This script.</returns>
    public ChatScript Add(ChatTurn turn)
    {
        ArgumentNullException.ThrowIfNull(turn);
        _turns.Add(turn);
        return this;
    }

    /// <summary>Adds a turn that expects nothing and answers with the given text.</summary>
    /// <param name="text">The assistant reply.</param>
    /// <returns>This script.</returns>
    public ChatScript Respond(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Turn(turn => turn.Respond(text));
    }

    /// <summary>Creates a client that replays this script. Later changes to the script do not reach the client.</summary>
    /// <param name="modelId">The model ID that the client reports as its default.</param>
    /// <returns>The client.</returns>
    /// <exception cref="InvalidOperationException">A turn has no outcome.</exception>
    public ScriptedChatClient CreateClient(string modelId = ScriptedChatClient.DefaultModelId)
    {
        return new ScriptedChatClient(this, modelId);
    }
}
