// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Primitives;

namespace PowerSharp.Ai;

/// <summary>The options of <see cref="PresentationAssistant.EmbedChunksAsync"/> (spec 39 section 5, FR-AIS-060, FR-AIS-192).</summary>
public sealed record EmbedChunksOptions : OptionsBase
{
    /// <summary>Gets how the presentation is cut into chunks: one for each slide unless it is set.</summary>
    public ChunkOptions Chunks { get; init; } = new();

    /// <summary>
    /// Gets how many texts go into one call, 64 unless it is set. The interface of a generator does not tell its limit, so set this to a smaller number for one that takes fewer.
    /// </summary>
    public int MaxBatchSize { get; init; } = 64;

    /// <summary>Gets how many dimensions the vectors have to have, or <see langword="null"/> for whatever the generator gives. The generator is asked for this number, and the answer is checked.</summary>
    public int? Dimensions { get; init; }

    /// <summary>Gets a value indicating whether every vector is scaled to the length 1, for a store that compares vectors by their dot product.</summary>
    public bool Normalize { get; init; }

    /// <summary>Gets the ID of the model, or <see langword="null"/> for the default of the generator.</summary>
    public string? ModelId { get; init; }

    /// <summary>Gets what finds personal data in the texts, or <see langword="null"/> to send texts as they are. The vectors are then those of the texts with placeholders (FR-AIS-203).</summary>
    public IRedactor? Redactor { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Chunks, nameof(Chunks));
        RequireAtLeast(MaxBatchSize, 1, nameof(MaxBatchSize));
        if (Dimensions is { } dimensions)
        {
            RequireAtLeast(dimensions, 1, nameof(Dimensions));
        }

        if (ModelId is not null && string.IsNullOrWhiteSpace(ModelId))
        {
            ThrowInvalid(nameof(ModelId), "ModelId must not be empty.");
        }
    }

    /// <summary>Makes the settings of the calls.</summary>
    internal EmbeddingGenerationOptions? CreateOptions()
    {
        return Dimensions is null && ModelId is null ? null : new EmbeddingGenerationOptions { Dimensions = Dimensions, ModelId = ModelId };
    }
}

/// <summary>A chunk of a presentation with its vector.</summary>
/// <param name="Chunk">The chunk.</param>
/// <param name="Vector">The vector of its text.</param>
public sealed record EmbeddedChunk(DeckChunk Chunk, ReadOnlyMemory<float> Vector)
{
    /// <summary>Gets the ID of the chunk, which stays the same as long as the presentation keeps the slide (chapter 38 section 10).</summary>
    public string Id => Chunk.Id;
}
