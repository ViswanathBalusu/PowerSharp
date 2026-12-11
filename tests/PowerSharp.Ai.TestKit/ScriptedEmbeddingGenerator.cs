// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// A deterministic fake <see cref="IEmbeddingGenerator{TInput, TEmbedding}"/> for tests of the AI features (T39.16.03, TR-AIS-005),
/// the counterpart of <see cref="ScriptedChatClient"/>. It never touches the network, the clock or a random source.
/// </summary>
/// <remarks>
/// <para>
/// The vector of a text is derived from the SHA-256 hash of its UTF-8 bytes: block <c>i</c> of the stream is
/// <c>SHA-256(utf8(text) || uint32-big-endian(i))</c>, every four bytes become a component in [-1, 1), and the vector is scaled to unit length. The same
/// text therefore always gives the same vector, on every machine and in every run, and different texts give different, practically
/// uncorrelated vectors, so similarity searches over them behave as for a real model without any meaning in the numbers. The number of
/// dimensions is configurable; <see cref="EmbeddingGenerationOptions.Dimensions"/> of a request overrides it.
/// </para>
/// <para>
/// A test can pin the vector of a text with <see cref="SetVector"/> (for example to make two texts similar), make the next call fail with
/// <see cref="FailNextCall"/>, and read every text that was embedded from <see cref="Requests"/>. The generator is safe to call from several threads.
/// </para>
/// </remarks>
public sealed class ScriptedEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    /// <summary>The number of dimensions of a vector unless the generator was created with another.</summary>
    public const int DefaultDimensions = 32;

    /// <summary>The model ID that the generator reports and stamps on its embeddings unless it was created with another.</summary>
    public const string DefaultModelId = "scripted-embedding-model";

    /// <summary>The provider name that <see cref="EmbeddingGeneratorMetadata.ProviderName"/> reports.</summary>
    public const string ProviderName = "PowerSharp.Ai.TestKit";

    private readonly EmbeddingGeneratorMetadata _metadata;
    private readonly object _gate = new();
    private readonly Dictionary<string, float[]> _pinned = new(StringComparer.Ordinal);
    private readonly List<IReadOnlyList<string>> _requests = [];
    private Exception? _nextFailure;

    /// <summary>Initializes a generator.</summary>
    /// <param name="dimensions">The default number of dimensions of every vector; at least 1.</param>
    /// <param name="modelId">The model ID that the generator reports.</param>
    public ScriptedEmbeddingGenerator(int dimensions = DefaultDimensions, string modelId = DefaultModelId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dimensions, 1);
        ArgumentException.ThrowIfNullOrEmpty(modelId);
        Dimensions = dimensions;
        ModelId = modelId;
        _metadata = new EmbeddingGeneratorMetadata(ProviderName, providerUri: null, defaultModelId: modelId, defaultModelDimensions: dimensions);
    }

    /// <summary>Gets the default number of dimensions of a vector.</summary>
    public int Dimensions { get; }

    /// <summary>Gets the model ID that the generator reports.</summary>
    public string ModelId { get; }

    /// <summary>Gets the calls received so far: for each call the texts it asked for, in order.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Gets the number of texts embedded so far, across all calls.</summary>
    public int EmbeddedTextCount
    {
        get
        {
            lock (_gate)
            {
                return _requests.Sum(static request => request.Count);
            }
        }
    }

    /// <summary>
    /// Computes the deterministic vector of a text without recording a call. The result has unit length.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="dimensions">The number of components; at least 1.</param>
    /// <returns>The normalized vector.</returns>
    public static float[] ComputeVector(string text, int dimensions)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(dimensions, 1);

        byte[] textBytes = Encoding.UTF8.GetBytes(text);
        byte[] block = new byte[textBytes.Length + sizeof(uint)];
        textBytes.CopyTo(block, 0);
        double[] raw = new double[dimensions];
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        const int ComponentsPerBlock = SHA256.HashSizeInBytes / sizeof(uint);
        double sumOfSquares = 0;
        for (int i = 0; i < dimensions; i++)
        {
            int blockIndex = i / ComponentsPerBlock;
            if (i % ComponentsPerBlock == 0)
            {
                BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(textBytes.Length), (uint)blockIndex);
                SHA256.HashData(block, hash);
            }

            uint word = BinaryPrimitives.ReadUInt32BigEndian(hash.Slice(i % ComponentsPerBlock * sizeof(uint), sizeof(uint)));

            // word / 2^32 is exact in a double, so the component is the same on every platform.
            raw[i] = (word / 4294967296.0 * 2.0) - 1.0;
            sumOfSquares += raw[i] * raw[i];
        }

        float[] vector = new float[dimensions];
        if (sumOfSquares == 0)
        {
            vector[0] = 1f;
            return vector;
        }

        double norm = Math.Sqrt(sumOfSquares);
        for (int i = 0; i < dimensions; i++)
        {
            vector[i] = (float)(raw[i] / norm);
        }

        return vector;
    }

    /// <summary>Pins the vector that a text gets, whatever the dimensions of the request. Use it to make texts similar or to plant a known nearest neighbour.</summary>
    /// <param name="text">The text, compared ordinally.</param>
    /// <param name="vector">The vector, returned as given (it is not normalized); its length must equal the dimensions of every request that embeds the text.</param>
    /// <returns>This generator.</returns>
    public ScriptedEmbeddingGenerator SetVector(string text, params float[] vector)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(vector);
        ArgumentOutOfRangeException.ThrowIfZero(vector.Length);
        lock (_gate)
        {
            _pinned[text] = [.. vector];
        }

        return this;
    }

    /// <summary>Makes the next call fail with the given exception; later calls work again.</summary>
    /// <param name="exception">The exception, thrown as the fault of the task.</param>
    /// <returns>This generator.</returns>
    public ScriptedEmbeddingGenerator FailNextCall(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        lock (_gate)
        {
            _nextFailure = exception;
        }

        return this;
    }

    /// <inheritdoc />
    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);
        string[] texts = [.. values];
        int dimensions = options?.Dimensions ?? Dimensions;
        string modelId = options?.ModelId ?? ModelId;
        if (dimensions < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), dimensions, "The dimensions of an embedding request must be at least 1.");
        }

        Exception? failure;
        float[]?[] pinned;
        lock (_gate)
        {
            _requests.Add(texts);
            failure = _nextFailure;
            _nextFailure = null;
            pinned = [.. texts.Select(text => _pinned.TryGetValue(text, out float[]? vector) ? vector : null)];
        }

        if (failure is not null)
        {
            return Task.FromException<GeneratedEmbeddings<Embedding<float>>>(failure);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<GeneratedEmbeddings<Embedding<float>>>(cancellationToken);
        }

        var embeddings = new GeneratedEmbeddings<Embedding<float>>(texts.Length);
        for (int i = 0; i < texts.Length; i++)
        {
            float[] vector = pinned[i] ?? ComputeVector(texts[i], dimensions);
            if (pinned[i] is not null && vector.Length != dimensions)
            {
                return Task.FromException<GeneratedEmbeddings<Embedding<float>>>(new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"ScriptedEmbeddingGenerator: the pinned vector of \"{texts[i]}\" has {vector.Length} dimensions but the request asks for {dimensions}.")));
            }

            embeddings.Add(new Embedding<float>(vector) { ModelId = modelId });
        }

        return Task.FromResult(embeddings);
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(EmbeddingGeneratorMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing to release.
    }
}
