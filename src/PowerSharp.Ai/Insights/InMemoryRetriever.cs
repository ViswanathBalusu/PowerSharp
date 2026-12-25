// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Ai.Embeddings;

namespace PowerSharp.Ai;

/// <summary>A chunk that was found, with how well it matches.</summary>
/// <param name="Chunk">The chunk.</param>
/// <param name="Score">The cosine of the angle between the vectors: 1 for the best match, 0 for none.</param>
public sealed record RetrievedChunk(EmbeddedChunk Chunk, double Score);

/// <summary>
/// Finds the chunks of a presentation that are closest to a vector, by looking at all of them (FR-AIS-191, T39.12.03). That is fast enough for the chunks of many presentations; use a vector
/// store for a large collection.
/// </summary>
/// <remarks>The object does not change, so several threads can use it at the same time.</remarks>
public sealed class InMemoryRetriever
{
    /// <summary>How many chunks <see cref="Retrieve"/> gives unless the caller says otherwise.</summary>
    public const int DefaultCount = 6;

    private readonly EmbeddedChunk[] _chunks;

    /// <summary>Initializes a retriever.</summary>
    /// <param name="chunks">The chunks, as <see cref="PresentationAssistant.EmbedChunksAsync"/> gives them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="chunks"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The vectors have different numbers of dimensions, none, or numbers that are not finite.</exception>
    public InMemoryRetriever(IEnumerable<EmbeddedChunk> chunks)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        _chunks = [.. chunks];
        if (VectorChecks.FindError([.. _chunks.Select(static chunk => chunk.Vector)], null) is { } error)
        {
            throw new ArgumentException(error, nameof(chunks));
        }
    }

    /// <summary>Gets how many chunks there are.</summary>
    public int Count => _chunks.Length;

    /// <summary>Finds the best matches.</summary>
    /// <param name="query">The vector of the question, made by the same model as those of the chunks.</param>
    /// <param name="count">How many chunks to give at most.</param>
    /// <returns>The chunks, the best first; chunks that match equally well stay in the order of the presentation.</returns>
    /// <exception cref="ArgumentException"><paramref name="query"/> has another number of dimensions than the chunks, or a number that is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than 1.</exception>
    public IReadOnlyList<RetrievedChunk> Retrieve(ReadOnlyMemory<float> query, int count = DefaultCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        if (_chunks.Length == 0)
        {
            return [];
        }

        int dimensions = _chunks[0].Vector.Length;
        if (query.Length != dimensions)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The vector of the question has {query.Length} dimensions and those of the chunks have {dimensions}. Use the same model for both."), nameof(query));
        }

        if (VectorChecks.FindError([query], null) is { } error)
        {
            throw new ArgumentException(error, nameof(query));
        }

        return [.. _chunks.Select(chunk => new RetrievedChunk(chunk, VectorChecks.Cosine(chunk.Vector.Span, query.Span))).OrderByDescending(static item => item.Score).Take(count)];
    }
}
