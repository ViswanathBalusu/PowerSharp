// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.Ai.Embeddings;

namespace PowerSharp.Ai.Insights;

/// <summary>Has a model answer a question from the parts of a presentation that match it (FR-AIS-190, FR-AIS-191, T39.12.04).</summary>
internal static class QuestionAnswerer
{
    internal const string Feature = "ask";

    private static readonly StructuredResponses s_responses = new("answer", JsonElement.Parse(
        """{ "type": "object", "properties": { "found": { "type": "boolean" }, "statements": """ + CitedStatement.Schema + """ }, "required": ["found", "statements"], "additionalProperties": false }"""));

    internal static Task<AnswerResult> RunAsync(Presentation presentation, string question, AskOptions options, CancellationToken cancellationToken)
    {
        return FeatureRun.RunAsync(Feature, options, run => AskAsync(run, presentation, question, options, cancellationToken), cancellationToken);
    }

    private static async Task<AnswerResult> AskAsync(FeatureRun run, Presentation presentation, string question, AskOptions options, CancellationToken cancellationToken)
    {
        // Chunks that were embedded earlier can be of slides that are gone, and a source has to exist.
        var existing = presentation.Slides.Select(static slide => ElementRef.Of(slide)).ToHashSet();
        IReadOnlyList<RetrievedChunk>? retrieved = await run.Meter.RunTimedAsync(token => RetrieveAsync(run, presentation, question, options, token), cancellationToken).ConfigureAwait(false);
        if (retrieved is null)
        {
            _ = run.Require(new StructuredAnswer(null, []));
        }

        if (retrieved is not { Count: > 0 })
        {
            return new AnswerResult { Usage = run.Meter.Summary };
        }

        JsonElement answer = run.Require(await RepairLoop.RunAsync(
            options,
            run.Meter,
            PromptTemplate.Answer.Render([], [.. retrieved.Select(static (item, i) => CitedStatement.PieceOf(item.Chunk.Chunk, i + 1)), new("Question", question)]),
            s_responses,
            static value => value.GetProperty("found").GetBoolean() && value.GetProperty("statements").GetArrayLength() == 0
                ? ["/statements: There is no statement although \"found\" is true."]
                : [],
            cancellationToken).ConfigureAwait(false));
        bool isFound = answer.GetProperty("found").GetBoolean();
        HashSet<ElementRef> slides = CitedStatement.SlidesOf(retrieved.Select(static item => item.Chunk.Chunk));
        slides.IntersectWith(existing);
        return new AnswerResult
        {
            IsFound = isFound,
            Statements = isFound ? CitedStatement.Read(answer.GetProperty("statements"), slides) : [],
            Retrieved = retrieved,
            Usage = run.Meter.Summary,
        };
    }

    private static async Task<IReadOnlyList<RetrievedChunk>> RetrieveAsync(FeatureRun run, Presentation presentation, string question, AskOptions options, CancellationToken cancellationToken)
    {
        InMemoryRetriever retriever = options.Retriever
            ?? new InMemoryRetriever(await ChunkEmbedder.EmbedAsync(presentation, options.EmbeddingGenerator!, options.Embedding, run.Meter.Redaction, Feature, () => run.Meter.Summary, cancellationToken).ConfigureAwait(false));
        if (retriever.Count == 0)
        {
            return [];
        }

        IReadOnlyList<ReadOnlyMemory<float>> vectors =
            await EmbeddingBatcher.EmbedAsync([question], options.EmbeddingGenerator!, options.Embedding, run.Meter.Redaction, Feature, () => run.Meter.Summary, cancellationToken).ConfigureAwait(false);
        return retriever.Retrieve(vectors[0], options.MaxChunks);
    }
}
