// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// The baselines of the corpus: the manifests in <c>corpus/baselines</c>, and the images by their hash in the corpus cache and the corpus store, never in git
/// (FR-TST-146, T36.04.04).
/// </summary>
public sealed class BaselineStore
{
    private readonly string _root;
    private readonly string? _store;
    private readonly SortedDictionary<string, BaselineManifest> _manifests = new(StringComparer.Ordinal);

    private BaselineStore(string root, string? store)
    {
        _root = root;
        _store = store;
    }

    /// <summary>Gets the manifests by group.</summary>
    public IReadOnlyDictionary<string, BaselineManifest> Manifests => _manifests;

    /// <summary>Gets the folder of the manifests.</summary>
    public string ManifestDirectory => Path.Combine(_root, "corpus", "baselines");

    /// <summary>Opens the baselines of a repository.</summary>
    /// <param name="repositoryRoot">The root of the repository.</param>
    /// <param name="storeDirectory">The folder of the corpus store, or <see langword="null"/> to use the cache <c>corpus/.cache</c> only.</param>
    /// <returns>The store.</returns>
    /// <exception cref="InvalidDataException">A manifest is damaged.</exception>
    public static BaselineStore Open(string repositoryRoot, string? storeDirectory = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(repositoryRoot);
        BaselineStore store = new(Path.GetFullPath(repositoryRoot), string.IsNullOrEmpty(storeDirectory) ? null : Path.GetFullPath(storeDirectory));
        if (Directory.Exists(store.ManifestDirectory))
        {
            foreach (string path in Directory.EnumerateFiles(store.ManifestDirectory, "*.json").Where(static path => !path.EndsWith(".schema.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            {
                try
                {
                    store._manifests.Add(Path.GetFileNameWithoutExtension(path), BaselineManifest.Parse(File.ReadAllText(path)));
                }
                catch (System.Text.Json.JsonException exception)
                {
                    throw new InvalidDataException($"{path} is no baseline manifest: {exception.Message}", exception);
                }
            }
        }

        return store;
    }

    /// <summary>Finds the baselines of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Both kinds; <see langword="null"/> for a kind that does not exist.</returns>
    public (BaselineEntry? Truth, BaselineEntry? Regression) Find(VisualPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        BaselineEntry[] entries = _manifests.TryGetValue(page.Group, out BaselineManifest? manifest) ? [.. manifest.Entries.Where(entry => entry.Page == page)] : [];
        return (Array.Find(entries, static entry => entry.Kind == BaselineKind.Truth), Array.Find(entries, static entry => entry.Kind == BaselineKind.Regression));
    }

    /// <summary>Reads the image of a baseline.</summary>
    /// <param name="entry">The baseline.</param>
    /// <returns>The PNG file, or <see langword="null"/> when neither the cache nor the store has it.</returns>
    /// <exception cref="InvalidDataException">The content of the file does not have the recorded hash.</exception>
    public byte[]? ReadImage(BaselineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        foreach (string folder in Folders())
        {
            string path = BlobPath(folder, entry.Sha256);
            if (File.Exists(path))
            {
                byte[] content = File.ReadAllBytes(path);
                return Hash(content) == entry.Sha256 ? content : throw new InvalidDataException($"The image of {entry.Page} is damaged: {path} has the hash {Hash(content)}.");
            }
        }

        return null;
    }

    /// <summary>Stores an image under its hash in the cache and, when there is one, the store.</summary>
    /// <param name="png">The PNG file.</param>
    /// <returns>The hash.</returns>
    public string PutImage(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        string sha256 = Hash(png);
        foreach (string folder in Folders())
        {
            string path = BlobPath(folder, sha256);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temporary = path + "." + Path.GetRandomFileName();
                File.WriteAllBytes(temporary, png);
                File.Move(temporary, path, overwrite: true);
            }
        }

        return sha256;
    }

    /// <summary>Records a baseline in its manifest and writes the manifest file.</summary>
    /// <param name="entry">The baseline, whose image is stored already.</param>
    /// <exception cref="ArgumentException">The entry breaks a rule, for example an approval without justification.</exception>
    public void Record(BaselineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string group = entry.Page.Group;
        IReadOnlyList<string> problems = BaselineManifest.Empty.With(entry).Validate(group);
        if (problems.Count > 0)
        {
            throw new ArgumentException(string.Join(Environment.NewLine, problems), nameof(entry));
        }

        BaselineManifest manifest = _manifests.GetValueOrDefault(group, BaselineManifest.Empty).With(entry);
        Directory.CreateDirectory(ManifestDirectory);
        File.WriteAllText(Path.Combine(ManifestDirectory, group + ".json"), manifest.ToJson());
        _manifests[group] = manifest;
    }

    private static string BlobPath(string folder, string sha256)
    {
        return Path.Combine(folder, sha256[..2], sha256);
    }

    private static string Hash(byte[] content)
    {
        return Convert.ToHexStringLower(SHA256.HashData(content));
    }

    private IEnumerable<string> Folders()
    {
        yield return Path.Combine(_root, "corpus", ".cache");
        if (_store is not null)
        {
            yield return _store;
        }
    }
}
