// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// A request that reached a <see cref="ScriptedChatClient"/>: a snapshot of the messages and options as they were when
/// the call was made (the code under test may change its message list afterwards, as an agent loop does).
/// </summary>
public sealed class RecordedChatRequest
{
    private const int MaxTextLength = 80;

    internal RecordedChatRequest(int number, bool isStreaming, IReadOnlyList<ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        Number = number;
        IsStreaming = isStreaming;
        Messages = messages;
        Options = options;
        CancellationToken = cancellationToken;
        ToolNames = options?.Tools is { } tools ? [.. tools.Select(static tool => tool.Name)] : [];
    }

    /// <summary>Gets the 1-based position of the request among all requests of the client; it is the number of the turn that served it.</summary>
    public int Number { get; }

    /// <summary>Gets a value that tells whether the request came through <see cref="IChatClient.GetStreamingResponseAsync"/>.</summary>
    public bool IsStreaming { get; }

    /// <summary>Gets the messages of the request, in order.</summary>
    public IReadOnlyList<ChatMessage> Messages { get; }

    /// <summary>Gets a copy of the options of the request, or <see langword="null"/> when none were passed.</summary>
    public ChatOptions? Options { get; }

    /// <summary>Gets the names of the tools that the request offers, in the order of <see cref="ChatOptions.Tools"/>.</summary>
    public IReadOnlyList<string> ToolNames { get; }

    /// <summary>Gets the response format of the request, or <see langword="null"/> when none was requested.</summary>
    public ChatResponseFormat? ResponseFormat => Options?.ResponseFormat;

    /// <summary>Gets the cancellation token that the caller passed.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>Describes the request in one readable block: mode, messages, tools and response format.</summary>
    /// <returns>The description, which failure messages of the script append.</returns>
    public string Describe()
    {
        var text = new StringBuilder();
        text.Append("request ").Append(Number).Append(IsStreaming ? " (streaming)" : " (non-streaming)").Append(": ");
        text.Append("messages [");
        for (int i = 0; i < Messages.Count; i++)
        {
            text.Append(i == 0 ? string.Empty : ", ").Append(DescribeMessage(Messages[i]));
        }

        text.Append("], tools [").AppendJoin(", ", ToolNames).Append("], response format ").Append(DescribeFormat(ResponseFormat));
        if (Options?.ModelId is { } modelId)
        {
            text.Append(", model ").Append(modelId);
        }

        return text.ToString();
    }

    internal static string DescribeFormat(ChatResponseFormat? format)
    {
        return format switch
        {
            null => "none",
            ChatResponseFormatJson { Schema: not null } json => json.SchemaName is { } name ? $"json schema '{name}'" : "json schema",
            ChatResponseFormatJson => "json",
            ChatResponseFormatText => "text",
            _ => format.GetType().Name,
        };
    }

    internal static string DescribeMessage(ChatMessage message)
    {
        var text = new StringBuilder();
        text.Append(message.Role.Value).Append(": ");
        for (int i = 0; i < message.Contents.Count; i++)
        {
            text.Append(i == 0 ? string.Empty : " + ").Append(DescribeContent(message.Contents[i]));
        }

        return message.Contents.Count == 0 ? text.Append("(empty)").ToString() : text.ToString();
    }

    private static string DescribeContent(AIContent content)
    {
        return content switch
        {
            TextContent textContent => Quote(textContent.Text),
            FunctionCallContent call => $"call {call.Name}({call.CallId})",
            FunctionResultContent result => $"result({result.CallId})",
            _ => content.GetType().Name,
        };
    }

    private static string Quote(string? value)
    {
        string text = (value ?? string.Empty).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        if (text.Length > MaxTextLength)
        {
            text = string.Concat(text.AsSpan(0, MaxTextLength), "...");
        }

        return "\"" + text + "\"";
    }
}
