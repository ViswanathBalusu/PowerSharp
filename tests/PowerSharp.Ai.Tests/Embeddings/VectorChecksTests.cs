// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai.Embeddings;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Embeddings;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-060")]
public sealed class VectorChecksTests
{
    [TestMethod]
    public async Task Embed_VectorsOfDifferentLength_AreAnError()
    {
        using Presentation deck = Deck();
        using var generator = new FaultyGenerator([1, 0, 0], [1, 0]);
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => PresentationAssistant.EmbedChunksAsync(deck, generator));
        Assert.AreEqual(AiFailureCause.InvalidAnswer, failure.Cause);
        Assert.AreEqual("Vector 1 has 2 dimensions. Expected: 3, as the first one.", failure.Errors.Single());
    }

    [TestMethod]
    public async Task Embed_OtherDimensionsThanAskedFor_AreAnError()
    {
        using Presentation deck = Deck();
        using var generator = new FaultyGenerator([1, 0, 0], [1, 0, 0]);
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.EmbedChunksAsync(deck, generator, new EmbedChunksOptions { Dimensions = 8 }));
        Assert.Contains("Expected: 8", failure.Errors.Single());
    }

    [TestMethod]
    public void FindError_NumbersThatAreNotFinite_AndEmptyVectors()
    {
        Assert.IsNull(VectorChecks.FindError([], null));
        Assert.IsNull(VectorChecks.FindError([new float[] { 1, -2 }], 2));
        Assert.IsNotNull(VectorChecks.FindError([new float[] { 1, float.NaN }], null));
        Assert.IsNotNull(VectorChecks.FindError([new float[] { float.PositiveInfinity }], null));
        Assert.IsNotNull(VectorChecks.FindError([Array.Empty<float>()], null));
    }

    [TestMethod]
    public async Task Normalize_ScalesToTheLengthOne_OnlyWhenAskedFor()
    {
        using Presentation deck = Deck();
        using var generator = new ScriptedEmbeddingGenerator(2);
        generator.SetVector("One", [3, 4]);
        generator.SetVector("Two", [0, 0]);
        IReadOnlyList<EmbeddedChunk> scaled = await PresentationAssistant.EmbedChunksAsync(deck, generator, new EmbedChunksOptions { Normalize = true });
        CollectionAssert.AreEqual((float[])[0.6f, 0.8f], scaled[0].Vector.ToArray());
        CollectionAssert.AreEqual((float[])[0f, 0f], scaled[1].Vector.ToArray());
        CollectionAssert.AreEqual((float[])[3f, 4f], (await PresentationAssistant.EmbedChunksAsync(deck, generator))[0].Vector.ToArray());
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck(2);
        _ = deck.Slides[0].AddText("One");
        _ = deck.Slides[1].AddText("Two");
        return deck;
    }

    // The scripted generator of the kit refuses to give vectors of a wrong length, so this one does.
    private sealed class FaultyGenerator(params float[][] vectors) : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(vectors.Select(static vector => new Embedding<float>(vector))));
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
