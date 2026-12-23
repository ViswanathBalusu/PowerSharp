// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Ai;

/// <summary><c>find_text</c>: text search with refs, ranges and snippets (FR-AIS-105).</summary>
internal sealed class FindTextTool(ToolsetOptions options) : Tool<FindTextArguments>(s_definition, options, ToolJsonContext.Default.FindTextArguments)
{
    private static readonly ToolDefinition s_definition = new(
        "find_text",
        "Find text",
        "Finds text and returns for each match the ref with its range, the text and what is around it. Example: {\"query\":\"2025\",\"wholeWords\":true}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            "query": { "type": "string", "minLength": 1, "maxLength": 1000, "description": "The text to find, or a .NET regular expression when regex is true." },
            "regex": { "type": "boolean", "default": false, "description": "Whether query is a regular expression. A slow expression is stopped." },
            "matchCase": { "type": "boolean", "default": false, "description": "Whether upper and lower case differ." },
            "wholeWords": { "type": "boolean", "default": false, "description": "Whether only whole words match." },
            "scopes": { "type": "array", "minItems": 1, "items": { "type": "string", "enum": ["slides", "notes", "layouts", "masters", "notesMaster", "handoutMaster"] }, "description": "Where to look; slides and notes by default." },
            "within": { "type": "array", "items": { "type": "string" }, "description": "Refs to look inside, such as slide:256." },
            "maxMatches": { "type": "integer", "minimum": 1, "maximum": 1000, "default": 100, "description": "The most matches to return." }
            """,
            "\"query\""),
        ToolSchemas.Output(
            """
            "version": { "type": "integer", "description": "The version of the deck." },
            "matches": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "range": { "type": "string", "description": "Ref of the matched characters, for operations that take a text range." },
                  "ref": { "type": "string", "description": "Ref of the shape or cell with the text." },
                  "text": { "type": "string", "description": "The matched text." },
                  "snippet": { "type": "string", "description": "The text around the match." }
                },
                "required": ["range", "ref", "text", "snippet"]
              }
            },
            "hasMore": { "type": "boolean", "description": "true when there are more matches than maxMatches." }
            """,
            "\"version\",\"matches\",\"hasMore\""),
        ToolAnnotations.Reads);

    private protected override async ValueTask<ToolOutcome> RunAsync(FindTextArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        TextSearchScopes scopes = TextSearchScopes.None;
        foreach (string scope in arguments.Scopes ?? ["slides", "notes"])
        {
            scopes |= scope switch
            {
                "slides" => TextSearchScopes.Slides,
                "notes" => TextSearchScopes.Notes,
                "layouts" => TextSearchScopes.Layouts,
                "masters" => TextSearchScopes.Masters,
                "notesMaster" => TextSearchScopes.NotesMaster,
                _ => TextSearchScopes.HandoutMaster,
            };
        }

        string result = await Session.UseAsync(ResolveDeck(arguments.Deck), Search, cancellationToken).ConfigureAwait(false);
        return new ToolOutcome(new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(result, TrimmableList.Of("matches", "range")));

        string Search(OpenDeck deck)
        {
            var search = new TextSearchOptions
            {
                UseRegex = arguments.Regex,
                MatchCase = arguments.MatchCase,
                WholeWords = arguments.WholeWords,
                Scopes = scopes,
                Within = ResolveRefs(deck.Presentation, arguments.Within, "/within"),
                MaxMatches = arguments.MaxMatches + 1,
            };
            IReadOnlyList<TextMatch> matches;
            try
            {
                matches = deck.Presentation.FindText(arguments.Query, search);
            }
            catch (RegexParseException exception)
            {
                throw new ToolFailureException(ToolError.Argument("/query", "The query is not a regular expression: " + exception.Error + " at character " + MessageText.Invariant(exception.Offset) + ".") with
                {
                    Hint = "Escape the special characters, or leave regex out to search for the text itself.",
                });
            }

            return ToolJson.Write(writer =>
            {
                writer.WriteNumber("version", deck.Presentation.Version);
                writer.WriteStartArray("matches");
                for (int i = 0; i < Math.Min(matches.Count, arguments.MaxMatches); i++)
                {
                    writer.WriteStartObject();
                    writer.WriteString("range", matches[i].Range.ToString());
                    writer.WriteString("ref", matches[i].Container.ToString());
                    writer.WriteString("text", matches[i].Value);
                    writer.WriteString("snippet", matches[i].Context);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteBoolean("hasMore", matches.Count > arguments.MaxMatches);
            });
        }
    }
}
