// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Chunking;

namespace PowerSharp.Ai.Insights;

/// <summary>Has a model summarize a presentation or its sections (FR-AIS-050, FR-AIS-190, T39.12.01).</summary>
internal static class Summarizer
{
    internal const string Feature = "summarize";

    // How much text one call gets. A longer presentation is summarized in parts, and then the summaries of the parts.
    private const int StandardTokens = 12_000;
    private const int CompactTokens = 2_500;

    private static readonly StructuredResponses s_responses = new("summary", JsonElement.Parse(
        """{ "type": "object", "properties": { "statements": """ + CitedStatement.Schema + """ }, "required": ["statements"], "additionalProperties": false }"""));

    // A piece of a prompt and the slides that it may be cited for.
    private sealed record Piece(string Text, HashSet<ElementRef> Slides);

    internal static Task<SummaryResult> RunAsync(Presentation presentation, SummaryOptions options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(Feature, options, run => SummarizeAsync(run, presentation, options, cancellationToken), cancellationToken);
    }

    private static async Task<SummaryResult> SummarizeAsync(FeatureRun run, Presentation presentation, SummaryOptions options, CancellationToken cancellationToken)
    {
        var chunking = new ChunkOptions
        {
            IncludeNotes = options.IncludeNotes,
            IncludeHidden = options.IncludeHidden,
            MaxTokens = options.Profile.View.MaxTokens is null ? StandardTokens / 2 : CompactTokens / 2,
            Tokens = options.Tokens,
        };
        List<(ElementRef? Slide, Piece Piece)> pieces =
        [
            .. DeckChunker.Chunk(presentation, chunking, cancellationToken).Where(static chunk => !string.IsNullOrWhiteSpace(chunk.Text)).Select(static chunk =>
            {
                HashSet<ElementRef> slides = CitedStatement.SlidesOf([chunk]);
                return (slides.FirstOrDefault(), new Piece(CitedStatement.PieceOf(chunk, 1).Text, slides));
            }),
        ];

        // The sections are named now: the caller may use the presentation again when the first call waits.
        List<(string Name, List<Piece> Pieces)> sections = [];
        if (options.IncludeSections)
        {
            foreach (Section section in presentation.Sections)
            {
                var slides = section.Slides.Select(static slide => ElementRef.Of(slide)).ToHashSet();
                sections.Add((section.Name, [.. pieces.Where(item => item.Slide is not null && slides.Contains(item.Slide)).Select(static item => item.Piece)]));
            }
        }

        var result = new SummaryResult { IsComplete = false };
        run.MakePartialResult = () => result.Statements.Count == 0 ? null : result with { Usage = run.Meter.Summary };
        result = result with { Statements = await SummarizeAsync(run, [.. pieces.Select(static item => item.Piece)], options, cancellationToken).ConfigureAwait(false) };
        foreach ((string name, List<Piece> own) in sections)
        {
            IReadOnlyList<CitedStatement> statements = await SummarizeAsync(run, own, options, cancellationToken).ConfigureAwait(false);
            result = result with { Sections = [.. result.Sections, new SectionSummary(name, statements)] };
        }

        return result with { IsComplete = true, Usage = run.Meter.Summary };
    }

    private static async Task<IReadOnlyList<CitedStatement>> SummarizeAsync(FeatureRun run, List<Piece> pieces, SummaryOptions options, CancellationToken cancellationToken)
    {
        if (pieces.Count == 0)
        {
            return [];
        }

        int room = options.Profile.View.MaxTokens is null ? StandardTokens : CompactTokens;
        while (true)
        {
            List<List<Piece>> batches = Batches(pieces, room, options);
            var statements = new List<CitedStatement>();
            foreach (List<Piece> batch in batches)
            {
                JsonElement answer = run.Require(await RepairLoop.RunAsync(
                    options,
                    run.Meter,
                    PromptTemplate.Summary.Render(
                        [new("Language", options.Language ?? FeatureSettings.DeckLanguage), new("Most statements", FeatureSettings.Number(options.MaxStatements))],
                        [.. batch.Select(static (piece, i) => new PromptContent("Piece " + FeatureSettings.Number(i + 1), piece.Text))]),
                    s_responses,
                    cancellationToken).ConfigureAwait(false));
                statements.AddRange(CitedStatement.Read(answer.GetProperty("statements"), batch.SelectMany(static piece => piece.Slides).ToHashSet()).Take(options.MaxStatements));
            }

            if (batches.Count == 1)
            {
                return statements;
            }

            // The statements of the parts are the content of the next round, each with its sources.
            List<Piece> next =
            [
                .. statements.Chunk(options.MaxStatements).Select(static part => new Piece(
                    string.Join('\n', part.Select(static item => "refs: " + string.Join(", ", item.Citations) + "\n" + item.Text)),
                    [.. part.SelectMany(static item => item.Citations)])),
            ];

            // Statements that are as long as the text they are from would never come to an end.
            if (next.Count == 0 || Batches(next, room, options).Count >= batches.Count)
            {
                return [.. statements.Take(options.MaxStatements)];
            }

            pieces = next;
        }
    }

    private static List<List<Piece>> Batches(List<Piece> pieces, int room, SummaryOptions options)
    {
        List<List<Piece>> batches = [[]];
        int used = 0;
        foreach (Piece piece in pieces)
        {
            int tokens = options.Tokens.Count(piece.Text);
            if (batches[^1].Count > 0 && used + tokens > room)
            {
                batches.Add([]);
                used = 0;
            }

            batches[^1].Add(piece);
            used += tokens;
        }

        return batches;
    }
}
