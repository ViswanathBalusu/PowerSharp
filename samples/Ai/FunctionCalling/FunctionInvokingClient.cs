// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace FunctionCalling;

/// <summary>
/// Calls the functions that a model asks for and sends it the results, until it answers with text. The package Microsoft.Extensions.AI has a complete client of this kind
/// (<c>UseFunctionInvocation</c>); this one shows what it does, so that the sample needs only the abstractions.
/// </summary>
/// <param name="model">The client of the model.</param>
/// <param name="maxRequests">How often the model is asked at most, so that a model that never ends costs only so much.</param>
internal sealed class FunctionInvokingClient(IChatClient model, int maxRequests = 10) : DelegatingChatClient(model)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        List<ChatMessage> conversation = [.. messages];
        for (int request = 0; request < maxRequests; request++)
        {
            ChatResponse response = await base.GetResponseAsync(conversation, options, cancellationToken).ConfigureAwait(false);
            FunctionCallContent[] calls = [.. response.Messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>()];
            if (calls.Length == 0)
            {
                return response;
            }

            conversation.AddRange(response.Messages);
            foreach (FunctionCallContent call in calls)
            {
                // A name that no tool has is told to the model like every other mistake.
                object? result = options?.Tools?.OfType<AIFunction>().FirstOrDefault(tool => tool.Name == call.Name) is { } function
                    ? await function.InvokeAsync(new AIFunctionArguments(call.Arguments), cancellationToken).ConfigureAwait(false)
                    : "There is no tool " + call.Name + ".";
                conversation.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(call.CallId, result)]));
            }
        }

        throw new InvalidOperationException("The model did not come to an end.");
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ChatResponse response = await GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        foreach (ChatResponseUpdate update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }
}
