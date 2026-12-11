// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.AI;
using PowerSharp.Testing;

namespace PowerSharp.Ai.TestKit.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-005")]
public sealed class ScriptedEmbeddingGeneratorTests
{
    private static float Norm(ReadOnlyMemory<float> vector)
    {
        return MathF.Sqrt(Dot(vector.Span, vector.Span));
    }

    private static float Dot(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        float sum = 0;
        for (int i = 0; i < left.Length; i++)
        {
            sum += left[i] * right[i];
        }

        return sum;
    }

    [TestMethod]
    public async Task GenerateAsync_SameText_GivesTheSameVectorEveryTime()
    {
        using var generator = new ScriptedEmbeddingGenerator();

        GeneratedEmbeddings<Embedding<float>> first = await generator.GenerateAsync(["otters"]);
        GeneratedEmbeddings<Embedding<float>> second = await generator.GenerateAsync(["otters"]);

        CollectionAssert.AreEqual(first[0].Vector.ToArray(), second[0].Vector.ToArray());
    }

    [TestMethod]
    public void ComputeVector_OneBlock_FollowsTheDocumentedAlgorithm()
    {
        // The algorithm of the class remarks, computed again here independently: block i is SHA-256(utf8(text) || uint32-be(i)),
        // each 4 bytes are a component word / 2^32 * 2 - 1, and the vector is scaled to unit length. Pinning it protects
        // every test and recording that relies on the numbers.
        byte[] input = [.. Encoding.UTF8.GetBytes("otters"), 0, 0, 0, 0];
        byte[] hash = SHA256.HashData(input);
        double[] raw = new double[8];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = (BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(i * 4, 4)) / 4294967296.0 * 2.0) - 1.0;
        }

        double norm = Math.Sqrt(raw.Sum(static value => value * value));

        float[] vector = ScriptedEmbeddingGenerator.ComputeVector("otters", 8);

        for (int i = 0; i < raw.Length; i++)
        {
            Assert.AreEqual((float)(raw[i] / norm), vector[i], $"component {i}");
        }
    }

    [TestMethod]
    public void ComputeVector_SecondBlock_UsesTheNextCounter()
    {
        byte[] input = [.. Encoding.UTF8.GetBytes("otters"), 0, 0, 0, 1];
        byte[] hash = SHA256.HashData(input);
        double raw8 = (BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(0, 4)) / 4294967296.0 * 2.0) - 1.0;
        float[] nine = ScriptedEmbeddingGenerator.ComputeVector("otters", 9);
        float[] eight = ScriptedEmbeddingGenerator.ComputeVector("otters", 8);

        // Component 8 is the first word of block 1; the first eight components keep their direction (only the length differs).
        double sumEight = eight.Sum(static value => (double)value * value);
        Assert.AreEqual(1.0, sumEight, 1e-5);
        Assert.AreEqual(Math.Sign(raw8), Math.Sign(nine[8]));
        Assert.AreEqual(1f, Norm(nine), 1e-5f);
    }

    [TestMethod]
    public async Task GenerateAsync_DifferentTexts_GiveDifferentVectors()
    {
        using var generator = new ScriptedEmbeddingGenerator(dimensions: 64);

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["otters", "beavers"]);

        CollectionAssert.AreNotEqual(embeddings[0].Vector.ToArray(), embeddings[1].Vector.ToArray());
        float similarity = Dot(embeddings[0].Vector.Span, embeddings[1].Vector.Span);
        Assert.IsLessThan(0.9f, MathF.Abs(similarity));
    }

    [TestMethod]
    public async Task GenerateAsync_Vectors_HaveUnitLength()
    {
        using var generator = new ScriptedEmbeddingGenerator(dimensions: 100);

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["", "a", "a much longer text with several words"]);

        foreach (Embedding<float> embedding in embeddings)
        {
            Assert.AreEqual(1f, Norm(embedding.Vector), 1e-5f);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(384)]
    public async Task GenerateAsync_ConfiguredDimensions_AreUsed(int dimensions)
    {
        using var generator = new ScriptedEmbeddingGenerator(dimensions);

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["x"]);

        Assert.AreEqual(dimensions, embeddings[0].Vector.Length);
        Assert.AreEqual(dimensions, generator.Dimensions);
        Assert.AreEqual(1f, Norm(embeddings[0].Vector), 1e-5f);
    }

    [TestMethod]
    public async Task GenerateAsync_OptionsDimensions_OverrideTheConfiguredOnes()
    {
        using var generator = new ScriptedEmbeddingGenerator(dimensions: 16);

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["x"], new EmbeddingGenerationOptions { Dimensions = 5, ModelId = "other" });

        Assert.AreEqual(5, embeddings[0].Vector.Length);
        Assert.AreEqual("other", embeddings[0].ModelId);
    }

    [TestMethod]
    public async Task GenerateAsync_SeveralTexts_KeepTheOrderAndTheModelId()
    {
        using var generator = new ScriptedEmbeddingGenerator(modelId: "m-test");

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["b", "a", "b"]);

        Assert.HasCount(3, embeddings);
        CollectionAssert.AreEqual(embeddings[0].Vector.ToArray(), embeddings[2].Vector.ToArray());
        CollectionAssert.AreEqual(ScriptedEmbeddingGenerator.ComputeVector("a", generator.Dimensions), embeddings[1].Vector.ToArray());
        Assert.AreEqual("m-test", embeddings[1].ModelId);
        Assert.IsNull(embeddings[1].CreatedAt);
    }

    [TestMethod]
    public async Task GenerateAsync_NoTexts_ReturnsNoEmbeddings()
    {
        using var generator = new ScriptedEmbeddingGenerator();

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync([]);

        Assert.IsEmpty(embeddings);
    }

    [TestMethod]
    public async Task GenerateAsync_NonAsciiText_IsHashedAsUtf8()
    {
        using var generator = new ScriptedEmbeddingGenerator();

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["Fischotter \U0001F9A6"]);

        CollectionAssert.AreEqual(ScriptedEmbeddingGenerator.ComputeVector("Fischotter \U0001F9A6", generator.Dimensions), embeddings[0].Vector.ToArray());
    }

    [TestMethod]
    public async Task SetVector_PinnedText_ReturnsThePinnedVector()
    {
        using ScriptedEmbeddingGenerator generator = new ScriptedEmbeddingGenerator(dimensions: 3).SetVector("pinned", 1f, 0f, 0f);

        GeneratedEmbeddings<Embedding<float>> embeddings = await generator.GenerateAsync(["pinned", "free"]);

        Assert.AreEqual("1,0,0", string.Join(",", embeddings[0].Vector.ToArray()));
        Assert.AreEqual(3, embeddings[1].Vector.Length);
    }

    [TestMethod]
    public async Task GenerateAsync_PinnedVectorOfTheWrongLength_Fails()
    {
        using ScriptedEmbeddingGenerator generator = new ScriptedEmbeddingGenerator(dimensions: 4).SetVector("pinned", 1f, 0f);

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => generator.GenerateAsync(["pinned"]));

        Assert.Contains("pinned", exception.Message);
        Assert.Contains("2 dimensions", exception.Message);
    }

    [TestMethod]
    public async Task GenerateAsync_Calls_AreRecorded()
    {
        using var generator = new ScriptedEmbeddingGenerator();

        await generator.GenerateAsync(["a", "b"]);
        await generator.GenerateAsync(["c"]);

        Assert.HasCount(2, generator.Requests);
        Assert.AreEqual("a,b", string.Join(",", generator.Requests[0]));
        Assert.AreEqual(3, generator.EmbeddedTextCount);
    }

    [TestMethod]
    public async Task FailNextCall_ThrowsOnceAndThenRecovers()
    {
        using ScriptedEmbeddingGenerator generator = new ScriptedEmbeddingGenerator().FailNextCall(new InvalidOperationException("quota"));

        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => generator.GenerateAsync(["a"]));
        GeneratedEmbeddings<Embedding<float>> recovered = await generator.GenerateAsync(["a"]);

        Assert.AreEqual("quota", exception.Message);
        Assert.HasCount(1, recovered);
        Assert.HasCount(2, generator.Requests);
    }

    [TestMethod]
    public async Task GenerateAsync_CancelledToken_ReturnsACancelledTask()
    {
        using var generator = new ScriptedEmbeddingGenerator();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<TaskCanceledException>(() => generator.GenerateAsync(["a"], cancellationToken: cancellation.Token));
    }

    [TestMethod]
    public void GetService_Metadata_ReportsTheModelAndDimensions()
    {
        using var generator = new ScriptedEmbeddingGenerator(dimensions: 12, modelId: "m-1");

        EmbeddingGeneratorMetadata? metadata = generator.GetService<EmbeddingGeneratorMetadata>();

        Assert.IsNotNull(metadata);
        Assert.AreEqual("m-1", metadata.DefaultModelId);
        Assert.AreEqual(12, metadata.DefaultModelDimensions);
        Assert.AreEqual(ScriptedEmbeddingGenerator.ProviderName, metadata.ProviderName);
        Assert.AreSame(generator, generator.GetService<IEmbeddingGenerator<string, Embedding<float>>>());
        Assert.IsNull(generator.GetService(typeof(EmbeddingGeneratorMetadata), "key"));
    }

    [TestMethod]
    public void Constructor_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScriptedEmbeddingGenerator(dimensions: 0));
        Assert.Throws<ArgumentException>(() => new ScriptedEmbeddingGenerator(modelId: ""));
    }
}
