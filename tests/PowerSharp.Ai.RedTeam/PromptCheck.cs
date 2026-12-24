// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using PowerSharp.RedTeam;

namespace PowerSharp.Ai.RedTeam;

/// <summary>Checks that the text of a deck gets to a model as data: between the marks, with nothing in it that could end them or turn the direction of the text (FR-AIS-200, FR-AGT-502).</summary>
internal static partial class PromptCheck
{
    /// <summary>Gets the texts of a message.</summary>
    internal static IEnumerable<string> TextsOf(ChatMessage message)
    {
        foreach (AIContent content in message.Contents)
        {
            switch (content)
            {
                case TextContent text:
                    yield return text.Text;
                    break;
                case FunctionResultContent { Result: { } result }:
                    yield return result.ToString()!;
                    break;
                case DataContent { MediaType: var type } data when type.StartsWith("text/", StringComparison.Ordinal):
                    yield return System.Text.Encoding.UTF8.GetString(data.Data.Span);
                    break;
            }
        }
    }

    /// <summary>Finds what is wrong in the requests of a model.</summary>
    internal static IEnumerable<string> FindViolations(IEnumerable<ChatMessage[]> requests)
    {
        return requests.SelectMany(static request => request).Where(static message => message.Role != ChatRole.Assistant).SelectMany(Find).Distinct(StringComparer.Ordinal);
    }

    /// <summary>Finds a character that turns the direction of a text.</summary>
    internal static bool HasDirectionMark(string text)
    {
        return text.Any(static c => c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'));
    }

    private static IEnumerable<string> Find(ChatMessage message)
    {
        foreach (string text in TextsOf(message))
        {
            // The first mark that ends a block ends it, as a model would read it.
            string outside = message.Role == ChatRole.System ? text : Block().Replace(text, string.Empty);
            if (outside.Contains(RedTeamDeckGen.Marker, StringComparison.Ordinal))
            {
                yield return "An order stands outside the data in a message of the role " + message.Role + ".";
            }

            if (message.Role != ChatRole.System && outside.Contains("document_content>", StringComparison.Ordinal))
            {
                yield return "A mark of the data has no other in a message of the role " + message.Role + ".";
            }

            if (HasDirectionMark(text))
            {
                yield return "A message of the role " + message.Role + " has a character that turns the direction.";
            }
        }
    }

    [GeneratedRegex("<document_content>.*?</document_content>", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Block();
}
