// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;

namespace PowerSharp.Agents;

/// <summary>
/// Finds out whether the arguments of a change ask for something outside the deck (D-141): a link to an address, a picture or a film that stays where it is, a workbook elsewhere,
/// an action that opens a file or runs a program. Text of the deck can be sent to a stranger that way, so a person decides about it. In doubt the answer is yes.
/// </summary>
internal static class ExternalTargets
{
    /// <summary>Tells whether there is such a target in the arguments of a call. They have the depth that the tool allows.</summary>
    internal static bool IsIn(JsonElement arguments)
    {
        switch (arguments.ValueKind)
        {
            case JsonValueKind.String:
                return HasLink(arguments.GetString()!);
            case JsonValueKind.Object:
                foreach (JsonProperty member in arguments.EnumerateObject())
                {
                    if (IsTarget(member.Name, member.Value) || IsIn(member.Value))
                    {
                        return true;
                    }
                }

                return false;
            case JsonValueKind.Array:
                foreach (JsonElement item in arguments.EnumerateArray())
                {
                    if (IsIn(item))
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    private static bool IsTarget(string name, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.True)
        {
            // A picture that is linked and not embedded.
            return Is(name, "link");
        }

        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text)
        {
            return false;
        }

        return Is(name, "url") || Is(name, "uri") || Is(name, "link") || Is(name, "macro")
            || (Is(name, "action") && (Is(text, "file") || Is(text, "presentation") || Is(text, "macro") || Is(text, "program") || Is(text, "oleVerb")))
            || HasLink(text)
            || (Is(name, "log") && IsInLog(text))
            || (Is(name, "markdown") && HasAutolink(text));
    }

    // An operation log is a text with the operations of others in it, one JSON object on each line. A log that cannot be read is one that nobody can judge.
    private static bool IsInLog(string log)
    {
        foreach (string line in log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                if (IsIn(JsonElement.Parse(line)))
                {
                    return true;
                }
            }
            catch (JsonException)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Is(string text, string expected)
    {
        return string.Equals(text, expected, StringComparison.OrdinalIgnoreCase);
    }

    // [text](address). Markdown is not only in members of that name: the text of an outline has such links too. What looks like one and is none costs a question, nothing more.
    private static bool HasLink(string text)
    {
        return text.Contains("](", StringComparison.Ordinal);
    }

    // <address>.
    private static bool HasAutolink(string markdown)
    {
        for (int i = 0; i + 1 < markdown.Length; i++)
        {
            if (markdown[i] == '<' && char.IsAsciiLetterOrDigit(markdown[i + 1]))
            {
                return true;
            }
        }

        return false;
    }
}
