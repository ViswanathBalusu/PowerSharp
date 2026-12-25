// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

namespace PowerSharp.Agents;

/// <summary>
/// Hides what the redactor of the host finds in everything that a run sends to its model (FR-AGT-513): the thread, the data about the deck, the attachments, the arguments and results of tools and
/// the tools of a client. What the model answers gets the values back, so the person, the tools and the thread have them, and the next call hides them again.
/// </summary>
/// <remarks>
/// The same value has the same placeholder in all calls of a run. Pictures are sent as they are, and so is the reasoning that a model gets back, which only the model has written. A value of which a
/// limit has cut off a part is not found any more, except at the end of an attachment (<see cref="Cut"/>). The features that run as tools get the redactor too, and hide what they send themselves.
/// </remarks>
internal sealed partial class RedactionBinding(IRedactor redactor)
{
    // Longer than any kind with its number that the host makes. Text that looks like the beginning of a placeholder waits no longer than this.
    private const int MaxPlaceholder = 128;

    private readonly RedactionMap _map = new(redactor);

    /// <summary>Makes the messages of a call. The given ones stay as they are.</summary>
    internal List<ChatMessage> Redact(IEnumerable<ChatMessage> messages)
    {
        // The instructions are those of the host, with no word of a person or a file.
        return [.. messages.Select(message => message.Role == ChatRole.System ? message : new ChatMessage(message.Role, [.. message.Contents.Select(Redact)]))];
    }

    /// <summary>Hides values in a text, which can be a block of JSON.</summary>
    internal string Redact(string text)
    {
        if (text.StartsWith(PromptData.Open + "{", StringComparison.Ordinal) && text.EndsWith(PromptData.Close, StringComparison.Ordinal))
        {
            // In JSON a value can stand with escapes, which the redactor does not know. So it looks at the strings themselves.
            string json = text[PromptData.Open.Length..^PromptData.Close.Length];
            if (TryRedactJson(json, out string? redacted))
            {
                return ReferenceEquals(redacted, json) ? text : PromptData.OfJson(redacted);
            }
        }

        return _map.Redact(text);
    }

    /// <summary>Hides values in JSON of a client, such as the schema of a tool.</summary>
    internal JsonElement Redact(JsonElement json)
    {
        string text = json.GetRawText();
        return TryRedactJson(text, out string? redacted) && !ReferenceEquals(redacted, text) ? JsonElement.Parse(redacted) : json;
    }

    /// <summary>Puts the values back into the arguments of a call.</summary>
    internal JsonElement Restore(JsonElement arguments)
    {
        string json = arguments.GetRawText();
        if (!Placeholder().IsMatch(json))
        {
            return arguments;
        }

        return JsonElement.Parse(
            ToolJson.Write(Map(JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = ToolJson.MaxArgumentDepth })!, _map.Restore)),
            new JsonDocumentOptions { MaxDepth = ToolJson.MaxArgumentDepth });
    }

    /// <summary>Makes what puts the values back into a text that comes in pieces.</summary>
    internal Restorer CreateRestorer()
    {
        return new Restorer(_map);
    }

    /// <summary>Makes the end of a text that has to be cut earlier when it would go through a value that is to be hidden, as nobody would find the rest of it.</summary>
    /// <param name="redactor">The redactor, or <see langword="null"/>.</param>
    /// <param name="text">The whole text.</param>
    /// <param name="length">How much of it is kept.</param>
    internal static int Cut(IRedactor? redactor, string text, int length)
    {
        return redactor is null || length >= text.Length
            ? length
            : redactor.Find(text).Where(match => match.Start < length && match.Start + match.Length > length).Select(static match => match.Start).DefaultIfEmpty(length).Min();
    }

    private AIContent Redact(AIContent content)
    {
        return content switch
        {
            TextReasoningContent => content,
            TextContent text => new TextContent(Redact(text.Text)),
            FunctionCallContent { Arguments: { } arguments } call => new FunctionCallContent(call.CallId, call.Name, arguments.ToDictionary(static item => item.Key, item => RedactValue(item.Value))),
            FunctionResultContent { Result: string text } result => new FunctionResultContent(result.CallId, Redact(text)),
            FunctionResultContent { Result: IEnumerable<AIContent> parts } result => new FunctionResultContent(result.CallId, (AIContent[])[.. parts.Select(Redact)]),
            DataContent => content,
            FunctionCallContent => content,

            // The context has no other content. If it ever gets one, it does not leave the host until somebody has thought about it.
            _ => throw new InvalidOperationException("The redactor does not know this kind of content."),
        };
    }

    private object? RedactValue(object? value)
    {
        return value switch
        {
            JsonElement json => Redact(json),
            string text => _map.Redact(text),
            _ => value,
        };
    }

    // Gives the same string when there is nothing to hide, so that the request stays the one that a prompt cache knows.
    private bool TryRedactJson(string json, out string redacted)
    {
        redacted = json;
        bool isChanged = false;
        try
        {
            var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 1_024 });
            if (root is null)
            {
                return true;
            }

            JsonNode made = Map(root, text =>
            {
                string hidden = _map.Redact(text);
                isChanged |= !ReferenceEquals(hidden, text);
                return hidden;
            });
            redacted = isChanged ? ToolJson.Write(made) : json;
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            // Not JSON, or the same name twice in an object.
            return false;
        }
    }

    private static JsonNode Map(JsonNode node, Func<string, string> change)
    {
        switch (node)
        {
            case JsonObject item:
                var made = new JsonObject();
                foreach ((string name, JsonNode? value) in item)
                {
                    made[change(name)] = value is null ? null : Map(value, change);
                }

                return made;
            case JsonArray items:
                return new JsonArray([.. items.Select(value => value is null ? null : Map(value, change))]);
            default:
                if (node.GetValueKind() == JsonValueKind.String)
                {
                    return JsonValue.Create(change(node.GetValue<string>()));
                }

                // The number of a card can also be a number of a chart.
                string raw = node.ToJsonString();
                string other = change(raw);
                return ReferenceEquals(other, raw) || other == raw ? node.DeepClone() : JsonValue.Create(other);
        }
    }

    [GeneratedRegex(@"\[[A-Z0-9_]+_[0-9]+\]", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Placeholder();

    /// <summary>Puts the values back into one text of a model. A placeholder can come in two pieces, so what may be the beginning of one is kept until the rest is there.</summary>
    internal sealed class Restorer(RedactionMap map)
    {
        private readonly StringBuilder _held = new();

        internal string Add(string piece)
        {
            string text = _held.Append(piece).ToString();
            _ = _held.Clear();
            int start = text.LastIndexOf('[');
            if (start >= 0 && text.Length - start < MaxPlaceholder && text.AsSpan(start + 1).IndexOfAnyExcept(s_inPlaceholder) < 0)
            {
                _ = _held.Append(text, start, text.Length - start);
                text = text[..start];
            }

            return map.Restore(text);
        }

        /// <summary>Gives the rest at the end of the text.</summary>
        internal string Complete()
        {
            string rest = _held.ToString();
            _ = _held.Clear();
            return rest;
        }
    }

    private static readonly System.Buffers.SearchValues<char> s_inPlaceholder = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");
}
