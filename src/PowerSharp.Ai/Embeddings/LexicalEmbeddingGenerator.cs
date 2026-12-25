// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.Embeddings;

/// <summary>
/// Makes vectors of the words of a text without a model, so that questions about a deck can be answered where no embedding generator is configured: texts that share words, or parts of
/// words, are close to each other. It finds no synonyms. The same text gives the same vector on every machine, and nothing leaves the process.
/// </summary>
internal sealed class LexicalEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    private const int Dimensions = 1_024;
    private const int PartLength = 4;

    // A whole word says more than a part of one.
    private const float WordWeight = 3;

    private LexicalEmbeddingGenerator()
    {
    }

    internal static LexicalEmbeddingGenerator Instance { get; } = new();

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(values.Select(static text => new Embedding<float>(VectorOf(text)))));
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
        // There is nothing to release.
    }

    private static float[] VectorOf(string text)
    {
        float[] vector = new float[Dimensions];
        var word = new StringBuilder();
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                _ = word.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else
            {
                Add();
            }
        }

        Add();
        return vector;

        void Add()
        {
            string found = word.ToString();
            _ = word.Clear();
            if (found.Length == 0)
            {
                return;
            }

            vector[IndexOf(found)] += WordWeight;

            // Parts join the forms of a word, and find words in a script that writes no spaces.
            bool isDense = found[0] >= '\u2E80';
            int length = isDense ? 2 : PartLength;
            for (int i = 0; i + length <= found.Length; i++)
            {
                vector[IndexOf(found.AsSpan(i, length))]++;
            }
        }
    }

    // FNV-1a: string.GetHashCode is another one in every process.
    private static int IndexOf(ReadOnlySpan<char> text)
    {
        uint hash = 2_166_136_261;
        foreach (char c in text)
        {
            hash = unchecked((hash ^ c) * 16_777_619);
        }

        return (int)(hash % Dimensions);
    }
}
