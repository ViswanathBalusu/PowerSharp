// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>Asks one model for the first answer and another one for all that follow. A run keeps its client, also when it goes on after a question.</summary>
/// <param name="first">Gets the first streaming request.</param>
/// <param name="then">Gets the others.</param>
public sealed class FirstThenChatClient(IChatClient first, IChatClient then) : IChatClient
{
    private int _calls;

    /// <inheritdoc/>
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        return (Interlocked.Increment(ref _calls) == 1 ? first : then).GetStreamingResponseAsync(messages, options, cancellationToken);
    }

    /// <summary>Not supported.</summary>
    /// <inheritdoc/>
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
