// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Insights;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-191")]
public sealed class InMemoryRetrieverTests
{
    [TestMethod]
    public void Retrieve_RanksByTheAngle_AndNotByTheLength()
    {
        var retriever = new InMemoryRetriever([Chunk(0, 10, 10), Chunk(1, 0, 5), Chunk(2, 1, 0), Chunk(3, -1, 0)]);
        IReadOnlyList<RetrievedChunk> found = retriever.Retrieve(new float[] { 2, 0 });
        CollectionAssert.AreEqual((string[])["2", "0", "1", "3"], found.Select(static item => item.Chunk.Id).ToArray());
        Assert.AreEqual(1, found[0].Score, 1e-9);
        Assert.AreEqual(Math.Sqrt(0.5), found[1].Score, 1e-6);
        Assert.AreEqual(0, found[2].Score, 1e-9);
        Assert.AreEqual(-1, found[3].Score, 1e-9);
    }

    [TestMethod]
    public void Retrieve_GivesSixByDefault_AndEqualOnesInOrder()
    {
        var retriever = new InMemoryRetriever(Enumerable.Range(0, 9).Select(static i => Chunk(i, 1, 1)));
        CollectionAssert.AreEqual((string[])["0", "1", "2", "3", "4", "5"], retriever.Retrieve(new float[] { 1, 1 }).Select(static item => item.Chunk.Id).ToArray());
        Assert.HasCount(2, retriever.Retrieve(new float[] { 1, 1 }, 2));
        Assert.AreEqual(9, retriever.Count);
    }

    [TestMethod]
    public void Vectors_ThatCannotBeCompared_AreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new InMemoryRetriever([Chunk(0, 1), Chunk(1, 1, 2)]));
        var retriever = new InMemoryRetriever([Chunk(0, 1, 2)]);
        _ = Assert.ThrowsExactly<ArgumentException>(() => retriever.Retrieve(new float[] { 1 }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => retriever.Retrieve(new float[] { 1, float.NaN }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => retriever.Retrieve(new float[] { 1, 2 }, 0));
        Assert.IsEmpty(new InMemoryRetriever([]).Retrieve(new float[] { 1 }));
    }

    private static EmbeddedChunk Chunk(int id, params float[] vector)
    {
        return new EmbeddedChunk(new DeckChunk { Id = id.ToString(CultureInfo.InvariantCulture), Text = "Text", Metadata = new ChunkMetadata() }, vector);
    }
}
