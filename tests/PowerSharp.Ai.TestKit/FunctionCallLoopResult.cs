// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>The outcome of <see cref="FunctionCallLoop.RunAsync"/>: the final answer, the whole transcript and every tool call that was served.</summary>
/// <param name="Response">The last response, the first one without tool calls.</param>
/// <param name="Messages">The conversation: the input messages, every assistant message, every tool-result message and the final answer, in order.</param>
/// <param name="Invocations">The tool calls in the order in which they were served.</param>
/// <param name="RequestCount">The number of requests that were sent to the client.</param>
public sealed record FunctionCallLoopResult(
    ChatResponse Response,
    IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<ToolInvocation> Invocations,
    int RequestCount)
{
    /// <summary>Gets the text of the final answer.</summary>
    public string Text => Response.Text;
}
