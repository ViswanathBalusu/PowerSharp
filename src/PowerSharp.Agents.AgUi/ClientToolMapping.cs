// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// The tools that a client executes itself (FR-AGT-218): <c>tools</c> of a request declares them, and a <c>tool</c> message of a later one has the result. Whether the host takes such tools, their names and
/// their schemas is a decision of the host (FR-AGT-107).
/// </summary>
internal static class ClientToolMapping
{
    private static readonly JsonElement s_noArguments = JsonElement.Parse("""{"type":"object"}""");

    /// <summary>Makes the declaration of a tool. Without a schema, or with an empty one, the tool takes no arguments: AG-UI has both mean the same.</summary>
    internal static ClientToolDeclaration ToDeclaration(string name, string description, JsonElement? parameters)
    {
        bool isEmpty = parameters is not { } schema || (schema.ValueKind == JsonValueKind.Object && schema.GetPropertyCount() == 0);
        return new ClientToolDeclaration(name, description, isEmpty ? s_noArguments : parameters!.Value.Clone());
    }

    /// <summary>Makes the result that a <c>tool</c> message has. Its error stands beside the content, and a model needs both.</summary>
    internal static ClientToolResult ToResult(string messageId, string callId, IEnumerable<UserInput> content, string? error)
    {
        IEnumerable<string> texts = content.OfType<TextInput>().Select(static part => part.Text).Append(error ?? string.Empty).Where(static text => text.Length > 0);
        return new ClientToolResult(callId, string.Join("\n\n", texts), error is not null) { MessageId = messageId };
    }

    /// <summary>
    /// Finds the results for calls that wait for the client. Everything else that claims to be a result is dropped, as other messages are that only the server can write (spec 41 section 6.2): a client may
    /// have an older form of the thread, and what it says of the tools of the host counts for nothing.
    /// </summary>
    /// <param name="stored">The thread, with what the person has gone back behind.</param>
    /// <param name="kept">The messages that the client has too.</param>
    /// <param name="sent">The messages that the client has after them.</param>
    internal static IReadOnlyList<ClientToolResult> FindResults(IReadOnlyList<ThreadMessage> stored, ReadOnlySpan<ThreadMessage> kept, IEnumerable<InputMessage> sent)
    {
        int last = kept.Length - 1;
        while (last >= 0 && kept[last] is ToolResultMessage)
        {
            last--;
        }

        if (last < 0 || kept[last] is not AssistantMessage answer)
        {
            return [];
        }

        // A call that got its result does not wait again, also when the person went back behind the result.
        var waiting = new HashSet<string>(answer.ToolCalls.Where(static call => call.IsClientCall).Select(static call => call.Id), StringComparer.Ordinal);
        waiting.ExceptWith(stored.OfType<ToolResultMessage>().Select(static message => message.ToolCallId));
        return waiting.Count == 0 ? [] : [.. sent.Select(static message => message.Result).OfType<ClientToolResult>().Where(result => waiting.Remove(result.ToolCallId))];
    }

    /// <summary>Makes a refusal of the host point into the request of the client, or gives <see langword="null"/> when it is not about its tools.</summary>
    internal static AgentHostException? ToRequest(AgentHostException exception)
    {
        const string Tools = "/clientTools";
        const string Results = "/clientToolResults";
        string? pointer = exception.RequestPointer switch
        {
            { } results when results.StartsWith(Results, StringComparison.Ordinal) => "/messages",
            { } tools when tools.StartsWith(Tools, StringComparison.Ordinal) => "/tools" + tools[Tools.Length..],
            _ => null,
        };
        return pointer is null ? null : AgUiErrors.At(pointer, exception);
    }
}
