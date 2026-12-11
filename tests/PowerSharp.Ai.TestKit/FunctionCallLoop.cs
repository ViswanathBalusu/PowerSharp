// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// A minimal, deterministic function-calling loop for tests (T39.16.02, TR-AIS-005). Only <c>Microsoft.Extensions.AI.Abstractions</c>
/// is on the dependency allow-list (spec 02 section 2), so <c>FunctionInvokingChatClient</c> is not available; this loop does what
/// it does for a script: send the conversation, run the functions the model asked for in the order of the calls, append the
/// <see cref="FunctionResultContent"/>s as a tool message, and send again until a response has no tool calls.
/// </summary>
/// <remarks>
/// The functions are the <see cref="AIFunction"/>s in <see cref="ChatOptions.Tools"/>, so the loop tests a real tool set end to end
/// against a <see cref="ScriptedChatClient"/> (usually built with <see cref="FunctionCallScript"/>). Like the provider loop, it answers
/// a call to an unknown function and a function that throws with an error result instead of failing, so that the model can recover;
/// the exception stays visible in <see cref="ToolInvocation.Exception"/> and <see cref="FunctionResultContent.Exception"/>.
/// Calls run one after another, never in parallel, so that a test sees the same order every time.
/// </remarks>
public static class FunctionCallLoop
{
    /// <summary>The number of requests that <see cref="RunAsync"/> allows unless the caller passes another limit.</summary>
    public const int DefaultMaxRequests = 10;

    /// <summary>Runs the conversation until the model answers without tool calls.</summary>
    /// <param name="client">The client, normally a <see cref="ScriptedChatClient"/>.</param>
    /// <param name="messages">The conversation so far; the list is copied.</param>
    /// <param name="options">The options of every request; <see cref="ChatOptions.Tools"/> holds the functions the loop may invoke.</param>
    /// <param name="maxRequests">The most requests the loop sends before it gives up.</param>
    /// <param name="streaming"><see langword="true"/> to use <see cref="IChatClient.GetStreamingResponseAsync"/> and assemble the response from the updates.</param>
    /// <param name="cancellationToken">Cancels the loop and is passed to the client and to the functions.</param>
    /// <returns>The final response, the transcript and the served tool calls.</returns>
    /// <exception cref="ChatScriptException">The model still asked for tool calls after <paramref name="maxRequests"/> requests.</exception>
    public static async Task<FunctionCallLoopResult> RunAsync(
        IChatClient client,
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        int maxRequests = DefaultMaxRequests,
        bool streaming = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRequests, 1);

        List<ChatMessage> conversation = [.. messages];
        List<ToolInvocation> invocations = [];
        for (int request = 1; request <= maxRequests; request++)
        {
            ChatResponse response = streaming
                ? await client.GetStreamingResponseAsync(conversation, options, cancellationToken).ToChatResponseAsync(cancellationToken).ConfigureAwait(false)
                : await client.GetResponseAsync(conversation, options, cancellationToken).ConfigureAwait(false);
            conversation.AddRange(response.Messages);

            FunctionCallContent[] calls =
            [
                .. response.Messages
                    .SelectMany(static message => message.Contents)
                    .OfType<FunctionCallContent>()
                    .Where(static call => !call.InformationalOnly),
            ];
            if (calls.Length == 0)
            {
                return new FunctionCallLoopResult(response, conversation, invocations, request);
            }

            var results = new List<AIContent>(calls.Length);
            foreach (FunctionCallContent call in calls)
            {
                (FunctionResultContent result, ToolInvocation invocation) = await InvokeAsync(call, options, cancellationToken).ConfigureAwait(false);
                results.Add(result);
                invocations.Add(invocation);
            }

            conversation.Add(new ChatMessage(ChatRole.Tool, results));
        }

        throw new ChatScriptException(string.Create(
            CultureInfo.InvariantCulture,
            $"FunctionCallLoop: the model still asked for tool calls after {maxRequests} request(s); the script or the code under test does not end the conversation. Calls served so far: [{string.Join(", ", invocations.Select(static invocation => invocation.Name))}]."));
    }

    private static async Task<(FunctionResultContent Result, ToolInvocation Invocation)> InvokeAsync(FunctionCallContent call, ChatOptions? options, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, object?>? arguments = call.Arguments is null ? null : new Dictionary<string, object?>(call.Arguments, StringComparer.Ordinal);

        if (call.Exception is not null)
        {
            // The provider could not parse the model's arguments; the loop reports it as the provider loop does.
            return Failed(call, arguments, "Error: Function arguments could not be parsed.", call.Exception, wasKnown: true);
        }

        AITool? tool = options?.Tools?.FirstOrDefault(tool => string.Equals(tool.Name, call.Name, StringComparison.Ordinal));
        if (tool is not AIFunction function)
        {
            string text = string.Create(CultureInfo.InvariantCulture, $"Error: Requested function \"{call.Name}\" not found.");
            return Failed(call, arguments, text, exception: null, wasKnown: false);
        }

        try
        {
            object? value = await function.InvokeAsync(new AIFunctionArguments(call.Arguments), cancellationToken).ConfigureAwait(false);
            return (new FunctionResultContent(call.CallId, value), new ToolInvocation(call.CallId, call.Name, arguments, value, Exception: null, WasKnown: true));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed(call, arguments, "Error: Function failed.", exception, wasKnown: true);
        }
    }

    private static (FunctionResultContent Result, ToolInvocation Invocation) Failed(FunctionCallContent call, IReadOnlyDictionary<string, object?>? arguments, string text, Exception? exception, bool wasKnown)
    {
        var result = new FunctionResultContent(call.CallId, text) { Exception = exception };
        return (result, new ToolInvocation(call.CallId, call.Name, arguments, text, exception, wasKnown));
    }
}
