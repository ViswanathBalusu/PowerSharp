// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text.Json;

namespace PowerSharp.Bench;

/// <summary>One registered benchmark input (FR-NFR-051, FR-NFR-052).</summary>
/// <param name="Id">The ID, such as <c>corpusgen/m-1.pptx</c>.</param>
/// <param name="Sha256">The SHA-256 in lower-case hex that the baselines of this input were measured with.</param>
/// <param name="Bytes">The size.</param>
/// <param name="Source"><c>generated</c>, or for a real-world deck the address it came from.</param>
/// <param name="License">The SPDX license expression.</param>
/// <param name="File">The path below the root of the catalog of a real-world deck; <see langword="null"/> for a generated one.</param>
public sealed record BenchmarkInput(string Id, string Sha256, long Bytes, string Source, string License, string? File = null);

/// <summary>What an input looks like compared with its registration.</summary>
public enum InputState
{
    /// <summary>The bytes are those that were registered.</summary>
    Registered,

    /// <summary>The hash differs: a new baseline starts (FR-NFR-052).</summary>
    Changed,

    /// <summary>The ID is not registered.</summary>
    Unregistered,
}

/// <summary>An input with the hash it has now.</summary>
public sealed record InputCheck(string Id, string Sha256, InputState State);

/// <summary>The registered inputs of the benchmarks (<c>corpus/perf/manifest.json</c>, T35.03.03).</summary>
public sealed class InputCatalog
{
    private readonly SortedDictionary<string, BenchmarkInput> _inputs = new(StringComparer.Ordinal);

    public InputCatalog(IEnumerable<BenchmarkInput> inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        foreach (BenchmarkInput input in inputs)
        {
            if (!_inputs.TryAdd(input.Id, input))
            {
                throw new ArgumentException($"the input '{input.Id}' is registered twice", nameof(inputs));
            }
        }
    }

    public IEnumerable<BenchmarkInput> Inputs => _inputs.Values;

    public static InputCatalog Load(string manifestPath)
    {
        using var document = JsonDocument.Parse(System.IO.File.ReadAllBytes(manifestPath));
        return new InputCatalog(document.RootElement.GetProperty("inputs").EnumerateArray().Select(entry => new BenchmarkInput(
            Text(entry, "id"),
            Text(entry, "sha256"),
            entry.GetProperty("bytes").GetInt64(),
            Text(entry, "source"),
            Text(entry, "license"),
            entry.TryGetProperty("file", out JsonElement file) ? file.GetString() : null)));
    }

    public BenchmarkInput? Find(string id)
    {
        return _inputs.GetValueOrDefault(id);
    }

    /// <summary>Compares the bytes of an input with its registration.</summary>
    public InputCheck Check(string id, ReadOnlySpan<byte> data)
    {
        string hash = Convert.ToHexStringLower(SHA256.HashData(data));
        BenchmarkInput? input = Find(id);
        InputState state = input is null ? InputState.Unregistered : input.Sha256 == hash ? InputState.Registered : InputState.Changed;
        return new InputCheck(id, hash, state);
    }

    /// <summary>Reads a real-world input from below <paramref name="root"/>.</summary>
    /// <exception cref="KeyNotFoundException">The ID is not registered, or is that of a generated input.</exception>
    /// <exception cref="FileNotFoundException">The file is missing: the corpus was not fetched.</exception>
    public byte[] Read(string id, string root)
    {
        BenchmarkInput input = Find(id) ?? throw new KeyNotFoundException($"the input '{id}' is not registered");
        string file = input.File ?? throw new KeyNotFoundException($"the input '{id}' is generated and has no file");
        string path = Path.Combine(root, file);
        return System.IO.File.Exists(path)
            ? System.IO.File.ReadAllBytes(path)
            : throw new FileNotFoundException($"the input '{id}' is missing; fetch the corpus first", path);
    }

    private static string Text(JsonElement entry, string name)
    {
        return entry.GetProperty(name).GetString() ?? throw new InvalidDataException($"'{name}' of an input is null");
    }
}
