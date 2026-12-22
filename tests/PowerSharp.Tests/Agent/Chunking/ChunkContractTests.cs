// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Chunking;

/// <summary>The chunk contracts and options (T38.09.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-080")]
public sealed class ChunkContractTests
{
    [TestMethod]
    public void Chunk_RoundTripsThroughJson()
    {
        const string json =
            """{"id":"c1","text":"Plan","metadata":{"deckTitle":"Deck","slideId":256,"slideIndex":0,"section":"Data","refs":["slide:256/shape:2"],"language":"en-US"}}""";

        var chunk = DeckChunk.FromJson(json);

        Assert.AreEqual(ElementRef.Parse("slide:256/shape:2"), Assert.ContainsSingle(chunk.Metadata.Refs));
        Assert.AreEqual(256u, chunk.Metadata.SlideId);
        Assert.AreEqual(json, chunk.ToJson());
    }

    [TestMethod]
    public void Options_DefaultToOneChunkPerSlideWithNotes()
    {
        var options = new ChunkOptions();

        Assert.AreEqual(ChunkStrategy.Slide, options.Strategy);
        Assert.IsNull(options.MaxTokens);
        Assert.IsTrue(options.IncludeNotes);
    }
}
