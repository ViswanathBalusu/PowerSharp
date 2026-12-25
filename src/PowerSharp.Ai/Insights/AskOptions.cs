// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.AskAsync"/> (spec 39 section 5, FR-AIS-191).</summary>
public sealed record AskOptions : AiFeatureOptions
{
    /// <summary>Gets the generator that makes the vectors of the question and of the presentation. It belongs to the caller and is not disposed.</summary>
    public IEmbeddingGenerator<string, Embedding<float>>? EmbeddingGenerator { get; init; }

    /// <summary>Gets how the presentation is cut and embedded, and the settings of the generator for the question.</summary>
    public EmbedChunksOptions Embedding { get; init; } = new();

    /// <summary>
    /// Gets the chunks of the presentation when it was embedded before, or <see langword="null"/> to embed it now. Keep the result of
    /// <see cref="PresentationAssistant.EmbedChunksAsync"/> for several questions about the same presentation, and make it again when the presentation has changed.
    /// </summary>
    public InMemoryRetriever? Retriever { get; init; }

    /// <summary>Gets how many chunks the model gets to answer from, 6 unless it is set.</summary>
    public int MaxChunks { get; init; } = InMemoryRetriever.DefaultCount;

    /// <inheritdoc/>
    public override void Validate()
    {
        base.Validate();
        if (EmbeddingGenerator is null)
        {
            ThrowInvalid(nameof(EmbeddingGenerator), "The feature needs a generator that makes the vectors.");
        }

        RequireNotNull(Embedding, nameof(Embedding));
        Embedding.Validate();
        RequireAtLeast(MaxChunks, 1, nameof(MaxChunks));
    }
}

/// <summary>The result of <see cref="PresentationAssistant.AskAsync"/>.</summary>
public sealed record AnswerResult : AiFeatureResult
{
    /// <summary>Gets a value indicating whether the presentation has the answer. When it has not, there are no statements.</summary>
    public bool IsFound { get; init; }

    /// <summary>Gets the answer, statement by statement.</summary>
    public IReadOnlyList<CitedStatement> Statements { get; init; } = [];

    /// <summary>Gets the text of the answer; empty when the presentation does not have it.</summary>
    public string Text => string.Join(' ', Statements.Select(static statement => statement.Text));

    /// <summary>Gets the chunks that the model was given, the best match first.</summary>
    public IReadOnlyList<RetrievedChunk> Retrieved { get; init; } = [];
}
