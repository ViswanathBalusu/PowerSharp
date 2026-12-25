// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Chunking;

namespace PowerSharp.Ai.Embeddings;

/// <summary>Gets the vectors of the chunks of a presentation (FR-AIS-060, T39.13.01).</summary>
internal static class ChunkEmbedder
{
    internal const string Feature = "embedChunks";

    internal static async Task<IReadOnlyList<EmbeddedChunk>> EmbedAsync(
        Presentation presentation,
        IEmbeddingGenerator<string, Embedding<float>> generator,
        EmbedChunksOptions options,
        RedactionMap redaction,
        string feature,
        Func<UsageSummary> usage,
        CancellationToken cancellationToken)
    {
        // A generator refuses an empty text, and nobody would look for one.
        DeckChunk[] chunks = [.. DeckChunker.Chunk(presentation, options.Chunks, cancellationToken).Where(static chunk => !string.IsNullOrWhiteSpace(chunk.Text))];
        IReadOnlyList<ReadOnlyMemory<float>> vectors =
            await EmbeddingBatcher.EmbedAsync([.. chunks.Select(static chunk => chunk.Text)], generator, options, redaction, feature, usage, cancellationToken).ConfigureAwait(false);
        return [.. chunks.Zip(vectors, static (chunk, vector) => new EmbeddedChunk(chunk, vector))];
    }
}
