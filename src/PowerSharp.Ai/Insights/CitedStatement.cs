// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Chunking;

namespace PowerSharp.Ai;

/// <summary>A statement of a model about a presentation, with the slides that it is taken from (FR-AIS-190).</summary>
public sealed record CitedStatement
{
    internal CitedStatement(string text, IReadOnlyList<ElementRef> citations)
    {
        Text = text;
        Citations = citations;
    }

    /// <summary>Gets the statement.</summary>
    public string Text { get; }

    /// <summary>Gets the refs of the slides that the model names as its source. Every one of them is a slide of the presentation that the model was given; others are left out.</summary>
    public IReadOnlyList<ElementRef> Citations { get; }

    /// <summary>Gets a value indicating whether the statement has a source. Do not rely on one that has none.</summary>
    public bool IsCited => Citations.Count > 0;

    /// <summary>The JSON Schema of a list of statements.</summary>
    internal const string Schema = """
        {
          "type": "array",
          "items": {
            "type": "object",
            "properties": { "text": { "type": "string", "minLength": 1 }, "refs": { "type": "array", "items": { "type": "string" } } },
            "required": ["text", "refs"],
            "additionalProperties": false
          }
        }
        """;

    /// <summary>Reads the statements of an answer.</summary>
    internal static IReadOnlyList<CitedStatement> Read(JsonElement statements, IReadOnlySet<ElementRef> slides)
    {
        return
        [
            .. statements.EnumerateArray()
                .Select(item => new CitedStatement(item.GetProperty("text").GetString()!.Trim(), FeatureSettings.ReadSlides(item.GetProperty("refs").EnumerateArray().Select(static text => text.GetString()), slides)))
                .Where(static statement => statement.Text.Length > 0),
        ];
    }

    /// <summary>Gets the slides that chunks are from.</summary>
    internal static HashSet<ElementRef> SlidesOf(IEnumerable<DeckChunk> chunks)
    {
        return [.. chunks.SelectMany(static chunk => chunk.Metadata.Refs).Where(static reference => reference.Scope.Kind == RefScopeKind.Slide).Select(static reference => new ElementRef(reference.Scope))];
    }

    /// <summary>Makes a chunk a piece of the content of a prompt, with the refs of its slides.</summary>
    internal static PromptContent PieceOf(DeckChunk chunk, int number)
    {
        return new PromptContent("Piece " + FeatureSettings.Number(number), "refs: " + string.Join(", ", SlidesOf([chunk]).Select(static slide => slide.ToString())) + "\n" + chunk.Text);
    }
}
