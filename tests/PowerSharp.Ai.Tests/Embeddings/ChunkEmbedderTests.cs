// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Embeddings;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-060")]
public sealed class ChunkEmbedderTests
{
    [TestMethod]
    public async Task Embed_GivesEveryChunkItsVectorAndId()
    {
        using Presentation deck = FakeModel.Deck(3);
        _ = deck.Slides[0].AddText("Sales");
        _ = deck.Slides[2].AddText("Costs");
        using var generator = new ScriptedEmbeddingGenerator(3);
        generator.SetVector("Sales", [1, 0, 0]);
        generator.SetVector("Costs", [0, 2, 0]);
        long version = deck.Version;

        IReadOnlyList<EmbeddedChunk> chunks = await PresentationAssistant.EmbedChunksAsync(deck, generator);
        string[] ids = [.. DeckChunker.Chunk(deck).Where(static chunk => chunk.Text.Length > 0).Select(static chunk => chunk.Id)];
        CollectionAssert.AreEqual(ids, chunks.Select(static chunk => chunk.Id).ToArray());
        Assert.HasCount(2, chunks);
        CollectionAssert.AreEqual(new float[] { 1, 0, 0 }, chunks[0].Vector.ToArray());
        CollectionAssert.AreEqual(new float[] { 0, 2, 0 }, chunks[1].Vector.ToArray());
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [Requirement("FR-AIS-071")]
    public async Task Embed_GeneratorFails_IsAnErrorOfTheClient()
    {
        using Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Sales");
        using var generator = new ScriptedEmbeddingGenerator();
        var cause = new HttpRequestException("gone");
        generator.FailNextCall(cause);
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(() => PresentationAssistant.EmbedChunksAsync(deck, generator));
        Assert.AreEqual(AiFailureCause.Client, failure.Cause);
        Assert.AreSame(cause, failure.InnerException);
    }

    [TestMethod]
    public async Task Embed_EmptyDeck_CallsNobody()
    {
        using Presentation deck = FakeModel.Deck();
        using var generator = new ScriptedEmbeddingGenerator();
        Assert.IsEmpty(await PresentationAssistant.EmbedChunksAsync(deck, generator));
        Assert.IsEmpty(generator.Requests);
    }
}
