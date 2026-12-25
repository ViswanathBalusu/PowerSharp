// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.Embeddings;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Embeddings;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-192")]
public sealed class EmbeddingBatcherTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Embed_KeepsToTheLimit_AndToTheOrder()
    {
        string[] texts = [.. Enumerable.Range(0, 11).Select(static i => "Text " + i.ToString(CultureInfo.InvariantCulture))];
        using var generator = new ScriptedEmbeddingGenerator(2);
        for (int i = 0; i < texts.Length; i++)
        {
            generator.SetVector(texts[i], [i, 1]);
        }

        IReadOnlyList<ReadOnlyMemory<float>> vectors = await EmbedAsync(texts, generator, new EmbedChunksOptions { MaxBatchSize = 4 });
        CollectionAssert.AreEqual((int[])[4, 4, 3], generator.Requests.Select(static request => request.Count).ToArray());
        CollectionAssert.AreEqual(Enumerable.Range(0, 11).Select(static i => (float)i).ToArray(), vectors.Select(static vector => vector.Span[0]).ToArray());
    }

    [TestMethod]
    public async Task Embed_VectorMissing_IsAnError()
    {
        using var generator = new Short();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => EmbedAsync(["a", "b"], generator, new EmbedChunksOptions()));
        Assert.AreEqual(AiFailureCause.InvalidAnswer, failure.Cause);
        Assert.Contains("1 vectors for 2 texts", failure.Errors.Single());
    }

    private Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(string[] texts, IEmbeddingGenerator<string, Embedding<float>> generator, EmbedChunksOptions options)
    {
        return EmbeddingBatcher.EmbedAsync(texts, generator, options, new RedactionMap(null), "test", static () => UsageSummary.Empty, TestContext.CancellationToken);
    }

    private sealed class Short : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>([new Embedding<float>(new float[] { 1 })]));
        }

        public object? GetService(Type serviceType, object? serviceKey = null)
        {
            return null;
        }

        public void Dispose()
        {
        }
    }
}
