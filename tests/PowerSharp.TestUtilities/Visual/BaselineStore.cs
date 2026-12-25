// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;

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
    /// <param name="platform">The platform of the truth baseline (<see cref="ReferenceProvenance.Platforms"/>).</param>
    /// <returns>Both kinds; <see langword="null"/> for a kind that does not exist.</returns>
    public (BaselineEntry? Truth, BaselineEntry? Regression) Find(VisualPage page, string platform = ReferenceProvenance.Windows)
    {
        ArgumentNullException.ThrowIfNull(page);
        BaselineEntry[] entries = _manifests.TryGetValue(page.Group, out BaselineManifest? manifest) ? [.. manifest.Entries.Where(entry => entry.Page == page)] : [];
        return (Array.Find(entries, entry => entry.Platform == platform), Array.Find(entries, static entry => entry.Kind == BaselineKind.Regression));
    }

    /// <summary>Reads the image of a baseline.</summary>
    /// <param name="entry">The baseline.</param>
    /// <returns>The PNG file, or <see langword="null"/> when neither the cache nor the store has it.</returns>
    /// <exception cref="InvalidDataException">The content of the file does not have the recorded hash.</exception>
    public byte[]? ReadImage(BaselineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Read(entry.Sha256, "The image of " + entry.Page);
    }

    /// <summary>Reads the display list of the approved run of a baseline.</summary>
    /// <param name="entry">The baseline.</param>
    /// <returns>The text, or <see langword="null"/> when the baseline has none or neither the cache nor the store has it.</returns>
    /// <exception cref="InvalidDataException">The content of the file does not have the recorded hash.</exception>
    public string? ReadDisplayList(BaselineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.DisplayListSha256 is { } sha256 && Read(sha256, "The display list of " + entry.Page) is { } content ? Encoding.UTF8.GetString(content) : null;
    }

    /// <summary>Stores an image under its hash in the cache and, when there is one, the store.</summary>
    /// <param name="png">The PNG file.</param>
    /// <returns>The hash.</returns>
    public string PutImage(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        return Put(png);
    }

    /// <summary>Tells whether the cache or the store has the image of a baseline. Its hash is checked when it is read.</summary>
    /// <param name="entry">The baseline.</param>
    /// <returns><see langword="true"/> when one of them has it.</returns>
    public bool HasImage(BaselineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Folders().Any(folder => File.Exists(BlobPath(folder, entry.Sha256)));
    }

    /// <summary>Stores the list of the font files of a reference render under its hash in the cache and, when there is one, the store.</summary>
    /// <param name="text">The list.</param>
    /// <returns>The hash.</returns>
    public string PutFontList(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Put(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Stores a display list under its hash in the cache and, when there is one, the store. It holds the text of the document, so it is no more public than the document.</summary>
    /// <param name="text">The text of the debug serializer.</param>
    /// <returns>The hash.</returns>
    public string PutDisplayList(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Put(Encoding.UTF8.GetBytes(text));
    }

    private byte[]? Read(string sha256, string what)
    {
        foreach (string folder in Folders())
        {
            string path = BlobPath(folder, sha256);
            if (File.Exists(path))
            {
                byte[] content = File.ReadAllBytes(path);
                return Hash(content) == sha256 ? content : throw new InvalidDataException($"{what} is damaged: {path} has the hash {Hash(content)}.");
            }
        }

        return null;
    }

    private string Put(byte[] content)
    {
        string sha256 = Hash(content);
        foreach (string folder in Folders())
        {
            string path = BlobPath(folder, sha256);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temporary = path + "." + Path.GetRandomFileName();
                File.WriteAllBytes(temporary, content);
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
