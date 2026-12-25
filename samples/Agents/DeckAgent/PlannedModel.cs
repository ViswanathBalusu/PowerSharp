// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace DeckAgent;

/// <summary>Stands for the client of a real model: it streams the answers of a list, one for each request, so that the sample needs no network and no key.</summary>
/// <param name="answers">The answers: a tool with its arguments as JSON, or a text without a tool.</param>
internal sealed class PlannedModel(params (string? Tool, string Text)[] answers) : IChatClient
{
    private int _next;

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        (string? tool, string text) = answers[_next++];
        AIContent content = tool is null
            ? new TextContent(text)
            : new FunctionCallContent("call-" + _next, tool, JsonElement.Parse(text).EnumerateObject().ToDictionary(static member => member.Name, static object? (member) => member.Value));
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [content])));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (ChatResponseUpdate update in (await GetResponseAsync(messages, options, cancellationToken)).ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}
