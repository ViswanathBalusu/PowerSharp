// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.Embeddings;

/// <summary>Gets the vectors of many texts in calls that are small enough for the generator, in the order of the texts (FR-AIS-192, T39.13.02).</summary>
internal static class EmbeddingBatcher
{
    /// <summary>Gets the vectors.</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="generator">The generator of the caller.</param>
    /// <param name="options">The options.</param>
    /// <param name="redaction">The placeholders of the run.</param>
    /// <param name="feature">The name of the feature, for the exception.</param>
    /// <param name="usage">Gets what the feature has used, for the exception.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>One vector for each text.</returns>
    /// <exception cref="PowerSharpAiException">A call failed, or its answer cannot be the vectors of the texts.</exception>
    internal static async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(
        IReadOnlyList<string> texts,
        IEmbeddingGenerator<string, Embedding<float>> generator,
        EmbedChunksOptions options,
        RedactionMap redaction,
        string feature,
        Func<UsageSummary> usage,
        CancellationToken cancellationToken)
    {
        var vectors = new List<ReadOnlyMemory<float>>(texts.Count);
        foreach (string[] batch in texts.Select(redaction.Redact).Chunk(options.MaxBatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            GeneratedEmbeddings<Embedding<float>> made;
            EmbeddingGenerationOptions? settings = options.CreateOptions();
            using AiTelemetry.CallSpan span = AiTelemetry.StartEmbeddings(generator, settings);
            try
            {
                made = await generator.GenerateAsync(batch, settings, cancellationToken).ConfigureAwait(false);
                span.End(made.Usage);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                span.Fail(exception);
                throw new PowerSharpAiException(feature, AiFailureCause.Client, usage(), innerException: exception);
            }

            // A vector that is missing would give every later chunk the vector of another one.
            if (made.Count != batch.Length)
            {
                throw Invalid(string.Create(CultureInfo.InvariantCulture, $"The generator gave {made.Count} vectors for {batch.Length} texts."));
            }

            vectors.AddRange(made.Select(static item => item.Vector));
        }

        return VectorChecks.FindError(vectors, options.Dimensions) is { } error
            ? throw Invalid(error)
            : options.Normalize ? [.. vectors.Select(VectorChecks.Normalize)] : vectors;

        PowerSharpAiException Invalid(string message)
        {
            return new PowerSharpAiException(feature, AiFailureCause.InvalidAnswer, usage(), errors: [message]);
        }
    }
}
