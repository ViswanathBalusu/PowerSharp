// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai;

/// <summary>The placeholders of one run: the same value has the same one in every call (FR-AIS-203).</summary>
/// <param name="redactor">What finds the values, or <see langword="null"/> to change nothing.</param>
internal sealed partial class RedactionMap(IRedactor? redactor)
{
    private readonly Dictionary<string, string> _placeholders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);

    /// <summary>Checks the name of a kind.</summary>
    internal static void RequireKind(string kind)
    {
        if (kind.Length == 0 || !kind.All(static c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            throw new ArgumentException("A kind has only capital letters, digits and underscores.", nameof(kind));
        }
    }

    /// <summary>Puts placeholders in the place of what must not be sent.</summary>
    internal string Redact(string text)
    {
        if (redactor is null)
        {
            return text;
        }

        // A text that looks like a placeholder gets one of its own, or it would come back as the value of another.
        IEnumerable<RedactionMatch> matches = Placeholder().Matches(text).Select(static match => new RedactionMatch(match.Index, match.Length, "TEXT"));
        var redacted = new StringBuilder(text.Length);
        int end = 0;
        foreach (RedactionMatch match in matches.Concat(redactor.Find(text)).OrderBy(static match => match.Start).ThenByDescending(static match => match.Length))
        {
            if (match.Start >= end)
            {
                RequireKind(match.Kind);
                _ = redacted.Append(text, end, match.Start - end).Append(PlaceholderOf(match.Kind, text.Substring(match.Start, match.Length)));
                end = match.Start + match.Length;
            }
        }

        return end == 0 ? text : redacted.Append(text, end, text.Length - end).ToString();
    }

    /// <summary>Makes the messages of a call. The given ones stay as they are.</summary>
    internal IReadOnlyList<ChatMessage> Redact(IReadOnlyList<ChatMessage> messages)
    {
        // What the model wrote has placeholders already, and the instructions are those of the library.
        return redactor is null ? messages : [.. messages.Select(message => message.Role != ChatRole.User ? message : new ChatMessage(message.Role, [.. message.Contents.Select(Redact)]))];
    }

    /// <summary>Puts the values back into the texts of an answer.</summary>
    internal JsonElement Restore(JsonElement answer)
    {
        return _values.Count == 0 ? answer : JsonElement.Parse(ToolJson.Write(Restore(JsonNode.Parse(answer.GetRawText())!)));
    }

    /// <summary>Puts the values back into a text. A placeholder that nobody made stays.</summary>
    internal string Restore(string text)
    {
        return _values.Count == 0 ? text : Placeholder().Replace(text, match => _values.GetValueOrDefault(match.Value, match.Value));
    }

    /// <summary>Tells whether a text still has every value that was hidden in another one.</summary>
    internal bool HasAllOf(string text, string restored)
    {
        return redactor is null || Placeholder().Matches(Redact(text)).All(match => restored.Contains(_values[match.Value], StringComparison.Ordinal));
    }

    private AIContent Redact(AIContent content)
    {
        return content is TextContent text ? new TextContent(Redact(text.Text)) : content;
    }

    private JsonNode Restore(JsonNode node)
    {
        switch (node)
        {
            case JsonObject item:
                var made = new JsonObject();
                foreach ((string name, JsonNode? value) in item)
                {
                    made[name] = value is null ? null : Restore(value);
                }

                return made;
            case JsonArray items:
                return new JsonArray([.. items.Select(value => value is null ? null : Restore(value))]);
            default:
                return node.GetValueKind() == JsonValueKind.String ? JsonValue.Create(Restore(node.GetValue<string>())) : node.DeepClone();
        }
    }

    private string PlaceholderOf(string kind, string value)
    {
        if (!_placeholders.TryGetValue(value, out string? placeholder))
        {
            int number = _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
            placeholder = string.Create(CultureInfo.InvariantCulture, $"[{kind}_{number}]");
            _placeholders.Add(value, placeholder);
            _values.Add(placeholder, value);
        }

        return placeholder;
    }

    [GeneratedRegex(@"\[[A-Z0-9_]+_[0-9]+\]", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Placeholder();
}
