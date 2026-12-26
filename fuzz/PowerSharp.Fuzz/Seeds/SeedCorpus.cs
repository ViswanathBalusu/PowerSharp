// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;

namespace PowerSharp.Fuzz.Seeds;

/// <summary>
/// The seed corpora on disk (FR-TST-216): <c>fuzz/seeds/&lt;target&gt;/&lt;hash&gt;.bin</c>, one file per seed, named after the first 16
/// hexadecimal characters of the SHA-256 of its content, so the same seed is always the same file and a rebuilt corpus shows only the real
/// changes in a diff. <see cref="SeedBuilder"/> makes the files; <see cref="Load"/> and <see cref="SeededTarget"/> give them to the engine.
/// </summary>
public static class SeedCorpus
{
    /// <summary>The extension of a seed file.</summary>
    public const string FileExtension = ".bin";

    /// <summary>The length of the content hash in a file name.</summary>
    public const int HashLength = 16;

    /// <summary>The largest seed file that <see cref="Load"/> reads; a larger file is a corrupt corpus, not a seed.</summary>
    public const int MaxFileBytes = 1 << 20;

    /// <summary>Finds <c>fuzz/seeds</c> in the folders above the tool or the current directory.</summary>
    /// <returns>The full path, or <see langword="null"/> when there is none.</returns>
    public static string? FindDefaultRoot()
    {
        return FuzzFolders.Find(FuzzFolders.Seeds);
    }

    /// <summary>Gets the name of a seed: the first <see cref="HashLength"/> lowercase hexadecimal characters of the SHA-256 of its content.</summary>
    /// <param name="content">The seed.</param>
    /// <returns>The hash.</returns>
    public static string HashOf(ReadOnlySpan<byte> content)
    {
        return Convert.ToHexStringLower(SHA256.HashData(content))[..HashLength];
    }

    /// <summary>Gets the file name of a seed: its <see cref="HashOf"/> and <see cref="FileExtension"/>.</summary>
    /// <param name="content">The seed.</param>
    /// <returns>The file name.</returns>
    public static string FileNameOf(ReadOnlySpan<byte> content)
    {
        return HashOf(content) + FileExtension;
    }

    /// <summary>Gets the folder of the seeds of a target below a seed root.</summary>
    /// <param name="root">The seed root.</param>
    /// <param name="target">The target name.</param>
    /// <returns>The folder path; it may not exist.</returns>
    /// <exception cref="ArgumentException">The target name is not usable as a folder name.</exception>
    public static string GetDirectory(string root, string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        return Path.Combine(root, FindingLayout.ValidateTargetName(target));
    }

    /// <summary>Reads the seed files of a folder: every <c>*.bin</c> file, in ordinal order of the file names.</summary>
    /// <param name="directory">The folder, <c>fuzz/seeds/&lt;target&gt;</c>.</param>
    /// <returns>The seeds; empty when the folder does not exist.</returns>
    /// <exception cref="InvalidDataException">A seed file is larger than <see cref="MaxFileBytes"/>.</exception>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Load(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        if (!Directory.Exists(directory))
        {
            return [];
        }

        List<ReadOnlyMemory<byte>> seeds = [];
        foreach (string file in Directory.GetFiles(directory, "*" + FileExtension).Order(StringComparer.Ordinal))
        {
            if (!string.Equals(Path.GetExtension(file), FileExtension, StringComparison.Ordinal))
            {
                // A pattern with an extension also matches longer extensions on some platforms (*.bin matches x.bin~).
                continue;
            }

            if (new FileInfo(file).Length > MaxFileBytes)
            {
                throw new InvalidDataException($"The seed file {file} is larger than {MaxFileBytes} bytes.");
            }

            seeds.Add(File.ReadAllBytes(file));
        }

        return seeds;
    }
}

/// <summary>
/// A target with more seeds: the built-in seeds of the target it wraps, then the files of its seed corpus (<see cref="SeedCorpus"/>). The
/// wrapper changes nothing else, so findings, worker processes and the oracle see the same target.
/// </summary>
public sealed class SeededTarget : IFuzzTarget
{
    private readonly IFuzzTarget _inner;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The target.</param>
    /// <param name="extraSeeds">The seeds to run after the built-in ones; seeds that the target has already are left out.</param>
    public SeededTarget(IFuzzTarget inner, IEnumerable<ReadOnlyMemory<byte>> extraSeeds)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(extraSeeds);
        _inner = inner;
        List<ReadOnlyMemory<byte>> seeds = [.. inner.Seeds];
        foreach (ReadOnlyMemory<byte> seed in extraSeeds)
        {
            if (!seeds.Exists(existing => existing.Span.SequenceEqual(seed.Span)))
            {
                seeds.Add(seed);
            }
        }

        Seeds = seeds;
    }

    /// <inheritdoc/>
    public string Name => _inner.Name;

    /// <inheritdoc/>
    public FuzzInputFormat InputFormat => _inner.InputFormat;

    /// <inheritdoc/>
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    /// <inheritdoc/>
    public IReadOnlyList<string> Dictionary => _inner.Dictionary;

    /// <inheritdoc/>
    public bool CheckDeterminism => _inner.CheckDeterminism;

    /// <inheritdoc/>
    public int RequiredInputLength => _inner.RequiredInputLength;

    /// <inheritdoc/>
    public FuzzRunResult Run(ReadOnlySpan<byte> input, Primitives.Operations.OperationScope scope)
    {
        return _inner.Run(input, scope);
    }
}
