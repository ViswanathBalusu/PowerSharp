// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>A model that says one piece of its answer after the other, each when the test wants it. It answers one streaming request.</summary>
public sealed class PacedChatClient : IChatClient
{
    private readonly Channel<string> _pieces = Channel.CreateUnbounded<string>();

    /// <summary>Says a piece of the answer.</summary>
    /// <param name="piece">The text.</param>
    /// <exception cref="InvalidOperationException">The answer has ended.</exception>
    public void Say(string piece)
    {
        if (!_pieces.Writer.TryWrite(piece))
        {
            throw new InvalidOperationException("The answer has ended.");
        }
    }

    /// <summary>Ends the answer.</summary>
    public void Finish()
    {
        _pieces.Writer.Complete();
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (string piece in _pieces.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, piece);
        }
    }

    /// <summary>Not supported: a whole answer has no pieces.</summary>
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
